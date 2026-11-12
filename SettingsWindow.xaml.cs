using System.Windows;
using System.Windows.Controls;
using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro;

public partial class SettingsWindow : Window
{
    private string? _protectedToken;
    private string _language = "en";
    private bool _liveModeRequiresConfirmation;
    private bool _tokenReadyToSave;
    private readonly ITokenProtector _tokenProtector;

    public UserSettings Settings { get; private set; }
    public bool LogoutRequested { get; private set; }

    public SettingsWindow(UserSettings current, ITokenProtector tokenProtector, bool canLogout)
    {
        ArgumentNullException.ThrowIfNull(tokenProtector);
        _tokenProtector = tokenProtector;
        InitializeComponent();
        Settings = new UserSettings
        {
            FocusMinutes = current.FocusMinutes,
            BreakMinutes = current.BreakMinutes,
            DataMode = NotionClient.NormalizeDataMode(current.DataMode),
            Language = current.Language,
            ProtectedToken = current.ProtectedToken
        };
        _language = current.Language;
        _protectedToken = current.ProtectedToken;
        FocusBox.Text = current.FocusMinutes.ToString();
        BreakBox.Text = current.BreakMinutes.ToString();
        DataModePicker.SelectedIndex = Settings.DataMode == "Live" ? 1 : 0;
        DataModePicker.IsEnabled = canLogout;
        _liveModeRequiresConfirmation = Settings.DataMode != "Live";
        LanguagePicker.SelectedIndex = current.Language == "fa" ? 1 : 0;
        Localization.Apply(this, _language);
        RefreshDataModeOptions();
        RefreshConnectionStatus();
        LogoutButton.IsEnabled = canLogout && !string.IsNullOrWhiteSpace(_protectedToken);
        if (!canLogout) LogoutButton.ToolTip = Localization.Get(_language, "settings.logoutblocked");

        PasteTokenButton.Click += (_, _) => ImportTokenFromClipboard();
        TokenBox.PasswordChanged += (_, _) =>
        {
            _tokenReadyToSave = !string.IsNullOrWhiteSpace(TokenBox.Password);
            RefreshConnectionStatus();
        };
        LanguagePicker.SelectionChanged += (_, _) =>
        {
            if (LanguagePicker.SelectedItem is not ComboBoxItem item) return;
            _language = item.Tag?.ToString() == "fa" ? "fa" : "en";
            Localization.Apply(this, _language);
            RefreshDataModeOptions();
            RefreshConnectionStatus();
        };
        SaveButton.Click += (_, _) => SaveSettings();
        CancelButton.Click += (_, _) => DialogResult = false;
        LogoutButton.Click += (_, _) => Logout();
    }

    private void ImportTokenFromClipboard()
    {
        try
        {
            var token = Clipboard.GetText().Trim();
            if (string.IsNullOrWhiteSpace(token))
            {
                FormStatus.Text = Localization.Get(_language, "settings.noclipboard");
                return;
            }

            _protectedToken = _tokenProtector.ProtectToken(token);
            Clipboard.Clear();
            TokenBox.Clear();
            _tokenReadyToSave = true;
            RefreshConnectionStatus();
            FormStatus.Foreground = System.Windows.Media.Brushes.SeaGreen;
            FormStatus.Text = Localization.Get(_language, "settings.tokenimported");
        }
        catch
        {
            FormStatus.Text = Localization.Get(_language, "settings.tokenerror");
        }
    }

    private void SaveSettings()
    {
        if (!int.TryParse(FocusBox.Text, out var focus) || focus is < 1 or > 240)
        {
            FormStatus.Foreground = System.Windows.Media.Brushes.Firebrick;
            FormStatus.Text = Localization.Get(_language, "settings.invalidfocus");
            FocusBox.Focus();
            return;
        }

        if (!int.TryParse(BreakBox.Text, out var rest) || rest is < 1 or > 240)
        {
            FormStatus.Foreground = System.Windows.Media.Brushes.Firebrick;
            FormStatus.Text = Localization.Get(_language, "settings.invalidbreak");
            BreakBox.Focus();
            return;
        }

        var dataMode = (DataModePicker.SelectedItem as ComboBoxItem)?.Tag?.ToString() == "Live" ? "Live" : "Test";
        if (dataMode == "Live" && _liveModeRequiresConfirmation)
        {
            var result = MessageBox.Show(this,
                Localization.Get(_language, "settings.liveconfirm"),
                Localization.Get(_language, "settings.liveconfirmtitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);
            if (result != MessageBoxResult.Yes)
            {
                DataModePicker.SelectedIndex = 0;
                return;
            }
        }

        if (!string.IsNullOrWhiteSpace(TokenBox.Password))
            _protectedToken = _tokenProtector.ProtectToken(TokenBox.Password.Trim());

        Settings.FocusMinutes = focus;
        Settings.BreakMinutes = rest;
        Settings.DataMode = dataMode;
        Settings.Language = _language;
        Settings.ProtectedToken = _protectedToken;
        DialogResult = true;
    }

    private void RefreshConnectionStatus()
    {
        var hasSavedToken = !string.IsNullOrWhiteSpace(_protectedToken);
        var statusKey = _tokenReadyToSave ? "settings.tokenready" : hasSavedToken ? "settings.connected" : "settings.notconnected";
        var hintKey = _tokenReadyToSave ? "settings.tokenhint.ready" : hasSavedToken ? "settings.tokenhint.saved" : "settings.tokenhint.empty";
        ConnectionStatus.Text = Localization.Get(_language, statusKey);
        TokenHint.Text = Localization.Get(_language, hintKey);
    }

    private void RefreshDataModeOptions()
    {
        TestModeOption.Content = Localization.Get(_language, "settings.mode.test");
        LiveModeOption.Content = Localization.Get(_language, "settings.mode.live");
    }

    private void Logout()
    {
        if (!LogoutButton.IsEnabled) return;
        Settings.ProtectedToken = null;
        _protectedToken = null;
        LogoutRequested = true;
        DialogResult = true;
    }
}
