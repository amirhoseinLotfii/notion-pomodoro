using System.Windows;
using System.Windows.Controls;
using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Infrastructure.OAuth;

namespace NotionPomodoro;

public partial class SettingsWindow : Window
{
    private string? _protectedToken;
    private string _language = "en";
    private bool _liveModeRequiresConfirmation;
    private bool _tokenReadyToSave;
    private readonly ITokenProtector _tokenProtector;
    private readonly OAuthDesktopClient _oauthClient;
    private readonly Func<UserSettings, Task<OAuthSession>> _ensureOAuthSession;
    private readonly bool _canManageConnection;
    private readonly bool _hasAppSession;
    private CancellationTokenSource? _oauthCancellation;
    private bool _remoteOperationInProgress;
    private bool _allowCloseAfterRemoteOperation;

    public UserSettings Settings { get; private set; }
    public bool SignOutRequested { get; private set; }
    public bool ForgetLocalRequested { get; private set; }
    public bool RemoteRevokeConfirmed { get; private set; }
    public OAuthPendingConnection? PendingConnection { get; private set; }

    public SettingsWindow(
        UserSettings current,
        ITokenProtector tokenProtector,
        bool canManageConnection,
        bool hasAppSession,
        OAuthDesktopClient oauthClient,
        Func<UserSettings, Task<OAuthSession>> ensureOAuthSession)
    {
        ArgumentNullException.ThrowIfNull(tokenProtector);
        ArgumentNullException.ThrowIfNull(oauthClient);
        ArgumentNullException.ThrowIfNull(ensureOAuthSession);
        _tokenProtector = tokenProtector;
        _oauthClient = oauthClient;
        _ensureOAuthSession = ensureOAuthSession;
        _canManageConnection = canManageConnection;
        _hasAppSession = hasAppSession;
        InitializeComponent();
        Settings = current.Copy();
        _language = current.Language;
        _protectedToken = current.ProtectedToken;
        FocusBox.Text = current.FocusMinutes.ToString();
        BreakBox.Text = current.BreakMinutes.ToString();
        DataModePicker.SelectedIndex = Settings.DataMode == "Live" ? 1 : 0;
        DataModePicker.IsEnabled = canManageConnection;
        _liveModeRequiresConfirmation = Settings.DataMode != "Live";
        LanguagePicker.SelectedIndex = current.Language == "fa" ? 1 : 0;
        Localization.Apply(this, _language);
        RefreshDataModeOptions();
        RefreshConnectionStatus();
        LogoutButton.IsEnabled = hasAppSession;
        OAuthConnectButton.IsEnabled = canManageConnection;
        RevokeNotionButton.IsEnabled = canManageConnection && HasOAuthConnection(Settings);
        ForgetLocalButton.IsEnabled = canManageConnection && HasLocalConnection(Settings);
        TokenBox.IsEnabled = canManageConnection;
        PasteTokenButton.IsEnabled = canManageConnection;
        if (!canManageConnection)
        {
            OAuthConnectButton.ToolTip = Localization.Get(_language, "settings.logoutblocked");
            RevokeNotionButton.ToolTip = Localization.Get(_language, "settings.logoutblocked");
            ForgetLocalButton.ToolTip = Localization.Get(_language, "settings.logoutblocked");
        }

        PasteTokenButton.Click += (_, _) => ImportTokenFromClipboard();
        TokenBox.PasswordChanged += (_, _) =>
        {
            _tokenReadyToSave = !string.IsNullOrWhiteSpace(TokenBox.Password);
            RevokeNotionButton.IsEnabled = _canManageConnection && !_tokenReadyToSave && HasOAuthConnection(Settings);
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
        OAuthConnectButton.Click += async (_, _) => await ConnectWithOAuthAsync();
        RevokeNotionButton.Click += async (_, _) => await RevokeAndForgetAsync();
        ForgetLocalButton.Click += (_, _) => ForgetLocalConnection();
        SaveButton.Click += (_, _) => SaveSettings();
        CancelButton.Click += (_, _) =>
        {
            _oauthCancellation?.Cancel();
            DialogResult = false;
        };
        LogoutButton.Click += (_, _) => SignOut();
        Closing += (_, eventArgs) =>
        {
            if (_remoteOperationInProgress && !_allowCloseAfterRemoteOperation)
            {
                eventArgs.Cancel = true;
                return;
            }
            _oauthCancellation?.Cancel();
        };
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

            var protectedToken = _tokenProtector.ProtectToken(token);
            Clipboard.Clear();
            _protectedToken = protectedToken;
            ClearOAuthMetadata(Settings);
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

    private async Task ConnectWithOAuthAsync()
    {
        if (!_canManageConnection || OAuthConnectButton.IsEnabled is false) return;
        SetConnectionActionsEnabled(false);
        FormStatus.Text = "";
        _oauthCancellation = new CancellationTokenSource();
        try
        {
            var existingGoogleRefreshToken = _tokenProtector.UnprotectToken(Settings.ProtectedGoogleRefreshToken);
            var pending = await _oauthClient.ConnectNotionAsync(
                existingGoogleRefreshToken,
                Settings.GoogleSubject,
                _oauthCancellation.Token);

            var updated = Settings.Copy();
            updated.ProtectedToken = _tokenProtector.ProtectToken(pending.Credentials.AccessToken);
            updated.ProtectedGoogleRefreshToken = _tokenProtector.ProtectToken(pending.GoogleRefreshToken);
            updated.GoogleSubject = pending.Session.GoogleSubject;
            updated.ProtectedNotionRefreshToken = _tokenProtector.ProtectToken(pending.Credentials.RefreshToken);
            updated.ProtectedConnectionHandle = _tokenProtector.ProtectToken(pending.Credentials.ConnectionHandle);
            updated.NotionWorkspaceId = pending.Credentials.WorkspaceId;
            updated.NotionWorkspaceName = pending.Credentials.WorkspaceName;
            updated.NotionBotId = pending.Credentials.BotId;
            if (updated.NotionWorkspaceManifest is { } manifest &&
                !manifest.BelongsTo(updated.GoogleSubject, updated.NotionWorkspaceId))
                updated.NotionWorkspaceManifest = null;
            updated.PendingNotionRefreshRequestId = null;
            updated.PendingNotionRefreshAckIds.Clear();
            updated.NotionReconnectRequired = false;
            Settings = updated;
            _protectedToken = updated.ProtectedToken;
            PendingConnection = pending;
            TokenBox.Clear();
            TokenBox.IsEnabled = false;
            PasteTokenButton.IsEnabled = false;
            _tokenReadyToSave = false;
            FormStatus.Foreground = System.Windows.Media.Brushes.SeaGreen;
            FormStatus.Text = Localization.Get(_language, "settings.oauth.ready");
            RefreshConnectionStatus();
            RevokeNotionButton.IsEnabled = true;
            ForgetLocalButton.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
            FormStatus.Text = Localization.Get(_language, "settings.oauth.cancelled");
        }
        catch (OAuthConfigurationException error)
        {
            FormStatus.Text = Localization.Get(_language, "settings.oauth.configure", error.ConfigurationPath);
        }
        catch (OAuthApiException error)
        {
            FormStatus.Foreground = System.Windows.Media.Brushes.Firebrick;
            FormStatus.Text = FormatOAuthFailure($"HTTP {error.StatusCode} {error.Code}");
        }
        catch (OAuthFlowException error)
        {
            FormStatus.Foreground = System.Windows.Media.Brushes.Firebrick;
            FormStatus.Text = FormatOAuthFailure(error.Code);
        }
        catch (Exception error)
        {
            FormStatus.Foreground = System.Windows.Media.Brushes.Firebrick;
            FormStatus.Text = FormatOAuthFailure(error.GetType().Name.ToUpperInvariant());
        }
        finally
        {
            _oauthCancellation?.Dispose();
            _oauthCancellation = null;
            SetConnectionActionsEnabled(_canManageConnection);
        }
    }

    private string FormatOAuthFailure(string diagnostic)
    {
        var isSafe = !string.IsNullOrWhiteSpace(diagnostic) && diagnostic.Length <= 96;
        foreach (var character in diagnostic)
        {
            if (!(character is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or ' '))
            {
                isSafe = false;
                break;
            }
        }

        return $"{Localization.Get(_language, "settings.oauth.error")} [{(isSafe ? diagnostic : "UNCLASSIFIED")}]";
    }

    private async Task RevokeAndForgetAsync()
    {
        if (!_canManageConnection || !HasOAuthConnection(Settings)) return;
        var result = MessageBox.Show(this,
            Localization.Get(_language, "settings.oauth.revokeconfirm"),
            Localization.Get(_language, "settings.oauth.revokeconfirmtitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (result != MessageBoxResult.Yes) return;

        _remoteOperationInProgress = true;
        SetConnectionActionsEnabled(false);
        CancelButton.IsEnabled = false;
        FormStatus.Text = Localization.Get(_language, "settings.oauth.revoking");
        try
        {
            var session = await _ensureOAuthSession(Settings);
            var accessToken = _tokenProtector.UnprotectToken(Settings.ProtectedToken);
            var connectionHandle = _tokenProtector.UnprotectToken(Settings.ProtectedConnectionHandle);
            await _oauthClient.RevokeNotionTokenAsync(session, accessToken, connectionHandle, CancellationToken.None);
            ClearLocalConnection(Settings);
            RemoteRevokeConfirmed = true;
            FormStatus.Foreground = System.Windows.Media.Brushes.SeaGreen;
            FormStatus.Text = Localization.Get(_language, "settings.oauth.revokeok");
            _remoteOperationInProgress = false;
            _allowCloseAfterRemoteOperation = true;
            DialogResult = true;
        }
        catch
        {
            _remoteOperationInProgress = false;
            FormStatus.Foreground = System.Windows.Media.Brushes.Firebrick;
            FormStatus.Text = Localization.Get(_language, "settings.oauth.revokeerror");
            SetConnectionActionsEnabled(_canManageConnection);
        }
    }

    private void ForgetLocalConnection()
    {
        if (!_canManageConnection || !HasLocalConnection(Settings)) return;
        var result = MessageBox.Show(this,
            Localization.Get(_language, "settings.oauth.forgetconfirm"),
            Localization.Get(_language, "settings.oauth.forgetconfirmtitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (result != MessageBoxResult.Yes) return;

        ClearLocalConnection(Settings);
        _protectedToken = null;
        TokenBox.Clear();
        TokenBox.IsEnabled = true;
        PasteTokenButton.IsEnabled = true;
        ForgetLocalRequested = true;
        FormStatus.Foreground = System.Windows.Media.Brushes.SeaGreen;
        FormStatus.Text = Localization.Get(_language, "settings.oauth.forgetok");
        DialogResult = true;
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

        var enteringManualToken = !string.IsNullOrWhiteSpace(TokenBox.Password);
        if (enteringManualToken)
        {
            _protectedToken = _tokenProtector.ProtectToken(TokenBox.Password.Trim());
            ClearOAuthMetadata(Settings);
        }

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
        ConnectionStatus.Text = !_tokenReadyToSave && HasOAuthConnection(Settings)
            ? Localization.Get(_language, "settings.connected.oauth", Settings.NotionWorkspaceName ?? "Notion")
            : Localization.Get(_language, statusKey);
        TokenHint.Text = Localization.Get(_language, hintKey);
    }

    private void RefreshDataModeOptions()
    {
        TestModeOption.Content = Localization.Get(_language, "settings.mode.test");
        LiveModeOption.Content = Localization.Get(_language, "settings.mode.live");
    }

    private void SignOut()
    {
        if (!LogoutButton.IsEnabled) return;
        SignOutRequested = true;
        DialogResult = true;
    }

    private void SetConnectionActionsEnabled(bool enabled)
    {
        var canChange = enabled && PendingConnection is null;
        OAuthConnectButton.IsEnabled = canChange;
        RevokeNotionButton.IsEnabled = canChange && !_tokenReadyToSave && HasOAuthConnection(Settings);
        ForgetLocalButton.IsEnabled = canChange && HasLocalConnection(Settings);
        SaveButton.IsEnabled = enabled;
        CancelButton.IsEnabled = true;
        LogoutButton.IsEnabled = enabled && _hasAppSession && PendingConnection is null;
    }

    private static bool HasOAuthConnection(UserSettings settings) =>
        !string.IsNullOrWhiteSpace(settings.ProtectedGoogleRefreshToken) &&
        !string.IsNullOrWhiteSpace(settings.ProtectedNotionRefreshToken) &&
        !string.IsNullOrWhiteSpace(settings.ProtectedConnectionHandle) &&
        !string.IsNullOrWhiteSpace(settings.ProtectedToken);

    private static bool HasLocalConnection(UserSettings settings) =>
        !string.IsNullOrWhiteSpace(settings.ProtectedToken) ||
        !string.IsNullOrWhiteSpace(settings.ProtectedGoogleRefreshToken);

    private static void ClearOAuthMetadata(UserSettings settings)
    {
        settings.ProtectedGoogleRefreshToken = null;
        settings.GoogleSubject = null;
        settings.ProtectedNotionRefreshToken = null;
        settings.ProtectedConnectionHandle = null;
        settings.NotionWorkspaceId = null;
        settings.NotionWorkspaceName = null;
        settings.NotionBotId = null;
        settings.NotionWorkspaceManifest = null;
        settings.PendingNotionRefreshRequestId = null;
        settings.PendingNotionRefreshAckIds.Clear();
        settings.NotionReconnectRequired = false;
    }

    private static void ClearLocalConnection(UserSettings settings)
    {
        settings.ProtectedToken = null;
        ClearOAuthMetadata(settings);
    }
}
