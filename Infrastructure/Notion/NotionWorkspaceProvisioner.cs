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

        await VerifyDestinationParentAsync(token, manifest.ProvisionParentPageId, cancellationToken);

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
        var parent = ParentPayload(manifest.ProvisionParentPageId);
        var body = new Dictionary<string, object?>
        {
            ["parent"] = parent,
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
        AssertDatabaseUnderDestination(database.RootElement, manifest.ProvisionParentPageId);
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

            if (ScopedParentPageId(manifest.ProvisionParentPageId) is not null)
            {
                using var database = await SendAsync(token, HttpMethod.Get, $"databases/{databaseId}", null, cancellationToken);
                AssertDatabaseUnderDestination(database.RootElement, manifest.ProvisionParentPageId);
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

    // Destination scope helpers: when the configured parent page ID is present,
    // every database is created under that page and every verify/recovery step
    // re-checks the parent before touching anything. Root provisioning keeps the
    // existing workspace-scoped behavior unchanged.
    internal static string? ScopedParentPageId(string? configuredParentPageId)
    {
        if (string.IsNullOrWhiteSpace(configuredParentPageId)) return null;
        return NormalizePageId(configuredParentPageId);
    }

    internal static object ParentPayload(string? configuredParentPageId)
    {
        var scopedParent = ScopedParentPageId(configuredParentPageId);
        return scopedParent is null
            ? new { type = "workspace", workspace = true }
            : new { type = "page_id", page_id = scopedParent };
    }

    private static void AssertDatabaseUnderDestination(JsonElement database, string? configuredParentPageId)
    {
        var scopedParent = ScopedParentPageId(configuredParentPageId);
        if (scopedParent is null) return;
        if (!database.TryGetProperty("parent", out var parent) ||
            !parent.TryGetProperty("type", out var parentType) || parentType.GetString() != "page_id" ||
            !parent.TryGetProperty("page_id", out var parentPage) ||
            !string.Equals(parentPage.GetString(), scopedParent, StringComparison.Ordinal))
            throw new InvalidOperationException("A Notion database is not under the configured destination parent page. Setup stopped to prevent writing outside the approved destination.");
    }

    private static string NormalizePageId(string pageId)
    {
        var compact = pageId.Trim().Replace("-", "").ToLowerInvariant();
        if (compact.Length != 32 || !compact.All(Uri.IsHexDigit))
            throw new InvalidOperationException("The configured Notion destination parent page ID is invalid. Setup stopped without creating anything.");
        return $"{compact[..8]}-{compact[8..12]}-{compact[12..16]}-{compact[16..20]}-{compact[20..]}";
    }

    private async Task<string> VerifyDestinationParentAsync(
        string token,
        string? configuredParentPageId,
        CancellationToken cancellationToken)
    {
        var scopedParent = ScopedParentPageId(configuredParentPageId);
        if (scopedParent is null) return "";
        try
        {
            using var page = await SendAsync(token, HttpMethod.Get, $"pages/{scopedParent}", null, cancellationToken);
            if (!string.Equals(RequiredId(page.RootElement, "id"), scopedParent, StringComparison.Ordinal))
                throw new InvalidOperationException("The configured destination parent page did not confirm its identity. Setup stopped without creating anything.");
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("The configured destination parent page is not accessible with the current connection. Setup stopped without creating anything.");
        }
        return scopedParent;
    }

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

    public async Task ProvisionFromSchemaAsync(
        string token,
        NotionSchemaDefinition schema,
        NotionSchemaManifest manifest,
        Action<NotionSchemaManifest> saveCheckpoint,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(saveCheckpoint);
        ValidateSchema(schema);
        ValidateSchemaManifest(manifest);
        if (manifest.IsReady)
        {
            await VerifyFromSchemaAsync(token, schema, manifest, cancellationToken);
            return;
        }
        if (manifest.SchemaVersion.Length > 0 &&
            !string.Equals(manifest.SchemaVersion, schema.SchemaVersion, StringComparison.Ordinal))
            throw new InvalidOperationException("The saved workspace manifest was built from a different schema draft version.");

        if (string.IsNullOrWhiteSpace(manifest.ProvisioningId))
        {
            manifest.ProvisioningId = Guid.NewGuid().ToString("N");
            manifest.SchemaVersion = schema.SchemaVersion;
            saveCheckpoint(manifest.Copy());
        }

        await VerifyDestinationParentAsync(token, manifest.ProvisionParentPageId, cancellationToken);

        if (!string.IsNullOrWhiteSpace(manifest.PendingSourceName))
        {
            var recoveredSource = await FindPendingSchemaSourceAsync(token, schema, manifest, manifest.PendingSourceName, cancellationToken);
            if (recoveredSource is null)
                throw new InvalidOperationException($"A database creation for '{manifest.PendingSourceName}' may have completed in Notion, but it could not be confirmed. Setup paused to avoid creating a duplicate.");
            RecordSource(manifest, manifest.PendingSourceName, recoveredSource.Value.DatabaseId, recoveredSource.Value.DataSourceId);
            manifest.PendingSourceName = null;
            saveCheckpoint(manifest.Copy());
        }

        foreach (var source in schema.Sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!source.Provision)
            {
                RecordSkip(manifest, $"source:{source.Name}", $"Status '{source.Status}': not provisioned by default until the missing export part is approved.");
                continue;
            }
            if (manifest.SourceIds.ContainsKey(source.Name)) continue;
            manifest.PendingSourceName = source.Name;
            saveCheckpoint(manifest.Copy());
            var created = await CreateSchemaSourceAsync(token, schema, manifest, source.Name, cancellationToken);
            RecordSource(manifest, source.Name, created.DatabaseId, created.DataSourceId);
            manifest.PendingSourceName = null;
            saveCheckpoint(manifest.Copy());
        }

        foreach (var (source, relation) in schema.Sources.SelectMany(s =>
            s.Relations.Where(relation => relation.IsFact).Select(relation => (s, relation))))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!source.Provision || !schema.Sources.Any(item => item.Name == relation.Target && item.Provision))
            {
                RecordSkip(manifest, $"relation:{source.Name}.{relation.Property}->{relation.Target}",
                    "Fail-closed: the relation target is PENDING_EXPORT and does not exist yet; no relation is created.");
                continue;
            }
            await EnsureSchemaRelationAsync(token, schema, manifest, source.Name, relation, saveCheckpoint, cancellationToken);
        }

        foreach (var source in schema.Sources)
        {
            if (!source.Provision) continue;
            foreach (var view in source.Views)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!view.Provision)
                {
                    RecordSkip(manifest, $"view:{source.Name}/{view.Name}",
                        "Status 'PENDING_EXPORT': view filters/sorts are unknown; only default views are provisioned by default.");
                    continue;
                }
                await EnsureSchemaViewAsync(token, schema, manifest, source.Name, view, saveCheckpoint, cancellationToken);
            }
        }

        await VerifyFromSchemaAsync(token, schema, manifest, cancellationToken);
        manifest.IsReady = true;
        saveCheckpoint(manifest.Copy());
    }

    private static void RecordSource(NotionSchemaManifest manifest, string name, string databaseId, string dataSourceId)
    {
        manifest.DatabaseIds[name] = databaseId;
        manifest.SourceIds[name] = dataSourceId;
    }

    private static void RecordSkip(NotionSchemaManifest manifest, string key, string reason) =>
        manifest.SkippedItems[key] = reason;

    private static void ValidateSchema(NotionSchemaDefinition schema)
    {
        if (schema.DataSourceCount != 29 || schema.ViewCount != 82 || schema.RelationCount != 99)
            throw new InvalidOperationException("The schema draft must define 29 data sources, 82 views and 99 relations; the target may never shrink.");
        if (schema.Sources.Sum(source => source.Views.Count) != schema.ViewCount ||
            schema.Sources.Sum(source => source.TargetRelationCount) != schema.RelationCount)
            throw new InvalidOperationException("The schema draft counts do not match its per-source entries.");
    }

    private static void ValidateSchemaManifest(NotionSchemaManifest manifest)
    {
        if (string.IsNullOrWhiteSpace(manifest.GoogleSubject) || string.IsNullOrWhiteSpace(manifest.WorkspaceId))
            throw new InvalidOperationException("Google account and Notion workspace identity are required before workspace setup.");
    }

    private async Task<(string DatabaseId, string DataSourceId)> CreateSchemaSourceAsync(
        string token,
        NotionSchemaDefinition schema,
        NotionSchemaManifest manifest,
        string name,
        CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object?>
        {
            ["parent"] = ParentPayload(manifest.ProvisionParentPageId),
            ["title"] = new[] { new { type = "text", text = new { content = name } } },
            ["description"] = new[] { new { type = "text", text = new { content = SchemaMarkerFor(schema, manifest, name) } } },
            ["is_inline"] = false,
            ["initial_data_source"] = new { properties = Properties(("Name", Title())) }
        };

        using var response = await SendAsync(token, HttpMethod.Post, "databases", body, cancellationToken);
        var root = response.RootElement;
        var databaseId = RequiredId(root, "id");
        var dataSources = root.GetProperty("data_sources");
        if (dataSources.ValueKind != JsonValueKind.Array || dataSources.GetArrayLength() == 0)
            throw new InvalidOperationException("Notion created a database without returning its data source ID.");
        return (databaseId, RequiredId(dataSources[0], "id"));
    }

    private async Task<(string DatabaseId, string DataSourceId)?> FindPendingSchemaSourceAsync(
        string token,
        NotionSchemaDefinition schema,
        NotionSchemaManifest manifest,
        string name,
        CancellationToken cancellationToken)
    {
        var marker = SchemaMarkerFor(schema, manifest, name);
        JsonElement? match = null;
        string? cursor = null;
        while (true)
        {
            var body = new Dictionary<string, object?>
            {
                ["query"] = name,
                ["filter"] = new { property = "object", value = "data_source" },
                ["page_size"] = 100
            };
            if (cursor is not null) body["start_cursor"] = cursor;
            using var search = await SendAsync(token, HttpMethod.Post, "search", body, cancellationToken);
            foreach (var item in search.RootElement.GetProperty("results").EnumerateArray())
            {
                if (item.TryGetProperty("object", out var objectType) && objectType.GetString() == "data_source" &&
                    string.Equals(ReadRichText(item, "title"), name, StringComparison.Ordinal) &&
                    ReadRichText(item, "description").Contains(marker, StringComparison.Ordinal))
                {
                    if (match is not null) throw new InvalidOperationException("More than one Notion data source has this setup marker. Setup paused to prevent choosing the wrong database.");
                    match = item.Clone();
                }
            }
            if (!search.RootElement.TryGetProperty("has_more", out var hasMore) || hasMore.ValueKind != JsonValueKind.True) break;
            if (!search.RootElement.TryGetProperty("next_cursor", out var nextCursor) || nextCursor.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(nextCursor.GetString()))
                throw new InvalidOperationException("Notion returned an incomplete recovery search. Setup paused to avoid creating a duplicate.");
            cursor = nextCursor.GetString();
        }
        if (match is null) return null;

        var dataSourceId = RequiredId(match.Value, "id");
        if (!match.Value.TryGetProperty("parent", out var parent) ||
            !parent.TryGetProperty("database_id", out var parentDatabaseId) || parentDatabaseId.ValueKind != JsonValueKind.String)
            throw new InvalidOperationException("Notion did not return the parent database for the recovered data source.");
        var databaseId = parentDatabaseId.GetString()!;
        using var database = await SendAsync(token, HttpMethod.Get, $"databases/{databaseId}", null, cancellationToken);
        AssertDatabaseUnderDestination(database.RootElement, manifest.ProvisionParentPageId);
        return (databaseId, dataSourceId);
    }

    private async Task EnsureSchemaRelationAsync(
        string token,
        NotionSchemaDefinition schema,
        NotionSchemaManifest manifest,
        string sourceName,
        SchemaRelation relation,
        Action<NotionSchemaManifest> saveCheckpoint,
        CancellationToken cancellationToken)
    {
        var relationKey = $"{sourceName}.{relation.Property}->{relation.Target}";
        var sourceId = manifest.SourceIds[sourceName];
        var targetId = manifest.SourceIds[relation.Target];
        using var current = await SendAsync(token, HttpMethod.Get, $"data_sources/{sourceId}", null, cancellationToken);
        var properties = current.RootElement.GetProperty("properties");
        if (properties.TryGetProperty(relation.Property, out var existing))
        {
            if (!RelationTargets(existing, targetId))
                throw new InvalidOperationException($"The Notion property '{relation.Property}' already exists with a different type or target. Setup stopped without overwriting it.");
            if (string.Equals(manifest.PendingRelationKey, relationKey, StringComparison.Ordinal))
            {
                manifest.PendingRelationKey = null;
                saveCheckpoint(manifest.Copy());
            }
            return;
        }

        manifest.PendingRelationKey = relationKey;
        saveCheckpoint(manifest.Copy());
        var relationProperty = new Dictionary<string, object?>
        {
            ["relation"] = new
            {
                data_source_id = targetId,
                type = "dual_property",
                dual_property = new { synced_property_name = relation.SyncedProperty }
            }
        };
        var update = new { properties = new Dictionary<string, object?> { [relation.Property] = relationProperty } };
        using (await SendAsync(token, HttpMethod.Patch, $"data_sources/{sourceId}", update, cancellationToken)) { }

        using var confirmed = await SendAsync(token, HttpMethod.Get, $"data_sources/{sourceId}", null, cancellationToken);
        if (!confirmed.RootElement.GetProperty("properties").TryGetProperty(relation.Property, out var saved) ||
            !RelationTargets(saved, targetId))
            throw new InvalidOperationException($"Notion did not confirm the '{relation.Property}' relation target.");
        manifest.PendingRelationKey = null;
        saveCheckpoint(manifest.Copy());
    }

    private async Task EnsureSchemaViewAsync(
        string token,
        NotionSchemaDefinition schema,
        NotionSchemaManifest manifest,
        string sourceName,
        SchemaView view,
        Action<NotionSchemaManifest> saveCheckpoint,
        CancellationToken cancellationToken)
    {
        var viewKey = NotionSchemaManifest.ViewKey(sourceName, view.Name);
        var sourceId = manifest.SourceIds[sourceName];
        if (manifest.ViewIds.ContainsKey(viewKey)) return;

        if (view.MapsToDefaultView)
        {
            var views = await ListViewsAsync(token, sourceId, cancellationToken);
            var defaultView = views.Cast<JsonElement?>().FirstOrDefault(item => TypeOf(item!.Value) == "table");
            if (defaultView is null)
                throw new InvalidOperationException($"Notion did not return a default table view for '{sourceName}' to map '{view.Name}' onto.");
            manifest.ViewIds[viewKey] = RequiredId(defaultView.Value, "id");
            saveCheckpoint(manifest.Copy());
            return;
        }

        if (string.Equals(manifest.PendingViewKey, viewKey, StringComparison.Ordinal))
        {
            var pending = (await ListViewsAsync(token, sourceId, cancellationToken))
                .Where(item => string.Equals(ReadRichText(item, "name"), view.Name, StringComparison.Ordinal))
                .Cast<JsonElement?>()
                .ToList();
            if (pending.Count > 1)
                throw new InvalidOperationException($"More than one Notion view named '{view.Name}' exists on '{sourceName}'. Setup paused to avoid a duplicate view.");
            if (pending.Count == 1)
            {
                manifest.ViewIds[viewKey] = RequiredId(pending[0]!.Value, "id");
                manifest.PendingViewKey = null;
                saveCheckpoint(manifest.Copy());
                return;
            }
            manifest.PendingViewKey = null;
            saveCheckpoint(manifest.Copy());
        }

        var expectedType = view.OfficialType ?? view.ReportedType;
        manifest.PendingViewKey = viewKey;
        saveCheckpoint(manifest.Copy());
        var createBody = new Dictionary<string, object?> { ["name"] = view.Name, ["type"] = expectedType };
        using (await SendAsync(token, HttpMethod.Post, $"data_sources/{sourceId}/views", createBody, cancellationToken)) { }

        var confirmedViews = (await ListViewsAsync(token, sourceId, cancellationToken))
            .Where(item => string.Equals(ReadRichText(item, "name"), view.Name, StringComparison.Ordinal) &&
                string.Equals(TypeOf(item), expectedType, StringComparison.Ordinal))
            .ToList();
        if (confirmedViews.Count != 1)
            throw new InvalidOperationException($"Notion did not confirm the '{view.Name}' view on '{sourceName}'.");
        manifest.ViewIds[viewKey] = RequiredId(confirmedViews[0], "id");
        manifest.PendingViewKey = null;
        saveCheckpoint(manifest.Copy());
    }

    private async Task<List<JsonElement>> ListViewsAsync(string token, string sourceId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(token, HttpMethod.Get, $"data_sources/{sourceId}/views", null, cancellationToken);
        var results = response.RootElement.GetProperty("results");
        if (results.ValueKind != JsonValueKind.Array) return [];
        return results.EnumerateArray().Select(item => item.Clone()).ToList();
    }

    private static string? TypeOf(JsonElement view) =>
        view.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String ? type.GetString() : null;

    private async Task VerifyFromSchemaAsync(
        string token,
        NotionSchemaDefinition schema,
        NotionSchemaManifest manifest,
        CancellationToken cancellationToken)
    {
        if (manifest.SourceIds.Count != schema.ProvisionedSourceCount || manifest.ViewIds.Count != schema.ProvisionedViewCount)
            throw new InvalidOperationException("The workspace manifest does not yet record every provisioned data source and view.");

        foreach (var source in schema.Sources.Where(item => item.Provision))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!manifest.SourceIds.TryGetValue(source.Name, out var sourceId) || string.IsNullOrWhiteSpace(sourceId))
                throw new InvalidOperationException($"The Notion workspace is missing the '{source.Name}' data source.");
            using var current = await SendAsync(token, HttpMethod.Get, $"data_sources/{sourceId}", null, cancellationToken);
            var properties = current.RootElement.GetProperty("properties");
            foreach (var relation in source.Relations.Where(item => item.IsFact &&
                schema.Sources.Any(target => target.Name == item.Target && target.Provision)))
            {
                if (!properties.TryGetProperty(relation.Property, out var actual) ||
                    !RelationTargets(actual, manifest.SourceIds[relation.Target]))
                    throw new InvalidOperationException($"Notion did not confirm the '{relation.Property}' relation on '{source.Name}'.");
            }

            var views = await ListViewsAsync(token, sourceId, cancellationToken);
            foreach (var view in source.Views.Where(item => item.Provision))
            {
                var viewKey = NotionSchemaManifest.ViewKey(source.Name, view.Name);
                if (!manifest.ViewIds.TryGetValue(viewKey, out var viewId) || string.IsNullOrWhiteSpace(viewId))
                    throw new InvalidOperationException($"The workspace manifest is missing the '{view.Name}' view on '{source.Name}'.");
                var recorded = views.Where(item =>
                    string.Equals(RequiredId(item, "id"), viewId, StringComparison.Ordinal))
                    .Cast<JsonElement?>()
                    .FirstOrDefault();
                if (recorded is null)
                    throw new InvalidOperationException($"Notion did not confirm the '{view.Name}' view on '{source.Name}'.");
                var expectedType = view.OfficialType ?? view.ReportedType;
                if (!string.Equals(TypeOf(recorded.Value), expectedType, StringComparison.Ordinal))
                    throw new InvalidOperationException($"The '{view.Name}' view on '{source.Name}' has an unexpected type.");
            }
        }
    }

    private static string SchemaMarkerFor(NotionSchemaDefinition schema, NotionSchemaManifest manifest, string name) =>
        $"{SchemaMarker}; schema={schema.SchemaVersion}; setup={manifest.ProvisioningId}; source={name}";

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
