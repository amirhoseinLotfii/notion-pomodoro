using NotionPomodoro;
using Xunit;

namespace NotionPomodoro.Tests.Infrastructure;

public sealed class AppDataLocationsTests
{
    [Fact]
    public void OverrideEnvironmentVariable_TakesPrecedence()
    {
        Environment.SetEnvironmentVariable(AppDataLocations.OverrideEnvironmentVariable, @"C:\temp\isolated-profile");
        try
        {
            Assert.Equal(@"C:\temp\isolated-profile", AppDataLocations.DataRoot());
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppDataLocations.OverrideEnvironmentVariable, null);
        }
    }

    [Fact]
    public void EmptyOverride_IsIgnored()
    {
        Environment.SetEnvironmentVariable(AppDataLocations.OverrideEnvironmentVariable, "   ");
        try
        {
            Assert.EndsWith(AppDataLocations.FolderName, AppDataLocations.DataRoot(), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppDataLocations.OverrideEnvironmentVariable, null);
        }
    }

    [Fact]
    public void WithoutOverride_PointsAtLocalApplicationData()
    {
        Environment.SetEnvironmentVariable(AppDataLocations.OverrideEnvironmentVariable, null);
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppDataLocations.FolderName);
        Assert.Equal(expected, AppDataLocations.DataRoot());
    }
}
