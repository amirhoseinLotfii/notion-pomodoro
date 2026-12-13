using System.ComponentModel;
using System.Globalization;
using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Application.UseCases.Workspace;
using NotionPomodoro.Presentation.Navigation;

namespace NotionPomodoro.Presentation.ViewModels;

public sealed class WorkspacePageViewModel : INotifyPropertyChanged
{
    private readonly LoadWorkspacePageUseCase _loadWorkspacePage;
    private string _language = "en";
    private string _title = "";
    private string _subtitle = "";
    private string _stateTitle = "";
    private string _stateDescription = "";
    private string _stateIcon = "";
    private string _dataCaption = "";
    private string _actionText = "";
    private IReadOnlyList<RouteListItem> _items = [];
    private bool _isLoading;
    private bool _isItemsVisible;
    private bool _actionOpensSettings;
    private string? _loadedStatusText;
    private int _loadRequestId;
    private string _statusFilter = "All";
    private IReadOnlyList<RouteListItem> _allItems = [];
    private WorkspacePageKind _loadedPage;
    private string _syncStateText = "";

    /// <summary>Status filters for the History page; "All" disables filtering.</summary>
    public static readonly IReadOnlyList<string> HistoryStatusFilters = ["All", "Completed", "Interrupted", "Voided"];

