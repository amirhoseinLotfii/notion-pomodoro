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

    private NotionWorkspaceProvisioner CreateProvisioner() =>
        new(new HttpClient(_api) { BaseAddress = new Uri("https://api.notion.com/v1/") });

    private static NotionSchemaManifest Manifest() =>
        new() { GoogleSubject = "subject", WorkspaceId = "workspace" };

    private static int IndexOfLast(List<(HttpMethod Method, string Path, string Body)> requests, Func<(HttpMethod Method, string Path, string Body), bool> predicate) =>
        requests.Select((request, index) => (request, index)).Where(pair => predicate(pair.request)).Select(pair => pair.index).DefaultIfEmpty(-1).Max();

    private static int IndexOfFirst(List<(HttpMethod Method, string Path, string Body)> requests, Func<(HttpMethod Method, string Path, string Body), bool> predicate) =>
        requests.Select((request, index) => (request, index)).Where(pair => predicate(pair.request)).Select(pair => pair.index).DefaultIfEmpty(int.MaxValue).Min();

    [Fact]
    public async Task ProvisionFromSchema_Creates29SourcesThenRelationsThenViews()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.Equal(29, _api.DatabaseCreates);
        Assert.Equal(6, _api.RelationUpdates);
        Assert.Equal(53, _api.ViewCreates);
        Assert.Equal(82, manifest.ViewIds.Count);
        Assert.Equal(29, manifest.SourceIds.Count);

        var lastDatabaseCreate = IndexOfLast(_api.Requests, request => request.Path.EndsWith("/databases", StringComparison.Ordinal));
        var firstRelationPatch = IndexOfFirst(_api.Requests, request => request.Method == HttpMethod.Patch);
        var firstViewCreate = IndexOfFirst(_api.Requests, request => request.Path.EndsWith("/views", StringComparison.Ordinal) && request.Method == HttpMethod.Post);
        Assert.True(lastDatabaseCreate < firstRelationPatch, "all 29 data sources must exist before the first relation");
        Assert.True(firstRelationPatch < firstViewCreate, "relations must be created before views");
        Assert.Equal(-1, IndexOfLast(_api.Requests, request => request.Path.EndsWith("/pages", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ProvisionFromSchema_MapsFirstTableViewOntoTheDefaultView()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        var sessions = schema.Sources.Single(source => source.Name == "Sessions");
        foreach (var view in sessions.Views)
        {
            var viewId = manifest.ViewIds[NotionSchemaManifest.ViewKey("Sessions", view.Name)];
            if (view.MapsToDefaultView)
                Assert.Equal(_api.DefaultViewIds[manifest.SourceIds["Sessions"]], viewId);
            else
                Assert.NotEqual(_api.DefaultViewIds[manifest.SourceIds["Sessions"]], viewId);
        }
        Assert.Equal(19, sessions.Views.Count);
    }

    [Fact]
    public async Task ProvisionFromSchema_FormEditorViewsAreCreatedWithOfficialFormType()
    {
        var schema = Schema();
        var manifest = Manifest();
        using var provisioner = CreateProvisioner();
        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        var createdTypes = _api.Requests
            .Where(request => request.Path.EndsWith("/views", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            .Select(request => JsonDocument.Parse(request.Body).RootElement.GetProperty("type").GetString())
            .ToList();
        Assert.Equal(4, createdTypes.Count(type => type == "form"));
        Assert.DoesNotContain("form_editor", createdTypes);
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
        var views = _api.ViewCreates;

        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.Equal(databases, _api.DatabaseCreates);
        Assert.Equal(relations, _api.RelationUpdates);
        Assert.Equal(views, _api.ViewCreates);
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
        Assert.Equal(29, _api.DatabaseCreates);
        Assert.Equal(82, manifest.ViewIds.Count);
    }

    [Fact]
    public async Task ProvisionFromSchema_RecoversAfterLostViewCreateResponse_WithoutDuplicates()
    {
        var schema = Schema();
        var manifest = Manifest();
        _api.DropFirstViewResponse = true;
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { }));
        Assert.NotNull(manifest.PendingViewKey);
        var viewsAfterFailure = _api.ViewCreates;

        await provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { });

        Assert.True(manifest.IsReady);
        Assert.Equal(53, _api.ViewCreates);
        Assert.True(viewsAfterFailure <= 53, "the dropped view create must be adopted, not duplicated");
        Assert.Equal(82, manifest.ViewIds.Count);
    }

    [Fact]
    public async Task ProvisionFromSchema_PausesOnAmbiguousViewRecovery()
    {
        var schema = Schema();
        var manifest = Manifest();
        _api.DropFirstViewResponse = true;
        using var provisioner = CreateProvisioner();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ProvisionFromSchemaAsync("token", schema, manifest, _ => { }));
        var recovered = manifest.Copy();

        var firstViewKey = recovered.PendingViewKey;
        Assert.NotNull(firstViewKey);
        var sourceName = firstViewKey.Split(NotionSchemaManifest.ViewKeySeparator)[0];
        var viewName = firstViewKey.Split(NotionSchemaManifest.ViewKeySeparator)[1];
        var sourceId = recovered.SourceIds[sourceName];
        _api.SimulateExtraView(sourceId, viewName, "table");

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
        Assert.True(checkpoints.Count >= 100);
        Assert.All(checkpoints, checkpoint =>
        {
            Assert.Equal("subject", checkpoint.GoogleSubject);
            Assert.Equal("workspace", checkpoint.WorkspaceId);
        });
    }

    [Fact]
    public async Task ProvisionFromSchema_RejectsWrongSchemaCounts()
    {
        var manifest = Manifest();
        var json = File.ReadAllText(FindSchemaPath())
            .Replace("\"dataSources\": 29", "\"dataSources\": 28");
        var schema = NotionSchemaDefinition.LoadFromJson(json);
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
