using System.Net.Http.Headers;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro;

public sealed class NotionClient : INotionWorkspaceClient
{
    private const string Version = "2026-03-11";
    private const int RateLimitMaxAttempts = 3;
    private const int ServerErrorMaxAttempts = 3;
    private readonly HttpClient _http;
    private readonly NotionWorkspaceManifest _manifest;
    private readonly Func<CancellationToken, Task<string>>? _refreshToken;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly TimeProvider _timeProvider;
    private string _token;
    private int _tokenVersion;

    public NotionClient(string token, NotionWorkspaceManifest manifest)
        : this(token, new HttpClient { BaseAddress = new Uri("https://api.notion.com/v1/") }, manifest, null) { }

    public NotionClient(
        string token,
        HttpClient http,
        NotionWorkspaceManifest manifest,
        Func<CancellationToken, Task<string>>? refreshToken = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(manifest);
        if (!manifest.IsCoreReady)
            throw new InvalidOperationException("The Notion workspace setup is not complete for this account.");
        _token = token;
        _refreshToken = refreshToken;
        _http = http;
        _manifest = manifest.Copy();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _http.BaseAddress ??= new Uri("https://api.notion.com/v1/");
        if (!_http.DefaultRequestHeaders.Contains("Notion-Version"))
            _http.DefaultRequestHeaders.Add("Notion-Version", Version);
    }

