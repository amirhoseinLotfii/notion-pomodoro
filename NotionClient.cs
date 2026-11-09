using System.Net.Http.Headers;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace NotionPomodoro;

public sealed class NotionClient : IDisposable
{
    public const string AssignmentsSourceId = "a8fa9c9f-e85c-4603-9ec4-22ab9ad621ee";
    public const string TasksSourceId = "8825d6d6-ce44-443d-a2b9-d71f9b2e5bf9";
    public const string SessionsSourceId = "87f156ae-7937-4fbe-9301-103c7dfb57a7";
    public const string AllocationsSourceId = "96d650f3-0672-46da-96e1-559fc25546c1";
    private const string Version = "2026-03-11";
    private readonly HttpClient _http = new() { BaseAddress = new Uri("https://api.notion.com/v1/") };

    public NotionClient(string token)
    {
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _http.DefaultRequestHeaders.Add("Notion-Version", Version);
    }

    public async Task<List<TaskAssignment>> GetActiveAssignmentsAsync(DateTime selectedDate, CancellationToken cancellationToken = default)
    {
        var assignments = new List<TaskAssignment>();
        string? cursor = null;
        do
        {
            var body = new Dictionary<string, object?> { ["page_size"] = 100 };
            if (cursor is not null) body["start_cursor"] = cursor;
            using var response = await SendAsync(HttpMethod.Post, $"data_sources/{AssignmentsSourceId}/query", body, cancellationToken);
            var root = response.RootElement;
            foreach (var page in root.GetProperty("results").EnumerateArray())
            {
                var properties = page.GetProperty("properties");
                var status = GetSelect(properties, "Status");
                if (GetBool(properties, "Archived") || status is "Done" or "Cancelled") continue;
                var plannedStart = GetDate(properties, "Planned Start");
                var assignmentDate = plannedStart ?? GetDate(properties, "Due Date");
                if (assignmentDate is null || assignmentDate.Value.ToLocalTime().Date != selectedDate.Date) continue;
                var taskIds = GetRelations(properties, "Task");
                if (taskIds.Count == 0) continue;
                var taskPageId = taskIds[0];
                using var task = await GetPageAsync(taskPageId, cancellationToken);
                var taskName = GetTitle(task.RootElement.GetProperty("properties"));
                var taskUrl = task.RootElement.TryGetProperty("url", out var urlValue)
                    ? urlValue.GetString() ?? $"https://www.notion.so/{taskPageId.Replace("-", "", StringComparison.Ordinal)}"
                    : $"https://www.notion.so/{taskPageId.Replace("-", "", StringComparison.Ordinal)}";
                var subtasks = new List<string>();
                var taskProperties = task.RootElement.GetProperty("properties");
                foreach (var childId in GetRelations(taskProperties, "Subtasks"))
                {
                    try
                    {
                        using var child = await GetPageAsync(childId, cancellationToken);
                        subtasks.Add(GetTitle(child.RootElement.GetProperty("properties")));
                    }
                    catch (HttpRequestException) { }
                }
                var projects = GetRelations(properties, "Project");
                var assignmentId = page.GetProperty("id").GetString()!;
                var assignmentName = GetTitle(properties);
                var label = string.Equals(assignmentName, taskName, StringComparison.OrdinalIgnoreCase)
                    ? taskName
                    : $"{assignmentName}  ·  {taskName}";
                if (subtasks.Count > 0) label += $"  ·  زیرتسک‌ها: {string.Join("، ", subtasks)}";
                assignments.Add(new TaskAssignment(assignmentId, taskPageId, taskName, assignmentName, projects.FirstOrDefault(), label, taskUrl, plannedStart));
            }
            cursor = root.GetProperty("has_more").GetBoolean() ? root.GetProperty("next_cursor").GetString() : null;
        } while (cursor is not null);

        var duplicateIds = assignments.GroupBy(item => item.Display, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Select(item => item.Id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return assignments.OrderBy(item => item.PlannedStart ?? DateTimeOffset.MaxValue).Select(item => duplicateIds.Contains(item.Id)
            ? item with { Display = $"{item.Display}  ·  {item.Id[..8]}" }
            : item).ToList();
    }

    public async Task<int> GetCompletedFocusCountForTaskAsync(string taskId, string currentAssignmentId, CancellationToken cancellationToken = default)
    {
        var assignmentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { currentAssignmentId };
        string? assignmentCursor = null;
        do
        {
            var assignmentBody = new Dictionary<string, object?>
            {
                ["page_size"] = 100,
                ["filter"] = new { property = "Task", relation = new { contains = taskId } }
            };
            if (assignmentCursor is not null) assignmentBody["start_cursor"] = assignmentCursor;
            using var assignmentResponse = await SendAsync(HttpMethod.Post, $"data_sources/{AssignmentsSourceId}/query", assignmentBody, cancellationToken);
            var assignmentRoot = assignmentResponse.RootElement;
            foreach (var assignment in assignmentRoot.GetProperty("results").EnumerateArray())
                assignmentIds.Add(assignment.GetProperty("id").GetString()!);
            assignmentCursor = assignmentRoot.GetProperty("has_more").GetBoolean() ? assignmentRoot.GetProperty("next_cursor").GetString() : null;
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
                            new { property = "Data Mode", select = new { equals = "Live" } }
                        }
                    }
                };
                if (cursor is not null) body["start_cursor"] = cursor;
                using var response = await SendAsync(HttpMethod.Post, $"data_sources/{AllocationsSourceId}/query", body, cancellationToken);
                var root = response.RootElement;
                foreach (var allocation in root.GetProperty("results").EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var sessionIds = GetRelations(allocation.GetProperty("properties"), "Session");
                    foreach (var sessionId in sessionIds)
                    {
                        if (completedSessionIds.Contains(sessionId)) continue;
                        using var session = await GetPageAsync(sessionId, cancellationToken);
                        var properties = session.RootElement.GetProperty("properties");
                        if (GetSelect(properties, "Status") != "Completed" ||
                            GetSelect(properties, "Session Type") != "Pomodoro Focus" ||
                            GetSelect(properties, "Data Mode") != "Live") continue;

                        var goalMinutes = GetNumber(properties, "Goal minutes");
                        var activeMinutes = GetNumber(properties, "Active minutes");
                        if (goalMinutes is not null && activeMinutes is not null && activeMinutes.Value + (1d / 60d) >= goalMinutes.Value)
                            completedSessionIds.Add(sessionId);
                    }
                }
                cursor = root.GetProperty("has_more").GetBoolean() ? root.GetProperty("next_cursor").GetString() : null;
            } while (cursor is not null);
        }

        return completedSessionIds.Count;
    }

    public async Task<string> CreateSessionAsync(string name, string type, int goalMinutes, DateTimeOffset started, CancellationToken cancellationToken = default)
    {
        var properties = new Dictionary<string, object?>
        {
            ["Name"] = Title(name),
            ["Session Type"] = Select(type),
            ["Status"] = Select("Running"),
            ["Data Mode"] = Select("Live"),
            ["Started At"] = Date(started),
            ["Goal minutes"] = Number(goalMinutes),
            ["Time Zone"] = RichText("Asia/Tehran")
        };
        using var response = await CreatePageAsync(SessionsSourceId, properties, cancellationToken);
        return response.RootElement.GetProperty("id").GetString()!;
    }

    public async Task<string> CreateAllocationAsync(string name, string kind, int minutes, string sessionId, TaskAssignment? assignment, CancellationToken cancellationToken = default)
    {
        var properties = new Dictionary<string, object?>
        {
            ["Name"] = Title(name),
            ["Allocation Kind"] = Select(kind),
            ["Minutes"] = Number(minutes),
            ["Session"] = Relation(sessionId),
            ["Data Mode"] = Select("Live"),
            ["Verification"] = Select("Pending")
        };
        if (kind == "Focus" && assignment is not null) properties["Task Assignment"] = Relation(assignment.Id);
        if (!string.IsNullOrWhiteSpace(assignment?.ProjectId)) properties["Project"] = Relation(assignment.ProjectId!);
        using var response = await CreatePageAsync(AllocationsSourceId, properties, cancellationToken);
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

    public async Task UpdateAllocationMinutesAsync(string allocationId, double minutes, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(HttpMethod.Patch, $"pages/{allocationId}", new { properties = new Dictionary<string, object?> { ["Minutes"] = Number(minutes) } }, cancellationToken);
    }

    private async Task<JsonDocument> GetPageAsync(string id, CancellationToken cancellationToken) => await SendAsync(HttpMethod.Get, $"pages/{id}", null, cancellationToken);
    private async Task<JsonDocument> CreatePageAsync(string sourceId, Dictionary<string, object?> properties, CancellationToken cancellationToken) =>
        await SendAsync(HttpMethod.Post, "pages", new { parent = new { type = "data_source_id", data_source_id = sourceId }, properties }, cancellationToken);

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request, cancellationToken);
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

    private static Dictionary<string, object?> Title(string text) => new() { ["title"] = new[] { new { text = new { content = text } } } };
    private static Dictionary<string, object?> RichText(string text) => new() { ["rich_text"] = new[] { new { text = new { content = text } } } };
    private static Dictionary<string, object?> Select(string name) => new() { ["select"] = new { name } };
    private static Dictionary<string, object?> Number(double value) => new() { ["number"] = value };
    private static Dictionary<string, object?> Date(DateTimeOffset value) => new() { ["date"] = new { start = value.ToString("o") } };
    private static Dictionary<string, object?> Relation(string id) => new() { ["relation"] = new[] { new { id } } };

    private static string GetTitle(JsonElement properties)
    {
        foreach (var property in properties.EnumerateObject())
        {
            if (property.Value.TryGetProperty("type", out var type) && type.GetString() == "title" && property.Value.TryGetProperty("title", out var title))
                return string.Concat(title.EnumerateArray().Select(part => part.TryGetProperty("plain_text", out var plain) ? plain.GetString() : ""));
        }
        return "(بدون عنوان)";
    }

    private static List<string> GetRelations(JsonElement properties, string name)
    {
        if (!properties.TryGetProperty(name, out var value) || !value.TryGetProperty("relation", out var relation)) return [];
        return relation.EnumerateArray().Select(item => item.GetProperty("id").GetString()!).ToList();
    }

    private static string? GetSelect(JsonElement properties, string name)
    {
        if (!properties.TryGetProperty(name, out var property)) return null;
        foreach (var kind in new[] { "select", "status" })
            if (property.TryGetProperty(kind, out var value) && value.ValueKind == JsonValueKind.Object && value.TryGetProperty("name", out var title)) return title.GetString();
        return null;
    }

    private static bool GetBool(JsonElement properties, string name) => properties.TryGetProperty(name, out var property) && property.TryGetProperty("checkbox", out var value) && value.GetBoolean();

    private static double? GetNumber(JsonElement properties, string name) =>
        properties.TryGetProperty(name, out var property) &&
        property.TryGetProperty("number", out var value) &&
        value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;

    private static DateTimeOffset? GetDate(JsonElement properties, string name)
    {
        if (!properties.TryGetProperty(name, out var property) ||
            !property.TryGetProperty("date", out var value) ||
            value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("start", out var start) ||
            start.ValueKind != JsonValueKind.String) return null;
        return DateTimeOffset.TryParse(start.GetString(), out var parsed) ? parsed : null;
    }
    public void Dispose() => _http.Dispose();
}
