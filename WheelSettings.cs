using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WheelMenu;

internal enum TriggerButton { Right, Middle, Back, Forward }

internal enum ActionKind { Empty, Shortcut, Open }

internal sealed record WheelAction(string Label, ActionKind Kind, string Value)
{
    public static readonly WheelAction Empty = new("", ActionKind.Empty, "");
}

internal sealed record ProgramWheel(string ExecutablePath, WheelAction[] Actions)
{
    [JsonIgnore]
    public string Name => Path.GetFileName(ExecutablePath);
}

internal enum WheelPage { Main, Scene }

internal sealed record WheelSlots(WheelAction[] Actions)
{
    private readonly WheelAction[]? mainActions;
    public const string MainTitle = "主轮盘";
    public string Title { get; } = MainTitle;
    public bool IsScene => mainActions is not null;

    public WheelSlots(ProgramWheel scene, WheelAction[] mainActions) : this(scene.Actions)
    {
        this.mainActions = mainActions;
        string name = Path.GetFileNameWithoutExtension(scene.Name);
        Title = string.IsNullOrWhiteSpace(name) ? scene.Name : name;
    }

    public bool Inherits(int slot) => mainActions is not null && Actions[slot].Kind == ActionKind.Empty;
    public WheelAction this[int slot] => Inherits(slot) ? mainActions![slot] : Actions[slot];
}

internal sealed record WheelPages(WheelSlots Main, WheelSlots? Scene)
{
    public WheelPage InitialPage => Scene is null ? WheelPage.Main : WheelPage.Scene;
    public WheelSlots At(WheelPage page) => page == WheelPage.Scene ? Scene ?? Main : Main;
}

internal sealed record WheelSettings(TriggerButton Button, WheelAction[] Actions, ProgramWheel[] Profiles,
    string[] BlockedPrograms, bool ShowOuterRingByDefault = true,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] byte[]? SkinImage = null,
    int BackgroundTransparency = WheelSettings.DefaultBackgroundTransparency)
{
    public const int DefaultBackgroundTransparency = 28;
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    public static WheelSettings Default() => new(TriggerButton.Right, ExpandActions(
    [
        new("截图", ActionKind.Shortcut, "Win+Shift+S"),
        new("计算器", ActionKind.Open, "calc.exe"),
        new("前进", ActionKind.Shortcut, "Alt+Right"),
        new("粘贴", ActionKind.Shortcut, "Ctrl+V"),
        new("显示桌面", ActionKind.Shortcut, "Win+D"),
        new("复制", ActionKind.Shortcut, "Ctrl+C"),
        new("后退", ActionKind.Shortcut, "Alt+Left"),
        new("资源管理器", ActionKind.Open, "explorer.exe")
    ]), [], []);

    public static WheelAction[] EmptyWheel() => Enumerable.Repeat(WheelAction.Empty, WheelGeometry.SlotCount).ToArray();

    public ProgramWheel? ForProgram(string path) => Profiles.FirstOrDefault(profile => Paths.Equals(profile.ExecutablePath, path));

    public bool IsBlocked(string path) => BlockedPrograms.Contains(path, Paths);

    public static bool SameProgram(string first, string second) => Paths.Equals(first, second);

    public static bool IsProgramPath(string? path) => !string.IsNullOrWhiteSpace(path) &&
        Path.IsPathFullyQualified(path) && Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase);

    private static WheelAction[] ExpandActions(WheelAction[] actions)
    {
        if (actions.Length == WheelGeometry.SlotCount)
            return actions;
        var expanded = EmptyWheel();
        actions.CopyTo(expanded, 0);
        return expanded;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static WheelSettings Load(out bool firstRun, out string? creationError)
    {
        firstRun = false;
        creationError = null;
        if (File.Exists(FilePath))
            return ReadSettings(File.ReadAllText(FilePath));

        string legacyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FingerWheel", "settings.json");
        string? legacyJson = File.Exists(legacyPath) ? File.ReadAllText(legacyPath) : null;
        firstRun = legacyJson is null;
        WheelSettings settings = legacyJson is null ? Default() : ReadSettings(legacyJson);
        try
        {
            WriteSettings(legacyJson ?? JsonSerializer.Serialize(settings, JsonOptions), overwrite: false);
        }
        catch (IOException) when (File.Exists(FilePath))
        {
            firstRun = false;
            return ReadSettings(File.ReadAllText(FilePath));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            creationError = error.Message;
        }
        return settings;
    }

    private static WheelSettings ReadSettings(string json)
    {
        var settings = JsonSerializer.Deserialize<StoredSettings>(json, JsonOptions);
        if (settings is null || !Enum.IsDefined(settings.Button) || settings.Actions is null ||
            settings.Actions.Length is not (WheelGeometry.InnerSlots or WheelGeometry.TwoRingSlots or WheelGeometry.SlotCount) ||
            !ValidActions(settings.Actions))
            throw new InvalidDataException("设置文件里的轮盘动作无效。");

        ProgramWheel[] profiles = settings.Profiles ?? [];
        var seen = new HashSet<string>(Paths);
        if (profiles.Any(profile => profile is null || !IsProgramPath(profile.ExecutablePath) ||
            !seen.Add(profile.ExecutablePath) ||
            profile.Actions is not { Length: WheelGeometry.TwoRingSlots or WheelGeometry.SlotCount } ||
            !ValidActions(profile.Actions)))
            throw new InvalidDataException("设置文件里的程序轮盘无效。");

        string[] blockedPrograms = settings.BlockedPrograms ?? [];
        seen.Clear();
        if (blockedPrograms.Any(path => !IsProgramPath(path) || !seen.Add(path)))
            throw new InvalidDataException("设置文件里的屏蔽程序无效。");

        WheelAction[] actions = ExpandActions(settings.Actions);
        for (int i = 0; i < profiles.Length; i++)
            profiles[i] = profiles[i] with { Actions = ExpandActions(profiles[i].Actions) };
        return new WheelSettings(settings.Button, actions, profiles, blockedPrograms, settings.ShowOuterRingByDefault ?? true,
            WheelSkin.ReadPayload(settings.SkinImage),
            Math.Clamp(settings.BackgroundTransparency ?? DefaultBackgroundTransparency, 0, 100));
    }

    private static bool ValidActions(WheelAction[] actions) =>
        actions.All(action => action is not null && ActionRunner.Validate(action) is null);

    private sealed record StoredSettings(TriggerButton Button, WheelAction[]? Actions, ProgramWheel[]? Profiles,
        string[]? BlockedPrograms, bool? ShowOuterRingByDefault, JsonElement SkinImage, int? BackgroundTransparency);

    public void Save() => WriteSettings(JsonSerializer.Serialize(this, JsonOptions), overwrite: true);

    private static void WriteSettings(string json, bool overwrite)
    {
        string tempPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, FilePath, overwrite);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }
}

