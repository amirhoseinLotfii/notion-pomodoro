using NotionPomodoro.Infrastructure.Notion;
using Xunit;

namespace NotionPomodoro.Tests.Provisioning;

// The provisioning target from PROJECT_HANDOFF/08_DATABASE_API_INTEGRATIONS.md and
// PROJECT_HANDOFF/22_SCHEMA_VIEW_CHECKLIST.md is fixed and must never be reduced:
// 29 data sources, 82 views (62 table, 4 calendar, 4 form_editor, 10 chart, 2 board)
// and 15 auto_increment_id display properties mapped to the official unique_id type.
// The provisioner currently implements only the 5-source app-core-v1 manifest, so
// these tests intentionally fail until the full schema provisioning is implemented.
public sealed class ProvisionerTargetSchemaTests
{
    [Fact]
    public void TargetSchema_Defines29DataSources() =>
        Assert.Equal(29, NotionWorkspaceProvisioner.CoreDatabaseSpecs.Count);

    [Fact]
    public void TargetSchema_Defines82Views() =>
        Assert.Equal(82, NotionWorkspaceProvisioner.CoreDatabaseSpecs.Sum(spec => spec.Views.Count));

    [Fact]
    public void TargetSchema_Maps15AutoIncrementIdPropertiesToUniqueId() =>
        Assert.Equal(15, NotionWorkspaceProvisioner.CoreDatabaseSpecs
            .Sum(spec => spec.PropertyTypes.Values.Count(type => type == "unique_id")));

    [Fact]
    public void TargetSchema_Defines4FormEditorViews() =>
        Assert.Equal(4, NotionWorkspaceProvisioner.CoreDatabaseSpecs
            .SelectMany(spec => spec.Views).Count(view => view.Type == "form_editor"));
}
