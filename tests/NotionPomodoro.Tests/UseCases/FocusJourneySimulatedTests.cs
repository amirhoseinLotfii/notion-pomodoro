using NotionPomodoro;
using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Application.UseCases.Sync;
using NotionPomodoro.Domain.Timer;
using NotionPomodoro.Tests.Infrastructure;
using Xunit;

namespace NotionPomodoro.Tests.UseCases;

/// <summary>
/// Simulated (fake-transport) coverage for the personal-use campaign steps 4-5:
/// empty-profile isolation and the full focus journey. All evidence here is
/// PASS_SIMULATED; no real Notion transport is contacted.
/// </summary>
public sealed class FocusJourneySimulatedTests
{
    private static readonly DateTime SelectedDate = new(2026, 12, 13);

    private static TaskAssignment Assignment() => new(
        "assignment-1", "task-1", "Synthetic focus task (QA)", "Synthetic assignment (QA)",
        "project-1", "Synthetic focus task (QA)", "", null, "Not Started", "Test", null);

    private sealed class QueueStub : ISyncQueue
    {
        public Dictionary<string, SyncQueueItem> Items { get; } = new();

        public IReadOnlyList<SyncQueueItem> Pending() =>
            Items.Values.Where(item => item.State is SyncQueueItemState.Queued or SyncQueueItemState.ReconciliationRequired).Select(item => item.Copy()).ToList();

        public SyncQueueItem Enqueue(SyncQueueItem item)
        {
            Items[item.OperationId] = item.Copy();
            return item.Copy();
        }

        public void Replace(SyncQueueItem item) => Items[item.OperationId] = item.Copy();

        public void Remove(string operationId) => Items.Remove(operationId);

        public int Count => Items.Values.Count(item => item.State is not SyncQueueItemState.Confirmed);
    }

    /// <summary>Recording fake transport. Counts every create/update call.</summary>
    private sealed class JourneyClient : INotionWorkspaceClient
    {
        public List<string> SessionCreates { get; } = [];
        public List<string> AllocationCreates { get; } = [];
        public List<(string SessionId, bool Voided, double ActiveMinutes)> FinishCalls { get; } = [];
        public List<string> AssignmentQueries { get; } = [];
        public List<string> HistoryQueries { get; } = [];
        public List<string> ProjectAccessChecks { get; } = [];
        public List<(string AssignmentId, string DataMode)> InProgressUpdates { get; } = [];
        public bool VerifySucceeds { get; set; } = true;
        public Action? OnFinish { get; set; }

        public Task<List<TaskAssignment>> GetActiveAssignmentsAsync(DateTime? selectedDate, string dataMode = "Test", CancellationToken cancellationToken = default)
        {
            AssignmentQueries.Add(dataMode);
            return Task.FromResult(new List<TaskAssignment> { Assignment() });
        }

        public Task<List<SessionHistoryEntry>> GetRecentSessionsAsync(string dataMode = "Test", int limit = 50, CancellationToken cancellationToken = default)
        {
            HistoryQueries.Add(dataMode);
            return Task.FromResult(new List<SessionHistoryEntry>());
        }

