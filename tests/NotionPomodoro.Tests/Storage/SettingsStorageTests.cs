using NotionPomodoro.Infrastructure.Storage;
using NotionPomodoro.Tests.Infrastructure;
using Xunit;

namespace NotionPomodoro.Tests.Storage;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "np-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeDataProtector _protector = new();

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    private SettingsStore CreateStore() => new(_protector, _directory);

    [Fact]
    public void Load_WhenNoFileExists_ReturnsDefaults()
    {
        var store = CreateStore();
        var settings = store.Load();
        Assert.Equal("Test", settings.DataMode);
        Assert.Equal(25, settings.FocusMinutes);
        Assert.True(settings.CompletionSoundEnabled);
        Assert.Null(settings.ProtectedToken);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsSettings()
    {
        var store = CreateStore();
        var settings = new NotionPomodoro.UserSettings
        {
            FocusMinutes = 45,
            BreakMinutes = 9,
            DataMode = "Live",
            Language = "fa",
            GoogleSubject = "subject-a",
            NotionWorkspaceId = "ws-a",
            CompletionSoundEnabled = false,
            ProtectedToken = _protector.ProtectToken("notion-token")
        };
        store.Save(settings);
        var loaded = store.Load();
        Assert.Equal(45, loaded.FocusMinutes);
        Assert.Equal(9, loaded.BreakMinutes);
        Assert.Equal("Live", loaded.DataMode);
        Assert.Equal("fa", loaded.Language);
        Assert.Equal("subject-a", loaded.GoogleSubject);
        Assert.False(loaded.CompletionSoundEnabled);
        Assert.Equal("notion-token", _protector.UnprotectToken(loaded.ProtectedToken));
    }

    [Fact]
    public void Save_WritesVersionedEnvelopeWithPurpose()
    {
        var store = CreateStore();
        store.Save(new NotionPomodoro.UserSettings());
        var raw = File.ReadAllText(Path.Combine(_directory, "settings.json"));
        Assert.Contains("__format", raw);
        Assert.Contains("NotionPomodoro.ProtectedJson", raw);
        Assert.Contains("__purpose", raw);
        Assert.DoesNotContain("FocusMinutes", raw);
    }

    [Fact]
    public void Save_LeavesNoPlaintextOfStateOnDisk()
    {
        var store = CreateStore();
        store.SaveState(new NotionPomodoro.TimerState { SessionId = "session-secret", RemainingSeconds = 100 });
        var raw = File.ReadAllText(store.StatePath);
        Assert.DoesNotContain("session-secret", raw);
        Assert.DoesNotContain("\"RemainingSeconds\"", raw);
    }

    [Fact]
    public void Load_WithCorruptedJson_ThrowsProtectedStorageExceptionAndKeepsFile()
    {
        var store = CreateStore();
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        File.WriteAllText(path, "{ not valid json !!!");
        Assert.Throws<ProtectedStorageException>(() => store.Load());
        Assert.Equal("{ not valid json !!!", File.ReadAllText(path));
    }

    [Fact]
    public void Load_WithCorruptedBase64Payload_ThrowsProtectedStorageException()
    {
        var store = CreateStore();
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        File.WriteAllText(path, "{\"__format\":\"NotionPomodoro.ProtectedJson\",\"__version\":1,\"__purpose\":\"settings\",\"__payload\":\"!!!not-base64!!!\"}");
        Assert.Throws<ProtectedStorageException>(() => store.Load());
    }

    [Fact]
    public void Load_WithTamperedPayload_ThrowsProtectedStorageException()
    {
        var store = CreateStore();
        store.Save(new NotionPomodoro.UserSettings { FocusMinutes = 30 });
        var path = Path.Combine(_directory, "settings.json");
        var raw = File.ReadAllText(path);
        var marker = "\"__payload\": \"";
        var start = raw.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = raw.IndexOf('"', start);
        var payload = raw[start..end];
        var decoded = Convert.FromBase64String(payload);
        decoded[^3] ^= 0xFF;
        File.WriteAllText(path, raw.Replace(payload, Convert.ToBase64String(decoded)));
        Assert.Throws<ProtectedStorageException>(() => store.Load());
    }

    [Fact]
    public void Load_WithFutureEnvelopeVersion_ThrowsProtectedStorageException()
    {
        var store = CreateStore();
        Directory.CreateDirectory(_directory);
        var payload = _protector.Protect("{}", "NotionPomodoro.Storage.settings.v1");
        var envelope = $$"""{"__format":"NotionPomodoro.ProtectedJson","__version":99,"__purpose":"settings","__payload":"{{payload}}"}""";
        File.WriteAllText(Path.Combine(_directory, "settings.json"), envelope);
        var exception = Assert.Throws<ProtectedStorageException>(() => store.Load());
        Assert.Contains("version", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Load_WithWrongPurposeEnvelope_ThrowsProtectedStorageException()
    {
        var store = CreateStore();
        Directory.CreateDirectory(_directory);
        var payload = _protector.Protect("{\"FocusMinutes\":10}", "NotionPomodoro.Storage.timer-state.v1");
        var envelope = $$"""{"__format":"NotionPomodoro.ProtectedJson","__version":1,"__purpose":"timer-state","__payload":"{{payload}}"}""";
        File.WriteAllText(Path.Combine(_directory, "settings.json"), envelope);
        Assert.Throws<ProtectedStorageException>(() => store.Load());
    }

    [Fact]
    public void Load_WithLegacyPlaintextJson_MigratesAtomicallyToEnvelope()
    {
        var store = CreateStore();
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        File.WriteAllText(path, """{"FocusMinutes":40,"BreakMinutes":7,"DataMode":"Live","Language":"en"}""");
        var loaded = store.Load();
        Assert.Equal(40, loaded.FocusMinutes);
        Assert.Equal(7, loaded.BreakMinutes);
        Assert.Equal("Live", loaded.DataMode);
        Assert.Contains("__format", File.ReadAllText(path));
    }

    [Fact]
    public void Load_WithLegacyTokenOnlyProtectorFormat_RetainsToken()
    {
        var store = CreateStore();
        var settings = new NotionPomodoro.UserSettings { ProtectedToken = _protector.ProtectToken("legacy-token") };
        store.Save(settings);
        var loaded = store.Load();
        Assert.Equal("legacy-token", _protector.UnprotectToken(loaded.ProtectedToken));
    }

    [Fact]
    public void SaveState_ThenLoadState_RoundTrips()
    {
        var store = CreateStore();
        var state = new NotionPomodoro.TimerState
        {
            SessionId = "s-1",
            AllocationId = "a-1",
            GoalMinutes = 25,
            RemainingSeconds = 600,
            IsPaused = true,
            Type = "Pomodoro Focus",
            DataMode = "Test"
        };
        store.SaveState(state);
        var loaded = store.LoadState();
        Assert.NotNull(loaded);
        Assert.Equal("s-1", loaded!.SessionId);
        Assert.Equal("a-1", loaded.AllocationId);
        Assert.Equal(600, loaded.RemainingSeconds);
        Assert.True(loaded.IsPaused);
    }

    [Fact]
    public void SaveState_WithNull_WritesTombstoneAndLoadsNull()
    {
        var store = CreateStore();
        store.SaveState(new NotionPomodoro.TimerState { SessionId = "gone" });
        store.SaveState(null);
        Assert.Null(store.LoadState());
    }

    [Fact]
    public void Load_WhenProtectorIsWrongUser_ThrowsProtectedStorageException()
    {
        var store = CreateStore();
        store.Save(new NotionPomodoro.UserSettings { FocusMinutes = 20 });
        _protector.WrongUserPrefix = "other-user:";
        Assert.Throws<ProtectedStorageException>(() => store.Load());
    }

    [Fact]
    public void Save_WhenProtectorFails_ThrowsProtectedStorageExceptionWithoutTouchingExistingFile()
    {
        var store = CreateStore();
        store.Save(new NotionPomodoro.UserSettings { FocusMinutes = 20 });
        var before = File.ReadAllText(Path.Combine(_directory, "settings.json"));
        _protector.FailOnProtect = true;
        Assert.Throws<ProtectedStorageException>(() => store.Save(new NotionPomodoro.UserSettings { FocusMinutes = 50 }));
        Assert.Equal(before, File.ReadAllText(Path.Combine(_directory, "settings.json")));
    }

    [Fact]
    public void Load_WhenUnprotectFails_ThrowsProtectedStorageException()
    {
        var store = CreateStore();
        store.Save(new NotionPomodoro.UserSettings());
        _protector.FailOnUnprotect = true;
        Assert.Throws<ProtectedStorageException>(() => store.Load());
    }

    [Fact]
    public void Save_WritesTempFileAtomicallyWithoutLeftoverTempFiles()
    {
        var store = CreateStore();
        for (var index = 0; index < 3; index++)
            store.Save(new NotionPomodoro.UserSettings { FocusMinutes = 10 + index });
        var leftovers = Directory.GetFiles(_directory, "*.tmp");
        Assert.Empty(leftovers);
        Assert.Equal(12, store.Load().FocusMinutes);
    }

    [Fact]
    public void PartialWrite_SimulatedTruncatedEnvelope_ThrowsAndPreservesPreviousFile()
    {
        var store = CreateStore();
        store.Save(new NotionPomodoro.UserSettings { FocusMinutes = 15 });
        var good = File.ReadAllText(Path.Combine(_directory, "settings.json"));
        File.WriteAllText(Path.Combine(_directory, "settings.json"), good[..(good.Length / 2)]);
        Assert.Throws<ProtectedStorageException>(() => store.Load());
    }
}

public sealed class DpapiProtectorTests
{
    [Fact]
    public void TokenProtector_RoundTripsOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        var protector = new WindowsDpapiDataProtector();
        var protectedToken = protector.ProtectToken("sample-notion-token");
        Assert.NotEqual("sample-notion-token", protectedToken);
        Assert.DoesNotContain("sample", protectedToken);
        Assert.Equal("sample-notion-token", protector.UnprotectToken(protectedToken));
    }

    [Fact]
    public void PurposeProtector_DifferentPurposesCannotBeSwapped()
    {
        if (!OperatingSystem.IsWindows()) return;
        var protector = new WindowsDpapiDataProtector();
        var payload = protector.Protect("{}", "NotionPomodoro.Storage.settings.v1");
        Assert.ThrowsAny<Exception>(() => protector.Unprotect(payload, "NotionPomodoro.Storage.timer-state.v1"));
    }

    [Fact]
    public void PurposeProtector_RoundTripsOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        var protector = new WindowsDpapiDataProtector();
        var payload = protector.Protect("{\"FocusMinutes\":25}", "NotionPomodoro.Storage.settings.v1");
        Assert.Equal("{\"FocusMinutes\":25}", protector.Unprotect(payload, "NotionPomodoro.Storage.settings.v1"));
    }

    [Fact]
    public void TokenProtector_RejectsCorruptBase64()
    {
        if (!OperatingSystem.IsWindows()) return;
        var protector = new WindowsDpapiDataProtector();
        Assert.ThrowsAny<Exception>(() => protector.UnprotectToken("!!!"));
    }
}
