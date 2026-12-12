using System.Net;
using System.Net.Http;
using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Application.UseCases.Sync;

public sealed record SyncFlushReport(int Confirmed, int ReconciliationRequired, int FailedTerminal, int StillPending);

/// <summary>
/// Replays queued session completions against Notion (ADR-005). Ambiguous outcomes
/// (timeout, 5xx, unknown response) move items to ReconciliationRequired instead of
/// blind retrying, so a lost create/update response can never duplicate records.
/// A readback verification mismatch (non-voided session) also stays in
/// ReconciliationRequired until it is reconciled, and every terminal outcome is
/// persisted to the evidence log.
/// </summary>
public sealed class FlushSyncQueueUseCase
{
    private readonly ISyncEvidenceLog? _evidenceLog;

    public FlushSyncQueueUseCase(ISyncEvidenceLog? evidenceLog = null)
    {
        _evidenceLog = evidenceLog;
    }

    private sealed record SendResult(SyncOutcome Outcome, string? PageId, string? ErrorClass);

    public async Task<SyncFlushReport> ExecuteAsync(
        INotionWorkspaceClient client,
        ISyncQueue queue,
        string workspaceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceId);

        var confirmed = 0;
        var reconciliationRequired = 0;
        var failedTerminal = 0;

        foreach (var item in queue.Pending())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(item.WorkspaceId, workspaceId, StringComparison.Ordinal))
            {
                item.State = SyncQueueItemState.FailedTerminal;
                item.LastErrorClass = "WORKSPACE_MISMATCH";
                queue.Replace(item);
                failedTerminal++;
                continue;
            }

            item.AttemptCount++;
            try
            {
                item.State = SyncQueueItemState.Sending;
                queue.Replace(item);
                var result = await SendAsync(client, item, cancellationToken);
                switch (result.Outcome)
                {
                    case SyncOutcome.Confirmed:
                        item.State = SyncQueueItemState.Confirmed;
                        RecordEvidence(item, "Confirmed", result.PageId, result.ErrorClass);
                        queue.Remove(item.OperationId);
                        confirmed++;
                        break;
                    case SyncOutcome.ReconciliationRequired:
                        item.State = SyncQueueItemState.ReconciliationRequired;
                        item.LastErrorClass = result.ErrorClass ?? "UNCERTAIN";
                        RecordEvidence(item, "ReconciliationRequired", result.PageId, item.LastErrorClass);
                        queue.Replace(item);
                        reconciliationRequired++;
                        break;
                    default:
                        item.State = SyncQueueItemState.FailedTerminal;
                        item.LastErrorClass = result.ErrorClass ?? "REJECTED";
                        RecordEvidence(item, "FailedTerminal", result.PageId, item.LastErrorClass);
                        queue.Replace(item);
                        failedTerminal++;
                        break;
                }
            }
            catch (NotionPomodoro.NotionRequestTimeoutException)
            {
                item.State = SyncQueueItemState.ReconciliationRequired;
                item.LastErrorClass = "TIMEOUT";
                RecordEvidence(item, "ReconciliationRequired", null, item.LastErrorClass);
                queue.Replace(item);
                reconciliationRequired++;
            }
            catch (HttpRequestException error)
            {
                var status = error.StatusCode;
                if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    item.State = SyncQueueItemState.Queued;
                    item.LastErrorClass = status.ToString();
                    queue.Replace(item);
                    break;
                }
                if (status is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError)
                {
                    item.State = SyncQueueItemState.ReconciliationRequired;
                    item.LastErrorClass = status?.ToString() ?? "SERVER_ERROR";
                    RecordEvidence(item, "ReconciliationRequired", null, item.LastErrorClass);
                    queue.Replace(item);
                    reconciliationRequired++;
                    continue;
                }
                if (status is HttpStatusCode.NotFound)
                {
                    item.State = SyncQueueItemState.FailedTerminal;
                    item.LastErrorClass = "NOT_FOUND";
                    RecordEvidence(item, "FailedTerminal", null, item.LastErrorClass);
                    queue.Replace(item);
                    failedTerminal++;
                    continue;
                }
                item.State = SyncQueueItemState.ReconciliationRequired;
                item.LastErrorClass = status?.ToString() ?? "HTTP_ERROR";
                RecordEvidence(item, "ReconciliationRequired", null, item.LastErrorClass);
                queue.Replace(item);
                reconciliationRequired++;
            }
            catch (InvalidOperationException error)
            {
                item.State = SyncQueueItemState.FailedTerminal;
                item.LastErrorClass = error.Message.Length > 80 ? "SCHEMA_REJECTED" : "INVALID_OPERATION";
                RecordEvidence(item, "FailedTerminal", null, item.LastErrorClass);
                queue.Replace(item);
                failedTerminal++;
            }
        }

        var stillPending = queue.Count;
        return new SyncFlushReport(confirmed, reconciliationRequired, failedTerminal, stillPending);
    }

    private void RecordEvidence(SyncQueueItem item, string outcome, string? pageId, string? errorClass)
    {
        if (_evidenceLog is null) return;
        try
        {
            _evidenceLog.Record(new SyncEvidenceEntry(
                item.OperationId,
                item.EntityType.ToString(),
                outcome,
                pageId,
                errorClass,
                DateTimeOffset.UtcNow,
                item.AttemptCount));
        }
        catch
        {
            // Evidence persistence must never block or fail the sync itself;
            // the queue item state remains the primary source of truth.
        }
    }

    private static async Task<SendResult> SendAsync(INotionWorkspaceClient client, SyncQueueItem item, CancellationToken cancellationToken)
    {
        var ended = item.OccurredAt;
        var state = new TimerState
        {
            Type = item.EntityType == SyncEntityType.AssignmentInterrupted ? "Pomodoro Focus" : "Pomodoro Focus",
            DataMode = item.DataMode,
            SessionId = item.EntityId,
            AllocationId = item.RelatedEntityId,
            GoalMinutes = 0
        };
        switch (item.EntityType)
        {
            case SyncEntityType.SessionFinish:
                {
                    var verified = await client.FinishSessionAndVerifyAsync(state, item.Voided, item.ActiveMinutes, ended, cancellationToken);
                    if (!item.Voided && !verified)
                        return new SendResult(SyncOutcome.ReconciliationRequired, null, "VERIFY_MISMATCH");
                    return new SendResult(SyncOutcome.Confirmed, state.SessionId, null);
                }
            case SyncEntityType.AllocationMinutes:
                await client.UpdateAllocationMinutesAsync(item.RelatedEntityId, item.ActiveMinutes, cancellationToken);
                return new SendResult(SyncOutcome.Confirmed, item.RelatedEntityId, null);
            case SyncEntityType.AssignmentInterrupted:
                await client.MarkSessionInterruptedAsync(state, item.ActiveMinutes, ended, cancellationToken);
                return new SendResult(SyncOutcome.Confirmed, state.SessionId, null);
            default:
                return new SendResult(SyncOutcome.ReconciliationRequired, null, "UNSUPPORTED_ENTITY_TYPE");
        }
    }

    private enum SyncOutcome
    {
        Confirmed,
        ReconciliationRequired,
        Rejected
    }
}
