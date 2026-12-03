using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace WheelMenu;

internal static class Program
{
    private const string ElevatedFrom = "--elevated-from";
    private const int ErrorCancelled = 1223;

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            string user = identity.User!.Value;
            bool isAdministrator = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            if (args is [ElevatedFrom, var originalUser] && (originalUser != user || !isAdministrator))
            {
                MessageBox.Show("请使用配置此选项的同一个 Windows 管理员账户启动指尖轮盘。",
                    "无法以管理员身份启动", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string instance = @"Local\FingerWheel." + user;
            var store = new WheelSettingsStore();
            if (!RunInstance(instance, store, isAdministrator, requestElevation: true))
                return;

            var startInfo = new ProcessStartInfo(Environment.ProcessPath
                ?? throw new IOException("找不到指尖轮盘的可执行文件。"))
            {
                UseShellExecute = true,
                Verb = "runas",
                ArgumentList = { ElevatedFrom, user }
            };
            try
            {
                Process.Start(startInfo)?.Dispose();
            }
            catch (Win32Exception error) when (error.NativeErrorCode == ErrorCancelled)
            {
                RunInstance(instance, store, isAdministrator, requestElevation: false);
            }
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "无法启动指尖轮盘", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static bool RunInstance(string instance, WheelSettingsStore store, bool isAdministrator, bool requestElevation)
    {
        string settingsEvent = instance + ".Settings";
        using var singleInstance = OpenInstanceMutex(instance);
        if (singleInstance is null || !TakeOwnership(singleInstance))
        {
            SignalSettings(settingsEvent);
            return false;
        }
        try
        {
            using var showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, settingsEvent);
            var (settings, firstRun, configurationError) = LoadSettings(store);
            if (settings.RunAsAdministrator && requestElevation && !isAdministrator)
                return true;

            using var app = new WheelApplication(showSettings, store, settings, firstRun, configurationError);
            if (settings.RunAsAdministrator && !requestElevation)
                app.Notify("指尖轮盘", "已取消管理员授权，本次以普通权限运行。");
            Application.Run(app);
            return false;
        }
        finally
        {
            singleInstance.ReleaseMutex();
        }
    }

    private static Mutex? OpenInstanceMutex(string name)
    {
        try { return new Mutex(false, name); }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static bool TakeOwnership(Mutex mutex)
    {
        try { return mutex.WaitOne(0); }
        catch (AbandonedMutexException) { return true; }
    }

    private static void SignalSettings(string name)
    {
        try
        {
            using var signal = EventWaitHandle.OpenExisting(name);
            signal.Set();
        }
        catch (Exception error) when (error is WaitHandleCannotBeOpenedException or UnauthorizedAccessException)
        {
            // An elevated instance may only be reachable through its tray icon.
        }
    }

    private static (WheelSettings Settings, bool FirstRun, string? Error) LoadSettings(WheelSettingsStore store)
    {
        try
        {
            var settings = store.Load(out bool firstRun, out string? creationError);
            return (settings, firstRun, creationError is null ? null :
                "无法创建 settings.json。" + Environment.NewLine + creationError);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return (WheelSettings.Default(), false, "读取配置失败，已载入默认轮盘。" + Environment.NewLine + error.Message);
        }
    }
}

internal sealed class WheelApplication : ApplicationContext
{
    private readonly WheelOverlay overlay = new();
    private readonly WheelInput input;
    private readonly NotifyIcon tray;
    private readonly Icon icon;
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripMenuItem pause;
    private readonly RegisteredWaitHandle wake;
    private readonly System.Windows.Forms.Timer wheelFrames = new() { Interval = 16 };
    private readonly System.Windows.Forms.Timer browserFocus = new() { Interval = 120 };
    private readonly WheelSettingsStore settingsStore;
    private WheelSettings settings;
    private SettingsForm? editor;
    private WheelGesture? displayedGesture;
    private (WheelGesture Gesture, WheelSelection Selection)? pendingFrame;
    private (DesktopWindow Source, string Executable, long Deadline)? pendingBrowser;
    private bool paused;

    public WheelApplication(EventWaitHandle showSettings, WheelSettingsStore settingsStore, WheelSettings settings,
        bool firstRun, string? configurationError)
    {
        this.settingsStore = settingsStore;
        this.settings = settings;

        icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? (Icon)SystemIcons.Application.Clone();
        overlay.SetSkin(settings.SkinImage);
        _ = overlay.Handle;
        input = new WheelInput(ResolvePages)
        {
            Button = settings.Button,
            ShowOuterRingByDefault = settings.ShowOuterRingByDefault
        };
        wheelFrames.Tick += (_, _) => DrawWheelFrame();
        browserFocus.Tick += (_, _) => FocusOpenedBrowser();
        input.WheelChanged += (gesture, selection) =>
        {
            if (pendingBrowser is not null)
                StopBrowserFocus();
            pendingFrame = (gesture, selection);
            wheelFrames.Start();
        };
        input.WheelClosed += (gesture, selection) => Post(() => CompleteWheel(gesture, selection));
        input.Clicked += button => Post(() => Run(() => NativeInput.ReplayClick(button)));

        menu.Items.Add("轮盘设置", null, (_, _) => OpenSettings());
        pause = new ToolStripMenuItem("暂停轮盘");
        pause.Click += (_, _) => TogglePause();
        menu.Items.Add(pause);
        menu.Items.Add("重置键盘状态", null, (_, _) => Run(input.ResetKeyboardState));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => ExitThread());
        tray = new NotifyIcon { Icon = icon, Text = "指尖轮盘", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left)
                OpenSettings();
        };

        wake = ThreadPool.RegisterWaitForSingleObject(showSettings, (_, _) => Post(OpenSettings),
            null, Timeout.Infinite, executeOnlyOnce: false);
        if (firstRun || configurationError is not null)
            Post(() =>
            {
                OpenSettings();
                if (configurationError is not null)
                    Notify("轮盘配置", configurationError);
            });
    }

