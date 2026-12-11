using System.IO;

namespace NotionPomodoro.Infrastructure.Storage;

public sealed class ProtectedStorageException : IOException
{
    public ProtectedStorageException(string fileName, Exception innerException)
        : base($"The local data file '{fileName}' could not be safely read or protected. Its original contents, if present, were left untouched. Reason: {innerException.Message}", innerException)
    {
    }
}
