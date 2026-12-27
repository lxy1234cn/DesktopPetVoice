using DesktopPetVoice.Interop;

namespace DesktopPetVoice.Services;

public static class FocusTracker
{
    public static IntPtr GetForegroundWindow() => NativeMethods.GetForegroundWindow();

    public static uint GetWindowProcessId(IntPtr hwnd)
    {
        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return pid;
    }

    public static bool IsOwnWindow(IntPtr hwnd)
    {
        return hwnd != IntPtr.Zero && GetWindowProcessId(hwnd) == (uint)Environment.ProcessId;
    }
}
