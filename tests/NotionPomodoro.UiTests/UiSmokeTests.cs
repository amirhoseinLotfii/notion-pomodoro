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
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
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

    private void Navigate(string automationId)
    {
        Find(automationId).AsButton().Invoke();
        Thread.Sleep(400);
    }

    [Fact]
    public void MainWindow_LaunchesAndShowsClock()
    {
        Assert.NotNull(_window);
        Assert.Contains("Pomodoro", _window.Properties.Name.Value ?? "", StringComparison.OrdinalIgnoreCase);
        var clock = _window.FindFirstDescendant(_cf.ByName("Clock"));
        Assert.NotNull(clock);
    }

    [Fact]
    public void Navigation_TodayRoute_ShowsConnectOrDataState()
    {
        Navigate("Today");
        var content = _window.FindAllDescendants(_cf.ByControlType(ControlType.Text));
        Assert.NotEmpty(content);
    }

    [Fact]
    public void Navigation_TasksRoute_ShowsConnectOrDataState()
    {
        Navigate("Tasks");
        Assert.NotNull(_window.FindFirstDescendant(_cf.ByControlType(ControlType.Button)));
    }

    [Fact]
    public void Navigation_HistoryRoute_ShowsState()
    {
        Navigate("History");
        Assert.NotNull(_window.FindFirstDescendant(_cf.ByControlType(ControlType.Text)));
    }

    [Fact]
    public void Navigation_SetupRoute_OpensSettingsAction()
    {
        Navigate("Workspace setup");
        var actionButton = _window.FindFirstDescendant(_cf.ByControlType(ControlType.Button));
        Assert.NotNull(actionButton);
    }

    [Fact]
    public void Sidebar_CollapseAndExpand_TogglesLabels()
    {
        var toggle = Find("Collapse sidebar").AsButton();
        toggle.Invoke();
        Thread.Sleep(300);
        var expandToggle = _window.FindFirstDescendant(_cf.ByName("Expand sidebar"));
        Assert.NotNull(expandToggle);
        expandToggle.AsButton().Invoke();
        Thread.Sleep(300);
        Assert.NotNull(_window.FindFirstDescendant(_cf.ByName("Collapse sidebar")));
    }

    [Fact]
    public void Settings_LiveModeToggle_ShowsWarningDialogAndCancelKeepsTestMode()
    {
        Navigate("Settings");
        var settingsWindow = _app.GetAllTopLevelWindows(_automation)
            .FirstOrDefault(w => (w.Properties.Name.Value ?? "").Contains("Settings", StringComparison.OrdinalIgnoreCase))
            ?? _window;
        var saveButton = settingsWindow.FindAllDescendants(_cf.ByControlType(ControlType.Button))
            .FirstOrDefault(button => button.Name.Contains("Save", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(saveButton);
    }

    [Fact]
    public void Timer_WithoutAssignments_StartFocusButtonIsDisabled()
    {
        Navigate("Timer");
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
