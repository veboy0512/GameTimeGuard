using System.Diagnostics;
using System.Text;
using GameTimeGuard.Interop;

namespace GameTimeGuard.Services;

public sealed record ForegroundWindowInfo(
    IntPtr Handle,
    int ProcessId,
    string ProcessName,
    string? ExecutablePath,
    string WindowTitle);

public static class ForegroundWindowService
{
    public static ForegroundWindowInfo? GetForeground()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid <= 0) return null;

        var title = NativeMethods.ReadWindowTitle(hwnd);
        var name = GetProcessName(pid);
        var path = NativeMethods.TryGetProcessPath(pid);

        // UWP / Xbox games are often hosted by ApplicationFrameHost. The real
        // game process owns a child window, so resolve that process instead.
        if (name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) &&
            TryFindHostedProcess(hwnd, pid, out var hostedPid, out var hostedName, out var hostedPath))
        {
            pid = hostedPid;
            name = hostedName;
            path = hostedPath;
            var hostedTitle = NativeMethods.ReadWindowTitle(hwnd);
            if (!string.IsNullOrWhiteSpace(hostedTitle)) title = hostedTitle;
        }

        return new ForegroundWindowInfo(hwnd, pid, name, path, title);
    }

    public static string GetProcessName(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool TryFindHostedProcess(
        IntPtr frame,
        int hostPid,
        out int pid,
        out string name,
        out string? path)
    {
        var found = false;
        var foundPid = 0;
        var foundName = string.Empty;
        string? foundPath = null;

        bool Callback(IntPtr child, IntPtr lParam)
        {
            if (!NativeMethods.IsWindowVisible(child)) return true;
            _ = NativeMethods.GetWindowThreadProcessId(child, out var childPid);
            if (childPid <= 0 || childPid == hostPid) return true;

            var childName = GetProcessName(childPid);
            if (string.IsNullOrWhiteSpace(childName) ||
                childName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            foundPid = childPid;
            foundName = childName;
            foundPath = NativeMethods.TryGetProcessPath(childPid);
            found = true;
            return false;
        }

        _ = NativeMethods.EnumChildWindows(frame, Callback, IntPtr.Zero);
        pid = foundPid;
        name = foundName;
        path = foundPath;
        return found;
    }
}
