using NotionPomodoro.Domain.Timer;
using NotionPomodoro.Tests.Infrastructure;
using Xunit;

namespace NotionPomodoro.Tests.Timer;

/// <summary>
/// ADR-004 / phase-002 contract: only monotonic running time is credited as
/// focus; sleep and restart gaps add nothing; a terminal transition
/// (Completed or Interrupted) is emitted exactly once even when completion
/// and shutdown overlap; resume without a prompt is forbidden.
/// </summary>
public class TimerStateMachineTests
{
    private static TimerStateMachine Create(out FakeTimeProvider clock)
    {
        clock = new FakeTimeProvider();
        return new TimerStateMachine(clock);
    }

    // ---- Task 1: valid transitions, phase kind stored separately ----

    [Fact]
    public void Start_FromIdle_EntersRunningWithPhaseKind()
    {
        var machine = Create(out var clock);
        var changes = new List<TimerStatus>();
        machine.StatusChanged += changes.Add;

        machine.Start(TimerPhaseKind.Focus, 25 * 60);

        Assert.Equal(TimerStatus.Running, machine.Status);
        Assert.Equal(TimerPhaseKind.Focus, machine.Phase);
        Assert.Equal(25 * 60, machine.RemainingSeconds);
        Assert.Equal(new[] { TimerStatus.Running }, changes);
    }

    [Fact]
    public void Start_WhileRunning_IsRejected()
    {
        var machine = Create(out _);
        machine.Start(TimerPhaseKind.Focus, 60);

        Assert.Throws<InvalidOperationException>(() => machine.Start(TimerPhaseKind.Break, 60));
        Assert.Equal(TimerStatus.Running, machine.Status);
        Assert.Equal(TimerPhaseKind.Focus, machine.Phase);
    }

    [Fact]
    public void Pause_ThenResume_ReturnsToRunningWithoutCreditingPauseTime()
    {
        var machine = Create(out var clock);
        machine.Start(TimerPhaseKind.Focus, 25 * 60);
        clock.Advance(TimeSpan.FromMinutes(10));
        machine.Pause(TimerPauseReason.User);

        clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(15 * 60, machine.RemainingSeconds);
        Assert.Equal(10 * 60, machine.CreditedActiveSeconds);

        machine.Resume();
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(TimerStatus.Running, machine.Status);
        Assert.Equal(10 * 60, machine.RemainingSeconds);
        Assert.Equal(15 * 60, machine.CreditedActiveSeconds);
    }

    [Fact]
    public void Pause_FromIdle_IsRejected()
    {
        var machine = Create(out _);
        Assert.Throws<InvalidOperationException>(() => machine.Pause(TimerPauseReason.User));
    }

    [Fact]
    public void WallClockJump_WhileRunning_DoesNotChangeElapsedOrRemaining()
    {
        var machine = Create(out var clock);
        machine.Start(TimerPhaseKind.Focus, 25 * 60);
        clock.Advance(TimeSpan.FromMinutes(2));

        clock.JumpClock(TimeSpan.FromHours(3));

        Assert.Equal(23 * 60, machine.RemainingSeconds);
        Assert.Equal(2 * 60, machine.CreditedActiveSeconds);
    }

    // ---- Task 2: sleep gap, restart, single terminal event ----

    [Fact]
    public void Suspend_Wake_ConfirmResume_CreditsNoSleepGap()
    {
        var machine = Create(out var clock);
        machine.Start(TimerPhaseKind.Focus, 25 * 60);
        clock.Advance(TimeSpan.FromMinutes(10));
        machine.Suspend();
        Assert.Equal(TimerStatus.Paused, machine.Status);

        clock.Advance(TimeSpan.FromHours(3)); // laptop asleep
        machine.Wake();
        Assert.Equal(TimerStatus.AwaitingRecoveryDecision, machine.Status);

        machine.ConfirmRecovery();
        Assert.Equal(TimerStatus.Running, machine.Status);
        Assert.Equal(15 * 60, machine.RemainingSeconds);
        Assert.Equal(10 * 60, machine.CreditedActiveSeconds);
    }

