using System.Windows;
using NotionPomodoro.Infrastructure.Notion;
using NotionPomodoro.Infrastructure.Storage;

namespace NotionPomodoro;

public partial class App : global::System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var dataProtector = new WindowsDpapiDataProtector();
        var settingsStore = new SettingsStore(dataProtector);
        var timeProvider = TimeProvider.System;
        var notionClientFactory = new NotionWorkspaceClientFactory();
        try
        {
            var mainWindow = new MainWindow(settingsStore, dataProtector, timeProvider, notionClientFactory);
            MainWindow = mainWindow;
            mainWindow.Show();
        }
        catch (ProtectedStorageException exception)
        {
            MessageBox.Show(
                $"{exception.Message}\n\nNotion Pomodoro will close without replacing the existing file.",
                "Notion Pomodoro",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
