namespace NotionPomodoro.Application.Abstractions;

public interface IDataProtector
{
    string Protect(string plaintext, string purpose);
    string Unprotect(string protectedData, string purpose);
}
