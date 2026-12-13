using System.Windows;
using Microsoft.Win32;
using NotionPomodoro.Application.UseCases.Workspace;
using NotionPomodoro.Design;
using NotionPomodoro.Infrastructure.Notion;
using NotionPomodoro.Infrastructure.Observability;
using NotionPomodoro.Infrastructure.Storage;
using NotionPomodoro.Presentation.ViewModels;

namespace NotionPomodoro;

public partial class App : global::System.Windows.Application
{
    private LangfuseTracing? _langfuseTracing;

    /// <summary>Application-wide theme service. Wired once at startup.</summary>
    public static ThemeService Theme { get; private set; } = null!;

    public static AppTheme ParseThemePreference(string? theme) => theme switch
    {
        "Light" => AppTheme.Light,
        "Dark" => AppTheme.Dark,
        _ => AppTheme.System
    };

    /// <summary>Applies a persisted preference ("System", "Light", "Dark").</summary>
    public static void SetThemePreference(string? theme)
    {
        Theme.Preference = ParseThemePreference(theme);
        Theme.Apply();
    }

    private static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            return value is int light && light == 0;
        }
        catch (System.Exception)
        {
            return false;
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Theme = new ThemeService(Resources, IsSystemDark);
        Theme.Apply();
        // While the System preference is active, follow OS theme changes live.
        SystemEvents.UserPreferenceChanged += (_, _) =>
        {
            if (Theme.Preference == AppTheme.System)
            {
                Theme.Apply();
            }
        };

        var dataProtector = new WindowsDpapiDataProtector();
        _langfuseTracing = LangfuseTracing.TryCreateFromEnvironment();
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

    protected override void OnExit(ExitEventArgs e)
    {
        _langfuseTracing?.Dispose();
        base.OnExit(e);
    }
}