    public WorkspacePageViewModel(LoadWorkspacePageUseCase loadWorkspacePage)
    {
        ArgumentNullException.ThrowIfNull(loadWorkspacePage);
        _loadWorkspacePage = loadWorkspacePage;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title { get => _title; private set => SetProperty(ref _title, value); }
    public string Subtitle { get => _subtitle; private set => SetProperty(ref _subtitle, value); }
    public string StateTitle { get => _stateTitle; private set => SetProperty(ref _stateTitle, value); }
    public string StateDescription { get => _stateDescription; private set => SetProperty(ref _stateDescription, value); }
    public string StateIcon { get => _stateIcon; private set => SetProperty(ref _stateIcon, value); }
    public string DataCaption { get => _dataCaption; private set => SetProperty(ref _dataCaption, value); }
    public string ActionText { get => _actionText; private set => SetProperty(ref _actionText, value); }
    public IReadOnlyList<RouteListItem> Items { get => _items; private set => SetProperty(ref _items, value); }
    public bool IsLoading { get => _isLoading; private set => SetProperty(ref _isLoading, value); }
    public bool IsItemsVisible
    {
        get => _isItemsVisible;
        private set
        {
            if (!SetProperty(ref _isItemsVisible, value)) return;
            OnPropertyChanged(nameof(IsStateVisible));
        }
    }
    public bool IsStateVisible => !IsItemsVisible;
    public bool ActionOpensSettings { get => _actionOpensSettings; private set => SetProperty(ref _actionOpensSettings, value); }
    public string? LoadedStatusText { get => _loadedStatusText; private set => SetProperty(ref _loadedStatusText, value); }
    public string StatusFilter => _statusFilter;
    public bool IsHistoryRoute { get; private set; }
    public string SyncStateText { get => _syncStateText; private set { if (SetProperty(ref _syncStateText, value)) OnPropertyChanged(nameof(IsSyncStateVisible)); } }
    public bool IsSyncStateVisible => SyncStateText.Length > 0;
    public string FilterAllText { get; private set; } = "";
    public string FilterCompletedText { get; private set; } = "";
    public string FilterInterruptedText { get; private set; } = "";
    public string FilterVoidedText { get; private set; } = "";

    internal void ConfigureRoute(ShellRoute route, string? language, bool hasSavedToken, bool hasReadyWorkspace, string dataMode)
    {
        _loadRequestId++;
        _language = language == "fa" ? "fa" : "en";
        var content = route switch
        {
            ShellRoute.Today => ("shell.page.today.title", "shell.page.today.subtitle", "shell.page.today.state", "shell.page.today.description", "calendar"),
            ShellRoute.Tasks => ("shell.page.tasks.title", "shell.page.tasks.subtitle", "shell.page.tasks.state", "shell.page.tasks.description", "list"),
            ShellRoute.History => ("shell.page.history.title", "shell.page.history.subtitle", "shell.page.history.state", "shell.page.history.description", "history"),
            ShellRoute.Setup => ("shell.page.setup.title", "shell.page.setup.subtitle", "shell.page.setup.state", "shell.page.setup.description", "diamond"),
            _ => ("shell.page.settings.title", "shell.page.settings.subtitle", "shell.page.settings.state", "shell.page.settings.description", "gear")
        };

        Title = T(content.Item1);
        Subtitle = T(content.Item2);
        StateTitle = T(content.Item3);
        StateDescription = T(content.Item4);
        StateIcon = content.Item5;
        Items = [];
        IsItemsVisible = false;
        IsLoading = false;
        LoadedStatusText = null;
        IsHistoryRoute = route == ShellRoute.History;
        _allItems = [];
        _loadedPage = default;
        _statusFilter = "All";
        OnPropertyChanged(nameof(StatusFilter));
        SyncStateText = "";
        FilterAllText = T("shell.history.filter.all");
        FilterCompletedText = T("shell.history.filter.completed");
        FilterInterruptedText = T("shell.history.filter.interrupted");
        FilterVoidedText = T("shell.history.filter.voided");

        var isWorkspaceDataRoute = route is ShellRoute.Today or ShellRoute.Tasks or ShellRoute.History;
        ActionOpensSettings = route is ShellRoute.Setup or ShellRoute.Settings || !hasSavedToken;
        ActionText = T(isWorkspaceDataRoute && !ActionOpensSettings ? "shell.action.refresh" : "shell.action.settings");
        DataCaption = isWorkspaceDataRoute
            ? !hasSavedToken
                ? T("shell.data.connect.title")
                : !hasReadyWorkspace
                    ? T("shell.data.setup.pending.title")
                : T("shell.data.caption.count", "—", T(string.Equals(dataMode, "Live", StringComparison.OrdinalIgnoreCase) ? "shell.data.mode.live" : "shell.data.mode.test"))
            : "";

        if (isWorkspaceDataRoute && !hasSavedToken)
        {
            StateTitle = T("shell.data.connect.title");
            StateDescription = T("shell.data.connect.description");
        }
        else if (isWorkspaceDataRoute && !hasReadyWorkspace)
        {
            StateTitle = T("shell.data.setup.pending.title");
            StateDescription = T("shell.data.setup.pending.description");
        }
    }

    public async Task LoadAsync(
        WorkspacePageKind page,
        INotionWorkspaceClient client,
        DateTime selectedDate,
        string dataMode,
        string? language,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        _language = language == "fa" ? "fa" : "en";
        var requestId = ++_loadRequestId;
        Items = [];
        IsItemsVisible = false;
        IsLoading = true;
        LoadedStatusText = null;
        StateTitle = T("shell.data.loading.title");
        StateDescription = T("shell.data.loading.description");
        DataCaption = T("shell.data.caption.loading");
        ActionText = T("shell.action.refresh");
        ActionOpensSettings = false;

        try
        {
            var data = await _loadWorkspacePage.ExecuteAsync(client, page, selectedDate, dataMode, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (requestId != _loadRequestId) return;

            Items = page == WorkspacePageKind.History
                ? data.Sessions.Select(ToRouteSessionItem).ToList()
                : data.Assignments.Select(ToRouteAssignmentItem).ToList();
            _allItems = Items;
            _loadedPage = page;
            IsHistoryRoute = page == WorkspacePageKind.History;
            if (page == WorkspacePageKind.History) ApplyStatusFilter();

            var displayCount = FormatCount(Items.Count);
            DataCaption = T("shell.data.caption.count", displayCount, T(string.Equals(dataMode, "Live", StringComparison.OrdinalIgnoreCase) ? "shell.data.mode.live" : "shell.data.mode.test"));
            if (Items.Count == 0)
            {
                if (page == WorkspacePageKind.History && _statusFilter != "All" && data.Sessions.Count > 0)
                {
                    StateTitle = T("shell.data.filter.empty.title");
                    StateDescription = T("shell.data.filter.empty.description");
                }
                else
                {
                    var emptyKey = page switch
                    {
                        WorkspacePageKind.Today => "today",
                        WorkspacePageKind.Tasks => "tasks",
                        _ => "history"
                    };
                    StateTitle = T($"shell.data.empty.{emptyKey}.title");
                    StateDescription = T($"shell.data.empty.{emptyKey}.description");
                }
            }
            else
            {
                IsItemsVisible = true;
            }

            ActionText = T("shell.action.refresh");
            LoadedStatusText = T("shell.data.loaded", displayCount, T(page switch
            {
                WorkspacePageKind.Today => "shell.nav.today",
                WorkspacePageKind.Tasks => "shell.nav.tasks",
                _ => "shell.nav.history"
            }));
        }
        finally
        {
            if (requestId == _loadRequestId) IsLoading = false;
        }
    }

    public void ShowError(string description, bool requiresSettings)
    {
        _loadRequestId++;
        IsLoading = false;
        LoadedStatusText = null;
        Items = [];
        IsItemsVisible = false;
        StateTitle = T("shell.data.error.title");
        StateDescription = description;
        DataCaption = T("shell.data.error.title");
        ActionOpensSettings = requiresSettings;
        ActionText = T(requiresSettings ? "shell.action.settings" : "shell.action.refresh");
    }

    /// <summary>
    /// Reflects the local sync queue (ADR-005) in the History page so a
    /// partially synced or reconciling history is visible, not silent.
    /// </summary>
    public void ConfigureSyncState(int pending, int reconciliationRequired)
    {
        var parts = new List<string>();
        if (pending > 0) parts.Add(T("shell.data.sync.pending", FormatCount(pending)));
        if (reconciliationRequired > 0) parts.Add(T("shell.data.sync.reconciliation", FormatCount(reconciliationRequired)));
        SyncStateText = string.Join(" · ", parts);
    }

    /// <summary>Applies a History status filter; ignored outside the History page.</summary>
    public void SetStatusFilter(string statusFilter)
    {
        if (!HistoryStatusFilters.Contains(statusFilter, StringComparer.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(statusFilter), statusFilter, "Unknown history status filter.");
        _statusFilter = statusFilter;
        OnPropertyChanged(nameof(StatusFilter));
        ApplyStatusFilter();
    }

    private void ApplyStatusFilter()
    {
        if (_loadedPage != WorkspacePageKind.History) return;
        Items = _statusFilter == "All"
            ? _allItems
            : _allItems.Where(item => MatchesStatusFilter(item, _statusFilter)).ToList();
        IsItemsVisible = Items.Count > 0;
        if (Items.Count == 0 && _allItems.Count > 0)
        {
            StateTitle = T("shell.data.filter.empty.title");
            StateDescription = T("shell.data.filter.empty.description");
        }
    }

    private bool MatchesStatusFilter(RouteListItem item, string statusFilter) =>
        statusFilter == "Interrupted"
            ? item.RawStatus is "Voided" or "Interrupted"
            : string.Equals(item.RawStatus ?? item.Status, statusFilter, StringComparison.Ordinal);

    private RouteListItem ToRouteAssignmentItem(TaskAssignment assignment)
    {
        var status = LocalizeRouteStatus(assignment.Status);
        var date = assignment.PlannedStart ?? assignment.DueDate;
        return new(assignment.Display, $"{status} · {FormatRouteDate(date)}", status);
    }

    private RouteListItem ToRouteSessionItem(SessionHistoryEntry session)
    {
        var sessionType = session.Type switch
        {
            "Pomodoro Focus" => T("shell.data.session.focus"),
            "Pomodoro Break" => T("shell.data.session.break"),
            _ => session.Type
        };
        var details = $"{sessionType} · {FormatRouteDate(session.EndedAt ?? session.StartedAt)} · {T("shell.data.minutes.details", FormatMinutes(session.GoalMinutes), FormatMinutes(session.ActiveMinutes))}";
        var status = LocalizeRouteStatus(session.Status);
        return new(session.Name, details, status, session.Status);
    }

    private string LocalizeRouteStatus(string status) => status switch
    {
        "Not Started" => T("shell.data.status.notstarted"),
        "In Progress" => T("shell.data.status.inprogress"),
        "Done" => T("shell.data.status.done"),
        "Cancelled" => T("shell.data.status.cancelled"),
        "Completed" => T("shell.data.status.completed"),
        "Voided" => T("shell.data.status.voided"),
        "Interrupted" => T("shell.data.status.interrupted"),
        "Running" => T("shell.data.status.running"),
        _ => status
    };

    private string FormatMinutes(double? value)
    {
        if (value is null) return T("shell.data.minutes.unknown");
        return FormatDigits(value.Value.ToString("0.#", CultureInfo.InvariantCulture));
    }

    private string FormatRouteDate(DateTimeOffset? value)
    {
        if (value is null) return T("shell.data.date.unknown");
        var local = value.Value.LocalDateTime;
        if (_language != "fa") return local.ToString("ddd, MMM d, yyyy HH:mm", CultureInfo.InvariantCulture);
        var calendar = new PersianCalendar();
        return FormatDigits($"{calendar.GetYear(local):0000}/{calendar.GetMonth(local):00}/{calendar.GetDayOfMonth(local):00} {local:HH:mm}");
    }

    private string FormatCount(int count) => FormatDigits(count.ToString(CultureInfo.InvariantCulture));

    private string FormatDigits(string value)
    {
        if (_language != "fa") return value;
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

    private string T(string key, params object[] args) => Localization.Get(_language, key, args);

    private bool SetProperty<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged(string? propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed record RouteListItem(string Title, string Details, string Status, string? RawStatus = null);
