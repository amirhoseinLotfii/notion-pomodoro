using System.IO;
using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Infrastructure.Storage;

/// <summary>
/// Append-style evidence store for sync outcomes (ADR-005). Reuses the
/// encrypted list-file envelope so page identifiers never sit in plaintext,
/// matching the sync queue and assignment cache.
/// </summary>
public sealed class EncryptedSyncEvidenceLog : ISyncEvidenceLog
{
    private const int MaxEntries = 1000;
    private readonly object _gate = new();
    private readonly ProtectedListFile<List<SyncEvidenceEntry>> _file;

    public EncryptedSyncEvidenceLog(IDataProtector dataProtector, string directory)
    {
        ArgumentNullException.ThrowIfNull(dataProtector);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory.CreateDirectory(directory);
        _file = new ProtectedListFile<List<SyncEvidenceEntry>>(
            Path.Combine(directory, "sync-evidence.json"), "sync-evidence", dataProtector);
    }

    public void Record(SyncEvidenceEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_gate)
        {
            var entries = _file.Load() ?? [];
            entries.Add(entry);
            if (entries.Count > MaxEntries)
                entries.RemoveRange(0, entries.Count - MaxEntries);
            _file.Save(entries);
        }
    }
}