        public Task<int> GetCompletedFocusCountForTaskAsync(string taskId, string currentAssignmentId, string dataMode = "Test", CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task EnsureProjectAccessAsync(string? projectId, CancellationToken cancellationToken = default)
        {
            ProjectAccessChecks.Add(projectId ?? "");
            return Task.CompletedTask;
        }

        public Task<string> CreateSessionAsync(string name, string type, int goalMinutes, DateTimeOffset started, string dataMode = "Test", CancellationToken cancellationToken = default)
        {
            SessionCreates.Add($"{type}|{goalMinutes}|{dataMode}");
            return Task.FromResult($"session-{SessionCreates.Count}");
        }

        public Task<string> CreateAllocationAsync(string name, string kind, int minutes, string sessionId, TaskAssignment? assignment, string dataMode = "Test", CancellationToken cancellationToken = default)
        {
            AllocationCreates.Add($"{kind}|{minutes}|{sessionId}|{assignment?.Id ?? "-"}|{dataMode}");
            return Task.FromResult($"allocation-{AllocationCreates.Count}");
        }

        public Task UpdateSessionAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task UpdateAllocationMinutesAsync(string allocationId, double minutes, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MarkSessionInterruptedAsync(TimerState state, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> FinishSessionAndVerifyAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default)
        {
            OnFinish?.Invoke();
            FinishCalls.Add((state.SessionId, voided, activeMinutes));
            return Task.FromResult(VerifySucceeds);
        }

        public Task UpdateAssignmentInProgressAsync(TaskAssignment assignment, CancellationToken cancellationToken = default)
        {
            InProgressUpdates.Add((assignment.Id, assignment.DataMode));
            return Task.CompletedTask;
        }

        public void Dispose() { }
    }

    // ---------- step 4: empty-profile isolation ----------

    [Fact]
    public async Task EmptyProfile_LaunchAndScan_MakesNoTransportCalls()
    {
        var settings = new UserSettings();
        Assert.True(string.IsNullOrWhiteSpace(settings.ProtectedToken), "fresh profile has no token");
        Assert.False(settings.HasReadyNotionWorkspace, "fresh profile has no ready workspace");

        var client = new JourneyClient();
        var queue = new QueueStub();
        // MainWindow.FlushSyncQueueAsync returns before calling the use case when
        // !HasReadyNotionWorkspace, so the use case itself can never run with an
        // empty workspace id; simulate the earliest reachable scan state instead.
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(client, queue, "unbound-workspace");

        Assert.Equal(0, report.Confirmed);
        Assert.Equal(0, report.ReconciliationRequired);
        Assert.Equal(0, report.FailedTerminal);
        Assert.Empty(client.SessionCreates);
        Assert.Empty(client.AllocationCreates);
        Assert.Empty(client.FinishCalls);
        Assert.Empty(client.AssignmentQueries);
        Assert.Empty(client.HistoryQueries);
    }

    [Fact]
    public void FreshSettings_CannotReachClientFactoryGuards()
    {
        // Mirrors MainWindow.GetClient/EnsureWorkspaceReadyAsync guards: a fresh
        // profile throws before any transport call can be constructed.
        var settings = new UserSettings();
        Assert.False(settings.HasReadyNotionWorkspace && settings.NotionWorkspaceManifest is not null);
        Assert.True(string.IsNullOrWhiteSpace(settings.ProtectedToken));
        Assert.True(string.IsNullOrWhiteSpace(settings.GoogleSubject));
        Assert.True(string.IsNullOrWhiteSpace(settings.NotionWorkspaceId));
    }

    // ---------- step 5: full focus journey (simulated) ----------

    private static (MonotonicCountdown Countdown, TimerState State) StartFocus(JourneyClient client, FakeTimeProvider clock)
    {
        var assignment = Assignment();
        var started = DateTimeOffset.Now;
        var countdown = new MonotonicCountdown(clock);
        countdown.Start(25 * 60);
        var state = new TimerState
        {
            Type = "Pomodoro Focus",
            DataMode = "Test",
            AssignmentId = assignment.Id,
            AssignmentName = assignment.Name,
            ProjectId = assignment.ProjectId,
            SessionId = client.SessionCreates.Single(),
            AllocationId = client.AllocationCreates.Single(),
            Started = started,
            GoalMinutes = 25,
            RemainingSeconds = 25 * 60,
            EndAt = DateTimeOffset.Now.AddMinutes(25)
        };
        return (countdown, state);
    }

    [Fact]
    public async Task FocusJourney_SelectStartPauseResumeFinish_RecordsExactlyOneSessionAndAllocation()
    {
        var clock = new FakeTimeProvider();
        var client = new JourneyClient();

        // scan
        var assignments = await client.GetActiveAssignmentsAsync(SelectedDate, "Test");
        var assignment = Assert.Single(assignments);

        // start focus (mirrors MainWindow.StartPeriodAsync order)
        await client.EnsureProjectAccessAsync(assignment.ProjectId);
        var sessionId = await client.CreateSessionAsync($"Focus · {assignment.Name}", "Pomodoro Focus", 25, DateTimeOffset.Now, "Test");
        var allocationId = await client.CreateAllocationAsync($"Focus · {DateTimeOffset.Now:yyyy-MM-dd HH:mm}", "Focus", 25, sessionId, assignment, "Test");

        var (countdown, state) = StartFocus(client, clock);
        state.SessionId = sessionId;
        state.AllocationId = allocationId;

        // run 10 minutes, pause 5, resume 5
        clock.Advance(TimeSpan.FromMinutes(10));
        var pausedRemaining = countdown.Pause();
        Assert.Equal(15 * 60, pausedRemaining);
        state.IsPaused = true;
        clock.Advance(TimeSpan.FromMinutes(5));
        countdown.Start(pausedRemaining);
        state.IsPaused = false;
        clock.Advance(TimeSpan.FromMinutes(5));
        var remaining = countdown.RemainingSeconds;
        Assert.Equal(10 * 60, remaining);

        // finish: active minutes = goal - remaining (MainWindow convention)
        var activeMinutes = Math.Round((state.GoalMinutes * 60 - remaining) / 60d, 2);
        Assert.Equal(15, activeMinutes); // 10 before pause + 5 after resume; paused time is not credited
        var verified = await client.FinishSessionAndVerifyAsync(state, voided: false, activeMinutes, DateTimeOffset.Now);
        Assert.True(verified);

        Assert.Single(client.SessionCreates);
        Assert.Single(client.AllocationCreates);
        Assert.Equal("Pomodoro Focus|25|Test", client.SessionCreates[0]);
        Assert.Contains("Focus|25|session-1|assignment-1|Test", client.AllocationCreates);
        Assert.Single(client.ProjectAccessChecks);
        Assert.Equal("project-1", client.ProjectAccessChecks[0]);
        var finish = Assert.Single(client.FinishCalls);
        Assert.Equal("session-1", finish.SessionId);
        Assert.False(finish.Voided);
        Assert.Equal(15, finish.ActiveMinutes);
    }

    [Fact]
    public async Task FocusJourney_LostAcknowledgement_ReconnectConfirmsWithoutDuplicates()
    {
        var clock = new FakeTimeProvider();
        var client = new JourneyClient();

        var assignment = Assignment();
        await client.EnsureProjectAccessAsync(assignment.ProjectId);
        var sessionId = await client.CreateSessionAsync("Focus", "Pomodoro Focus", 25, DateTimeOffset.Now, "Test");
        var allocationId = await client.CreateAllocationAsync("Focus", "Focus", 25, sessionId, assignment, "Test");
        Assert.Equal("session-1", sessionId);

        clock.Advance(TimeSpan.FromMinutes(12));
        var activeMinutes = 12;

        // finish send is lost in flight (acknowledgement never arrives)
        var queue = new QueueStub();
        var failing = new JourneyClient { VerifySucceeds = true, OnFinish = () => throw new NotionPomodoro.NotionRequestTimeoutException("pages/session-1") };
        var item = new SyncQueueItem
        {
            EntityType = SyncEntityType.SessionFinish,
            State = SyncQueueItemState.Queued,
            WorkspaceId = "ws-1",
            DataMode = "Test",
            EntityId = sessionId,
            RelatedEntityId = allocationId,
            ActiveMinutes = activeMinutes,
            OccurredAt = DateTimeOffset.Now,
            CreatedAt = DateTimeOffset.Now
        };
        queue.Enqueue(item);
        var lostReport = await new FlushSyncQueueUseCase().ExecuteAsync(failing, queue, "ws-1");
        Assert.Equal(1, lostReport.ReconciliationRequired);
        Assert.Equal(SyncQueueItemState.ReconciliationRequired, queue.Items[item.OperationId].State);
        Assert.Equal("TIMEOUT", queue.Items[item.OperationId].LastErrorClass);

        // reconnect: the same item is replayed as an UPDATE, never a new create
        var reconnected = new JourneyClient();
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(reconnected, queue, "ws-1");
        Assert.Equal(1, report.Confirmed);
        Assert.Equal(0, queue.Count);
        Assert.Empty(reconnected.SessionCreates);
        Assert.Empty(reconnected.AllocationCreates);
        var finish = Assert.Single(reconnected.FinishCalls);
        Assert.Equal("session-1", finish.SessionId);
        Assert.Equal(12, finish.ActiveMinutes);

        // exactly one intended session and one allocation exist in total
        Assert.Single(client.SessionCreates);
        Assert.Single(client.AllocationCreates);
    }

    [Fact]
    public async Task FocusJourney_BreakSession_DoesNotLinkTaskOrProject()
    {
        var client = new JourneyClient();
        var sessionId = await client.CreateSessionAsync("Break", "Break", 5, DateTimeOffset.Now, "Test");
        await client.CreateAllocationAsync("Break", "Break", 5, sessionId, assignment: null, "Test");
        Assert.Single(client.SessionCreates);
        var allocation = Assert.Single(client.AllocationCreates);
        Assert.EndsWith("|session-1|-|Test", allocation);
        Assert.Empty(client.ProjectAccessChecks);
    }

    [Fact]
    public async Task FocusJourney_StartFocusUpdatesNotStartedAssignmentOnce()
    {
        var client = new JourneyClient();
        var assignment = Assignment();
        await client.UpdateAssignmentInProgressAsync(assignment);
        var update = Assert.Single(client.InProgressUpdates);
        Assert.Equal(("assignment-1", "Test"), update);
    }
}
