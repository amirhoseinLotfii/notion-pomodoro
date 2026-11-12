namespace NotionPomodoro.Application.Abstractions;

public interface ITokenProtector
{
    string ProtectToken(string token);
    string UnprotectToken(string? protectedToken);
}
