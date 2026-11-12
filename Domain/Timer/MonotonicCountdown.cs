namespace NotionPomodoro.Domain.Timer;

internal sealed class MonotonicCountdown
{
    private readonly TimeProvider _timeProvider;
    private long _startedAt;
    private int _remainingAtStart;

    public MonotonicCountdown(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public bool IsRunning { get; private set; }

    public int RemainingSeconds
    {
        get
        {
            if (!IsRunning) return _remainingAtStart;

            var elapsedSeconds = _timeProvider.GetElapsedTime(_startedAt).TotalSeconds;
            var elapsedWholeSeconds = (int)Math.Min(_remainingAtStart, Math.Max(0, Math.Floor(elapsedSeconds)));
            return _remainingAtStart - elapsedWholeSeconds;
        }
    }

    public void Start(int remainingSeconds)
    {
        _remainingAtStart = Math.Max(0, remainingSeconds);
        _startedAt = _timeProvider.GetTimestamp();
        IsRunning = _remainingAtStart > 0;
    }

    public int Pause()
    {
        _remainingAtStart = RemainingSeconds;
        IsRunning = false;
        return _remainingAtStart;
    }

    public void Reset()
    {
        _remainingAtStart = 0;
        _startedAt = 0;
        IsRunning = false;
    }
}
