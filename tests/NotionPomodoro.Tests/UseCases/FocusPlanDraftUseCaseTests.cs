using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Application.UseCases.Ai;
using NotionPomodoro.Infrastructure.Ai;
using Xunit;

namespace NotionPomodoro.Tests.UseCases;

public sealed class FocusPlanDraftUseCaseTests
{
    private static readonly string[] Summaries = ["task-fixture-alpha", "task-fixture-beta"];

    private static FocusPlanRequest Request(bool consent = true, string[]? summaries = null) =>
        new(Language: "en", FocusMinutes: 25, BreakMinutes: 5, ConsentGiven: consent, TaskSummaries: summaries ?? Summaries);

    [Fact]
    public async Task Execute_WithoutConsent_ReturnsDeterministicFallbackWithoutCallingProvider()
    {
        var proposer = new RecordingFakeFocusPlanProposer();
        var useCase = new FocusPlanDraftUseCase(proposer);
        var result = await useCase.ExecuteAsync(Request(consent: false), CancellationToken.None);

        Assert.False(proposer.Called);
        Assert.Equal(FocusPlanSource.Fallback, result.Source);
        Assert.False(result.Proposal.ContainsModelOutput);
        Assert.Contains(result.Warnings, w => w == "ai.plan.consentoff");
    }

    [Fact]
    public async Task Execute_WithConsentAndValidProposal_ReturnsProviderResultMarkedAsModelOutput()
    {
        var proposer = new RecordingFakeFocusPlanProposer();
        var useCase = new FocusPlanDraftUseCase(proposer);
        var result = await useCase.ExecuteAsync(Request(), CancellationToken.None);

        Assert.True(proposer.Called);
        Assert.Equal(FocusPlanSource.Proposer, result.Source);
        Assert.True(result.Proposal.ContainsModelOutput);
        Assert.All(result.Proposal.Blocks, b => Assert.Contains(b.TaskSummary, Summaries));
    }

    [Fact]
    public async Task Execute_WithTooManyTasks_Throws()
    {
        var useCase = new FocusPlanDraftUseCase(new RecordingFakeFocusPlanProposer());
        var request = Request(summaries: Enumerable.Range(1, 11).Select(i => $"task-fixture-{i}").ToArray());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => useCase.ExecuteAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Execute_WithOversizedTotalInput_Throws()
    {
        var useCase = new FocusPlanDraftUseCase(new RecordingFakeFocusPlanProposer());
        var request = Request(summaries: [new string('x', 2500)]);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => useCase.ExecuteAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Execute_WhenProposerThrows_ReturnsFallbackWithProviderFailureWarning()
    {
        var useCase = new FocusPlanDraftUseCase(new ThrowingFakeFocusPlanProposer());
        var result = await useCase.ExecuteAsync(Request(), CancellationToken.None);

        Assert.Equal(FocusPlanSource.Fallback, result.Source);
        Assert.False(result.Proposal.ContainsModelOutput);
        Assert.Contains(result.Warnings, w => w == "ai.plan.providerfailed");
    }

    [Fact]
    public async Task Execute_WithUnauthorizedBlockKind_RejectsAtBoundaryAndFallsBack()
    {
        var proposer = new FixedFakeFocusPlanProposer([new FocusPlanBlock("MutateNotion", "task-fixture-alpha", 25)]);
        var useCase = new FocusPlanDraftUseCase(proposer);
        var result = await useCase.ExecuteAsync(Request(), CancellationToken.None);

        Assert.Equal(FocusPlanSource.Fallback, result.Source);
        Assert.False(result.Proposal.ContainsModelOutput);
        Assert.Contains(result.Warnings, w => w == "ai.plan.invalidoutput");
    }

    [Fact]
    public async Task Execute_WithProposalReferencingUnknownTask_RejectsAtBoundaryAndFallsBack()
    {
        var proposer = new FixedFakeFocusPlanProposer([new FocusPlanBlock("Focus", "task-fixture-not-in-input", 25)]);
        var useCase = new FocusPlanDraftUseCase(proposer);
        var result = await useCase.ExecuteAsync(Request(), CancellationToken.None);

        Assert.Equal(FocusPlanSource.Fallback, result.Source);
        Assert.Contains(result.Warnings, w => w == "ai.plan.invalidoutput");
    }

    [Fact]
    public async Task Execute_WithCancelledToken_ReturnsFallbackWithoutThrowing()
    {
        var useCase = new FocusPlanDraftUseCase(new RecordingFakeFocusPlanProposer());
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var result = await useCase.ExecuteAsync(Request(), cts.Token);

        Assert.Equal(FocusPlanSource.Fallback, result.Source);
        Assert.Contains(result.Warnings, w => w == "ai.plan.providerfailed");
    }

    [Fact]
    public async Task Execute_EmptyTaskSummaries_ReturnsFallbackWithoutCallingProvider()
    {
        var proposer = new RecordingFakeFocusPlanProposer();
        var useCase = new FocusPlanDraftUseCase(proposer);
        var result = await useCase.ExecuteAsync(Request(summaries: []), CancellationToken.None);

        Assert.False(proposer.Called);
        Assert.Equal(FocusPlanSource.Fallback, result.Source);
        Assert.Contains(result.Warnings, w => w == "ai.plan.emptyinput");
    }

    [Fact]
    public async Task Execute_WithFakeProvider_ProducesGroundedAlternatingBlocks()
    {
        var useCase = new FocusPlanDraftUseCase(new FakeFocusPlanProposer());
        var result = await useCase.ExecuteAsync(Request(), CancellationToken.None);

        Assert.Equal(FocusPlanSource.Proposer, result.Source);
        Assert.Equal(Summaries.Length, result.Proposal.Blocks.Count(b => b.Kind == "Focus"));
        Assert.All(result.Proposal.Blocks.Where(b => b.Kind == "Focus"), b => Assert.Equal(25, b.Minutes));
        Assert.All(result.Proposal.Blocks.Where(b => b.Kind == "Break"), b => Assert.Equal(5, b.Minutes));
    }
}

public sealed class RecordingFakeFocusPlanProposer : IFocusPlanProposer
{
    public bool Called { get; private set; }

    public Task<FocusPlanProposal> DraftAsync(FocusPlanRequest request, CancellationToken ct)
    {
        Called = true;
        var blocks = new List<FocusPlanBlock>();
        foreach (var summary in request.TaskSummaries)
        {
            blocks.Add(new FocusPlanBlock("Focus", summary, request.FocusMinutes));
            blocks.Add(new FocusPlanBlock("Break", summary, request.BreakMinutes));
        }
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(new FocusPlanProposal(blocks, [], "fake-recording", 10, 20));
    }
}

public sealed class ThrowingFakeFocusPlanProposer : IFocusPlanProposer
{
    public Task<FocusPlanProposal> DraftAsync(FocusPlanRequest request, CancellationToken ct) =>
        Task.FromException<FocusPlanProposal>(new InvalidOperationException("simulated provider failure"));
}

public sealed class FixedFakeFocusPlanProposer : IFocusPlanProposer
{
    private readonly IReadOnlyList<FocusPlanBlock> _blocks;
    public FixedFakeFocusPlanProposer(IReadOnlyList<FocusPlanBlock> blocks) => _blocks = blocks;
    public Task<FocusPlanProposal> DraftAsync(FocusPlanRequest request, CancellationToken ct) =>
        Task.FromResult(new FocusPlanProposal(_blocks, [], "fake-fixed", 10, 20));
}
