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
    public string DataMode { get; set; } = "Live";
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
    public string? ProtectedToken { get; set; }
    public string? ProtectedGoogleRefreshToken { get; set; }
    public string? GoogleSubject { get; set; }
    public string? ProtectedNotionRefreshToken { get; set; }
    public string? ProtectedConnectionHandle { get; set; }
    public string? NotionWorkspaceId { get; set; }
    public string? NotionWorkspaceName { get; set; }
    public string? NotionBotId { get; set; }
    public string? PendingNotionRefreshRequestId { get; set; }
    public List<string> PendingNotionRefreshAckIds { get; set; } = [];
    public bool NotionReconnectRequired { get; set; }

    public UserSettings Copy() => new()
    {
        FocusMinutes = FocusMinutes,
        BreakMinutes = BreakMinutes,
        DataMode = DataMode,
        Language = Language,
        ProtectedToken = ProtectedToken,
        ProtectedGoogleRefreshToken = ProtectedGoogleRefreshToken,
        GoogleSubject = GoogleSubject,
        ProtectedNotionRefreshToken = ProtectedNotionRefreshToken,
        ProtectedConnectionHandle = ProtectedConnectionHandle,
        NotionWorkspaceId = NotionWorkspaceId,
        NotionWorkspaceName = NotionWorkspaceName,
        NotionBotId = NotionBotId,
        PendingNotionRefreshRequestId = PendingNotionRefreshRequestId,
        PendingNotionRefreshAckIds = PendingNotionRefreshAckIds is null ? [] : [.. PendingNotionRefreshAckIds],
        NotionReconnectRequired = NotionReconnectRequired
    };

    public bool HasDifferentAssignmentQuerySettings(UserSettings other) =>
        !string.Equals(ProtectedToken, other.ProtectedToken, StringComparison.Ordinal) ||
        NotionClient.NormalizeDataMode(DataMode) != NotionClient.NormalizeDataMode(other.DataMode);
}
