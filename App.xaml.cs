using System.Windows;
using NotionPomodoro.Application.UseCases.Workspace;
using NotionPomodoro.Infrastructure.Notion;
using NotionPomodoro.Infrastructure.Storage;
using NotionPomodoro.Presentation.ViewModels;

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
        var workspaceProvisioner = new NotionWorkspaceProvisioner();
        var workspacePageViewModel = new WorkspacePageViewModel(new LoadWorkspacePageUseCase());
        try
        {
            var mainWindow = new MainWindow(settingsStore, dataProtector, timeProvider, notionClientFactory, workspaceProvisioner, workspacePageViewModel);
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
