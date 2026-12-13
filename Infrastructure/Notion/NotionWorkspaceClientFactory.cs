using System.Net.Http;
using NotionPomodoro.Application.Abstractions;
using NotionPomodoro.Infrastructure.Observability;

namespace NotionPomodoro.Infrastructure.Notion;

public sealed class NotionWorkspaceClientFactory : INotionWorkspaceClientFactory
{
    public INotionWorkspaceClient Create(
        string token,
        NotionWorkspaceManifest manifest,
        Func<CancellationToken, Task<string>>? refreshToken = null) =>
        new NotionClient(
            token,
            new HttpClient(new NotionHttpTracingHandler(new HttpClientHandler()))
            {
                BaseAddress = new Uri("https://api.notion.com/v1/")
            },
            manifest,
            refreshToken);
}
