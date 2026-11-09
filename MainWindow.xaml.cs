using System.Diagnostics;
using System.Media;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Navigation;
using System.Windows.Media;
using System.Windows.Threading;

namespace NotionPomodoro;

public partial class MainWindow : Window
{
    private readonly SettingsStore _store = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private UserSettings _settings;
    private TimerState? _current;
    private NotionClient? _client;
    private DateTime _selectedDate = DateTime.Today;
    private int _remainingSeconds;
    private bool _isBusy;

    public MainWindow()
    {
        InitializeComponent();
        _settings = _store.Load();
        Localization.Apply(this, _settings.Language);
        AutomationProperties.SetName(TaskPicker, Localization.Get(_settings.Language, "main.tasklabel"));
        _timer.Tick += OnTimerTick;
        LoadButton.Click += async (_, _) => await LoadAssignmentsAsync();
        SettingsButton.Click += (_, _) => OpenSettings();
        StartFocus.Click += async (_, _) => await StartPeriodAsync("Pomodoro Focus");
        StartBreak.Click += async (_, _) => await StartPeriodAsync("Pomodoro Break");
        PauseButton.Click += (_, _) => TogglePause();
        StopButton.Click += async (_, _) => await FinishPeriodAsync(voided: false);
        SkipButton.Click += async (_, _) => await FinishPeriodAsync(voided: true);
        PreviousDayButton.Click += async (_, _) => await SelectDateAsync(_selectedDate.AddDays(-1));
        NextDayButton.Click += async (_, _) => await SelectDateAsync(_selectedDate.AddDays(1));
        TodayButton.Click += async (_, _) => await SelectDateAsync(DateTime.Today);
        YesterdayButton.Click += async (_, _) => await SelectDateAsync(DateTime.Today.AddDays(-1));
        TaskPicker.SelectionChanged += (_, _) => UpdateDisplay();
        Loaded += async (_, _) =>
        {
            RefreshDurationSummary();
            RefreshConnectionBadge();
            UpdateSelectedDateLabel();
            if (!string.IsNullOrWhiteSpace(_settings.ProtectedToken)) await LoadAssignmentsAsync();
        };
        Closing += OnClosing;
        RestoreState();
        UpdateDisplay();
    }

