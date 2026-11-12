using NotionPomodoro;

namespace NotionPomodoro.Application.Abstractions;

public interface ISettingsStore
{
    UserSettings Load();
    void Save(UserSettings settings);
    TimerState? LoadState();
    void SaveState(TimerState? state);
}
