using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NotionPomodoro.Infrastructure.OAuth;

public sealed class OAuthDesktopClient : IDisposable
{
    private const string GoogleAuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string GoogleTokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string NotionAuthorizationEndpoint = "https://api.notion.com/v1/oauth/authorize";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
    private readonly string _workerBaseUrl;
    private readonly string _googleClientId;

    public string ConfigurationPath { get; }

    private OAuthDesktopClient(string configurationPath, string workerBaseUrl, string googleClientId)
    {
        ConfigurationPath = configurationPath;
        _workerBaseUrl = workerBaseUrl.TrimEnd('/') + "/";
        _googleClientId = googleClientId;
    }

    public static OAuthDesktopClient LoadForCurrentUser()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotionPomodoro");
        var path = Path.Combine(directory, "oauth-settings.json");
        Directory.CreateDirectory(directory);
        if (!File.Exists(path))
        {
            File.WriteAllText(path,
                "{\r\n  \"workerBaseUrl\": \"\",\r\n  \"googleDesktopClientId\": \"\"\r\n}\r\n",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        OAuthConfiguration configuration;
        try
        {
            configuration = JsonSerializer.Deserialize<OAuthConfiguration>(File.ReadAllText(path), JsonOptions)
                ?? throw new JsonException();
        }
        catch (JsonException)
        {
            throw new OAuthConfigurationException(path);
        }

        return new OAuthDesktopClient(path, configuration.WorkerBaseUrl ?? "", configuration.GoogleDesktopClientId ?? "");
    }

    public async Task<OAuthPendingConnection> ConnectNotionAsync(
        string? existingGoogleRefreshToken,
        string? existingGoogleSubject,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var googleTokens = await AuthorizeGoogleAsync(
            requestConsent: string.IsNullOrWhiteSpace(existingGoogleRefreshToken),
            cancellationToken: cancellationToken);
        var session = await CreateAppSessionAsync(googleTokens.IdToken, cancellationToken);
        var googleRefreshToken = googleTokens.RefreshToken;
        if (string.IsNullOrWhiteSpace(googleRefreshToken) &&
            string.Equals(existingGoogleSubject, session.GoogleSubject, StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(existingGoogleRefreshToken))
        {
            googleRefreshToken = existingGoogleRefreshToken;
        }
        if (string.IsNullOrWhiteSpace(googleRefreshToken))
            throw new OAuthFlowException("GOOGLE_REFRESH_TOKEN_MISSING");

        var state = CreateRandomValue();
        var verifier = CreateRandomValue();
        var attemptRequest = new
        {
            requestId = Guid.NewGuid().ToString("D"),
            stateHash = await HashBase64UrlAsync(state),
            verifierHash = await HashBase64UrlAsync(verifier)
        };
        using var attemptResponse = await SendWorkerAsync(
            HttpMethod.Post, "v1/notion/oauth/attempts", attemptRequest, session.Token, cancellationToken);
        var attemptRoot = attemptResponse.Document?.RootElement ?? throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
        var attemptId = RequiredString(attemptRoot, "attemptId");
        if (!attemptRoot.TryGetProperty("authorization", out var authorization))
            throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
        var endpoint = new Uri(RequiredString(authorization, "endpoint"), UriKind.Absolute);
        var redirectUri = new Uri(RequiredString(authorization, "redirectUri"), UriKind.Absolute);
        var clientId = RequiredString(authorization, "clientId");
        var expectedRedirectUri = new Uri(new Uri(_workerBaseUrl), "v1/notion/oauth/callback");
        if (endpoint.Scheme != Uri.UriSchemeHttps || endpoint.Host != "api.notion.com" ||
            endpoint.AbsolutePath != "/v1/oauth/authorize" || !string.IsNullOrEmpty(endpoint.Query) ||
            redirectUri != expectedRedirectUri || !string.IsNullOrEmpty(redirectUri.Query) || !string.IsNullOrEmpty(redirectUri.Fragment))
            throw new OAuthFlowException("INVALID_WORKER_RESPONSE");

        var authorizationUrl = BuildUrl(endpoint, new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = redirectUri.AbsoluteUri,
            ["response_type"] = "code",
            ["owner"] = "user",
            ["state"] = state
        });
        OpenSystemBrowser(authorizationUrl);
        var credentials = await WaitForNotionCredentialsAsync(attemptId, verifier, session.Token, cancellationToken);
        return new OAuthPendingConnection(session, googleRefreshToken, attemptId, verifier, credentials);
    }

    public async Task<OAuthSession> CreateSessionFromGoogleRefreshTokenAsync(
        string googleRefreshToken,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var idToken = await RefreshGoogleIdTokenAsync(googleRefreshToken, cancellationToken);
        return await CreateAppSessionAsync(idToken, cancellationToken);
    }

    public async Task<OAuthCredentials> RefreshNotionTokenAsync(
        OAuthSession session,
        string requestId,
        string accessToken,
        string refreshToken,
        string connectionHandle,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var requestBody = new { requestId, accessToken, refreshToken, connectionHandle };
        var deadline = DateTimeOffset.UtcNow.AddMinutes(2);
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var response = await SendWorkerAsync(
                HttpMethod.Post, "v1/notion/tokens/refresh", requestBody, session.Token, cancellationToken, allowAccepted: true);
            if (response.StatusCode == HttpStatusCode.Accepted)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                continue;
            }

            var root = response.Document?.RootElement ?? throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
            if (!root.TryGetProperty("requestId", out var responseRequestId) ||
                !string.Equals(responseRequestId.GetString(), requestId, StringComparison.Ordinal) ||
                !root.TryGetProperty("credentials", out var credentials))
                throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
            return ReadCredentials(credentials);
        }

