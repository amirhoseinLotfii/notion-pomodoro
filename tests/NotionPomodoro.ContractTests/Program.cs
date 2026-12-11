using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Infrastructure.Notion;
using NotionPomodoro;

await ContractTests.RunAsync();

internal static class ContractTests
{
    public static async Task RunAsync()
    {
        Check("new settings default to Test", new UserSettings().DataMode == "Test");
        TimerProgressHasBoundsAcrossOneHundredThousandCases();
        MonotonicCountdownHonorsFractionalElapsedTimeAndPause();
        AssignmentQuerySettingsDetectChanges();
        await WorkspaceManifestScopesNotionSourceIdsAsync();
        await WorkspaceProvisionerCreatesAccountScopedCoreAndIsIdempotentAsync();
        await WorkspaceProvisionerRecoversAmbiguousDatabaseCreationAsync();
        ConnectionStatusCopyIsExplicit();
        await SessionCreationWritesModeAndPlannedMinutesAsync();
        await AllocationCreationWritesProjectAndTaskRelationsAsync();
        await BreakAllocationDoesNotInheritTaskOrProjectAsync();
        await ProjectAccessIsCheckedBeforeSessionWritesAsync();
        await AssignmentModeMismatchCannotBeLinkedAsync();
        await AssignmentQueryFiltersByDataModeAsync();
        await AssignmentQueryFiltersBySelectedDateAsync();
        await AssignmentQueryIncludesUndatedAndSupportsAllActiveAsync();
        await AssignmentQueryUsesCursorsAndFiltersEveryPageAsync();
        await NotionClientRefreshesUnauthorizedRequestsOnceAsync();
        await ConcurrentUnauthorizedRequestsShareOneTokenRefreshAsync();
        await NotionClientWithoutRefreshDoesNotRetryUnauthorizedRequestsAsync();
        await SessionHistoryQueryReadsRecentSessionsAsync();
        await FinishReadbackMarksOnlyValidatedAllocationsAsync();
        await FinishReadbackLeavesInvalidAllocationPendingAsync();
        await StartingFocusUpdatesNotStartedAssignmentAsync();
        await WorkspacePageLoaderDelegatesPageQueriesAsync();
        await WorkspacePageViewModelOwnsRoutePresentationAsync();
        Console.WriteLine($"PASS: {_passed} contract checks");
    }

    private static int _passed;

    private static void TimerProgressHasBoundsAcrossOneHundredThousandCases()
    {
        const int caseCount = 100_000;
        var allCasesValid = true;
        for (var index = 0; index < caseCount; index++)
        {
            var goal = index % 2048 - 256;
            var remaining = index % 8 switch
            {
                0 => int.MinValue,
                1 => int.MaxValue,
                2 => -1,
                3 => 0,
                4 => goal > 0 ? goal * 60 - 1 : index,
                5 => goal > 0 ? goal * 60 : index,
                6 => goal > 0 ? goal * 60 + 1 : -index,
                _ => (int)(index * 104_729L % 500_000) - 250_000
            };

            var progress = TimerMath.CalculateProgress(goal, remaining);
            allCasesValid &= double.IsFinite(progress) && progress is >= 0 and <= 1;
            if (goal <= 0)
            {
                allCasesValid &= progress == 0;
                continue;
            }

            if (remaining <= 0) allCasesValid &= progress == 1;
            if (remaining >= goal * 60) allCasesValid &= progress == 0;
            var lessRemaining = remaining == int.MinValue ? remaining : remaining - 1;
            var moreRemaining = remaining == int.MaxValue ? remaining : remaining + 1;
            allCasesValid &= TimerMath.CalculateProgress(goal, lessRemaining) >= progress;
            allCasesValid &= TimerMath.CalculateProgress(goal, moreRemaining) <= progress;
        }

        Check("timer progress invariants hold across 100,000 deterministic inputs", allCasesValid);
    }

    private static void MonotonicCountdownHonorsFractionalElapsedTimeAndPause()
    {
        var countdownType = typeof(TimerMath).Assembly.GetType("NotionPomodoro.Domain.Timer.MonotonicCountdown");
        Check("monotonic countdown type is present", countdownType is not null);
        if (countdownType is null) return;

        var time = new ManualTimeProvider();
        var countdown = Activator.CreateInstance(countdownType, time)
            ?? throw new InvalidOperationException("Could not create the monotonic countdown.");
        var start = countdownType.GetMethod("Start")!;
        var pause = countdownType.GetMethod("Pause")!;
        var reset = countdownType.GetMethod("Reset")!;
        var isRunning = countdownType.GetProperty("IsRunning")!;
        var remaining = countdownType.GetProperty("RemainingSeconds")!;

        start.Invoke(countdown, [-1]);
        Check("negative countdown duration clamps to zero and stays stopped",
            !(bool)isRunning.GetValue(countdown)! && (int)remaining.GetValue(countdown)! == 0);

        start.Invoke(countdown, [5]);
        time.Advance(TimeSpan.FromMilliseconds(999));
        Check("countdown does not drop before a whole elapsed second", (int)remaining.GetValue(countdown)! == 5);
        time.Advance(TimeSpan.FromMilliseconds(1));
        time.SetUtcNow(DateTimeOffset.UnixEpoch.AddYears(-10));
        time.Advance(TimeSpan.FromSeconds(2.5));
        Check("countdown uses monotonic time despite wall clock changes", (int)remaining.GetValue(countdown)! == 2);

        var pausedAt = (int)pause.Invoke(countdown, null)!;
        time.Advance(TimeSpan.FromHours(2));
        Check("paused countdown remains stable while time advances", pausedAt == 2 && (int)remaining.GetValue(countdown)! == 2 && !(bool)isRunning.GetValue(countdown)!);

        start.Invoke(countdown, [2]);
        time.Advance(TimeSpan.FromSeconds(2));
        Check("resumed countdown reaches zero at its deadline", (int)remaining.GetValue(countdown)! == 0);
        reset.Invoke(countdown, null);
        Check("reset clears remaining time and running state", (int)remaining.GetValue(countdown)! == 0 && !(bool)isRunning.GetValue(countdown)!);
    }

