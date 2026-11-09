using System.Windows;
using System.Windows.Controls;

namespace NotionPomodoro;

public partial class SettingsWindow : Window
{
    private string? _protectedToken;
    private string _language = "en";

    public UserSettings Settings { get; private set; }
    public bool LogoutRequested { get; private set; }

    public SettingsWindow(UserSettings current, bool canLogout)
    {
        InitializeComponent();
        Settings = new UserSettings
        {
            FocusMinutes = current.FocusMinutes,
            BreakMinutes = current.BreakMinutes,
            Language = current.Language,
            ProtectedToken = current.ProtectedToken
        };
        _language = current.Language;
        _protectedToken = current.ProtectedToken;
        FocusBox.Text = current.FocusMinutes.ToString();
        BreakBox.Text = current.BreakMinutes.ToString();
        LanguagePicker.SelectedIndex = current.Language == "fa" ? 1 : 0;
        Localization.Apply(this, _language);
        RefreshConnectionStatus();
        LogoutButton.IsEnabled = canLogout && !string.IsNullOrWhiteSpace(_protectedToken);
        if (!canLogout) LogoutButton.ToolTip = Localization.Get(_language, "settings.logoutblocked");

        PasteTokenButton.Click += (_, _) => ImportTokenFromClipboard();
        LanguagePicker.SelectionChanged += (_, _) =>
        {
            if (LanguagePicker.SelectedItem is not ComboBoxItem item) return;
            _language = item.Tag?.ToString() == "fa" ? "fa" : "en";
            Localization.Apply(this, _language);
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

            _protectedToken = SettingsStore.ProtectToken(token);
            Clipboard.Clear();
            TokenBox.Clear();
            RefreshConnectionStatus(ready: true);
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

        if (!string.IsNullOrWhiteSpace(TokenBox.Password))
            _protectedToken = SettingsStore.ProtectToken(TokenBox.Password.Trim());

        Settings.FocusMinutes = focus;
        Settings.BreakMinutes = rest;
        Settings.Language = _language;
        Settings.ProtectedToken = _protectedToken;
        DialogResult = true;
    }

    private void RefreshConnectionStatus(bool ready = false) => ConnectionStatus.Text = Localization.Get(_language,
        ready ? "settings.tokenready" : string.IsNullOrWhiteSpace(_protectedToken) ? "settings.notconnected" : "settings.connected");

    private void Logout()
    {
        if (!LogoutButton.IsEnabled) return;
        Settings.ProtectedToken = null;
        _protectedToken = null;
        LogoutRequested = true;
        DialogResult = true;
    }
}
