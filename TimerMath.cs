using System;

namespace NotionPomodoro;

public static class TimerMath
{
    public static double CalculateProgress(int goalMinutes, int remainingSeconds)
    {
        if (goalMinutes <= 0) return 0;
        var totalSeconds = goalMinutes * 60d;
        return Math.Clamp(1 - remainingSeconds / totalSeconds, 0, 1);
    }
}