    private static async Task WorkspaceManifestScopesNotionSourceIdsAsync()
    {
        var assembly = typeof(NotionClient).Assembly;
        var manifestType = assembly.GetType("NotionPomodoro.NotionWorkspaceManifest");
        Check("Notion workspace manifest is defined", manifestType is not null);
        if (manifestType is null) return;

        var manifest = Activator.CreateInstance(manifestType)
            ?? throw new InvalidOperationException("Could not create Notion workspace manifest.");
        manifestType.GetProperty("GoogleSubject")!.SetValue(manifest, "google-subject-a");
        manifestType.GetProperty("WorkspaceId")!.SetValue(manifest, "notion-workspace-a");
        manifestType.GetProperty("DataSourceIds")!.SetValue(manifest, new Dictionary<string, string>
        {
            ["Assignments"] = "assignments-a",
            ["Tasks"] = "tasks-a",
            ["Sessions"] = "sessions-a",
            ["Allocations"] = "allocations-a",
            ["Projects"] = "projects-a"
        });
        manifestType.GetProperty("DatabaseIds")!.SetValue(manifest, new Dictionary<string, string>
        {
            ["Assignments"] = "assignments-db-a",
            ["Tasks"] = "tasks-db-a",
            ["Sessions"] = "sessions-db-a",
            ["Allocations"] = "allocations-db-a",
            ["Projects"] = "projects-db-a"
        });
        manifestType.GetProperty("CoreSchemaVersion")!.SetValue(manifest,
            manifestType.GetField("CurrentCoreSchemaVersion")?.GetRawConstantValue() ?? "app-core-v1");

        var belongsTo = manifestType.GetMethod("BelongsTo")
            ?? throw new InvalidOperationException("Workspace manifest is missing account binding validation.");
        Check("manifest belongs to its Google account and Notion workspace",
            (bool)belongsTo.Invoke(manifest, ["google-subject-a", "notion-workspace-a"])!);
        Check("manifest rejects another Google account",
            !(bool)belongsTo.Invoke(manifest, ["google-subject-b", "notion-workspace-a"])!);
        Check("manifest rejects another Notion workspace",
            !(bool)belongsTo.Invoke(manifest, ["google-subject-a", "notion-workspace-b"])!);

        var handler = new RecordingHandler((_, _) => JsonResponse("{\"results\":[],\"has_more\":false}"));
        var http = new HttpClient(handler)
        { BaseAddress = new Uri("https://api.notion.com/v1/") };
        var constructor = typeof(NotionClient).GetConstructors()
            .SingleOrDefault(candidate => candidate.GetParameters().Length >= 4 && candidate.GetParameters()[2].ParameterType == manifestType);
        Check("Notion client accepts the account workspace manifest", constructor is not null);
        if (constructor is null)
        {
            http.Dispose();
            return;
        }

        var constructorArguments = new object?[constructor.GetParameters().Length];
        constructorArguments[0] = "test-token";
        constructorArguments[1] = http;
        constructorArguments[2] = manifest;
        constructorArguments[3] = null;
        using var client = (NotionClient)constructor.Invoke(constructorArguments);
        await client.GetRecentSessionsAsync("Live", 10);
        Check("history query uses the current user's Sessions data source",
            handler.Requests.Single().Path.EndsWith("/data_sources/sessions-a/query", StringComparison.Ordinal));
    }

    private static async Task WorkspaceProvisionerCreatesAccountScopedCoreAndIsIdempotentAsync()
    {
        var manifest = new NotionWorkspaceManifest { GoogleSubject = "google-subject-a", WorkspaceId = "notion-workspace-a" };
        var savedCheckpoints = new List<NotionWorkspaceManifest>();
        var handler = new ProvisioningHandler("user-a");
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com/v1/") };
        using var provisioner = new NotionWorkspaceProvisioner(http);

        await provisioner.ProvisionCoreAsync("token-a", manifest, snapshot => savedCheckpoints.Add(snapshot));

        Check("workspace setup creates all five app core databases", manifest.IsCoreReady && manifest.DatabaseIds.Count == 5 && manifest.DataSourceIds.Count == 5);
        Check("workspace setup explicitly creates databases in the OAuth user's private workspace", handler.DatabaseCreates == 5 && handler.DatabaseCreateBodies.All(body =>
            body.TryGetProperty("parent", out var parent) &&
            parent.TryGetProperty("type", out var type) && type.GetString() == "workspace" &&
            parent.TryGetProperty("workspace", out var workspace) && workspace.ValueKind == JsonValueKind.True));
        Check("workspace setup adds all six required relations", handler.RelationUpdates == 6);
        Check("workspace setup creates no user rows or sample data", handler.Requests.All(request => !request.Path.EndsWith("/pages", StringComparison.Ordinal)));
        Check("workspace setup persists account and workspace bound checkpoints", savedCheckpoints.Count >= 10 && savedCheckpoints.All(snapshot => snapshot.GoogleSubject == "google-subject-a" && snapshot.WorkspaceId == "notion-workspace-a"));
        Check("new workspace receives data source IDs owned by its connection", manifest.DataSourceIds.Values.All(id => id.StartsWith("source-user-a-", StringComparison.Ordinal)));

        var createCount = handler.DatabaseCreates;
        var relationUpdateCount = handler.RelationUpdates;
        await provisioner.ProvisionCoreAsync("token-a", manifest, _ => throw new InvalidOperationException("A ready workspace should not need a setup checkpoint."));
        Check("repeat workspace setup verifies without recreating databases or relations", handler.DatabaseCreates == createCount && handler.RelationUpdates == relationUpdateCount);

        var otherManifest = new NotionWorkspaceManifest { GoogleSubject = "google-subject-b", WorkspaceId = "notion-workspace-b" };
        await provisioner.ProvisionCoreAsync("token-b", otherManifest, _ => { });
        Check("another account receives a separate set of database and data source IDs",
            otherManifest.IsCoreReady && !manifest.DataSourceIds.Values.Intersect(otherManifest.DataSourceIds.Values, StringComparer.Ordinal).Any());

        var settings = new UserSettings { GoogleSubject = "google-subject-b", NotionWorkspaceId = "notion-workspace-b", NotionWorkspaceManifest = manifest };
        Check("saved core manifest is not accepted for another Google or Notion account", !settings.HasReadyNotionWorkspace);
    }

    private static async Task WorkspaceProvisionerRecoversAmbiguousDatabaseCreationAsync()
    {
        var manifest = new NotionWorkspaceManifest { GoogleSubject = "google-subject-recovery", WorkspaceId = "notion-workspace-recovery" };
        var handler = new ProvisioningHandler("recovery") { DropFirstCreateResponseAfterCommit = true };
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com/v1/") };
        using var provisioner = new NotionWorkspaceProvisioner(http);
        try
        {
            await provisioner.ProvisionCoreAsync("token-recovery", manifest, _ => { });
            Check("ambiguous database creation is surfaced for safe recovery", false);
        }
        catch (HttpRequestException)
        {
            Check("ambiguous database creation keeps its pending checkpoint", manifest.PendingDatabaseName == NotionWorkspaceManifest.Projects && handler.DatabaseCreates == 1);
        }

        var recovered = false;
        try
        {
            await provisioner.ProvisionCoreAsync("token-recovery", manifest, _ => { });
            recovered = manifest.IsCoreReady;
        }
        catch (InvalidOperationException) { }
        Check("ambiguous create is recovered by its workspace marker without a duplicate", recovered && handler.DatabaseCreates == 5);
        Check("ambiguous recovery searches data sources using the current Notion API object name",
            handler.Requests.Where(request => request.Path.EndsWith("/search", StringComparison.Ordinal)).All(request =>
                JsonDocument.Parse(request.Body).RootElement.GetProperty("filter").GetProperty("value").GetString() == "data_source"));
    }

