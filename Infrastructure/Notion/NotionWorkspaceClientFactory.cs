using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Infrastructure.Notion;

public sealed class NotionWorkspaceClientFactory : INotionWorkspaceClientFactory
{
    public INotionWorkspaceClient Create(string token) => new NotionClient(token);
}
