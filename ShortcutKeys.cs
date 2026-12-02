namespace WheelMenu;

internal static class ShortcutKeys
{
    private static readonly Dictionary<string, Keys> Modifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ctrl"] = Keys.ControlKey, ["Shift"] = Keys.ShiftKey,
        ["Alt"] = Keys.Menu, ["Win"] = Keys.LWin
    };

    private static readonly Dictionary<Keys, string> MouseNames = new()
    {
        [Keys.LButton] = "鼠标左键", [Keys.RButton] = "鼠标右键", [Keys.MButton] = "鼠标中键",
        [Keys.XButton1] = "鼠标后退侧键", [Keys.XButton2] = "鼠标前进侧键"
    };

    public static bool IsMouseButton(Keys key) => MouseNames.ContainsKey(key);

    public static Keys ModifierOf(Keys key) => key switch
    {
        Keys.ControlKey or Keys.LControlKey or Keys.RControlKey => Keys.ControlKey,
        Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey => Keys.ShiftKey,
        Keys.Menu or Keys.LMenu or Keys.RMenu => Keys.Menu,
        Keys.LWin or Keys.RWin => Keys.LWin,
        _ => Keys.None
    };

    public static bool IsMainKey(Keys key) => IsMouseButton(key) ||
        ((int)key is >= 8 and <= 254 && key != Keys.Apps && ModifierOf(key) == Keys.None && Enum.IsDefined(key));

    public static Keys[]? Parse(string value)
    {
        string[] parts = value.Split('+', StringSplitOptions.TrimEntries);
        var keys = new List<Keys>(parts.Length);
        foreach (string modifier in parts[..^1])
        {
            if (!Modifiers.TryGetValue(modifier, out var key) || keys.Contains(key))
                return null;
            keys.Add(key);
        }

        string last = parts[^1];
        Keys main = MouseNames.FirstOrDefault(pair => pair.Value == last).Key;
        if (main == Keys.None)
        {
            if (last.Length == 1 && char.IsAsciiDigit(last[0]))
                last = "D" + last;
            if (last.Length == 0 || !char.IsAsciiLetter(last[0]) || last.Any(c => !char.IsAsciiLetterOrDigit(c)) ||
                !Enum.TryParse(last, ignoreCase: true, out main) || !IsMainKey(main))
                return null;
        }
        keys.Add(main);
        return keys.ToArray();
    }

    public static string Format(Keys key, Func<Keys, bool> isModifierHeld)
    {
        var parts = Modifiers.Where(pair => isModifierHeld(pair.Value)).Select(pair => pair.Key).ToList();
        string name = key switch
        {
            >= Keys.D0 and <= Keys.D9 => ((int)key - (int)Keys.D0).ToString(),
            Keys.Return => "Enter",
            _ => MouseNames.TryGetValue(key, out string? mouseName) ? mouseName : key.ToString()
        };
        parts.Add(name);
        return string.Join("+", parts);
    }
}

internal sealed class ShortcutRecorder
{
    private readonly HashSet<Keys> swallowed = [];
    private readonly HashSet<Keys> modifiers = [];
    private nint window;
    private Action<string?>? completed;

    public bool Listening => completed is not null || swallowed.Count != 0;

    public void Start(nint dialog, Action<string?> callback)
    {
        window = dialog;
        completed = callback;
        modifiers.Clear();
    }

    public void Stop(nint dialog)
    {
        if (window != dialog)
            return;
        window = 0;
        completed = null;
        modifiers.Clear();
    }

    public void Reset()
    {
        var notify = completed;
        Stop(window);
        swallowed.RemoveWhere(key => !ShortcutKeys.IsMouseButton(key));
        notify?.Invoke(null);
    }

    public bool Handle(Keys key, bool down)
    {
        if (!down)
        {
            modifiers.Remove(key);
            return swallowed.Remove(key);
        }
        if (swallowed.Contains(key))
            return true;
        if (completed is not { } notify || WindowPrograms.Foreground().Handle != window)
            return false;

        swallowed.Add(key);
        if (ShortcutKeys.ModifierOf(key) != Keys.None)
        {
            modifiers.Add(key);
            return true;
        }
        if (!ShortcutKeys.IsMainKey(key))
            return true;

        string value = ShortcutKeys.Format(key, modifier =>
            modifiers.Any(pressed => ShortcutKeys.ModifierOf(pressed) == modifier) || NativeInput.IsHeld(modifier));
        Stop(window);
        notify(key == Keys.Escape && !value.Contains('+') ? null : value);
        return true;
    }
}
