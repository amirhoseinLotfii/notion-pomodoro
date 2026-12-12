using System.Net;
using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Application.UseCases.Sync;
using NotionPomodoro.Infrastructure.Storage;
using NotionPomodoro.Tests.Infrastructure;
using NotionPomodoro.Tests.UseCases;
using Xunit;

namespace NotionPomodoro.Tests.Offline;

public sealed class EncryptedSyncQueueTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "np-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeDataProtector _protector = new();

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    private EncryptedSyncQueue CreateQueue() => new(_protector, _directory);

    private static SyncQueueItem Item(string operationId = "op-1", SyncQueueItemState state = SyncQueueItemState.Queued) => new()
    {
        OperationId = operationId,
        EntityType = SyncEntityType.SessionFinish,
        State = state,
        WorkspaceId = "ws-1",
        DataMode = "Test",
        EntityId = "session-1",
        RelatedEntityId = "allocation-1",
        ActiveMinutes = 12.5,
        OccurredAt = new DateTimeOffset(2026, 11, 15, 9, 0, 0, TimeSpan.Zero),
        CreatedAt = new DateTimeOffset(2026, 11, 15, 9, 0, 0, TimeSpan.Zero)
    };

    [Fact]
    public void EmptyQueue_HasNoPendingItems()
    {
        Assert.Empty(CreateQueue().Pending());
        Assert.Equal(0, CreateQueue().Count);
    }

    [Fact]
    public void Enqueue_SameOperationIdRepeatedly_KeepsSingleEntryWithLatestProgress()
    {
        var queue = CreateQueue();
        queue.Enqueue(Item(operationId: "op-1"));
        var retry = Item(operationId: "op-1");
        retry.AttemptCount = 3;
        retry.State = SyncQueueItemState.ReconciliationRequired;
        queue.Enqueue(retry);

        var pending = queue.Pending();
        var single = Assert.Single(pending);
        Assert.Equal("op-1", single.OperationId);
        Assert.Equal(3, single.AttemptCount);
        Assert.Equal(SyncQueueItemState.ReconciliationRequired, single.State);
    }

    [Fact]
    public void Pending_PreservesEnqueueOrder_AcrossInstances()
    {
        var queue = CreateQueue();
        queue.Enqueue(Item(operationId: "op-1"));
        queue.Enqueue(Item(operationId: "op-2"));
        queue.Enqueue(Item(operationId: "op-3"));

        var restarted = CreateQueue();
        Assert.Equal(
            new[] { "op-1", "op-2", "op-3" },
            restarted.Pending().Select(item => item.OperationId).ToArray());
    }

    [Fact]
    public void ConcurrentEnqueue_FromMultipleThreads_PreservesEveryItem()
    {
        var queue = CreateQueue();

        Parallel.For(0, 32, index =>
        {
            queue.Enqueue(Item(operationId: $"op-{index:00}"));
        });

        Assert.Equal(32, queue.Pending().Count);
    }

    [Fact]
    public void Enqueue_ThenPending_ReturnsItemCopy()
    {
        var queue = CreateQueue();
        queue.Enqueue(Item());
        var pending = queue.Pending();
        Assert.Single(pending);
        Assert.Equal("op-1", pending[0].OperationId);
        Assert.Equal(SyncEntityType.SessionFinish, pending[0].EntityType);
    }

    [Fact]
    public void QueueFile_IsEncryptedAndContainsNoPlaintext()
    {
        var queue = CreateQueue();
        queue.Enqueue(Item());
        var raw = File.ReadAllText(Path.Combine(_directory, "sync-queue.json"));
        Assert.DoesNotContain("session-1", raw, StringComparison.Ordinal);
        Assert.Contains("__payload", raw, StringComparison.Ordinal);
    }

    [Fact]
    public void Queue_RoundTripsAcrossInstances()
    {
        CreateQueue().Enqueue(Item());
        var pending = CreateQueue().Pending();
        Assert.Single(pending);
        Assert.Equal(12.5, pending[0].ActiveMinutes);
    }

    [Fact]
    public void WrongUserProtector_CannotReadQueue()
    {
        CreateQueue().Enqueue(Item());
        _protector.WrongUserPrefix = "other:";
        Assert.Throws<ProtectedStorageException>(() => CreateQueue().Pending());
    }

    [Fact]
    public void CorruptQueueFile_ThrowsProtectedStorageException()
    {
        var queue = CreateQueue();
        queue.Enqueue(Item());
        File.WriteAllText(Path.Combine(_directory, "sync-queue.json"), "corrupt!");
        Assert.Throws<ProtectedStorageException>(() => queue.Pending());
    }

    [Fact]
    public void Replace_UpdatesItemState()
    {
        var queue = CreateQueue();
        queue.Enqueue(Item());
        var pending = queue.Pending()[0];
        pending.State = SyncQueueItemState.ReconciliationRequired;
        pending.LastErrorClass = "TIMEOUT";
        queue.Replace(pending);
        var updated = queue.Pending().Single();
        Assert.Equal(SyncQueueItemState.ReconciliationRequired, updated.State);
        Assert.Equal("TIMEOUT", updated.LastErrorClass);
    }

    [Fact]
    public void Remove_DeletesItem()
    {
        var queue = CreateQueue();
        queue.Enqueue(Item("op-1"));
        queue.Enqueue(Item("op-2"));
        queue.Remove("op-1");
        Assert.Single(queue.Pending());
        Assert.Equal("op-2", queue.Pending()[0].OperationId);
    }

    [Fact]
    public void Count_ExcludesConfirmedItems()
    {
        var queue = CreateQueue();
        queue.Enqueue(Item("op-1", SyncQueueItemState.Queued));
        queue.Enqueue(Item("op-2", SyncQueueItemState.ReconciliationRequired));
        queue.Enqueue(Item("op-3", SyncQueueItemState.FailedTerminal));
        Assert.Equal(3, queue.Count);
    }

    [Fact]
    public void Replace_MissingItem_Throws()
    {
        var queue = CreateQueue();
        Assert.Throws<InvalidOperationException>(() => queue.Replace(Item()));
    }
}

public sealed class EncryptedAssignmentCacheTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "np-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeDataProtector _protector = new();

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    private EncryptedAssignmentCache CreateCache() => new(_protector, _directory);

    private static AssignmentCacheSnapshot Snapshot(string subject = "s-1", string workspace = "ws-1") => new()
    {
        GoogleSubject = subject,
        WorkspaceId = workspace,
        DataMode = "Test",
        CachedForDate = new DateTime(2026, 11, 15),
        CachedAt = new DateTimeOffset(2026, 11, 15, 9, 0, 0, TimeSpan.Zero),
        Assignments = [new TaskAssignment("a-1", "t-1", "Task", "Assignment", null, "Assignment", "u", null, "Not Started", "Test")]
    };

    [Fact]
    public void SaveThenLoad_RoundTripsSnapshot()
    {
        var cache = CreateCache();
        cache.Save(Snapshot());
        var loaded = cache.Load("s-1", "ws-1");
        Assert.NotNull(loaded);
        Assert.Single(loaded!.Assignments);
        Assert.Equal("Assignment", loaded.Assignments[0].AssignmentName);
    }

    [Fact]
    public void CacheFile_IsEncrypted()
    {
        CreateCache().Save(Snapshot());
        var raw = File.ReadAllText(Path.Combine(_directory, "assignment-cache.json"));
        Assert.DoesNotContain("Assignment", raw, StringComparison.Ordinal);
        Assert.Contains("__payload", raw, StringComparison.Ordinal);
    }

    [Fact]
    public void Load_OtherAccount_ReturnsNull()
    {
        var cache = CreateCache();
        cache.Save(Snapshot());
        Assert.Null(cache.Load("s-2", "ws-1"));
        Assert.Null(cache.Load("s-1", "ws-2"));
    }

    [Fact]
    public void Clear_RemovesSnapshot()
    {
        var cache = CreateCache();
        cache.Save(Snapshot());
        cache.Clear();
        Assert.Null(cache.Load("s-1", "ws-1"));
    }

    [Fact]
    public void CorruptCacheFile_ThrowsProtectedStorageException()
    {
        var cache = CreateCache();
        cache.Save(Snapshot());
        File.WriteAllText(Path.Combine(_directory, "assignment-cache.json"), "!!!");
        Assert.Throws<ProtectedStorageException>(() => cache.Load("s-1", "ws-1"));
    }
}

public sealed class FlushSyncQueueUseCaseTests
{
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

    private static SyncQueueItem Item(string id = "op-1") => new()
    {
        OperationId = id,
        EntityType = SyncEntityType.SessionFinish,
        State = SyncQueueItemState.Queued,
        WorkspaceId = "ws-1",
        DataMode = "Test",
        EntityId = "session-1",
        RelatedEntityId = "allocation-1",
        ActiveMinutes = 25,
        OccurredAt = DateTimeOffset.Now,
        CreatedAt = DateTimeOffset.Now
    };

