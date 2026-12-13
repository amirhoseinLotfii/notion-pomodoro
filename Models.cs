namespace NotionPomodoro;

public sealed record TaskAssignment(
    string Id,
    string TaskId,
    string Name,
    string AssignmentName,
    string? ProjectId,
    string Display,
    string TaskUrl,
    DateTimeOffset? PlannedStart,
    string Status = "Not Started",
    string DataMode = "Live",
    DateTimeOffset? DueDate = null)
{
    public override string ToString() => Display;
}

public sealed record SessionHistoryEntry(
    string Id,
    string Name,
    string Type,
    string Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt,
    double? GoalMinutes,
    double? ActiveMinutes);

public sealed class TimerState
{
    public string Type { get; set; } = "Pomodoro Focus";
    public string DataMode { get; set; } = "Test";
    public string? AssignmentId { get; set; }
    public string? AssignmentName { get; set; }
    public string? ProjectId { get; set; }
    public string? TaskUrl { get; set; }
    public string SessionId { get; set; } = "";
    public string AllocationId { get; set; } = "";
    public DateTimeOffset Started { get; set; }
    public int GoalMinutes { get; set; }
    public double PausedSeconds { get; set; }
    public DateTimeOffset? PausedAt { get; set; }
    public DateTimeOffset? EndAt { get; set; }
    public int RemainingSeconds { get; set; }
    public bool IsPaused { get; set; }
}

public sealed class UserSettings
{
    public int FocusMinutes { get; set; } = 25;
    public int BreakMinutes { get; set; } = 5;
    public string DataMode { get; set; } = "Test";
    public string Language { get; set; } = "en";
    public string Theme { get; set; } = "System";
    public bool CompletionSoundEnabled { get; set; } = true;
    public bool FocusPlanAiEnabled { get; set; } = false;
    public string? ProtectedToken { get; set; }
    public string? ProtectedGoogleRefreshToken { get; set; }
    public string? GoogleSubject { get; set; }
    public string? ProtectedNotionRefreshToken { get; set; }
    public string? ProtectedConnectionHandle { get; set; }
    public string? NotionWorkspaceId { get; set; }
    public string? NotionWorkspaceName { get; set; }
    public string? NotionBotId { get; set; }
    public NotionWorkspaceManifest? NotionWorkspaceManifest { get; set; }
    public string? PendingNotionRefreshRequestId { get; set; }
    public List<string> PendingNotionRefreshAckIds { get; set; } = [];
    public bool NotionReconnectRequired { get; set; }

    public UserSettings Copy() => new()
    {
        FocusMinutes = FocusMinutes,
        BreakMinutes = BreakMinutes,
        DataMode = DataMode,
        Language = Language,
        Theme = Theme,
        CompletionSoundEnabled = CompletionSoundEnabled,
        FocusPlanAiEnabled = FocusPlanAiEnabled,
        ProtectedToken = ProtectedToken,
        ProtectedGoogleRefreshToken = ProtectedGoogleRefreshToken,
        GoogleSubject = GoogleSubject,
        ProtectedNotionRefreshToken = ProtectedNotionRefreshToken,
        ProtectedConnectionHandle = ProtectedConnectionHandle,
        NotionWorkspaceId = NotionWorkspaceId,
        NotionWorkspaceName = NotionWorkspaceName,
        NotionBotId = NotionBotId,
        NotionWorkspaceManifest = NotionWorkspaceManifest?.Copy(),
        PendingNotionRefreshRequestId = PendingNotionRefreshRequestId,
        PendingNotionRefreshAckIds = PendingNotionRefreshAckIds is null ? [] : [.. PendingNotionRefreshAckIds],
        NotionReconnectRequired = NotionReconnectRequired
    };

    public bool HasDifferentAssignmentQuerySettings(UserSettings other) =>
        !string.Equals(ProtectedToken, other.ProtectedToken, StringComparison.Ordinal) ||
        !string.Equals(GoogleSubject, other.GoogleSubject, StringComparison.Ordinal) ||
        !string.Equals(NotionWorkspaceId, other.NotionWorkspaceId, StringComparison.Ordinal) ||
        NotionClient.NormalizeDataMode(DataMode) != NotionClient.NormalizeDataMode(other.DataMode);

    public bool HasReadyNotionWorkspace =>
        NotionWorkspaceManifest?.BelongsTo(GoogleSubject, NotionWorkspaceId) == true &&
        NotionWorkspaceManifest.IsCoreReady;
}

public sealed class NotionWorkspaceManifest
{
    public const string CurrentCoreSchemaVersion = "app-core-v1";
    public const string Assignments = "Assignments";
    public const string Tasks = "Tasks";
    public const string Sessions = "Sessions";
    public const string Allocations = "Allocations";
    public const string Projects = "Projects";

    public string GoogleSubject { get; set; } = "";
    public string WorkspaceId { get; set; } = "";
    public string ProvisioningId { get; set; } = "";
    // Optional destination scope: when set, every provisioned database is created
    // under this Notion page instead of the workspace root, and provisioning
    // verifies access to it before the first create (fail-closed).
    public string ProvisionParentPageId { get; set; } = "";
    public string? PendingDatabaseName { get; set; }
    public string? PendingRelation { get; set; }
    public string? CoreSchemaVersion { get; set; }
    public Dictionary<string, string> DatabaseIds { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> DataSourceIds { get; set; } = new(StringComparer.Ordinal);

    public bool IsCoreReady =>
        string.Equals(CoreSchemaVersion, CurrentCoreSchemaVersion, StringComparison.Ordinal) &&
        DataSourceIds is not null && DatabaseIds is not null &&
        RequiredKeys.All(key => HasId(DataSourceIds, key) && HasId(DatabaseIds, key)) &&
        string.IsNullOrWhiteSpace(PendingDatabaseName) && string.IsNullOrWhiteSpace(PendingRelation);

    public bool BelongsTo(string? googleSubject, string? workspaceId) =>
        !string.IsNullOrWhiteSpace(GoogleSubject) && !string.IsNullOrWhiteSpace(WorkspaceId) &&
        string.Equals(GoogleSubject, googleSubject, StringComparison.Ordinal) &&
        string.Equals(WorkspaceId, workspaceId, StringComparison.Ordinal);

    public NotionWorkspaceManifest Copy() => new()
    {
        GoogleSubject = GoogleSubject,
        WorkspaceId = WorkspaceId,
        ProvisioningId = ProvisioningId,
        ProvisionParentPageId = ProvisionParentPageId,
        PendingDatabaseName = PendingDatabaseName,
        PendingRelation = PendingRelation,
        CoreSchemaVersion = CoreSchemaVersion,
        DatabaseIds = DatabaseIds is null ? new(StringComparer.Ordinal) : new(DatabaseIds, StringComparer.Ordinal),
        DataSourceIds = DataSourceIds is null ? new(StringComparer.Ordinal) : new(DataSourceIds, StringComparer.Ordinal)
    };

    public string GetDataSourceId(string name)
    {
        if (!IsCoreReady || !DataSourceIds.TryGetValue(name, out var id) || string.IsNullOrWhiteSpace(id))
            throw new InvalidOperationException("The Notion workspace setup is not complete for this account.");
        return id;
    }

    private static readonly string[] RequiredKeys = [Assignments, Tasks, Sessions, Allocations, Projects];

    private static bool HasId(Dictionary<string, string> ids, string name) =>
        ids.TryGetValue(name, out var id) && !string.IsNullOrWhiteSpace(id);
}
