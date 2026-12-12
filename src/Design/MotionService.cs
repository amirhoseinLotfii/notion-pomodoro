using System.Windows;

namespace NotionPomodoro.Design;

/// <summary>
/// Resolves animation durations from the Motion token dictionary. When the
/// Windows "Show animations in Windows" setting is off, every duration
/// becomes zero. The system flag is injected so the service is testable.
/// </summary>
public sealed class MotionService
{
    private readonly IReadOnlyDictionary<string, TimeSpan> _baseDurations;
    private readonly Func<bool> _isSystemReducedMotion;

    public MotionService(IReadOnlyDictionary<string, TimeSpan> baseDurations, Func<bool> isSystemReducedMotion)
    {
        _baseDurations = baseDurations;
        _isSystemReducedMotion = isSystemReducedMotion;
    }

    public TimeSpan GetDuration(string key)
    {
        if (_isSystemReducedMotion()) return TimeSpan.Zero;
        return _baseDurations.TryGetValue(key, out var duration) ? duration : TimeSpan.Zero;
    }

    /// <summary>Reads the Motion.xaml token durations into a plain dictionary.</summary>
    public static IReadOnlyDictionary<string, TimeSpan> FromResourceDictionary(ResourceDictionary resources)
    {
        var durations = new Dictionary<string, TimeSpan>();
        foreach (var key in new[] { "Duration.Fast", "Duration.Normal", "Duration.Slow" })
        {
            if (resources[key] is Duration duration && duration.HasTimeSpan)
            {
                durations[key] = duration.TimeSpan;
            }
        }

        return durations;
    }
}
