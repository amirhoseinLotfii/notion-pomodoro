using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.UIA3;
using Xunit;

namespace NotionPomodoro.UiTests;

/// <summary>
/// Guards the isolation of UI tests from the owner's real profile
/// (%LOCALAPPDATA%\NotionPomodoro). The app must write its settings under the
/// temporary data directory passed by IsolatedAppLauncher, and the real
/// directory must not be created or modified.
/// </summary>
public sealed class IsolationTests
{
    [Fact]
    public void SaveSettings_Isolated_WritesToTempDirectoryOnly()
    {
        var realProfile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NotionPomodoro");
        var realSettingsBefore = File.Exists(Path.Combine(realProfile, "settings.json"))
            ? File.ReadAllText(Path.Combine(realProfile, "settings.json"))
            : null;

        var (app, dataDirectory) = IsolatedAppLauncher.Launch();
        try
        {
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(30));
            var cf = automation.ConditionFactory;

            AutomationElement FindById(string id) =>
                window.FindFirstDescendant(cf.ByAutomationId(id))
                    ?? throw new InvalidOperationException($"Element with AutomationId '{id}' was not found.");

            FindById("ShellSettingsButton").AsButton().Invoke();
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (window.FindFirstDescendant(cf.ByAutomationId("RouteActionButton")) is null)
            {
                Assert.True(DateTime.UtcNow < deadline, "Settings route did not open.");
                Thread.Sleep(200);
            }
            FindById("RouteActionButton").AsButton().Invoke();

            // Save without changing anything: proves the write path, not a value change.
            var saveDeadline = DateTime.UtcNow.AddSeconds(5);
            while (window.FindFirstDescendant(cf.ByAutomationId("settings.save")) is null)
            {
                Assert.True(DateTime.UtcNow < saveDeadline, "Settings dialog did not open.");
                Thread.Sleep(200);
            }
            FindById("settings.save").AsButton().Invoke();

            // Wait up to 5 seconds for the isolated settings file to appear.
            var settingsPath = Path.Combine(dataDirectory, "settings.json");
            var fileDeadline = DateTime.UtcNow.AddSeconds(5);
            while (!File.Exists(settingsPath))
            {
                Assert.True(DateTime.UtcNow < fileDeadline, $"App did not write settings.json under the isolated directory {dataDirectory}.");
                Thread.Sleep(200);
            }
            Assert.True(File.Exists(settingsPath), $"Expected settings.json under the isolated directory {dataDirectory}.");
        }
        finally
        {
            IsolatedAppLauncher.Cleanup(app, dataDirectory);
        }

        var realSettingsAfter = File.Exists(Path.Combine(realProfile, "settings.json"))
            ? File.ReadAllText(Path.Combine(realProfile, "settings.json"))
            : null;
        Assert.Equal(realSettingsBefore, realSettingsAfter);
    }
}