    private static void ConnectionStatusCopyIsExplicit()
    {
        Check("empty task guidance names date and mode", Localization.Get("en", "main.noassignments", "Today", "Live").Contains("Today", StringComparison.Ordinal) && Localization.Get("en", "main.noassignments", "Today", "Live").Contains("Live", StringComparison.Ordinal));
        Check("saved token guidance explains blank means keep", Localization.Get("en", "settings.tokenhint.saved").Contains("Leave this field blank to keep it", StringComparison.Ordinal));
        Check("verified save guidance names data mode", Localization.Get("en", "main.savedhint.connected", "Live").Contains("Live mode", StringComparison.Ordinal));
    }

    private static void AssignmentQuerySettingsDetectChanges()
    {
        var original = new UserSettings { ProtectedToken = "protected-old", DataMode = "Live", FocusMinutes = 25 };
        Check("token replacement requires assignment reload", new UserSettings { ProtectedToken = "protected-new", DataMode = "Live", FocusMinutes = 25 }.HasDifferentAssignmentQuerySettings(original));
        Check("data mode change requires assignment reload", new UserSettings { ProtectedToken = "protected-old", DataMode = "Test", FocusMinutes = 25 }.HasDifferentAssignmentQuerySettings(original));
        Check("timer duration change does not require assignment reload", !new UserSettings { ProtectedToken = "protected-old", DataMode = "Live", FocusMinutes = 45 }.HasDifferentAssignmentQuerySettings(original));
    }

    private static async Task SessionCreationWritesModeAndPlannedMinutesAsync()
    {
        var handler = new RecordingHandler((_, _) => JsonResponse("{\"id\":\"session-test\"}"));
        using var client = CreateClient(handler);
        var started = new DateTimeOffset(2026, 11, 10, 8, 0, 0, TimeSpan.FromHours(3.5));
        await client.CreateSessionAsync("Focus test", "Pomodoro Focus", 45, started, "Test");
        using var body = JsonDocument.Parse(handler.Requests.Single().Body);
        var properties = body.RootElement.GetProperty("properties");
        Check("session Data Mode is Test", properties.GetProperty("Data Mode").GetProperty("select").GetProperty("name").GetString() == "Test");
        Check("session isTest is true", properties.GetProperty("isTest").GetProperty("checkbox").GetBoolean());
        Check("Planned Minutes equals Goal minutes", properties.GetProperty("Planned Minutes").GetProperty("number").GetInt32() == properties.GetProperty("Goal minutes").GetProperty("number").GetInt32());

        await client.CreateSessionAsync("Focus live", "Pomodoro Focus", 45, started, "Live");
        using var liveBody = JsonDocument.Parse(handler.Requests[1].Body);
        var liveProperties = liveBody.RootElement.GetProperty("properties");
        Check("Live session uses Live data mode", liveProperties.GetProperty("Data Mode").GetProperty("select").GetProperty("name").GetString() == "Live");
        Check("Live session isTest is false", !liveProperties.GetProperty("isTest").GetProperty("checkbox").GetBoolean());
    }

    private static async Task AllocationCreationWritesProjectAndTaskRelationsAsync()
    {
        var handler = new RecordingHandler((_, _) => JsonResponse("{\"id\":\"allocation-test\"}"));
        using var client = CreateClient(handler);
        var assignment = Assignment("Test");
        await client.CreateAllocationAsync("Focus test", "Focus", 25, "session-test", assignment, "Test");
        using var body = JsonDocument.Parse(handler.Requests.Single().Body);
        var properties = body.RootElement.GetProperty("properties");
        Check("focus allocation uses Test mode", properties.GetProperty("Data Mode").GetProperty("select").GetProperty("name").GetString() == "Test");
        Check("focus allocation links selected assignment", RelationId(properties, "Task Assignment") == assignment.Id);
        Check("focus allocation links selected project", RelationId(properties, "Project") == assignment.ProjectId);
        Check("new allocation starts Pending", properties.GetProperty("Verification").GetProperty("select").GetProperty("name").GetString() == "Pending");
    }

    private static async Task BreakAllocationDoesNotInheritTaskOrProjectAsync()
    {
        var handler = new RecordingHandler((_, _) => JsonResponse("{\"id\":\"break-allocation\"}"));
        using var client = CreateClient(handler);
        await client.CreateAllocationAsync("Break", "Break", 5, "session-test", Assignment("Test"), "Test");
        using var body = JsonDocument.Parse(handler.Requests.Single().Body);
        var properties = body.RootElement.GetProperty("properties");
        Check("break allocation is not linked to an assignment", !properties.TryGetProperty("Task Assignment", out _));
        Check("break allocation is not linked to a project", !properties.TryGetProperty("Project", out _));
    }

    private static async Task ProjectAccessIsCheckedBeforeSessionWritesAsync()
    {
        var successHandler = new RecordingHandler((_, _) => JsonResponse("{\"id\":\"projects-source\"}"));
        using (var client = CreateClient(successHandler))
        {
            await client.EnsureProjectAccessAsync("project-test");
            Check("project preflight reads the Projects data source", successHandler.Requests.Single().Path.EndsWith("/data_sources/projects-test-source", StringComparison.Ordinal));
        }

        var deniedHandler = new RecordingHandler((_, _) => JsonResponse("{\"message\":\"not found\"}", HttpStatusCode.NotFound));
        using var deniedClient = CreateClient(deniedHandler);
        try
        {
            await deniedClient.EnsureProjectAccessAsync("project-test");
            Check("missing Projects access is rejected before a session write", false);
        }
        catch (InvalidOperationException error)
        {
            Check("missing Projects access gives a sharing instruction", error.Message.Contains("Share the Projects data source", StringComparison.Ordinal));
        }
    }

    private static async Task AssignmentModeMismatchCannotBeLinkedAsync()
    {
        var handler = new RecordingHandler((_, _) => JsonResponse("{\"id\":\"unused\"}"));
        using var client = CreateClient(handler);
        try
        {
            await client.CreateAllocationAsync("Focus test", "Focus", 25, "session-test", Assignment("Live"), "Test");
            Check("cross-mode task relation is rejected", false);
        }
        catch (InvalidOperationException error)
        {
            Check("cross-mode task relation is rejected", error.Message.Contains("must match", StringComparison.Ordinal));
            Check("cross-mode rejection sends no API request", handler.Requests.Count == 0);
        }
    }

