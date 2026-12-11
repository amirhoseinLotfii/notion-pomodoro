using NotionPomodoro.Domain.Timer;
using NotionPomodoro.Tests.Infrastructure;
using Xunit;

namespace NotionPomodoro.Tests.Timer;

public class MonotonicCountdownTests
{
    private static MonotonicCountdown Create(out FakeTimeProvider clock)
    {
        clock = new FakeTimeProvider();
        return new MonotonicCountdown(clock);
    }

    [Fact]
    public void Start_WithNegativeDuration_ClampsToZeroAndStaysStopped()
    {
        var countdown = Create(out var clock);
        countdown.Start(-5);
        Assert.False(countdown.IsRunning);
        Assert.Equal(0, countdown.RemainingSeconds);
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    public void Start_WithExtremeNegativeValues_IsSafe(int negativeSeconds)
    {
        var countdown = Create(out _);
        countdown.Start(negativeSeconds);
        Assert.False(countdown.IsRunning);
        Assert.Equal(0, countdown.RemainingSeconds);
    }

    [Fact]
    public void Start_WithZero_RemainsStopped()
    {
        var countdown = Create(out _);
        countdown.Start(0);
        Assert.False(countdown.IsRunning);
        Assert.Equal(0, countdown.RemainingSeconds);
    }

    [Fact]
    public void Start_WithIntMaxValue_ClampsElapsedToRemainingAndNeverWraps()
    {
        var countdown = Create(out var clock);
        countdown.Start(int.MaxValue);
        clock.Advance(TimeSpan.FromDays(3650));
        Assert.Equal(0, countdown.RemainingSeconds);
    }

    [Fact]
    public void Remaining_BeforeWholeSecondElapsed_DoesNotDrop()
    {
        var countdown = Create(out var clock);
        countdown.Start(5);
        clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.Equal(5, countdown.RemainingSeconds);
    }

    [Fact]
    public void Remaining_AfterWholeSecondElapsed_DropsOne()
    {
        var countdown = Create(out var clock);
        countdown.Start(5);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(4, countdown.RemainingSeconds);
    }

    [Fact]
    public void Remaining_WithWallClockJumpedBackward_KeepsMonotonicCount()
    {
        var countdown = Create(out var clock);
        countdown.Start(5);
        clock.Advance(TimeSpan.FromSeconds(2));
        clock.JumpClock(TimeSpan.FromHours(-3));
        Assert.Equal(3, countdown.RemainingSeconds);
    }

    [Fact]
    public void Remaining_WithWallClockJumpedForward_KeepsMonotonicCount()
    {
        var countdown = Create(out var clock);
        countdown.Start(5);
        clock.Advance(TimeSpan.FromSeconds(1));
        clock.JumpClock(TimeSpan.FromDays(2));
        Assert.Equal(4, countdown.RemainingSeconds);
    }

    [Fact]
    public void Remaining_WithSleepGapLongerThanDuration_ClampsToZero()
    {
        var countdown = Create(out var clock);
        countdown.Start(25 * 60);
        clock.Advance(TimeSpan.FromHours(9));
        Assert.Equal(0, countdown.RemainingSeconds);
    }

    [Fact]
    public void Remaining_WithSleepGapInsideDuration_ReflectsRealElapsedTime()
    {
        var countdown = Create(out var clock);
        countdown.Start(25 * 60);
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(20 * 60, countdown.RemainingSeconds);
    }

    [Fact]
    public void Pause_FreezesRemainingWhileTimeAdvances()
    {
        var countdown = Create(out var clock);
        countdown.Start(10);
        clock.Advance(TimeSpan.FromSeconds(3));
        var pausedAt = countdown.Pause();
        clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(7, pausedAt);
        Assert.Equal(7, countdown.RemainingSeconds);
        Assert.False(countdown.IsRunning);
    }

    [Fact]
    public void Pause_WhenNotRunning_ReturnsCurrentRemaining()
    {
        var countdown = Create(out var clock);
        countdown.Start(10);
        clock.Advance(TimeSpan.FromSeconds(2));
        countdown.Pause();
        Assert.Equal(8, countdown.Pause());
    }

    [Fact]
    public void Resume_ContinuesFromPausedRemaining()
    {
        var countdown = Create(out var clock);
        countdown.Start(10);
        clock.Advance(TimeSpan.FromSeconds(4));
        countdown.Pause();
        countdown.Start(countdown.RemainingSeconds);
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal(2, countdown.RemainingSeconds);
    }

    [Fact]
    public void Resume_ReachesZeroAtDeadline()
    {
        var countdown = Create(out var clock);
        countdown.Start(10);
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(0, countdown.RemainingSeconds);
    }

    [Fact]
    public void Resume_PastDeadline_ClampsToZeroWithoutGoingNegative()
    {
        var countdown = Create(out var clock);
        countdown.Start(10);
        clock.Advance(TimeSpan.FromSeconds(600));
        Assert.Equal(0, countdown.RemainingSeconds);
        Assert.True(countdown.IsRunning);
    }

    [Fact]
    public void Reset_ClearsRemainingAndRunningState()
    {
        var countdown = Create(out var clock);
        countdown.Start(10);
        clock.Advance(TimeSpan.FromSeconds(2));
        countdown.Reset();
        Assert.Equal(0, countdown.RemainingSeconds);
        Assert.False(countdown.IsRunning);
    }

    [Fact]
    public void Start_ReplacesPreviousCountdown()
    {
        var countdown = Create(out var clock);
        countdown.Start(100);
        clock.Advance(TimeSpan.FromSeconds(50));
        countdown.Start(60);
        Assert.Equal(60, countdown.RemainingSeconds);
    }

    [Fact]
    public void FractionalSeconds_AccumulateAcrossTicks()
    {
        var countdown = Create(out var clock);
        countdown.Start(3);
        clock.Advance(TimeSpan.FromMilliseconds(600));
        clock.Advance(TimeSpan.FromMilliseconds(600));
        clock.Advance(TimeSpan.FromMilliseconds(600));
        clock.Advance(TimeSpan.FromMilliseconds(600));
        clock.Advance(TimeSpan.FromMilliseconds(600));
        Assert.Equal(1, countdown.RemainingSeconds);
    }

    [Fact]
    public void LongSession_ElapsedBeyondIntSecondsInTicks_StillCorrect()
    {
        var countdown = Create(out var clock);
        countdown.Start(240 * 60);
        clock.Advance(TimeSpan.FromMinutes(240));
        Assert.Equal(0, countdown.RemainingSeconds);
    }

    [Fact]
    public void Start_WhenAlreadyRunning_RestartsFromNewValue()
    {
        var countdown = Create(out var clock);
        countdown.Start(10);
        clock.Advance(TimeSpan.FromSeconds(9));
        countdown.Start(1);
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(1, countdown.RemainingSeconds);
    }

    [Fact]
    public void PauseAfterExpiry_ReportsZero()
    {
        var countdown = Create(out var clock);
        countdown.Start(2);
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(0, countdown.Pause());
    }

    [Fact]
    public void DefaultConstructor_UsesSystemTimeProvider()
    {
        var countdown = new MonotonicCountdown();
        countdown.Start(1);
        Assert.True(countdown.IsRunning);
    }

    [Fact]
    public void Remaining_WhileStoppedEqualsPausedValueAcrossClockChanges()
    {
        var countdown = Create(out var clock);
        countdown.Start(50);
        clock.Advance(TimeSpan.FromSeconds(10));
        countdown.Pause();
        clock.JumpClock(TimeSpan.FromDays(1));
        Assert.Equal(40, countdown.RemainingSeconds);
    }
}

public class TimerMathTests
{
    [Theory]
    [InlineData(25, 25 * 60, 0)]
    [InlineData(25, 0, 1)]
    [InlineData(25, 25 * 30, 0.5)]
    public void CalculateProgress_BoundaryValues_AreExact(int goalMinutes, int remainingSeconds, double expected)
    {
        Assert.Equal(expected, NotionPomodoro.TimerMath.CalculateProgress(goalMinutes, remainingSeconds), 6);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-5, 10)]
    public void CalculateProgress_NonPositiveGoal_ReturnsZero(int goalMinutes, int remainingSeconds)
    {
        Assert.Equal(0, NotionPomodoro.TimerMath.CalculateProgress(goalMinutes, remainingSeconds));
    }

