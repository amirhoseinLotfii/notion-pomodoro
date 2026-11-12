using System.Windows;
using NotionPomodoro.Infrastructure.Notion;

namespace NotionPomodoro;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settingsStore = new SettingsStore();
        var timeProvider = TimeProvider.System;
        var notionClientFactory = new NotionWorkspaceClientFactory();
        var mainWindow = new MainWindow(settingsStore, timeProvider, notionClientFactory);
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