        throw new OAuthFlowException("REFRESH_PENDING");
    }

    public async Task AcknowledgeNotionConnectionAsync(
        OAuthSession session,
        string attemptId,
        string verifier,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var response = await SendWorkerAsync(
            HttpMethod.Post,
            $"v1/notion/oauth/attempts/{Uri.EscapeDataString(attemptId)}/ack",
            new { verifier },
            session.Token,
            cancellationToken,
            allowNoContent: true);
    }

    public async Task AcknowledgeNotionRefreshAsync(
        OAuthSession session,
        string requestId,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var response = await SendWorkerAsync(
            HttpMethod.Post,
            $"v1/notion/tokens/refresh/{Uri.EscapeDataString(requestId)}/ack",
            null,
            session.Token,
            cancellationToken,
            allowNoContent: true);
    }

    public async Task RevokeNotionTokenAsync(
        OAuthSession session,
        string accessToken,
        string connectionHandle,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var response = await SendWorkerAsync(
            HttpMethod.Post,
            "v1/notion/tokens/revoke",
            new { accessToken, connectionHandle },
            session.Token,
            cancellationToken,
            allowNoContent: true);
    }

    private async Task<GoogleAuthorizationTokens> AuthorizeGoogleAsync(bool requestConsent, CancellationToken cancellationToken)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var redirectUri = $"http://127.0.0.1:{port}";
        var state = CreateRandomValue();
        var verifier = CreateRandomValue();
        var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        var authorizationUrl = BuildUrl(new Uri(GoogleAuthorizationEndpoint), new Dictionary<string, string>
        {
            ["client_id"] = _googleClientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = "openid",
            ["state"] = state,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
            ["access_type"] = "offline",
            ["prompt"] = requestConsent ? "consent select_account" : "select_account"
        });

        OpenSystemBrowser(authorizationUrl);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var code = await WaitForGoogleCodeAsync(listener, port, state, timeout.Token);
        using var response = await _http.PostAsync(
            GoogleTokenEndpoint,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _googleClientId,
                ["code"] = code,
                ["code_verifier"] = verifier,
                ["grant_type"] = "authorization_code",
                ["redirect_uri"] = redirectUri
            }),
            cancellationToken);
        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new OAuthFlowException(GetGoogleTokenExchangeFailureCode(response.StatusCode, content));
        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;
        var idToken = RequiredString(root, "id_token");
        var refreshToken = root.TryGetProperty("refresh_token", out var refreshValue) && refreshValue.ValueKind == JsonValueKind.String
            ? refreshValue.GetString()
            : null;
        return new GoogleAuthorizationTokens(idToken, refreshToken);
    }

    private static string GetGoogleTokenExchangeFailureCode(HttpStatusCode statusCode, string responseBody)
    {
        var errorCode = "EXCHANGE_FAILED";
        string? errorDescription = null;
        try
        {
            using var document = JsonDocument.Parse(responseBody);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.String)
            {
                errorCode = error.GetString() switch
                {
                    "invalid_grant" => "INVALID_GRANT",
                    "invalid_client" => "INVALID_CLIENT",
                    "redirect_uri_mismatch" => "REDIRECT_URI_MISMATCH",
                    "unauthorized_client" => "UNAUTHORIZED_CLIENT",
                    "invalid_request" => "INVALID_REQUEST",
                    "invalid_scope" => "INVALID_SCOPE",
                    "unsupported_grant_type" => "UNSUPPORTED_GRANT_TYPE",
                    _ => "UNKNOWN"
                };
            }
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("error_description", out var description) &&
                description.ValueKind == JsonValueKind.String)
                errorDescription = description.GetString();
        }
        catch (JsonException)
        {
            // Keep the diagnostic safe if the provider response is not JSON.
        }

        var detailCode = errorCode == "INVALID_REQUEST" ? GetSafeGoogleTokenErrorDetail(errorDescription) : null;
        return $"GOOGLE_TOKEN_{errorCode}{(detailCode is null ? "" : $"_{detailCode}")}_HTTP_{(int)statusCode}";
    }

    private static string? GetSafeGoogleTokenErrorDetail(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        var normalized = description.ToLowerInvariant();
        var parameters = new[] { "client_secret", "code_verifier", "redirect_uri", "grant_type", "client_id", "code" };
        foreach (var parameter in parameters)
        {
            if (normalized.Contains("missing", StringComparison.Ordinal) &&
                normalized.Contains(parameter, StringComparison.Ordinal))
                return $"MISSING_{parameter.ToUpperInvariant()}";
            if (normalized.Contains("invalid", StringComparison.Ordinal) &&
                normalized.Contains(parameter, StringComparison.Ordinal))
                return $"INVALID_{parameter.ToUpperInvariant()}";
        }

        if (normalized.Contains("more than once", StringComparison.Ordinal) ||
            normalized.Contains("duplicate", StringComparison.Ordinal))
            return "DUPLICATE_PARAMETER";
        if (normalized.Contains("malformed", StringComparison.Ordinal)) return "MALFORMED_REQUEST";
        if (normalized.Contains("missing", StringComparison.Ordinal)) return "MISSING_PARAMETER";
        if (normalized.Contains("invalid", StringComparison.Ordinal)) return "INVALID_PARAMETER";
        return null;
    }

    private async Task<string> RefreshGoogleIdTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsync(
            GoogleTokenEndpoint,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _googleClientId,
                ["refresh_token"] = refreshToken,
                ["grant_type"] = "refresh_token"
            }),
            cancellationToken);
        if (!response.IsSuccessStatusCode) throw new OAuthFlowException("GOOGLE_REAUTH_REQUIRED");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return RequiredString(document.RootElement, "id_token");
    }

    private async Task<OAuthSession> CreateAppSessionAsync(string idToken, CancellationToken cancellationToken)
    {
        using var response = await SendWorkerAsync(
            HttpMethod.Post, "v1/auth/session", new { googleIdToken = idToken }, null, cancellationToken);
        var root = response.Document?.RootElement ?? throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
        var token = RequiredString(root, "sessionToken");
        var expiresAt = DateTimeOffset.Parse(RequiredString(root, "expiresAt"), System.Globalization.CultureInfo.InvariantCulture);
        var subject = ReadJwtSubject(token);
        return new OAuthSession(token, expiresAt, subject);
    }

    private async Task<OAuthCredentials> WaitForNotionCredentialsAsync(
        string attemptId,
        string verifier,
        string sessionToken,
        CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddMinutes(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var response = await SendWorkerAsync(
                HttpMethod.Post,
                $"v1/notion/oauth/attempts/{Uri.EscapeDataString(attemptId)}/claim",
                new { verifier },
                sessionToken,
                cancellationToken,
                allowAccepted: true);
            if (response.StatusCode == HttpStatusCode.Accepted)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                continue;
            }

            var root = response.Document?.RootElement ?? throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
            if (root.TryGetProperty("status", out var status) && status.GetString() == "PENDING")
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                continue;
            }
            if (root.TryGetProperty("status", out status) && status.GetString() == "READY" &&
                root.TryGetProperty("credentials", out var credentials))
                return ReadCredentials(credentials);
            throw new OAuthFlowException("ATTEMPT_NOT_READY");
        }

        throw new OAuthFlowException("ATTEMPT_EXPIRED");
    }

    private async Task<ApiResponse> SendWorkerAsync(
        HttpMethod method,
        string path,
        object? body,
        string? sessionToken,
        CancellationToken cancellationToken,
        bool allowAccepted = false,
        bool allowNoContent = false)
    {
        using var request = new HttpRequestMessage(method, new Uri(new Uri(_workerBaseUrl), path));
        if (body is not null)
            request.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        if (!string.IsNullOrWhiteSpace(sessionToken))
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sessionToken);

        var response = await _http.SendAsync(request, cancellationToken);
        if (allowNoContent && response.StatusCode == HttpStatusCode.NoContent)
            return new ApiResponse(response.StatusCode, null, response);
        if (allowAccepted && response.StatusCode == HttpStatusCode.Accepted)
            return new ApiResponse(response.StatusCode, null, response);
        if (!response.IsSuccessStatusCode)
        {
            var code = "OAUTH_REQUEST_FAILED";
            try
            {
                using var errorDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                if (errorDocument.RootElement.TryGetProperty("code", out var codeValue) && codeValue.ValueKind == JsonValueKind.String)
                    code = codeValue.GetString() ?? code;
            }
            catch (JsonException) { }
            response.Dispose();
            throw new OAuthApiException((int)response.StatusCode, code);
        }

        try
        {
            var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            return new ApiResponse(response.StatusCode, document, response);
        }
        catch
        {
            response.Dispose();
            throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
        }
    }

    private async Task<string> WaitForGoogleCodeAsync(TcpListener listener, int port, string state, CancellationToken cancellationToken)
    {
        string? authorizationCode = null;
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(cancellationToken);
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
            string? requestLine;
            try { requestLine = await reader.ReadLineAsync(cancellationToken); }
            catch (IOException) { continue; }
            if (string.IsNullOrWhiteSpace(requestLine)) continue;

            var headerBytes = requestLine.Length;
            string? host = null;
            string? header;
            while (!string.IsNullOrEmpty(header = await reader.ReadLineAsync(cancellationToken)))
            {
                headerBytes += header.Length;
                if (headerBytes > 8192) break;
                if (header.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) host = header[5..].Trim();
            }

            var parts = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (headerBytes > 8192 || parts.Length != 3 || parts[0] != "GET" ||
                !string.Equals(host, $"127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase))
            {
                await WriteLoopbackResponseAsync(stream, HttpStatusCode.BadRequest, cancellationToken);
                continue;
            }

            Uri callback;
            try { callback = new Uri($"http://127.0.0.1:{port}{parts[1]}", UriKind.Absolute); }
            catch (UriFormatException)
            {
                await WriteLoopbackResponseAsync(stream, HttpStatusCode.BadRequest, cancellationToken);
                continue;
            }
            if (authorizationCode is not null && callback.AbsolutePath == "/complete" && callback.Query.Length == 0)
            {
                await WriteLoopbackResponseAsync(stream, HttpStatusCode.OK, cancellationToken);
                return authorizationCode;
            }
            if (callback.AbsolutePath != "/")
            {
                await WriteLoopbackResponseAsync(stream, HttpStatusCode.BadRequest, cancellationToken);
                continue;
            }

            var query = ParseQuery(callback.Query);
            if (!query.TryGetValue("state", out var returnedState) || !FixedTimeEquals(state, returnedState ?? ""))
            {
                await WriteLoopbackResponseAsync(stream, HttpStatusCode.BadRequest, cancellationToken);
                continue;
            }
            if (query.TryGetValue("error", out var error) && !string.IsNullOrWhiteSpace(error))
            {
                await WriteLoopbackResponseAsync(stream, HttpStatusCode.OK, cancellationToken);
                throw new OAuthFlowException("GOOGLE_AUTHORIZATION_DENIED");
            }
            if (!query.TryGetValue("code", out var code) || string.IsNullOrWhiteSpace(code))
            {
                await WriteLoopbackResponseAsync(stream, HttpStatusCode.BadRequest, cancellationToken);
                throw new OAuthFlowException("GOOGLE_AUTHORIZATION_FAILED");
            }

            authorizationCode = code;
            await WriteLoopbackRedirectAsync(stream, "/complete", cancellationToken);
        }
    }

    private static async Task WriteLoopbackRedirectAsync(NetworkStream stream, string location, CancellationToken cancellationToken)
    {
        var response = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 303 See Other\r\nLocation: {location}\r\nContent-Length: 0\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(response, cancellationToken);
    }

    private static async Task WriteLoopbackResponseAsync(NetworkStream stream, HttpStatusCode statusCode, CancellationToken cancellationToken)
    {
        var body = Encoding.UTF8.GetBytes("<!doctype html><html><meta charset=\"utf-8\"><title>Notion Pomodoro</title><body>You may return to Notion Pomodoro.</body></html>");
        var reason = statusCode == HttpStatusCode.OK ? "OK" : "Bad Request";
        var header = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {(int)statusCode} {reason}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(body, cancellationToken);
    }

    private static OAuthCredentials ReadCredentials(JsonElement element) => new(
        RequiredString(element, "accessToken"),
        RequiredString(element, "refreshToken"),
        RequiredString(element, "workspaceId"),
        RequiredString(element, "workspaceName"),
        RequiredString(element, "botId"),
        RequiredString(element, "connectionHandle"));

    private static string ReadJwtSubject(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3) throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
        try
        {
            using var payload = JsonDocument.Parse(DecodeBase64Url(parts[1]));
            return RequiredString(payload.RootElement, "sub");
        }
        catch (JsonException)
        {
            throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
        }
        catch (FormatException)
        {
            throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
        }
    }

    private static string RequiredString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
            throw new OAuthFlowException("INVALID_WORKER_RESPONSE");
        return value.GetString()!;
    }

    private static string CreateRandomValue() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .TrimEnd('=')
        .Replace('+', '-')
        .Replace('/', '_');

    private static Task<string> HashBase64UrlAsync(string value)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        var encoded = Convert.ToBase64String(digest).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return Task.FromResult(encoded);
    }

    private static bool FixedTimeEquals(string expected, string actual)
    {
        var left = Encoding.UTF8.GetBytes(expected);
        var right = Encoding.UTF8.GetBytes(actual);
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }

    private static string BuildUrl(Uri endpoint, IReadOnlyDictionary<string, string> values)
    {
        var query = string.Join("&", values.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
        var builder = new UriBuilder(endpoint) { Query = query };
        return builder.Uri.AbsoluteUri;
    }

    private static void OpenSystemBrowser(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private static Dictionary<string, string?> ParseQuery(string query)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            var key = separator < 0 ? pair : pair[..separator];
            var value = separator < 0 ? "" : pair[(separator + 1)..];
            result[Uri.UnescapeDataString(key.Replace('+', ' '))] = Uri.UnescapeDataString(value.Replace('+', ' '));
        }
        return result;
    }

    private static byte[] DecodeBase64Url(string value)
    {
        var normalized = value.Replace('-', '+').Replace('_', '/');
        normalized += (normalized.Length % 4) switch { 2 => "==", 3 => "=", 0 => "", _ => throw new FormatException() };
        return Convert.FromBase64String(normalized);
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_googleClientId) ||
            !Uri.TryCreate(_workerBaseUrl, UriKind.Absolute, out var workerUri) ||
            workerUri.Scheme != Uri.UriSchemeHttps || workerUri.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(workerUri.Query) || !string.IsNullOrEmpty(workerUri.Fragment))
            throw new OAuthConfigurationException(ConfigurationPath);
    }

    public void Dispose() => _http.Dispose();

    private sealed class OAuthConfiguration
    {
        public OAuthConfiguration() { }
        public string? WorkerBaseUrl { get; set; }
        public string? GoogleDesktopClientId { get; set; }
    }

    private sealed record GoogleAuthorizationTokens(string IdToken, string? RefreshToken);

    private sealed class ApiResponse(HttpStatusCode statusCode, JsonDocument? document, HttpResponseMessage response) : IDisposable
    {
        public HttpStatusCode StatusCode { get; } = statusCode;
        public JsonDocument? Document { get; } = document;
        public void Dispose()
        {
            Document?.Dispose();
            response.Dispose();
        }
    }
}

public sealed record OAuthSession(string Token, DateTimeOffset ExpiresAt, string GoogleSubject);

public sealed record OAuthCredentials(
    string AccessToken,
    string RefreshToken,
    string WorkspaceId,
    string WorkspaceName,
    string BotId,
    string ConnectionHandle);

public sealed record OAuthPendingConnection(
    OAuthSession Session,
    string GoogleRefreshToken,
    string AttemptId,
    string Verifier,
    OAuthCredentials Credentials);

public sealed class OAuthConfigurationException(string configurationPath)
    : Exception("OAuth client settings are missing or invalid.")
{
    public string ConfigurationPath { get; } = configurationPath;
}

public sealed class OAuthApiException(int statusCode, string code)
    : Exception($"OAuth API error: {code}")
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
}

public sealed class OAuthFlowException(string code)
    : Exception($"OAuth flow error: {code}")
{
    public string Code { get; } = code;
}
