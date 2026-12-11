using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Infrastructure.Notion;

public sealed class NotionWorkspaceProvisioner : INotionWorkspaceProvisioner, IDisposable
{
    private const string Version = "2026-03-11";
    private const string SchemaMarker = "Notion Pomodoro managed core schema";
    private static readonly string[] CoreNames =
    [
        NotionWorkspaceManifest.Projects,
        NotionWorkspaceManifest.Tasks,
        NotionWorkspaceManifest.Assignments,
        NotionWorkspaceManifest.Sessions,
        NotionWorkspaceManifest.Allocations
    ];

    private readonly HttpClient _http;

    public NotionWorkspaceProvisioner() : this(new HttpClient { BaseAddress = new Uri("https://api.notion.com/v1/") }) { }

    public NotionWorkspaceProvisioner(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);
        _http = http;
        _http.BaseAddress ??= new Uri("https://api.notion.com/v1/");
        if (!_http.DefaultRequestHeaders.Contains("Notion-Version"))
            _http.DefaultRequestHeaders.Add("Notion-Version", Version);
    }

    public async Task ProvisionCoreAsync(
        string token,
        NotionWorkspaceManifest manifest,
        Action<NotionWorkspaceManifest> saveCheckpoint,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(saveCheckpoint);
        ValidateManifest(manifest);
        if (manifest.IsCoreReady)
        {
            await VerifyCoreAsync(token, manifest, cancellationToken);
            return;
        }

        if (string.IsNullOrWhiteSpace(manifest.ProvisioningId))
        {
            manifest.ProvisioningId = Guid.NewGuid().ToString("N");
            saveCheckpoint(manifest.Copy());
        }

        foreach (var name in CoreNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (manifest.DataSourceIds.ContainsKey(name) && manifest.DatabaseIds.ContainsKey(name)) continue;

            if (!string.IsNullOrWhiteSpace(manifest.PendingDatabaseName))
            {
                var recovered = await FindPendingDatabaseAsync(token, manifest, cancellationToken);
                if (recovered is null)
                    throw new InvalidOperationException("A database creation may have completed in Notion, but its response was not confirmed. Setup paused to avoid creating a duplicate. Reconnect after checking the Notion workspace.");
                manifest.DatabaseIds[manifest.PendingDatabaseName] = recovered.Value.DatabaseId;
                manifest.DataSourceIds[manifest.PendingDatabaseName] = recovered.Value.DataSourceId;
                manifest.PendingDatabaseName = null;
                saveCheckpoint(manifest.Copy());
                continue;
            }

            manifest.PendingDatabaseName = name;
            saveCheckpoint(manifest.Copy());
            var created = await CreateDatabaseAsync(token, manifest, name, cancellationToken);
            manifest.DatabaseIds[name] = created.DatabaseId;
            manifest.DataSourceIds[name] = created.DataSourceId;
            manifest.PendingDatabaseName = null;
            saveCheckpoint(manifest.Copy());
        }

        foreach (var relation in GetRelations())
        {
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureRelationAsync(token, manifest, relation, saveCheckpoint, cancellationToken);
        }

        await VerifyCoreAsync(token, manifest, cancellationToken);
        manifest.CoreSchemaVersion = NotionWorkspaceManifest.CurrentCoreSchemaVersion;
        manifest.PendingRelation = null;
        saveCheckpoint(manifest.Copy());
    }

    private static void ValidateManifest(NotionWorkspaceManifest manifest)
    {
        if (string.IsNullOrWhiteSpace(manifest.GoogleSubject) || string.IsNullOrWhiteSpace(manifest.WorkspaceId))
            throw new InvalidOperationException("Google account and Notion workspace identity are required before workspace setup.");
        if (manifest.DataSourceIds is null || manifest.DatabaseIds is null)
            throw new InvalidOperationException("The saved Notion workspace manifest is invalid.");
        if (manifest.DataSourceIds.Keys.Any(name => !CoreNames.Contains(name, StringComparer.Ordinal)) ||
            manifest.DatabaseIds.Keys.Any(name => !CoreNames.Contains(name, StringComparer.Ordinal)))
            throw new InvalidOperationException("The saved Notion workspace manifest contains an unknown database.");
    }

    private async Task<(string DatabaseId, string DataSourceId)> CreateDatabaseAsync(
        string token,
        NotionWorkspaceManifest manifest,
        string name,
        CancellationToken cancellationToken)
    {
        var spec = GetDatabaseSpec(name);
        var marker = GetMarker(manifest, name);
        var body = new Dictionary<string, object?>
        {
            ["parent"] = new { type = "workspace", workspace = true },
            ["title"] = new[] { new { type = "text", text = new { content = spec.Title } } },
            ["description"] = new[] { new { type = "text", text = new { content = marker } } },
            ["is_inline"] = false,
            ["initial_data_source"] = new { properties = spec.Properties }
        };

        using var response = await SendAsync(token, HttpMethod.Post, "databases", body, cancellationToken);
        var root = response.RootElement;
        var databaseId = RequiredId(root, "id");
        var dataSources = root.GetProperty("data_sources");
        if (dataSources.ValueKind != JsonValueKind.Array || dataSources.GetArrayLength() == 0)
            throw new InvalidOperationException("Notion created a database without returning its data source ID.");
        return (databaseId, RequiredId(dataSources[0], "id"));
    }

    private async Task<(string DatabaseId, string DataSourceId)?> FindPendingDatabaseAsync(
        string token,
        NotionWorkspaceManifest manifest,
        CancellationToken cancellationToken)
    {
        var name = manifest.PendingDatabaseName!;
        var matches = new List<JsonElement>();
        string? cursor = null;
        while (true)
        {
            var body = new Dictionary<string, object?>
            {
                ["query"] = GetDatabaseSpec(name).Title,
                ["filter"] = new { property = "object", value = "data_source" },
                ["page_size"] = 100
            };
            if (cursor is not null) body["start_cursor"] = cursor;
            using var search = await SendAsync(token, HttpMethod.Post, "search", body, cancellationToken);
            foreach (var item in search.RootElement.GetProperty("results").EnumerateArray())
            {
                if (item.TryGetProperty("object", out var objectType) && objectType.GetString() == "data_source" &&
                    string.Equals(ReadRichText(item, "title"), GetDatabaseSpec(name).Title, StringComparison.Ordinal) &&
                    ReadRichText(item, "description").Contains(GetMarker(manifest, name), StringComparison.Ordinal))
                    matches.Add(item.Clone());
            }
            if (matches.Count > 1)
                throw new InvalidOperationException("More than one Notion data source has this setup marker. Setup paused to prevent choosing or modifying the wrong database.");

            if (!search.RootElement.TryGetProperty("has_more", out var hasMore) || hasMore.ValueKind != JsonValueKind.True) break;
            if (!search.RootElement.TryGetProperty("next_cursor", out var nextCursor) || nextCursor.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(nextCursor.GetString()))
                throw new InvalidOperationException("Notion returned an incomplete database recovery search. Setup paused to avoid creating a duplicate.");
            cursor = nextCursor.GetString();
        }
        if (matches.Count == 0) return null;

        var dataSourceId = RequiredId(matches[0], "id");
        if (!matches[0].TryGetProperty("parent", out var parent) ||
            !parent.TryGetProperty("type", out var parentType) || parentType.GetString() != "database_id" ||
            !parent.TryGetProperty("database_id", out var parentDatabaseId) || parentDatabaseId.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(parentDatabaseId.GetString()))
            throw new InvalidOperationException("Notion did not return the parent database for the recovered data source.");
        var databaseId = parentDatabaseId.GetString()!;
        using var database = await SendAsync(token, HttpMethod.Get, $"databases/{databaseId}", null, cancellationToken);
        var dataSources = database.RootElement.GetProperty("data_sources");
        if (dataSources.ValueKind != JsonValueKind.Array || dataSources.GetArrayLength() != 1 ||
            !string.Equals(RequiredId(dataSources[0], "id"), dataSourceId, StringComparison.Ordinal))
            throw new InvalidOperationException("The recovered Notion database did not confirm the matching data source.");
        return (databaseId, dataSourceId);
    }

    private async Task EnsureRelationAsync(
        string token,
        NotionWorkspaceManifest manifest,
        RelationSpec relation,
        Action<NotionWorkspaceManifest> saveCheckpoint,
        CancellationToken cancellationToken)
    {
        var sourceId = manifest.DataSourceIds[relation.Source];
        var targetId = manifest.DataSourceIds[relation.Target];
        using var current = await SendAsync(token, HttpMethod.Get, $"data_sources/{sourceId}", null, cancellationToken);
        var properties = current.RootElement.GetProperty("properties");
        if (properties.TryGetProperty(relation.Name, out var existing))
        {
            if (!RelationTargets(existing, targetId))
                throw new InvalidOperationException($"The Notion property '{relation.Name}' already exists with a different type or target. Setup stopped without overwriting it.");
            if (string.Equals(manifest.PendingRelation, relation.Key, StringComparison.Ordinal))
            {
                manifest.PendingRelation = null;
                saveCheckpoint(manifest.Copy());
            }
            return;
        }

        manifest.PendingRelation = relation.Key;
        saveCheckpoint(manifest.Copy());
        var relationProperty = new Dictionary<string, object?>
        {
            ["relation"] = new
            {
                data_source_id = targetId,
                type = "dual_property",
                dual_property = new { synced_property_name = relation.SyncedName }
            }
        };
        var update = new { properties = new Dictionary<string, object?> { [relation.Name] = relationProperty } };
        using (var response = await SendAsync(token, HttpMethod.Patch, $"data_sources/{sourceId}", update, cancellationToken)) { }

        using var confirmed = await SendAsync(token, HttpMethod.Get, $"data_sources/{sourceId}", null, cancellationToken);
        var confirmedProperties = confirmed.RootElement.GetProperty("properties");
        if (!confirmedProperties.TryGetProperty(relation.Name, out var saved) || !RelationTargets(saved, targetId))
            throw new InvalidOperationException($"Notion did not confirm the '{relation.Name}' relation target.");
        manifest.PendingRelation = null;
        saveCheckpoint(manifest.Copy());
    }

    private async Task VerifyCoreAsync(string token, NotionWorkspaceManifest manifest, CancellationToken cancellationToken)
    {
        foreach (var name in CoreNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!manifest.DataSourceIds.TryGetValue(name, out var sourceId) || string.IsNullOrWhiteSpace(sourceId) ||
                !manifest.DatabaseIds.TryGetValue(name, out var databaseId) || string.IsNullOrWhiteSpace(databaseId))
                throw new InvalidOperationException($"The Notion workspace is missing the '{name}' data source.");

            using var source = await SendAsync(token, HttpMethod.Get, $"data_sources/{sourceId}", null, cancellationToken);
            var properties = source.RootElement.GetProperty("properties");
            foreach (var property in GetDatabaseSpec(name).PropertyTypes)
            {
                if (!properties.TryGetProperty(property.Key, out var actual) ||
                    !actual.TryGetProperty("type", out var type) ||
                    !string.Equals(type.GetString(), property.Value, StringComparison.Ordinal))
                    throw new InvalidOperationException($"Notion did not confirm the required '{property.Key}' property on '{name}'.");
            }

            foreach (var relation in GetRelations().Where(item => item.Source == name))
            {
                if (!properties.TryGetProperty(relation.Name, out var actual) || !RelationTargets(actual, manifest.DataSourceIds[relation.Target]))
                    throw new InvalidOperationException($"Notion did not confirm the '{relation.Name}' relation on '{name}'.");
            }
        }

        var sessions = await ReadPropertiesAsync(token, manifest.DataSourceIds[NotionWorkspaceManifest.Sessions], cancellationToken);
        if (!sessions.TryGetProperty("Allocations", out var sessionAllocations) ||
            !RelationTargets(sessionAllocations, manifest.DataSourceIds[NotionWorkspaceManifest.Allocations]))
            throw new InvalidOperationException("Notion did not confirm the reverse Sessions to Allocations relation.");
    }

    private async Task<JsonElement> ReadPropertiesAsync(string token, string sourceId, CancellationToken cancellationToken)
    {
        using var source = await SendAsync(token, HttpMethod.Get, $"data_sources/{sourceId}", null, cancellationToken);
        return source.RootElement.GetProperty("properties").Clone();
    }

    private static bool RelationTargets(JsonElement property, string targetId) =>
        property.TryGetProperty("type", out var type) && type.GetString() == "relation" &&
        property.TryGetProperty("relation", out var relation) &&
        relation.TryGetProperty("data_source_id", out var target) &&
        string.Equals(target.GetString(), targetId, StringComparison.Ordinal);

    private async Task<JsonDocument> SendAsync(string token, HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request, cancellationToken);
        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var message = content;
            try
            {
                var root = JsonDocument.Parse(content).RootElement;
                if (root.TryGetProperty("message", out var value)) message = value.GetString() ?? content;
            }
            catch { }
            throw new HttpRequestException($"Notion ({(int)response.StatusCode}): {message}", null, response.StatusCode);
        }
        return JsonDocument.Parse(content);
    }

    private static string RequiredId(JsonElement item, string property) =>
        item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw new InvalidOperationException($"Notion did not return '{property}'.");

    private static string ReadRichText(JsonElement item, string property)
    {
        if (!item.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.Array) return "";
        return string.Concat(value.EnumerateArray().Select(part =>
            part.TryGetProperty("plain_text", out var plain) ? plain.GetString() :
            part.TryGetProperty("text", out var text) && text.TryGetProperty("content", out var content) ? content.GetString() : ""));
    }

    private static string GetMarker(NotionWorkspaceManifest manifest, string name) =>
        $"{SchemaMarker}; version={NotionWorkspaceManifest.CurrentCoreSchemaVersion}; setup={manifest.ProvisioningId}; source={name}";

    private static IReadOnlyList<RelationSpec> GetRelations() =>
    [
        new(NotionWorkspaceManifest.Assignments, "Task", NotionWorkspaceManifest.Tasks, "Task Assignments"),
        new(NotionWorkspaceManifest.Assignments, "Project", NotionWorkspaceManifest.Projects, "Task Assignments"),
        new(NotionWorkspaceManifest.Tasks, "Subtasks", NotionWorkspaceManifest.Tasks, "Parent Task"),
        new(NotionWorkspaceManifest.Allocations, "Session", NotionWorkspaceManifest.Sessions, "Allocations"),
        new(NotionWorkspaceManifest.Allocations, "Task Assignment", NotionWorkspaceManifest.Assignments, "Pomodoro Allocations"),
        new(NotionWorkspaceManifest.Allocations, "Project", NotionWorkspaceManifest.Projects, "Pomodoro Allocations")
    ];

    internal static IReadOnlyList<DatabaseSpec> CoreDatabaseSpecs =>
        CoreNames.Select(GetDatabaseSpec).ToList();

    internal static DatabaseSpec GetDatabaseSpec(string name) => name switch
    {
        NotionWorkspaceManifest.Projects => new("Projects", Properties(("Name", Title()), ("Archived", Checkbox())), Types(("Name", "title"), ("Archived", "checkbox"))),
        NotionWorkspaceManifest.Tasks => new("Tasks", Properties(("Name", Title()), ("Status", Select(("Not Started", "gray"), ("In Progress", "blue"), ("Done", "green"), ("Cancelled", "red")))), Types(("Name", "title"), ("Status", "select"), ("Subtasks", "relation"))),
        NotionWorkspaceManifest.Assignments => new("Task Assignments", Properties(
            ("Name", Title()),
            ("Status", Select(("Not Started", "gray"), ("In Progress", "blue"), ("Done", "green"), ("Cancelled", "red"))),
            ("Data Mode", Select(("Test", "yellow"), ("Live", "green"))),
            ("Archived", Checkbox()),
            ("Planned Start", Date()),
            ("Due Date", Date())), Types(("Name", "title"), ("Status", "select"), ("Data Mode", "select"), ("Archived", "checkbox"), ("Planned Start", "date"), ("Due Date", "date"), ("Task", "relation"), ("Project", "relation"))),
        NotionWorkspaceManifest.Sessions => new("Sessions", Properties(
            ("Name", Title()),
            ("Session Type", Select(("Pomodoro Focus", "blue"), ("Pomodoro Break", "green"))),
            ("Status", Select(("Running", "yellow"), ("Completed", "green"), ("Voided", "red"), ("Interrupted", "orange"))),
            ("Data Mode", Select(("Test", "yellow"), ("Live", "green"))),
            ("isTest", Checkbox()),
            ("Started At", Date()),
            ("Ended At", Date()),
            ("Goal minutes", Number()),
            ("Planned Minutes", Number()),
            ("Active minutes", Number()),
            ("Time Zone", RichText()),
            ("Data Check", Formula("if(empty(prop(\"Ended At\")), \"PENDING\", if(prop(\"Ended At\") >= prop(\"Started At\"), \"✅\", \"INVALID\"))")),
            ("Time Validation", Formula("if(prop(\"Active minutes\") >= prop(\"Goal minutes\"), \"✅\", \"SHORT\")"))),
            Types(("Name", "title"), ("Session Type", "select"), ("Status", "select"), ("Data Mode", "select"), ("isTest", "checkbox"), ("Started At", "date"), ("Ended At", "date"), ("Goal minutes", "number"), ("Planned Minutes", "number"), ("Active minutes", "number"), ("Time Zone", "rich_text"), ("Data Check", "formula"), ("Time Validation", "formula"), ("Allocations", "relation"))),
        NotionWorkspaceManifest.Allocations => new("Session Allocations", Properties(
            ("Name", Title()),
            ("Allocation Kind", Select(("Focus", "blue"), ("Break", "green"))),
            ("Minutes", Number()),
            ("Data Mode", Select(("Test", "yellow"), ("Live", "green"))),
            ("Verification", Select(("Pending", "yellow"), ("Verified", "green"))),
            ("Validation State", Formula("if(prop(\"Minutes\") > 0, \"VALID\", \"INVALID\")"))),
            Types(("Name", "title"), ("Allocation Kind", "select"), ("Minutes", "number"), ("Data Mode", "select"), ("Verification", "select"), ("Validation State", "formula"), ("Session", "relation"), ("Task Assignment", "relation"), ("Project", "relation"))),
        _ => throw new InvalidOperationException($"Unknown Notion core data source '{name}'.")
    };

    private static Dictionary<string, object?> Properties(params (string Name, object Value)[] properties) =>
        properties.ToDictionary(item => item.Name, item => (object?)item.Value, StringComparer.Ordinal);

    private static Dictionary<string, string> Types(params (string Name, string Type)[] properties) =>
        properties.ToDictionary(item => item.Name, item => item.Type, StringComparer.Ordinal);

    private static object Title() => new Dictionary<string, object?> { ["title"] = new Dictionary<string, object?>() };
    private static object Checkbox() => new Dictionary<string, object?> { ["checkbox"] = new Dictionary<string, object?>() };
    private static object Date() => new Dictionary<string, object?> { ["date"] = new Dictionary<string, object?>() };
    private static object Number() => new Dictionary<string, object?> { ["number"] = new { format = "number" } };
    private static object RichText() => new Dictionary<string, object?> { ["rich_text"] = new Dictionary<string, object?>() };
    private static object Formula(string expression) => new { formula = new { expression } };
    private static object Select(params (string Name, string Color)[] options) => new
    {
        select = new
        {
            options = options.Select(option => new { name = option.Name, color = option.Color }).ToArray()
        }
    };

    public void Dispose() => _http.Dispose();

    internal sealed record DatabaseSpec(
        string Title,
        Dictionary<string, object?> Properties,
        Dictionary<string, string> PropertyTypes,
        IReadOnlyList<ViewSpec>? views = null)
    {
        public IReadOnlyList<ViewSpec> Views { get; } = views ?? [];
    }
    internal sealed record ViewSpec(string Name, string Type);
    private sealed record RelationSpec(string Source, string Name, string Target, string SyncedName)
    {
        public string Key => $"{Source}.{Name}->{Target}";
    }
}
