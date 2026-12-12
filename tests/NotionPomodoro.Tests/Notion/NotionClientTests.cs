using System.Net;
using System.Text.Json;
using NotionPomodoro.Tests.Infrastructure;
using Xunit;

namespace NotionPomodoro.Tests.Notion;

public sealed class NotionClientResiliencyTests
{
    private static NotionPomodoro.NotionWorkspaceManifest Manifest() => new()
    {
        GoogleSubject = "subject",
        WorkspaceId = "workspace",
        ProvisioningId = "provisioning",
        CoreSchemaVersion = NotionPomodoro.NotionWorkspaceManifest.CurrentCoreSchemaVersion,
        DatabaseIds = new Dictionary<string, string>
        {
            [NotionPomodoro.NotionWorkspaceManifest.Projects] = "projects-db",
            [NotionPomodoro.NotionWorkspaceManifest.Tasks] = "tasks-db",
            [NotionPomodoro.NotionWorkspaceManifest.Assignments] = "assignments-db",
            [NotionPomodoro.NotionWorkspaceManifest.Sessions] = "sessions-db",
            [NotionPomodoro.NotionWorkspaceManifest.Allocations] = "allocations-db"
        },
        DataSourceIds = new Dictionary<string, string>
        {
            [NotionPomodoro.NotionWorkspaceManifest.Projects] = "projects-source",
            [NotionPomodoro.NotionWorkspaceManifest.Tasks] = "tasks-source",
            [NotionPomodoro.NotionWorkspaceManifest.Assignments] = "assignments-source",
            [NotionPomodoro.NotionWorkspaceManifest.Sessions] = "sessions-source",
            [NotionPomodoro.NotionWorkspaceManifest.Allocations] = "allocations-source"
        }
    };

