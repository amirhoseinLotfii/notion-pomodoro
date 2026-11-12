using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Infrastructure.Notion;

public sealed class NotionWorkspaceClientFactory : INotionWorkspaceClientFactory
{
    public INotionWorkspaceClient Create(string token, Func<CancellationToken, Task<string>>? refreshToken = null) => new NotionClient(token, refreshToken);
}
