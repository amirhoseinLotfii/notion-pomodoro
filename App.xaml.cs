using System.Windows;
using NotionPomodoro.Infrastructure.Notion;
using NotionPomodoro.Infrastructure.Storage;

namespace NotionPomodoro;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settingsStore = new SettingsStore();
        var tokenProtector = new WindowsDpapiTokenProtector();
        var timeProvider = TimeProvider.System;
        var notionClientFactory = new NotionWorkspaceClientFactory();
        var mainWindow = new MainWindow(settingsStore, tokenProtector, timeProvider, notionClientFactory);
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
