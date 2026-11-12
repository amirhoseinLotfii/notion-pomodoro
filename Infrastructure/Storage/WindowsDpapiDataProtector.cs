using System.Runtime.InteropServices;
using System.Text;
using NotionPomodoro.Application.Abstractions;

namespace NotionPomodoro.Infrastructure.Storage;

public sealed class WindowsDpapiDataProtector : ITokenProtector, IDataProtector
{
    public string ProtectToken(string token) => Convert.ToBase64String(Transform(Encoding.UTF8.GetBytes(token), protect: true, entropy: null));

    public string UnprotectToken(string? protectedToken) => string.IsNullOrWhiteSpace(protectedToken)
        ? ""
        : Encoding.UTF8.GetString(Transform(Convert.FromBase64String(protectedToken), protect: false, entropy: null));

    public string Protect(string plaintext, string purpose)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        return Convert.ToBase64String(Transform(Encoding.UTF8.GetBytes(plaintext), protect: true, entropy: CreateEntropy(purpose)));
    }

    public string Unprotect(string protectedData, string purpose)
    {
        ArgumentNullException.ThrowIfNull(protectedData);
        return Encoding.UTF8.GetString(Transform(Convert.FromBase64String(protectedData), protect: false, entropy: CreateEntropy(purpose)));
    }

    private static byte[] CreateEntropy(string purpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        return Encoding.UTF8.GetBytes(purpose);
    }

    private static byte[] Transform(byte[] data, bool protect, byte[]? entropy)
    {
        var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
        GCHandle entropyHandle = default;
        var entropyPointer = IntPtr.Zero;
        try
        {
            var input = new DataBlob { Size = data.Length, Data = handle.AddrOfPinnedObject() };
            if (entropy is { Length: > 0 })
            {
                entropyHandle = GCHandle.Alloc(entropy, GCHandleType.Pinned);
                var entropyBlob = new DataBlob { Size = entropy.Length, Data = entropyHandle.AddrOfPinnedObject() };
                entropyPointer = Marshal.AllocHGlobal(Marshal.SizeOf<DataBlob>());
                Marshal.StructureToPtr(entropyBlob, entropyPointer, fDeleteOld: false);
            }

            DataBlob output;
            var ok = protect
                ? CryptProtectData(ref input, "Notion Pomodoro", entropyPointer, IntPtr.Zero, IntPtr.Zero, 0, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, entropyPointer, IntPtr.Zero, IntPtr.Zero, 0, out output);
            if (!ok) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally { LocalFree(output.Data); }
        }
        finally
        {
            if (entropyPointer != IntPtr.Zero) Marshal.FreeHGlobal(entropyPointer);
            if (entropyHandle.IsAllocated) entropyHandle.Free();
            handle.Free();
        }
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
