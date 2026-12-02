using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WheelMenu;

internal static class NativeInput
{
    public static readonly UIntPtr ReplayMarker = new(0x4657484C);

    public static bool HasModifier() => GetAsyncKeyState((int)Keys.ControlKey) < 0 ||
        GetAsyncKeyState((int)Keys.ShiftKey) < 0 || GetAsyncKeyState((int)Keys.Menu) < 0 ||
        GetAsyncKeyState((int)Keys.LWin) < 0 || GetAsyncKeyState((int)Keys.RWin) < 0;

    public static bool IsHeld(Keys key) => GetAsyncKeyState((int)key) < 0 ||
        (key == Keys.LWin && GetAsyncKeyState((int)Keys.RWin) < 0);

    public static void ReplayClick(TriggerButton button)
    {
        Keys key = button switch
        {
            TriggerButton.Right => Keys.RButton,
            TriggerButton.Middle => Keys.MButton,
            TriggerButton.Back => Keys.XButton1,
            TriggerButton.Forward => Keys.XButton2,
            _ => throw new ArgumentOutOfRangeException(nameof(button))
        };
        Send([MouseButton(key, keyUp: false), MouseButton(key, keyUp: true)]);
    }

    public static void SendShortcut(Keys[] keys)
    {
        var inputs = new List<Input>(keys.Length * 2);
        var pressed = new List<Keys>(keys.Length);
        foreach (var key in keys)
        {
            if (IsHeld(key))
                continue;
            inputs.Add(KeyStroke(key, keyUp: false));
            pressed.Add(key);
        }
        for (int i = pressed.Count - 1; i >= 0; i--)
            inputs.Add(KeyStroke(pressed[i], keyUp: true));
        if (inputs.Count > 0)
            Send(inputs.ToArray());
    }

    public static void SendText(string text)
    {
        const uint unicode = 0x0004;
        const int batchSize = 512;
        var inputs = new List<Input>(Math.Min(text.Length, batchSize / 2) * 2);
        // Windows edit controls receive a single carriage return for each line break.
        foreach (char character in text.Replace("\r\n", "\r").Replace('\n', '\r'))
        {
            inputs.Add(Keyboard(0, character, unicode, keyUp: false));
            inputs.Add(Keyboard(0, character, unicode, keyUp: true));
            if (inputs.Count >= batchSize && !char.IsHighSurrogate(character))
            {
                Send(inputs.ToArray());
                inputs.Clear();
            }
        }
        if (inputs.Count > 0)
            Send(inputs.ToArray());
    }

    public static void ResetKeyboardState()
    {
        var releases = new List<Input>();
        for (int code = 8; code <= 254; code++)
        {
            var key = (Keys)code;
            if (GetAsyncKeyState(code) < 0 && ShortcutKeys.ModifierOf(key) == Keys.None && Enum.IsDefined(key))
                releases.Add(Keyboard(key, keyUp: true));
        }

        Keys[] modifiers = [Keys.LShiftKey, Keys.RShiftKey, Keys.LControlKey, Keys.RControlKey,
            Keys.LMenu, Keys.RMenu, Keys.LWin, Keys.RWin];
        foreach (Keys key in modifiers)
            releases.Add(Keyboard(key, keyUp: true));
        Send(releases.ToArray());
    }

    private static Input KeyStroke(Keys key, bool keyUp) => ShortcutKeys.IsMouseButton(key)
        ? MouseButton(key, keyUp) : Keyboard(key, keyUp);

    private static Input MouseButton(Keys key, bool keyUp)
    {
        var (down, up, data) = key switch
        {
            Keys.LButton => (0x0002u, 0x0004u, 0u),
            Keys.RButton => (0x0008u, 0x0010u, 0u),
            Keys.MButton => (0x0020u, 0x0040u, 0u),
            Keys.XButton1 => (0x0080u, 0x0100u, 1u),
            Keys.XButton2 => (0x0080u, 0x0100u, 2u),
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
        return new Input
        {
            Data = new InputData { Mouse = new MouseInput { Flags = keyUp ? up : down, Data = data, Extra = ReplayMarker } }
        };
    }

    private static Input Keyboard(Keys key, bool keyUp)
    {
        bool extended = key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or
            Keys.PageUp or Keys.PageDown or Keys.Insert or Keys.Delete or Keys.LWin or Keys.RWin or
            Keys.RControlKey or Keys.RMenu or Keys.Divide or
            Keys.NumLock or Keys.PrintScreen || (int)key is >= 166 and <= 183;
        return Keyboard((ushort)key, 0, extended ? 1u : 0u, keyUp);
    }

    private static Input Keyboard(ushort key, ushort scan, uint flags, bool keyUp) => new()
    {
        Type = 1,
        Data = new InputData
        {
            Keyboard = new KeyboardInput
            {
                Key = key,
                Scan = scan,
                Flags = flags | (keyUp ? 2u : 0u),
                Extra = ReplayMarker
            }
        }
    };

    private static void Send(Input[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length)
            throw new Win32Exception("Windows 未能发送模拟输入。可检查当前窗口是否以管理员权限运行。");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputData Data; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Key, Scan;
        public uint Flags, Time;
        public UIntPtr Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}
