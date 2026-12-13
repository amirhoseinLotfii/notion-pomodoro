using System.Diagnostics;
using System.IO;
using System.Media;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Navigation;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Application.UseCases.Sync;
using NotionPomodoro.Domain.Timer;
using NotionPomodoro.Infrastructure.OAuth;
using NotionPomodoro.Infrastructure.Storage;
using NotionPomodoro.Application.UseCases.Workspace;
using NotionPomodoro.Presentation.Diagnostics;
using NotionPomodoro.Presentation.Navigation;
using NotionPomodoro.Presentation.ViewModels;

namespace NotionPomodoro;

public partial class MainWindow : Window
{
    private readonly ISettingsStore _store;
    private readonly ITokenProtector _tokenProtector;
    private readonly INotionWorkspaceClientFactory _notionClientFactory;
    private readonly INotionWorkspaceProvisioner _workspaceProvisioner;
    private readonly WorkspacePageViewModel _workspacePageViewModel;
    private readonly ISyncQueue _syncQueue;
    private readonly IAssignmentCache _assignmentCache;
    private readonly SemaphoreSlim _workspaceSetupLock = new(1, 1);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly MonotonicCountdown _countdown;
    private readonly Dictionary<string, int> _pomodoroCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly MemoryStream? _completionSoundStream;
    private readonly SoundPlayer? _completionSoundPlayer;
    private OAuthDesktopClient? _oauthClient;
    private OAuthSession? _appSession;
    private UserSettings _settings;
    private TimerState? _current;
    private INotionWorkspaceClient? _client;
    private CancellationTokenSource? _countCancellation;
    private CancellationTokenSource? _routeLoadCancellation;
    private int _countRequestId;
    private bool _notionConnectionVerified;
    private bool _notionConnectionFailed;
    private DateTime _selectedDate = DateTime.Today;
    private int _remainingSeconds;
    private bool _isBusy;
    private bool _assignmentsLoaded;
    private bool _isSidebarCollapsed;
    private bool _allowCloseAfterConfirmation;
    private bool _needsRecoveryDecision;
    private bool _workspaceVerifiedThisRun;
    private readonly ShellNavigator _navigator = new();

    public MainWindow(
        ISettingsStore store,
        ITokenProtector tokenProtector,
        TimeProvider timeProvider,
        INotionWorkspaceClientFactory notionClientFactory,
        INotionWorkspaceProvisioner workspaceProvisioner,
        WorkspacePageViewModel workspacePageViewModel,
        ISyncQueue? syncQueue = null,
        IAssignmentCache? assignmentCache = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(tokenProtector);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(notionClientFactory);
        ArgumentNullException.ThrowIfNull(workspaceProvisioner);
        ArgumentNullException.ThrowIfNull(workspacePageViewModel);
        _store = store;
        _tokenProtector = tokenProtector;
        _notionClientFactory = notionClientFactory;
        _workspaceProvisioner = workspaceProvisioner;
        _workspacePageViewModel = workspacePageViewModel;
        _syncQueue = syncQueue ?? new EncryptedSyncQueue(tokenProtector as IDataProtector
            ?? throw new InvalidOperationException("The sync queue requires a data protector."),
            AppDataLocations.DataRoot());
        _assignmentCache = assignmentCache ?? new EncryptedAssignmentCache(tokenProtector as IDataProtector
            ?? throw new InvalidOperationException("The assignment cache requires a data protector."),
            AppDataLocations.DataRoot());
        _countdown = new MonotonicCountdown(timeProvider);
        InitializeComponent();
        BindingDiagnostics.Install();
        _settings = _store.Load();
        _settings.PendingNotionRefreshAckIds ??= [];
        App.SetThemePreference(_settings.Theme);
        try
        {
            var sound = global::System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/TimerComplete.wav"));
            if (sound is not null)
            {
                _completionSoundStream = new MemoryStream();
                sound.Stream.CopyTo(_completionSoundStream);
                sound.Stream.Dispose();
                _completionSoundStream.Position = 0;
                _completionSoundPlayer = new SoundPlayer(_completionSoundStream);
                _completionSoundPlayer.Load();
            }
        }
        catch { }
        Localization.Apply(this, _settings.Language);
        BindWorkspacePage();
        ApplySidebarLayout();
        AutomationProperties.SetName(TaskPicker, Localization.Get(_settings.Language, "main.tasklabel"));
        _timer.Tick += OnTimerTick;
        LoadButton.Click += async (_, _) => await LoadAssignmentsAsync();
        SettingsButton.Click += async (_, _) => await OpenSettingsAsync();
        ShellSettingsButton.Click += async (_, _) => await NavigateToAsync(ShellRoute.Settings);
        PreviewKeyDown += OnShellShortcutKeyDown;
        SidebarToggleButton.Click += (_, _) => ToggleSidebar();
        TodayNavButton.Click += async (_, _) => await NavigateToAsync(ShellRoute.Today);
        TasksNavButton.Click += async (_, _) => await NavigateToAsync(ShellRoute.Tasks);
        TimerNavButton.Click += async (_, _) => await NavigateToAsync(ShellRoute.Timer);
        HistoryNavButton.Click += async (_, _) => await NavigateToAsync(ShellRoute.History);
        SetupNavButton.Click += async (_, _) => await NavigateToAsync(ShellRoute.Setup);
        RouteActionButton.Click += async (_, _) => await OnRouteActionAsync();
        StartFocus.Click += async (_, _) => await StartPeriodAsync("Pomodoro Focus");
        StartBreak.Click += async (_, _) => await StartPeriodAsync("Pomodoro Break");
        PauseButton.Click += (_, _) => TogglePause();
        StopButton.Click += async (_, _) => await FinishPeriodAsync(voided: false);
        SkipButton.Click += async (_, _) => await FinishPeriodAsync(voided: true);
        PreviousDayButton.Click += async (_, _) => await SelectDateAsync(_selectedDate.AddDays(-1));
        NextDayButton.Click += async (_, _) => await SelectDateAsync(_selectedDate.AddDays(1));
        TodayButton.Click += async (_, _) => await SelectDateAsync(DateTime.Today);
        YesterdayButton.Click += async (_, _) => await SelectDateAsync(DateTime.Today.AddDays(-1));
        TaskPicker.SelectionChanged += async (_, _) =>
        {
            UpdateDisplay();
            await RefreshPomodoroCountAsync();
        };
        Loaded += async (_, _) =>
        {
            RefreshDurationSummary();
            RefreshConnectionBadge();
            UpdateSelectedDateLabel();
            await FlushSyncQueueAsync();
            await PromptRecoveryDecisionAsync();
            await NavigateToAsync(_current is null ? ShellRoute.Today : ShellRoute.Timer);
        };
        Closing += OnClosing;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        RestoreState();
        UpdateDisplay();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs eventArgs)
    {
        if (eventArgs.Mode == PowerModes.Suspend)
        {
            Dispatcher.Invoke(() =>
            {
                if (_current is null || _current.IsPaused) return;
                try
                {
                    _remainingSeconds = _countdown.Pause();
                    _current.RemainingSeconds = _remainingSeconds;
                    _current.PausedSeconds += 0;
                    _current.PausedAt = DateTimeOffset.Now;
                    _current.IsPaused = true;
                    _current.EndAt = null;
                    _timer.Stop();
                    SaveState();
                    UpdateDisplay();
                }
                catch { }
            });
        }
        else if (eventArgs.Mode == PowerModes.Resume)
        {
            Dispatcher.Invoke(async () =>
            {
                if (_current is not null && _remainingSeconds > 0)
                {
                    _needsRecoveryDecision = true;
                    await PromptRecoveryDecisionAsync();
                }
                await FlushSyncQueueAsync();
            });
        }
    }

    private INotionWorkspaceClient GetClient()
    {
        if (!_settings.HasReadyNotionWorkspace || _settings.NotionWorkspaceManifest is null)
            throw new InvalidOperationException("Connect Google and Notion to prepare this account's workspace.");
        var token = _tokenProtector.UnprotectToken(_settings.ProtectedToken);
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException(T("main.connecttoken"));
        Func<CancellationToken, Task<string>>? refreshToken =
            !string.IsNullOrWhiteSpace(_settings.ProtectedNotionRefreshToken)
                ? RefreshNotionAccessTokenAsync
                : null;
        return _client ??= _notionClientFactory.Create(token, _settings.NotionWorkspaceManifest, refreshToken);
    }