    [Fact]
    public void Suspend_Wake_Decline_TerminalInterruptedWithRealActiveMinutes()
    {
        var machine = Create(out var clock);
        var terminal = new List<(TimerPhaseKind Phase, int CreditedSeconds)>();
        machine.TerminalReached += (phase, credited) => terminal.Add((phase, credited));

        machine.Start(TimerPhaseKind.Focus, 25 * 60);
        clock.Advance(TimeSpan.FromMinutes(10));
        machine.Suspend();
        machine.Wake();
        machine.DeclineRecovery();

        Assert.Equal(TimerStatus.Interrupted, machine.Status);
        Assert.True(machine.IsTerminal);
        var single = Assert.Single(terminal);
        Assert.Equal(TimerPhaseKind.Focus, single.Phase);
        Assert.Equal(10 * 60, single.CreditedSeconds);
    }

    [Fact]
    public void Restart_FromCheckpoint_PreservesPhaseRemainingAndCreditedTime()
    {
        var machine = Create(out var clock);
        machine.Start(TimerPhaseKind.Focus, 25 * 60);
        clock.Advance(TimeSpan.FromMinutes(10));
        machine.Pause(TimerPauseReason.Close);

        // Simulated restart: a new machine restored from the checkpoint.
        var restored = new TimerStateMachine(clock);
        restored.Restore(TimerPhaseKind.Focus, remainingSeconds: 15 * 60, creditedActiveSeconds: 10 * 60, TimerStatus.Paused);

        restored.Resume();
        clock.Advance(TimeSpan.FromMinutes(15));
        restored.Complete();

        Assert.Equal(TimerStatus.Completed, restored.Status);
        Assert.Equal(0, restored.RemainingSeconds);
        Assert.Equal(25 * 60, restored.CreditedActiveSeconds);
    }

    [Fact]
    public void Complete_CalledRepeatedlyAndAfterInterrupt_EmitsTerminalExactlyOnce()
    {
        var machine = Create(out var clock);
        var terminal = new List<TimerPhaseKind>();
        machine.TerminalReached += (phase, _) => terminal.Add(phase);

        machine.Start(TimerPhaseKind.Focus, 60);
        clock.Advance(TimeSpan.FromSeconds(60));
        machine.Complete();
        machine.Complete();
        machine.Complete();
        machine.Interrupt();

        Assert.Equal(TimerStatus.Completed, machine.Status);
        Assert.Single(terminal);
    }

    [Fact]
    public void Interrupt_WhileRunning_TerminalInterruptedAndStopsCrediting()
    {
        var machine = Create(out var clock);
        machine.Start(TimerPhaseKind.Break, 5 * 60);
        clock.Advance(TimeSpan.FromMinutes(2));
        machine.Interrupt();

        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(TimerStatus.Interrupted, machine.Status);
        Assert.Equal(2 * 60, machine.CreditedActiveSeconds);
        Assert.Equal(3 * 60, machine.RemainingSeconds);
    }

    [Fact]
    public void TerminalStates_RejectFurtherTransitions()
    {
        var machine = Create(out var clock);
        machine.Start(TimerPhaseKind.Focus, 60);
        machine.Complete();

        Assert.Throws<InvalidOperationException>(() => machine.Start(TimerPhaseKind.Break, 60));
        Assert.Throws<InvalidOperationException>(() => machine.Resume());
        Assert.Throws<InvalidOperationException>(() => machine.Suspend());
    }

    [Fact]
    public void Restore_WithNegativeCredited_ClampsToZero()
    {
        var machine = Create(out _);
        machine.Restore(TimerPhaseKind.Break, remainingSeconds: 60, creditedActiveSeconds: -5, TimerStatus.Paused);

        Assert.Equal(0, machine.CreditedActiveSeconds);
        Assert.Equal(TimerStatus.Paused, machine.Status);
    }
}
