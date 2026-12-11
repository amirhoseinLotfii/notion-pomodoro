using System.Net;
using System.Text;

namespace NotionPomodoro.Tests.Infrastructure;

/// <summary>Manual clock for timer tests. Advances monotonic timestamps and wall clock independently.</summary>
public sealed class FakeTimeProvider : TimeProvider
{
    private long _timestamp = DateTimeOffset.UnixEpoch.UtcTicks;
    private DateTimeOffset _utcNow = new(2026, 11, 15, 8, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan duration)
    {
        Interlocked.Add(ref _timestamp, duration.Ticks);
        _utcNow += duration;
    }

    public void JumpClock(TimeSpan duration) => _utcNow += duration;

    public void SetUtcNow(DateTimeOffset value) => _utcNow = value;

    public DateTimeOffset UtcNow => _utcNow;
}

/// <summary>Reversible stand-in for DPAPI so storage logic can be exercised on any OS.</summary>
public sealed class FakeDataProtector : NotionPomodoro.Application.Abstractions.IDataProtector, NotionPomodoro.Application.Abstractions.ITokenProtector
{
    public bool FailOnProtect { get; set; }
    public bool FailOnUnprotect { get; set; }
    public string WrongUserPrefix { get; set; } = "";

    public string Protect(string plaintext, string purpose)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        if (FailOnProtect) throw new System.ComponentModel.Win32Exception(13, "simulated DPAPI failure");
        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{WrongUserPrefix}protected:{purpose}:{plaintext}"));
    }

    public string Unprotect(string protectedData, string purpose)
    {
        ArgumentNullException.ThrowIfNull(protectedData);
        if (FailOnUnprotect) throw new System.ComponentModel.Win32Exception(13, "simulated DPAPI failure");
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(protectedData));
        var prefix = $"{WrongUserPrefix}protected:{purpose}:";
        if (!decoded.StartsWith(prefix, StringComparison.Ordinal))
            throw new System.ComponentModel.Win32Exception(13, "simulated wrong-purpose decrypt");
        return decoded[prefix.Length..];
    }

    public string ProtectToken(string token) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{WrongUserPrefix}token:{token}"));

    public string UnprotectToken(string? protectedToken)
    {
        if (string.IsNullOrWhiteSpace(protectedToken)) return "";
        if (FailOnUnprotect) throw new System.ComponentModel.Win32Exception(13, "simulated DPAPI failure");
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(protectedToken));
        var prefix = $"{WrongUserPrefix}token:";
        if (!decoded.StartsWith(prefix, StringComparison.Ordinal))
            throw new System.ComponentModel.Win32Exception(13, "simulated wrong-user decrypt");
        return decoded[prefix.Length..];
    }
}

public sealed record RecordedRequest(HttpMethod Method, string Path, string Body, string? Authorization, System.Net.Http.Headers.HttpRequestHeaders Headers);

/// <summary>Scriptable HTTP handler recording every request for Notion/Worker mocks.</summary>
public sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> _respond;
    private readonly Queue<Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>>> _scripted = new();
    private readonly List<RecordedRequest> _requests = [];

    public FakeHttpHandler(Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> respond) => _respond = respond;

    public FakeHttpHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond)
        : this((request, body, _) => Task.FromResult(respond(request, body))) { }

    public FakeHttpHandler(Func<HttpRequestMessage, string, CancellationToken, HttpResponseMessage> respond)
        : this((request, body, ct) => Task.FromResult(respond(request, body, ct))) { }

    public IReadOnlyList<RecordedRequest> Requests => _requests;

    public void Enqueue(HttpResponseMessage response) => _scripted.Enqueue((_, _, _) => Task.FromResult(response));

    public void Enqueue(Exception exception) => _scripted.Enqueue((_, _, _) => Task.FromException<HttpResponseMessage>(exception));

    public void Enqueue(Func<HttpResponseMessage> factory) => _scripted.Enqueue((_, _, _) => Task.FromResult(factory()));

    public int RequestCount => _requests.Count;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        _requests.Add(new RecordedRequest(
            request.Method,
            request.RequestUri?.AbsolutePath ?? "",
            body,
            request.Headers.Authorization?.Parameter,
            request.Headers));
        if (_scripted.Count > 0) return await _scripted.Dequeue()(request, body, cancellationToken);
        return await _respond(request, body, cancellationToken);
    }
}

public static class FakeHttp
{
    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, new System.Net.Http.Headers.MediaTypeHeaderValue("application/json"))
        };
        return response;
    }

    public static HttpResponseMessage Empty() => Json("{}");
}
