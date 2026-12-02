using Microsoft.Win32;
using System.Security;

namespace WheelMenu;

internal static class StartupRegistration
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "FingerWheel";

    public static bool IsEnabled => Read() is not null;

    public static void SaveWithStartup(bool enabled, Action saveSettings)
    {
        string executable = Environment.ProcessPath ?? throw new IOException("找不到指尖轮盘的可执行文件。");
        Entry? next = enabled ? new Entry($"\"{executable}\"", RegistryValueKind.String) : null;
        Entry? previous;
        try
        {
            previous = Read();
            Write(next);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            throw new IOException("无法更新 Windows 开机启动设置。" + Environment.NewLine + error.Message, error);
        }
        try
        {
            saveSettings();
        }
        catch (Exception saveError) when (saveError is IOException or UnauthorizedAccessException)
        {
            try
            {
                if (Read() == next)
                    Write(previous);
            }
            catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException or SecurityException)
            {
                throw new IOException($"配置保存失败，且无法恢复原开机启动设置。{Environment.NewLine}{saveError.Message}{Environment.NewLine}{restoreError.Message}", saveError);
            }
            throw;
        }
    }

    private static Entry? Read()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunPath);
        return run?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string command
            ? new Entry(command, run.GetValueKind(Name)) : null;
    }

    private static void Write(Entry? entry)
    {
        if (entry is null)
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunPath, writable: true);
            run?.DeleteValue(Name, throwOnMissingValue: false);
            return;
        }

        using var writable = Registry.CurrentUser.CreateSubKey(RunPath, writable: true)
            ?? throw new IOException("无法打开 Windows 开机启动设置。");
        writable.SetValue(Name, entry.Command, entry.Kind);
    }

    private sealed record Entry(string Command, RegistryValueKind Kind);
}
