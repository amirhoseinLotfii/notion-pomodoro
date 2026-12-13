using System.Diagnostics;
using System.Net.Http;

namespace NotionPomodoro.Infrastructure.Observability;

internal sealed class NotionHttpTracingHandler : DelegatingHandler
{
    public NotionHttpTracingHandler(HttpMessageHandler innerHandler) : base(innerHandler)
    {
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var activity = AppActivitySource.Instance.StartActivity(
            "notion.api.request",
            ActivityKind.Client);

        activity?.SetTag("server.address", "api.notion.com");
        activity?.SetTag("http.request.method", request.Method.Method);
        activity?.SetTag(
            "langfuse.observation.input",
            "{\"service\":\"notion\",\"operation\":\"request\",\"payload\":\"[redacted]\"}");

        try
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            activity?.SetTag("http.response.status_code", (int)response.StatusCode);
            activity?.SetTag(
                "langfuse.observation.output",
                $"{{\"status_code\":{(int)response.StatusCode}}}");
            if (!response.IsSuccessStatusCode)
            {
                activity?.SetStatus(ActivityStatusCode.Error);
            }

            return response;
        }
        catch (Exception exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            activity?.SetTag("error.type", exception.GetType().Name);
            activity?.SetTag(
                "langfuse.observation.output",
                $"{{\"error_type\":\"{exception.GetType().Name}\"}}");
            throw;
        }
    }
}
