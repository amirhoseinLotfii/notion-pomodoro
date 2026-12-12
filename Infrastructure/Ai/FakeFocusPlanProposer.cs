using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Infrastructure.Ai;

/// <summary>
/// Deterministic offline adapter used while no external AI provider is approved.
/// Produces an alternating Focus/Break plan from the task order in the request.
/// Performs no network I/O and consumes no external service.
/// </summary>
public sealed class FakeFocusPlanProposer : IFocusPlanProposer
{
    public Task<FocusPlanProposal> DraftAsync(FocusPlanRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var blocks = new List<FocusPlanBlock>();
        foreach (var summary in request.TaskSummaries)
        {
            blocks.Add(new FocusPlanBlock("Focus", summary, request.FocusMinutes));
            blocks.Add(new FocusPlanBlock("Break", summary, request.BreakMinutes));
        }
        return Task.FromResult(new FocusPlanProposal(blocks, [], "fake-local", 10, 20));
    }
}
