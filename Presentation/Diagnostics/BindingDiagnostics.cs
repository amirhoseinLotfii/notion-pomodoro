namespace NotionPomodoro.Presentation.Diagnostics;

using System.Diagnostics;
using System.IO;
using System.Text;

/// <summary>
/// Captures WPF binding errors into <c>diagnostics/binding.log</c> under the
/// data root so a data-binding mistake is visible in local diagnostics instead
/// of failing silently. Diagnostics must never break the shell: every failure
/// here is swallowed. Installed at most once per process.
/// </summary>
public sealed class BindingDiagnostics : TraceListener
{
    private static readonly object InstallGate = new();
    private static bool _installed;

    private readonly StringBuilder _pending = new();
    private readonly string _logPath;

    private BindingDiagnostics(string logPath)
    {
        _logPath = logPath;
    }

    /// <summary>Installs the listener once. Safe to call from any constructor.</summary>
    public static void Install()
    {
        lock (InstallGate)
        {
            if (_installed)
            {
                return;
            }

            try
            {
                var directory = Path.Combine(AppDataLocations.DataRoot(), "diagnostics");
                Directory.CreateDirectory(directory);
                Trace.Listeners.Add(new BindingDiagnostics(Path.Combine(directory, "binding.log")));
                _installed = true;
            }
            catch
            {
                // Diagnostics are best-effort; never let them break startup.
            }
        }
    }

    public override void Write(string? message)
    {
        if (message is not null)
        {
            _pending.Append(message);
        }
    }

    public override void WriteLine(string? message)
    {
        if (message is not null)
        {
            _pending.Append(message);
        }

        FlushPending();
    }

    public override void WriteLine(object? o) => WriteLine(o?.ToString());

    private void FlushPending()
    {
        try
        {
            File.AppendAllText(_logPath, _pending.ToString() + Environment.NewLine, Encoding.UTF8);
        }
        catch
        {
            // Best-effort only.
        }

        _pending.Clear();
    }
}
