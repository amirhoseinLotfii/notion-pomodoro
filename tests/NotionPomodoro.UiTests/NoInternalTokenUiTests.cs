using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using Xunit;

namespace NotionPomodoro.UiTests;

/// <summary>
/// Product rule: the end user never sees or types the internal Notion token.
/// Authentication happens only through the OAuth connection flow, so the
/// Settings window must not contain a token text box or a clipboard-import
/// button. Selectors use stable AutomationIds only.
/// </summary>
public sealed class NoInternalTokenUiTests
{
    [Fact]
    public void SettingsDialog_DoesNotExposeInternalTokenControls()
    {
        var (app, dataDirectory) = IsolatedAppLauncher.Launch();
        try
        {
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(30));
            var cf = automation.ConditionFactory;

            AutomationElement? FindByIdOrNull(AutomationElement scope, string id) =>
                scope.FindFirstDescendant(cf.ByAutomationId(id));

            FindByIdOrNull(window, "ShellSettingsButton")!.AsButton().Invoke();
            var routeDeadline = DateTime.UtcNow.AddSeconds(5);
            while (FindByIdOrNull(window, "RouteActionButton") is null)
            {
                Assert.True(DateTime.UtcNow < routeDeadline, "Settings route did not open.");
                Thread.Sleep(200);
            }
            FindByIdOrNull(window, "RouteActionButton")!.AsButton().Invoke();

            AutomationElement? dialog = null;
            var dialogDeadline = DateTime.UtcNow.AddSeconds(5);
            while (dialog is null)
            {
                Assert.True(DateTime.UtcNow < dialogDeadline, "Settings window did not open.");
                Thread.Sleep(200);
                dialog = app.GetAllTopLevelWindows(automation)
                    .FirstOrDefault(w => FindByIdOrNull(w, "LanguagePicker") is not null);
            }

            // The manual-token password box (AutomationId "TokenBox" from x:Name)
            // and the clipboard-import button (Uid settings.paste) must be gone.
            Assert.Null(FindByIdOrNull(dialog, "TokenBox"));
            Assert.Null(FindByIdOrNull(dialog, "settings.paste"));

            // No password input of any kind may exist in the Settings window.
            var passwordBoxes = dialog.FindAllDescendants(cf.ByControlType(ControlType.Edit))
                .Where(e => (bool?)e.FrameworkAutomationElement?.IsPassword == true)
                .ToList();
            Assert.True(passwordBoxes.Count == 0,
                "Settings window still contains a password input (manual token field).");
        }
        finally
        {
            IsolatedAppLauncher.Cleanup(app, dataDirectory);
        }
    }
}
