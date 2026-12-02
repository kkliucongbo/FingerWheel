using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WheelMenu;

internal sealed record WheelGesture(WheelPlacement Placement, DesktopWindow Window, WheelPages Pages);
internal readonly record struct WheelSelection(WheelPage Page, int Slot, bool OuterRingVisible, PointF PointerOffset = default);

internal sealed class WheelInput : IDisposable
{
    private const int MouseMove = 0x0200;
    private const int MouseWheel = 0x020A;
    private readonly HookCallback mouseCallback;
    private readonly HookCallback keyboardCallback;
    private readonly IntPtr mouseHook;
    private readonly IntPtr keyboardHook;
    private readonly Func<DesktopWindow, WheelPages?> resolvePages;
    private HeldButton? captured;
    private bool swallowEscapeUp;

    public bool Enabled { get; set; } = true;
    public TriggerButton Button { get; set; }
    public bool ShowOuterRingByDefault { get; set; } = true;
    public ShortcutRecorder ShortcutCapture { get; } = new();
    public event Action<WheelGesture, WheelSelection>? WheelChanged;
    public event Action<WheelGesture, WheelSelection>? WheelClosed;
    public event Action<TriggerButton>? Clicked;

    public WheelInput(Func<DesktopWindow, WheelPages?> resolvePages)
    {
        this.resolvePages = resolvePages;
        mouseCallback = OnMouse;
        keyboardCallback = OnKeyboard;
        IntPtr module = GetModuleHandle(null);
        mouseHook = SetWindowsHookEx(14, mouseCallback, module, 0);
        if (mouseHook == IntPtr.Zero)
            throw new Win32Exception();
        keyboardHook = SetWindowsHookEx(13, keyboardCallback, module, 0);
        if (keyboardHook == IntPtr.Zero)
        {
            var error = new Win32Exception();
            UnhookWindowsHookEx(mouseHook);
            throw error;
        }
    }

    public void Cancel(WheelGesture? expected = null)
    {
        if (captured is not { } held || held.Phase == Phase.Cancelled ||
            (expected is not null && !ReferenceEquals(expected, held.Gesture)))
            return;
        bool wasVisible = held.Phase == Phase.Visible;
        held.Phase = Phase.Cancelled;
        if (wasVisible)
            WheelClosed?.Invoke(held.Gesture, held.Selection with { Slot = -1 });
    }

    public void ResetKeyboardState()
    {
        Cancel();
        swallowEscapeUp = false;
        ShortcutCapture.Reset();
        NativeInput.ResetKeyboardState();
    }

    public bool PrepareDisplay(WheelGesture gesture)
    {
        if (captured is not { Phase: Phase.Visible } held || !ReferenceEquals(gesture, held.Gesture))
            return false;
        Point displayCenter = gesture.Placement.Center;
        if (held.Center == displayCenter || !GetCursorPos(out var pointer))
            return true;

        Point origin = held.Center;
        held.Center = displayCenter;
        // Move after the hook returns so Windows has applied the mouse event that opened the wheel.
        if (!SetCursorPos(pointer.X + displayCenter.X - origin.X, pointer.Y + displayCenter.Y - origin.Y))
            held.Center = origin;
        return true;
    }

