using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Application.UseCases.Workspace;

public enum WorkspacePageKind
{
    Today,
    Tasks,
    History
}

public sealed record WorkspacePageData(
    IReadOnlyList<TaskAssignment> Assignments,
    IReadOnlyList<SessionHistoryEntry> Sessions);

public sealed class LoadWorkspacePageUseCase
{
    public async Task<WorkspacePageData> ExecuteAsync(
        INotionWorkspaceClient client,
        WorkspacePageKind page,
        DateTime selectedDate,
        string dataMode,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        return page switch
        {
            WorkspacePageKind.Today => new(
                await client.GetActiveAssignmentsAsync(selectedDate.Date, dataMode, cancellationToken),
                []),
            WorkspacePageKind.Tasks => new(
                await client.GetActiveAssignmentsAsync(null, dataMode, cancellationToken),
                []),
            WorkspacePageKind.History => new(
                [],
                await client.GetRecentSessionsAsync(dataMode, 50, cancellationToken)),
            _ => throw new ArgumentOutOfRangeException(nameof(page), page, "Unsupported workspace page.")
        };
    }
}
