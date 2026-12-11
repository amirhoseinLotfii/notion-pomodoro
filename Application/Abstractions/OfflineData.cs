using NotionPomodoro.Infrastructure.Storage;

namespace NotionPomodoro.Application.Abstractions;

public enum SyncQueueItemState
{
    Queued,
    Sending,
    ReconciliationRequired,
    Confirmed,
    FailedTerminal
}

public enum SyncEntityType
{
    SessionFinish,
    AllocationMinutes,
    AssignmentInterrupted
}

public sealed class SyncQueueItem
{
    public string OperationId { get; set; } = Guid.NewGuid().ToString("D");
    public SyncEntityType EntityType { get; set; }
    public SyncQueueItemState State { get; set; } = SyncQueueItemState.Queued;
    public string WorkspaceId { get; set; } = "";
    public string DataMode { get; set; } = "Test";
    public string EntityId { get; set; } = "";
    public string RelatedEntityId { get; set; } = "";
    public bool Voided { get; set; }
    public double ActiveMinutes { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int AttemptCount { get; set; }
    public string? LastErrorClass { get; set; }
    public string? ServerPageId { get; set; }

    public SyncQueueItem Copy() => new()
    {
        OperationId = OperationId,
        EntityType = EntityType,
        State = State,
        WorkspaceId = WorkspaceId,
        DataMode = DataMode,
        EntityId = EntityId,
        RelatedEntityId = RelatedEntityId,
        Voided = Voided,
        ActiveMinutes = ActiveMinutes,
        OccurredAt = OccurredAt,
        CreatedAt = CreatedAt,
        AttemptCount = AttemptCount,
        LastErrorClass = LastErrorClass,
        ServerPageId = ServerPageId
    };
}

public interface ISyncQueue
{
    IReadOnlyList<SyncQueueItem> Pending();
    SyncQueueItem Enqueue(SyncQueueItem item);
    void Replace(SyncQueueItem item);
    void Remove(string operationId);
    int Count { get; }
}

public sealed class AssignmentCacheSnapshot
{
    public string WorkspaceId { get; set; } = "";
    public string GoogleSubject { get; set; } = "";
    public string DataMode { get; set; } = "Test";
    public DateTime CachedForDate { get; set; }
    public DateTimeOffset CachedAt { get; set; }
    public List<TaskAssignment> Assignments { get; set; } = [];

    public bool BelongsTo(string googleSubject, string workspaceId) =>
        string.Equals(GoogleSubject, googleSubject, StringComparison.Ordinal) &&
        string.Equals(WorkspaceId, workspaceId, StringComparison.Ordinal);
}

public interface IAssignmentCache
{
    void Save(AssignmentCacheSnapshot snapshot);
    AssignmentCacheSnapshot? Load(string googleSubject, string workspaceId);
    void Clear();
}