    [Theory]
    [InlineData(25, -1)]
    [InlineData(25, int.MinValue)]
    public void CalculateProgress_NegativeRemaining_ReturnsOne(int goalMinutes, int remainingSeconds)
    {
        Assert.Equal(1, NotionPomodoro.TimerMath.CalculateProgress(goalMinutes, remainingSeconds));
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void CalculateProgress_ExtremeRemaining_StaysInUnitRange(int remainingSeconds)
    {
        var progress = NotionPomodoro.TimerMath.CalculateProgress(25, remainingSeconds);
        Assert.InRange(progress, 0, 1);
    }

    [Fact]
    public void CalculateProgress_MonotonicInRemaining()
    {
        double previous = 2;
        for (var remaining = 25 * 60; remaining >= 0; remaining -= 15)
        {
            var progress = NotionPomodoro.TimerMath.CalculateProgress(25, remaining);
            Assert.InRange(progress, previous, 1);
            previous = progress;
        }
    }

    [Fact]
    public void CalculateProgress_FiniteForAllOverflowInputs()
    {
        for (var goal = -256; goal <= 2048; goal += 7)
        {
            var progress = NotionPomodoro.TimerMath.CalculateProgress(goal, int.MaxValue);
            Assert.True(double.IsFinite(progress));
            Assert.InRange(progress, 0, 1);
        }
    }
}
