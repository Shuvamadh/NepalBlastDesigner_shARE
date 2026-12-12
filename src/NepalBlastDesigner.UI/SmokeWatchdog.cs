#if SMOKES
using System.Runtime.InteropServices;
using System.Text;

namespace NepalBlastDesigner.UI;

/// <summary>
/// INF-31: turns a stalled UI smoke into a failure that says where it stopped. A smoke that hangs on a modal
/// dialog never returns, and a MessageBox is a native window that Application.OpenForms does not list, so the
/// watchdog reports the last phase the smoke reached and every visible top-level window of this process
/// (caption and the text of its static controls, which is where a MessageBox keeps its message).
/// </summary>
internal sealed class SmokeWatchdog : IDisposable
{
    private readonly string _name;
    private readonly System.Threading.Timer _timer;
    private volatile string _phase = "start";

    public SmokeWatchdog(string name, int timeoutMs = 120_000)
    {
        _name = name;
        _timer = new System.Threading.Timer(_ => Fire(timeoutMs), null, timeoutMs, Timeout.Infinite);
    }

    /// <summary>Records the phase the smoke has reached; printed only when the watchdog fires.</summary>
    public void Phase(string phase) => _phase = phase;

    public void Dispose() => _timer.Dispose();

    private void Fire(int timeoutMs)
    {
        Console.Error.WriteLine($"{_name} smoke failed: timed out after {timeoutMs / 1000} s in phase '{_phase}'.");
        foreach (string window in DescribeProcessWindows())
            Console.Error.WriteLine("  open window: " + window);
        Console.Error.Flush();
        Environment.Exit(3);
    }

    internal static List<string> DescribeProcessWindows()
    {
        List<string> found = [];
        uint pid = (uint)Environment.ProcessId;
        EnumWindows((hwnd, _) =>
        {
            if (GetWindowThreadProcessId(hwnd, out uint owner) == 0) return true; // no owner: not our window
            if (owner != pid || !IsWindowVisible(hwnd)) return true;
            StringBuilder text = new();
            EnumChildWindows(hwnd, (child, _) =>
            {
                if (ClassOf(child) == "Static" && TextOf(child) is { Length: > 0 } t) text.Append(" | ").Append(t.Replace('\n', ' '));
                return true;
            }, IntPtr.Zero);
            found.Add($"[{ClassOf(hwnd)}] '{TextOf(hwnd)}'{text}");
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static string TextOf(IntPtr hwnd)
    {
        StringBuilder sb = new(512);
        _ = GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string ClassOf(IntPtr hwnd)
    {
        StringBuilder sb = new(256);
        _ = GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
#pragma warning disable CA1838 // smoke-only diagnostics; a StringBuilder buffer is fine here
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
#pragma warning restore CA1838
}
#endif
