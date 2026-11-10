using System.Diagnostics;
using System.IO;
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
    private readonly Dictionary<string, int> _pomodoroCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly MemoryStream? _completionSoundStream;
    private readonly SoundPlayer? _completionSoundPlayer;
    private UserSettings _settings;
    private TimerState? _current;
    private NotionClient? _client;
    private CancellationTokenSource? _countCancellation;
    private int _countRequestId;
    private bool _notionConnectionVerified;
    private bool _notionConnectionFailed;
    private DateTime _selectedDate = DateTime.Today;
    private int _remainingSeconds;
    private bool _isBusy;

    public MainWindow()
    {
        InitializeComponent();
        _settings = _store.Load();
        try
        {
            var sound = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/TimerComplete.wav"));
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
        AutomationProperties.SetName(TaskPicker, Localization.Get(_settings.Language, "main.tasklabel"));
        _timer.Tick += OnTimerTick;
        LoadButton.Click += async (_, _) => await LoadAssignmentsAsync();
        SettingsButton.Click += async (_, _) => await OpenSettingsAsync();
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
        TaskPicker.ItemsSource = null;
        TaskPicker.SelectedIndex = -1;
        PomodoroCount.Text = T("main.pomocountempty");
        try
        {
            SetBusy(true, T("main.loading"));
            var assignments = await GetClient().GetActiveAssignmentsAsync(_selectedDate, NotionClient.NormalizeDataMode(_settings.DataMode));
            _notionConnectionVerified = true;
            _notionConnectionFailed = false;
            TaskPicker.ItemsSource = assignments;
            TaskPicker.SelectedIndex = assignments.Count > 0 ? 0 : -1;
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
            ShowError(error);
        }
        finally { SetBusy(false); }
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
        if (timerCompleted) PlayCompletionSound();
        if (!_current.IsPaused && _current.EndAt is not null)
            _remainingSeconds = Math.Max(0, (int)Math.Ceiling((_current.EndAt.Value - DateTimeOffset.Now).TotalSeconds));
        var now = DateTimeOffset.Now;
        var elapsed = (now - _current.Started).TotalMinutes;
        var pausedSeconds = _current.PausedSeconds;
        if (_current.IsPaused && _current.PausedAt is not null) pausedSeconds += (now - _current.PausedAt.Value).TotalSeconds;
        var activeMinutes = Math.Round(Math.Max(0, elapsed - pausedSeconds / 60d), 2);
        TaskAssignment? completedAssignment = null;
        try
        {
            SetBusy(true, T("main.finishing"));
            var state = _current;
            if (!voided && state.Type == "Pomodoro Focus" && activeMinutes + (1d / 60d) >= state.GoalMinutes)
                completedAssignment = TaskPicker.SelectedItem as TaskAssignment;
            var verified = await GetClient().FinishSessionAndVerifyAsync(state, voided, activeMinutes, now);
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
                SetCompletionStatus(state, verified);
            }
        }
        catch (Exception error)
        {
            _notionConnectionVerified = false;
            _notionConnectionFailed = !string.IsNullOrWhiteSpace(_settings.ProtectedToken);
            RefreshConnectionBadge();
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
                SaveState();
                PlayCompletionSound();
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
        _countCancellation?.Cancel();
        _client?.Dispose();
        _completionSoundPlayer?.Dispose();
        _completionSoundStream?.Dispose();
    }

    private async Task OpenSettingsAsync()
    {
        var dialog = new SettingsWindow(_settings, canLogout: _current is null) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var previousSettings = _settings;
        _settings = dialog.Settings;
        _settings.DataMode = NotionClient.NormalizeDataMode(_settings.DataMode);
        var assignmentQuerySettingsChanged = _settings.HasDifferentAssignmentQuerySettings(previousSettings);
        if (assignmentQuerySettingsChanged)
        {
            _notionConnectionVerified = false;
            _notionConnectionFailed = false;
        }
        _store.Save(_settings);
        _countCancellation?.Cancel();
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
        if (assignmentQuerySettingsChanged)
        {
            _pomodoroCounts.Clear();
            TaskPicker.ItemsSource = null;
            TaskPicker.SelectedIndex = -1;
            if (!string.IsNullOrWhiteSpace(_settings.ProtectedToken)) await LoadAssignmentsAsync();
            else SetStatus(T("main.connecthint"));
        }
        else
        {
            await RefreshPomodoroCountAsync(forceRefresh: true);
        }
    }

    private void RefreshDurationSummary() => DurationSummary.Text = T("main.duration",
        _settings.Language == "fa" ? ToPersianDigits(_settings.FocusMinutes.ToString()) : _settings.FocusMinutes,
        _settings.Language == "fa" ? ToPersianDigits(_settings.BreakMinutes.ToString()) : _settings.BreakMinutes);

    private void RefreshConnectionBadge()
    {
        var hasToken = !string.IsNullOrWhiteSpace(_settings.ProtectedToken);
        var color = !hasToken
            ? (Background: Color.FromRgb(255, 244, 219), Foreground: Color.FromRgb(138, 90, 0), Dot: Color.FromRgb(217, 145, 24))
            : _notionConnectionVerified
                ? (Background: Color.FromRgb(231, 247, 241), Foreground: Color.FromRgb(38, 123, 100), Dot: Color.FromRgb(53, 168, 137))
                : _notionConnectionFailed
                    ? (Background: Color.FromRgb(252, 235, 237), Foreground: Color.FromRgb(164, 61, 69), Dot: Color.FromRgb(198, 78, 78))
                    : (Background: Color.FromRgb(255, 244, 219), Foreground: Color.FromRgb(138, 90, 0), Dot: Color.FromRgb(217, 145, 24));
        ConnectionBadge.Background = new SolidColorBrush(color.Background);
        ConnectionDot.Fill = new SolidColorBrush(color.Dot);
        ConnectionLabel.Foreground = new SolidColorBrush(color.Foreground);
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
            UpdateProgressArc(0);
            if (IsInitialized) SetBusy(_isBusy);
            return;
        }
        Clock.Text = $"{_remainingSeconds / 60:00}:{_remainingSeconds % 60:00}";
        UpdateProgressArc(TimerMath.CalculateProgress(_current.GoalMinutes, _remainingSeconds));
        var kind = _current.Type == "Pomodoro Focus" ? T("main.focus") : T("main.break");
        StateLabel.Text = $"{kind} · {(_current.IsPaused ? T("main.pause") : _settings.Language == "fa" ? "در حال اجرا" : "Running")}";
        PauseButton.Content = _current.IsPaused ? T("main.resume") : T("main.pause");
        SetBusy(_isBusy);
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
        StatusText.Foreground = isError ? new SolidColorBrush(Color.FromRgb(181, 71, 71)) : new SolidColorBrush(Color.FromRgb(113, 128, 150));
        StatusDot.Fill = isError ? new SolidColorBrush(Color.FromRgb(198, 78, 78)) : new SolidColorBrush(Color.FromRgb(53, 168, 137));
    }

    private void ShowError(Exception error)
    {
        SetStatus(_settings.Language == "fa" ? $"خطا: {error.Message}" : $"Error: {error.Message}", isError: true);
    }

    private string T(string key, params object[] args) => Localization.Get(_settings.Language, key, args);
}
