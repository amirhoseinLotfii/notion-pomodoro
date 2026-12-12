using System.IO;
using NotionPomodoro.Infrastructure.Notion;
using Xunit;

namespace NotionPomodoro.Tests.Provisioning;

public class SchemaPlannerTests
{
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

    private static NotionSchemaManifest Manifest() =>
        new() { GoogleSubject = "subject", WorkspaceId = "workspace" };

    [Fact]
    public void Plan_ListsEverySourceAsCreateAlreadyProvisionedOrSkip()
    {
        var schema = Schema();
        var manifest = Manifest();

        var plan = NotionSchemaPlanner.Plan(schema, manifest);

        var sourceRows = plan.Rows.Where(row => row.Kind == "source").ToList();
        Assert.Equal(schema.Sources.Count, sourceRows.Count);
        Assert.All(sourceRows, row => Assert.Contains(row.Action, new[] { "Create", "Skip" }));
        var createdNames = sourceRows.Where(row => row.Action == "Create").Select(row => row.Name).ToHashSet();
        Assert.Equal(
            schema.Sources.Where(source => source.Provision).Select(source => source.Name).ToHashSet(),
            createdNames);
        Assert.All(
            sourceRows.Where(row => row.Action == "Skip"),
            row => Assert.True(schema.Sources.First(source => source.Name == row.Name).Provision == false));
    }

    [Fact]
    public void Plan_MarksProvisionedSourceAsAlreadyProvisioned()
    {
        var schema = Schema();
        var manifest = Manifest();
        var firstProvisioned = schema.Sources.First(source => source.Provision).Name;
        manifest.SourceIds[firstProvisioned] = "database-id";

        var plan = NotionSchemaPlanner.Plan(schema, manifest);

        var row = plan.Rows.Single(row => row.Kind == "source" && row.Name == firstProvisioned);
        Assert.Equal("AlreadyProvisioned", row.Action);
    }

    [Fact]
    public void Plan_IsPure_ManifestUnchangedAndRepeatable()
    {
        var schema = Schema();
        var manifest = Manifest();
        var sourcesBefore = new Dictionary<string, string>(manifest.SourceIds);
        var viewsBefore = new Dictionary<string, string>(manifest.ViewIds);
        var skippedBefore = new Dictionary<string, string>(manifest.SkippedItems);

        var first = NotionSchemaPlanner.Plan(schema, manifest);
        var second = NotionSchemaPlanner.Plan(schema, manifest);

        Assert.Equal(first.Rows, second.Rows);
        Assert.Equal(first.SchemaVersion, second.SchemaVersion);
        Assert.Equal(sourcesBefore, manifest.SourceIds);
        Assert.Equal(viewsBefore, manifest.ViewIds);
        Assert.Equal(skippedBefore, manifest.SkippedItems);
    }

    [Fact]
    public void Plan_ReportsUnsupportedAndPendingRows()
    {
        var schema = Schema();
        var manifest = Manifest();

        var plan = NotionSchemaPlanner.Plan(schema, manifest);

        var skips = plan.Rows.Where(row => row.Action == "Skip").ToList();
        Assert.Contains(skips, row => row.Kind == "source" && row.Reason.Contains("not provisioned by default"));
        Assert.Contains(skips, row => row.Kind == "relation" && row.Reason.Contains("Fail-closed"));
        Assert.Contains(skips, row => row.Kind == "view" && row.Reason.Contains("view filters/sorts are unknown"));
    }

    [Fact]
    public void Plan_AfterProvisioning_ShowsNoCreateRows()
    {
        var schema = Schema();
        var manifest = Manifest();

        // Simulate a completed provisioning run by recording every id the real
        // provisioner would record, without touching Notion.
        foreach (var source in schema.Sources.Where(source => source.Provision))
            manifest.SourceIds[source.Name] = $"db-{source.Name}";
        foreach (var source in schema.Sources)
        {
            if (!source.Provision) continue;
            foreach (var view in source.Views.Where(view => view.Provision))
                manifest.ViewIds[NotionSchemaManifest.ViewKey(source.Name, view.Name)] = "view-id";
        }

        var plan = NotionSchemaPlanner.Plan(schema, manifest);

        Assert.DoesNotContain(plan.Rows, row => row.Action == "Create");
        Assert.All(
            plan.Rows.Where(row => row.Kind == "source" && schema.Sources.First(s => s.Name == row.Name).Provision),
            row => Assert.Equal("AlreadyProvisioned", row.Action));
    }
}
