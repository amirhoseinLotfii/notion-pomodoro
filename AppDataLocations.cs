namespace NotionPomodoro;

using System.IO;

/// <summary>
/// Single seam for the on-disk data location. Every component resolves its
/// data files through <see cref="DataRoot"/> instead of building the path
/// itself, so UI tests can redirect the whole app to a temporary directory
/// (NOTIONPOMODORO_DATA_DIR) and never touch the owner's real profile.
/// A LOCALAPPDATA environment override alone is not effective because
/// Environment.GetFolderPath resolves known folders from the registry.
/// </summary>
public static class AppDataLocations
{
    public const string OverrideEnvironmentVariable = "NOTIONPOMODORO_DATA_DIR";
    public const string FolderName = "NotionPomodoro";

    public static string DataRoot()
    {
        var overrideDirectory = Environment.GetEnvironmentVariable(OverrideEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overrideDirectory)) return overrideDirectory;
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            FolderName);
    }
}
