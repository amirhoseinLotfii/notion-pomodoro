using System.Windows;

namespace NotionPomodoro;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settingsStore = new SettingsStore();
        var timeProvider = TimeProvider.System;
        var mainWindow = new MainWindow(settingsStore, timeProvider);
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