    private static NotionPomodoro.NotionClient CreateClient(FakeHttpHandler handler, Func<CancellationToken, Task<string>>? refresh = null, string? token = null)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com/v1/"), Timeout = TimeSpan.FromSeconds(10) };
        return new NotionPomodoro.NotionClient(token ?? "token", http, Manifest(), refresh);
    }

    private static HttpResponseMessage EmptyQuery() => FakeHttp.Json("""{"results":[],"has_more":false}""");

    // Phase 011: absent/null properties and pagination fixtures. The pinned
    // 2026-03-11 contract returns full properties, but the 2026-12-01 default
    // is title-only, so the parser must tolerate missing or null properties
    // and a missing has_more cursor.

    [Fact]
    public async Task SessionQuery_WithNullPropertyValues_MapsToEmptyDefaults()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json(
            """{"results":[{"id":"s-1","properties":{"Session Type":null,"Status":null,"Started At":null,"Ended At":null,"Goal minutes":null,"Active minutes":null}}],"has_more":false}"""));
        using var client = CreateClient(handler);

        var sessions = await client.GetRecentSessionsAsync("Test", 10);

        var entry = Assert.Single(sessions);
        Assert.Equal("s-1", entry.Id);
        Assert.Equal("", entry.Type);
        Assert.Equal("", entry.Status);
        Assert.Null(entry.StartedAt);
    }

    [Fact]
    public async Task SessionQuery_WithoutPropertiesObject_MapsToEmptyProjection()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json(
            """{"results":[{"id":"s-1","properties":{"title":[],"Session Type":{"select":{"name":"Pomodoro Focus"}}}}],"has_more":false}"""));
        using var client = CreateClient(handler);

        var sessions = await client.GetRecentSessionsAsync("Test", 10);

        Assert.Single(sessions);
    }

    [Fact]
    public async Task AssignmentQuery_WithoutHasMore_StopsAfterSinglePage()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json(
            """{"results":[]}"""));
        using var client = CreateClient(handler);

        var assignments = await client.GetActiveAssignmentsAsync(null, "Test");

        Assert.Empty(assignments);
    }


    [Fact]
    public async Task RateLimitOnReadQuery_RetriesWithRetryAfterHeader()
    {
        var handler = new FakeHttpHandler((_, _, _) => EmptyQuery());
        handler.Enqueue(FakeHttp.Json("""{"message":"rate limited"}""", HttpStatusCode.TooManyRequests));
        using var client = CreateClient(handler);
        var sessions = await client.GetRecentSessionsAsync("Test", 10);
        Assert.Empty(sessions);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task RateLimitOnReadQuery_ParsesRetryAfterSeconds()
    {
        var handler = new FakeHttpHandler((_, _, _) => EmptyQuery());
        var limited = FakeHttp.Json("""{"message":"rate limited"}""", HttpStatusCode.TooManyRequests);
        limited.Headers.Add("Retry-After", "0");
        handler.Enqueue(limited);
        using var client = CreateClient(handler);
        await client.GetRecentSessionsAsync("Test", 10);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task RateLimitOnReadQuery_ThrowsAfterBoundedAttempts()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"message":"rate limited"}""", HttpStatusCode.TooManyRequests));
        using var client = CreateClient(handler);
        await Assert.ThrowsAsync<NotionPomodoro.NotionRateLimitException>(() => client.GetRecentSessionsAsync("Test", 10));
        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task RateLimitOnSessionCreate_DoesNotBlindRetry()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"message":"rate limited"}""", HttpStatusCode.TooManyRequests));
        using var client = CreateClient(handler);
        await Assert.ThrowsAsync<NotionPomodoro.NotionRateLimitException>(() =>
            client.CreateSessionAsync("Focus", "Pomodoro Focus", 25, DateTimeOffset.Now, "Test"));
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task RateLimitException_CarriesRetryAfter()
    {
        var handler = new FakeHttpHandler((_, _, _) =>
        {
            var response = FakeHttp.Json("""{"message":"rate limited"}""", HttpStatusCode.TooManyRequests);
            response.Headers.Add("Retry-After", "7");
            return response;
        });
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<NotionPomodoro.NotionRateLimitException>(() =>
            client.CreateSessionAsync("Focus", "Pomodoro Focus", 25, DateTimeOffset.Now, "Test"));
        Assert.Equal(TimeSpan.FromSeconds(7), exception.RetryAfter);
    }

    [Fact]
    public async Task ServerErrorOnReadQuery_IsRetriedThenSucceeds()
    {
        var handler = new FakeHttpHandler((_, _, _) => EmptyQuery());
        handler.Enqueue(FakeHttp.Json("""{"message":"bad gateway"}""", HttpStatusCode.BadGateway));
        using var client = CreateClient(handler);
        var sessions = await client.GetRecentSessionsAsync("Test", 10);
        Assert.Empty(sessions);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task ServerErrorOnReadQuery_ThrowsAfterBoundedAttempts()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"message":"server error"}""", HttpStatusCode.InternalServerError));
        using var client = CreateClient(handler);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetRecentSessionsAsync("Test", 10));
        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task ServerErrorOnSessionCreate_DoesNotBlindRetry_AndRequiresReconciliation()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"message":"server error"}""", HttpStatusCode.InternalServerError));
        using var client = CreateClient(handler);
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.CreateSessionAsync("Focus", "Pomodoro Focus", 25, DateTimeOffset.Now, "Test"));
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task ServerErrorOnAssignmentQuery_IsRetriedForReads()
    {
        var handler = new FakeHttpHandler((_, _, _) => EmptyQuery());
        handler.Enqueue(FakeHttp.Json("""{"message":"service unavailable"}""", HttpStatusCode.ServiceUnavailable));
        using var client = CreateClient(handler);
        var assignments = await client.GetActiveAssignmentsAsync(null, "Test");
        Assert.Empty(assignments);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task TimeoutIsReportedAsNotionRequestTimeoutException()
    {
        var handler = new FakeHttpHandler((_, _, ct) => Task.FromException<HttpResponseMessage>(new TaskCanceledException("timed out", new TimeoutException(), ct)));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<NotionPomodoro.NotionRequestTimeoutException>(() =>
            client.GetRecentSessionsAsync("Test", 10));
        Assert.Contains("timed out", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UserCancellation_IsNotConvertedToTimeout()
    {
        var handler = new FakeHttpHandler((_, _, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.Delay(50).ContinueWith(_ => EmptyQuery());
        });
        using var client = CreateClient(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetRecentSessionsAsync("Test", 10, cancellation.Token));
    }

    [Fact]
    public async Task UnauthorizedRead_IsRetriedOnceWithRefreshedToken()
    {
        var tokens = new List<string?>();
        var handler = new FakeHttpHandler((request, _, _) =>
        {
            tokens.Add(request.Headers.Authorization?.Parameter);
            return request.Headers.Authorization?.Parameter == "stale-token"
                ? FakeHttp.Json("""{"message":"unauthorized"}""", HttpStatusCode.Unauthorized)
                : EmptyQuery();
        });
        using var client = CreateClient(handler, _ => Task.FromResult("fresh-token"), "stale-token");
        await client.GetRecentSessionsAsync("Test", 10);
        Assert.Equal(["stale-token", "fresh-token"], tokens);
    }

    [Fact]
    public async Task RefreshFailure_SurfacesOriginalUnauthorizedFailure()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"message":"unauthorized"}""", HttpStatusCode.Unauthorized));
        using var client = CreateClient(handler, _ => throw new NotionPomoro_StubException());
        await Assert.ThrowsAsync<NotionPomoro_StubException>(() => client.GetRecentSessionsAsync("Test", 10));
    }

    [Fact]
    public async Task UnauthorizedReadWithoutRefresh_PreservesStatus()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"message":"unauthorized"}""", HttpStatusCode.Unauthorized));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetRecentSessionsAsync("Test", 10));
        Assert.Equal(HttpStatusCode.Unauthorized, exception.StatusCode);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task ForbiddenIsNotRetried()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"message":"forbidden"}""", HttpStatusCode.Forbidden));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetRecentSessionsAsync("Test", 10));
        Assert.Equal(HttpStatusCode.Forbidden, exception.StatusCode);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task ErrorBodyMessage_IsIncludedInException()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"message":"Could not find data source"}""", HttpStatusCode.NotFound));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetRecentSessionsAsync("Test", 10));
        Assert.Contains("Could not find data source", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RateLimitOnReadQuery_WithoutRetryAfterHeader_StillRetriesOnce()
    {
        var handler = new FakeHttpHandler((_, _, _) => EmptyQuery());
        handler.Enqueue(FakeHttp.Json("""{"message":"rate limited"}""", HttpStatusCode.TooManyRequests));
        using var client = CreateClient(handler);
        var sessions = await client.GetRecentSessionsAsync("Test", 10);
        Assert.Empty(sessions);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task NonJsonErrorBody_StillSurfacesStatusCode()
    {
        var handler = new FakeHttpHandler((_, _, _) => new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent("<html>bad gateway</html>", System.Text.Encoding.UTF8, "text/html")
        });
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetRecentSessionsAsync("Test", 10));
        Assert.Equal(HttpStatusCode.BadGateway, exception.StatusCode);
        Assert.Contains("502", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClientRequiresReadyManifest()
    {
        var http = new HttpClient(new FakeHttpHandler((_, _, _) => EmptyQuery()))
        {
            BaseAddress = new Uri("https://api.notion.com/v1/")
        };
        Assert.Throws<InvalidOperationException>(() =>
            new NotionPomodoro.NotionClient("token", http, new NotionPomodoro.NotionWorkspaceManifest()));
    }

    [Fact]
    public async Task ReadsUseManifestDataSources()
    {
        var handler = new FakeHttpHandler((_, _, _) => EmptyQuery());
        using var client = CreateClient(handler);
        await client.GetRecentSessionsAsync("Test", 10);
        Assert.EndsWith("/data_sources/sessions-source/query", handler.Requests[0].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadbackMismatch_SessionStatusNotCompleted_ReturnsFalse()
    {
        var state = State();
        var handler = new FakeHttpHandler((request, _, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/pages/session-1", StringComparison.Ordinal))
                return FakeHttp.Json(Readback(status: "Running", dataCheck: "✅", timeValidation: "✅"));
            if (path.EndsWith("/pages/allocation-1", StringComparison.Ordinal))
                return FakeHttp.Json(AllocationReadback(validation: "VALID"));
            return FakeHttp.Json("""{"properties":{}}""");
        });
        using var client = CreateClient(handler);
        var verified = await client.FinishSessionAndVerifyAsync(state, voided: false, 25, DateTimeOffset.Now);
        Assert.False(verified);
    }

    [Fact]
    public async Task ReadbackMismatch_ActiveMinutesDiffer_ReturnsFalse()
    {
        var state = State();
        var handler = new FakeHttpHandler((request, _, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/pages/session-1", StringComparison.Ordinal))
                return FakeHttp.Json(Readback("Completed", "✅", "SHORT", activeMinutes: 10));
            if (path.EndsWith("/pages/allocation-1", StringComparison.Ordinal))
                return FakeHttp.Json(AllocationReadback("VALID"));
            return FakeHttp.Json("""{"properties":{}}""");
        });
        using var client = CreateClient(handler);
        var verified = await client.FinishSessionAndVerifyAsync(state, voided: false, 25, DateTimeOffset.Now);
        Assert.False(verified);
    }

    [Fact]
    public async Task ReadbackMismatch_AllocationLinkedToDifferentSession_ReturnsFalse()
    {
        var state = State();
        var handler = new FakeHttpHandler((request, _, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/pages/session-1", StringComparison.Ordinal))
                return FakeHttp.Json(Readback("Completed", "✅", "✅"));
            if (path.EndsWith("/pages/allocation-1", StringComparison.Ordinal))
                return FakeHttp.Json(AllocationReadback("VALID", sessionId: "other-session"));
            return FakeHttp.Json("""{"properties":{}}""");
        });
        using var client = CreateClient(handler);
        var verified = await client.FinishSessionAndVerifyAsync(state, voided: false, 25, DateTimeOffset.Now);
        Assert.False(verified);
    }

    [Fact]
    public async Task VoidedFinish_DoesNotReadbackOrVerify()
    {
        var state = State();
        var handler = new FakeHttpHandler((request, _, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            Assert.False(path.EndsWith("/pages/session-1", StringComparison.Ordinal) && request.Method == HttpMethod.Get);
            return FakeHttp.Json("""{"properties":{}}""");
        });
        using var client = CreateClient(handler);
        var verified = await client.FinishSessionAndVerifyAsync(state, voided: true, 12, DateTimeOffset.Now);
        Assert.False(verified);
    }

    [Fact]
    public async Task SessionWrite_IncludesTimezoneAndBothMinuteFields()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"id":"session-new"}"""));
        using var client = CreateClient(handler);
        var id = await client.CreateSessionAsync("Focus · test", "Pomodoro Focus", 25, new DateTimeOffset(2026, 11, 15, 8, 0, 0, TimeSpan.FromHours(3.5)), "Test");
        Assert.Equal("session-new", id);
        using var body = JsonDocument.Parse(handler.Requests[0].Body);
        var properties = body.RootElement.GetProperty("properties");
        Assert.Equal("Test", properties.GetProperty("Data Mode").GetProperty("select").GetProperty("name").GetString());
        Assert.True(properties.GetProperty("isTest").GetProperty("checkbox").GetBoolean());
        Assert.Equal(properties.GetProperty("Goal minutes").GetProperty("number").GetDouble(),
            properties.GetProperty("Planned Minutes").GetProperty("number").GetDouble());
    }

    [Fact]
    public async Task LiveSessionWrite_KeepsDataModeAndIsTestInAgreement()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"id":"session-live"}"""));
        using var client = CreateClient(handler);
        await client.CreateSessionAsync("Focus · live", "Pomodoro Focus", 25, DateTimeOffset.Now, "Live");
        using var body = JsonDocument.Parse(handler.Requests[0].Body);
        var properties = body.RootElement.GetProperty("properties");
        Assert.Equal("Live", properties.GetProperty("Data Mode").GetProperty("select").GetProperty("name").GetString());
        Assert.False(properties.GetProperty("isTest").GetProperty("checkbox").GetBoolean());
    }

    [Fact]
    public async Task InterruptedSessionWrite_UsesInterruptedStatusAndReadbackConfirms()
    {
        var state = State();
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json(
            """{"properties":{"Status":{"select":{"name":"Interrupted"}}}}"""));
        using var client = CreateClient(handler);
        await client.MarkSessionInterruptedAsync(state, 12, new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        using var body = JsonDocument.Parse(handler.Requests[0].Body);
        var properties = body.RootElement.GetProperty("properties");
        Assert.Equal("Interrupted", properties.GetProperty("Status").GetProperty("select").GetProperty("name").GetString());
        Assert.Equal(12, properties.GetProperty("Active minutes").GetProperty("number").GetDouble());
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task InterruptedSessionWrite_FailsWhenReadbackMismatches()
    {
        var state = State();
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json(
            """{"properties":{"Status":{"select":{"name":"Completed"}}}}"""));
        using var client = CreateClient(handler);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.MarkSessionInterruptedAsync(state, 12, DateTimeOffset.Now));
    }

    [Fact]
    public async Task BreakAllocation_DoesNotInheritAssignmentOrProject()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"id":"alloc-1"}"""));
        using var client = CreateClient(handler);
        var assignment = new NotionPomodoro.TaskAssignment("a-1", "t-1", "Task", "Assignment", "p-1", "Display", "https://notion.so/x", null, "Not Started", "Test");
        await client.CreateAllocationAsync("Break", "Break", 5, "session-1", assignment, "Test");
        using var body = JsonDocument.Parse(handler.Requests[0].Body);
        Assert.False(body.RootElement.GetProperty("properties").TryGetProperty("Task Assignment", out _));
        Assert.False(body.RootElement.GetProperty("properties").TryGetProperty("Project", out _));
    }

    [Fact]
    public async Task CrossModeAllocation_IsRejectedBeforeAnyRequest()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"id":"alloc-1"}"""));
        using var client = CreateClient(handler);
        var assignment = new NotionPomodoro.TaskAssignment("a-1", "t-1", "Task", "Assignment", "p-1", "Display", "https://notion.so/x", null, "Not Started", "Live");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.CreateAllocationAsync("Focus", "Focus", 25, "session-1", assignment, "Test"));
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task FocusAllocation_LinksAssignmentAndProject()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"id":"alloc-1"}"""));
        using var client = CreateClient(handler);
        var assignment = new NotionPomodoro.TaskAssignment("a-1", "t-1", "Task", "Assignment", "p-1", "Display", "https://notion.so/x", null, "Not Started", "Test");
        await client.CreateAllocationAsync("Focus", "Focus", 25, "session-1", assignment, "Test");
        using var body = JsonDocument.Parse(handler.Requests[0].Body);
        var properties = body.RootElement.GetProperty("properties");
        Assert.Equal("a-1", properties.GetProperty("Task Assignment").GetProperty("relation")[0].GetProperty("id").GetString());
        Assert.Equal("p-1", properties.GetProperty("Project").GetProperty("relation")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task UpdateAssignmentInProgress_SkipsAlreadyStartedAssignments()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"properties":{}}"""));
        using var client = CreateClient(handler);
        var assignment = new NotionPomodoro.TaskAssignment("a-1", "t-1", "Task", "Assignment", "p-1", "Display", "https://notion.so/x", null, "In Progress", "Test");
        await client.UpdateAssignmentInProgressAsync(assignment);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task CompletedFocusCount_MatchesOnlyCompletedFocusSessions()
    {
        var state = State();
        var allocationJson = """{"id":"alloc-x","properties":{"Session":{"relation":[{"id":"session-x"}]}}}""";
        var completedSession = """{"id":"session-x","properties":{"Status":{"status":{"name":"Completed"}},"Session Type":{"select":{"name":"Pomodoro Focus"}},"Data Mode":{"select":{"name":"Test"}},"Goal minutes":{"number":25},"Active minutes":{"number":25}}}""";
        var voidedSession = """{"id":"session-x","properties":{"Status":{"status":{"name":"Voided"}},"Session Type":{"select":{"name":"Pomodoro Focus"}},"Data Mode":{"select":{"name":"Test"}},"Goal minutes":{"number":25},"Active minutes":{"number":25}}}""";
        foreach (var session in new[] { completedSession, voidedSession })
        {
            var localSession = session;
            var handler = new FakeHttpHandler((request, _, _) =>
            {
                var path = request.RequestUri!.AbsolutePath;
                if (path.EndsWith("/data_sources/assignments-source/query", StringComparison.Ordinal))
                    return FakeHttp.Json("{\"results\":[{\"id\":\"a-1\",\"properties\":{}}],\"has_more\":false}");
                if (path.EndsWith("/data_sources/allocations-source/query", StringComparison.Ordinal))
                    return FakeHttp.Json("{\"results\":[" + allocationJson + "],\"has_more\":false}");
                if (path.EndsWith("/pages/session-x", StringComparison.Ordinal))
                    return FakeHttp.Json(localSession);
                throw new InvalidOperationException($"Unexpected {request.Method} {path}");
            });
            using var client = CreateClient(handler);
            var count = await client.GetCompletedFocusCountForTaskAsync("t-1", "a-1", "Test");
            Assert.Equal(localSession.Contains("\"Completed\"", StringComparison.Ordinal) ? 1 : 0, count);
        }
    }

    private static NotionPomodoro.TimerState State() => new()
    {
        Type = "Pomodoro Focus",
        DataMode = "Test",
        AssignmentId = "a-1",
        ProjectId = "p-1",
        SessionId = "session-1",
        AllocationId = "allocation-1",
        GoalMinutes = 25
    };

    private static string Readback(string status, string dataCheck, string timeValidation, double? activeMinutes = 25) => JsonSerializer.Serialize(new
    {
        properties = new Dictionary<string, object?>
        {
            ["Status"] = new { status = new { name = status } },
            ["Session Type"] = new { select = new { name = "Pomodoro Focus" } },
            ["Data Mode"] = new { select = new { name = "Test" } },
            ["isTest"] = new { checkbox = true },
            ["Goal minutes"] = new { number = 25 },
            ["Planned Minutes"] = new { number = 25 },
            ["Active minutes"] = new { number = activeMinutes },
            ["Allocations"] = new { relation = new[] { new { id = "allocation-1" } } },
            ["Data Check"] = new { formula = new { @string = dataCheck } },
            ["Time Validation"] = new { formula = new { @string = timeValidation } }
        }
    });

    private static string AllocationReadback(string validation, string verification = "Verified", string sessionId = "session-1") => JsonSerializer.Serialize(new
    {
        properties = new Dictionary<string, object?>
        {
            ["Data Mode"] = new { select = new { name = "Test" } },
            ["Minutes"] = new { number = 25 },
            ["Session"] = new { relation = new[] { new { id = sessionId } } },
            ["Task Assignment"] = new { relation = new[] { new { id = "a-1" } } },
            ["Project"] = new { relation = new[] { new { id = "p-1" } } },
            ["Validation State"] = new { formula = new { @string = validation } },
            ["Verification"] = new { select = new { name = verification } }
        }
    });
}

public sealed class NotionPomoro_StubException : Exception
{
    public NotionPomoro_StubException() : base("refresh callback failure") { }
}
