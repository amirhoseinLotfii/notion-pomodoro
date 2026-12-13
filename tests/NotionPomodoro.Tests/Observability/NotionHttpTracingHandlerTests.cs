using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using NotionPomodoro.Infrastructure.Observability;
using Xunit;

namespace NotionPomodoro.Tests.Observability;

public sealed class NotionHttpTracingHandlerTests
{
    [Fact]
    public async Task SendAsync_RecordsSafeMetadataWithoutRequestData()
    {
        Activity? stoppedActivity = null;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "NotionPomodoro",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => stoppedActivity = activity
        };
        ActivitySource.AddActivityListener(listener);

        using var handler = new NotionHttpTracingHandler(new StubHttpHandler(HttpStatusCode.OK));
        using var client = new HttpClient(handler);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://api.notion.com/v1/pages/private-page-id?cursor=private-cursor")
        {
            Content = new StringContent("private task title")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "private-token");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(stoppedActivity);
        Assert.Equal("notion.api.request", stoppedActivity!.DisplayName);
        Assert.Equal(ActivityStatusCode.Unset, stoppedActivity.Status);

        var tags = stoppedActivity.TagObjects.ToDictionary(tag => tag.Key, tag => tag.Value?.ToString());
        Assert.Equal("api.notion.com", tags["server.address"]);
        Assert.Equal("POST", tags["http.request.method"]);
        Assert.Equal("200", tags["http.response.status_code"]);
        Assert.Equal(
            "{\"service\":\"notion\",\"operation\":\"request\",\"payload\":\"[redacted]\"}",
            tags["langfuse.observation.input"]);
        Assert.Equal("{\"status_code\":200}", tags["langfuse.observation.output"]);

        var serializedTags = string.Join(" ", tags.Values);
        Assert.DoesNotContain("private-page-id", serializedTags, StringComparison.Ordinal);
        Assert.DoesNotContain("private-cursor", serializedTags, StringComparison.Ordinal);
        Assert.DoesNotContain("private task title", serializedTags, StringComparison.Ordinal);
        Assert.DoesNotContain("private-token", serializedTags, StringComparison.Ordinal);
    }

    private sealed class StubHttpHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(statusCode));
    }
}
