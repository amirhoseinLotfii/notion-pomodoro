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

    public async Task<List<TaskAssignment>> GetActiveAssignmentsAsync(CancellationToken cancellationToken = default)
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
                var taskIds = GetRelations(properties, "Task");
                if (taskIds.Count == 0) continue;
                using var task = await GetPageAsync(taskIds[0], cancellationToken);
                var taskName = GetTitle(task.RootElement.GetProperty("properties"));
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
                var display = subtasks.Count == 0 ? taskName : $"{taskName}  ·  زیرتسک‌ها: {string.Join("، ", subtasks)}";
                assignments.Add(new TaskAssignment(page.GetProperty("id").GetString()!, taskName, GetTitle(properties), projects.FirstOrDefault(), display));
            }
            cursor = root.GetProperty("has_more").GetBoolean() ? root.GetProperty("next_cursor").GetString() : null;
        } while (cursor is not null);
        return assignments;
    }

    public async Task<string> CreateSessionAsync(string name, string type, int goalMinutes, DateTimeOffset started, CancellationToken cancellationToken = default)
    {
        var properties = new Dictionary<string, object?>
        {
            ["Name"] = Title(name),
            ["Session Type"] = Select(type),
            ["Status"] = Select("Running"),
            ["Data Mode"] = Select("Test"),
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
            ["Data Mode"] = Select("Test"),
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
    public void Dispose() => _http.Dispose();
}
