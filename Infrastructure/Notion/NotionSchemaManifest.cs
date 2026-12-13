namespace NotionPomodoro.Infrastructure.Notion;

/// <summary>Checkpoint state for the draft-schema provisioning path (doc 19 "checkpoint و بازیابی").</summary>
public sealed class NotionSchemaManifest
{
    public const string ViewKeySeparator = "\u001f";

    public string GoogleSubject { get; set; } = "";
    public string WorkspaceId { get; set; } = "";
    public string ProvisioningId { get; set; } = "";
    // Optional destination scope, same contract as NotionWorkspaceManifest:
    // when set, provisioned databases are created under this page (fail-closed).
    public string ProvisionParentPageId { get; set; } = "";
    public string SchemaVersion { get; set; } = "";
    public bool IsReady { get; set; }
    public string? PendingSourceName { get; set; }
    public string? PendingViewKey { get; set; }
    public string? PendingRelationKey { get; set; }
    public Dictionary<string, string> SourceIds { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> DatabaseIds { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> ViewIds { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> SkippedItems { get; set; } = new(StringComparer.Ordinal);

    public static string ViewKey(string sourceName, string viewName) => $"{sourceName}{ViewKeySeparator}{viewName}";

    public NotionSchemaManifest Copy() => new()
    {
        GoogleSubject = GoogleSubject,
        WorkspaceId = WorkspaceId,
        ProvisioningId = ProvisioningId,
        ProvisionParentPageId = ProvisionParentPageId,
        SchemaVersion = SchemaVersion,
        IsReady = IsReady,
        PendingSourceName = PendingSourceName,
        PendingViewKey = PendingViewKey,
        PendingRelationKey = PendingRelationKey,
        SourceIds = new Dictionary<string, string>(SourceIds, StringComparer.Ordinal),
        DatabaseIds = new Dictionary<string, string>(DatabaseIds, StringComparer.Ordinal),
        ViewIds = new Dictionary<string, string>(ViewIds, StringComparer.Ordinal),
        SkippedItems = new Dictionary<string, string>(SkippedItems, StringComparer.Ordinal)
    };
}
