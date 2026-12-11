using NotionPomodoro.Infrastructure.Notion;
using Xunit;

namespace NotionPomodoro.Tests.Provisioning;

// The target counts come from PROJECT_HANDOFF docs 19 and 22 and may never shrink:
// 29 data sources, 82 views (62 table, 4 calendar, 4 form_editor, 10 chart, 2 board),
// 99 relations, 15 auto_increment_id properties mapped to official unique_id.
// The export snapshot schema/source/notion-export-current.md is authoritative for the four
// core data sources; the parts the export does not cover stay PENDING_EXPORT. The last
// four tests intentionally fail, each naming the missing export part, so a shrinking
// provisioner cannot hide behind a passing count test.
public sealed class ProvisionerTargetSchemaTests
{
    private static NotionSchemaDefinition Schema()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "schema", "notion-schema.v1.json");
            if (File.Exists(candidate)) return NotionSchemaDefinition.LoadFromJson(File.ReadAllText(candidate));
            directory = directory.Parent!;
        }
        throw new InvalidOperationException("schema/notion-schema.v1.json was not found next to the test output.");
    }

    [Fact]
    public void TargetSchema_Defines29DataSources() =>
        Assert.Equal(29, Schema().DataSourceCount);

    [Fact]
    public void TargetSchema_Defines82Views() =>
        Assert.Equal(82, Schema().ViewCount);

    [Fact]
    public void TargetSchema_Defines99Relations() =>
        Assert.Equal(99, Schema().RelationCount);

    [Fact]
    public void TargetSchema_ViewTypeBreakout_MatchesDoc22()
    {
        var views = Schema().Sources.SelectMany(source => source.Views).ToList();
        Assert.Equal(62, views.Count(view => view.ReportedType == "table"));
        Assert.Equal(4, views.Count(view => view.ReportedType == "calendar"));
        Assert.Equal(4, views.Count(view => view.ReportedType == "form_editor"));
        Assert.Equal(10, views.Count(view => view.ReportedType == "chart"));
        Assert.Equal(2, views.Count(view => view.ReportedType == "board"));
        Assert.Equal(44, views.Count(view => view.FilterCount > 0));
        Assert.Equal(17, views.Count(view => view.SortCount > 0));
    }

    [Fact]
    public void TargetSchema_Maps15AutoIncrementIdPropertiesToUniqueId() =>
        Assert.Equal(15, Schema().AutoIncrementIdCount);

    [Fact]
    public void TargetSchema_ProvisionsOnlyTheFourCoreSourcesByDefault()
    {
        var schema = Schema();
        Assert.Equal(4, schema.ProvisionedSourceCount);
        Assert.Equal(4, schema.ProvisionedViewCount);
    }

    [Fact]
    public void TargetSchema_All29SourcesResolvedFromExport()
    {
        var schema = Schema();
        var pending = schema.Sources.Where(source => !source.Provision).Select(source => source.Name).ToList();
        Assert.True(pending.Count == 0,
            $"PENDING_EXPORT: schema/source/notion-export-current.md is missing from the sandbox; " +
            $"{pending.Count} data sources await the owner's export before provisioning: {string.Join(", ", pending)}");
    }

    [Fact]
    public void TargetSchema_All82ViewsProvisionable()
    {
        var schema = Schema();
        var pending = schema.Sources.SelectMany(source => source.Views).Count(view => !view.Provision);
        Assert.True(pending == 0,
            $"PENDING_EXPORT: {pending} of 82 views await view filter/sort/layout details from the owner's export " +
            "(schema/source/notion-export-current.md); only default views of the four core sources are provisioned.");
    }

    [Fact]
    public void TargetSchema_UniqueIdPrefixesKnown()
    {
        var schema = Schema();
        Assert.True(schema.AutoIncrementIdCount == 0,
            "PENDING_EXPORT: the 15 auto_increment_id (Record ID) to unique_id mappings, including every prefix, " +
            "are unknown until the owner's export provides them.");
    }

    [Fact]
    public void TargetSchema_NoUnresolvedItemsRemain()
    {
        var schema = Schema();
        Assert.True(schema.UnresolvedItemCount == 0,
            $"PENDING_EXPORT/ASSUMPTION: {schema.UnresolvedItemCount} schema items are unresolved; " +
            "see docs/schema/ASSUMPTIONS.md and provide schema/source/notion-export-current.md to resolve them.");
    }
}
