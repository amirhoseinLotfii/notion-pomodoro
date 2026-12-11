using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Linq;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using Xunit;

namespace NotionPomodoro.UiTests;

/// <summary>
/// Language switch tests driven through the real Settings UI, using stable
/// AutomationIds only (never localized names). Each switch is saved through
/// SaveButton and verified on the shell: the Today nav name, the route title,
/// and the nav button position (right half under RTL, left half under LTR),
/// which is the observable proxy for the root FlowDirection.
/// </summary>
public sealed class LanguageSwitchTests : IDisposable
{
    private const string PersianTodayNav = "امروز";
    private const string EnglishTodayNav = "Today";
    private static readonly Regex ArabicScript = new(@"[\u0600-\u06FF]", RegexOptions.Compiled);

    private readonly Application _app;
    private readonly UIA3Automation _automation;
    private readonly AutomationElement _window;
    private readonly ConditionFactory _cf;

    public LanguageSwitchTests()
    {
        _app = FlaUI.Core.Application.Launch(ResolveExePath());
        _automation = new UIA3Automation();
        _window = _app.GetMainWindow(_automation, TimeSpan.FromSeconds(30));
        _cf = _automation.ConditionFactory;
    }

    private static string ResolveExePath()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
        var path = Path.Combine(repoRoot, "dist", "publish", "NotionPomodoro.exe");
        Assert.True(File.Exists(path), $"Published EXE not found at {path}. Run: dotnet publish NotionPomodoro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist\\publish");
        return path;
    }

    private AutomationElement FindById(string automationId) =>
        _window.FindFirstDescendant(_cf.ByAutomationId(automationId))
            ?? throw new InvalidOperationException($"Element with AutomationId '{automationId}' was not found.");

    private AutomationElement? FindByIdOrNull(string automationId) =>
        _window.FindFirstDescendant(_cf.ByAutomationId(automationId));

    private static bool HasArabicScript(string? text) => !string.IsNullOrEmpty(text) && ArabicScript.IsMatch(text);

    /// <summary>Opens Settings via the shell route, then its action button opens the dialog.</summary>
    private AutomationElement OpenSettingsDialog()
    {
        FindById("ShellSettingsButton").AsButton().Invoke();
        WaitUntil(() => FindByIdOrNull("RouteActionButton") is not null, TimeSpan.FromSeconds(5), "Settings route did not open.");
        FindById("RouteActionButton").AsButton().Invoke();

        AutomationElement? dialog = null;
        WaitUntil(() =>
        {
            dialog = _app.GetAllTopLevelWindows(_automation)
                .FirstOrDefault(window => window.FindFirstDescendant(_cf.ByAutomationId("LanguagePicker")) is not null);
            return dialog is not null;
        }, TimeSpan.FromSeconds(5), "Settings window with LanguagePicker did not open.");
        return dialog!;
    }

    /// <summary>Selects the language combo item by position (0 = English, 1 = Persian) and saves.</summary>
    private void SaveLanguage(int itemIndex)
    {
        var dialog = OpenSettingsDialog();
        var picker = dialog.FindFirstDescendant(_cf.ByAutomationId("LanguagePicker"));
        picker.Patterns.ExpandCollapse.Pattern.Expand();
        WaitUntil(() => picker.FindAllChildren(_cf.ByControlType(ControlType.ListItem)).Length >= 2,
            TimeSpan.FromSeconds(5), "LanguagePicker items did not appear.");
        var items = picker.FindAllChildren(_cf.ByControlType(ControlType.ListItem));
        items[itemIndex].Patterns.SelectionItem.Pattern.Select();
        Thread.Sleep(300);
        picker.Patterns.ExpandCollapse.Pattern.Collapse();

        // The app's XAML gives buttons a Uid (settings.save) which WPF exposes as the
        // AutomationId; the x:Name SaveButton is not the AutomationId here.
        AutomationElement? saveButton = dialog.FindFirstDescendant(_cf.ByAutomationId("settings.save"))
            ?? dialog.FindFirstDescendant(_cf.ByAutomationId("SaveButton"));
        Assert.NotNull(saveButton);
        saveButton.AsButton().Invoke();
        WaitUntil(() => _app.GetAllTopLevelWindows(_automation)
                .All(window => window.FindFirstDescendant(_cf.ByAutomationId("LanguagePicker")) is null),
            TimeSpan.FromSeconds(5), "Settings window did not close after SaveButton.");
        // Allow the shell to apply language, direction, and automation names.
        Thread.Sleep(500);
    }

    private void AssertLanguage(string expectedTodayNav, bool expectPersian)
    {
        var navButton = FindById("TodayNavButton");
        WaitUntil(() => (navButton.Properties.Name.ValueOrDefault ?? "").Contains(expectedTodayNav, StringComparison.Ordinal),
            TimeSpan.FromSeconds(5), $"TodayNavButton name did not become '{expectedTodayNav}'.");

        var navName = navButton.Properties.Name.ValueOrDefault ?? "";
        Assert.Contains(expectedTodayNav, navName, StringComparison.Ordinal);
        if (expectPersian) Assert.True(HasArabicScript(navName), $"TodayNavButton name '{navName}' is not Persian text.");

        var routeTitle = FindById("RouteTitle").Properties.Name.ValueOrDefault ?? "";
        if (!string.IsNullOrEmpty(routeTitle))
        {
            Assert.True(HasArabicScript(routeTitle) == expectPersian,
                $"RouteTitle '{routeTitle}' does not match the expected language (Persian: {expectPersian}).");
        }

        // Root direction proxy: under RTL the whole sidebar (with the nav buttons)
        // is laid out on the right half of the window.
        var windowRect = _window.BoundingRectangle;
        var navRect = navButton.BoundingRectangle;
        var navIsOnRight = navRect.Left + navRect.Width / 2 > windowRect.Left + windowRect.Width / 2;
        Assert.True(navIsOnRight == expectPersian,
            $"Navigation side did not match direction: nav on right = {navIsOnRight}, expected Persian/RTL = {expectPersian}.");
    }

    [Fact]
    public void Settings_LanguageSwitch_EnglishToPersian_UpdatesTextAndDirection()
    {
        SaveLanguage(itemIndex: 0); // English (baseline, regardless of the persisted state)
        AssertLanguage(EnglishTodayNav, expectPersian: false);

        SaveLanguage(itemIndex: 1); // Persian
        AssertLanguage(PersianTodayNav, expectPersian: true);
        CaptureWindowScreenshot("persian");
    }

    [Fact]
    public void Settings_LanguageSwitch_PersianToEnglish_UpdatesTextAndDirection()
    {
        SaveLanguage(itemIndex: 1); // Persian (baseline, regardless of the persisted state)
        AssertLanguage(PersianTodayNav, expectPersian: true);

        SaveLanguage(itemIndex: 0); // English
        AssertLanguage(EnglishTodayNav, expectPersian: false);
        CaptureWindowScreenshot("english");
    }

    /// <summary>
    /// Captures the application window (never the whole desktop) when
    /// NOTION_UI_SCREENSHOT_DIR points at a directory outside the repository.
    /// </summary>
    private void CaptureWindowScreenshot(string label)
    {
        var directory = Environment.GetEnvironmentVariable("NOTION_UI_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;
        try
        {
            var image = FlaUI.Core.Capturing.Capture.Element(_window);
            image.ToFile(Path.Combine(directory, $"language-switch-{label}.png"));
        }
        catch
        {
            // Screenshots are evidence only; never fail a switch test on capture problems.
        }
    }

    private static void WaitUntil(Func<bool> condition, TimeSpan timeout, string failureMessage)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            try { if (condition()) return; }
            catch { /* element not ready yet */ }
            Thread.Sleep(150);
        }

        Assert.True(false, failureMessage);
    }

    public void Dispose()
    {
        try { _app.Close(); } catch { }
        try { _app.Kill(); } catch { }
        try { _app.Dispose(); } catch { }
        _automation.Dispose();
        KillLeftoverProcess();
    }

    private static void KillLeftoverProcess()
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "taskkill",
            Arguments = "/F /IM NotionPomodoro.exe /T",
            CreateNoWindow = true,
            UseShellExecute = false
        });
        process?.WaitForExit(10_000);
    }
}
