using System.Text.Json.Nodes;
using System.Text.Json;
using NotionPomodoro.Infrastructure.Notion;
using Xunit;

namespace NotionPomodoro.Tests.Provisioning;

public sealed class SchemaProvisionerTests : IDisposable
{
    private readonly FakeNotionApi _api = new("schema-user");

    public void Dispose() => _api.Dispose();

    private static NotionSchemaDefinition Schema() =>
        NotionSchemaDefinition.LoadFromJson(File.ReadAllText(FindSchemaPath()));

    private static string SchemaJson() => File.ReadAllText(FindSchemaPath());

    private static string FindSchemaPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "schema", "notion-schema.v1.json");
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent!;
        }
        throw new InvalidOperationException("schema/notion-schema.v1.json was not found next to the test output.");
    }

    private static NotionSchemaDefinition SchemaWithOneExtraProvisionedView()
    {
        var node = JsonNode.Parse(SchemaJson())!;
        var sessions = node["sources"]!.AsArray().First(item => item!["name"]!.GetValue<string>() == "Sessions");
        var byWeek = sessions!["views"]!.AsArray().First(item => item!["name"]!.GetValue<string>() == "By Week");
        byWeek!["provision"] = true;
        byWeek["mapsToDefaultView"] = false;
        return NotionSchemaDefinition.LoadFromJson(node.ToJsonString());
    }

    private NotionWorkspaceProvisioner CreateProvisioner() =>
        new(new HttpClient(_api) { BaseAddress = new Uri("https://api.notion.com/v1/") });

    private static NotionSchemaManifest Manifest() =>
        new() { GoogleSubject = "subject", WorkspaceId = "workspace" };

    private static int IndexOfLast(List<(HttpMethod Method, string Path, string Body)> requests, Func<(HttpMethod Method, string Path, string Body), bool> predicate) =>
        requests.Select((request, index) => (request, index)).Where(pair => predicate(pair.request)).Select(pair => pair.index).DefaultIfEmpty(-1).Max();

    private static int IndexOfFirst(List<(HttpMethod Method, string Path, string Body)> requests, Func<(HttpMethod Method, string Path, string Body), bool> predicate) =>
        requests.Select((request, index) => (request, index)).Where(pair => predicate(pair.request)).Select(pair => pair.index).DefaultIfEmpty(int.MaxValue).Min();

    [Fact]
    public async Task ProvisionFromSchema_CreatesOnly4CoreSources_ThenRelations_ThenDefaultViews()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.Equal(4, _api.DatabaseCreates);
        Assert.Equal(4, _api.RelationUpdates);
        Assert.Equal(0, _api.ViewCreates);
        Assert.Equal(4, manifest.SourceIds.Count);
        Assert.Equal(4, manifest.ViewIds.Count);
        Assert.Equal(25, manifest.SkippedItems.Keys.Count(key => key.StartsWith("source:", StringComparison.Ordinal)));
        Assert.Equal(2, manifest.SkippedItems.Keys.Count(key => key.StartsWith("relation:", StringComparison.Ordinal)));
        Assert.Equal(28, manifest.SkippedItems.Keys.Count(key => key.StartsWith("view:", StringComparison.Ordinal)));
        Assert.DoesNotContain(manifest.SourceIds.Keys, name => name == "Projects");
        Assert.Equal(-1, IndexOfLast(_api.Requests, request => request.Path.EndsWith("/pages", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ProvisionFromSchema_OrdersSourcesBeforeRelationsBeforeViews()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        var lastDatabaseCreate = IndexOfLast(_api.Requests, request => request.Path.EndsWith("/databases", StringComparison.Ordinal));
        var firstRelationPatch = IndexOfFirst(_api.Requests, request => request.Method == HttpMethod.Patch);
        Assert.True(lastDatabaseCreate < firstRelationPatch, "all provisioned data sources must exist before the first relation");
    }

    [Fact]
    public async Task ProvisionFromSchema_FailClosedOnMissingProjects()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.False(manifest.SourceIds.ContainsKey("Projects"));
        var projectRelationSkips = manifest.SkippedItems.Where(pair => pair.Key.Contains("->Projects", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, projectRelationSkips.Count);
        Assert.All(projectRelationSkips, pair =>
            Assert.Contains("Fail-closed", pair.Value, StringComparison.Ordinal));
        var patchedTargets = _api.Requests
            .Where(request => request.Method == HttpMethod.Patch)
            .Select(request => JsonDocument.Parse(request.Body).RootElement.GetProperty("properties").EnumerateObject().Single().Value
                .GetProperty("relation").GetProperty("data_source_id").GetString())
            .ToList();
        Assert.All(patchedTargets, target => Assert.Contains(target, manifest.SourceIds.Values));
    }

    [Fact]
    public async Task ProvisionFromSchema_MapsDefaultViewsOfCoreSourcesWithoutCreatingDuplicates()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.Equal(4, manifest.ViewIds.Count);
        foreach (var sourceName in new[] { "Tasks", "Task Assignments", "Sessions", "Session Allocations" })
        {
            var viewId = manifest.ViewIds[NotionSchemaManifest.ViewKey(sourceName, "Default view")];
            Assert.Equal(_api.DefaultViewIds[manifest.SourceIds[sourceName]], viewId);
        }
        Assert.DoesNotContain(manifest.ViewIds.Keys, key => key.Contains("Quick Capture", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProvisionFromSchema_SkipsPendingExportViewsAndSourcesWithReasons()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.Contains("view:Sessions/Quick Capture · Session", manifest.SkippedItems.Keys);
        Assert.Contains("PENDING_EXPORT", manifest.SkippedItems["view:Sessions/Quick Capture · Session"], StringComparison.Ordinal);
        Assert.Contains("source:Projects", manifest.SkippedItems.Keys);
        Assert.Contains("PENDING_EXPORT", manifest.SkippedItems["source:Projects"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProvisionFromSchema_IsIdempotentOnRerun()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });
        var databases = _api.DatabaseCreates;
        var relations = _api.RelationUpdates;

        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.Equal(databases, _api.DatabaseCreates);
        Assert.Equal(relations, _api.RelationUpdates);
        Assert.True(manifest.IsReady);
    }

    [Fact]
    public async Task ProvisionFromSchema_RecoversAfterLostDatabaseCreateResponse_WithoutDuplicates()
    {
        var schema = Schema();
        var manifest = Manifest();
        _api.DropFirstCreateResponse = true;
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { }));
        Assert.Equal(1, _api.DatabaseCreates);
        Assert.NotNull(manifest.PendingSourceName);

        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.True(manifest.IsReady);
        Assert.Equal(4, _api.DatabaseCreates);
        Assert.Equal(4, manifest.ViewIds.Count);
    }

    [Fact]
    public async Task ProvisionFromSchema_RecoversAfterLostViewCreateResponse_WithoutDuplicates()
    {
        var schema = SchemaWithOneExtraProvisionedView();
        var manifest = Manifest();
        _api.DropFirstViewResponse = true;
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { }));
        Assert.NotNull(manifest.PendingViewKey);
        var viewsAfterFailure = _api.ViewCreates;
        Assert.Equal(1, viewsAfterFailure);

        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.True(manifest.IsReady);
        Assert.Equal(1, _api.ViewCreates);
        Assert.Equal(5, manifest.ViewIds.Count);
    }

    [Fact]
    public async Task ProvisionFromSchema_PausesOnAmbiguousViewRecovery()
    {
        var schema = SchemaWithOneExtraProvisionedView();
        var manifest = Manifest();
        _api.DropFirstViewResponse = true;
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { }));
        var recovered = manifest.Copy();

        var firstViewKey = recovered.PendingViewKey;
        Assert.NotNull(firstViewKey);
        var parts = firstViewKey.Split(NotionSchemaManifest.ViewKeySeparator);
        _api.SimulateExtraView(recovered.SourceIds[parts[0]], parts[1], "table");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provisioner.ProvisionFromSchemaAsync("token", schema, recovered, _ => { }));
        Assert.Contains("More than one", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProvisionFromSchema_CheckpointsStayBoundToAccountAndWorkspace()
    {
        var schema = Schema();
        var manifest = Manifest();
        var checkpoints = new List<NotionSchemaManifest>();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, checkpoint => checkpoints.Add(checkpoint));
        Assert.True(checkpoints.Count >= 8);
        Assert.All(checkpoints, checkpoint =>
        {
            Assert.Equal("subject", checkpoint.GoogleSubject);
            Assert.Equal("workspace", checkpoint.WorkspaceId);
        });
    }

    [Fact]
    public async Task ProvisionFromSchema_RejectsShrunkTargetCounts()
    {
        var manifest = Manifest();
        var node = JsonNode.Parse(SchemaJson())!;
        node["sources"]!.AsArray().RemoveAt(0);
        var schema = NotionSchemaDefinition.LoadFromJson(node.ToJsonString());
        using var provisioner = CreateProvisioner();
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { }));
        Assert.Contains("never shrink", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProvisionFromSchema_RejectsManifestWithoutIdentity()
    {
        var schema = Schema();
        using var provisioner = CreateProvisioner();
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provisioner.ProvisionFromSchemaAsync("token", schema, new NotionSchemaManifest(), _ => { }));
        Assert.Contains("identity", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProvisionFromSchema_VerifyReadyManifestWithoutWrites()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });
        var databases = _api.DatabaseCreates;
        var relations = _api.RelationUpdates;
        var views = _api.ViewCreates;

        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => throw new InvalidOperationException("A ready workspace must not checkpoint."));

        Assert.Equal(databases, _api.DatabaseCreates);
        Assert.Equal(relations, _api.RelationUpdates);
        Assert.Equal(views, _api.ViewCreates);
    }
}