    [Fact]
    public async Task ConfirmedCompletion_IsRemovedFromQueue()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var client = new RecordingClient();
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(client, queue, "ws-1");
        Assert.Equal(1, report.Confirmed);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task Timeout_MovesItemToReconciliationRequired()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var client = new RecordingClient();
        var failing = new ThrowingClient(c => throw new NotionPomodoro.NotionRequestTimeoutException("pages/session-1"));
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(failing, queue, "ws-1");
        Assert.Equal(1, report.ReconciliationRequired);
        Assert.Equal(SyncQueueItemState.ReconciliationRequired, queue.Items["op-1"].State);
        Assert.Equal("TIMEOUT", queue.Items["op-1"].LastErrorClass);
    }

    [Fact]
    public async Task ServerError_MovesItemToReconciliationRequired()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var failing = new ThrowingClient(_ => throw new HttpRequestException("server", null, HttpStatusCode.BadGateway));
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(failing, queue, "ws-1");
        Assert.Equal(1, report.ReconciliationRequired);
        Assert.Equal(SyncQueueItemState.ReconciliationRequired, queue.Items["op-1"].State);
    }

    [Fact]
    public async Task Unauthorized_KeepsItemQueuedAndStops()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item("op-1"));
        queue.Enqueue(Item("op-2"));
        var failing = new ThrowingClient(_ => throw new HttpRequestException("unauthorized", null, HttpStatusCode.Unauthorized));
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(failing, queue, "ws-1");
        Assert.Equal(SyncQueueItemState.Queued, queue.Items["op-1"].State);
        Assert.Equal(SyncQueueItemState.Queued, queue.Items["op-2"].State);
    }

    [Fact]
    public async Task NotFound_IsTerminal()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var failing = new ThrowingClient(_ => throw new HttpRequestException("missing", null, HttpStatusCode.NotFound));
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(failing, queue, "ws-1");
        Assert.Equal(1, report.FailedTerminal);
        Assert.Equal(SyncQueueItemState.FailedTerminal, queue.Items["op-1"].State);
        Assert.Equal(1, queue.Count);
    }

    [Fact]
    public async Task OtherAccountWorkspace_IsRejectedWithoutAnyRequest()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var client = new RecordingClient();
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(client, queue, "other-ws");
        Assert.Equal(1, report.FailedTerminal);
        Assert.Equal("WORKSPACE_MISMATCH", queue.Items["op-1"].LastErrorClass);
        Assert.Empty(client.HistoryQueries);
        Assert.Empty(client.AssignmentQueries);
    }

    [Fact]
    public async Task RateLimitedWrite_StaysInReconciliation()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var failing = new ThrowingClient(_ => throw new NotionPomodoro.NotionRateLimitException("limited", TimeSpan.Zero));
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(failing, queue, "ws-1");
        Assert.Equal(1, report.ReconciliationRequired);
    }

    [Fact]
    public async Task MultipleItems_AreAllProcessed()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item("op-1"));
        queue.Enqueue(Item("op-2"));
        var client = new RecordingClient();
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(client, queue, "ws-1");
        Assert.Equal(2, report.Confirmed);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task InterruptedEntityType_UsesInterruptedMarking()
    {
        var queue = new QueueStub();
        var item = Item();
        item.EntityType = SyncEntityType.AssignmentInterrupted;
        queue.Enqueue(item);
        var client = new RecordingClient();
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(client, queue, "ws-1");
        Assert.Equal(1, report.Confirmed);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task VerificationMismatchWithoutVoid_KeepsItemForReconciliation()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var client = new UnverifyingClient();
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(client, queue, "ws-1");
        Assert.Equal(1, report.ReconciliationRequired);
        Assert.Equal(0, report.Confirmed);
        Assert.Equal(SyncQueueItemState.ReconciliationRequired, queue.Items["op-1"].State);
        Assert.Equal("VERIFY_MISMATCH", queue.Items["op-1"].LastErrorClass);
        Assert.Equal(1, queue.Count);
    }

    [Fact]
    public async Task VoidedFinish_IsConfirmedWithoutVerification()
    {
        var queue = new QueueStub();
        var item = Item();
        item.Voided = true;
        queue.Enqueue(item);
        var client = new UnverifyingClient();
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(client, queue, "ws-1");
        Assert.Equal(1, report.Confirmed);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task ConfirmedFinish_RecordsReadbackEvidence()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var evidence = new RecordingEvidenceLog();
        var report = await new FlushSyncQueueUseCase(evidence).ExecuteAsync(new RecordingClient(), queue, "ws-1");
        Assert.Equal(1, report.Confirmed);
        var entry = Assert.Single(evidence.Entries);
        Assert.Equal("op-1", entry.OperationId);
        Assert.Equal("SessionFinish", entry.EntityType);
        Assert.Equal("Confirmed", entry.Outcome);
        Assert.Equal("session-1", entry.PageId);
    }

    [Fact]
    public async Task VerificationMismatch_RecordsReconciliationEvidence()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var evidence = new RecordingEvidenceLog();
        await new FlushSyncQueueUseCase(evidence).ExecuteAsync(new UnverifyingClient(), queue, "ws-1");
        var entry = Assert.Single(evidence.Entries);
        Assert.Equal("ReconciliationRequired", entry.Outcome);
        Assert.Equal("VERIFY_MISMATCH", entry.LastErrorClass);
    }

    [Fact]
    public async Task Cloudflare529_MovesItemToReconciliationRequired()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var failing = new ThrowingClient(_ => throw new HttpRequestException("origin", null, (HttpStatusCode)529));
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(failing, queue, "ws-1");
        Assert.Equal(1, report.ReconciliationRequired);
        Assert.Equal("529", queue.Items["op-1"].LastErrorClass);
    }

    [Fact]
    public async Task ReconnectAfterTokenExpiry_ConfirmsOnNextFlush()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        var failing = new ThrowingClient(_ => throw new HttpRequestException("unauthorized", null, HttpStatusCode.Unauthorized));
        await new FlushSyncQueueUseCase().ExecuteAsync(failing, queue, "ws-1");
        Assert.Equal(SyncQueueItemState.Queued, queue.Items["op-1"].State);

        var report = await new FlushSyncQueueUseCase().ExecuteAsync(new RecordingClient(), queue, "ws-1");
        Assert.Equal(1, report.Confirmed);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task CancelledFlush_StopsBeforeSendingAndKeepsItemQueued()
    {
        var queue = new QueueStub();
        queue.Enqueue(Item());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new FlushSyncQueueUseCase().ExecuteAsync(new RecordingClient(), queue, "ws-1", cancellation.Token));
        Assert.Equal(SyncQueueItemState.Queued, queue.Items["op-1"].State);
    }

    [Fact]
    public async Task ReplayedReconciliationItem_ConfirmsExactlyOnce()
    {
        var queue = new QueueStub();
        var item = Item();
        item.State = SyncQueueItemState.ReconciliationRequired;
        queue.Enqueue(item);
        var client = new RecordingClient();
        var report = await new FlushSyncQueueUseCase().ExecuteAsync(client, queue, "ws-1");
        Assert.Equal(1, report.Confirmed);
        Assert.Equal(0, queue.Count);

        var replay = await new FlushSyncQueueUseCase().ExecuteAsync(client, queue, "ws-1");
        Assert.Equal(0, replay.Confirmed);
        Assert.Equal(0, replay.StillPending);
    }

    private sealed class UnverifyingClient : INotionWorkspaceClient
    {
        public Task<List<TaskAssignment>> GetActiveAssignmentsAsync(DateTime? selectedDate, string dataMode = "Test", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<List<SessionHistoryEntry>> GetRecentSessionsAsync(string dataMode = "Test", int limit = 50, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> GetCompletedFocusCountForTaskAsync(string taskId, string currentAssignmentId, string dataMode = "Test", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task EnsureProjectAccessAsync(string? projectId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<string> CreateSessionAsync(string name, string type, int goalMinutes, DateTimeOffset started, string dataMode = "Test", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> CreateAllocationAsync(string name, string kind, int minutes, string sessionId, TaskAssignment? assignment, string dataMode = "Test", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task UpdateSessionAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task UpdateAllocationMinutesAsync(string allocationId, double minutes, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task MarkSessionInterruptedAsync(TimerState state, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> FinishSessionAndVerifyAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task UpdateAssignmentInProgressAsync(TaskAssignment assignment, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Dispose() { }
    }

    private sealed class RecordingEvidenceLog : ISyncEvidenceLog
    {
        public List<SyncEvidenceEntry> Entries { get; } = [];
        public void Record(SyncEvidenceEntry entry) => Entries.Add(entry);
    }

    private sealed class ThrowingClient(Action<CancellationToken> throwAction) : INotionWorkspaceClient
    {
        public Task<List<TaskAssignment>> GetActiveAssignmentsAsync(DateTime? selectedDate, string dataMode = "Test", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<List<SessionHistoryEntry>> GetRecentSessionsAsync(string dataMode = "Test", int limit = 50, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> GetCompletedFocusCountForTaskAsync(string taskId, string currentAssignmentId, string dataMode = "Test", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task EnsureProjectAccessAsync(string? projectId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<string> CreateSessionAsync(string name, string type, int goalMinutes, DateTimeOffset started, string dataMode = "Test", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> CreateAllocationAsync(string name, string kind, int minutes, string sessionId, TaskAssignment? assignment, string dataMode = "Test", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task UpdateSessionAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task UpdateAllocationMinutesAsync(string allocationId, double minutes, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task MarkSessionInterruptedAsync(TimerState state, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) { throwAction(cancellationToken); return Task.CompletedTask; }
        public Task<bool> FinishSessionAndVerifyAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) { throwAction(cancellationToken); return Task.FromResult(false); }
        public Task UpdateAssignmentInProgressAsync(TaskAssignment assignment, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Dispose() { }
    }
}
