using System.ComponentModel;
using System.IO;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Infrastructure.Storage;

/// <summary>Encrypted on-disk store shared by the offline cache and sync queue (ADR-002 envelope rules).</summary>
public sealed class ProtectedListFile<T>
{
    private const int CurrentEnvelopeVersion = 1;
    private const string EnvelopeFormat = "NotionPomodoro.ProtectedJson";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;
    private readonly string _purpose;
    private readonly IDataProtector _dataProtector;

    public ProtectedListFile(string path, string purpose, IDataProtector dataProtector)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        _path = path;
        _purpose = purpose;
        _dataProtector = dataProtector;
    }

    public T? Load()
    {
        if (!File.Exists(_path)) return default;
        try
        {
            var contents = File.ReadAllText(_path);
            if (!LooksLikeEnvelope(contents))
                throw new InvalidDataException("The local data file is corrupt or has an unsupported format.");
            var envelope = JsonSerializer.Deserialize<ProtectedStorageEnvelope>(contents)
                ?? throw new InvalidDataException("The protected storage envelope is empty.");
            ValidateEnvelope(envelope);
            var plaintext = _dataProtector.Unprotect(envelope.Payload!, GetProtectionPurpose());
            return JsonSerializer.Deserialize<T>(plaintext);
        }
        catch (Exception exception) when (IsStorageFailure(exception) && exception is not ProtectedStorageException)
        {
            throw new ProtectedStorageException(Path.GetFileName(_path), exception);
        }
        catch (ProtectedStorageException)
        {
            throw;
        }
    }

    public void Save(T value)
    {
        try
        {
            var plaintext = JsonSerializer.Serialize(value, JsonOptions);
            var envelope = new ProtectedStorageEnvelope
            {
                Format = EnvelopeFormat,
                Version = CurrentEnvelopeVersion,
                Purpose = _purpose,
                Payload = _dataProtector.Protect(plaintext, GetProtectionPurpose())
            };
            WriteAtomically(JsonSerializer.Serialize(envelope, JsonOptions));
        }
        catch (Exception exception) when (IsStorageFailure(exception) && exception is not ProtectedStorageException)
        {
            throw new ProtectedStorageException(Path.GetFileName(_path), exception);
        }
        catch (ProtectedStorageException)
        {
            throw;
        }
    }

    public bool Exists => File.Exists(_path);

    public void Delete()
    {
        try
        {
            if (File.Exists(_path)) File.Delete(_path);
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            throw new ProtectedStorageException(Path.GetFileName(_path), exception);
        }
    }

    private string GetProtectionPurpose() => $"NotionPomodoro.Storage.{_purpose}.v{CurrentEnvelopeVersion}";

    private void WriteAtomically(string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporaryPath = Path.Combine(Path.GetDirectoryName(_path)!, $".{Path.GetFileName(_path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(contents);
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(_path))
                File.Replace(temporaryPath, _path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(temporaryPath, _path);
        }
        finally
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
        }
    }

    private static bool LooksLikeEnvelope(string contents)
    {
        try
        {
            using var document = JsonDocument.Parse(contents);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.EnumerateObject().Any(property => property.Name.StartsWith("__", StringComparison.Ordinal));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private void ValidateEnvelope(ProtectedStorageEnvelope envelope)
    {
        if (!string.Equals(envelope.Format, EnvelopeFormat, StringComparison.Ordinal))
            throw new InvalidDataException("The local data file has an unsupported format.");
        if (envelope.Version != CurrentEnvelopeVersion)
            throw new InvalidDataException($"The local data file version {envelope.Version} is not supported.");
        if (!string.Equals(envelope.Purpose, _purpose, StringComparison.Ordinal))
            throw new InvalidDataException("The local data file is intended for a different purpose.");
        if (string.IsNullOrWhiteSpace(envelope.Payload))
            throw new InvalidDataException("The protected storage payload is missing.");
    }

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

public sealed class EncryptedSyncQueue : ISyncQueue
{
    private readonly ProtectedListFile<List<SyncQueueItem>> _file;
    private readonly object _gate = new();

    public EncryptedSyncQueue(IDataProtector dataProtector, string directory)
    {
        ArgumentNullException.ThrowIfNull(dataProtector);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _file = new ProtectedListFile<List<SyncQueueItem>>(
            Path.Combine(directory, "sync-queue.json"), "sync-queue", dataProtector);
    }

    public int Count
    {
        get
        {
            lock (_gate) return ReadAll().Count(item => item.State is not SyncQueueItemState.Confirmed);
        }
    }

    public IReadOnlyList<SyncQueueItem> Pending()
    {
        lock (_gate)
        {
            return ReadAll()
                .Where(item => item.State is SyncQueueItemState.Queued or SyncQueueItemState.ReconciliationRequired)
                .Select(item => item.Copy())
                .ToList();
        }
    }

    public SyncQueueItem Enqueue(SyncQueueItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            var items = ReadAll();
            // ADR-005: the stable OperationId makes enqueue idempotent — a
            // repeated enqueue (retry path, crash between create and ack)
            // updates progress instead of duplicating the event.
            var index = items.FindIndex(existing => string.Equals(existing.OperationId, item.OperationId, StringComparison.Ordinal));
            if (index >= 0) items[index] = item.Copy();
            else items.Add(item.Copy());
            WriteAll(items);
            return item.Copy();
        }
    }

    public void Replace(SyncQueueItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            var items = ReadAll();
            var index = items.FindIndex(existing => string.Equals(existing.OperationId, item.OperationId, StringComparison.Ordinal));
            if (index < 0) throw new InvalidOperationException($"Sync queue item {item.OperationId} is not queued.");
            items[index] = item.Copy();
            WriteAll(items);
        }
    }

    public void Remove(string operationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        lock (_gate)
        {
            var items = ReadAll();
            items.RemoveAll(existing => string.Equals(existing.OperationId, operationId, StringComparison.Ordinal));
            WriteAll(items);
        }
    }

    private List<SyncQueueItem> ReadAll()
    {
        var items = _file.Load();
        if (items is null) return [];
        items.RemoveAll(item => item.State == SyncQueueItemState.Confirmed);
        return items;
    }

    private void WriteAll(List<SyncQueueItem> items) => _file.Save(items);
}

public sealed class EncryptedAssignmentCache : IAssignmentCache
{
    private readonly ProtectedListFile<AssignmentCacheSnapshot> _file;

    public EncryptedAssignmentCache(IDataProtector dataProtector, string directory)
    {
        ArgumentNullException.ThrowIfNull(dataProtector);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _file = new ProtectedListFile<AssignmentCacheSnapshot>(
            Path.Combine(directory, "assignment-cache.json"), "assignment-cache", dataProtector);
    }

    public void Save(AssignmentCacheSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _file.Save(snapshot);
    }

    public AssignmentCacheSnapshot? Load(string googleSubject, string workspaceId)
    {
        var snapshot = _file.Load();
        if (snapshot is null || !snapshot.BelongsTo(googleSubject, workspaceId)) return null;
        return snapshot;
    }

    public void Clear()
    {
        if (_file.Exists) _file.Delete();
    }
}
