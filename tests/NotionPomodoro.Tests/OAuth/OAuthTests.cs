using System.Net;
using System.Net.Sockets;
using System.Text;
using NotionPomodoro.Infrastructure.OAuth;
using NotionPomodoro.Tests.Infrastructure;
using Xunit;

namespace NotionPomodoro.Tests.OAuth;

public sealed class OAuthPkceTests
{
    [Fact]
    public void CodeChallenge_IsBase64UrlSha256OfVerifier()
    {
        var verifier = "correct-horse-battery-staple";
        var expected = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, OAuthDesktopClient.ComputeCodeChallenge(verifier));
    }

    [Fact]
    public void CodeChallenge_HasNoPaddingOrUrlUnsafeCharacters()
    {
        var challenge = OAuthDesktopClient.ComputeCodeChallenge("verifier-value");
        Assert.DoesNotContain("=", challenge);
        Assert.DoesNotContain("+", challenge);
        Assert.DoesNotContain("/", challenge);
    }

    [Fact]
    public void CodeChallenge_IsDeterministicAndDistinctPerVerifier()
    {
        Assert.Equal(OAuthDesktopClient.ComputeCodeChallenge("same"), OAuthDesktopClient.ComputeCodeChallenge("same"));
        Assert.NotEqual(OAuthDesktopClient.ComputeCodeChallenge("a"), OAuthDesktopClient.ComputeCodeChallenge("b"));
    }

    [Fact]
    public void RandomState_IsBase64Url32Bytes()
    {
        var state = OAuthDesktopClient.CreateRandomValueForTests();
        Assert.Equal(43, state.Length);
        Assert.DoesNotContain("=", state);
        Assert.DoesNotContain("+", state);
        Assert.DoesNotContain("/", state);
        Assert.NotEqual(state, OAuthDesktopClient.CreateRandomValueForTests());
    }
}

