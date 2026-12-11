using System.ComponentModel;
using System.IO;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NotionPomodoro;
using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Infrastructure.Storage;

public sealed class SettingsStore : ISettingsStore
{
    private const int CurrentEnvelopeVersion = 1;
    private const string EnvelopeFormat = "NotionPomodoro.ProtectedJson";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _directory;
    private readonly IDataProtector _dataProtector;

    public string StatePath => Path.Combine(_directory, "timer-state.json");
    private string SettingsPath => Path.Combine(_directory, "settings.json");

    public SettingsStore(IDataProtector dataProtector)
        : this(dataProtector, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotionPomodoro")) { }

    internal SettingsStore(IDataProtector dataProtector, string directory)
    {
        ArgumentNullException.ThrowIfNull(dataProtector);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _dataProtector = dataProtector;
        _directory = directory;
    }

    public UserSettings Load() => LoadProtectedJson<UserSettings>(SettingsPath, "settings") ?? new UserSettings();

    public void Save(UserSettings settings) => SaveProtectedJson(SettingsPath, "settings", settings);

    public void SaveState(TimerState? state)
    {
        SaveProtectedJson(StatePath, "timer-state", state);
    }

    public TimerState? LoadState() => LoadProtectedJson<TimerState>(StatePath, "timer-state");

    private T? LoadProtectedJson<T>(string path, string purpose)
    {
        if (!File.Exists(path)) return default;

        try
        {
            var contents = File.ReadAllText(path);
            if (LooksLikeEnvelope(contents))
            {
                var envelope = JsonSerializer.Deserialize<ProtectedStorageEnvelope>(contents)
                    ?? throw new InvalidDataException("The protected storage envelope is empty.");
                ValidateEnvelope(envelope, purpose);
                var plaintext = _dataProtector.Unprotect(envelope.Payload!, GetProtectionPurpose(purpose, envelope.Version));
                return JsonSerializer.Deserialize<T>(plaintext);
            }

            var legacyValue = JsonSerializer.Deserialize<T>(contents);
            SaveProtectedJson(path, purpose, legacyValue);
            return legacyValue;
        }
        catch (ProtectedStorageException)
        {
            throw;
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            throw new ProtectedStorageException(Path.GetFileName(path), exception);
        }
    }

    private void SaveProtectedJson<T>(string path, string purpose, T value)
    {
        try
        {
            var plaintext = JsonSerializer.Serialize(value, JsonOptions);
            var envelope = new ProtectedStorageEnvelope
            {
                Format = EnvelopeFormat,
                Version = CurrentEnvelopeVersion,
                Purpose = purpose,
                Payload = _dataProtector.Protect(plaintext, GetProtectionPurpose(purpose, CurrentEnvelopeVersion))
            };
            WriteAtomically(path, JsonSerializer.Serialize(envelope, JsonOptions));
        }
        catch (ProtectedStorageException)
        {
            throw;
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            throw new ProtectedStorageException(Path.GetFileName(path), exception);
        }
    }

    private void WriteAtomically(string path, string contents)
    {
        Directory.CreateDirectory(_directory);
        var temporaryPath = Path.Combine(_directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(contents);
            using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
                File.Replace(temporaryPath, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(temporaryPath, path);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
            catch { }
        }
    }

    private static bool LooksLikeEnvelope(string contents)
    {
        using var document = JsonDocument.Parse(contents);
        if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
        return document.RootElement.EnumerateObject().Any(property => property.Name.StartsWith("__", StringComparison.Ordinal));
    }

    private static void ValidateEnvelope(ProtectedStorageEnvelope envelope, string expectedPurpose)
    {
        if (!string.Equals(envelope.Format, EnvelopeFormat, StringComparison.Ordinal))
            throw new InvalidDataException("The local data file has an unsupported format.");
        if (envelope.Version != CurrentEnvelopeVersion)
            throw new InvalidDataException($"The local data file version {envelope.Version} is not supported.");
        if (!string.Equals(envelope.Purpose, expectedPurpose, StringComparison.Ordinal))
            throw new InvalidDataException("The local data file is intended for a different purpose.");
        if (string.IsNullOrWhiteSpace(envelope.Payload))
            throw new InvalidDataException("The protected storage payload is missing.");
    }

    private static string GetProtectionPurpose(string purpose, int version) => $"NotionPomodoro.Storage.{purpose}.v{version}";

    private static bool IsStorageFailure(Exception exception) =>
        exception is IOException
        or InvalidDataException
        or UnauthorizedAccessException
        or SecurityException
        or JsonException
        or FormatException
        or Win32Exception
        or ArgumentException
        or NotSupportedException;

    private sealed class ProtectedStorageEnvelope
    {
        public ProtectedStorageEnvelope() { }

        [JsonPropertyName("__format")]
        public string? Format { get; init; }

        [JsonPropertyName("__version")]
        public int Version { get; init; }

        [JsonPropertyName("__purpose")]
        public string? Purpose { get; init; }

        [JsonPropertyName("__payload")]
        public string? Payload { get; init; }
    }
}
