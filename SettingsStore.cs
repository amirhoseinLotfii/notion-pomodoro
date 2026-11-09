using System.Runtime.InteropServices;
using System.IO;
using System.Security;
using System.Text;
using System.Text.Json;

namespace NotionPomodoro;

public sealed class SettingsStore
{
    private readonly string _directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotionPomodoro");
    private string SettingsPath => Path.Combine(_directory, "settings.json");
    public string StatePath => Path.Combine(_directory, "timer-state.json");

    public UserSettings Load()
    {
        if (!File.Exists(SettingsPath)) return new UserSettings();
        try { return JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(SettingsPath)) ?? new UserSettings(); }
        catch { return new UserSettings(); }
    }

    public void Save(UserSettings settings)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void SaveState(TimerState? state)
    {
        Directory.CreateDirectory(_directory);
        if (state is null)
        {
            if (File.Exists(StatePath)) File.Delete(StatePath);
            return;
        }
        File.WriteAllText(StatePath, JsonSerializer.Serialize(state));
    }

    public TimerState? LoadState()
    {
        if (!File.Exists(StatePath)) return null;
        try { return JsonSerializer.Deserialize<TimerState>(File.ReadAllText(StatePath)); }
        catch { return null; }
    }

    public static string ProtectToken(string token) => Convert.ToBase64String(Protect(Encoding.UTF8.GetBytes(token)));
    public static string UnprotectToken(string? protectedToken) => string.IsNullOrWhiteSpace(protectedToken)
        ? ""
        : Encoding.UTF8.GetString(Unprotect(Convert.FromBase64String(protectedToken)));

    private static byte[] Protect(byte[] data) => Transform(data, protect: true);
    private static byte[] Unprotect(byte[] data) => Transform(data, protect: false);

    private static byte[] Transform(byte[] data, bool protect)
    {
        var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var input = new DataBlob { Size = data.Length, Data = handle.AddrOfPinnedObject() };
            DataBlob output;
            var ok = protect
                ? CryptProtectData(ref input, "Notion Pomodoro", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out output);
            if (!ok) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally { LocalFree(output.Data); }
        }
        finally { handle.Free(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob input, string description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out DataBlob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