    private static async Task AssignmentQueryFiltersByDataModeAsync()
    {
        var assignmentProperties = new[]
        {
            AssignmentJson("assignment-test", "Test"),
            AssignmentJson("assignment-live", "Live")
        };
        var handler = new RecordingHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/data_sources/assignments-test-source/query", StringComparison.Ordinal))
                return JsonResponse($"{{\"results\":[{string.Join(',', assignmentProperties)}],\"has_more\":false}}");
            if (path.EndsWith("/pages/task-test", StringComparison.Ordinal))
                return JsonResponse("{\"url\":\"https://www.notion.so/task-test\",\"properties\":{\"Name\":{\"type\":\"title\",\"title\":[{\"plain_text\":\"Test task\"}]}}}");
            throw new InvalidOperationException($"Unexpected request: {request.Method} {path}");
        });
        using var client = CreateClient(handler);
        var assignments = await client.GetActiveAssignmentsAsync(new DateTime(2026, 11, 10), "Test");
        Check("assignment list excludes other data modes", assignments.Count == 1 && assignments[0].Id == "assignment-test");
        Check("loaded assignment carries its mode and status", assignments[0].DataMode == "Test" && assignments[0].Status == "Not Started");
    }

    private static async Task AssignmentQueryFiltersBySelectedDateAsync()
    {
        var assignmentProperties = new[]
        {
            AssignmentJson("assignment-today", "Live", "2026-11-10"),
            AssignmentJson("assignment-yesterday", "Live", "2026-11-09")
        };
        var handler = new RecordingHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/data_sources/assignments-test-source/query", StringComparison.Ordinal))
                return JsonResponse($"{{\"results\":[{string.Join(',', assignmentProperties)}],\"has_more\":false}}");
            if (path.EndsWith("/pages/task-test", StringComparison.Ordinal))
                return JsonResponse("{\"url\":\"https://www.notion.so/task-test\",\"properties\":{\"Name\":{\"type\":\"title\",\"title\":[{\"plain_text\":\"Test task\"}]}}}");
            throw new InvalidOperationException($"Unexpected request: {request.Method} {path}");
        });
        using var client = CreateClient(handler);
        var assignments = await client.GetActiveAssignmentsAsync(new DateTime(2026, 11, 10), "Live");
        Check("today query excludes yesterday assignment", assignments.Count == 1 && assignments[0].Id == "assignment-today");
    }

    private static async Task AssignmentQueryIncludesUndatedAndSupportsAllActiveAsync()
    {
        var assignmentProperties = new[]
        {
            AssignmentJson("assignment-today", "Live", "2026-11-10"),
            AssignmentJson("assignment-yesterday", "Live", "2026-11-09"),
            AssignmentJson("assignment-undated", "Live", null)
        };
        var handler = new RecordingHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/data_sources/assignments-test-source/query", StringComparison.Ordinal))
                return JsonResponse($"{{\"results\":[{string.Join(',', assignmentProperties)}],\"has_more\":false}}");
            if (path.EndsWith("/pages/task-test", StringComparison.Ordinal))
                return JsonResponse("{\"url\":\"https://www.notion.so/task-test\",\"properties\":{\"Name\":{\"type\":\"title\",\"title\":[{\"plain_text\":\"Test task\"}]}}}");
            throw new InvalidOperationException($"Unexpected request: {request.Method} {path}");
        });
        using var client = CreateClient(handler);
        var today = await client.GetActiveAssignmentsAsync(new DateTime(2026, 11, 10), "Live");
        Check("today query includes assignments without a date", today.Count == 2 && today.Any(item => item.Id == "assignment-undated"));

        var all = await client.GetActiveAssignmentsAsync(null, "Live");
        Check("all-active query includes assignments across dates", all.Count == 3);
        Check("all-active query retains assignment due dates", all.Single(item => item.Id == "assignment-today").DueDate is not null);
    }

    private static async Task AssignmentQueryUsesCursorsAndFiltersEveryPageAsync()
    {
        var firstPage = new[]
        {
            AssignmentJson("aaaaaaaa-1111", "Live"),
            AssignmentJson("finished-1111", "Live", status: "Done")
        };
        var secondPage = new[]
        {
            AssignmentJson("bbbbbbbb-2222", "Live"),
            AssignmentJson("archived-3333", "Live", archived: true)
        };
        var queryCount = 0;
        var handler = new RecordingHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/data_sources/assignments-test-source/query", StringComparison.Ordinal))
            {
                queryCount++;
                var results = queryCount == 1 ? firstPage : secondPage;
                var more = queryCount == 1;
                var nextCursor = more ? ",\"next_cursor\":\"cursor-page-2\"" : "";
                return JsonResponse($"{{\"results\":[{string.Join(',', results)}],\"has_more\":{more.ToString().ToLowerInvariant()}{nextCursor}}}");
            }
            if (path.EndsWith("/pages/task-test", StringComparison.Ordinal))
                return JsonResponse("{\"url\":\"https://www.notion.so/task-test\",\"properties\":{\"Name\":{\"type\":\"title\",\"title\":[{\"plain_text\":\"Test task\"}]}}}");
            throw new InvalidOperationException($"Unexpected request: {request.Method} {path}");
        });
        using var client = CreateClient(handler);

        var assignments = await client.GetActiveAssignmentsAsync(new DateTime(2026, 11, 10), "Live");
        var queryRequests = handler.Requests
            .Where(request => request.Path.EndsWith("/data_sources/assignments-test-source/query", StringComparison.Ordinal))
            .ToList();
        using var secondBody = JsonDocument.Parse(queryRequests[1].Body);

        Check("assignment reader follows the Notion pagination cursor", queryCount == 2 && queryRequests.Count == 2 && secondBody.RootElement.GetProperty("start_cursor").GetString() == "cursor-page-2");
        Check("assignment reader filters completed and archived records across pages", assignments.Count == 2 && assignments.All(item => item.Status == "Not Started"));
        Check("duplicate assignment labels remain distinguishable across pages", assignments.Select(item => item.Display).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 2 && assignments.Any(item => item.Display.Contains("aaaaaaaa", StringComparison.Ordinal)) && assignments.Any(item => item.Display.Contains("bbbbbbbb", StringComparison.Ordinal)));
        Check("filtered assignments do not trigger unnecessary task fetches", handler.Requests.Count(request => request.Path.EndsWith("/pages/task-test", StringComparison.Ordinal)) == 2);
    }

    private static async Task NotionClientRefreshesUnauthorizedRequestsOnceAsync()
    {
        var authorizationHeaders = new List<string>();
        var refreshCalls = 0;
        var handler = new RecordingHandler((request, _) =>
        {
            var token = request.Headers.Authorization?.Parameter ?? "";
            authorizationHeaders.Add(token);
            return token == "old-token"
                ? JsonResponse("{\"message\":\"unauthorized\"}", HttpStatusCode.Unauthorized)
                : JsonResponse("{\"results\":[],\"has_more\":false}");
        });
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com/v1/") };
        using var client = new NotionClient("old-token", http, TestWorkspaceManifest(), _ =>
        {
            refreshCalls++;
            return Task.FromResult("new-token");
        });

        await client.GetRecentSessionsAsync("Live", 10);
        Check("401 refresh callback runs once", refreshCalls == 1);
        Check("401 request retries with the replacement token", authorizationHeaders.SequenceEqual(["old-token", "new-token"]));
    }

    private static async Task ConcurrentUnauthorizedRequestsShareOneTokenRefreshAsync()
    {
        var handler = new ConcurrentRecordingHandler(async (request, cancellationToken) =>
        {
            await Task.Delay(5, cancellationToken);
            return request.Headers.Authorization?.Parameter == "old-token"
                ? JsonResponse("{\"message\":\"unauthorized\"}", HttpStatusCode.Unauthorized)
                : JsonResponse("{\"results\":[],\"has_more\":false}");
        });
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com/v1/") };
        var refreshCalls = 0;
        using var client = new NotionClient("old-token", http, TestWorkspaceManifest(), async _ =>
        {
            Interlocked.Increment(ref refreshCalls);
            await Task.Delay(20);
            return "new-token";
        });

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.GetRecentSessionsAsync("Test", 10)));
        Check("parallel 401 responses share one token refresh", refreshCalls == 1);
        Check("each parallel read retries once with the new token", handler.AuthorizationTokens.Count == 8 && handler.AuthorizationTokens.Count(token => token == "old-token") == 4 && handler.AuthorizationTokens.Count(token => token == "new-token") == 4);
    }

    private static async Task NotionClientWithoutRefreshDoesNotRetryUnauthorizedRequestsAsync()
    {
        var handler = new RecordingHandler((_, _) => JsonResponse("{\"message\":\"unauthorized\"}", HttpStatusCode.Unauthorized));
        using var client = CreateClient(handler);
        try
        {
            await client.GetRecentSessionsAsync("Live", 10);
            Check("401 without refresh configuration is returned to the caller", false);
        }
        catch (HttpRequestException error)
        {
            Check("401 without refresh configuration preserves the HTTP status", error.StatusCode == HttpStatusCode.Unauthorized);
            Check("401 without refresh configuration is not retried", handler.Requests.Count == 1);
        }
    }

    private static async Task SessionHistoryQueryReadsRecentSessionsAsync()
    {
        var session = JsonSerializer.Serialize(new
        {
            id = "session-history",
            properties = new Dictionary<string, object?>
            {
                ["Name"] = new { type = "title", title = new[] { new { plain_text = "Focus session" } } },
                ["Session Type"] = SelectValue("Pomodoro Focus"),
                ["Status"] = SelectValue("Completed"),
                ["Data Mode"] = SelectValue("Live"),
                ["Started At"] = new { date = new { start = "2026-11-13T10:30:00+03:30" } },
                ["Ended At"] = new { date = new { start = "2026-11-13T10:55:00+03:30" } },
                ["Goal minutes"] = NumberValue(25),
                ["Active minutes"] = NumberValue(24.5)
            }
        });
        var handler = new RecordingHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/data_sources/sessions-test-source/query", StringComparison.Ordinal))
                return JsonResponse($"{{\"results\":[{session}],\"has_more\":false}}");
            throw new InvalidOperationException($"Unexpected request: {request.Method} {path}");
        });
        using var client = CreateClient(handler);
        var history = await client.GetRecentSessionsAsync("Live", 25);
        using var request = JsonDocument.Parse(handler.Requests.Single().Body);
        var query = request.RootElement;
        Check("history query filters to the selected data mode", query.GetProperty("filter").GetProperty("property").GetString() == "Data Mode" && query.GetProperty("filter").GetProperty("select").GetProperty("equals").GetString() == "Live");
        Check("history query sorts newest sessions first", query.GetProperty("sorts")[0].GetProperty("property").GetString() == "Started At" && query.GetProperty("sorts")[0].GetProperty("direction").GetString() == "descending");
        Check("history query honors its bounded page size", query.GetProperty("page_size").GetInt32() == 25);
        Check("history response maps session details", history.Count == 1 && history[0].Name == "Focus session" && history[0].Status == "Completed" && history[0].GoalMinutes == 25 && history[0].ActiveMinutes == 24.5);
        Check("history uses one read query without Notion writes", handler.Requests.Count == 1 && handler.Requests[0].Method == HttpMethod.Post && handler.Requests[0].Path.EndsWith("/data_sources/sessions-test-source/query", StringComparison.Ordinal));
    }

    private static async Task FinishReadbackMarksOnlyValidatedAllocationsAsync()
    {
        var state = TimerStateForTest();
        var verificationUpdated = false;
        var handler = new RecordingHandler((request, body) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path.EndsWith("/pages/session-test", StringComparison.Ordinal))
                return JsonResponse(SessionReadback("✅", "OK"));
            if (request.Method == HttpMethod.Get && path.EndsWith("/pages/allocation-test", StringComparison.Ordinal))
                return JsonResponse(AllocationReadback("VALID", verificationUpdated ? "Verified" : "Pending"));
            if (request.Method == HttpMethod.Patch && path.EndsWith("/pages/allocation-test", StringComparison.Ordinal))
            {
                verificationUpdated = body.Contains("Verified", StringComparison.Ordinal);
                return JsonResponse("{\"properties\":{\"Verification\":{\"select\":{\"name\":\"Verified\"}}}}");
            }
            return JsonResponse("{\"properties\":{}}");
        });
        using var client = CreateClient(handler);
        var verified = await client.FinishSessionAndVerifyAsync(state, false, 25, DateTimeOffset.Now);
        Check("valid readback updates Verification to Verified", verified);
        Check("finish patches the session and allocation minutes", handler.Requests.Count(request => request.Method == HttpMethod.Patch) == 3);
    }

    private static async Task FinishReadbackLeavesInvalidAllocationPendingAsync()
    {
        var state = TimerStateForTest();
        var handler = new RecordingHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path.EndsWith("/pages/session-test", StringComparison.Ordinal))
                return JsonResponse(SessionReadback("✅", "Short"));
            if (request.Method == HttpMethod.Get && path.EndsWith("/pages/allocation-test", StringComparison.Ordinal))
                return JsonResponse(AllocationReadback("VALID", "Pending"));
            return JsonResponse("{\"properties\":{}}");
        });
        using var client = CreateClient(handler);
        var verified = await client.FinishSessionAndVerifyAsync(state, false, 25, DateTimeOffset.Now);
        Check("invalid time validation leaves Verification pending", !verified);
        Check("invalid readback never writes Verified", handler.Requests.All(request => !request.Body.Contains("Verified", StringComparison.Ordinal)));
    }

    private static async Task StartingFocusUpdatesNotStartedAssignmentAsync()
    {
        var handler = new RecordingHandler((_, _) => JsonResponse("{\"properties\":{\"Status\":{\"status\":{\"name\":\"In Progress\"}}}}"));
        using var client = CreateClient(handler);
        await client.UpdateAssignmentInProgressAsync(Assignment("Live"));
        using var body = JsonDocument.Parse(handler.Requests.Single().Body);
        Check("Not Started assignment is patched to In Progress", body.RootElement.GetProperty("properties").GetProperty("Status").GetProperty("select").GetProperty("name").GetString() == "In Progress");
    }

    private static async Task WorkspacePageLoaderDelegatesPageQueriesAsync()
    {
        var assembly = typeof(NotionClient).Assembly;
        var useCaseType = assembly.GetType("NotionPomodoro.Application.UseCases.Workspace.LoadWorkspacePageUseCase");
        Check("workspace pages are loaded through an Application use case", useCaseType is not null);
        if (useCaseType is null) return;

        var pageKindType = assembly.GetType("NotionPomodoro.Application.UseCases.Workspace.WorkspacePageKind");
        Check("workspace page kind belongs to the Application layer", pageKindType?.IsEnum == true);
        if (pageKindType is null) return;

        var useCase = Activator.CreateInstance(useCaseType) ?? throw new InvalidOperationException("Could not create workspace page use case.");
        var client = new RecordingWorkspaceClient();
        var selectedDate = new DateTime(2026, 11, 10);

        await InvokeWorkspacePageUseCaseAsync(useCaseType, useCase, client, Enum.Parse(pageKindType, "Today"), selectedDate, "Live");
        Check("Today query forwards the selected date and mode", client.AssignmentQueries.Single() == (selectedDate, "Live"));

        await InvokeWorkspacePageUseCaseAsync(useCaseType, useCase, client, Enum.Parse(pageKindType, "Tasks"), selectedDate, "Test");
        Check("Tasks query requests all active assignments in the selected mode", client.AssignmentQueries.Last() == (null, "Test"));

        await InvokeWorkspacePageUseCaseAsync(useCaseType, useCase, client, Enum.Parse(pageKindType, "History"), selectedDate, "Live");
        Check("History query requests the latest 50 sessions in the selected mode", client.HistoryQueries.Single() == ("Live", 50));
    }

    private static async Task InvokeWorkspacePageUseCaseAsync(
        Type useCaseType,
        object useCase,
        INotionWorkspaceClient client,
        object pageKind,
        DateTime selectedDate,
        string dataMode)
    {
        var method = useCaseType.GetMethod("ExecuteAsync") ?? throw new InvalidOperationException("Workspace page use case is missing ExecuteAsync.");
        var task = (Task)(method.Invoke(useCase, [client, pageKind, selectedDate, dataMode, CancellationToken.None])
            ?? throw new InvalidOperationException("Workspace page use case returned no task."));
        await task;
    }

    private static async Task WorkspacePageViewModelOwnsRoutePresentationAsync()
    {
        var assembly = typeof(NotionClient).Assembly;
        var viewModelType = assembly.GetType("NotionPomodoro.Presentation.ViewModels.WorkspacePageViewModel");
        Check("workspace route presentation is owned by a ViewModel", viewModelType is not null);
        if (viewModelType is null) return;

        var useCaseType = assembly.GetType("NotionPomodoro.Application.UseCases.Workspace.LoadWorkspacePageUseCase")!;
        var useCase = Activator.CreateInstance(useCaseType)!;
        var viewModel = Activator.CreateInstance(viewModelType, useCase)!;
        var shellRouteType = assembly.GetType("NotionPomodoro.Presentation.Navigation.ShellRoute")!;
        var pageKindType = assembly.GetType("NotionPomodoro.Application.UseCases.Workspace.WorkspacePageKind")!;
        var client = new RecordingWorkspaceClient { AssignmentsToReturn = [Assignment("Live")] };
        var selectedDate = new DateTime(2026, 11, 10);

        var configureRoute = viewModelType.GetMethod("ConfigureRoute", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Workspace route ViewModel is missing ConfigureRoute.");
        configureRoute.Invoke(viewModel, [Enum.Parse(shellRouteType, "Today"), "en", true, true, "Live"]);
        Check("route ViewModel localizes page title", GetViewModelProperty<string>(viewModelType, viewModel, "Title") == Localization.Get("en", "shell.page.today.title"));

        var loadMethod = viewModelType.GetMethod("LoadAsync") ?? throw new InvalidOperationException("Workspace route ViewModel is missing LoadAsync.");
        var task = (Task)(loadMethod.Invoke(viewModel, [Enum.Parse(pageKindType, "Today"), client, selectedDate, "Live", "en", CancellationToken.None])
            ?? throw new InvalidOperationException("Workspace route ViewModel returned no task."));
        await task;

        var items = ((System.Collections.IEnumerable)GetViewModelProperty<object>(viewModelType, viewModel, "Items"))
            .Cast<object>()
            .ToList();
        Check("route ViewModel maps workspace records for the view", items.Count == 1 && GetViewModelProperty<string>(items[0].GetType(), items[0], "Title") == Assignment("Live").Display);
        Check("route ViewModel shows item state after a successful load", GetViewModelProperty<bool>(viewModelType, viewModel, "IsItemsVisible") && !GetViewModelProperty<bool>(viewModelType, viewModel, "IsLoading"));

        configureRoute.Invoke(viewModel, [Enum.Parse(shellRouteType, "Tasks"), "en", false, false, "Test"]);
        Check("route ViewModel directs an unconnected user to Settings", GetViewModelProperty<bool>(viewModelType, viewModel, "ActionOpensSettings"));

        configureRoute.Invoke(viewModel, [Enum.Parse(shellRouteType, "Today"), "en", true, false, "Live"]);
        Check("saved login without workspace setup does not send the user back to login", !GetViewModelProperty<bool>(viewModelType, viewModel, "ActionOpensSettings"));
        Check("saved login without workspace setup explains setup is pending", GetViewModelProperty<string>(viewModelType, viewModel, "StateDescription").Contains("workspace", StringComparison.OrdinalIgnoreCase));

        configureRoute.Invoke(viewModel, [Enum.Parse(shellRouteType, "Today"), "en", true, true, "Live"]);
        await (Task)(loadMethod.Invoke(viewModel, [Enum.Parse(pageKindType, "Today"), client, selectedDate, "Live", "en", CancellationToken.None])
            ?? throw new InvalidOperationException("Workspace route ViewModel returned no task."));
        viewModelType.GetMethod("ShowError")!.Invoke(viewModel, ["load failed", false]);
        Check("route ViewModel clears the prior success status after an error", viewModelType.GetProperty("LoadedStatusText")?.GetValue(viewModel) is null);
        Check("route ViewModel exposes the error state to the view", GetViewModelProperty<string>(viewModelType, viewModel, "StateDescription") == "load failed");
    }

    private static T GetViewModelProperty<T>(Type type, object instance, string name) =>
        (T)(type.GetProperty(name)?.GetValue(instance) ?? throw new InvalidOperationException($"ViewModel is missing {name}."));

    private static NotionClient CreateClient(RecordingHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com/v1/") };
        return new NotionClient("test-token", http, TestWorkspaceManifest());
    }

    private static NotionWorkspaceManifest TestWorkspaceManifest() => new()
    {
        GoogleSubject = "google-subject-test",
        WorkspaceId = "notion-workspace-test",
        ProvisioningId = "provisioning-test",
        CoreSchemaVersion = NotionWorkspaceManifest.CurrentCoreSchemaVersion,
        DatabaseIds = new Dictionary<string, string>
        {
            [NotionWorkspaceManifest.Projects] = "projects-test-db",
            [NotionWorkspaceManifest.Tasks] = "tasks-test-db",
            [NotionWorkspaceManifest.Assignments] = "assignments-test-db",
            [NotionWorkspaceManifest.Sessions] = "sessions-test-db",
            [NotionWorkspaceManifest.Allocations] = "allocations-test-db"
        },
        DataSourceIds = new Dictionary<string, string>
        {
            [NotionWorkspaceManifest.Projects] = "projects-test-source",
            [NotionWorkspaceManifest.Tasks] = "tasks-test-source",
            [NotionWorkspaceManifest.Assignments] = "assignments-test-source",
            [NotionWorkspaceManifest.Sessions] = "sessions-test-source",
            [NotionWorkspaceManifest.Allocations] = "allocations-test-source"
        }
    };

    private static TaskAssignment Assignment(string dataMode) => new(
        "assignment-test", "task-test", "Test task", "Test assignment", "project-test", "Test assignment", "https://www.notion.so/task-test", null, "Not Started", dataMode);

    private static TimerState TimerStateForTest() => new()
    {
        Type = "Pomodoro Focus",
        DataMode = "Test",
        AssignmentId = "assignment-test",
        ProjectId = "project-test",
        SessionId = "session-test",
        AllocationId = "allocation-test",
        GoalMinutes = 25
    };

    private static string AssignmentJson(string id, string mode, string? plannedStart = "2026-11-10", string status = "Not Started", bool archived = false)
    {
        var properties = new Dictionary<string, object?>
        {
            ["Name"] = new { type = "title", title = new[] { new { plain_text = "Test assignment" } } },
            ["Status"] = new { status = new { name = status } },
            ["Data Mode"] = SelectValue(mode),
            ["Archived"] = new { checkbox = archived },
            ["Planned Start"] = plannedStart is null ? new { date = (object?)null } : new { date = new { start = plannedStart } },
            ["Due Date"] = plannedStart is null ? new { date = (object?)null } : new { date = new { start = plannedStart } },
            ["Task"] = RelationValue("task-test"),
            ["Project"] = RelationValue("project-test")
        };
        return JsonSerializer.Serialize(new { id, properties });
    }

    private static string SessionReadback(string dataCheck, string timeValidation) => JsonSerializer.Serialize(new
    {
        properties = new Dictionary<string, object?>
        {
            ["Status"] = SelectValue("Completed"),
            ["Session Type"] = SelectValue("Pomodoro Focus"),
            ["Data Mode"] = SelectValue("Test"),
            ["isTest"] = new { checkbox = true },
            ["Goal minutes"] = NumberValue(25),
            ["Planned Minutes"] = NumberValue(25),
            ["Active minutes"] = NumberValue(25),
            ["Allocations"] = RelationValue("allocation-test"),
            ["Data Check"] = FormulaValue(dataCheck),
            ["Time Validation"] = FormulaValue(timeValidation)
        }
    });

    private static string AllocationReadback(string validation, string verification) => JsonSerializer.Serialize(new
    {
        properties = new Dictionary<string, object?>
        {
            ["Data Mode"] = SelectValue("Test"),
            ["Minutes"] = NumberValue(25),
            ["Session"] = RelationValue("session-test"),
            ["Task Assignment"] = RelationValue("assignment-test"),
            ["Project"] = RelationValue("project-test"),
            ["Validation State"] = FormulaValue(validation),
            ["Verification"] = SelectValue(verification)
        }
    });

    private static object SelectValue(string name) => new { select = new { name } };
    private static object NumberValue(double value) => new { number = value };
    private static object RelationValue(string id) => new { relation = new[] { new { id } } };
    private static object FormulaValue(string value) => new { formula = new Dictionary<string, object?> { ["type"] = "string", ["string"] = value } };

    private static string? RelationId(JsonElement properties, string name) => properties.GetProperty(name).GetProperty("relation")[0].GetProperty("id").GetString();

    private static HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private static void Check(string name, bool passed)
    {
        if (!passed) throw new InvalidOperationException($"FAIL: {name}");
        _passed++;
        Console.WriteLine($"PASS: {name}");
    }
}

