using System.Net;
using System.Text;
using System.Text.Json;
using NotionPomodoro;

await ContractTests.RunAsync();

internal static class ContractTests
{
    public static async Task RunAsync()
    {
        Check("new settings default to Test", new UserSettings().DataMode == "Test");
        AssignmentQuerySettingsDetectChanges();
        ConnectionStatusCopyIsExplicit();
        await SessionCreationWritesModeAndPlannedMinutesAsync();
        await AllocationCreationWritesProjectAndTaskRelationsAsync();
        await BreakAllocationDoesNotInheritTaskOrProjectAsync();
        await ProjectAccessIsCheckedBeforeSessionWritesAsync();
        await AssignmentModeMismatchCannotBeLinkedAsync();
        await AssignmentQueryFiltersByDataModeAsync();
        await AssignmentQueryFiltersBySelectedDateAsync();
        await AssignmentQueryIncludesUndatedAndSupportsAllActiveAsync();
        await SessionHistoryQueryReadsRecentSessionsAsync();
        await FinishReadbackMarksOnlyValidatedAllocationsAsync();
        await FinishReadbackLeavesInvalidAllocationPendingAsync();
        await StartingFocusUpdatesNotStartedAssignmentAsync();
        Console.WriteLine($"PASS: {_passed} contract checks");
    }

    private static int _passed;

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
            Check("project preflight reads the Projects data source", successHandler.Requests.Single().Path.EndsWith($"/data_sources/{NotionClient.ProjectsSourceId}", StringComparison.Ordinal));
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
            if (path.EndsWith($"/data_sources/{NotionClient.AssignmentsSourceId}/query", StringComparison.Ordinal))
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
            if (path.EndsWith($"/data_sources/{NotionClient.AssignmentsSourceId}/query", StringComparison.Ordinal))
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
            if (path.EndsWith($"/data_sources/{NotionClient.AssignmentsSourceId}/query", StringComparison.Ordinal))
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
            if (path.EndsWith($"/data_sources/{NotionClient.SessionsSourceId}/query", StringComparison.Ordinal))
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
        Check("history uses one read query without Notion writes", handler.Requests.Count == 1 && handler.Requests[0].Method == HttpMethod.Post && handler.Requests[0].Path.EndsWith($"/data_sources/{NotionClient.SessionsSourceId}/query", StringComparison.Ordinal));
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

    private static NotionClient CreateClient(RecordingHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com/v1/") };
        return new NotionClient("test-token", http);
    }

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

    private static string AssignmentJson(string id, string mode, string? plannedStart = "2026-11-10")
    {
        var properties = new Dictionary<string, object?>
        {
            ["Name"] = new { type = "title", title = new[] { new { plain_text = "Test assignment" } } },
            ["Status"] = new { status = new { name = "Not Started" } },
            ["Data Mode"] = SelectValue(mode),
            ["Archived"] = new { checkbox = false },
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
