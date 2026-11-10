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
    string DataMode = "Live")
{
    public override string ToString() => Display;
}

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

    public bool HasDifferentAssignmentQuerySettings(UserSettings other) =>
        !string.Equals(ProtectedToken, other.ProtectedToken, StringComparison.Ordinal) ||
        NotionClient.NormalizeDataMode(DataMode) != NotionClient.NormalizeDataMode(other.DataMode);
}
