using System.Media;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace NotionPomodoro;

public partial class MainWindow : Window
{
    private readonly SettingsStore _store = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private UserSettings _settings;
    private TimerState? _current;
    private NotionClient? _client;
    private int _remainingSeconds;

    public MainWindow()
    {
        InitializeComponent();
        _settings = _store.Load();
        FocusBox.Text = _settings.FocusMinutes.ToString();
        BreakBox.Text = _settings.BreakMinutes.ToString();
        Clock.Text = $"{_settings.FocusMinutes:00}:00";
        _timer.Tick += OnTimerTick;
        LoadButton.Click += async (_, _) => await LoadAssignmentsAsync();
        SettingsButton.Click += (_, _) => OpenTokenSettings();
        LogoutButton.Click += (_, _) => Logout();
        StartFocus.Click += async (_, _) => await StartPeriodAsync("Pomodoro Focus");
        StartBreak.Click += async (_, _) => await StartPeriodAsync("Pomodoro Break");
        PauseButton.Click += (_, _) => TogglePause();
        StopButton.Click += async (_, _) => await FinishPeriodAsync(voided: false);
        SkipButton.Click += async (_, _) => await FinishPeriodAsync(voided: true);
        FocusBox.TextChanged += (_, _) => UpdateDisplay();
        Closing += OnClosing;
        RestoreState();
        UpdateDisplay();
    }

    private NotionClient GetClient()
    {
        var token = SettingsStore.UnprotectToken(_settings.ProtectedToken);
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("ابتدا توکن Internal Connection نوشن را از دکمهٔ تنظیم توکن وارد کنید.");
        return _client ??= new NotionClient(token);
    }

    private async Task LoadAssignmentsAsync()
    {
        try
        {
            SetBusy(true, "در حال بارگذاری واگذاری‌های باز...");
            var assignments = await GetClient().GetActiveAssignmentsAsync();
            TaskPicker.ItemsSource = assignments;
            if (assignments.Count > 0) TaskPicker.SelectedIndex = 0;
            StatusText.Text = assignments.Count == 0 ? "واگذاری فعالی پیدا نشد." : $"{assignments.Count} واگذاری بارگذاری شد. زیرتسک‌ها کنار نام تسک دیده می‌شوند.";
        }
        catch (Exception error) { ShowError(error); }
        finally { SetBusy(false); }
    }