public sealed class OAuthLoopbackTests : IAsyncLifetime
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly OAuthDesktopClient _client = new("test", "http://worker.invalid/", "client-id");
    private int _port;

    public Task InitializeAsync()
    {
        _listener.Start();
        _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        _listener.Stop();
        _client.Dispose();
        return Task.CompletedTask;
    }

    private async Task<string> SendLoopbackRequestAsync(string requestLine, string? state = null, string? code = null, string? error = null, string path = "/")
    {
        var query = new List<string>();
        if (state is not null) query.Add($"state={Uri.EscapeDataString(state)}");
        if (code is not null) query.Add($"code={Uri.EscapeDataString(code)}");
        if (error is not null) query.Add($"error={Uri.EscapeDataString(error)}");
        var target = path + (query.Count > 0 ? "?" + string.Join("&", query) : "");
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, _port);
        await using var stream = tcp.GetStream();
        var request = Encoding.ASCII.GetBytes($"{requestLine} {target} HTTP/1.1\r\nHost: 127.0.0.1:{_port}\r\n\r\n");
        await stream.WriteAsync(request);
        var buffer = new byte[8192];
        var read = await stream.ReadAsync(buffer);
        return Encoding.ASCII.GetString(buffer, 0, read);
    }

    private static async Task StopListenerAsync(CancellationTokenSource cancellation, Task<string> listenerTask, bool expectCompletion)
    {
        if (expectCompletion)
        {
            var code = await listenerTask.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.NotNull(code);
            return;
        }

        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listenerTask.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task ValidStateAndCode_IsAccepted()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listenerTask = _client.WaitForGoogleCodeAsync(_listener, _port, "state-abc", cancellation.Token);
        var response = await SendLoopbackRequestAsync("GET", state: "state-abc", code: "auth-code-1");
        Assert.Contains("303", response);
        await SendLoopbackRequestAsync("GET", path: "/complete");
        Assert.Equal("auth-code-1", await listenerTask.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task StateMismatch_IsRejectedWithBadRequestAndKeepsWaiting()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listenerTask = _client.WaitForGoogleCodeAsync(_listener, _port, "expected-state", cancellation.Token);
        var response = await SendLoopbackRequestAsync("GET", state: "evil-state", code: "auth-code-1");
        Assert.Contains("400", response);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listenerTask.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task AccessDeniedError_ThrowsGoogleAuthorizationDenied()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listenerTask = _client.WaitForGoogleCodeAsync(_listener, _port, "state-abc", cancellation.Token);
        var response = await SendLoopbackRequestAsync("GET", state: "state-abc", error: "access_denied");
        Assert.Contains("200", response);
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() => listenerTask.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("GOOGLE_AUTHORIZATION_DENIED", exception.Code);
    }

    [Fact]
    public async Task AnyErrorParam_ThrowsGoogleAuthorizationDenied()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listenerTask = _client.WaitForGoogleCodeAsync(_listener, _port, "state-abc", cancellation.Token);
        await SendLoopbackRequestAsync("GET", state: "state-abc", error: "server_error");
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() => listenerTask.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("GOOGLE_AUTHORIZATION_DENIED", exception.Code);
    }

    [Fact]
    public async Task MissingCode_ThrowsGoogleAuthorizationFailed()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listenerTask = _client.WaitForGoogleCodeAsync(_listener, _port, "state-abc", cancellation.Token);
        await SendLoopbackRequestAsync("GET", state: "state-abc");
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() => listenerTask.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("GOOGLE_AUTHORIZATION_FAILED", exception.Code);
    }

    [Fact]
    public async Task NonRootPath_IsRejectedWithBadRequestAndKeepsWaiting()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listenerTask = _client.WaitForGoogleCodeAsync(_listener, _port, "state-abc", cancellation.Token);
        var response = await SendLoopbackRequestAsync("GET", state: "state-abc", code: "x", path: "/other");
        Assert.Contains("400", response);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listenerTask.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task CompletionRedirect_AfterCode_ReturnsTheCode()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listenerTask = _client.WaitForGoogleCodeAsync(_listener, _port, "state-abc", cancellation.Token);
        await SendLoopbackRequestAsync("GET", state: "state-abc", code: "auth-code-1");
        await SendLoopbackRequestAsync("GET", path: "/complete");
        Assert.Equal("auth-code-1", await listenerTask.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task WrongHostHeader_IsRejectedWithBadRequest()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listenerTask = _client.WaitForGoogleCodeAsync(_listener, _port, "state-abc", cancellation.Token);
        var target = $"/?state=state-abc&code=auth-code-1";
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, _port);
        await using var stream = tcp.GetStream();
        var request = Encoding.ASCII.GetBytes($"GET {target} HTTP/1.1\r\nHost: evil.example.com\r\n\r\n");
        await stream.WriteAsync(request);
        var buffer = new byte[8192];
        var read = await stream.ReadAsync(buffer);
        Assert.Contains("400", Encoding.ASCII.GetString(buffer, 0, read));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listenerTask.WaitAsync(TimeSpan.FromSeconds(10)));
    }
}

public sealed class OAuthWorkerContractTests
{
    private static OAuthDesktopClient CreateClient(FakeHttpHandler handler, string workerBase = "http://worker.test/") =>
        new("config-path", workerBase, "google-client", new HttpClient(handler) { BaseAddress = new Uri(workerBase) }, requireHttpsConfiguration: false);

    private static string SessionJson() => """
        {"sessionToken":"header.eyJzdWIiOiJnb29nbGUtdXNlci0xIn0.sig","expiresAt":"2026-11-15T20:00:00+00:00"}
        """;

    private static OAuthSession Session() => new("session-token", DateTimeOffset.UtcNow.AddMinutes(5), "google-user-1");