    private async Task EnsureWorkspaceReadyAsync(CancellationToken cancellationToken)
    {
        await _workspaceSetupLock.WaitAsync(cancellationToken);
        try
        {
            var settings = _settings;
            if (string.IsNullOrWhiteSpace(settings.ProtectedToken))
                throw new InvalidOperationException("Connect Google and Notion before setting up this workspace.");
            if (string.IsNullOrWhiteSpace(settings.GoogleSubject) || string.IsNullOrWhiteSpace(settings.NotionWorkspaceId))
                throw new InvalidOperationException("This saved Notion connection has no account or workspace identity. Reconnect Google and Notion in Settings.");
            if (_workspaceVerifiedThisRun && settings.HasReadyNotionWorkspace) return;

            var token = _tokenProtector.UnprotectToken(settings.ProtectedToken);
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException(T("main.connecttoken"));
            var manifest = settings.NotionWorkspaceManifest;
            if (manifest is null || !manifest.BelongsTo(settings.GoogleSubject, settings.NotionWorkspaceId))
            {
                // Rebuild for this account, but never silently drop the configured
                // destination scope: a stale or foreign manifest must not become a
                // workspace-root fallback. Access to the parent is verified
                // fail-closed before the first create.
                manifest = new NotionWorkspaceManifest
                {
                    GoogleSubject = settings.GoogleSubject,
                    WorkspaceId = settings.NotionWorkspaceId,
                    ProvisionParentPageId = settings.NotionWorkspaceManifest?.ProvisionParentPageId ?? ""
                };
            }

            await _workspaceProvisioner.ProvisionCoreAsync(token, manifest, checkpoint =>
            {
                var updatedSettings = _settings.Copy();
                updatedSettings.NotionWorkspaceManifest = checkpoint.Copy();
                _store.Save(updatedSettings);
                _settings = updatedSettings;
            }, cancellationToken);
            _workspaceVerifiedThisRun = _settings.HasReadyNotionWorkspace;
        }
        finally
        {
            _workspaceSetupLock.Release();
        }
    }

    private async Task SelectDateAsync(DateTime date)
    {
        _selectedDate = date.Date;
        UpdateSelectedDateLabel();
        await LoadAssignmentsAsync();
    }