    private async Task StartPeriodAsync(string type)
    {
        if (_current is not null) return;
        var assignment = TaskPicker.SelectedItem as TaskAssignment;
        if (type == "Pomodoro Focus" && assignment is null)
        {
            MessageBox.Show("برای شروع تمرکز ابتدا یک واگذاری تسک را بارگذاری و انتخاب کنید.", "تسک لازم است", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!int.TryParse(type == "Pomodoro Focus" ? FocusBox.Text : BreakBox.Text, out var minutes) || minutes is < 1 or > 240)
        {
            MessageBox.Show("مدت باید عددی بین ۱ تا ۲۴۰ دقیقه باشد.", "مدت نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        SaveSettings();
        SetBusy(true, "در حال ایجاد نشست آزمایشی در نوشن...");
        var started = DateTimeOffset.Now;
        var typeFa = type == "Pomodoro Focus" ? "تمرکز" : "استراحت";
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
                Type = type, AssignmentId = assignment?.Id, AssignmentName = assignment?.Name, ProjectId = assignment?.ProjectId,
                SessionId = sessionId, AllocationId = allocationId, Started = started, GoalMinutes = minutes,
                RemainingSeconds = minutes * 60, EndAt = DateTimeOffset.Now.AddMinutes(minutes)
            };
            _remainingSeconds = minutes * 60;
            SaveState();
            _timer.Start();
            StatusText.Text = $"{typeFa} شروع شد و در حالت Test در نوشن ثبت می‌شود.";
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
        if (_current is null) return;
        if (!_current.IsPaused && _current.EndAt is not null)
            _remainingSeconds = Math.Max(0, (int)Math.Ceiling((_current.EndAt.Value - DateTimeOffset.Now).TotalSeconds));
        var now = DateTimeOffset.Now;
        var elapsed = (now - _current.Started).TotalMinutes;
        var pausedSeconds = _current.PausedSeconds;
        if (_current.IsPaused && _current.PausedAt is not null) pausedSeconds += (now - _current.PausedAt.Value).TotalSeconds;
        var activeMinutes = Math.Round(Math.Max(0, elapsed - pausedSeconds / 60d), 2);
        try
        {
            SetBusy(true, "در حال ذخیرهٔ پایان نشست در نوشن...");
            var state = _current;
            await GetClient().UpdateSessionAsync(state, voided, activeMinutes, now);
            await GetClient().UpdateAllocationMinutesAsync(state.AllocationId, activeMinutes);
            _timer.Stop();
            _current = null;
            _remainingSeconds = 0;
            SaveState();
            StatusText.Text = voided ? "این بازه رد شد و نشست در نوشن Voided شد." : "نشست با زمان خالص سپری‌شده در نوشن ثبت شد.";
            UpdateDisplay();
            if (!voided)
            {
                SystemSounds.Exclamation.Play();
                MessageBox.Show("زمان این بازه تمام شد. نشست در حالت Test در نوشن ثبت شد.", "پومودورو", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception error) { ShowError(error); }
        finally { SetBusy(false); }
    }

    private void TogglePause()
    {
        if (_current is null) return;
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
        if (!_current.IsPaused && _current.EndAt is not null)
        {
            _remainingSeconds = Math.Max(0, (int)Math.Ceiling((_current.EndAt.Value - DateTimeOffset.Now).TotalSeconds));
            if (_remainingSeconds > 0) _timer.Start();
            else
            {
                _current.IsPaused = true;
                _current.PausedAt = DateTimeOffset.Now;
                StatusText.Text = "زمان‌سنج هنگام بسته‌بودن برنامه به پایان رسیده؛ برای ثبت یا ردکردن نشست اقدام کنید.";
            }
        }
        else _remainingSeconds = _current.RemainingSeconds;
        StatusText.Text = "نشست نیمه‌تمام از اجرای قبل بازیابی شد.";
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

    private void OpenTokenSettings()
    {
        var password = new PasswordBox { Password = SettingsStore.UnprotectToken(_settings.ProtectedToken), Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(8) };
        var message = new TextBlock { Text = "توکن Internal Connection را فقط اینجا یا از کلیپ‌بورد وارد کنید؛ روی همین حساب ویندوز رمزنگاری می‌شود.", TextWrapping = TextWrapping.Wrap };
        var save = new Button { Content = "ذخیره", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "انصراف", IsCancel = true, MinWidth = 90 };
        var paste = new Button { Content = "خواندن از کلیپ‌بورد", MinWidth = 150 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(save); buttons.Children.Add(paste); buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(message); panel.Children.Add(password); panel.Children.Add(buttons);
        var dialog = new Window { Title = "اتصال نوشن", Width = 430, Height = 190, Content = panel, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, FlowDirection = FlowDirection.RightToLeft };
        save.Click += (_, _) => { dialog.DialogResult = true; dialog.Close(); };
        paste.Click += (_, _) =>
        {
            try
            {
                var copiedToken = Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(copiedToken)) throw new InvalidOperationException("کلیپ‌بورد متن توکن ندارد.");
                password.Password = copiedToken.Trim();
                _settings.ProtectedToken = SettingsStore.ProtectToken(password.Password);
                SaveSettings();
                Clipboard.Clear();
                _client?.Dispose(); _client = null;
                dialog.DialogResult = true;
                dialog.Close();
                StatusText.Text = "توکن از کلیپ‌بورد رمزنگاری و ذخیره شد؛ متن کلیپ‌بورد پاک شد.";
            }
            catch (Exception error) { MessageBox.Show($"ذخیرهٔ امن توکن ناموفق بود: {error.Message}", "اتصال نوشن", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        if (dialog.ShowDialog() == true)
        {
            _settings.ProtectedToken = SettingsStore.ProtectToken(password.Password);
            SaveSettings();
            _client?.Dispose(); _client = null;
            StatusText.Text = "توکن به‌صورت رمزنگاری‌شده روی همین دستگاه ذخیره شد.";
        }
    }

    private void Logout()
    {
        if (_current is not null) return;
        var answer = MessageBox.Show(
            "توکن ذخیره‌شده از این برنامه پاک می‌شود و برنامه بسته خواهد شد. هیچ داده‌ای از نوشن حذف یا تغییر نمی‌کند. ادامه می‌دهی؟",
            "خروج از حساب نوشن", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        _settings.ProtectedToken = null;
        SaveSettings();
        _client?.Dispose();
        _client = null;
        Close();
    }

    private void SaveSettings()
    {
        if (int.TryParse(FocusBox.Text, out var focus) && focus is >= 1 and <= 240) _settings.FocusMinutes = focus;
        if (int.TryParse(BreakBox.Text, out var rest) && rest is >= 1 and <= 240) _settings.BreakMinutes = rest;
        _store.Save(_settings);
    }

    private void SaveState() => _store.SaveState(_current);

    private void SetBusy(bool busy, string? status = null)
    {
        LoadButton.IsEnabled = !busy && _current is null;
        SettingsButton.IsEnabled = !busy;
        LogoutButton.IsEnabled = !busy && _current is null;
        LogoutButton.Visibility = string.IsNullOrWhiteSpace(_settings.ProtectedToken) ? Visibility.Collapsed : Visibility.Visible;
        SettingsButton.Content = string.IsNullOrWhiteSpace(_settings.ProtectedToken) ? "اتصال نوشن" : "تغییر توکن";
        StartFocus.IsEnabled = !busy && _current is null;
        StartBreak.IsEnabled = !busy && _current is null;
        PauseButton.IsEnabled = !busy && _current is not null;
        StopButton.IsEnabled = !busy && _current is not null;
        SkipButton.IsEnabled = !busy && _current is not null;
        TaskPicker.IsEnabled = !busy && _current is null;
        FocusBox.IsEnabled = !busy && _current is null;
        BreakBox.IsEnabled = !busy && _current is null;
        if (status is not null) StatusText.Text = status;
    }

    private void UpdateDisplay()
    {
        if (_current is null)
        {
            if (int.TryParse(FocusBox.Text, out var minutes) && minutes is >= 1 and <= 240) Clock.Text = $"{minutes:00}:00";
            StateLabel.Text = "آماده";
            if (IsInitialized) SetBusy(false);
            return;
        }
        Clock.Text = $"{_remainingSeconds / 60:00}:{_remainingSeconds % 60:00}";
        var kind = _current.Type == "Pomodoro Focus" ? "تمرکز" : "استراحت";
        StateLabel.Text = $"{kind} · {(_current.IsPaused ? "مکث" : "در حال اجرا")}";
        PauseButton.Content = _current.IsPaused ? "ادامه" : "مکث";
        SetBusy(false);
    }

    private void ShowError(Exception error)
    {
        StatusText.Text = $"خطا: {error.Message}";
        if (error is HttpRequestException) MessageBox.Show(error.Message, "خطای اتصال به نوشن", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