internal sealed class RecordingHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<(HttpMethod Method, string Path, string Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request.Method, request.RequestUri!.AbsolutePath, body));
        return respond(request, body);
    }
}

internal sealed class ConcurrentRecordingHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public ConcurrentQueue<string> AuthorizationTokens { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        AuthorizationTokens.Enqueue(request.Headers.Authorization?.Parameter ?? "");
        if (request.Content is not null)
            _ = await request.Content.ReadAsStringAsync(cancellationToken);
        return await respond(request, cancellationToken);
    }
}

internal sealed class ManualTimeProvider : TimeProvider
{
    private long _timestamp;
    private DateTimeOffset _utcNow = new(2026, 11, 15, 0, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Interlocked.Read(ref _timestamp);
    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan duration) => Interlocked.Add(ref _timestamp, duration.Ticks);

    public void SetUtcNow(DateTimeOffset value) => _utcNow = value;
}

internal sealed class ProvisioningHandler : HttpMessageHandler
{
    private readonly Dictionary<string, DatabaseRecord> _databases = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, object?>> _schemas = new(StringComparer.Ordinal);
    private int _nextId;
    private bool _droppedCreateResponse;

    public ProvisioningHandler(string owner) => Owner = owner;

    public string Owner { get; }
    public bool DropFirstCreateResponseAfterCommit { get; init; }
    public int DatabaseCreates { get; private set; }
    public int RelationUpdates { get; private set; }
    public List<(HttpMethod Method, string Path, string Body)> Requests { get; } = [];
    public List<JsonElement> DatabaseCreateBodies { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var path = request.RequestUri!.AbsolutePath;
        Requests.Add((request.Method, path, body));

        if (request.Method == HttpMethod.Post && path.EndsWith("/databases", StringComparison.Ordinal))
            return CreateDatabase(body);
        if (request.Method == HttpMethod.Get && path.Contains("/databases/", StringComparison.Ordinal))
            return RetrieveDatabase(path);
        if (path.Contains("/data_sources/", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
            return RetrieveDataSource(path);
        if (path.Contains("/data_sources/", StringComparison.Ordinal) && request.Method == HttpMethod.Patch)
            return UpdateDataSource(path, body);
        if (request.Method == HttpMethod.Post && path.EndsWith("/search", StringComparison.Ordinal))
            return SearchDatabases(body);

        throw new InvalidOperationException($"Unexpected fake Notion request: {request.Method} {path}");
    }

    private HttpResponseMessage CreateDatabase(string body)
    {
        using var parsed = JsonDocument.Parse(body);
        var root = parsed.RootElement;
        DatabaseCreateBodies.Add(root.Clone());
        var title = root.GetProperty("title")[0].GetProperty("text").GetProperty("content").GetString()!;
        var databaseId = $"database-{Owner}-{++_nextId}";
        var dataSourceId = $"source-{Owner}-{_nextId}";
        var schema = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in root.GetProperty("initial_data_source").GetProperty("properties").EnumerateObject())
        {
            var definition = property.Value.EnumerateObject().Single();
            schema[property.Name] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["id"] = property.Name == "Name" ? "title" : $"property-{property.Name}",
                ["name"] = property.Name,
                ["type"] = definition.Name,
                [definition.Name] = definition.Value.Clone()
            };
        }

        _schemas[dataSourceId] = schema;
        _databases[databaseId] = new DatabaseRecord(title, dataSourceId, ReadDescription(root));
        DatabaseCreates++;
        if (DropFirstCreateResponseAfterCommit && !_droppedCreateResponse)
        {
            _droppedCreateResponse = true;
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent("{\"message\":\"simulated lost create response\"}", Encoding.UTF8, "application/json")
            };
        }

