namespace NotionPomodoro.Application.Abstractions;

public interface INotionWorkspaceClient : IDisposable
{
    Task<List<TaskAssignment>> GetActiveAssignmentsAsync(
        DateTime? selectedDate,
        string dataMode = "Test",
        CancellationToken cancellationToken = default);

    Task<List<SessionHistoryEntry>> GetRecentSessionsAsync(
        string dataMode = "Test",
        int limit = 50,
        CancellationToken cancellationToken = default);

    Task<int> GetCompletedFocusCountForTaskAsync(
        string taskId,
        string currentAssignmentId,
        string dataMode = "Test",
        CancellationToken cancellationToken = default);

    Task EnsureProjectAccessAsync(string? projectId, CancellationToken cancellationToken = default);

    Task<string> CreateSessionAsync(
        string name,
        string type,
        int goalMinutes,
        DateTimeOffset started,
        string dataMode = "Test",
        CancellationToken cancellationToken = default);

    Task<string> CreateAllocationAsync(
        string name,
        string kind,
        int minutes,
        string sessionId,
        TaskAssignment? assignment,
        string dataMode = "Test",
        CancellationToken cancellationToken = default);

    Task UpdateSessionAsync(
        TimerState state,
        bool voided,
        double activeMinutes,
        DateTimeOffset ended,
        CancellationToken cancellationToken = default);

    Task UpdateAllocationMinutesAsync(string allocationId, double minutes, CancellationToken cancellationToken = default);

    Task MarkSessionInterruptedAsync(
        TimerState state,
        double activeMinutes,
        DateTimeOffset ended,
        CancellationToken cancellationToken = default);

    Task<bool> FinishSessionAndVerifyAsync(
        TimerState state,
        bool voided,
        double activeMinutes,
        DateTimeOffset ended,
        CancellationToken cancellationToken = default);

    Task UpdateAssignmentInProgressAsync(TaskAssignment assignment, CancellationToken cancellationToken = default);
}

public interface INotionWorkspaceClientFactory
{
    INotionWorkspaceClient Create(
        string token,
        NotionWorkspaceManifest manifest,
        Func<CancellationToken, Task<string>>? refreshToken = null);
}

public interface INotionWorkspaceProvisioner
{
    Task ProvisionCoreAsync(
        string token,
        NotionWorkspaceManifest manifest,
        Action<NotionWorkspaceManifest> saveCheckpoint,
        CancellationToken cancellationToken = default);
}
