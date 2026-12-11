using System.Net;
using System.Text;
using NotionPomodoro.Infrastructure.Notion;
using Xunit;

namespace NotionPomodoro.Tests.Provisioning;

public sealed class NotionWorkspaceProvisionerTests : IDisposable
{
    private readonly FakeNotionApi _api = new("user-a");

    public void Dispose() => _api.Dispose();

    private NotionWorkspaceProvisioner CreateProvisioner() => new(new HttpClient(_api) { BaseAddress = new Uri("https://api.notion.com/v1/") });

    private static NotionWorkspaceManifest Manifest(string subject = "subject-a", string workspace = "workspace-a") =>
        new() { GoogleSubject = subject, WorkspaceId = workspace };

    [Fact]
    public async Task Provision_CreatesAllFiveCoreDatabases()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        Assert.True(manifest.IsCoreReady);
        Assert.Equal(5, manifest.DatabaseIds.Count);
        Assert.Equal(5, manifest.DataSourceIds.Count);
        Assert.Equal(5, _api.DatabaseCreates);
    }

    [Fact]
    public async Task Provision_DatabasesAreCreatedInUsersPrivateWorkspace()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        Assert.All(_api.DatabaseCreateBodies, body =>
        {
            Assert.Equal("workspace", body.GetProperty("parent").GetProperty("type").GetString());
            Assert.Equal(true, body.GetProperty("parent").GetProperty("workspace").GetBoolean());
        });
    }

    [Fact]
    public async Task Provision_CreatesExactlySixRelations()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        Assert.Equal(6, _api.RelationUpdates);
    }

    [Fact]
    public async Task Provision_CreatesNoUserRows()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        Assert.DoesNotContain(_api.Requests, request => request.Path.EndsWith("/pages", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Provision_CheckpointsStayBoundToAccountAndWorkspace()
    {
        var manifest = Manifest();
        var checkpoints = new List<NotionWorkspaceManifest>();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, checkpoint => checkpoints.Add(checkpoint));
        Assert.True(checkpoints.Count >= 10);
        Assert.All(checkpoints, checkpoint =>
        {
            Assert.Equal("subject-a", checkpoint.GoogleSubject);
            Assert.Equal("workspace-a", checkpoint.WorkspaceId);
        });
    }

    [Fact]
    public async Task Provision_AssignsConnectionOwnedIds()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        Assert.All(manifest.DataSourceIds.Values, id => Assert.StartsWith("source-user-a-", id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Provision_IsIdempotentOnRerun()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        var databasesBefore = _api.DatabaseCreates;
        var relationsBefore = _api.RelationUpdates;
        await provisioner.ProvisionCoreAsync("token", manifest, _ => throw new InvalidOperationException("A ready workspace must not checkpoint."));
        Assert.Equal(databasesBefore, _api.DatabaseCreates);
        Assert.Equal(relationsBefore, _api.RelationUpdates);
    }

    [Fact]
    public async Task Provision_KeepsAccountsIsolated()
    {
        var manifestA = Manifest("subject-a", "workspace-a");
        var manifestB = Manifest("subject-b", "workspace-b");
        _api.SwitchOwner("user-b");
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token-a", manifestA, _ => { });
        _api.SwitchOwner("user-b");
        await provisioner.ProvisionCoreAsync("token-b", manifestB, _ => { });
        Assert.True(manifestA.IsCoreReady && manifestB.IsCoreReady);
        Assert.Empty(manifestA.DataSourceIds.Values.Intersect(manifestB.DataSourceIds.Values));
    }

    [Fact]
    public async Task Provision_RecordsPendingDatabaseBeforeCreate()
    {
        var manifest = Manifest();
        var checkpoints = new List<NotionWorkspaceManifest>();
        using var provisioner = CreateProvisioner();
        var first = true;
        await provisioner.ProvisionCoreAsync("token", manifest, checkpoint =>
        {
            if (first && checkpoint.PendingDatabaseName is not null)
            {
                first = false;
                Assert.Equal(NotionWorkspaceManifest.Projects, checkpoint.PendingDatabaseName);
            }
            checkpoints.Add(checkpoint);
        });
        Assert.False(first);
    }

    [Fact]
    public async Task Provision_RecoversAfterLostCreateResponse_WithoutDuplicates()
    {
        var manifest = Manifest("subject-r", "workspace-r");
        _api.DropFirstCreateResponse = true;
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
        Assert.Equal(NotionWorkspaceManifest.Projects, manifest.PendingDatabaseName);
        Assert.Equal(1, _api.DatabaseCreates);

        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        Assert.True(manifest.IsCoreReady);
        Assert.Equal(5, _api.DatabaseCreates);
    }

    [Fact]
    public async Task Provision_RecoverySearch_UsesDataSourceFilter()
    {
        var manifest = Manifest("subject-r", "workspace-r");
        _api.DropFirstCreateResponse = true;
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        Assert.All(_api.SearchBodies, body =>
            Assert.Equal("data_source", body.GetProperty("filter").GetProperty("value").GetString()));
    }

    [Fact]
    public async Task Provision_PausesWhenMultipleMarkerMatchesExist()
    {
        var manifest = Manifest("subject-dup", "workspace-dup");
        _api.DropFirstCreateResponse = true;
        _api.DuplicateMarkerMatch = true;
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
        Assert.Contains("More than one", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Provision_RejectsManifestWithoutAccountIdentity()
    {
        var manifest = new NotionWorkspaceManifest();
        using var provisioner = CreateProvisioner();
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
        Assert.Contains("identity", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Provision_RejectsManifestWithUnknownDatabaseNames()
    {
        var manifest = Manifest();
        manifest.DataSourceIds["Unknown"] = "x";
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
    }

    [Fact]
    public async Task Provision_FailsWhenReadbackPropertyTypeMismatches()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        _api.Schemas[manifest.DataSourceIds[NotionWorkspaceManifest.Sessions]]["Status"] =
            FakeNotionApi.Property("Status", "rich_text");
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
        Assert.Contains("'Status'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Provision_FailsWhenRelationTargetMismatches()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        _api.Schemas[manifest.DataSourceIds[NotionWorkspaceManifest.Allocations]]["Session"] =
            FakeNotionApi.Relation("Session", "wrong-target", "Allocations");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
    }

    [Fact]
    public async Task Provision_ConfirmsReverseSessionsAllocationsRelation()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        var sessions = _api.Schemas[manifest.DataSourceIds[NotionWorkspaceManifest.Sessions]];
        Assert.True(sessions.ContainsKey("Allocations"));
        Assert.Equal(manifest.DataSourceIds[NotionWorkspaceManifest.Allocations],
            System.Text.Json.JsonSerializer.SerializeToElement(sessions["Allocations"])!.GetProperty("relation").GetProperty("data_source_id").GetString());
    }

    [Fact]
    public async Task Provision_ClearsPendingRelationCheckpointAfterConfirm()
    {
        var manifest = Manifest();
        var sawPendingRelation = false;
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, checkpoint =>
        {
            if (checkpoint.PendingRelation is not null) sawPendingRelation = true;
        });
        Assert.True(sawPendingRelation);
        Assert.True(manifest.IsCoreReady);
        Assert.Null(manifest.PendingRelation);
        Assert.Equal(NotionWorkspaceManifest.CurrentCoreSchemaVersion, manifest.CoreSchemaVersion);
    }

    [Fact]
    public async Task Provision_MarkerIncludesVersionSetupAndSource()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        Assert.All(_api.DatabaseCreateBodies, body =>
        {
            var description = string.Concat(body.GetProperty("description").EnumerateArray().Select(part =>
                part.GetProperty("text").GetProperty("content").GetString()));
            Assert.Contains("app-core-v1", description, StringComparison.Ordinal);
            Assert.Contains(manifest.ProvisioningId, description, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Provision_RejectsUnknownCoreDatabaseName()
    {
        var manifest = Manifest();
        manifest.DataSourceIds["Unknown"] = "x";
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
    }
}

/// <summary>In-memory fake of the small Notion API surface the provisioner uses.</summary>
public sealed class FakeNotionApi : HttpMessageHandler
{
    private string _owner;
    private int _nextId;
    private bool _droppedCreateResponse;
    private bool _droppedViewCreateResponse;
    private readonly Dictionary<string, string> _databases = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _databaseParent = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _descriptions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, (string Name, string Type)>> _views = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _defaultViewIds = new(StringComparer.Ordinal);

    public FakeNotionApi(string owner) => _owner = owner;

    public string Owner => _owner;
    public bool DropFirstCreateResponse { get; set; }
    public bool DropFirstViewResponse { get; set; }
    public bool DuplicateMarkerMatch { get; set; }
    public int DatabaseCreates { get; private set; }
    public int RelationUpdates { get; private set; }
    public int ViewCreates { get; private set; }
    public IReadOnlyDictionary<string, string> DefaultViewIds => _defaultViewIds;
    public List<(HttpMethod Method, string Path, string Body)> Requests { get; } = [];
    public List<System.Text.Json.JsonElement> DatabaseCreateBodies { get; } = [];
    public List<System.Text.Json.JsonElement> SearchBodies { get; } = [];
    public Dictionary<string, Dictionary<string, object?>> Schemas { get; } = new(StringComparer.Ordinal);

    public void SwitchOwner(string owner) => _owner = owner;

    public void SimulateExtraView(string sourceId, string name, string type)
    {
        if (!_views.TryGetValue(sourceId, out var views)) return;
        views[$"view-{_owner}-{++_nextId}-extra"] = (name, type);
    }

    public static object Property(string name, string type) => new Dictionary<string, object?>
    {
        ["id"] = name == "Name" ? "title" : $"property-{name}",
        ["name"] = name,
        ["type"] = type,
        [type] = new Dictionary<string, object?>()
    };

    public static object Relation(string name, string targetId, string syncedName) => new Dictionary<string, object?>
    {
        ["id"] = $"relation-{name}",
        ["name"] = name,
        ["type"] = "relation",
        ["relation"] = new
        {
            data_source_id = targetId,
            type = "dual_property",
            dual_property = new { synced_property_name = syncedName }
        }
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var path = request.RequestUri!.AbsolutePath;
        Requests.Add((request.Method, path, body));

        if (request.Method == HttpMethod.Post && path.EndsWith("/databases", StringComparison.Ordinal))
            return CreateDatabase(body);
        if (request.Method == HttpMethod.Get && path.Contains("/databases/", StringComparison.Ordinal))
            return RetrieveDatabase(path);
        if (path.Contains("/data_sources/", StringComparison.Ordinal) && path.EndsWith("/views", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            return CreateView(path, body);
        if (path.Contains("/data_sources/", StringComparison.Ordinal) && path.EndsWith("/views", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
            return ListViews(path);
        if (path.Contains("/data_sources/", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
            return RetrieveDataSource(path);
        if (path.Contains("/data_sources/", StringComparison.Ordinal) && request.Method == HttpMethod.Patch)
            return UpdateDataSource(path, body);
        if (request.Method == HttpMethod.Post && path.EndsWith("/search", StringComparison.Ordinal))
            return Search(body);

        throw new InvalidOperationException($"Unexpected fake Notion request: {request.Method} {path}");
    }

    private HttpResponseMessage CreateDatabase(string body)
    {
        using var parsed = System.Text.Json.JsonDocument.Parse(body);
        var root = parsed.RootElement;
        DatabaseCreateBodies.Add(root.Clone());
        var title = root.GetProperty("title")[0].GetProperty("text").GetProperty("content").GetString()!;
        var description = string.Concat(root.GetProperty("description").EnumerateArray().Select(part =>
            part.GetProperty("text").GetProperty("content").GetString()));
        var databaseId = $"database-{_owner}-{++_nextId}";
        var dataSourceId = $"source-{_owner}-{_nextId}";
        var schema = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in root.GetProperty("initial_data_source").GetProperty("properties").EnumerateObject())
        {
            var definition = property.Value.EnumerateObject().Single();
            schema[property.Name] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["id"] = property.Name == "Name" ? "title" : $"property-{property.Name}",
                ["name"] = property.Name,
                ["type"] = definition.Name,
                [definition.Name] = definition.Value.Clone()
            };
        }

        Schemas[dataSourceId] = schema;
        _databases[dataSourceId] = title;
        _databaseParent[dataSourceId] = databaseId;
        _descriptions[dataSourceId] = description;
        var defaultViewId = $"view-{_owner}-{_nextId}-default";
        _views[dataSourceId] = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
            { [defaultViewId] = ("Default view", "table") };
        _defaultViewIds[dataSourceId] = defaultViewId;
        DatabaseCreates++;
        if (DropFirstCreateResponse && !_droppedCreateResponse)
        {
            _droppedCreateResponse = true;
            return Json("""{"message":"simulated lost create response"}""", HttpStatusCode.ServiceUnavailable);
        }

        return Json($$"""{"id":"{{databaseId}}","data_sources":[{"id":"{{dataSourceId}}"}]}""");
    }

    private HttpResponseMessage RetrieveDatabase(string path)
    {
        var databaseId = path[(path.LastIndexOf('/') + 1)..];
        var dataSource = _databaseParent.FirstOrDefault(pair => pair.Value == databaseId);
        if (dataSource.Key is null) return Json("{}", HttpStatusCode.NotFound);
        return Json($$"""{"id":"{{databaseId}}","data_sources":[{"id":"{{dataSource.Key}}"}]}""");
    }

    private static string SourceIdFromViewsPath(string path)
    {
        var marker = "/data_sources/";
        var start = path.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        return path[start..^"/views".Length];
    }

    private HttpResponseMessage CreateView(string path, string body)
    {
        var sourceId = SourceIdFromViewsPath(path);
        if (!_views.TryGetValue(sourceId, out var views)) return Json("{}", HttpStatusCode.NotFound);
        using var parsed = System.Text.Json.JsonDocument.Parse(body);
        var name = parsed.RootElement.GetProperty("name").GetString()!;
        var type = parsed.RootElement.GetProperty("type").GetString()!;
        var viewId = $"view-{_owner}-{++_nextId}";
        views[viewId] = (name, type);
        ViewCreates++;
        if (DropFirstViewResponse && !_droppedViewCreateResponse)
        {
            _droppedViewCreateResponse = true;
            return Json("""{"message":"simulated lost view create response"}""", HttpStatusCode.ServiceUnavailable);
        }

        return Json($$"""{"id":"{{viewId}}","name":"{{name}}","type":"{{type}}"}""");
    }

    private HttpResponseMessage ListViews(string path)
    {
        var sourceId = SourceIdFromViewsPath(path);
        if (!_views.TryGetValue(sourceId, out var views)) return Json("{}", HttpStatusCode.NotFound);
        var results = views.Select(pair => new
        {
            id = pair.Key,
            name = new[] { new { plain_text = pair.Value.Name } },
            type = pair.Value.Type
        }).ToList();
        return Json(System.Text.Json.JsonSerializer.Serialize(new { results, has_more = false }));
    }

    private HttpResponseMessage RetrieveDataSource(string path)
    {
        var sourceId = path[(path.LastIndexOf('/') + 1)..];
        if (!Schemas.TryGetValue(sourceId, out var properties)) return Json("{}", HttpStatusCode.NotFound);
        return Json(System.Text.Json.JsonSerializer.Serialize(new { id = sourceId, properties }));
    }

    private HttpResponseMessage UpdateDataSource(string path, string body)
    {
        var sourceId = path[(path.LastIndexOf('/') + 1)..];
        if (!Schemas.TryGetValue(sourceId, out var schema)) return Json("{}", HttpStatusCode.NotFound);
        using var parsed = System.Text.Json.JsonDocument.Parse(body);
        foreach (var property in parsed.RootElement.GetProperty("properties").EnumerateObject())
        {
            var relation = property.Value.GetProperty("relation");
            var targetId = relation.GetProperty("data_source_id").GetString()!;
            var syncedName = relation.GetProperty("dual_property").GetProperty("synced_property_name").GetString()!;
            schema[property.Name] = Relation(property.Name, targetId, syncedName);
            if (Schemas.TryGetValue(targetId, out var targetSchema) && !targetSchema.ContainsKey(syncedName))
                targetSchema[syncedName] = Relation(syncedName, sourceId, property.Name);
            RelationUpdates++;
        }
        return Json("""{"object":"data_source"}""");
    }

    private HttpResponseMessage Search(string body)
    {
        using var parsed = System.Text.Json.JsonDocument.Parse(body);
        SearchBodies.Add(parsed.RootElement.Clone());
        var root = parsed.RootElement;
        if (root.GetProperty("filter").GetProperty("value").GetString() != "data_source")
            return Json("""{"results":[],"has_more":false}""");
        var query = root.TryGetProperty("query", out var queryValue) ? queryValue.GetString() ?? "" : "";
        var results = _databases
            .Where(pair => pair.Value.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(pair => new
            {
                id = pair.Key,
                @object = "data_source",
                parent = new { type = "database_id", database_id = _databaseParent[pair.Key] },
                title = new[] { new { plain_text = pair.Value } },
                description = new[] { new { plain_text = _descriptions[pair.Key] } }
            })
            .ToList();
        if (DuplicateMarkerMatch && results.Count > 0)
            results.Add(results[0]);
        return Json(System.Text.Json.JsonSerializer.Serialize(new { results }));
    }

    private static HttpResponseMessage Json(string content, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json")
    };
}