    private void UpdateSelectedDateLabel()
    {
        var persian = new System.Globalization.PersianCalendar();
        var dayName = _selectedDate.Date == DateTime.Today ? T("main.today") : _selectedDate.Date == DateTime.Today.AddDays(-1) ? T("main.yesterday") : T("main.selectedday");
        var dateText = _settings.Language == "fa"
            ? ToPersianDigits($"{persian.GetYear(_selectedDate):0000}/{persian.GetMonth(_selectedDate):00}/{persian.GetDayOfMonth(_selectedDate):00}")
            : _selectedDate.ToString("ddd, MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
        SelectedDateLabel.Text = $"{dayName} · {dateText}";
    }

    private async Task NavigateToAsync(ShellRoute route)
    {
        _routeLoadCancellation?.Cancel();
        _navigator.Navigate(route);
        var isTimerRoute = route == ShellRoute.Timer;
        TimerPage.Visibility = isTimerRoute ? Visibility.Visible : Visibility.Collapsed;
        RoutePage.Visibility = isTimerRoute ? Visibility.Collapsed : Visibility.Visible;
        UpdateShellRouteContent();
        UpdateNavigationButtonStates();

        if (isTimerRoute && !_assignmentsLoaded && !string.IsNullOrWhiteSpace(_settings.ProtectedToken))
            await LoadAssignmentsAsync();
        else if (IsWorkspaceDataRoute(route))
            await LoadRouteDataAsync(route);
    }

    private void UpdateShellRouteContent()
    {
        if (_navigator.Current == ShellRoute.Timer) return;
        _workspacePageViewModel.ConfigureRoute(
            _navigator.Current,
            _settings.Language,
            !string.IsNullOrWhiteSpace(_settings.ProtectedToken),
            _settings.HasReadyNotionWorkspace,
            NotionClient.NormalizeDataMode(_settings.DataMode));
        RefreshHistorySyncState();
    }

    private void BindWorkspacePage()
    {
        RoutePage.DataContext = _workspacePageViewModel;
        BindText(RouteTitle, nameof(WorkspacePageViewModel.Title));
        BindText(RouteSubtitle, nameof(WorkspacePageViewModel.Subtitle));
        BindText(RouteStateTitle, nameof(WorkspacePageViewModel.StateTitle));
        BindText(RouteStateDescription, nameof(WorkspacePageViewModel.StateDescription));
        BindRouteStateIcon();
        BindText(RouteDataCaption, nameof(WorkspacePageViewModel.DataCaption));
        RouteActionButton.SetBinding(ContentControl.ContentProperty, new Binding(nameof(WorkspacePageViewModel.ActionText)));
        RouteActionButton.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(WorkspacePageViewModel.ActionText)));
        RouteItemsControl.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(WorkspacePageViewModel.Items)));

        BindButtonContent(HistoryFilterAll, nameof(WorkspacePageViewModel.FilterAllText));
        HistoryFilterAll.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(WorkspacePageViewModel.FilterAllText)));
        BindButtonContent(HistoryFilterCompleted, nameof(WorkspacePageViewModel.FilterCompletedText));
        HistoryFilterCompleted.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(WorkspacePageViewModel.FilterCompletedText)));
        BindButtonContent(HistoryFilterInterrupted, nameof(WorkspacePageViewModel.FilterInterruptedText));
        HistoryFilterInterrupted.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(WorkspacePageViewModel.FilterInterruptedText)));
        BindButtonContent(HistoryFilterVoided, nameof(WorkspacePageViewModel.FilterVoidedText));
        HistoryFilterVoided.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(WorkspacePageViewModel.FilterVoidedText)));
        BindText(RouteSyncCaption, nameof(WorkspacePageViewModel.SyncStateText));

        var visibilityConverter = new BooleanToVisibilityConverter();
        RouteItemsScroll.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(WorkspacePageViewModel.IsItemsVisible)) { Converter = visibilityConverter });
        RouteStatePanel.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(WorkspacePageViewModel.IsStateVisible)) { Converter = visibilityConverter });
        RouteFilterPanel.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(WorkspacePageViewModel.IsHistoryRoute)) { Converter = visibilityConverter });
        RouteSyncCaption.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(WorkspacePageViewModel.IsSyncStateVisible)) { Converter = visibilityConverter });
    }

    private void OnHistoryFilterClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not Button button) return;
        var filter = button.Name switch
        {
            nameof(HistoryFilterCompleted) => "Completed",
            nameof(HistoryFilterInterrupted) => "Interrupted",
            nameof(HistoryFilterVoided) => "Voided",
            _ => "All"
        };
        try { _workspacePageViewModel.SetStatusFilter(filter); }
        catch (ArgumentOutOfRangeException) { return; }
        HighlightActiveHistoryFilter(button);
    }

    private void HighlightActiveHistoryFilter(Button? active)
    {
        foreach (var button in new[] { HistoryFilterAll, HistoryFilterCompleted, HistoryFilterInterrupted, HistoryFilterVoided })
        {
            button.Background = ReferenceEquals(button, active)
                ? (System.Windows.Media.Brush)FindResource("Brush.Surface.NavigationHover")
                : System.Windows.Media.Brushes.Transparent;
        }
    }

    private void RefreshHistorySyncState()
    {
        if (_navigator.Current != ShellRoute.History) return;
        var pendingItems = _syncQueue.Pending();
        var reconciliation = pendingItems.Count(item => item.State == SyncQueueItemState.ReconciliationRequired);
        _workspacePageViewModel.ConfigureSyncState(pendingItems.Count - reconciliation, reconciliation);
    }

    private void BindText(TextBlock target, string propertyName) =>
        target.SetBinding(TextBlock.TextProperty, new Binding(propertyName));

    // RouteStateIcon is now vector geometry, not a glyph, so the route state
    // machine drives its Data directly instead of a TextBlock text binding.
    private void BindRouteStateIcon()
    {
        RouteStateIcon.SetBinding(System.Windows.Shapes.Path.DataProperty, new Binding(nameof(WorkspacePageViewModel.StateIcon)) { Converter = new RouteStateIconConverter() });
    }

    private void BindButtonContent(Button target, string propertyName) =>
        target.SetBinding(ContentControl.ContentProperty, new Binding(propertyName));

    private async Task LoadRouteDataAsync(ShellRoute route)
    {
        if (!IsWorkspaceDataRoute(route) || route != _navigator.Current) return;

        _routeLoadCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _routeLoadCancellation = cancellation;
        RouteActionButton.IsEnabled = false;

        try
        {
            if (string.IsNullOrWhiteSpace(_settings.ProtectedToken))
            {
                UpdateShellRouteContent();
                return;
            }

            await EnsureWorkspaceReadyAsync(cancellation.Token);
            var mode = NotionClient.NormalizeDataMode(_settings.DataMode);
            var client = GetClient();
            var page = route switch
            {
                ShellRoute.Today => WorkspacePageKind.Today,
                ShellRoute.Tasks => WorkspacePageKind.Tasks,
                ShellRoute.History => WorkspacePageKind.History,
                _ => throw new InvalidOperationException($"Unsupported workspace route: {route}.")
            };
            await _workspacePageViewModel.LoadAsync(page, client, _selectedDate, mode, _settings.Language, cancellation.Token);
            if (cancellation.IsCancellationRequested || route != _navigator.Current) return;

            _notionConnectionVerified = true;
            _notionConnectionFailed = false;
            RefreshConnectionBadge();
            if (_workspacePageViewModel.LoadedStatusText is { } loadedStatus)
                SetStatus(loadedStatus);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            if (route != _navigator.Current) return;
            _notionConnectionVerified = false;
            _notionConnectionFailed = !string.IsNullOrWhiteSpace(_settings.ProtectedToken);
            RefreshConnectionBadge();
            var requiresSettings = error is OAuthFlowException flowError && flowError.Code is
                "GOOGLE_SIGN_IN_REQUIRED" or "GOOGLE_REAUTH_REQUIRED" or "GOOGLE_ACCOUNT_CHANGED" or "NOTION_RECONNECT_REQUIRED";
            _workspacePageViewModel.ShowError(GetRouteErrorDescription(error), requiresSettings);
            ShowError(error);
        }
        finally
        {
            if (ReferenceEquals(_routeLoadCancellation, cancellation))
            {
                _routeLoadCancellation = null;
                RouteActionButton.IsEnabled = true;
            }
            cancellation.Dispose();
        }
    }

    private string GetRouteErrorDescription(Exception error) => error switch
    {
        OAuthFlowException { Code: "GOOGLE_SIGN_IN_REQUIRED" or "GOOGLE_REAUTH_REQUIRED" or "GOOGLE_ACCOUNT_CHANGED" } => T("main.oauthsignin"),
        OAuthFlowException { Code: "NOTION_RECONNECT_REQUIRED" } => T("main.oauthreconnect"),
        OAuthFlowException { Code: "REFRESH_PENDING" } => T("main.oauthrefreshpending"),
        OAuthApiException => T("main.oautherror"),
        _ => error.Message
    };

    private async Task OnRouteActionAsync()
    {
        if (_workspacePageViewModel.ActionOpensSettings || _navigator.Current is ShellRoute.Setup or ShellRoute.Settings)
        {
            await OpenSettingsAsync();
            return;
        }

        if (IsWorkspaceDataRoute(_navigator.Current))
            await LoadRouteDataAsync(_navigator.Current);
    }

    private static bool IsWorkspaceDataRoute(ShellRoute route) => ShellNavigator.IsWorkspaceDataRoute(route);

    private async void OnShellShortcutKeyDown(object sender, KeyEventArgs e)
    {
        var number = e.Key switch
        {
            >= Key.D1 and <= Key.D5 => e.Key - Key.D1 + 1,
            >= Key.NumPad1 and <= Key.NumPad5 => e.Key - Key.NumPad1 + 1,
            _ => 0
        };
        if (e.KeyboardDevice.Modifiers == ModifierKeys.Alt && number > 0
            && ShellNavigator.RouteForShortcut(number) is { } route)
        {
            e.Handled = true;
            await NavigateToAsync(route);
        }
        else if (e.KeyboardDevice.Modifiers == ModifierKeys.Control && e.Key == Key.OemComma)
        {
            e.Handled = true;
            await NavigateToAsync(ShellRoute.Settings);
        }
    }

    private void UpdateNavigationButtonStates()
    {
        SetNavigationButtonState(TodayNavButton, _navigator.Current == ShellRoute.Today, "shell.nav.today");
        SetNavigationButtonState(TasksNavButton, _navigator.Current == ShellRoute.Tasks, "shell.nav.tasks");
        SetNavigationButtonState(TimerNavButton, _navigator.Current == ShellRoute.Timer, "shell.nav.timer");
        SetNavigationButtonState(HistoryNavButton, _navigator.Current == ShellRoute.History, "shell.nav.history");
        SetNavigationButtonState(SetupNavButton, _navigator.Current == ShellRoute.Setup, "shell.nav.setup");
        SetNavigationButtonState(ShellSettingsButton, _navigator.Current == ShellRoute.Settings, "shell.nav.settings");
    }

    private void SetNavigationButtonState(Button button, bool selected, string localizationKey)
    {
        button.Background = selected
            ? ResourceBrush("Brush.Surface.NavigationSelected", Color.FromRgb(231, 237, 255))
            : Brushes.Transparent;
        button.Foreground = selected
            ? ResourceBrush("Brush.Text.NavigationSelected", Color.FromRgb(48, 78, 180))
            : ResourceBrush("Brush.Text.Navigation", Color.FromRgb(52, 68, 94));
        button.BorderBrush = selected
            ? ResourceBrush("Brush.Action.Primary", Color.FromRgb(66, 99, 235))
            : Brushes.Transparent;
        button.BorderThickness = new Thickness(selected ? 1 : 0);
        var accessibleName = T(localizationKey);
        if (selected) accessibleName = $"{accessibleName}, {T("shell.nav.selected")}";
        AutomationProperties.SetName(button, accessibleName);
    }

    private void ToggleSidebar()
    {
        _isSidebarCollapsed = !_isSidebarCollapsed;
        ApplySidebarLayout();
    }

    private void ApplySidebarLayout()
    {
        var isPersian = _settings.Language == "fa";
        var flowDirection = isPersian ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var sidebarWidth = new GridLength(_isSidebarCollapsed ? 76 : 228);
        ShellLayout.FlowDirection = FlowDirection.LeftToRight;
        ShellSidebar.FlowDirection = flowDirection;
        ShellContent.FlowDirection = flowDirection;
        ShellSidebarColumn.Width = isPersian ? new GridLength(1, GridUnitType.Star) : sidebarWidth;
        ShellContentColumn.Width = isPersian ? sidebarWidth : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(ShellSidebar, isPersian ? 1 : 0);
        Grid.SetColumn(ShellContent, isPersian ? 0 : 1);
        ShellSidebar.BorderThickness = isPersian ? new Thickness(1, 0, 0, 0) : new Thickness(0, 0, 1, 0);
        ShellSidebar.Padding = _isSidebarCollapsed ? new Thickness(10, 18, 10, 18) : new Thickness(16, 18, 16, 18);

        var labelVisibility = _isSidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        ShellLogo.Visibility = labelVisibility;
        ShellBrandCopy.Visibility = labelVisibility;
        TodayNavLabel.Visibility = labelVisibility;
        TasksNavLabel.Visibility = labelVisibility;
        TimerNavLabel.Visibility = labelVisibility;
        HistoryNavLabel.Visibility = labelVisibility;
        SetupNavLabel.Visibility = labelVisibility;
        ShellSettingsLabel.Visibility = labelVisibility;
        CompactTimerHeading.Visibility = labelVisibility;
        CompactTimerState.Visibility = labelVisibility;
        CompactTimerText.FontSize = _isSidebarCollapsed ? 15 : 22;
        CompactTimerCard.Padding = _isSidebarCollapsed ? new Thickness(4, 8, 4, 8) : new Thickness(12, 10, 12, 10);
        Grid.SetColumn(SidebarToggleButton, _isSidebarCollapsed ? 0 : 2);
        Grid.SetColumnSpan(SidebarToggleButton, _isSidebarCollapsed ? 3 : 1);
        SidebarToggleButton.HorizontalAlignment = _isSidebarCollapsed ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        SidebarToggleButton.Margin = _isSidebarCollapsed ? new Thickness(0) : new Thickness(5, 0, 0, 0);
        SidebarToggleButton.ToolTip = T(_isSidebarCollapsed ? "shell.sidebar.expand" : "shell.sidebar.collapse");
        AutomationProperties.SetName(SidebarToggleButton, T(_isSidebarCollapsed ? "shell.sidebar.expand" : "shell.sidebar.collapse"));
        if (SidebarToggleButton.Content is TextBlock toggleIcon)
            toggleIcon.Text = _isSidebarCollapsed ? (isPersian ? "‹" : "›") : (isPersian ? "›" : "‹");
        AutomationProperties.SetName(TodayNavButton, T("shell.nav.today"));
        AutomationProperties.SetName(TasksNavButton, T("shell.nav.tasks"));
        AutomationProperties.SetName(TimerNavButton, T("shell.nav.timer"));
        AutomationProperties.SetName(HistoryNavButton, T("shell.nav.history"));
        AutomationProperties.SetName(SetupNavButton, T("shell.nav.setup"));
        AutomationProperties.SetName(ShellSettingsButton, T("shell.nav.settings"));
    }

    private static string ToPersianDigits(string value)
    {
        const string western = "0123456789";
        const string persian = "۰۱۲۳۴۵۶۷۸۹";
        return string.Create(value.Length, value, (span, source) =>
        {
            for (var index = 0; index < source.Length; index++)
            {
                var digit = western.IndexOf(source[index]);
                span[index] = digit < 0 ? source[index] : persian[digit];
            }
        });
    }

    private async Task LoadAssignmentsAsync()
    {
        if (_isBusy) return;
        TaskPicker.ItemsSource = null;
        TaskPicker.SelectedIndex = -1;
        PomodoroCount.Text = T("main.pomocountempty");
        try
        {
            SetBusy(true, T("main.loading"));
            await EnsureWorkspaceReadyAsync(CancellationToken.None);
            var assignments = await GetClient().GetActiveAssignmentsAsync(_selectedDate, NotionClient.NormalizeDataMode(_settings.DataMode));
            _notionConnectionVerified = true;
            _notionConnectionFailed = false;
            _assignmentsLoaded = true;
            TaskPicker.ItemsSource = assignments;
            TaskPicker.SelectedIndex = assignments.Count > 0 ? 0 : -1;
            SaveAssignmentCacheSnapshot(assignments);
            RefreshConnectionBadge();
            StatusText.Text = assignments.Count == 0
                ? T("main.noassignments", SelectedDateLabel.Text, T(NotionClient.NormalizeDataMode(_settings.DataMode) == "Live" ? "main.mode.live" : "main.mode.test"))
                : T("main.assignmentsloaded", _settings.Language == "fa" ? ToPersianDigits(assignments.Count.ToString()) : assignments.Count, SelectedDateLabel.Text);
        }
        catch (Exception error)
        {
            _notionConnectionVerified = false;
            _notionConnectionFailed = !string.IsNullOrWhiteSpace(_settings.ProtectedToken);
            RefreshConnectionBadge();
            if (TryShowCachedAssignments())
            {
                SetStatus(T("main.cachedassignments"), isError: true);
            }
            else
            {
                ShowError(error);
            }
        }
        finally { SetBusy(false); }
    }

    private void SaveAssignmentCacheSnapshot(List<TaskAssignment> assignments)
    {
        if (_settings.NotionWorkspaceManifest is null) return;
        try
        {
            _assignmentCache.Save(new AssignmentCacheSnapshot
            {
                WorkspaceId = _settings.NotionWorkspaceId ?? "",
                GoogleSubject = _settings.GoogleSubject ?? "",
                DataMode = NotionClient.NormalizeDataMode(_settings.DataMode),
                CachedForDate = _selectedDate.Date,
                CachedAt = DateTimeOffset.Now,
                Assignments = assignments
            });
        }
        catch { }
    }

    private bool TryShowCachedAssignments()
    {
        try
        {
            var snapshot = _assignmentCache.Load(_settings.GoogleSubject ?? "", _settings.NotionWorkspaceId ?? "");
            if (snapshot is null || snapshot.Assignments.Count == 0) return false;
            if (snapshot.CachedForDate != _selectedDate.Date) return false;
            if (NotionClient.NormalizeDataMode(snapshot.DataMode) != NotionClient.NormalizeDataMode(_settings.DataMode)) return false;
            TaskPicker.ItemsSource = snapshot.Assignments;
            TaskPicker.SelectedIndex = snapshot.Assignments.Count > 0 ? 0 : -1;
            return true;
        }
        catch { return false; }
    }

    private async Task StartPeriodAsync(string type)
    {
        if (_current is not null || _isBusy) return;
        var selectedAssignment = TaskPicker.SelectedItem as TaskAssignment;
        var assignment = type == "Pomodoro Focus" ? selectedAssignment : null;
        if (type == "Pomodoro Focus" && assignment is null)
        {
            SetStatus(T("main.focusstart"), isError: true);
            return;
        }

        var minutes = type == "Pomodoro Focus" ? _settings.FocusMinutes : _settings.BreakMinutes;
        if (minutes is < 1 or > 240)
        {
            SetStatus(T("main.invalidduration"), isError: true);
            return;
        }

        SetBusy(true, T("main.creating"));
        var started = DateTimeOffset.Now;
        var dataMode = NotionClient.NormalizeDataMode(_settings.DataMode);
        var typeFa = type == "Pomodoro Focus" ? T("main.focus") : T("main.break");
        var name = type == "Pomodoro Focus" ? $"Focus · {assignment!.Name} · {started:yyyy-MM-dd HH:mm}" : $"Break · {started:yyyy-MM-dd HH:mm}";
        string? sessionId = null;
        string? assignmentStatusError = null;
        try
        {
            await EnsureWorkspaceReadyAsync(CancellationToken.None);
            var client = GetClient();
            if (assignment is not null && NotionClient.NormalizeDataMode(assignment.DataMode) != dataMode)
                throw new InvalidOperationException("The selected assignment Data Mode does not match the timer mode.");
            if (assignment is not null) await client.EnsureProjectAccessAsync(assignment.ProjectId);
            sessionId = await client.CreateSessionAsync(name, type, minutes, started, dataMode);
            var kind = type == "Pomodoro Focus" ? "Focus" : "Break";
            var allocationId = await client.CreateAllocationAsync($"{kind} · {started:yyyy-MM-dd HH:mm}", kind, minutes, sessionId, assignment, dataMode);
            if (assignment is not null && dataMode == "Live" && assignment.Status == "Not Started")
            {
                try { await client.UpdateAssignmentInProgressAsync(assignment); }
                catch (Exception error) { assignmentStatusError = error.Message; }
            }
            _current = new TimerState
            {
                Type = type,
                DataMode = dataMode,
                AssignmentId = assignment?.Id,
                AssignmentName = assignment?.Name,
                ProjectId = assignment?.ProjectId,
                TaskUrl = assignment?.TaskUrl,
                SessionId = sessionId,
                AllocationId = allocationId,
                Started = started,
                GoalMinutes = minutes,
                RemainingSeconds = minutes * 60,
                EndAt = DateTimeOffset.Now.AddMinutes(minutes)
            };
            _remainingSeconds = minutes * 60;
            _countdown.Start(_remainingSeconds);
            SaveState();
            _timer.Start();
            _notionConnectionVerified = true;
            _notionConnectionFailed = false;
            RefreshConnectionBadge();
            if (assignmentStatusError is null) SetStatus(T("main.periodstarted", typeFa));
            else SetStatus(T("main.periodstartedwarning", typeFa, assignmentStatusError), isError: true);
            UpdateDisplay();
        }
        catch (Exception error)
        {
            _timer.Stop();
            _countdown.Reset();
            _current = null;
            _remainingSeconds = 0;
            UpdateDisplay();
            _notionConnectionVerified = false;
            _notionConnectionFailed = !string.IsNullOrWhiteSpace(_settings.ProtectedToken);
            RefreshConnectionBadge();
            if (sessionId is not null)
            {
                try
                {
                    var orphan = new TimerState { SessionId = sessionId };
                    await GetClient().UpdateSessionAsync(orphan, voided: true, activeMinutes: 0, ended: DateTimeOffset.Now);
                }
                catch { }
            }
            ShowError(error);
        }
        finally { SetBusy(false); }
    }

    private async Task FinishPeriodAsync(bool voided, bool timerCompleted = false)
    {
        if (_current is null || _isBusy) return;
        if (timerCompleted && _settings.CompletionSoundEnabled) PlayCompletionSound();
        if (!_current.IsPaused) _remainingSeconds = _countdown.RemainingSeconds;
        var now = DateTimeOffset.Now;
        var activeSeconds = Math.Max(0, _current.GoalMinutes * 60 - _remainingSeconds);
        var activeMinutes = Math.Round(activeSeconds / 60d, 2);
        TaskAssignment? completedAssignment = null;
        try
        {
            SetBusy(true, T("main.finishing"));
            var state = _current;
            if (!voided && state.Type == "Pomodoro Focus" && activeMinutes + (1d / 60d) >= state.GoalMinutes)
                completedAssignment = TaskPicker.SelectedItem as TaskAssignment;
            var verified = await GetClient().FinishSessionAndVerifyAsync(state, voided, activeMinutes, now);
            _timer.Stop();
            _countdown.Reset();
            _current = null;
            _remainingSeconds = 0;
            SaveState();
            UpdateDisplay();
            if (voided)
            {
                SetStatus(T("main.skipped"));
            }
            else
            {
                SetCompletionStatus(state, verified);
            }
        }
        catch (Exception error)
        {
            if (_current is not null || error is not IOException)
            {
                _notionConnectionVerified = false;
                _notionConnectionFailed = !string.IsNullOrWhiteSpace(_settings.ProtectedToken);
                RefreshConnectionBadge();
            }
            if (_current is not null && _current.SessionId is { Length: > 0 } && !error.Message.Contains("select a task", StringComparison.OrdinalIgnoreCase))
            {
                var pendingActiveMinutes = Math.Round(Math.Max(0, _current.GoalMinutes * 60 - Math.Max(0, _remainingSeconds)) / 60d, 2);
                EnqueueReconciliationItem(SyncEntityType.SessionFinish, _current, pendingActiveMinutes, now);
            }
            if (_current is null) UpdateDisplay();
            ShowError(error);
        }
        finally { SetBusy(false); }

        if (completedAssignment is not null) await RefreshPomodoroCountAsync(forceRefresh: true);
    }

    private void PlayCompletionSound()
    {
        try
        {
            if (_completionSoundPlayer is not null) _completionSoundPlayer.Play();
            else SystemSounds.Asterisk.Play();
        }
        catch { SystemSounds.Asterisk.Play(); }
    }

    private async Task RefreshPomodoroCountAsync(bool forceRefresh = false)
    {
        _countCancellation?.Cancel();
        _countCancellation?.Dispose();
        _countCancellation = null;
        var requestId = ++_countRequestId;
        if (TaskPicker.SelectedItem is not TaskAssignment assignment)
        {
            PomodoroCount.Text = T("main.pomocountempty");
            return;
        }

        var cacheKey = $"{NotionClient.NormalizeDataMode(assignment.DataMode)}:{assignment.TaskId}";
        if (!forceRefresh && _pomodoroCounts.TryGetValue(cacheKey, out var cachedCount))
        {
            PomodoroCount.Text = T("main.pomocount", FormatCount(cachedCount));
            return;
        }

        PomodoroCount.Text = T("main.pomocountloading");
        var cancellation = new CancellationTokenSource();
        _countCancellation = cancellation;
        try
        {
            var count = await GetClient().GetCompletedFocusCountForTaskAsync(assignment.TaskId, assignment.Id, assignment.DataMode, cancellation.Token);
            if (requestId != _countRequestId || !ReferenceEquals(TaskPicker.SelectedItem, assignment)) return;
            _pomodoroCounts[cacheKey] = count;
            PomodoroCount.Text = T("main.pomocount", FormatCount(count));
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (requestId == _countRequestId)
            {
                _notionConnectionVerified = false;
                _notionConnectionFailed = !string.IsNullOrWhiteSpace(_settings.ProtectedToken);
                RefreshConnectionBadge();
                PomodoroCount.Text = T("main.pomocounterror");
            }
        }
        finally
        {
            if (ReferenceEquals(_countCancellation, cancellation)) _countCancellation = null;
            cancellation.Dispose();
        }
    }

    private object FormatCount(int count) => _settings.Language == "fa" ? ToPersianDigits(count.ToString()) : count;

    private void SetCompletionStatus(TimerState state, bool verified)
    {
        StatusText.Inlines.Clear();
        StatusText.Inlines.Add(new Run(T(verified ? "main.completedverified" : "main.completedpending")));
        if (state.Type != "Pomodoro Focus" || string.IsNullOrWhiteSpace(state.TaskUrl) || !Uri.TryCreate(state.TaskUrl, UriKind.Absolute, out var uri)) return;
        StatusText.Inlines.Add(new Run("  ·  "));
        var link = new Hyperlink(new Run(T("main.opentask"))) { NavigateUri = uri };
        link.RequestNavigate += OpenTaskLink;
        StatusText.Inlines.Add(link);
    }

    private void OpenTaskLink(object sender, RequestNavigateEventArgs eventArgs)
    {
        try
        {
            if (eventArgs.Uri.Scheme is "https" or "http")
                Process.Start(new ProcessStartInfo(eventArgs.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception error) { SetStatus(T("main.openfailed", error.Message), isError: true); }
        eventArgs.Handled = true;
    }

    private void TogglePause()
    {
        if (_current is null || _isBusy) return;
        var state = _current;
        var wasPaused = state.IsPaused;
        var pausedSecondsBeforeChange = state.PausedSeconds;
        if (_current.IsPaused)
        {
            if (_current.PausedAt is not null) _current.PausedSeconds += (DateTimeOffset.Now - _current.PausedAt.Value).TotalSeconds;
            _current.PausedAt = null;
            _current.IsPaused = false;
            _current.EndAt = DateTimeOffset.Now.AddSeconds(_remainingSeconds);
            _countdown.Start(_remainingSeconds);
            _timer.Start();
        }
        else
        {
            _remainingSeconds = _countdown.Pause();
            _current.RemainingSeconds = _remainingSeconds;
            _current.PausedAt = DateTimeOffset.Now;
            _current.IsPaused = true;
            _current.EndAt = null;
            _timer.Stop();
        }
        try
        {
            SaveState();
        }
        catch (IOException error)
        {
            if (wasPaused)
            {
                _remainingSeconds = _countdown.Pause();
                state.RemainingSeconds = _remainingSeconds;
                state.PausedSeconds = pausedSecondsBeforeChange;
                state.PausedAt = DateTimeOffset.Now;
                state.IsPaused = true;
                state.EndAt = null;
                _timer.Stop();
            }
            else if (_remainingSeconds > 0)
            {
                state.IsPaused = false;
                state.PausedAt = null;
                state.EndAt = DateTimeOffset.Now.AddSeconds(_remainingSeconds);
                _countdown.Start(_remainingSeconds);
                _timer.Start();
            }
            else
            {
                state.RemainingSeconds = 0;
                state.PausedAt = DateTimeOffset.Now;
                state.IsPaused = true;
                state.EndAt = null;
                _timer.Stop();
            }
            ShowError(error);
        }
        UpdateDisplay();
    }

    private async void OnTimerTick(object? sender, EventArgs eventArgs)
    {
        if (_current is null || _current.IsPaused || !_countdown.IsRunning) return;
        _remainingSeconds = _countdown.RemainingSeconds;
        _current.RemainingSeconds = _remainingSeconds;
        UpdateDisplay();
        if (_remainingSeconds == 0)
        {
            _timer.Stop();
            await FinishPeriodAsync(voided: false, timerCompleted: true);
        }
    }

    private void RestoreState()
    {
        _current = _store.LoadState();
        if (_current is null) return;
        if (_current.IsPaused)
        {
            _remainingSeconds = _current.RemainingSeconds;
            _needsRecoveryDecision = _remainingSeconds > 0;
            if (_remainingSeconds <= 0) StatusText.Text = T("main.expired");
        }
        else
        {
            _remainingSeconds = _current.EndAt is not null
                ? Math.Max(0, (int)Math.Ceiling((_current.EndAt.Value - DateTimeOffset.Now).TotalSeconds))
                : Math.Max(0, _current.RemainingSeconds);
            _current.RemainingSeconds = _remainingSeconds;
            _current.PausedAt = DateTimeOffset.Now;
            _current.IsPaused = true;
            _current.EndAt = null;
            _countdown.Reset();
            SaveState();
            if (_remainingSeconds > 0)
                _needsRecoveryDecision = true;
            else
            {
                if (_settings.CompletionSoundEnabled) PlayCompletionSound();
                StatusText.Text = T("main.expired");
            }
        }
        if (_remainingSeconds > 0) StatusText.Text = T("main.recovered");
    }

    private Task PromptRecoveryDecisionAsync()
    {
        if (!_needsRecoveryDecision || _current is null) return Task.CompletedTask;
        _needsRecoveryDecision = false;

        var decision = MessageBox.Show(
            this,
            T("main.recoveryconfirm"),
            T("main.recoveryconfirmtitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (decision == MessageBoxResult.Yes)
        {
            TogglePause();
            return Task.CompletedTask;
        }

        SyncSessionInterruptedAfterDecline();
        return Task.CompletedTask;
    }

    private void SyncSessionInterruptedAfterDecline()
    {
        var state = _current;
        if (state is null || string.IsNullOrWhiteSpace(state.SessionId) || state.SessionId.StartsWith("queued:", StringComparison.Ordinal)) return;
        var activeSeconds = Math.Max(0, state.GoalMinutes * 60 - Math.Max(0, _remainingSeconds));
        var activeMinutes = Math.Round(activeSeconds / 60d, 2);
        var ended = DateTimeOffset.Now;
        Dispatcher.Invoke(async () =>
        {
            try
            {
                if (!_settings.HasReadyNotionWorkspace) throw new InvalidOperationException("workspace-not-ready");
                await GetClient().MarkSessionInterruptedAsync(state, activeMinutes, ended, CancellationToken.None);
                SaveState();
                SetStatus(T("main.interruptedsynced"));
            }
            catch (Exception)
            {
                EnqueueReconciliationItem(SyncEntityType.AssignmentInterrupted, state, activeMinutes, ended);
                SetStatus(T("main.interruptedqueued"), isError: true);
            }
        });
    }

    private void EnqueueReconciliationItem(SyncEntityType entityType, TimerState state, double activeMinutes, DateTimeOffset ended)
    {
        try
        {
            _syncQueue.Enqueue(new SyncQueueItem
            {
                EntityType = entityType,
                WorkspaceId = _settings.NotionWorkspaceId ?? "",
                DataMode = NotionClient.NormalizeDataMode(state.DataMode),
                EntityId = state.SessionId,
                RelatedEntityId = state.AllocationId,
                Voided = false,
                ActiveMinutes = activeMinutes,
                OccurredAt = ended,
                CreatedAt = DateTimeOffset.Now
            });
        }
        catch { }
    }

    private async Task FlushSyncQueueAsync()
    {
        if (!_settings.HasReadyNotionWorkspace || _syncQueue.Count == 0) return;
        try
        {
            INotionWorkspaceClient client;
            try { client = GetClient(); }
            catch { return; }
            var report = await new FlushSyncQueueUseCase(new EncryptedSyncEvidenceLog(
                    _tokenProtector as IDataProtector
                        ?? throw new InvalidOperationException("The sync evidence log requires a data protector."),
                    AppDataLocations.DataRoot()))
                .ExecuteAsync(client, _syncQueue, _settings.NotionWorkspaceId ?? "", CancellationToken.None);
            if (report.Confirmed > 0) SetStatus(T("main.syncqueueflushed", report.Confirmed));
            RefreshHistorySyncState();
        }
        catch { }
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs eventArgs)
    {
        if (_allowCloseAfterConfirmation)
        {
            _allowCloseAfterConfirmation = false;
        }
        else if (_isBusy)
        {
            eventArgs.Cancel = true;
            SetStatus(T("main.closebusy"), isError: true);
            return;
        }
        else if (_current is not null && !_current.IsPaused)
        {
            eventArgs.Cancel = true;
            var confirmation = MessageBox.Show(
                this,
                T("main.closeconfirm"),
                T("main.closeconfirmtitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);
            if (confirmation != MessageBoxResult.Yes) return;

            if (_isBusy)
            {
                SetStatus(T("main.closebusy"), isError: true);
                return;
            }

            if (_current is null || _current.IsPaused)
            {
                CloseAfterConfirmation();
                return;
            }

            var state = _current;
            _remainingSeconds = _countdown.Pause();
            _timer.Stop();
            state.RemainingSeconds = _remainingSeconds;
            state.PausedAt = DateTimeOffset.Now;
            state.IsPaused = true;
            state.EndAt = null;
            try
            {
                SaveState();
            }
            catch (IOException error)
            {
                if (_remainingSeconds > 0)
                {
                    state.IsPaused = false;
                    state.PausedAt = null;
                    state.EndAt = DateTimeOffset.Now.AddSeconds(_remainingSeconds);
                    _countdown.Start(_remainingSeconds);
                    _timer.Start();
                }
                ShowError(error);
                UpdateDisplay();
                return;
            }

            CloseAfterConfirmation();
            return;
        }

        _countCancellation?.Cancel();
        _client?.Dispose();
        _oauthClient?.Dispose();
        _completionSoundPlayer?.Dispose();
        _completionSoundStream?.Dispose();
    }

    private void CloseAfterConfirmation()
    {
        _allowCloseAfterConfirmation = true;
        Close();
    }

    private async Task OpenSettingsAsync()
    {
        SettingsWindow dialog;
        try
        {
            dialog = new SettingsWindow(
                _settings,
                _tokenProtector,
                canManageConnection: _current is null,
                hasAppSession: _appSession is not null,
                oauthClient: ReloadOAuthClient(),
                ensureOAuthSession: EnsureOAuthSessionAsync,
                connectionVerified: _notionConnectionFailed
                    ? false
                    : _notionConnectionVerified ? true : null)
            { Owner = this };
        }
        catch (Exception error)
        {
            ShowError(error);
            return;
        }
        if (dialog.ShowDialog() != true) return;
        if (dialog.SignOutRequested)
        {
            _appSession = null;
            SetStatus(T("main.signedout"));
            return;
        }
        var previousSettings = _settings;
        var updatedSettings = dialog.Settings;
        updatedSettings.DataMode = NotionClient.NormalizeDataMode(updatedSettings.DataMode);
        var assignmentQuerySettingsChanged = updatedSettings.HasDifferentAssignmentQuerySettings(previousSettings);
        try
        {
            _store.Save(updatedSettings);
        }
        catch (IOException error)
        {
            if (dialog.RemoteRevokeConfirmed)
                SetStatus(T("main.revokesavedfailed"), isError: true);
            else
                ShowError(error);
            return;
        }
        _settings = updatedSettings;
        if (dialog.PendingConnection is { } pendingConnection)
            _appSession = pendingConnection.Session;
        else if (dialog.ForgetLocalRequested || dialog.RemoteRevokeConfirmed ||
                 (_appSession is not null && !string.Equals(_appSession.GoogleSubject, updatedSettings.GoogleSubject, StringComparison.Ordinal)))
            _appSession = null;
        if (assignmentQuerySettingsChanged)
        {
            _workspaceVerifiedThisRun = false;
            _notionConnectionVerified = false;
            _notionConnectionFailed = false;
        }
        _countCancellation?.Cancel();
        Localization.Apply(this, _settings.Language);
        BindWorkspacePage();
        ApplySidebarLayout();
        UpdateShellRouteContent();
        UpdateNavigationButtonStates();
        AutomationProperties.SetName(TaskPicker, T("main.tasklabel"));
        _client?.Dispose();
        _client = null;
        RefreshDurationSummary();
        RefreshConnectionBadge();
        var connectionAcknowledgementPending = false;
        if (dialog.PendingConnection is { } savedConnection)
        {
            try
            {
                await GetOAuthClient().AcknowledgeNotionConnectionAsync(
                    savedConnection.Session,
                    savedConnection.AttemptId,
                    savedConnection.Verifier,
                    CancellationToken.None);
            }
            catch
            {
                connectionAcknowledgementPending = true;
            }
        }
        if (_current is null) Clock.Text = $"{_settings.FocusMinutes:00}:00";
        UpdateSelectedDateLabel();
        SetStatus(T("main.settingssaved"));
        UpdateDisplay();
        if (assignmentQuerySettingsChanged)
        {
            _assignmentsLoaded = false;
            _pomodoroCounts.Clear();
            TaskPicker.ItemsSource = null;
            TaskPicker.SelectedIndex = -1;
            if (_navigator.Current == ShellRoute.Timer && !string.IsNullOrWhiteSpace(_settings.ProtectedToken))
                await LoadAssignmentsAsync();
            else if (IsWorkspaceDataRoute(_navigator.Current))
                await LoadRouteDataAsync(_navigator.Current);
            else if (string.IsNullOrWhiteSpace(_settings.ProtectedToken))
                SetStatus(T("main.connecthint"));
        }
        else if (IsWorkspaceDataRoute(_navigator.Current))
        {
            await LoadRouteDataAsync(_navigator.Current);
        }
        else
        {
            await RefreshPomodoroCountAsync(forceRefresh: true);
        }
        if (connectionAcknowledgementPending) SetStatus(T("main.oauthackpending"));
    }

    private OAuthDesktopClient GetOAuthClient() => _oauthClient ??= OAuthDesktopClient.LoadForCurrentUser();

    private OAuthDesktopClient ReloadOAuthClient()
    {
        _oauthClient?.Dispose();
        _oauthClient = OAuthDesktopClient.LoadForCurrentUser();
        return _oauthClient;
    }

    private Task<OAuthSession> EnsureOAuthSessionAsync(UserSettings settings) =>
        EnsureOAuthSessionAsync(settings, CancellationToken.None);

    private async Task<OAuthSession> EnsureOAuthSessionAsync(UserSettings settings, CancellationToken cancellationToken)
    {
        if (_appSession is { } activeSession &&
            activeSession.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1) &&
            string.Equals(activeSession.GoogleSubject, settings.GoogleSubject, StringComparison.Ordinal))
        {
            await AcknowledgePendingNotionRefreshesAsync(activeSession);
            return activeSession;
        }

        if (string.IsNullOrWhiteSpace(settings.ProtectedGoogleRefreshToken) || string.IsNullOrWhiteSpace(settings.GoogleSubject))
            throw new OAuthFlowException("GOOGLE_SIGN_IN_REQUIRED");

        var googleRefreshToken = _tokenProtector.UnprotectToken(settings.ProtectedGoogleRefreshToken);
        if (string.IsNullOrWhiteSpace(googleRefreshToken)) throw new OAuthFlowException("GOOGLE_SIGN_IN_REQUIRED");
        var session = await GetOAuthClient().CreateSessionFromGoogleRefreshTokenAsync(googleRefreshToken, cancellationToken);
        if (!string.Equals(session.GoogleSubject, settings.GoogleSubject, StringComparison.Ordinal))
            throw new OAuthFlowException("GOOGLE_ACCOUNT_CHANGED");

        _appSession = session;
        await AcknowledgePendingNotionRefreshesAsync(session);
        return session;
    }

    private async Task<string> RefreshNotionAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_settings.NotionReconnectRequired)
            throw new OAuthFlowException("NOTION_RECONNECT_REQUIRED");

        var protectedRefreshToken = _settings.ProtectedNotionRefreshToken;
        var protectedConnectionHandle = _settings.ProtectedConnectionHandle;
        if (string.IsNullOrWhiteSpace(protectedRefreshToken) || string.IsNullOrWhiteSpace(protectedConnectionHandle))
            throw new OAuthFlowException("NOTION_RECONNECT_REQUIRED");

        var session = await EnsureOAuthSessionAsync(_settings, cancellationToken);
        var requestId = _settings.PendingNotionRefreshRequestId;
        if (string.IsNullOrWhiteSpace(requestId))
        {
            requestId = Guid.NewGuid().ToString("D");
            var pendingSettings = _settings.Copy();
            pendingSettings.PendingNotionRefreshRequestId = requestId;
            _store.Save(pendingSettings);
            _settings = pendingSettings;
        }

        var accessToken = _tokenProtector.UnprotectToken(_settings.ProtectedToken);
        var refreshToken = _tokenProtector.UnprotectToken(protectedRefreshToken);
        var connectionHandle = _tokenProtector.UnprotectToken(protectedConnectionHandle);
        OAuthCredentials refreshed;
        try
        {
            refreshed = await GetOAuthClient().RefreshNotionTokenAsync(
                session,
                requestId,
                accessToken,
                refreshToken,
                connectionHandle,
                cancellationToken);
        }
        catch (OAuthApiException error) when (error.Code is "REFRESH_RESULT_UNCERTAIN" or "REFRESH_RESULT_EXPIRED" or "NOTION_UPSTREAM_ERROR" or "IDEMPOTENCY_CONFLICT")
        {
            var reconnectSettings = _settings.Copy();
            reconnectSettings.NotionReconnectRequired = true;
            _store.Save(reconnectSettings);
            _settings = reconnectSettings;
            RefreshConnectionBadge();
            throw new OAuthFlowException("NOTION_RECONNECT_REQUIRED");
        }

        var updatedSettings = _settings.Copy();
        updatedSettings.ProtectedToken = _tokenProtector.ProtectToken(refreshed.AccessToken);
        updatedSettings.ProtectedNotionRefreshToken = _tokenProtector.ProtectToken(refreshed.RefreshToken);
        updatedSettings.ProtectedConnectionHandle = _tokenProtector.ProtectToken(refreshed.ConnectionHandle);
        updatedSettings.NotionWorkspaceId = refreshed.WorkspaceId;
        updatedSettings.NotionWorkspaceName = refreshed.WorkspaceName;
        updatedSettings.NotionBotId = refreshed.BotId;
        updatedSettings.PendingNotionRefreshRequestId = null;
        if (!updatedSettings.PendingNotionRefreshAckIds.Contains(requestId, StringComparer.Ordinal))
            updatedSettings.PendingNotionRefreshAckIds.Add(requestId);
        updatedSettings.NotionReconnectRequired = false;
        _store.Save(updatedSettings);
        _settings = updatedSettings;

        try
        {
            await GetOAuthClient().AcknowledgeNotionRefreshAsync(session, requestId, cancellationToken);
            var acknowledgedSettings = _settings.Copy();
            acknowledgedSettings.PendingNotionRefreshAckIds.RemoveAll(id => string.Equals(id, requestId, StringComparison.Ordinal));
            _store.Save(acknowledgedSettings);
            _settings = acknowledgedSettings;
        }
        catch
        {
            SetStatus(T("main.oauthackpending"));
        }

        RefreshConnectionBadge();
        return refreshed.AccessToken;
    }

    private async Task AcknowledgePendingNotionRefreshesAsync(OAuthSession session)
    {
        if (_settings.PendingNotionRefreshAckIds.Count == 0) return;
        var acknowledged = new List<string>();
        foreach (var requestId in _settings.PendingNotionRefreshAckIds)
        {
            try
            {
                await GetOAuthClient().AcknowledgeNotionRefreshAsync(session, requestId, CancellationToken.None);
                acknowledged.Add(requestId);
            }
            catch
            {
                break;
            }
        }
        if (acknowledged.Count == 0) return;
        var updatedSettings = _settings.Copy();
        updatedSettings.PendingNotionRefreshAckIds.RemoveAll(id => acknowledged.Contains(id, StringComparer.Ordinal));
        _store.Save(updatedSettings);
        _settings = updatedSettings;
    }

    private void RefreshDurationSummary() => DurationSummary.Text = T("main.duration",
        _settings.Language == "fa" ? ToPersianDigits(_settings.FocusMinutes.ToString()) : _settings.FocusMinutes,
        _settings.Language == "fa" ? ToPersianDigits(_settings.BreakMinutes.ToString()) : _settings.BreakMinutes);

    private static SolidColorBrush ResourceBrush(string key, Color fallback) =>
        System.Windows.Application.Current?.TryFindResource(key) as SolidColorBrush ?? new SolidColorBrush(fallback);

    private void RefreshConnectionBadge()
    {
        var hasToken = !string.IsNullOrWhiteSpace(_settings.ProtectedToken);
        var (background, foreground, dot) = !hasToken
            ? ("Brush.Warning.Surface", "Brush.Warning.Text", "Brush.Status.Warning")
            : _notionConnectionVerified
                ? ("Brush.Success.Surface", "Brush.Success.Text", "Brush.Status.Success")
                : _notionConnectionFailed
                    ? ("Brush.Error.Surface", "Brush.Error.Text", "Brush.Status.Error")
                    : ("Brush.Warning.Surface", "Brush.Warning.Text", "Brush.Status.Warning");
        ConnectionBadge.Background = ResourceBrush(background, Color.FromRgb(255, 244, 219));
        ConnectionDot.Fill = ResourceBrush(dot, Color.FromRgb(217, 145, 24));
        ConnectionLabel.Foreground = ResourceBrush(foreground, Color.FromRgb(138, 90, 0));
        ConnectionLabel.Text = !hasToken
            ? T("main.needsconnection")
            : _notionConnectionVerified
                ? T("main.connected")
                : _notionConnectionFailed ? T("main.connectionfailed") : T("main.savedtoken");
        var saveHintKey = !hasToken
            ? "main.savedhint.connect"
            : _notionConnectionVerified
                ? "main.savedhint.connected"
                : _notionConnectionFailed ? "main.savedhint.failed" : "main.savedhint.unchecked";
        SaveModeHint.Text = saveHintKey == "main.savedhint.connected"
            ? T(saveHintKey, T(NotionClient.NormalizeDataMode(_settings.DataMode) == "Live" ? "main.mode.live" : "main.mode.test"))
            : T(saveHintKey);
    }

    private void SaveState() => _store.SaveState(_current);

    private void SetBusy(bool busy, string? status = null)
    {
        _isBusy = busy;
        LoadButton.IsEnabled = !busy && _current is null;
        SettingsButton.IsEnabled = !busy;
        StartFocus.IsEnabled = !busy && _current is null && TaskPicker.SelectedItem is TaskAssignment;
        StartFocus.ToolTip = !_isBusy && _current is null && TaskPicker.SelectedItem is not TaskAssignment
            ? T("main.focusstart")
            : null;
        StartBreak.IsEnabled = !busy && _current is null;
        PauseButton.IsEnabled = !busy && _current is not null;
        StopButton.IsEnabled = !busy && _current is not null;
        SkipButton.IsEnabled = !busy && _current is not null;
        TaskPicker.IsEnabled = !busy && _current is null;
        PreviousDayButton.IsEnabled = !busy && _current is null;
        NextDayButton.IsEnabled = !busy && _current is null;
        TodayButton.IsEnabled = !busy && _current is null;
        YesterdayButton.IsEnabled = !busy && _current is null;
        TodayNavButton.IsEnabled = !busy;
        TasksNavButton.IsEnabled = !busy;
        TimerNavButton.IsEnabled = !busy;
        HistoryNavButton.IsEnabled = !busy;
        SetupNavButton.IsEnabled = !busy;
        ShellSettingsButton.IsEnabled = !busy;
        SidebarToggleButton.IsEnabled = !busy;
        RouteActionButton.IsEnabled = !busy;
        if (status is not null) SetStatus(status);
    }

    private void UpdateDisplay()
    {
        if (_current is null)
        {
            Clock.Text = $"{_settings.FocusMinutes:00}:00";
            StateLabel.Text = T("main.ready");
            UpdateProgressArc(0);
            UpdateCompactTimerIndicator();
            if (IsInitialized) SetBusy(_isBusy);
            return;
        }
        Clock.Text = $"{_remainingSeconds / 60:00}:{_remainingSeconds % 60:00}";
        UpdateProgressArc(TimerMath.CalculateProgress(_current.GoalMinutes, _remainingSeconds));
        var kind = _current.Type == "Pomodoro Focus" ? T("main.focus") : T("main.break");
        StateLabel.Text = $"{kind} · {(_current.IsPaused ? T("main.pause") : _settings.Language == "fa" ? "در حال اجرا" : "Running")}";
        PauseButton.Content = _current.IsPaused ? T("main.resume") : T("main.pause");
        UpdateCompactTimerIndicator();
        SetBusy(_isBusy);
    }

    private void UpdateCompactTimerIndicator()
    {
        if (_current is null)
        {
            CompactTimerCard.Visibility = Visibility.Collapsed;
            return;
        }

        CompactTimerCard.Visibility = Visibility.Visible;
        var remaining = $"{_remainingSeconds / 60:00}:{_remainingSeconds % 60:00}";
        CompactTimerText.Text = _settings.Language == "fa" ? ToPersianDigits(remaining) : remaining;
        CompactTimerState.Text = T(_current.IsPaused ? "shell.compact.paused" : "shell.compact.running");
    }

    private void UpdateProgressArc(double progress)
    {
        if (progress <= 0)
        {
            ProgressArc.Data = Geometry.Empty;
            return;
        }

        const double center = 115;
        const double radius = 104;
        var angle = -90 + 360 * progress;
        var radians = angle * Math.PI / 180;
        var end = new Point(center + radius * Math.Cos(radians), center + radius * Math.Sin(radians));
        var figure = new PathFigure { StartPoint = new Point(center, center - radius), IsClosed = false };
        figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, progress > 0.5, SweepDirection.Clockwise, true));
        ProgressArc.Data = new PathGeometry([figure]);
    }

    private void SetStatus(string message, bool isError = false)
    {
        StatusText.Inlines.Clear();
        StatusText.Text = message;
        StatusText.Foreground = isError
            ? ResourceBrush("Brush.Status.Error", Color.FromRgb(181, 71, 71))
            : ResourceBrush("Brush.Text.Secondary", Color.FromRgb(113, 128, 150));
        StatusDot.Fill = isError
            ? ResourceBrush("Brush.Status.Error", Color.FromRgb(198, 78, 78))
            : ResourceBrush("Brush.Status.Success", Color.FromRgb(53, 168, 137));
    }

    private void ShowError(Exception error)
    {
        if (error is OAuthConfigurationException configurationError)
        {
            SetStatus(T("main.oauthconfigure", configurationError.ConfigurationPath), isError: true);
            return;
        }
        if (error is OAuthFlowException flowError)
        {
            var key = flowError.Code switch
            {
                "GOOGLE_SIGN_IN_REQUIRED" or "GOOGLE_REAUTH_REQUIRED" or "GOOGLE_ACCOUNT_CHANGED" => "main.oauthsignin",
                "NOTION_RECONNECT_REQUIRED" => "main.oauthreconnect",
                "REFRESH_PENDING" => "main.oauthrefreshpending",
                _ => "main.oautherror"
            };
            SetStatus(T(key), isError: true);
            return;
        }
        if (error is OAuthApiException)
        {
            SetStatus(T("main.oautherror"), isError: true);
            return;
        }
        SetStatus(_settings.Language == "fa" ? $"خطا: {error.Message}" : $"Error: {error.Message}", isError: true);
    }

    private string T(string key, params object[] args) => Localization.Get(_settings.Language, key, args);
}

