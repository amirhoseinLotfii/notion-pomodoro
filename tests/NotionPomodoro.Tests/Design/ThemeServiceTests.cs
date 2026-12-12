using NotionPomodoro.Design;
using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>Theme resolution and preference parsing (pure logic, no WPF resources).</summary>
public sealed class ThemeServiceTests
{
    [Theory]
    [InlineData(AppTheme.Light, false, EffectiveTheme.Light)]
    [InlineData(AppTheme.Light, true, EffectiveTheme.Light)]
    [InlineData(AppTheme.Dark, false, EffectiveTheme.Dark)]
    [InlineData(AppTheme.Dark, true, EffectiveTheme.Dark)]
    [InlineData(AppTheme.System, false, EffectiveTheme.Light)]
    [InlineData(AppTheme.System, true, EffectiveTheme.Dark)]
    public void Resolve_MapsPreferenceAndSystemDark(AppTheme preference, bool isSystemDark, EffectiveTheme expected)
    {
        Assert.Equal(expected, ThemeService.Resolve(preference, isSystemDark));
    }

    [Theory]
    [InlineData("Light", AppTheme.Light)]
    [InlineData("Dark", AppTheme.Dark)]
    [InlineData("System", AppTheme.System)]
    [InlineData(null, AppTheme.System)]
    [InlineData("nonsense", AppTheme.System)]
    [InlineData("", AppTheme.System)]
    public void ParseThemePreference_FallsBackToSystem(string? theme, AppTheme expected)
    {
        Assert.Equal(expected, App.ParseThemePreference(theme));
    }

    [Fact]
    public void UserSettings_ThemeDefaultsToSystem()
    {
        var settings = new UserSettings();
        Assert.Equal("System", settings.Theme);
    }
}