    private void CompleteWheel(WheelGesture gesture, WheelSelection selection)
    {
        if (ReferenceEquals(pendingFrame?.Gesture, gesture))
            pendingFrame = null;
        if (ReferenceEquals(displayedGesture, gesture))
        {
            displayedGesture = null;
            overlay.Clear();
        }
        if (pendingFrame is null && displayedGesture is null)
            wheelFrames.Stop();
        if (selection.Slot < 0 || !gesture.Window.IsForeground)
            return;

        Run(() =>
        {
            if (ActionRunner.Run(gesture.Pages.At(selection.Page)[selection.Slot]) is not { } browser)
                return;
            pendingBrowser = (gesture.Window, browser, Environment.TickCount64 + 1200);
            browserFocus.Start();
        });
    }

    private void FocusOpenedBrowser()
    {
        if (pendingBrowser is { } pending && pending.Source.IsForeground &&
            Environment.TickCount64 < pending.Deadline && !WindowPrograms.TryActivateExecutable(pending.Executable))
            return;
        StopBrowserFocus();
    }

    private void StopBrowserFocus()
    {
        pendingBrowser = null;
        browserFocus.Stop();
    }

    private void DrawWheelFrame()
    {
        if (pendingFrame is not { } frame)
        {
            if (displayedGesture is { } active && !active.Window.IsForeground)
                input.Cancel(active);
            return;
        }

        pendingFrame = null;
        var (gesture, selection) = frame;
        try
        {
            if (!gesture.Window.IsForeground)
            {
                input.Cancel(gesture);
                return;
            }
            if (!input.PrepareDisplay(gesture))
                return;
            displayedGesture = gesture;
            overlay.UpdateWheel(gesture.Placement, gesture.Pages.At(selection.Page), selection, settings.BackgroundTransparency);
        }
        catch (Win32Exception error)
        {
            input.Cancel(gesture);
            Notify("无法显示轮盘", error.Message);
        }
    }

    private WheelPages? ResolvePages(DesktopWindow window)
    {
        if (editor is { IsHandleCreated: true } settingsWindow && WindowPrograms.IsPresented(settingsWindow.Handle))
            return null;

        string? executable = settings.Profiles.Length == 0 && settings.BlockedPrograms.Length == 0
            ? null : WindowPrograms.ExecutablePath(window);
        if (executable is not null && settings.IsBlocked(executable))
            return null;

        var main = new WheelSlots(settings.Actions);
        var profile = executable is null ? null : settings.ForProgram(executable);
        return new WheelPages(main, profile is null ? null : new WheelSlots(profile, settings.Actions));
    }

    private void OpenSettings()
    {
        if (editor is not null)
        {
            if (editor.WindowState == FormWindowState.Minimized)
                editor.WindowState = FormWindowState.Normal;
            WindowPrograms.RevealIfHidden(editor.Handle);
            editor.Activate();
            return;
        }

        input.Cancel();
        editor = new SettingsForm(settings, icon, input.ShortcutCapture, settingsStore);
        editor.FormClosed += (_, _) =>
        {
            if (editor.Saved is { } saved)
            {
                bool restartRequired = settings.RunAsAdministrator != saved.RunAsAdministrator;
                settings = saved;
                input.Button = saved.Button;
                input.ShowOuterRingByDefault = saved.ShowOuterRingByDefault;
                overlay.SetSkin(saved.SkinImage);
                if (restartRequired)
                    tray.ShowBalloonTip(4000, "管理员设置已保存", "退出并重新打开指尖轮盘后生效。", ToolTipIcon.Info);
            }
            editor = null;
        };
        editor.Show();
        editor.Activate();
    }

    private void TogglePause()
    {
        paused = !paused;
        input.Enabled = !paused;
        if (paused)
            input.Cancel();
        pause.Checked = paused;
        pause.Text = paused ? "恢复轮盘" : "暂停轮盘";
        tray.Text = paused ? "指尖轮盘（已暂停）" : "指尖轮盘";
    }

    private void Post(Action action)
    {
        try { overlay.BeginInvoke(action); }
        catch (InvalidOperationException) when (!overlay.IsHandleCreated) { }
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException or ArgumentException)
        {
            Notify("轮盘动作执行失败", error.Message);
        }
    }

    internal void Notify(string title, string text) => tray.ShowBalloonTip(3500, title, text, ToolTipIcon.Warning);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            wake.Unregister(null);
            wheelFrames.Dispose();
            browserFocus.Dispose();
            editor?.Close();
            input.Dispose();
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            overlay.Dispose();
        }
        base.Dispose(disposing);
    }
}