/// <summary>
/// Maps the route state machine's icon key (formerly a text glyph) to vector
/// geometry. Unknown keys fall back to the neutral diamond so a new state can
/// never render an empty icon.
/// </summary>
public sealed class RouteStateIconConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
    {
        var key = value as string ?? "";
        return Geometry.Parse(key switch
        {
            "calendar" => "M 4,5 L 12,5 A 1.5,1.5 0 0 1 13.5,6.5 L 13.5,12.5 A 1.5,1.5 0 0 1 12,14 L 4,14 A 1.5,1.5 0 0 1 2.5,12.5 L 2.5,6.5 A 1.5,1.5 0 0 1 4,5 Z M 2.5,8 L 13.5,8 M 5.5,3 L 5.5,6 M 10.5,3 L 10.5,6 M 5.5,10.5 L 7.5,12.5 L 10.5,9.5",
            "list" => "M 3,4.5 L 13,4.5 M 3,8 L 10.5,8 M 3,11.5 L 13,11.5 M 11.2,10.2 L 12.4,11.5 L 14.4,9",
            "history" => "M 13.25,8 A 5.25,5.25 0 1 1 8,2.75 M 8,0.75 L 8,2.75 M 8,2.75 L 10,4.75 M 8,5.25 L 8,8 L 10.25,9.25",
            "diamond" => "M 8,1.75 L 14.25,8 L 8,14.25 L 1.75,8 Z M 8,5.5 L 10.5,8 L 8,10.5 L 5.5,8 Z",
            "gear" => "M 9.5,8 A 1.5,1.5 0 1 1 6.5,8 A 1.5,1.5 0 1 1 9.5,8 Z M 13.1,8 C 13.1,8.45 13.05,8.9 12.95,9.3 L 14.55,10.2 L 13.25,12.45 L 11.6,11.75 C 10.95,12.35 10.2,12.8 9.35,13.05 L 9.2,14.85 L 6.8,14.85 L 6.65,13.05 C 5.8,12.8 5.05,12.35 4.4,11.75 L 2.75,12.45 L 1.45,10.2 L 3.05,9.3 C 2.95,8.9 2.9,8.45 2.9,8 C 2.9,7.55 2.95,7.1 3.05,6.7 L 1.45,5.8 L 2.75,3.55 L 4.4,4.25 C 5.05,3.65 5.8,3.2 6.65,2.95 L 6.8,1.15 L 9.2,1.15 L 9.35,2.95 C 10.2,3.2 10.95,3.65 11.6,4.25 L 13.25,3.55 L 14.55,5.8 L 12.95,6.7 C 13.05,7.1 13.1,7.55 13.1,8 Z",
            _ => "M 8,1.75 L 14.25,8 L 8,14.25 L 1.75,8 Z"
        });
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