internal static class ActionRunner
{
    public static string? Validate(WheelAction action)
    {
        if (action.Label is null || action.Value is null || !Enum.IsDefined(action.Kind))
            return "动作设置不完整。";
        if (action.Kind == ActionKind.Empty)
            return null;
        if (string.IsNullOrWhiteSpace(action.Label) || action.Label.Length > 24)
            return "请填写动作名称，最多 24 个字符。";
        if (action.Kind == ActionKind.Shortcut && ShortcutKeys.Parse(action.Value) is null)
            return "请点击「捕获…」设置有效的快捷键或鼠标按键。";
        if (action.Kind == ActionKind.Open && string.IsNullOrWhiteSpace(action.Value))
            return "请输入软件、文件、文件夹路径或网页网址。";
        return null;
    }

    public static string? Run(WheelAction action)
    {
        switch (action.Kind)
        {
            case ActionKind.Shortcut:
                NativeInput.SendShortcut(ShortcutKeys.Parse(action.Value) ?? throw new InvalidDataException("快捷键无效。"));
                break;
            case ActionKind.Open:
                string target = Environment.ExpandEnvironmentVariables(action.Value);
                string? browser = Uri.TryCreate(target, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                    ? WindowPrograms.ProtocolExecutable(uri.Scheme) : null;
                if (browser is not null)
                    WindowPrograms.AllowExecutableForeground(browser);
                Process.Start(StartInfoForTarget(target))?.Dispose();
                return browser;
        }
        return null;
    }

    private static ProcessStartInfo StartInfoForTarget(string target)
    {
        if (target.StartsWith(@"\\", StringComparison.Ordinal) &&
            !target.StartsWith(@"\\?\", StringComparison.Ordinal) &&
            !target.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            string networkPath = target.TrimStart('\\');
            string server = networkPath.TrimEnd('\\');
            if (server.Length > 0 && !server.Contains('\\'))
            {
                // A bare server is a File Explorer location rather than a file-system directory.
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                return new ProcessStartInfo(explorer) { ArgumentList = { @"\\" + server } };
            }
            target = @"\\" + networkPath;
        }

        return new ProcessStartInfo(target) { UseShellExecute = true };
    }
}