    private NotionClient GetClient()
    {
        var token = SettingsStore.UnprotectToken(_settings.ProtectedToken);
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException(T("main.connecttoken"));
        return _client ??= new NotionClient(token);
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
        try
        {
            SetBusy(true, T("main.loading"));
            var assignments = await GetClient().GetActiveAssignmentsAsync(_selectedDate);
            TaskPicker.ItemsSource = assignments;
            TaskPicker.SelectedIndex = assignments.Count > 0 ? 0 : -1;
            ConnectionLabel.Text = T("main.connected");
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(53, 168, 137));
            StatusText.Text = assignments.Count == 0
                ? T("main.noassignments", SelectedDateLabel.Text)
                : T("main.assignmentsloaded", _settings.Language == "fa" ? ToPersianDigits(assignments.Count.ToString()) : assignments.Count, SelectedDateLabel.Text);
        }
        catch (Exception error) { ShowError(error); }
        finally { SetBusy(false); }
    }

    private async Task StartPeriodAsync(string type)
    {
        if (_current is not null || _isBusy) return;
        var assignment = TaskPicker.SelectedItem as TaskAssignment;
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
        var typeFa = type == "Pomodoro Focus" ? T("main.focus") : T("main.break");
        var name = type == "Pomodoro Focus" ? $"Focus · {assignment!.Name} · {started:yyyy-MM-dd HH:mm}" : $"Break · {started:yyyy-MM-dd HH:mm}";
        string? sessionId = null;
        try
        {
            var client = GetClient();
            sessionId = await client.CreateSessionAsync(name, type, minutes, started);
            var kind = type == "Pomodoro Focus" ? "Focus" : "Break";
            var allocationId = await client.CreateAllocationAsync($"{kind} · {started:yyyy-MM-dd HH:mm}", kind, minutes, sessionId, assignment);
            _current = new TimerState
            {
                Type = type,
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
            SaveState();
            _timer.Start();
            ConnectionLabel.Text = T("main.connected");
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(53, 168, 137));
            SetStatus(T("main.periodstarted", typeFa));
            UpdateDisplay();
        }
        catch (Exception error)
        {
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

    private async Task FinishPeriodAsync(bool voided)
    {
        if (_current is null || _isBusy) return;
        if (!_current.IsPaused && _current.EndAt is not null)
            _remainingSeconds = Math.Max(0, (int)Math.Ceiling((_current.EndAt.Value - DateTimeOffset.Now).TotalSeconds));
        var now = DateTimeOffset.Now;
        var elapsed = (now - _current.Started).TotalMinutes;
        var pausedSeconds = _current.PausedSeconds;
        if (_current.IsPaused && _current.PausedAt is not null) pausedSeconds += (now - _current.PausedAt.Value).TotalSeconds;
        var activeMinutes = Math.Round(Math.Max(0, elapsed - pausedSeconds / 60d), 2);
        try
        {
            SetBusy(true, T("main.finishing"));
            var state = _current;
            await GetClient().UpdateSessionAsync(state, voided, activeMinutes, now);
            await GetClient().UpdateAllocationMinutesAsync(state.AllocationId, activeMinutes);
            _timer.Stop();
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
                SetCompletionStatus(state);
                SystemSounds.Exclamation.Play();
            }
        }
        catch (Exception error) { ShowError(error); }
        finally { SetBusy(false); }
    }

    private void SetCompletionStatus(TimerState state)
    {
        StatusText.Inlines.Clear();
        StatusText.Inlines.Add(new Run(T("main.completed")));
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
        if (_current.IsPaused)
        {
            if (_current.PausedAt is not null) _current.PausedSeconds += (DateTimeOffset.Now - _current.PausedAt.Value).TotalSeconds;
            _current.PausedAt = null;
            _current.IsPaused = false;
            _current.EndAt = DateTimeOffset.Now.AddSeconds(_remainingSeconds);
            _timer.Start();
        }
        else
        {
            _remainingSeconds = Math.Max(0, (int)Math.Ceiling((_current.EndAt!.Value - DateTimeOffset.Now).TotalSeconds));
            _current.RemainingSeconds = _remainingSeconds;
            _current.PausedAt = DateTimeOffset.Now;
            _current.IsPaused = true;
            _current.EndAt = null;
            _timer.Stop();
        }
        SaveState();
        UpdateDisplay();
    }

    private async void OnTimerTick(object? sender, EventArgs eventArgs)
    {
        if (_current?.EndAt is null) return;
        _remainingSeconds = Math.Max(0, (int)Math.Ceiling((_current.EndAt.Value - DateTimeOffset.Now).TotalSeconds));
        _current.RemainingSeconds = _remainingSeconds;
        UpdateDisplay();
        if (_remainingSeconds == 0) await FinishPeriodAsync(voided: false);
    }

    private void RestoreState()
    {
        _current = _store.LoadState();
        if (_current is null) return;
        if (_current.IsPaused)
        {
            _remainingSeconds = _current.RemainingSeconds;
            StatusText.Text = T("main.recovered");
        }
        else if (_current.EndAt is not null)
        {
            _remainingSeconds = Math.Max(0, (int)Math.Ceiling((_current.EndAt.Value - DateTimeOffset.Now).TotalSeconds));
            if (_remainingSeconds > 0) _timer.Start();
            else
            {
                _current.IsPaused = true;
                _current.PausedAt = DateTimeOffset.Now;
                StatusText.Text = T("main.expired");
            }
        }
        else
        {
            _remainingSeconds = _current.RemainingSeconds;
            StatusText.Text = T("main.recovered");
        }
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs eventArgs)
    {
        if (_current is not null && !_current.IsPaused && _current.EndAt is not null)
        {
            _remainingSeconds = Math.Max(0, (int)Math.Ceiling((_current.EndAt.Value - DateTimeOffset.Now).TotalSeconds));
            _current.RemainingSeconds = _remainingSeconds;
            _current.PausedAt = DateTimeOffset.Now;
            _current.IsPaused = true;
            _current.EndAt = null;
            _timer.Stop();
            SaveState();
        }
        _client?.Dispose();
    }

    private void OpenSettings()
    {
        var dialog = new SettingsWindow(_settings, canLogout: _current is null) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _settings = dialog.Settings;
        _store.Save(_settings);
        Localization.Apply(this, _settings.Language);
        AutomationProperties.SetName(TaskPicker, T("main.tasklabel"));
        _client?.Dispose();
        _client = null;
        RefreshDurationSummary();
        RefreshConnectionBadge();
        if (dialog.LogoutRequested)
        {
            Close();
            return;
        }
        if (_current is null) Clock.Text = $"{_settings.FocusMinutes:00}:00";
        UpdateSelectedDateLabel();
        SetStatus(T("main.settingssaved"));
        UpdateDisplay();
    }

    private void RefreshDurationSummary() => DurationSummary.Text = T("main.duration",
        _settings.Language == "fa" ? ToPersianDigits(_settings.FocusMinutes.ToString()) : _settings.FocusMinutes,
        _settings.Language == "fa" ? ToPersianDigits(_settings.BreakMinutes.ToString()) : _settings.BreakMinutes);

    private void RefreshConnectionBadge()
    {
        var connected = !string.IsNullOrWhiteSpace(_settings.ProtectedToken);
        ConnectionLabel.Text = connected ? T("main.savedtoken") : T("main.needsconnection");
        StatusDot.Fill = connected ? new SolidColorBrush(Color.FromRgb(53, 168, 137)) : new SolidColorBrush(Color.FromRgb(217, 145, 24));
    }

    private void SaveState() => _store.SaveState(_current);

    private void SetBusy(bool busy, string? status = null)
    {
        _isBusy = busy;
        LoadButton.IsEnabled = !busy && _current is null;
        SettingsButton.IsEnabled = !busy;
        StartFocus.IsEnabled = !busy && _current is null && TaskPicker.SelectedItem is TaskAssignment;
        StartBreak.IsEnabled = !busy && _current is null;
        PauseButton.IsEnabled = !busy && _current is not null;
        StopButton.IsEnabled = !busy && _current is not null;
        SkipButton.IsEnabled = !busy && _current is not null;
        TaskPicker.IsEnabled = !busy && _current is null;
        PreviousDayButton.IsEnabled = !busy && _current is null;
        NextDayButton.IsEnabled = !busy && _current is null;
        TodayButton.IsEnabled = !busy && _current is null;
        YesterdayButton.IsEnabled = !busy && _current is null;
        if (status is not null) SetStatus(status);
    }

    private void UpdateDisplay()
    {
        if (_current is null)
        {
            Clock.Text = $"{_settings.FocusMinutes:00}:00";
            StateLabel.Text = T("main.ready");
            if (IsInitialized) SetBusy(_isBusy);
            return;
        }
        Clock.Text = $"{_remainingSeconds / 60:00}:{_remainingSeconds % 60:00}";
        var kind = _current.Type == "Pomodoro Focus" ? T("main.focus") : T("main.break");
        StateLabel.Text = $"{kind} · {(_current.IsPaused ? T("main.pause") : _settings.Language == "fa" ? "در حال اجرا" : "Running")}";
        PauseButton.Content = _current.IsPaused ? T("main.resume") : T("main.pause");
        SetBusy(_isBusy);
    }

    private void SetStatus(string message, bool isError = false)
    {
        StatusText.Inlines.Clear();
        StatusText.Text = message;
        StatusText.Foreground = isError ? new SolidColorBrush(Color.FromRgb(181, 71, 71)) : new SolidColorBrush(Color.FromRgb(113, 128, 150));
        StatusDot.Fill = isError ? new SolidColorBrush(Color.FromRgb(198, 78, 78)) : new SolidColorBrush(Color.FromRgb(53, 168, 137));
    }

    private void ShowError(Exception error)
    {
        SetStatus(_settings.Language == "fa" ? $"خطا: {error.Message}" : $"Error: {error.Message}", isError: true);
    }

    private string T(string key, params object[] args) => Localization.Get(_settings.Language, key, args);
}