        return Json($"{{\"id\":\"{databaseId}\",\"data_sources\":[{{\"id\":\"{dataSourceId}\"}}]}}");
    }

    private HttpResponseMessage RetrieveDatabase(string path)
    {
        var databaseId = path[(path.LastIndexOf('/') + 1)..];
        if (!_databases.TryGetValue(databaseId, out var database)) return Json("{}", HttpStatusCode.NotFound);
        return Json(JsonSerializer.Serialize(new { id = databaseId, data_sources = new[] { new { id = database.DataSourceId } } }));
    }

    private HttpResponseMessage RetrieveDataSource(string path)
    {
        var sourceId = path[(path.LastIndexOf('/') + 1)..];
        if (!_schemas.TryGetValue(sourceId, out var properties)) return Json("{}", HttpStatusCode.NotFound);
        return Json(JsonSerializer.Serialize(new { id = sourceId, properties }));
    }

    private HttpResponseMessage UpdateDataSource(string path, string body)
    {
        var sourceId = path[(path.LastIndexOf('/') + 1)..];
        if (!_schemas.TryGetValue(sourceId, out var sourceSchema)) return Json("{}", HttpStatusCode.NotFound);
        using var parsed = JsonDocument.Parse(body);
        foreach (var property in parsed.RootElement.GetProperty("properties").EnumerateObject())
        {
            var relation = property.Value.GetProperty("relation");
            var targetId = relation.GetProperty("data_source_id").GetString()!;
            var syncedName = relation.GetProperty("dual_property").GetProperty("synced_property_name").GetString()!;
            sourceSchema[property.Name] = Relation(property.Name, targetId, syncedName);
            if (_schemas.TryGetValue(targetId, out var targetSchema) && !targetSchema.ContainsKey(syncedName))
                targetSchema[syncedName] = Relation(syncedName, sourceId, property.Name);
            RelationUpdates++;
        }
        return Json("{\"object\":\"data_source\"}");
    }

    private HttpResponseMessage SearchDatabases(string body)
    {
        using var parsed = JsonDocument.Parse(body);
        var root = parsed.RootElement;
        var query = root.GetProperty("query").GetString() ?? "";
        if (root.GetProperty("filter").GetProperty("value").GetString() != "data_source")
            return Json("{\"results\":[],\"has_more\":false}");
        var results = _databases.Where(pair => pair.Value.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(pair => new
            {
                id = pair.Value.DataSourceId,
                @object = "data_source",
                parent = new { type = "database_id", database_id = pair.Key },
                title = new[] { new { plain_text = pair.Value.Title } },
                description = new[] { new { plain_text = pair.Value.Description } }
            }).ToArray();
        return Json(JsonSerializer.Serialize(new { results }));
    }

    private static object Relation(string name, string targetId, string syncedName) => new Dictionary<string, object?>
    {
        ["id"] = $"relation-{name}",
        ["name"] = name,
        ["type"] = "relation",
        ["relation"] = new
        {
            data_source_id = targetId,
            type = "dual_property",
            dual_property = new { synced_property_name = syncedName }
        }
    };

    private static string ReadDescription(JsonElement root) =>
        string.Concat(root.GetProperty("description").EnumerateArray().Select(part => part.GetProperty("text").GetProperty("content").GetString()));

    private static HttpResponseMessage Json(string content, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json")
    };

    private sealed record DatabaseRecord(string Title, string DataSourceId, string Description);
}

internal sealed class RecordingWorkspaceClient : INotionWorkspaceClient
{
    public List<(DateTime? SelectedDate, string DataMode)> AssignmentQueries { get; } = [];
    public List<(string DataMode, int Limit)> HistoryQueries { get; } = [];
    public List<TaskAssignment> AssignmentsToReturn { get; init; } = [];
    public List<SessionHistoryEntry> SessionsToReturn { get; init; } = [];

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
