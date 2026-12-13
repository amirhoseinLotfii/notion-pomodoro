using Xunit;

namespace NotionPomodoro.Tests.Text;

public sealed class LocalizationTests
{
    [Fact]
    public void EveryKey_HasBothEnglishAndPersianText()
    {
        var missing = new List<string>();
        foreach (var (key, (english, persian)) in LocalizationEntries())
        {
            if (string.IsNullOrWhiteSpace(english)) missing.Add($"{key}:en");
            if (string.IsNullOrWhiteSpace(persian)) missing.Add($"{key}:fa");
        }
        Assert.True(missing.Count == 0, "Missing translations: " + string.Join(", ", missing));
    }

    [Fact]
    public void PersianText_IsDistinctFromEnglishForUserFacingKeys()
    {
        var identical = LocalizationEntries()
            .Where(pair => !pair.Value.English.Equals(pair.Value.Persian, StringComparison.Ordinal))
            .Count();
        var total = LocalizationEntries().Count;
        Assert.True(identical > total / 2, "Most user-facing keys should have real Persian translations.");
    }

    [Fact]
    public void UnknownKey_ReturnsKeyItself()
    {
        Assert.Equal("unknown.key.name", Localization.Get("en", "unknown.key.name"));
        Assert.Equal("unknown.key.name", Localization.Get("fa", "unknown.key.name"));
    }

    [Fact]
    public void NullLanguage_FallsBackToEnglish()
    {
        Assert.Equal("Timer", Localization.Get(null, "shell.nav.timer"));
    }

    [Fact]
    public void FormatArguments_AreApplied()
    {
        var text = Localization.Get("en", "main.assignmentsloaded", 3, "Today");
        Assert.Contains("3", text);
        Assert.Contains("Today", text);
    }

    [Fact]
    public void PersianVariant_IsUsedForFa()
    {
        Assert.Equal("امروز", Localization.Get("fa", "main.today"));
        Assert.Equal("Today", Localization.Get("en", "main.today"));
    }

    [Fact]
    public void InterruptedStatusCopy_IsDistinctFromCompleted()
    {
        Assert.NotEqual(
            Localization.Get("en", "shell.data.status.completed"),
            Localization.Get("en", "shell.data.status.voided"));
        Assert.NotEqual(
            Localization.Get("fa", "shell.data.status.completed"),
            Localization.Get("fa", "shell.data.status.voided"));
    }

    [Fact]
    public void LiveModeWarningCopy_ExplainsWrites()
    {
        var english = Localization.Get("en", "settings.liveconfirm");
        Assert.Contains("Live", english, StringComparison.Ordinal);
        Assert.Contains("Continue?", english, StringComparison.Ordinal);
        var persian = Localization.Get("fa", "settings.liveconfirm");
        Assert.Contains("Live", persian, StringComparison.Ordinal);
    }

    [Fact]
    public void RecoveryPromptCopy_ExplainsResumeAndDecline()
    {
        var english = Localization.Get("en", "main.recoveryconfirm");
        Assert.Contains("Resume", english, StringComparison.Ordinal);
        Assert.Contains("No", english, StringComparison.Ordinal);
    }

    [Fact]
    public void ShellNavigationKeys_AreCompleteForAllRoutes()
    {
        foreach (var key in new[] { "shell.nav.today", "shell.nav.tasks", "shell.nav.timer", "shell.nav.history", "shell.nav.setup", "shell.nav.settings" })
        {
            Assert.NotEqual(key, Localization.Get("en", key));
            Assert.NotEqual(key, Localization.Get("fa", key));
        }
    }

    [Fact]
    public void EmptyStateKeys_ExistForEveryWorkspacePage()
    {
        foreach (var page in new[] { "today", "tasks", "history" })
        {
            Assert.NotEqual($"shell.data.empty.{page}.title", Localization.Get("en", $"shell.data.empty.{page}.title"));
            Assert.NotEqual($"shell.data.empty.{page}.description", Localization.Get("en", $"shell.data.empty.{page}.description"));
        }
    }

    [Fact]
    public void ErrorStateKeys_Exist()
    {
        Assert.NotEqual("shell.data.error.title", Localization.Get("en", "shell.data.error.title"));
        Assert.NotEqual("shell.data.loading.title", Localization.Get("fa", "shell.data.loading.title"));
    }

    [Fact]
    public void Apply_SetsRightToLeftFlowForPersianWindow()
    {
        // The runtime Persian settings probe recorded UIA FlowDirection as
        // empty (WPF does not surface it through UIA), so the RTL contract is
        // asserted directly against the Localization.Apply implementation.
        RunSta(() =>
        {
            var window = new System.Windows.Window();
            try
            {
                Localization.Apply(window, "fa");
                Assert.Equal(System.Windows.FlowDirection.RightToLeft, window.FlowDirection);

                Localization.Apply(window, "en");
                Assert.Equal(System.Windows.FlowDirection.LeftToRight, window.FlowDirection);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static void RunSta(Action action)
    {
        var thread = new Thread(() => action());
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    private static List<KeyValuePair<string, (string English, string Persian)>> LocalizationEntries()
    {
        var dictionaryField = typeof(Localization).GetField("Texts",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var dictionary = (Dictionary<string, (string English, string Persian)>)(dictionaryField!.GetValue(null) ?? throw new InvalidOperationException("Localization dictionary missing."));
        return [.. dictionary];
    }
}
