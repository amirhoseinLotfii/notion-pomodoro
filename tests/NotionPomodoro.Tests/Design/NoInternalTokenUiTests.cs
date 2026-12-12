using System.Text.RegularExpressions;
using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>
/// Product rule: the end user never sees or types the internal Notion token
/// (ntn_...). Authentication happens only through the OAuth connection flow.
/// These tests fail while the manual token UI (text box + clipboard import)
/// still exists in SettingsWindow.
/// </summary>
public sealed class NoInternalTokenUiTests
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

    private static string ReadSource(string relativePath)
    {
        var path = Path.Combine(RepoRoot(), relativePath);
        Assert.True(File.Exists(path), $"Source file not found: {path}");
        return File.ReadAllText(path);
    }

    [Fact]
    public void SettingsWindowXaml_HasNoManualTokenControls()
    {
        var xaml = ReadSource("SettingsWindow.xaml");
        var forbidden = new[]
        {
            "TokenBox",
            "PasteTokenButton",
            "TokenHint",
            "settings.paste",
            "settings.tokenlabel",
            "Internal Connection token",
            "PasswordBox"
        };

        var found = forbidden.Where(pattern =>
            Regex.IsMatch(xaml, Regex.Escape(pattern), RegexOptions.IgnoreCase)).ToList();

        Assert.True(found.Count == 0,
            "SettingsWindow.xaml still contains manual internal-token UI: " + string.Join(", ", found));
    }

    [Fact]
    public void SettingsWindowCodeBehind_HasNoManualTokenPath()
    {
        var code = ReadSource("SettingsWindow.xaml.cs");
        var forbidden = new[]
        {
            "TokenBox",
            "PasteTokenButton",
            "TokenHint",
            "ImportTokenFromClipboard",
            "enteringManualToken",
            "_tokenReadyToSave"
        };

        var found = forbidden.Where(pattern =>
            Regex.IsMatch(code, Regex.Escape(pattern), RegexOptions.IgnoreCase)).ToList();

        Assert.True(found.Count == 0,
            "SettingsWindow.xaml.cs still reads or writes the internal token from the UI: " + string.Join(", ", found));
    }

    [Fact]
    public void Localization_HasNoOrphanedManualTokenKeys()
    {
        var code = ReadSource("Localization.cs");
        var forbidden = new[]
        {
            "settings.tokenlabel",
            "settings.tokenhint",
            "settings.noclipboard",
            "settings.tokenimported",
            "settings.tokenerror",
            "settings.tokenready"
        };

        var found = forbidden.Where(pattern =>
            Regex.IsMatch(code, Regex.Escape(pattern), RegexOptions.IgnoreCase)).ToList();

        Assert.True(found.Count == 0,
            "Localization.cs still defines manual internal-token keys: " + string.Join(", ", found));
    }
}
