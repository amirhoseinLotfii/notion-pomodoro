namespace NotionPomodoro.Domain.Timer;

/// <summary>Phase of the current period, stored separately from the status.</summary>
internal enum TimerPhaseKind
{
    Focus,
    Break,
}

/// <summary>
/// States of the ADR-004 lifecycle subset that the domain can decide without
/// UI: idle, running, paused (user, close, or sleep), the mandatory recovery
/// prompt after wake, and the two terminal states.
/// </summary>
internal enum TimerStatus
{
    Idle,
    Running,
    Paused,
    AwaitingRecoveryDecision,
    Completed,
    Interrupted,
}

internal enum TimerPauseReason
{
    User,
    Close,
    Sleep,
}

/// <summary>
/// Deterministic period state machine over an injected <see cref="TimeProvider"/>.
/// Only monotonic time while <see cref="TimerStatus.Running"/> is credited as
/// active time: pause, sleep, and restart gaps add nothing. The terminal
/// transition fires <see cref="TerminalReached"/> exactly once, even when
/// completion and shutdown overlap; every later terminal call is a no-op.
/// Phase kind is stored separately from status, so a Focus and a Break never
/// share state.
/// </summary>
internal sealed class TimerStateMachine
{
    private readonly TimeProvider _timeProvider;
    private long _runningSinceTimestamp;
    private int _remainingSeconds;
    private double _creditedActiveSeconds;

    public TimerStateMachine(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public TimerStatus Status { get; private set; } = TimerStatus.Idle;

    public TimerPhaseKind Phase { get; private set; }

    public bool IsTerminal => Status is TimerStatus.Completed or TimerStatus.Interrupted;

    /// <summary>Monotonic seconds actually credited to the active phase.</summary>
    public double CreditedActiveSeconds => _creditedActiveSeconds + RunningElapsedSeconds();

    public int RemainingSeconds => Status == TimerStatus.Running
        ? Math.Max(0, _remainingSeconds - (int)RunningElapsedSeconds())
        : _remainingSeconds;

    /// <summary>Every status change, including the terminal transition.</summary>
    public event Action<TimerStatus>? StatusChanged;

    /// <summary>Raised exactly once when the phase completes or is interrupted,
    /// with the phase kind and the credited active seconds.</summary>
    public event Action<TimerPhaseKind, int>? TerminalReached;

    public void Start(TimerPhaseKind phase, int goalSeconds)
    {
        ThrowIfTerminal();
        if (Status != TimerStatus.Idle)
            throw new InvalidOperationException($"Start requires Idle, but the timer is {Status}.");
        if (goalSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(goalSeconds), "A period needs a positive goal.");

        Phase = phase;
        _remainingSeconds = goalSeconds;
        _creditedActiveSeconds = 0;
        _runningSinceTimestamp = _timeProvider.GetTimestamp();
        TransitionTo(TimerStatus.Running);
    }

    public void Pause(TimerPauseReason reason)
    {
        if (Status != TimerStatus.Running)
            throw new InvalidOperationException($"Pause requires Running, but the timer is {Status}.");

        CreditRunningTime();
        _ = reason; // the reason is caller bookkeeping; the domain state is Paused either way
        TransitionTo(TimerStatus.Paused);
    }

    public void Resume()
    {
        if (Status != TimerStatus.Paused)
            throw new InvalidOperationException($"Resume requires Paused, but the timer is {Status}.");

        _runningSinceTimestamp = _timeProvider.GetTimestamp();
        TransitionTo(TimerStatus.Running);
    }

    /// <summary>Windows suspend: pause without losing the phase; wake routes
    /// through the mandatory recovery decision.</summary>
    public void Suspend()
    {
        if (Status != TimerStatus.Running)
            throw new InvalidOperationException($"Suspend requires Running, but the timer is {Status}.");
        CreditRunningTime();
        TransitionTo(TimerStatus.Paused);
    }

    /// <summary>Wake from sleep: never resumes automatically (ADR-004).</summary>
    public void Wake()
    {
        if (Status != TimerStatus.Paused)
            throw new InvalidOperationException($"Wake requires Paused, but the timer is {Status}.");
        TransitionTo(TimerStatus.AwaitingRecoveryDecision);
    }

    public void ConfirmRecovery()
    {
        if (Status != TimerStatus.AwaitingRecoveryDecision)
            throw new InvalidOperationException($"ConfirmRecovery requires AwaitingRecoveryDecision, but the timer is {Status}.");
        _runningSinceTimestamp = _timeProvider.GetTimestamp();
        TransitionTo(TimerStatus.Running);
    }

    public void DeclineRecovery()
    {
        if (Status != TimerStatus.AwaitingRecoveryDecision)
            throw new InvalidOperationException($"DeclineRecovery requires AwaitingRecoveryDecision, but the timer is {Status}.");
        TransitionTo(TimerStatus.Interrupted);
    }

    public void Complete()
    {
        if (IsTerminal) return; // single terminal event, idempotent under overlap
        if (Status is not (TimerStatus.Running or TimerStatus.Paused))
            throw new InvalidOperationException($"Complete requires Running or Paused, but the timer is {Status}.");
        CreditRunningTime();
        _remainingSeconds = 0;
        TransitionTo(TimerStatus.Completed);
    }

    public void Interrupt()
    {
        if (IsTerminal) return; // single terminal event, idempotent under overlap
        if (Status is not (TimerStatus.Running or TimerStatus.Paused or TimerStatus.AwaitingRecoveryDecision))
            throw new InvalidOperationException($"Interrupt requires Running, Paused, or AwaitingRecoveryDecision, but the timer is {Status}.");
        CreditRunningTime();
        TransitionTo(TimerStatus.Interrupted);
    }

    /// <summary>Rebuilds a paused machine from an atomic checkpoint after a
    /// restart. The caller passes the checkpointed values; nothing is
    /// inferred from wall clocks, so a restart gap is never credited.</summary>
    public void Restore(TimerPhaseKind phase, int remainingSeconds, double creditedActiveSeconds, TimerStatus status)
    {
        if (Status != TimerStatus.Idle)
            throw new InvalidOperationException($"Restore requires Idle, but the timer is {Status}.");
        if (status is not (TimerStatus.Paused or TimerStatus.AwaitingRecoveryDecision))
            throw new ArgumentOutOfRangeException(nameof(status), "Only a paused checkpoint can be restored.");

        Phase = phase;
        _remainingSeconds = Math.Max(0, remainingSeconds);
        _creditedActiveSeconds = Math.Max(0, creditedActiveSeconds);
        Status = status;
        StatusChanged?.Invoke(status);
    }

    private double RunningElapsedSeconds() => Status == TimerStatus.Running
        ? Math.Max(0, _timeProvider.GetElapsedTime(_runningSinceTimestamp).TotalSeconds)
        : 0;

    private void CreditRunningTime()
    {
        _creditedActiveSeconds += RunningElapsedSeconds();
        _remainingSeconds = Math.Max(0, _remainingSeconds - (int)RunningElapsedSeconds());
        _runningSinceTimestamp = _timeProvider.GetTimestamp();
    }

    private void TransitionTo(TimerStatus next)
    {
        Status = next;
        StatusChanged?.Invoke(next);
        if (IsTerminal)
        {
            TerminalReached?.Invoke(Phase, (int)Math.Round(CreditedActiveSeconds));
        }
    }

    private void ThrowIfTerminal()
    {
        if (IsTerminal)
            throw new InvalidOperationException($"The timer already reached a terminal state ({Status}).");
    }
}
