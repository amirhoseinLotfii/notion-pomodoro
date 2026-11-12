using System.IO;
using System.Text.Json;
using NotionPomodoro;
using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Infrastructure.Storage;

public sealed class SettingsStore : ISettingsStore
{
    private readonly string _directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotionPomodoro");
    private string SettingsPath => Path.Combine(_directory, "settings.json");
    public string StatePath => Path.Combine(_directory, "timer-state.json");

    public UserSettings Load()
    {
        if (!File.Exists(SettingsPath)) return new UserSettings();
        try { return JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(SettingsPath)) ?? new UserSettings(); }
        catch { return new UserSettings(); }
    }

    public void Save(UserSettings settings)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void SaveState(TimerState? state)
    {
        Directory.CreateDirectory(_directory);
        if (state is null)
        {
            if (File.Exists(StatePath)) File.Delete(StatePath);
            return;
        }
        File.WriteAllText(StatePath, JsonSerializer.Serialize(state));
    }

    public TimerState? LoadState()
    {
        if (!File.Exists(StatePath)) return null;
        try { return JsonSerializer.Deserialize<TimerState>(File.ReadAllText(StatePath)); }
        catch { return null; }
    }
}