    private IntPtr OnMouse(int code, IntPtr message, IntPtr data)
    {
        if (code < 0 || (!Enabled && captured is null && !ShortcutCapture.Listening))
            return CallNextHookEx(IntPtr.Zero, code, message, data);

        var mouse = Marshal.PtrToStructure<MouseEvent>(data);
        if (mouse.Extra == NativeInput.ReplayMarker)
            return CallNextHookEx(IntPtr.Zero, code, message, data);

        int id = message.ToInt32();
        Keys mouseKey = id switch
        {
            0x0201 or 0x0202 => Keys.LButton,
            0x0204 or 0x0205 => Keys.RButton,
            0x0207 or 0x0208 => Keys.MButton,
            0x020B or 0x020C => (mouse.MouseData >> 16) == 1 ? Keys.XButton1 : Keys.XButton2,
            _ => Keys.None
        };
        bool down = id is 0x0201 or 0x0204 or 0x0207 or 0x020B;
        if (mouseKey != Keys.None && ShortcutCapture.Listening && ShortcutCapture.Handle(mouseKey, down))
            return new IntPtr(1);
        if (id == MouseWheel && captured is { Phase: Phase.Visible } switching &&
            switching.Gesture.Pages.Scene is not null && switching.Gesture.Window.IsForeground)
        {
            short delta = unchecked((short)(mouse.MouseData >> 16));
            if (delta != 0)
            {
                var page = delta > 0 ? WheelPage.Main : WheelPage.Scene;
                if (switching.Selection.Page != page)
                {
                    switching.Selection = switching.Selection with { Page = page };
                    WheelChanged?.Invoke(switching.Gesture, switching.Selection);
                }
                return new IntPtr(1);
            }
        }
        if (id == MouseMove && captured is { } held && held.Phase != Phase.Cancelled)
        {
            var point = new Point(mouse.X, mouse.Y);
            float scale = held.Gesture.Placement.Scale;
            double distanceSquared = WheelGeometry.DistanceSquared(held.Center, point);
            bool isOpening = held.Phase == Phase.Pending && distanceSquared >= Math.Pow(14 * scale, 2);
            if (isOpening || held.Phase == Phase.Visible)
            {
                held.Phase = Phase.Visible;
                double middleRadius = WheelGeometry.MiddleRadius * scale;
                var offset = new PointF((point.X - held.Center.X) / scale, (point.Y - held.Center.Y) / scale);
                int slot = WheelGeometry.Hit(offset.X, offset.Y);
                var next = held.Selection with
                {
                    Slot = slot,
                    OuterRingVisible = ShowOuterRingByDefault || distanceSquared >= middleRadius * middleRadius,
                    PointerOffset = slot >= 0 ? offset : PointF.Empty
                };
                if (isOpening || next != held.Selection)
                {
                    held.Selection = next;
                    WheelChanged?.Invoke(held.Gesture, next);
                }
            }
        }

        var button = mouseKey switch
        {
            Keys.RButton => TriggerButton.Right,
            Keys.MButton => TriggerButton.Middle,
            Keys.XButton1 => TriggerButton.Back,
            Keys.XButton2 => TriggerButton.Forward,
            _ => (TriggerButton?)null
        };
        if (button.HasValue)
        {
            if (down && Enabled && captured is null && button == Button && !NativeInput.HasModifier())
            {
                DesktopWindow window = WindowPrograms.Foreground();
                if (resolvePages(window) is not { } pages)
                    return CallNextHookEx(IntPtr.Zero, code, message, data);

                var origin = new Point(mouse.X, mouse.Y);
                captured = new HeldButton(button.Value, origin,
                    new WheelGesture(WheelPlacement.At(origin), window, pages));
                return new IntPtr(1);
            }
            if (captured is { } active && button == active.Button)
            {
                if (!down)
                {
                    captured = null;
                    if (active.Phase == Phase.Visible)
                    {
                        int slot = WheelGeometry.Hit(active.Center, new Point(mouse.X, mouse.Y), active.Gesture.Placement.Scale);
                        WheelClosed?.Invoke(active.Gesture, active.Selection with { Slot = slot });
                    }
                    else if (active.Phase == Phase.Pending)
                        Clicked?.Invoke(button.Value);
                }
                return new IntPtr(1);
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private IntPtr OnKeyboard(int code, IntPtr message, IntPtr data)
    {
        if (code < 0 || (!ShortcutCapture.Listening && captured?.Phase != Phase.Visible && !swallowEscapeUp))
            return CallNextHookEx(IntPtr.Zero, code, message, data);

        int id = message.ToInt32();
        Keys key = (Keys)Marshal.ReadInt32(data);
        bool down = id is 0x0100 or 0x0104;
        if (ShortcutCapture.Listening && (down || id is 0x0101 or 0x0105))
        {
            var keyboard = Marshal.PtrToStructure<KeyboardEvent>(data);
            if (keyboard.Extra != NativeInput.ReplayMarker && ShortcutCapture.Handle(key, down))
                return new IntPtr(1);
        }
        if (key == Keys.Escape && (captured?.Phase == Phase.Visible || swallowEscapeUp))
        {
            if (id is 0x0101 or 0x0105 && swallowEscapeUp)
            {
                swallowEscapeUp = false;
                return new IntPtr(1);
            }
            if (down)
            {
                swallowEscapeUp = true;
                Cancel();
                return new IntPtr(1);
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    public void Dispose()
    {
        UnhookWindowsHookEx(mouseHook);
        UnhookWindowsHookEx(keyboardHook);
    }

    private enum Phase { Pending, Visible, Cancelled }

    private sealed class HeldButton(TriggerButton button, Point origin, WheelGesture gesture)
    {
        public TriggerButton Button { get; } = button;
        public WheelGesture Gesture { get; } = gesture;
        public Point Center { get; set; } = origin;
        public Phase Phase { get; set; }
        public WheelSelection Selection { get; set; } = new(gesture.Pages.InitialPage, -1, false);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseEvent
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardEvent
    {
        public uint Key, Scan, Flags, Time;
        public UIntPtr Extra;
    }

    private delegate IntPtr HookCallback(int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookCallback callback, IntPtr module, uint threadId);
    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);
}
