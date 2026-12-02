using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Text;

namespace WheelMenu;

internal readonly record struct DesktopWindow(nint Handle, uint ProcessId)
{
    public bool IsForeground => this == WindowPrograms.Foreground();
}

internal sealed record RunningProgram(string ExecutablePath, string WindowTitle)
{
    public string DisplayName => $"{Path.GetFileName(ExecutablePath)}  ·  {WindowTitle}";
}

internal sealed record WindowTarget(RunningProgram Program, Rectangle Bounds);

internal static class WindowPrograms
{
    private static readonly HashSet<string> ShellWindowClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"
    };

    public static DesktopWindow Foreground() => Identify(GetForegroundWindow());

    public static bool IsPresented(nint window) =>
        IsWindowVisible(window) && !IsIconic(window) && !IsCloaked(window);

    public static void RevealIfHidden(nint window)
    {
        if (!IsWindowVisible(window))
            ShowWindow(window, 5);
    }

    public static string? ProtocolExecutable(string protocol)
    {
        const uint useProtocolAssociation = 0x1000;
        const uint executableString = 2;
        uint length = 0;
        if (AssocQueryString(useProtocolAssociation, executableString, protocol, "open", null, ref length) != 1 ||
            length is 0 or > 32768)
            return null;

        var path = new StringBuilder((int)length);
        if (AssocQueryString(useProtocolAssociation, executableString, protocol, "open", path, ref length) != 0)
            return null;
        string executable = path.ToString();
        return WheelSettings.IsProgramPath(executable) ? executable : null;
    }

    public static void AllowExecutableForeground(string executable)
    {
        if (FindOpenWindow(executable) is { } window)
            AllowSetForegroundWindow(window.ProcessId);
    }

    public static bool TryActivateExecutable(string executable)
    {
        if (FindOpenWindow(executable) is not { } window)
            return false;
        if (window.IsForeground)
            return true;
        if (IsIconic(window.Handle))
            ShowWindowAsync(window.Handle, 9);
        return SetForegroundWindow(window.Handle);
    }

    private static DesktopWindow? FindOpenWindow(string executable)
    {
        DesktopWindow? result = null;
        EnumWindows((handle, _) =>
        {
            if (!IsCloaked(handle) && ReadProgram(handle) is { } program &&
                WheelSettings.SameProgram(program.ExecutablePath, executable))
                result = Identify(handle);
            return result is null;
        }, 0);
        return result;
    }

    public static string? ExecutablePath(DesktopWindow window)
    {
        string? path = ReadImagePath(window.ProcessId);
        if (!string.Equals(Path.GetFileName(path), "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            return path;

        string? appPath = null;
        EnumChildWindows(window.Handle, (handle, _) =>
        {
            var child = Identify(handle);
            if (child.ProcessId == window.ProcessId || !IsWindowVisible(handle))
                return true;
            appPath = ReadImagePath(child.ProcessId);
            return appPath is null;
        }, 0);
        return appPath ?? path;
    }

    public static RunningProgram[] OpenPrograms()
    {
        var programs = new Dictionary<string, RunningProgram>(StringComparer.OrdinalIgnoreCase);
        EnumWindows((handle, _) =>
        {
            if (ReadProgram(handle) is { } program)
                programs.TryAdd(program.ExecutablePath, program);
            return true;
        }, 0);
        return programs.Values.OrderBy(program => program.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static WindowTarget? At(Point point)
    {
        var location = new NativePoint { X = point.X, Y = point.Y };
        nint front = GetAncestor(WindowFromPoint(location), 2);
        if (Target(front, point) is { } direct)
            return direct;

        // The picker and its owner may be over the target while they are faded out.
        WindowTarget? underneath = null;
        EnumWindows((handle, _) =>
        {
            if (handle != front)
                underneath = Target(handle, point);
            return underneath is null;
        }, 0);
        return underneath;
    }

    private static WindowTarget? Target(nint handle, Point point)
    {
        if (handle == 0 || IsIconic(handle) || IsCloaked(handle))
            return null;

        if (DwmGetWindowAttribute(handle, 9, out WindowRect rect, Marshal.SizeOf<WindowRect>()) != 0 &&
            !GetWindowRect(handle, out rect))
            return null;

        var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return bounds.Contains(point) && ReadProgram(handle) is { } program ? new WindowTarget(program, bounds) : null;
    }

    private static RunningProgram? ReadProgram(nint handle)
    {
        if (!IsWindowVisible(handle))
            return null;

        var window = Identify(handle);
        if (window.ProcessId == 0 || window.ProcessId == Environment.ProcessId)
            return null;

        var title = new StringBuilder(512);
        if (GetWindowText(handle, title, title.Capacity) == 0)
            return null;
        var windowClass = new StringBuilder(128);
        GetClassName(handle, windowClass, windowClass.Capacity);
        if (ShellWindowClasses.Contains(windowClass.ToString()))
            return null;

        return ExecutablePath(window) is { } path && WheelSettings.IsProgramPath(path)
            ? new RunningProgram(path, title.ToString()) : null;
    }

    private static DesktopWindow Identify(nint handle)
    {
        GetWindowThreadProcessId(handle, out uint processId);
        return new DesktopWindow(handle, processId);
    }

    private static bool IsCloaked(nint handle) =>
        DwmGetWindowAttribute(handle, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    private static string? ReadImagePath(uint processId)
    {
        if (processId == 0)
            return null;

        using var process = OpenProcess(0x1000, false, processId);
        if (process.IsInvalid)
            return null;

        int capacity = 1024;
        var path = new StringBuilder(capacity);
        if (QueryFullProcessImageName(process, 0, path, ref capacity))
            return path.ToString();
        if (Marshal.GetLastWin32Error() != 122)
            return null;

        capacity = 32768;
        path.EnsureCapacity(capacity);
        return QueryFullProcessImageName(process, 0, path, ref capacity) ? path.ToString() : null;
    }

    private delegate bool WindowCallback(nint handle, nint data);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint handle);

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(nint handle, int command);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint handle, int command);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(uint flags, uint value, string association, string verb,
        StringBuilder? output, ref uint length);

    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint handle, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowCallback callback, nint data);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(nint parent, WindowCallback callback, nint data);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint handle);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint handle);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint handle, out WindowRect bounds);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint handle, uint attribute, out WindowRect value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint handle, uint attribute, out int value, int size);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint handle, StringBuilder title, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint handle, StringBuilder className, int maxCount);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle handle, uint flags, StringBuilder path, ref int length);
}
