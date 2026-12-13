using System.Net;
using System.Text;
using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Application.UseCases.Sync;
using NotionPomodoro.Infrastructure.Notion;
using Xunit;

namespace NotionPomodoro.Tests.Provisioning;

/// <summary>
/// Destination-isolation proofs for the personal-use campaign (P11): a manifest
/// carrying ProvisionParentPageId must provision strictly under that Notion page
/// (fail-closed on missing access, wrong parents, malformed IDs), while the
/// default root behavior stays unchanged. All evidence is simulated (fake HTTP);
/// nothing here contacts the real Notion API.
/// </summary>
public sealed class ProvisionDestinationScopeTests : IDisposable
{
    private const string ParentPageId = "a1b2c3d4e5f60718293a4b5c6d7e8f90";
    private const string ParentPageIdDashed = "a1b2c3d4-e5f6-0718-293a-4b5c6d7e8f90";

    private readonly ScopeFakeNotionApi _api = new("user-a");

    public void Dispose() => _api.Dispose();

    private NotionWorkspaceProvisioner CreateProvisioner() =>
        new(new HttpClient(_api) { BaseAddress = new Uri("https://api.notion.com/v1/") });

    private static NotionWorkspaceManifest Manifest() =>
        new() { GoogleSubject = "subject-a", WorkspaceId = "workspace-a", ProvisionParentPageId = ParentPageId };

