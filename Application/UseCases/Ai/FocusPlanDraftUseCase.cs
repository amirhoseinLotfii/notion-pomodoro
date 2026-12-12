using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Application.UseCases.Ai;

public enum FocusPlanSource
{
    Proposer,
    Fallback
}

public sealed record FocusPlanResult(FocusPlanProposal Proposal, FocusPlanSource Source, IReadOnlyList<string> Warnings);

public sealed class FocusPlanDraftUseCase
{
    public const int MaxTaskSummaries = 10;
    public const int MaxTotalInputChars = 2000;
    private static readonly string[] AllowedBlockKinds = ["Focus", "Break"];

    private readonly IFocusPlanProposer? _proposer;

    public FocusPlanDraftUseCase(IFocusPlanProposer? proposer) => _proposer = proposer;

    public async Task<FocusPlanResult> ExecuteAsync(FocusPlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var summaries = request.TaskSummaries ?? [];
        if (summaries.Count > MaxTaskSummaries)
            throw new ArgumentOutOfRangeException(nameof(request), $"At most {MaxTaskSummaries} task summaries are allowed.");
        if (summaries.Sum(s => s?.Length ?? 0) > MaxTotalInputChars)
            throw new ArgumentOutOfRangeException(nameof(request), $"Total input must stay under {MaxTotalInputChars} characters.");

        if (summaries.Count == 0)
            return Fallback(request, summaries, ["ai.plan.emptyinput"]);
        if (!request.ConsentGiven)
            return Fallback(request, summaries, ["ai.plan.consentoff"]);
        if (_proposer is null)
            return Fallback(request, summaries, ["ai.plan.providerpending"]);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var proposal = await _proposer.DraftAsync(request, cancellationToken);
            if (IsValid(proposal, summaries))
                return new FocusPlanResult(proposal, FocusPlanSource.Proposer, []);
            return Fallback(request, summaries, ["ai.plan.invalidoutput"]);
        }
        catch (OperationCanceledException)
        {
            return Fallback(request, summaries, ["ai.plan.providerfailed"]);
        }
        catch (Exception ex) when (ex is not ArgumentException)
        {
            return Fallback(request, summaries, ["ai.plan.providerfailed"]);
        }
    }

    private static bool IsValid(FocusPlanProposal proposal, IReadOnlyList<string> summaries)
    {
        if (proposal.Blocks.Count == 0 || proposal.Blocks.Count > MaxTaskSummaries * 2) return false;
        foreach (var block in proposal.Blocks)
        {
            if (!AllowedBlockKinds.Contains(block.Kind)) return false;
            if (string.IsNullOrWhiteSpace(block.TaskSummary) || !summaries.Contains(block.TaskSummary)) return false;
            if (block.Minutes is < 1 or > 240) return false;
        }
        return true;
    }

    private static FocusPlanResult Fallback(FocusPlanRequest request, IReadOnlyList<string> summaries, IReadOnlyList<string> warnings)
    {
        var blocks = new List<FocusPlanBlock>();
        foreach (var summary in summaries)
        {
            blocks.Add(new FocusPlanBlock("Focus", summary, request.FocusMinutes));
            blocks.Add(new FocusPlanBlock("Break", summary, request.BreakMinutes));
        }
        return new FocusPlanResult(
            new FocusPlanProposal(blocks, [], "deterministic-fallback", 0, 0) { ContainsModelOutput = false },
            FocusPlanSource.Fallback,
            warnings);
    }
}
