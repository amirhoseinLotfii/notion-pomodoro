using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace NotionPomodoro.Infrastructure.Observability;

internal static class AppActivitySource
{
    public const string Name = "NotionPomodoro";
    public static readonly ActivitySource Instance = new(Name, "1.0.0");
}

public sealed class LangfuseTracing : IDisposable
{
    private readonly TracerProvider? _provider;

    private LangfuseTracing(TracerProvider? provider) => _provider = provider;

    public bool IsEnabled => _provider is not null;

    public static LangfuseTracing TryCreateFromEnvironment()
    {
        var secretKey = Environment.GetEnvironmentVariable("LANGFUSE_SECRET_KEY");
        var projectId = Environment.GetEnvironmentVariable("LANGFUSE_PUBLIC_KEY");
        var baseUrl = Environment.GetEnvironmentVariable("LANGFUSE_BASE_URL");

        if (string.IsNullOrWhiteSpace(secretKey) ||
            string.IsNullOrWhiteSpace(projectId) ||
            !TryCreateEndpoint(baseUrl, out var endpoint) ||
            ContainsHeaderDelimiter(secretKey) ||
            ContainsHeaderDelimiter(projectId))
        {
            return new LangfuseTracing(null);
        }

        var headers = string.Join(",", new[]
        {
            $"Authorization=Bearer {secretKey}",
            $"langfuse-project-id={projectId}",
            "x-langfuse-ingestion-version=4"
        });

        var provider = Sdk.CreateTracerProviderBuilder()
            .SetResourceBuilder(ResourceBuilder.CreateEmpty().AddService("notion-pomodoro"))
            .AddSource(AppActivitySource.Name)
            .AddOtlpExporter(options =>
            {
                options.Endpoint = endpoint;
                options.Protocol = OtlpExportProtocol.HttpProtobuf;
                options.Headers = headers;
                options.TimeoutMilliseconds = 5000;
            })
            .Build();

        return new LangfuseTracing(provider);
    }

    private static bool TryCreateEndpoint(string? baseUrl, out Uri endpoint)
    {
        endpoint = null!;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var parsed) ||
            parsed.Query.Length > 0 || parsed.Fragment.Length > 0 ||
            (parsed.Scheme != Uri.UriSchemeHttps &&
             !(parsed.Scheme == Uri.UriSchemeHttp && parsed.IsLoopback)))
        {
            return false;
        }

        var prefix = parsed.GetLeftPart(UriPartial.Path).TrimEnd('/');
        endpoint = new Uri($"{prefix}/api/public/otel/v1/traces");
        return true;
    }

    private static bool ContainsHeaderDelimiter(string value) =>
        value.Contains(',') || value.Contains('\r') || value.Contains('\n');

    public void Dispose()
    {
        try
        {
            _provider?.Dispose();
        }
        catch (Exception)
        {
            // Telemetry shutdown must not prevent the desktop app from closing.
        }
    }
}
