using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Application.UseCases.Workspace;
using NotionPomodoro.Presentation.Navigation;
using NotionPomodoro.Presentation.ViewModels;
using Xunit;

namespace NotionPomodoro.Tests.UseCases;

public sealed class RecordingClient : INotionWorkspaceClient
{
    public List<(DateTime? SelectedDate, string DataMode)> AssignmentQueries { get; } = [];
    public List<(string DataMode, int Limit)> HistoryQueries { get; } = [];
    public List<TaskAssignment> AssignmentsToReturn { get; set; } = [];
    public List<SessionHistoryEntry> SessionsToReturn { get; set; } = [];

    public Task<List<TaskAssignment>> GetActiveAssignmentsAsync(DateTime? selectedDate, string dataMode = "Test", CancellationToken cancellationToken = default)
    {
        AssignmentQueries.Add((selectedDate, dataMode));
        return Task.FromResult(AssignmentsToReturn);
    }

    public Task<List<SessionHistoryEntry>> GetRecentSessionsAsync(string dataMode = "Test", int limit = 50, CancellationToken cancellationToken = default)
    {
        HistoryQueries.Add((dataMode, limit));
        return Task.FromResult(SessionsToReturn);
    }

    public Task<int> GetCompletedFocusCountForTaskAsync(string taskId, string currentAssignmentId, string dataMode = "Test", CancellationToken cancellationToken = default) => Task.FromResult(0);
    public Task EnsureProjectAccessAsync(string? projectId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<string> CreateSessionAsync(string name, string type, int goalMinutes, DateTimeOffset started, string dataMode = "Test", CancellationToken cancellationToken = default) => Task.FromResult("session");
    public Task<string> CreateAllocationAsync(string name, string kind, int minutes, string sessionId, TaskAssignment? assignment, string dataMode = "Test", CancellationToken cancellationToken = default) => Task.FromResult("allocation");
    public Task UpdateSessionAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateAllocationMinutesAsync(string allocationId, double minutes, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task MarkSessionInterruptedAsync(TimerState state, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<bool> FinishSessionAndVerifyAsync(TimerState state, bool voided, double activeMinutes, DateTimeOffset ended, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task UpdateAssignmentInProgressAsync(TaskAssignment assignment, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void Dispose() { }
}

public sealed class LoadWorkspacePageUseCaseTests
{
    private static readonly DateTime SelectedDate = new(2026, 11, 10);

    [Fact]
    public async Task TodayPage_ForwardsSelectedDateAndMode()
    {
        var client = new RecordingClient();
        await new LoadWorkspacePageUseCase().ExecuteAsync(client, WorkspacePageKind.Today, SelectedDate, "Live");
        Assert.Equal((SelectedDate, "Live"), client.AssignmentQueries.Single());
        Assert.Empty(client.HistoryQueries);
    }

    [Fact]
    public async Task TasksPage_RequestsAllActiveAssignments()
    {
        var client = new RecordingClient();
        await new LoadWorkspacePageUseCase().ExecuteAsync(client, WorkspacePageKind.Tasks, SelectedDate, "Test");
        Assert.Equal((null, "Test"), client.AssignmentQueries.Single());
    }

    [Fact]
    public async Task HistoryPage_RequestsLatest50Sessions()
    {
        var client = new RecordingClient();
        await new LoadWorkspacePageUseCase().ExecuteAsync(client, WorkspacePageKind.History, SelectedDate, "Live");
        Assert.Equal(("Live", 50), client.HistoryQueries.Single());
        Assert.Empty(client.AssignmentQueries);
    }

    [Fact]
    public async Task TodayPage_DoesNotRequestSessions()
    {
        var client = new RecordingClient();
        await new LoadWorkspacePageUseCase().ExecuteAsync(client, WorkspacePageKind.Today, SelectedDate, "Test");
        Assert.Empty(client.HistoryQueries);
    }

    [Fact]
    public async Task HistoryPage_ReturnsSessionsToCaller()
    {
        var client = new RecordingClient
        {
            SessionsToReturn = [new SessionHistoryEntry("s-1", "Focus", "Pomodoro Focus", "Completed", null, null, 25, 25)]
        };
        var page = await new LoadWorkspacePageUseCase().ExecuteAsync(client, WorkspacePageKind.History, SelectedDate, "Live");
        Assert.Single(page.Sessions);
        Assert.Empty(page.Assignments);
    }

    [Fact]
    public async Task UnknownPageKind_IsRejected()
    {
        var client = new RecordingClient();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            new LoadWorkspacePageUseCase().ExecuteAsync(client, (WorkspacePageKind)99, SelectedDate, "Test"));
    }

    [Fact]
    public async Task NullClient_IsRejected()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            new LoadWorkspacePageUseCase().ExecuteAsync(null!, WorkspacePageKind.Today, SelectedDate, "Test"));
    }
}

public sealed class WorkspacePageViewModelTests
{
    private static TaskAssignment Assignment(string mode = "Live") => new(
        "a-1", "t-1", "Task name", "Assignment name", "p-1", "Assignment name", "https://www.notion.so/t-1",
        new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.FromHours(3.5)), "Not Started", mode);

    private static async Task<WorkspacePageViewModel> LoadAsync(string language = "en", WorkspacePageKind kind = WorkspacePageKind.Today, RecordingClient? client = null)
    {
        client ??= new RecordingClient { AssignmentsToReturn = [Assignment()] };
        var viewModel = new WorkspacePageViewModel(new LoadWorkspacePageUseCase());
        viewModel.ConfigureRoute(ShellRoute.Today, language, hasSavedToken: true, hasReadyWorkspace: true, "Live");
        await viewModel.LoadAsync(kind, client, new DateTime(2026, 11, 10), "Live", language);
        return viewModel;
    }

    [Fact]
    public async Task Load_MapsAssignmentsIntoRouteItems()
    {
        var viewModel = await LoadAsync();
        var item = Assert.Single(viewModel.Items);
        Assert.Equal("Assignment name", item.Title);
        Assert.Contains("Not started", item.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_ShowsItemsAndClearsLoadingState()
    {
        var viewModel = await LoadAsync();
        Assert.True(viewModel.IsItemsVisible);
        Assert.False(viewModel.IsStateVisible);
        Assert.False(viewModel.IsLoading);
    }

    [Fact]
    public async Task Load_ReportsCountInLoadedStatus()
    {
        var viewModel = await LoadAsync();
        Assert.NotNull(viewModel.LoadedStatusText);
        Assert.Contains("1", viewModel.LoadedStatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_EmptyResult_ShowsEmptyState()
    {
        var viewModel = await LoadAsync(client: new RecordingClient());
        Assert.False(viewModel.IsItemsVisible);
        Assert.True(viewModel.IsStateVisible);
        Assert.Contains("No active", viewModel.StateTitle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_HistoryEmpty_ShowsHistoryEmptyState()
    {
        var viewModel = await LoadAsync(kind: WorkspacePageKind.History, client: new RecordingClient());
        Assert.Contains("No sessions", viewModel.StateTitle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_HistoryMapsSessionsWithLocalizedStatus()
    {
        var client = new RecordingClient
        {
            SessionsToReturn = [new SessionHistoryEntry("s-1", "Session", "Pomodoro Focus", "Completed", null, null, 25, 24.5)]
        };
        var viewModel = await LoadAsync(kind: WorkspacePageKind.History, client: client);
        var item = Assert.Single(viewModel.Items);
        Assert.Contains("Focus", item.Details, StringComparison.Ordinal);
        Assert.Contains("Completed", item.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_HistoryVoidedSession_LocalizesToInterrupted()
    {
        var client = new RecordingClient
        {
            SessionsToReturn = [new SessionHistoryEntry("s-1", "Session", "Pomodoro Break", "Voided", null, null, 5, 2)]
        };
        var viewModel = await LoadAsync(kind: WorkspacePageKind.History, client: client);
        var item = Assert.Single(viewModel.Items);
        Assert.Contains("Interrupted", item.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_PersianLocalizesStatus()
    {
        var viewModel = await LoadAsync(language: "fa");
        var item = Assert.Single(viewModel.Items);
        Assert.Equal(Localization.Get("fa", "shell.data.status.notstarted"), item.Status);
    }

    [Fact]
    public async Task Load_PersianUsesPersianDigitsInCount()
    {
        var viewModel = await LoadAsync(language: "fa");
        Assert.Contains("۱", viewModel.DataCaption, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_EnglishKeepsWesternDigits()
    {
        var viewModel = await LoadAsync(language: "en");
        Assert.Contains("1 item", viewModel.DataCaption, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_NamesSelectedDataModeInCaption()
    {
        var viewModel = await LoadAsync();
        Assert.Contains("Live", viewModel.DataCaption, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShowError_ClearsItemsAndShowsRefreshOrSettingsAction()
    {
        var viewModel = await LoadAsync();
        viewModel.ShowError("load failed", requiresSettings: false);
        Assert.Empty(viewModel.Items);
        Assert.False(viewModel.IsItemsVisible);
        Assert.Equal("load failed", viewModel.StateDescription);
        Assert.False(viewModel.ActionOpensSettings);
    }

    [Fact]
    public async Task ShowError_WithRequiresSettings_OffersSettingsAction()
    {
        var viewModel = await LoadAsync();
        viewModel.ShowError("reconnect required", requiresSettings: true);
        Assert.True(viewModel.ActionOpensSettings);
    }

    [Fact]
    public void ConfigureRoute_UnconnectedUser_IsDirectedToSettings()
    {
        var viewModel = new WorkspacePageViewModel(new LoadWorkspacePageUseCase());
        viewModel.ConfigureRoute(ShellRoute.Today, "en", hasSavedToken: false, hasReadyWorkspace: false, "Test");
        Assert.True(viewModel.ActionOpensSettings);
        Assert.Equal(Localization.Get("en", "shell.data.connect.title"), viewModel.StateTitle);
    }

    [Fact]
    public void ConfigureRoute_SavedTokenWithoutSetup_ExplainsPendingSetup()
    {
        var viewModel = new WorkspacePageViewModel(new LoadWorkspacePageUseCase());
        viewModel.ConfigureRoute(ShellRoute.Today, "en", hasSavedToken: true, hasReadyWorkspace: false, "Test");
        Assert.False(viewModel.ActionOpensSettings);
        Assert.Contains("workspace", viewModel.StateDescription, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConfigureRoute_ReadyWorkspace_OffersRefresh()
    {
        var viewModel = new WorkspacePageViewModel(new LoadWorkspacePageUseCase());
        viewModel.ConfigureRoute(ShellRoute.Today, "en", hasSavedToken: true, hasReadyWorkspace: true, "Live");
        Assert.False(viewModel.ActionOpensSettings);
        Assert.Equal("Refresh", viewModel.ActionText);
    }

    [Fact]
    public void ConfigureRoute_SetupRoute_OpensSettings()
    {
        var viewModel = new WorkspacePageViewModel(new LoadWorkspacePageUseCase());
        viewModel.ConfigureRoute(ShellRoute.Setup, "en", hasSavedToken: true, hasReadyWorkspace: true, "Live");
        Assert.True(viewModel.ActionOpensSettings);
        Assert.Equal(Localization.Get("en", "shell.page.setup.title"), viewModel.Title);
    }

    [Fact]
    public void ConfigureRoute_Persian_LocalizesTitles()
    {
        var viewModel = new WorkspacePageViewModel(new LoadWorkspacePageUseCase());
        viewModel.ConfigureRoute(ShellRoute.Tasks, "fa", hasSavedToken: true, hasReadyWorkspace: true, "Test");
        Assert.Equal(Localization.Get("fa", "shell.page.tasks.title"), viewModel.Title);
    }

    [Fact]
    public void ConfigureRoute_ResetItemsBetweenRoutes()
    {
        var viewModel = new WorkspacePageViewModel(new LoadWorkspacePageUseCase());
        viewModel.ConfigureRoute(ShellRoute.Today, "en", hasSavedToken: true, hasReadyWorkspace: true, "Live");
        Assert.Empty(viewModel.Items);
        Assert.Null(viewModel.LoadedStatusText);
    }
}

public sealed class UserSettingsModelTests
{
    [Fact]
    public void Defaults_AreTestModeAndEnglish()
    {
        var settings = new UserSettings();
        Assert.Equal("Test", settings.DataMode);
        Assert.Equal("en", settings.Language);
        Assert.Equal(25, settings.FocusMinutes);
        Assert.Equal(5, settings.BreakMinutes);
    }

    [Fact]
    public void AssignmentQueryChange_TokenChangeDetected()
    {
        var original = new UserSettings { ProtectedToken = "old", DataMode = "Live" };
        Assert.True(new UserSettings { ProtectedToken = "new", DataMode = "Live" }.HasDifferentAssignmentQuerySettings(original));
    }

    [Fact]
    public void AssignmentQueryChange_ModeChangeDetected()
    {
        var original = new UserSettings { ProtectedToken = "t", DataMode = "Live" };
        Assert.True(new UserSettings { ProtectedToken = "t", DataMode = "Test" }.HasDifferentAssignmentQuerySettings(original));
    }

    [Fact]
    public void AssignmentQueryChange_TimerMinutesDoNotMatter()
    {
        var original = new UserSettings { ProtectedToken = "t", DataMode = "Live", FocusMinutes = 25 };
        Assert.False(new UserSettings { ProtectedToken = "t", DataMode = "Live", FocusMinutes = 50 }.HasDifferentAssignmentQuerySettings(original));
    }

    [Fact]
    public void ReadyWorkspace_RequiresAccountAndWorkspaceBinding()
    {
        var manifest = new NotionWorkspaceManifest
        {
            GoogleSubject = "subject-a",
            WorkspaceId = "ws-a",
            CoreSchemaVersion = NotionWorkspaceManifest.CurrentCoreSchemaVersion,
            DatabaseIds = CoreIds("db"),
            DataSourceIds = CoreIds("source")
        };
        var settings = new UserSettings { GoogleSubject = "subject-a", NotionWorkspaceId = "ws-a", NotionWorkspaceManifest = manifest };
        Assert.True(settings.HasReadyNotionWorkspace);

        settings = new UserSettings { GoogleSubject = "subject-b", NotionWorkspaceId = "ws-a", NotionWorkspaceManifest = manifest };
        Assert.False(settings.HasReadyNotionWorkspace);

        settings = new UserSettings { GoogleSubject = "subject-a", NotionWorkspaceId = "ws-b", NotionWorkspaceManifest = manifest };
        Assert.False(settings.HasReadyNotionWorkspace);
    }

    [Fact]
    public void ReadyWorkspace_RequiresAllFiveDataSources()
    {
        var manifest = new NotionWorkspaceManifest
        {
            GoogleSubject = "s",
            WorkspaceId = "w",
            CoreSchemaVersion = NotionWorkspaceManifest.CurrentCoreSchemaVersion,
            DatabaseIds = CoreIds("db"),
            DataSourceIds = CoreIds("source")
        };
        manifest.DataSourceIds.Remove(NotionWorkspaceManifest.Projects);
        var settings = new UserSettings { GoogleSubject = "s", NotionWorkspaceId = "w", NotionWorkspaceManifest = manifest };
        Assert.False(settings.HasReadyNotionWorkspace);
    }

    [Fact]
    public void ReadyWorkspace_RejectsPendingDatabaseCheckpoint()
    {
        var manifest = new NotionWorkspaceManifest
        {
            GoogleSubject = "s",
            WorkspaceId = "w",
            CoreSchemaVersion = NotionWorkspaceManifest.CurrentCoreSchemaVersion,
            DatabaseIds = CoreIds("db"),
            DataSourceIds = CoreIds("source"),
            PendingDatabaseName = NotionWorkspaceManifest.Projects
        };
        var settings = new UserSettings { GoogleSubject = "s", NotionWorkspaceId = "w", NotionWorkspaceManifest = manifest };
        Assert.False(settings.HasReadyNotionWorkspace);
    }

    [Fact]
    public void Copy_IsIndependentOfOriginal()
    {
        var settings = new UserSettings
        {
            FocusMinutes = 30,
            PendingNotionRefreshAckIds = ["r1"],
            NotionWorkspaceManifest = new NotionWorkspaceManifest { GoogleSubject = "s", WorkspaceId = "w" }
        };
        var copy = settings.Copy();
        copy.FocusMinutes = 45;
        copy.PendingNotionRefreshAckIds.Add("r2");
        copy.NotionWorkspaceManifest!.GoogleSubject = "changed";
        Assert.Equal(30, settings.FocusMinutes);
        Assert.DoesNotContain("r2", settings.PendingNotionRefreshAckIds);
        Assert.Equal("s", settings.NotionWorkspaceManifest!.GoogleSubject);
    }

    [Fact]
    public void GetDataSourceId_RequiresReadyManifest()
    {
        var manifest = new NotionWorkspaceManifest();
        Assert.Throws<InvalidOperationException>(() => manifest.GetDataSourceId(NotionWorkspaceManifest.Sessions));
    }

    [Fact]
    public void GetDataSourceId_ReturnsIdForReadyManifest()
    {
        var manifest = new NotionWorkspaceManifest
        {
            GoogleSubject = "s",
            WorkspaceId = "w",
            CoreSchemaVersion = NotionWorkspaceManifest.CurrentCoreSchemaVersion,
            DatabaseIds = CoreIds("db"),
            DataSourceIds = CoreIds("source")
        };
        Assert.Equal("source-Sessions", manifest.GetDataSourceId(NotionWorkspaceManifest.Sessions));
    }

    [Fact]
    public void Copy_NullAckIdsIsNormalized()
    {
        var settings = new UserSettings { PendingNotionRefreshAckIds = null! };
        var copy = settings.Copy();
        Assert.NotNull(copy.PendingNotionRefreshAckIds);
        Assert.Empty(copy.PendingNotionRefreshAckIds);
    }

    private static Dictionary<string, string> CoreIds(string suffix) => new(StringComparer.Ordinal)
    {
        [NotionWorkspaceManifest.Projects] = $"{suffix}-Projects",
        [NotionWorkspaceManifest.Tasks] = $"{suffix}-Tasks",
        [NotionWorkspaceManifest.Assignments] = $"{suffix}-Assignments",
        [NotionWorkspaceManifest.Sessions] = $"{suffix}-Sessions",
        [NotionWorkspaceManifest.Allocations] = $"{suffix}-Allocations"
    };
}
