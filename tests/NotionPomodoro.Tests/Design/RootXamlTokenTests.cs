using System.Text.RegularExpressions;
using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>
/// Root XAML files (App, MainWindow, SettingsWindow) must not contain raw hex
/// colors or the White literal: every color comes from a semantic token via
/// DynamicResource. NoHexLiteralsTests covers src/; this covers the shell.
/// </summary>
public sealed partial class RootXamlTokenTests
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

    [Theory]
    [InlineData("App.xaml")]
    [InlineData("MainWindow.xaml")]
    [InlineData("SettingsWindow.xaml")]
    public void RootXaml_HasNoRawColorLiterals(string fileName)
    {
        var path = Path.Combine(RepoRoot(), fileName);
        Assert.True(File.Exists(path), $"{fileName} not found at {path}");
        var lines = File.ReadAllLines(path);

        var offenders = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (HexLiteralRegex().IsMatch(lines[i]) || ColorNamedLiteralRegex().IsMatch(lines[i]))
            {
                offenders.Add($"{fileName}:{i + 1}");
            }
        }

        Assert.True(offenders.Count == 0,
            $"Raw color literals found (use DynamicResource tokens instead): {string.Join(", ", offenders.Take(10))}");
    }

    [GeneratedRegex("#[0-9A-Fa-f]{3,8}\\b")]
    private static partial Regex HexLiteralRegex();

    // Attribute values of exactly White/Black/Red etc. on color properties.
    // Transparent is allowed: it means "no color", not a theme color.
    [GeneratedRegex("(Foreground|Background|BorderBrush|Fill|Stroke|Color)=\"(White|Black|Red|Green|Blue|Gray)\"")]
    private static partial Regex ColorNamedLiteralRegex();
}
