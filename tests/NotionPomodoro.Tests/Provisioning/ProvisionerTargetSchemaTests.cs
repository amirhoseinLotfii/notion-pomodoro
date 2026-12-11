using NotionPomodoro.Infrastructure.Notion;
using Xunit;

namespace NotionPomodoro.Tests.Provisioning;

// The target counts come from PROJECT_HANDOFF docs 19 and 22 and may never shrink:
// 29 data sources, 82 views (62 table, 4 calendar, 4 form_editor, 10 chart, 2 board),
// 99 relations, 15 auto_increment_id properties mapped to official unique_id.
// The draft schema/notion-schema.v1.json satisfies the counts; the fields the lost
// inventory defined (property names, formulas, filter values, unique_id prefixes)
// remain ASSUMPTION entries, asserted by the intentionally failing last test.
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
    public void TargetSchema_HasNoUnresolvedAssumptions() =>
        Assert.Equal(0, Schema().AssumptionItemCount);
}
