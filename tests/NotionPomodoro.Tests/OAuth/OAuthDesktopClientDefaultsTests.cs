using NotionPomodoro;
using NotionPomodoro.Infrastructure.OAuth;
using Xunit;

namespace NotionPomodoro.Tests.OAuth;

public sealed class OAuthDesktopClientDefaultsTests
{
    private static string CreateIsolatedProfile()
    {
        var profile = Path.Combine(
            Path.GetTempPath(),
            "notion-pomodoro-tests",
            "oauth-defaults-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        return profile;
    }

    [Fact]
    public void LoadForCurrentUser_OnFreshProfile_WritesPublicDefaults()
    {
        var profile = CreateIsolatedProfile();
        Environment.SetEnvironmentVariable(AppDataLocations.OverrideEnvironmentVariable, profile);
        try
        {
            OAuthDesktopClient.LoadForCurrentUser();

            var written = File.ReadAllText(Path.Combine(profile, "oauth-settings.json"));
            Assert.Multiple(
                () => Assert.Contains("https://", written, StringComparison.Ordinal),
                () => Assert.DoesNotContain("\"workerBaseUrl\": \"\"", written, StringComparison.Ordinal),
                () => Assert.DoesNotContain("\"googleDesktopClientId\": \"\"", written, StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppDataLocations.OverrideEnvironmentVariable, null);
            Directory.Delete(profile, recursive: true);
        }
    }

    [Fact]
    public void LoadForCurrentUser_WithExistingSettings_PreservesOverrides()
    {
        var profile = CreateIsolatedProfile();
        Environment.SetEnvironmentVariable(AppDataLocations.OverrideEnvironmentVariable, profile);
        try
        {
            var path = Path.Combine(profile, "oauth-settings.json");
            File.WriteAllText(path,
                """{"workerBaseUrl": "https://override.example", "googleDesktopClientId": "override-id"}""");

            OAuthDesktopClient.LoadForCurrentUser();

            Assert.Equal(
                """{"workerBaseUrl": "https://override.example", "googleDesktopClientId": "override-id"}""",
                File.ReadAllText(path));
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppDataLocations.OverrideEnvironmentVariable, null);
            Directory.Delete(profile, recursive: true);
        }
    }
}