    [Fact]
    public async Task Provision_WithScopedParent_CreatesAllDatabasesUnderTheConfiguredPage()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });

        Assert.True(manifest.IsCoreReady);
        Assert.Equal(5, _api.DatabaseCreates);
        Assert.All(_api.DatabaseCreateBodies, body =>
        {
            Assert.Equal("page_id", body.GetProperty("parent").GetProperty("type").GetString());
            Assert.Equal(ParentPageIdDashed, body.GetProperty("parent").GetProperty("page_id").GetString());
        });

        var parentCheckIndex = _api.Requests.FindIndex(request =>
            request.Method == HttpMethod.Get && request.Path.EndsWith($"/pages/{ParentPageIdDashed}", StringComparison.Ordinal));
        var firstCreateIndex = _api.Requests.FindIndex(request =>
            request.Method == HttpMethod.Post && request.Path.EndsWith("/databases", StringComparison.Ordinal));
        Assert.True(parentCheckIndex >= 0, "destination access verification request missing");
        Assert.True(firstCreateIndex > parentCheckIndex, "destination check must precede the first create");
    }

    [Fact]
    public async Task Provision_WithInaccessibleScopedParent_CreatesNothing()
    {
        var manifest = Manifest();
        _api.SimulateRevokedPageSharing = true;
        using var provisioner = CreateProvisioner();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => provisioner.ProvisionCoreAsync("token", manifest, _ => { }));

        Assert.Contains("not accessible", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, _api.DatabaseCreates);
        Assert.DoesNotContain(_api.Requests, request =>
            request.Method == HttpMethod.Post && request.Path.EndsWith("/databases", StringComparison.Ordinal));
        Assert.False(manifest.IsCoreReady);
    }

    [Fact]
    public async Task Provision_WithMalformedScopedParent_CreatesNothing()
    {
        var manifest = Manifest();
        manifest.ProvisionParentPageId = "not-a-notion-page-id";
        using var provisioner = CreateProvisioner();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => provisioner.ProvisionCoreAsync("token", manifest, _ => { }));

        Assert.Contains("invalid", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, _api.DatabaseCreates);
        Assert.Empty(_api.Requests);
    }

    [Fact]
    public async Task Verify_WithScopedParent_RejectsForeignParent()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        Assert.True(manifest.IsCoreReady);

        // Simulate one provisioned database no longer living under the approved
        // destination page; the ready-workspace verify path must refuse to pass.
        _api.MoveDatabaseOutOfDestination();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
    }

    [Fact]
    public async Task Recovery_WithScopedParent_RejectsForeignParent()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();

        // First run: the create reaches the fake transport but the response is
        // lost, so the manifest keeps a pending database and provisioning aborts.
        _api.DropFirstCreateResponse = true;
        await Assert.ThrowsAsync<HttpRequestException>(
            () => provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
        Assert.False(manifest.IsCoreReady);

        // Second run: recovery finds the created data source, but its database
        // reports a foreign parent; setup must stop instead of adopting it.
        _api.ForeignParentOnNextDatabaseGet = true;
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => provisioner.ProvisionCoreAsync("token", manifest, _ => { }));
        Assert.NotEqual(5, manifest.DataSourceIds.Count);
    }

    [Fact]
    public async Task StaleManifest_FromAnotherOwner_IsRejectedWithoutWrites()
    {
        // A manifest built under a different owner is "stale" for this token:
        // every data source lookup 404s, so verify/recovery must stop before
        // any create reaches the transport.
        var manifest = Manifest();
        manifest.DataSourceIds = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Sessions"] = "source-user-b-1",
            ["Allocations"] = "source-user-b-2",
            ["Tasks"] = "source-user-b-3",
            ["Assignments"] = "source-user-b-4",
            ["Projects"] = "source-user-b-5"
        };
        manifest.DatabaseIds = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Sessions"] = "database-user-b-1",
            ["Allocations"] = "database-user-b-2",
            ["Tasks"] = "database-user-b-3",
            ["Assignments"] = "database-user-b-4",
            ["Projects"] = "database-user-b-5"
        };
        _api.SwitchOwner("user-b");
        using var provisioner = CreateProvisioner();

        await Assert.ThrowsAsync<HttpRequestException>(
            () => provisioner.ProvisionCoreAsync("token", manifest, _ => { }));

        Assert.False(manifest.IsCoreReady);
        Assert.Equal(0, _api.DatabaseCreates);
        Assert.DoesNotContain(_api.Requests, request =>
            request.Method == HttpMethod.Post && request.Path.EndsWith("/databases", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Provision_RootMode_KeepsWorkspaceScopedParent()
    {
        var manifest = new NotionWorkspaceManifest { GoogleSubject = "subject-a", WorkspaceId = "workspace-a" };
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });

        Assert.True(manifest.IsCoreReady);
        Assert.All(_api.DatabaseCreateBodies, body =>
        {
            Assert.Equal("workspace", body.GetProperty("parent").GetProperty("type").GetString());
            Assert.Equal(true, body.GetProperty("parent").GetProperty("workspace").GetBoolean());
        });
    }

    [Fact]
    public async Task Rerun_WithScopedParent_AfterReady_CreatesNoResources()
    {
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionCoreAsync("token", manifest, _ => { });
        var createsAfterSetup = _api.DatabaseCreates;
        var relationsAfterSetup = _api.RelationUpdates;

        // A second install attempt on the same profile must only verify.
        await provisioner.ProvisionCoreAsync("token", manifest, _ => throw new InvalidOperationException("A ready workspace must not checkpoint."));
        Assert.Equal(createsAfterSetup, _api.DatabaseCreates);
        Assert.Equal(relationsAfterSetup, _api.RelationUpdates);
        Assert.DoesNotContain(_api.Requests, request =>
            request.Method == HttpMethod.Post && request.Path.EndsWith("/pages", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CrossProfileReplay_IsRejectedWithoutTransportCalls()
    {
        var queue = new ReplayQueueStub();
        queue.Items["op-1"] = new SyncQueueItem
        {
            OperationId = "op-1",
            EntityType = SyncEntityType.SessionFinish,
            State = SyncQueueItemState.Queued,
            WorkspaceId = "other-workspace",
            DataMode = "Test",
            EntityId = "session-x",
            OccurredAt = DateTimeOffset.Now,
            CreatedAt = DateTimeOffset.Now
        };

        var client = new CountingWorkspaceClient();
        var report = await new NotionPomodoro.Application.UseCases.Sync.FlushSyncQueueUseCase()
            .ExecuteAsync(client, queue, "this-workspace");

        Assert.Equal(1, report.FailedTerminal);
        Assert.Equal(0, report.Confirmed);
        Assert.Equal("WORKSPACE_MISMATCH", queue.Items["op-1"].LastErrorClass);
        Assert.Equal(0, client.TransportCalls);
    }

    [Fact]
    public void ManifestCopy_AndSettingsJsonRoundTrip_PreserveDestinationScope()
    {
        var manifest = Manifest();
        Assert.Equal(ParentPageId, manifest.Copy().ProvisionParentPageId);

        // The manifest travels inside the protected settings envelope; the JSON
        // round trip proves the destination scope survives persistence.
        var settings = new NotionPomodoro.UserSettings
        {
            GoogleSubject = "subject-a",
            NotionWorkspaceId = "workspace-a",
            NotionWorkspaceManifest = manifest
        };
        var json = System.Text.Json.JsonSerializer.Serialize(settings);
        var restored = System.Text.Json.JsonSerializer.Deserialize<NotionPomodoro.UserSettings>(json);

        Assert.NotNull(restored?.NotionWorkspaceManifest);
        Assert.Equal(ParentPageId, restored!.NotionWorkspaceManifest!.ProvisionParentPageId);
    }

    // ---------- recording fake ----------

    private sealed record RequestRecord(HttpMethod Method, string Path, string Body);

    private sealed class ScopeFakeNotionApi : HttpMessageHandler
    {
        private string _owner;
        private int _nextId;
        private bool _droppedCreateResponse;

        private readonly Dictionary<string, string> _titleByDataSource = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _databaseByDataSource = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _dataSourceByDatabase = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _parentByDatabase = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, object?>> _schemas = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _descriptions = new(StringComparer.Ordinal);

        public ScopeFakeNotionApi(string owner) => _owner = owner;

        public void SwitchOwner(string owner) => _owner = owner;

        public bool SimulateRevokedPageSharing { get; set; }
        public bool DropFirstCreateResponse { get; set; }
        public bool ForeignParentOnNextDatabaseGet { get; set; }
        public int DatabaseCreates { get; private set; }
        public int RelationUpdates { get; private set; }
        public List<RequestRecord> Requests { get; } = [];
        public List<System.Text.Json.JsonElement> DatabaseCreateBodies { get; } = [];

        public void MoveDatabaseOutOfDestination()
        {
            var firstDatabase = _parentByDatabase.Keys.FirstOrDefault();
            if (firstDatabase is not null) _parentByDatabase[firstDatabase] = "foreign-page-0000";
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add(new RequestRecord(request.Method, path, body));

            if (request.Method == HttpMethod.Get && path.Contains("/pages/", StringComparison.Ordinal))
            {
                if (SimulateRevokedPageSharing) return Json("""{"message":"page not found"}""", HttpStatusCode.NotFound);
                var pageId = path[(path.LastIndexOf('/') + 1)..];
                return Json($$"""{"id":"{{pageId}}"}""");
            }
            if (request.Method == HttpMethod.Post && path.EndsWith("/databases", StringComparison.Ordinal))
                return CreateDatabase(body);
            if (request.Method == HttpMethod.Get && path.Contains("/databases/", StringComparison.Ordinal))
                return RetrieveDatabase(path);
            if (request.Method == HttpMethod.Post && path.EndsWith("/search", StringComparison.Ordinal))
                return Search(body);
            if (path.Contains("/data_sources/", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
                return RetrieveDataSource(path);
            if (path.Contains("/data_sources/", StringComparison.Ordinal) && request.Method == HttpMethod.Patch)
                return UpdateDataSource(path, body);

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
            var parentType = root.GetProperty("parent").GetProperty("type").GetString()!;
            _parentByDatabase[databaseId] = parentType == "page_id"
                ? root.GetProperty("parent").GetProperty("page_id").GetString()!
                : $"workspace-root-{databaseId}";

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

            _schemas[dataSourceId] = schema;
            _titleByDataSource[dataSourceId] = title;
            _databaseByDataSource[dataSourceId] = databaseId;
            _dataSourceByDatabase[databaseId] = dataSourceId;
            _descriptions[dataSourceId] = description;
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
            if (!_dataSourceByDatabase.TryGetValue(databaseId, out var dataSourceId))
                return Json("""{"message":"not found"}""", HttpStatusCode.NotFound);
            var parent = ForeignParentOnNextDatabaseGet
                ? "foreign-page-9999"
                : _parentByDatabase[databaseId];
            ForeignParentOnNextDatabaseGet = false;
            return Json($$"""{"id":"{{databaseId}}","parent":{"type":"page_id","page_id":"{{parent}}"},"data_sources":[{"id":"{{dataSourceId}}"}]}""");
        }

        private HttpResponseMessage Search(string body)
        {
            using var parsed = System.Text.Json.JsonDocument.Parse(body);
            var root = parsed.RootElement;
            if (root.GetProperty("filter").GetProperty("value").GetString() != "data_source")
                return Json("""{"results":[],"has_more":false}""");
            var query = root.TryGetProperty("query", out var queryValue) ? queryValue.GetString() ?? "" : "";
            var results = _titleByDataSource
                .Where(pair => pair.Value.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Select(pair => new
                {
                    id = pair.Key,
                    @object = "data_source",
                    parent = new { type = "database_id", database_id = _databaseByDataSource[pair.Key] },
                    title = new[] { new { plain_text = pair.Value } },
                    description = new[] { new { plain_text = _descriptions[pair.Key] } }
                })
                .ToList();
            return Json(System.Text.Json.JsonSerializer.Serialize(new { results }));
        }

        private HttpResponseMessage RetrieveDataSource(string path)
        {
            var sourceId = path[(path.LastIndexOf('/') + 1)..];
            if (!_schemas.TryGetValue(sourceId, out var properties))
                return Json("""{"message":"not found"}""", HttpStatusCode.NotFound);
            return Json(System.Text.Json.JsonSerializer.Serialize(new { id = sourceId, properties }));
        }

        private HttpResponseMessage UpdateDataSource(string path, string body)
        {
            var sourceId = path[(path.LastIndexOf('/') + 1)..];
            if (!_schemas.TryGetValue(sourceId, out var schema))
                return Json("""{"message":"not found"}""", HttpStatusCode.NotFound);
            using var parsed = System.Text.Json.JsonDocument.Parse(body);
            foreach (var property in parsed.RootElement.GetProperty("properties").EnumerateObject())
            {
                var relation = property.Value.GetProperty("relation");
                var targetId = relation.GetProperty("data_source_id").GetString()!;
                var syncedName = relation.GetProperty("dual_property").GetProperty("synced_property_name").GetString()!;
                schema[property.Name] = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["id"] = $"relation-{property.Name}",
                    ["name"] = property.Name,
                    ["type"] = "relation",
                    ["relation"] = new { data_source_id = targetId, type = "dual_property", dual_property = new { synced_property_name = syncedName } }
                };
                if (_schemas.TryGetValue(targetId, out var targetSchema) && !targetSchema.ContainsKey(syncedName))
                    targetSchema[syncedName] = new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["id"] = $"relation-{syncedName}",
                        ["name"] = syncedName,
                        ["type"] = "relation",
                        ["relation"] = new { data_source_id = sourceId, type = "dual_property", dual_property = new { synced_property_name = property.Name } }
                    };
                RelationUpdates++;
            }
            return Json("""{"object":"data_source"}""");
        }

        private static HttpResponseMessage Json(string content, HttpStatusCode status = HttpStatusCode.OK) => new(status)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json")
        };
    }

    private sealed class ReplayQueueStub : NotionPomodoro.Application.Abstractions.ISyncQueue
    {
        public Dictionary<string, SyncQueueItem> Items { get; } = new();

        public IReadOnlyList<SyncQueueItem> Pending() =>
            Items.Values.Where(item => item.State is SyncQueueItemState.Queued or SyncQueueItemState.ReconciliationRequired)
                .Select(item => item.Copy()).ToList();

        public SyncQueueItem Enqueue(SyncQueueItem item) { Items[item.OperationId] = item.Copy(); return item.Copy(); }

        public void Replace(SyncQueueItem item) => Items[item.OperationId] = item.Copy();

        public void Remove(string operationId) => Items.Remove(operationId);

        public int Count => Items.Values.Count(item => item.State is not SyncQueueItemState.Confirmed);
    }

    private sealed class CountingWorkspaceClient : NotionPomodoro.Application.Abstractions.INotionWorkspaceClient
    {
        public int TransportCalls { get; private set; }

        public Task<List<NotionPomodoro.TaskAssignment>> GetActiveAssignmentsAsync(DateTime? selectedDate, string dataMode = "Test", CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.FromResult(new List<NotionPomodoro.TaskAssignment>()); }

        public Task<List<NotionPomodoro.SessionHistoryEntry>> GetRecentSessionsAsync(string dataMode = "Test", int limit = 50, CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.FromResult(new List<NotionPomodoro.SessionHistoryEntry>()); }

        public Task<int> GetCompletedFocusCountForTaskAsync(string taskId, string currentAssignmentId, string dataMode = "Test", CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.FromResult(0); }

        public Task EnsureProjectAccessAsync(string? projectId, CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.CompletedTask; }

        public Task<string> CreateSessionAsync(string name, string type, int goalMinutes, DateTimeOffset started, string dataMode = "Test", CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.FromResult("session-x"); }

        public Task<string> CreateAllocationAsync(string name, string kind, int minutes, string sessionId, NotionPomodoro.TaskAssignment? assignment, string dataMode = "Test", CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.FromResult("allocation-x"); }

        public Task UpdateSessionAsync(NotionPomodoro.TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.CompletedTask; }

        public Task UpdateAllocationMinutesAsync(string allocationId, double minutes, CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.CompletedTask; }

        public Task MarkSessionInterruptedAsync(NotionPomodoro.TimerState state, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.CompletedTask; }

        public Task<bool> FinishSessionAndVerifyAsync(NotionPomodoro.TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.FromResult(true); }

        public Task UpdateAssignmentInProgressAsync(NotionPomodoro.TaskAssignment assignment, CancellationToken cancellationToken = default)
        { TransportCalls++; return Task.CompletedTask; }

        public void Dispose() { }
    }
}
