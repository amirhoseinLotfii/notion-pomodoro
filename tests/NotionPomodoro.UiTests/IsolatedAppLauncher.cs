using System.Diagnostics;
using Xunit;

namespace NotionPomodoro.UiTests;

/// <summary>
/// Launches the published EXE with an isolated data directory so tests never
/// read or write the owner's real profile under %LOCALAPPDATA%\NotionPomodoro.
/// The app resolves its data root through NOTIONPOMODORO_DATA_DIR
/// (AppDataLocations.DataRoot); LOCALAPPDATA is overridden as well for any
/// component that reads the environment variable directly.
/// </summary>
internal static class IsolatedAppLauncher
{
    public static (FlaUI.Core.Application App, string DataDirectory) Launch()
    {
        var dataDirectory = Path.Combine(
            Path.GetTempPath(),
            "notion-pomodoro-ui-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDirectory);

        var psi = new ProcessStartInfo
        {
            FileName = ResolveExePath(),
            UseShellExecute = false
        };
        psi.Environment["LOCALAPPDATA"] = dataDirectory;
        psi.Environment["NOTIONPOMODORO_DATA_DIR"] = dataDirectory;

        return (FlaUI.Core.Application.Launch(psi), dataDirectory);
    }

    public static string ResolveExePath()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
        var path = Path.Combine(repoRoot, "dist", "publish", "NotionPomodoro.exe");
        Assert.True(File.Exists(path), $"Published EXE not found at {path}. Run: dotnet publish NotionPomodoro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist\\publish");
        return path;
    }

    public static void Cleanup(FlaUI.Core.Application? app, string? dataDirectory)
    {
        try { app?.Close(); } catch { }
        try { app?.Kill(); } catch { }
        try { app?.Dispose(); } catch { }
        KillLeftoverProcess();
        if (dataDirectory is not null)
        {
            try { Directory.Delete(dataDirectory, recursive: true); } catch { /* best effort */ }
        }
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