    [Fact]
    public async Task GoogleRefreshExchange_MapsWorkerReauthRequired()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"code":"GOOGLE_REAUTH_REQUIRED"}""", HttpStatusCode.Unauthorized));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() =>
            client.CreateSessionFromGoogleRefreshTokenAsync("refresh-token", CancellationToken.None));
        Assert.Equal("GOOGLE_REAUTH_REQUIRED", exception.Code);
    }

    [Fact]
    public async Task GoogleRefreshExchange_ReadsSessionAndSubject()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json(SessionJson()));
        using var client = CreateClient(handler);
        var session = await client.CreateSessionFromGoogleRefreshTokenAsync("refresh-token", CancellationToken.None);
        Assert.Equal("google-user-1", session.GoogleSubject);
        Assert.Equal("header.eyJzdWIiOiJnb29nbGUtdXNlci0xIn0.sig", session.Token);
    }

    [Fact]
    public async Task WorkerResponseWithoutSessionToken_IsRejected()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"expiresAt":"2026-11-15T20:00:00+00:00"}"""));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() =>
            client.CreateSessionFromGoogleRefreshTokenAsync("refresh-token", CancellationToken.None));
        Assert.Equal("INVALID_WORKER_RESPONSE", exception.Code);
    }

    [Fact]
    public async Task WorkerInvalidJwt_IsRejected()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"sessionToken":"not-a-jwt","expiresAt":"2026-11-15T20:00:00+00:00"}"""));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() =>
            client.CreateSessionFromGoogleRefreshTokenAsync("refresh-token", CancellationToken.None));
        Assert.Equal("INVALID_WORKER_RESPONSE", exception.Code);
    }

    [Fact]
    public async Task WorkerInvalidJson_IsRejectedAsInvalidWorkerResponse()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("not json at all"));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() =>
            client.CreateSessionFromGoogleRefreshTokenAsync("refresh-token", CancellationToken.None));
        Assert.Equal("INVALID_WORKER_RESPONSE", exception.Code);
    }

    [Fact]
    public async Task RefreshNotionToken_PollsAcceptedThenReturnsCredentials()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json(CredentialsJson()));
        handler.Enqueue(new HttpResponseMessage(HttpStatusCode.Accepted));
        using var client = CreateClient(handler);
        var credentials = await client.RefreshNotionTokenAsync(Session(), "request-1", "access", "refresh", "handle", CancellationToken.None);
        Assert.Equal("access-new", credentials.AccessToken);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task RefreshNotionToken_DeadlineExceeded_ThrowsRefreshPending()
    {
        var handler = new FakeHttpHandler((_, _, _) => new HttpResponseMessage(HttpStatusCode.Accepted));
        using var client = CreateClient(handler);
        client.RefreshPollingDeadline = TimeSpan.Zero;
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() =>
            client.RefreshNotionTokenAsync(Session(), "request-1", "access", "refresh", "handle", CancellationToken.None));
        Assert.Equal("REFRESH_PENDING", exception.Code);
    }

    [Fact]
    public async Task RefreshNotionToken_RequestIdMismatch_IsRejected()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"requestId":"other-request","credentials":{}}"""));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() =>
            client.RefreshNotionTokenAsync(Session(), "request-1", "access", "refresh", "handle", CancellationToken.None));
        Assert.Equal("INVALID_WORKER_RESPONSE", exception.Code);
    }

    [Fact]
    public async Task RefreshNotionToken_SendsRequestIdAndTokens()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json(CredentialsJson("request-9")));
        using var client = CreateClient(handler);
        await client.RefreshNotionTokenAsync(Session(), "request-9", "access-old", "refresh-old", "handle-old", CancellationToken.None);
        var body = handler.Requests[0].Body;
        Assert.Contains("request-9", body, StringComparison.Ordinal);
        Assert.Contains("access-old", body, StringComparison.Ordinal);
        Assert.Contains("handle-old", body, StringComparison.Ordinal);
        Assert.Equal("session-token", handler.Requests[0].Authorization);
    }

    [Fact]
    public async Task RefreshNotionToken_MissingCredentials_IsRejected()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"requestId":"request-1"}"""));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<OAuthFlowException>(() =>
            client.RefreshNotionTokenAsync(Session(), "request-1", "access", "refresh", "handle", CancellationToken.None));
        Assert.Equal("INVALID_WORKER_RESPONSE", exception.Code);
    }

    [Fact]
    public async Task AcknowledgeConnection_AcceptsNoContent()
    {
        var handler = new FakeHttpHandler((_, _, _) => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var client = CreateClient(handler);
        await client.AcknowledgeNotionConnectionAsync(Session(), "attempt-1", "verifier-1", CancellationToken.None);
        Assert.EndsWith("/v1/notion/oauth/attempts/attempt-1/ack", handler.Requests[0].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AcknowledgeRefresh_AcceptsNoContent()
    {
        var handler = new FakeHttpHandler((_, _, _) => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var client = CreateClient(handler);
        await client.AcknowledgeNotionRefreshAsync(Session(), "request-1", CancellationToken.None);
        Assert.EndsWith("/v1/notion/tokens/refresh/request-1/ack", handler.Requests[0].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RevokeToken_PostsToRevokeEndpoint()
    {
        var handler = new FakeHttpHandler((_, _, _) => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var client = CreateClient(handler);
        await client.RevokeNotionTokenAsync(Session(), "access-old", "handle-old", CancellationToken.None);
        Assert.EndsWith("/v1/notion/tokens/revoke", handler.Requests[0].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkerError_SurfacesErrorCode()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"code":"ATTEMPT_EXPIRED"}""", HttpStatusCode.Gone));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<OAuthApiException>(() =>
            client.AcknowledgeNotionConnectionAsync(Session(), "attempt-1", "verifier-1", CancellationToken.None));
        Assert.Equal("ATTEMPT_EXPIRED", exception.Code);
        Assert.Equal(410, exception.StatusCode);
    }

    [Fact]
    public async Task WorkerErrorBody_IsRedactedInExceptionDetail()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("""{"code":"INVALID","accessToken":"secret-access","refreshToken":"secret-refresh"}""", HttpStatusCode.BadRequest));
        using var client = CreateClient(handler);
        var exception = await Assert.ThrowsAsync<OAuthApiException>(() =>
            client.AcknowledgeNotionConnectionAsync(Session(), "attempt-1", "verifier-1", CancellationToken.None));
        var detail = exception.Data["detail"] as string ?? "";
        Assert.DoesNotContain("secret-access", detail, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-refresh", detail, StringComparison.Ordinal);
        Assert.Contains("***", detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnconfiguredClient_ThrowsConfigurationError()
    {
        var handler = new FakeHttpHandler((_, _, _) => FakeHttp.Json("{}"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://worker.test/") };
        using var client = new OAuthDesktopClient("cfg-path", "", "", http, requireHttpsConfiguration: true);
        var exception = await Assert.ThrowsAsync<OAuthConfigurationException>(() =>
            client.CreateSessionFromGoogleRefreshTokenAsync("refresh-token", CancellationToken.None));
        Assert.Equal("cfg-path", exception.ConfigurationPath);
    }

    private static string CredentialsJson(string requestId = "request-1") => """
        {"requestId":"request-1","credentials":{"accessToken":"access-new","refreshToken":"refresh-new","workspaceId":"ws-1","workspaceName":"WS","botId":"bot-1","connectionHandle":"handle-new"}}
        """.Replace("request-1", requestId, StringComparison.Ordinal);
}

public sealed class OAuthLogRedactorTests
{
    [Fact]
    public void RedactResponse_MasksKnownSecretProperties()
    {
        var redacted = OAuthLogRedactor.RedactResponse(
            """{"accessToken":"aaa","refreshToken":"bbb","sessionToken":"ccc","safe":"kept"}""");
        Assert.DoesNotContain("aaa", redacted);
        Assert.DoesNotContain("bbb", redacted);
        Assert.DoesNotContain("ccc", redacted);
        Assert.Contains("kept", redacted);
    }

    [Fact]
    public void RedactResponse_MasksPkceMaterial()
    {
        var redacted = OAuthLogRedactor.RedactResponse(
            """{"codeVerifier":"v-1","verifier":"v-2","code":"c-1","connectionHandle":"h-1"}""");
        Assert.DoesNotContain("v-1", redacted);
        Assert.DoesNotContain("v-2", redacted);
        Assert.DoesNotContain("c-1", redacted);
        Assert.DoesNotContain("h-1", redacted);
    }

    [Fact]
    public void RedactResponse_PassesThroughNonJson()
    {
        Assert.Equal("plain text", OAuthLogRedactor.RedactResponse("plain text"));
    }

    [Fact]
    public void Redact_MasksExplicitSecrets()
    {
        var redacted = OAuthLogRedactor.Redact("token=abc123 in URL", "abc123");
        Assert.DoesNotContain("abc123", redacted);
        Assert.Contains("***", redacted);
    }

    [Fact]
    public void Redact_IgnoresEmptySecrets()
    {
        Assert.Equal("unchanged", OAuthLogRedactor.Redact("unchanged", "", null!));
    }
}
