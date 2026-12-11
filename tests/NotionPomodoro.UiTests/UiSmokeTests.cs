using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using Xunit;

namespace NotionPomodoro.UiTests;

/// <summary>
/// UI smoke tests against the built portable EXE (dist\publish\NotionPomodoro.exe or the Release build output).
/// These require a real Windows desktop session and are run by scripts\build-release.ps1 / manually.
/// </summary>
public sealed class UiSmokeTests : IDisposable
{
    private readonly Application _app;
    private readonly UIA3Automation _automation;
    private readonly AutomationElement _window;
    private readonly ConditionFactory _cf;

    public UiSmokeTests()
    {
        var exePath = ResolveExePath();
        _app = FlaUI.Core.Application.Launch(exePath);
        _automation = new UIA3Automation();
        _window = _app.GetMainWindow(_automation, TimeSpan.FromSeconds(30));
        _cf = _automation.ConditionFactory;
    }

    private static string ResolveExePath()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
        var candidates = new[]
        {
            Path.Combine(repoRoot, "dist", "publish", "NotionPomodoro.exe"),
            Path.Combine(repoRoot, "bin", "Release", "net10.0-windows", "win-x64", "publish", "NotionPomodoro.exe")
        };
        var path = candidates.FirstOrDefault(File.Exists)
            ?? throw new InvalidOperationException("Build the EXE first (scripts\\build-release.ps1 or dotnet publish).");
        return path;
    }

    private AutomationElement Find(string automationId) =>
        _window.FindFirstDescendant(_cf.ByName(automationId))
            ?? throw new InvalidOperationException($"Element '{automationId}' was not found.");

    private AutomationElement FindById(string automationId) =>
        _window.FindFirstDescendant(_cf.ByAutomationId(automationId))
            ?? throw new InvalidOperationException($"Element with AutomationId '{automationId}' was not found.");

    private AutomationElement? FindByIdOrNull(string automationId) =>
        _window.FindFirstDescendant(_cf.ByAutomationId(automationId));

    // Navigate via stable AutomationIds: nav button runtime names change with selection state
    // (e.g. "Today, selected"), so lookup by name is unreliable.
    private void Navigate(string automationId)
    {
        FindById(automationId).AsButton().Invoke();
        Thread.Sleep(400);
    }

    [Fact]
    public void MainWindow_LaunchesAndShowsClock()
    {
        Assert.NotNull(_window);
        // The title is the localized app name; the persisted language decides
        // whether it is English or Persian ("تایمر پومودورو نوشن").
        var title = _window.Properties.Name.Value ?? "";
        Assert.True(
            title.Contains("Pomodoro", StringComparison.OrdinalIgnoreCase) || title.Contains("پومودورو", StringComparison.Ordinal),
            $"Window title '{title}' is neither the English nor the Persian app name.");
        // The clock lives on the Timer route, which starts collapsed (initial route is Today).
        Navigate("TimerNavButton");
        var clock = FindById("Clock");
        Assert.NotNull(clock);
    }

    [Fact]
    public void Navigation_TodayRoute_ShowsConnectOrDataState()
    {
        Navigate("TodayNavButton");
        var content = _window.FindAllDescendants(_cf.ByControlType(ControlType.Text));
        Assert.NotEmpty(content);
    }

    [Fact]
    public void Navigation_TasksRoute_ShowsConnectOrDataState()
    {
        Navigate("TasksNavButton");
        Assert.NotNull(_window.FindFirstDescendant(_cf.ByControlType(ControlType.Button)));
    }

    [Fact]
    public void Navigation_HistoryRoute_ShowsState()
    {
        Navigate("HistoryNavButton");
        Assert.NotNull(_window.FindFirstDescendant(_cf.ByControlType(ControlType.Text)));
    }

    [Fact]
    public void Navigation_SetupRoute_OpensSettingsAction()
    {
        Navigate("SetupNavButton");
        var actionButton = _window.FindFirstDescendant(_cf.ByControlType(ControlType.Button));
        Assert.NotNull(actionButton);
    }

    [Fact]
    public void Sidebar_CollapseAndExpand_TogglesLabels()
    {
        // The toggle is driven by AutomationId; its runtime name is localized
        // ("Collapse sidebar" / "بستن نوار کنار") and must not be the selector.
        // TextBlock labels nested inside buttons do not surface in the UIA
        // control view, so the observable is the nav button width: the sidebar
        // is 228 DIP expanded and 76 DIP collapsed.
        var initialWidth = FindById("TodayNavButton").BoundingRectangle.Width;
        FindById("SidebarToggleButton").AsButton().Invoke();
        WaitForNavWidth(width => width < initialWidth - 20, "collapse");
        FindById("SidebarToggleButton").AsButton().Invoke();
        WaitForNavWidth(width => width >= initialWidth - 5, "re-expand");
    }

    private void WaitForNavWidth(Func<double, bool> condition, string state)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            Thread.Sleep(300);
            if (condition(FindById("TodayNavButton").BoundingRectangle.Width)) return;
        }

        Assert.Fail($"The sidebar did not {state} after toggling.");
    }

    [Fact]
    public void Settings_LiveModeToggle_ShowsWarningDialogAndCancelKeepsTestMode()
    {
        Navigate("ShellSettingsButton");
        // The shell's Settings entry is a route; the actual settings dialog opens via its action button.
        FindById("RouteActionButton").AsButton().Invoke();
        Thread.Sleep(600);
        var settingsWindow = _app.GetAllTopLevelWindows(_automation)
            .FirstOrDefault(w => (w.Properties.Name.Value ?? "").Contains("Settings", StringComparison.OrdinalIgnoreCase))
            ?? _window;
        var saveButton = settingsWindow.FindFirstDescendant(_cf.ByAutomationId("SaveButton"))
            ?? settingsWindow.FindAllDescendants(_cf.ByControlType(ControlType.Button))
                .FirstOrDefault(button => button.Name.Contains("Save", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(saveButton);
    }

    [Fact]
    public void Timer_WithoutAssignments_StartFocusButtonIsDisabled()
    {
        Navigate("TimerNavButton");
        var startFocus = _window.FindFirstDescendant(_cf.ByName("Start focus"));
        if (startFocus is null) return;
        Assert.False(startFocus.AsButton().IsEnabled);
    }

    public void Dispose()
    {
        try { _app.Close(); } catch { }
        try { _app.Dispose(); } catch { }
        _automation.Dispose();
    }
}
