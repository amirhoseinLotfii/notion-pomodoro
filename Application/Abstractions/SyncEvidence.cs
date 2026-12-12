namespace NotionPomodoro.Application.Abstractions;

/// <summary>
/// Persisted readback evidence for one sync event (ADR-005). Recorded after
/// the client call resolves so an uncertain or mismatched outcome stays
/// visible until it is reconciled. Outcome is one of:
/// Confirmed, ReconciliationRequired, FailedTerminal.
/// </summary>
public sealed record SyncEvidenceEntry(
    string OperationId,
    string EntityType,
    string Outcome,
    string? PageId,
    string? LastErrorClass,
    DateTimeOffset At,
    int AttemptCount);

public interface ISyncEvidenceLog
{
    void Record(SyncEvidenceEntry entry);
}