    public async Task<List<TaskAssignment>> GetActiveAssignmentsAsync(DateTime? selectedDate, string dataMode = "Test", CancellationToken cancellationToken = default)
    {
        dataMode = NormalizeDataMode(dataMode);
        var assignments = new List<TaskAssignment>();
        string? cursor = null;
        do
        {
            var body = new Dictionary<string, object?> { ["page_size"] = 100 };
            if (cursor is not null) body["start_cursor"] = cursor;
            using var response = await SendAsync(HttpMethod.Post, $"data_sources/{SourceId(NotionWorkspaceManifest.Assignments)}/query", body, cancellationToken);
            var root = response.RootElement;
            foreach (var page in root.GetProperty("results").EnumerateArray())
            {
                if (!page.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object) continue;
                if (GetSelect(properties, "Data Mode") != dataMode) continue;
                var status = GetSelect(properties, "Status");
                if (GetBool(properties, "Archived") || status is "Done" or "Cancelled") continue;
                var plannedStart = GetDate(properties, "Planned Start");
                var dueDate = GetDate(properties, "Due Date");
                var assignmentDate = plannedStart ?? dueDate;
                if (selectedDate is not null && assignmentDate is not null && assignmentDate.Value.ToLocalTime().Date != selectedDate.Value.Date) continue;
                var taskIds = GetRelations(properties, "Task");
                if (taskIds.Count == 0) continue;
                var taskPageId = taskIds[0];
                using var task = await GetPageAsync(taskPageId, cancellationToken);
                var taskName = TryGetProperties(task.RootElement, out var taskRootProperties) ? GetTitle(taskRootProperties) : "(بدون عنوان)";
                var taskUrl = task.RootElement.TryGetProperty("url", out var urlValue)
                    ? urlValue.GetString() ?? $"https://www.notion.so/{taskPageId.Replace("-", "", StringComparison.Ordinal)}"
                    : $"https://www.notion.so/{taskPageId.Replace("-", "", StringComparison.Ordinal)}";
                var subtasks = new List<string>();
                if (TryGetProperties(task.RootElement, out var taskProperties))
                {
                    foreach (var childId in GetRelations(taskProperties, "Subtasks"))
                    {
                        try
                        {
                            using var child = await GetPageAsync(childId, cancellationToken);
                            if (TryGetProperties(child.RootElement, out var childProperties))
                                subtasks.Add(GetTitle(childProperties));
                        }
                        catch (HttpRequestException) { }
                    }
                }
                var projects = GetRelations(properties, "Project");
                var assignmentId = page.GetProperty("id").GetString()!;
                var assignmentName = GetTitle(properties);
                var label = string.Equals(assignmentName, taskName, StringComparison.OrdinalIgnoreCase)
                    ? taskName
                    : $"{assignmentName}  ·  {taskName}";
                if (subtasks.Count > 0) label += $"  ·  زیرتسک‌ها: {string.Join("، ", subtasks)}";
                assignments.Add(new TaskAssignment(assignmentId, taskPageId, taskName, assignmentName, projects.FirstOrDefault(), label, taskUrl, plannedStart, status ?? "Not Started", dataMode, dueDate));
            }
            cursor = NextCursor(root);
        } while (cursor is not null);

        var duplicateIds = assignments.GroupBy(item => item.Display, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Select(item => item.Id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return assignments.OrderBy(item => item.PlannedStart ?? item.DueDate ?? DateTimeOffset.MaxValue).Select(item => duplicateIds.Contains(item.Id)
            ? item with { Display = $"{item.Display}  ·  {item.Id[..8]}" }
            : item).ToList();
    }

    public async Task<List<SessionHistoryEntry>> GetRecentSessionsAsync(string dataMode = "Test", int limit = 50, CancellationToken cancellationToken = default)
    {
        dataMode = NormalizeDataMode(dataMode);
        limit = Math.Clamp(limit, 1, 100);
        var body = new
        {
            page_size = limit,
            filter = new { property = "Data Mode", select = new { equals = dataMode } },
            sorts = new[] { new { property = "Started At", direction = "descending" } }
        };
        using var response = await SendAsync(HttpMethod.Post, $"data_sources/{SourceId(NotionWorkspaceManifest.Sessions)}/query", body, cancellationToken);
        var root = response.RootElement;
        return root.GetProperty("results").EnumerateArray().Select(page =>
        {
            TryGetProperties(page, out var properties);
            var id = page.GetProperty("id").GetString()!;
            return new SessionHistoryEntry(
                id,
                GetTitle(properties),
                GetSelect(properties, "Session Type") ?? "",
                GetSelect(properties, "Status") ?? "",
                GetDate(properties, "Started At"),
                GetDate(properties, "Ended At"),
                GetNumber(properties, "Goal minutes"),
                GetNumber(properties, "Active minutes"));
        }).ToList();
    }

    public async Task<int> GetCompletedFocusCountForTaskAsync(string taskId, string currentAssignmentId, string dataMode = "Test", CancellationToken cancellationToken = default)
    {
        dataMode = NormalizeDataMode(dataMode);
        var assignmentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { currentAssignmentId };
        string? assignmentCursor = null;
        do
        {
            var assignmentBody = new Dictionary<string, object?>
            {
                ["page_size"] = 100,
                ["filter"] = new
                {
                    @and = new object[]
                    {
                        new { property = "Task", relation = new { contains = taskId } },
                        new { property = "Data Mode", select = new { equals = dataMode } }
                    }
                }
            };
            if (assignmentCursor is not null) assignmentBody["start_cursor"] = assignmentCursor;
            using var assignmentResponse = await SendAsync(HttpMethod.Post, $"data_sources/{SourceId(NotionWorkspaceManifest.Assignments)}/query", assignmentBody, cancellationToken);
            var assignmentRoot = assignmentResponse.RootElement;
            foreach (var assignment in assignmentRoot.GetProperty("results").EnumerateArray())
                assignmentIds.Add(assignment.GetProperty("id").GetString()!);
            assignmentCursor = NextCursor(assignmentRoot);
        } while (assignmentCursor is not null);

        var completedSessionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var assignmentId in assignmentIds)
        {
            string? cursor = null;
            do
            {
                var body = new Dictionary<string, object?>
                {
                    ["page_size"] = 100,
                    ["filter"] = new
                    {
                        @and = new object[]
                        {
                            new { property = "Task Assignment", relation = new { contains = assignmentId } },
                            new { property = "Allocation Kind", select = new { equals = "Focus" } },
                            new { property = "Data Mode", select = new { equals = dataMode } }
                        }
                    }
                };
                if (cursor is not null) body["start_cursor"] = cursor;
                using var response = await SendAsync(HttpMethod.Post, $"data_sources/{SourceId(NotionWorkspaceManifest.Allocations)}/query", body, cancellationToken);
                var root = response.RootElement;
                foreach (var allocation in root.GetProperty("results").EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var sessionIds = allocation.TryGetProperty("properties", out var allocationProperties) && allocationProperties.ValueKind == JsonValueKind.Object
                        ? GetRelations(allocationProperties, "Session")
                        : [];
                    foreach (var sessionId in sessionIds)
                    {
                        if (completedSessionIds.Contains(sessionId)) continue;
                        using var session = await GetPageAsync(sessionId, cancellationToken);
                        if (!TryGetProperties(session.RootElement, out var properties)) continue;
                        if (GetSelect(properties, "Status") != "Completed" ||
                            GetSelect(properties, "Session Type") != "Pomodoro Focus" ||
                            GetSelect(properties, "Data Mode") != dataMode) continue;

                        var goalMinutes = GetNumber(properties, "Goal minutes");
                        var activeMinutes = GetNumber(properties, "Active minutes");
                        if (goalMinutes is not null && activeMinutes is not null && activeMinutes.Value + (1d / 60d) >= goalMinutes.Value)
                            completedSessionIds.Add(sessionId);
                    }
                }
                cursor = NextCursor(root);
            } while (cursor is not null);
        }

        return completedSessionIds.Count;
    }

    public async Task EnsureProjectAccessAsync(string? projectId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectId)) return;
        try
        {
            using var response = await SendAsync(HttpMethod.Get, $"data_sources/{SourceId(NotionWorkspaceManifest.Projects)}", null, cancellationToken);
        }
        catch (HttpRequestException error) when (error.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden)
        {
            throw new InvalidOperationException("Share the Projects data source with this Notion connection, then try again.", error);
        }
    }

    public async Task<string> CreateSessionAsync(string name, string type, int goalMinutes, DateTimeOffset started, string dataMode = "Test", CancellationToken cancellationToken = default)
    {
        dataMode = NormalizeDataMode(dataMode);
        var properties = new Dictionary<string, object?>
        {
            ["Name"] = Title(name),
            ["Session Type"] = Select(type),
            ["Status"] = Select("Running"),
            ["Data Mode"] = Select(dataMode),
            ["isTest"] = Checkbox(dataMode == "Test"),
            ["Started At"] = Date(started),
            ["Goal minutes"] = Number(goalMinutes),
            ["Planned Minutes"] = Number(goalMinutes),
            ["Time Zone"] = RichText("Asia/Tehran")
        };
        using var response = await CreatePageAsync(SourceId(NotionWorkspaceManifest.Sessions), properties, cancellationToken);
        return response.RootElement.GetProperty("id").GetString()!;
    }

    public async Task<string> CreateAllocationAsync(string name, string kind, int minutes, string sessionId, TaskAssignment? assignment, string dataMode = "Test", CancellationToken cancellationToken = default)
    {
        dataMode = NormalizeDataMode(dataMode);
        if (assignment is not null && NormalizeDataMode(assignment.DataMode) != dataMode)
            throw new InvalidOperationException("The selected assignment Data Mode must match the session Data Mode.");
        var properties = new Dictionary<string, object?>
        {
            ["Name"] = Title(name),
            ["Allocation Kind"] = Select(kind),
            ["Minutes"] = Number(minutes),
            ["Session"] = Relation(sessionId),
            ["Data Mode"] = Select(dataMode),
            ["Verification"] = Select("Pending")
        };
        if (kind == "Focus" && assignment is not null)
        {
            properties["Task Assignment"] = Relation(assignment.Id);
            if (!string.IsNullOrWhiteSpace(assignment.ProjectId)) properties["Project"] = Relation(assignment.ProjectId!);
        }
        using var response = await CreatePageAsync(SourceId(NotionWorkspaceManifest.Allocations), properties, cancellationToken);
        return response.RootElement.GetProperty("id").GetString()!;
    }

    public async Task UpdateSessionAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default)
    {
        var properties = new Dictionary<string, object?>
        {
            ["Status"] = Select(voided ? "Voided" : "Completed"),
            ["Ended At"] = Date(ended),
            ["Active minutes"] = Number(activeMinutes)
        };
        using var response = await SendAsync(HttpMethod.Patch, $"pages/{state.SessionId}", new { properties }, cancellationToken);
    }

    public async Task MarkSessionInterruptedAsync(TimerState state, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default)
    {
        var properties = new Dictionary<string, object?>
        {
            ["Status"] = Select("Interrupted"),
            ["Ended At"] = Date(ended),
            ["Active minutes"] = Number(activeMinutes)
        };
        using var response = await SendAsync(HttpMethod.Patch, $"pages/{state.SessionId}", new { properties }, cancellationToken);
        if (GetSelect(response.RootElement.GetProperty("properties"), "Status") != "Interrupted")
            throw new InvalidOperationException("Notion did not confirm the interrupted session status.");
    }

    public async Task UpdateAllocationMinutesAsync(string allocationId, double minutes, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(HttpMethod.Patch, $"pages/{allocationId}", new { properties = new Dictionary<string, object?> { ["Minutes"] = Number(minutes) } }, cancellationToken);
    }

    public async Task<bool> FinishSessionAndVerifyAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default)
    {
        await UpdateSessionAsync(state, voided, activeMinutes, ended, cancellationToken);
        await UpdateAllocationMinutesAsync(state.AllocationId, activeMinutes, cancellationToken);
        if (voided) return false;

        using var session = await GetPageAsync(state.SessionId, cancellationToken);
        using var allocation = await GetPageAsync(state.AllocationId, cancellationToken);
        var sessionProperties = session.RootElement.GetProperty("properties");
        var allocationProperties = allocation.RootElement.GetProperty("properties");
        if (!SessionMatches(state, activeMinutes, sessionProperties) || !AllocationMatches(state, activeMinutes, allocationProperties))
            return false;
        if (!HasPositiveValidation(sessionProperties, "Data Check") ||
            !HasPositiveValidation(sessionProperties, "Time Validation") ||
            !HasPositiveValidation(allocationProperties, "Validation State"))
            return false;

        using var verifiedResponse = await SendAsync(HttpMethod.Patch, $"pages/{state.AllocationId}", new
        {
            properties = new Dictionary<string, object?> { ["Verification"] = Select("Verified") }
        }, cancellationToken);
        using var verified = await GetPageAsync(state.AllocationId, cancellationToken);
        return GetSelect(verified.RootElement.GetProperty("properties"), "Verification") == "Verified";
    }

    public async Task UpdateAssignmentInProgressAsync(TaskAssignment assignment, CancellationToken cancellationToken = default)
    {
        if (assignment.Status != "Not Started") return;
        using var response = await SendAsync(HttpMethod.Patch, $"pages/{assignment.Id}", new
        {
            properties = new Dictionary<string, object?> { ["Status"] = Select("In Progress") }
        }, cancellationToken);
        if (GetSelect(response.RootElement.GetProperty("properties"), "Status") != "In Progress")
            throw new InvalidOperationException("Notion did not confirm the assignment status update.");
    }

    private async Task<JsonDocument> GetPageAsync(string id, CancellationToken cancellationToken) => await SendAsync(HttpMethod.Get, $"pages/{id}", null, cancellationToken);
    private string SourceId(string key) => _manifest.GetDataSourceId(key);
    private async Task<JsonDocument> CreatePageAsync(string sourceId, Dictionary<string, object?> properties, CancellationToken cancellationToken) =>
        await SendAsync(HttpMethod.Post, "pages", new { parent = new { type = "data_source_id", data_source_id = sourceId }, properties }, cancellationToken);

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        var isReadQuery = method == HttpMethod.Get || path.EndsWith("/query", StringComparison.Ordinal);
        var attempt = 0;
        while (true)
        {
            attempt++;
            var tokenUsed = _token;
            var tokenVersionUsed = Volatile.Read(ref _tokenVersion);
            HttpResponseMessage response;
            try
            {
                response = await SendRequestAsync(method, path, body, tokenUsed, cancellationToken);
            }
            catch (TaskCanceledException cancellation) when (!cancellationToken.IsCancellationRequested)
            {
                throw new NotionRequestTimeoutException(path, cancellation);
            }

            if ((int)response.StatusCode == 429)
            {
                var retryAfter = ReadRetryAfter(response);
                response.Dispose();
                if (!isReadQuery || attempt >= RateLimitMaxAttempts)
                    throw new NotionRateLimitException($"Notion rate limit exceeded on {method} {path}.", retryAfter);
                await DelayAsync(retryAfter ?? TimeSpan.FromSeconds(1), cancellationToken);
                continue;
            }

            if ((int)response.StatusCode >= 500)
            {
                var status = response.StatusCode;
                response.Dispose();
                if (!isReadQuery || attempt >= ServerErrorMaxAttempts)
                    throw new HttpRequestException($"Notion ({(int)status}): server error on {method} {path}.", null, status);
                await DelayAsync(TimeSpan.FromSeconds(attempt), cancellationToken);
                continue;
            }

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized && _refreshToken is not null)
            {
                response.Dispose();
                await _refreshLock.WaitAsync(cancellationToken);
                try
                {
                    if (Volatile.Read(ref _tokenVersion) == tokenVersionUsed)
                    {
                        _token = await _refreshToken(cancellationToken);
                        Volatile.Write(ref _tokenVersion, tokenVersionUsed + 1);
                    }
                }
                finally
                {
                    _refreshLock.Release();
                }
                response = await SendRequestAsync(method, path, body, _token, cancellationToken);
            }

            using (response)
            {
                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    string message;
                    try { message = JsonDocument.Parse(content).RootElement.TryGetProperty("message", out var value) ? value.GetString() ?? content : content; }
                    catch { message = content; }
                    throw new HttpRequestException($"Notion ({(int)response.StatusCode}): {message}", null, response.StatusCode);
                }
                return JsonDocument.Parse(content);
            }
        }
    }

    private async Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        if (delay <= TimeSpan.Zero) return;
        try { await Task.Delay(delay, _timeProvider, cancellationToken); }
        catch (TaskCanceledException cancellation) when (!cancellationToken.IsCancellationRequested)
        {
            throw new NotionRequestTimeoutException("retry-delay", cancellation);
        }
    }

    private static TimeSpan? ReadRetryAfter(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Retry-After", out var values)) return null;
        var raw = values.FirstOrDefault();
        if (raw is null) return null;
        if (double.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, out var seconds) && seconds >= 0)
            return TimeSpan.FromSeconds(Math.Min(seconds, 60));
        if (DateTimeOffset.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var retryAt))
        {
            var delta = retryAt - DateTimeOffset.UtcNow;
            return delta > TimeSpan.Zero ? delta : TimeSpan.Zero;
        }
        return null;
    }

    private async Task<HttpResponseMessage> SendRequestAsync(HttpMethod method, string path, object? body, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return await _http.SendAsync(request, cancellationToken);
    }

    private static Dictionary<string, object?> Title(string text) => new() { ["title"] = new[] { new { text = new { content = text } } } };
    private static Dictionary<string, object?> RichText(string text) => new() { ["rich_text"] = new[] { new { text = new { content = text } } } };
    private static Dictionary<string, object?> Select(string name) => new() { ["select"] = new { name } };
    private static Dictionary<string, object?> Number(double value) => new() { ["number"] = value };
    private static Dictionary<string, object?> Checkbox(bool value) => new() { ["checkbox"] = value };
    private static Dictionary<string, object?> Date(DateTimeOffset value) => new() { ["date"] = new { start = value.ToString("o") } };
    private static Dictionary<string, object?> Relation(string id) => new() { ["relation"] = new[] { new { id } } };

    /// <summary>Explicit projection guard: a page without a properties object
    /// (possible under newer API versions with a title-only default) maps to
    /// an empty projection instead of throwing.</summary>
    private static bool TryGetProperties(JsonElement page, out JsonElement properties)
    {
        if (page.ValueKind == JsonValueKind.Object &&
            page.TryGetProperty("properties", out var value) &&
            value.ValueKind == JsonValueKind.Object)
        {
            properties = value;
            return true;
        }

        properties = default;
        return false;
    }

    private static string? NextCursor(JsonElement root) =>
        root.TryGetProperty("has_more", out var hasMore) && hasMore.ValueKind == JsonValueKind.True &&
        root.TryGetProperty("next_cursor", out var next)
            ? next.GetString()
            : null;

    private static string GetTitle(JsonElement properties)
    {
        if (properties.ValueKind != JsonValueKind.Object) return "(بدون عنوان)";
        foreach (var property in properties.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object && property.Value.TryGetProperty("type", out var type) && type.GetString() == "title" && property.Value.TryGetProperty("title", out var title))
                return string.Concat(title.EnumerateArray().Select(part => part.TryGetProperty("plain_text", out var plain) ? plain.GetString() : ""));
        }
        return "(بدون عنوان)";
    }

    private static List<string> GetRelations(JsonElement properties, string name)
    {
        if (properties.ValueKind != JsonValueKind.Object ||
            !properties.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("relation", out var relation)) return [];
        return relation.EnumerateArray().Select(item => item.GetProperty("id").GetString()!).ToList();
    }

    private static string? GetSelect(JsonElement properties, string name)
    {
        if (properties.ValueKind != JsonValueKind.Object || !properties.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.Object) return null;
        foreach (var kind in new[] { "select", "status" })
            if (property.TryGetProperty(kind, out var value) && value.ValueKind == JsonValueKind.Object && value.TryGetProperty("name", out var title)) return title.GetString();
        return null;
    }

    private static bool GetBool(JsonElement properties, string name) => properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Object && property.TryGetProperty("checkbox", out var value) && value.GetBoolean();

    public static string NormalizeDataMode(string? dataMode) => dataMode == "Live" ? "Live" : "Test";

    private static bool SessionMatches(TimerState state, double activeMinutes, JsonElement properties)
    {
        var dataMode = NormalizeDataMode(state.DataMode);
        return GetSelect(properties, "Status") == "Completed" &&
            GetSelect(properties, "Session Type") == state.Type &&
            GetSelect(properties, "Data Mode") == dataMode &&
            GetBool(properties, "isTest") == (dataMode == "Test") &&
            NearlyEqual(GetNumber(properties, "Goal minutes"), state.GoalMinutes) &&
            NearlyEqual(GetNumber(properties, "Planned Minutes"), state.GoalMinutes) &&
            NearlyEqual(GetNumber(properties, "Active minutes"), activeMinutes) &&
            GetRelations(properties, "Allocations").Contains(state.AllocationId, StringComparer.OrdinalIgnoreCase);
    }

    private static bool AllocationMatches(TimerState state, double activeMinutes, JsonElement properties)
    {
        var dataMode = NormalizeDataMode(state.DataMode);
        if (GetSelect(properties, "Data Mode") != dataMode ||
            !NearlyEqual(GetNumber(properties, "Minutes"), activeMinutes) ||
            !GetRelations(properties, "Session").Contains(state.SessionId, StringComparer.OrdinalIgnoreCase)) return false;

        var assignmentIds = GetRelations(properties, "Task Assignment");
        if (string.IsNullOrWhiteSpace(state.AssignmentId) ? assignmentIds.Count > 0 : !assignmentIds.Contains(state.AssignmentId, StringComparer.OrdinalIgnoreCase)) return false;
        var projectIds = GetRelations(properties, "Project");
        return string.IsNullOrWhiteSpace(state.ProjectId) ? projectIds.Count == 0 : projectIds.Contains(state.ProjectId, StringComparer.OrdinalIgnoreCase);
    }

    private static bool NearlyEqual(double? actual, double expected) => actual is not null && Math.Abs(actual.Value - expected) < 0.011;

    private static bool HasPositiveValidation(JsonElement properties, string name)
    {
        if (properties.ValueKind != JsonValueKind.Object ||
            !properties.TryGetProperty(name, out var property) ||
            property.ValueKind != JsonValueKind.Object ||
            !property.TryGetProperty("formula", out var formula)) return false;
        if (formula.TryGetProperty("boolean", out var boolean)) return boolean.ValueKind == JsonValueKind.True;
        if (!formula.TryGetProperty("string", out var stringValue) || stringValue.ValueKind != JsonValueKind.String) return false;
        var value = stringValue.GetString()?.Trim() ?? "";
        return value == "✅" || value.StartsWith("✅ ", StringComparison.Ordinal) ||
            value.Equals("OK", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("PASS", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("VALID", StringComparison.OrdinalIgnoreCase);
    }

    private static double? GetNumber(JsonElement properties, string name) =>
        properties.ValueKind == JsonValueKind.Object &&
        properties.TryGetProperty(name, out var property) &&
        property.ValueKind == JsonValueKind.Object &&
        property.TryGetProperty("number", out var value) &&
        value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;

    private static DateTimeOffset? GetDate(JsonElement properties, string name)
    {
        if (properties.ValueKind != JsonValueKind.Object ||
            !properties.TryGetProperty(name, out var property) ||
            property.ValueKind != JsonValueKind.Object ||
            !property.TryGetProperty("date", out var value) ||
            value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("start", out var start) ||
            start.ValueKind != JsonValueKind.String) return null;
        return DateTimeOffset.TryParse(start.GetString(), out var parsed) ? parsed : null;
    }
    public void Dispose() => _http.Dispose();
}

public sealed class NotionRateLimitException : HttpRequestException
{
    public NotionRateLimitException(string message, TimeSpan? retryAfter)
        : base(message, null, System.Net.HttpStatusCode.TooManyRequests)
    {
        RetryAfter = retryAfter;
    }

    public TimeSpan? RetryAfter { get; }
}

public sealed class NotionRequestTimeoutException : TimeoutException
{
    public NotionRequestTimeoutException(string path, Exception? innerException = null)
        : base($"The Notion request timed out before a response was confirmed ({path}). Treat the operation as unconfirmed.", innerException)
    {
        Path = path;
    }

    public string Path { get; }
}
