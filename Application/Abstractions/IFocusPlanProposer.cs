namespace NotionPomodoro.Application.Abstractions;

public sealed record FocusPlanBlock(string Kind, string TaskSummary, int Minutes);

public sealed record FocusPlanRequest(
    string Language,
    int FocusMinutes,
    int BreakMinutes,
    bool ConsentGiven,
    IReadOnlyList<string> TaskSummaries);

public sealed record FocusPlanProposal(
    IReadOnlyList<FocusPlanBlock> Blocks,
    IReadOnlyList<string> Warnings,
    string ProviderId,
    int PromptTokens,
    int CompletionTokens)
{
    public bool ContainsModelOutput { get; init; } = true;
}

public interface IFocusPlanProposer
{
    Task<FocusPlanProposal> DraftAsync(FocusPlanRequest request, CancellationToken cancellationToken);
}
