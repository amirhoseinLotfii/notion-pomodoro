using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>
/// Motion tokens: Fast 120 ms, Normal 200 ms, Slow 280 ms in Motion.xaml.
/// When the Windows "Show animations in Windows" setting is off, every
/// duration resolves to 0 (MotionService). The system reduced-motion flag is
/// injected, so the behavior is testable without changing OS settings.
/// </summary>
public sealed class MotionTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "NotionPomodoro.csproj")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static string ReadMotionXaml()
    {
        var path = Path.Combine(RepoRoot(), "src", "Design", "Tokens", "Motion.xaml");
        Assert.True(File.Exists(path), $"Motion token file not found: {path}");
        return File.ReadAllText(path);
    }

    [Fact]
    public void MotionXaml_DefinesFastNormalSlow()
    {
        var xaml = ReadMotionXaml();
        Assert.Contains("Duration.Fast", xaml);
        Assert.Contains("Duration.Normal", xaml);
        Assert.Contains("Duration.Slow", xaml);
        Assert.Contains("0:0:0.120", xaml);
        Assert.Contains("0:0:0.200", xaml);
        Assert.Contains("0:0:0.280", xaml);
    }

    [Fact]
    public void MotionService_ReturnsNormalDurations_WhenAnimationsAreOn()
    {
        var durations = new Dictionary<string, TimeSpan>
        {
            ["Duration.Fast"] = TimeSpan.FromMilliseconds(120),
            ["Duration.Normal"] = TimeSpan.FromMilliseconds(200),
            ["Duration.Slow"] = TimeSpan.FromMilliseconds(280)
        };
        var motion = new NotionPomodoro.Design.MotionService(durations, isSystemReducedMotion: () => false);

        Assert.Equal(TimeSpan.FromMilliseconds(120), motion.GetDuration("Duration.Fast"));
        Assert.Equal(TimeSpan.FromMilliseconds(200), motion.GetDuration("Duration.Normal"));
        Assert.Equal(TimeSpan.FromMilliseconds(280), motion.GetDuration("Duration.Slow"));
    }

    [Fact]
    public void MotionService_ReturnsZero_WhenReducedMotionIsOn()
    {
        var durations = new Dictionary<string, TimeSpan>
        {
            ["Duration.Fast"] = TimeSpan.FromMilliseconds(120),
            ["Duration.Normal"] = TimeSpan.FromMilliseconds(200),
            ["Duration.Slow"] = TimeSpan.FromMilliseconds(280)
        };
        var motion = new NotionPomodoro.Design.MotionService(durations, isSystemReducedMotion: () => true);

        Assert.Equal(TimeSpan.Zero, motion.GetDuration("Duration.Fast"));
        Assert.Equal(TimeSpan.Zero, motion.GetDuration("Duration.Normal"));
        Assert.Equal(TimeSpan.Zero, motion.GetDuration("Duration.Slow"));
    }
}
