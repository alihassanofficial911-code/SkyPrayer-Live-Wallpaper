using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SkyPrayerWallpaper.Native;

namespace SkyPrayerWallpaper.Services;

public static class StartupManager
{
    private const string LegacyRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedRunPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string StartupApprovedFolderPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    private const string ValueName = "SkyPrayerWallpaper";
    private const string ShortcutFileName = "SkyPrayerWallpaper.lnk";
    private const string StartMenuSettingsShortcutName = "SkyPrayer Settings.lnk";

    public static string GetStartMenuSettingsShortcutPath()
    {
        var programsDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        return Path.Combine(programsDir, StartMenuSettingsShortcutName);
    }

    public static void EnsureStartMenuSettingsShortcut(string? explicitExePath = null)
    {
        try
        {
            var exePath = string.IsNullOrWhiteSpace(explicitExePath)
                ? Environment.ProcessPath
                : explicitExePath;
            if (string.IsNullOrWhiteSpace(exePath)) return;

            var lnkPath = GetStartMenuSettingsShortcutPath();
            var workDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;
            CreateShortcut(lnkPath, exePath, "--settings", workDir, "SkyPrayer Live Wallpaper Settings");
        }
        catch (Exception ex)
        {
            Logger.LogError("StartupManager.EnsureStartMenuSettingsShortcut", ex);
        }
    }

    public static string GetStartupShortcutPath()
    {
        var startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        return Path.Combine(startupDir, ShortcutFileName);
    }

    public static string? GetLegacyRunKeyValue()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(LegacyRunKeyPath, writable: false);
            return key?.GetValue(ValueName) as string;
        }
        catch (Exception ex)
        {
            Logger.LogError("StartupManager.GetLegacyRunKeyValue", ex);
            return null;
        }
    }

    public static string? GetRegisteredCommand()
    {
        var lnk = GetStartupShortcutPath();
        return File.Exists(lnk) ? lnk : null;
    }

    public static bool IsEnabled()
    {
        try
        {
            var lnk = GetStartupShortcutPath();
            if (!File.Exists(lnk)) return false;

            using var approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedFolderPath, writable: false);
            if (approvedKey?.GetValue(ShortcutFileName) is byte[] bytes && bytes.Length > 0)
            {
                // First byte 0x03 (odd) means disabled in Task Manager Startup tab.
                if ((bytes[0] & 0x01) == 0x01 || bytes[0] == 0x03)
                    return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            Logger.LogError("StartupManager.IsEnabled", ex);
            return false;
        }
    }

    public static void SetEnabled(bool enable, string? explicitExePath = null)
    {
        try
        {
            // Always clean up legacy HKCU\...\Run entry and disabled StartupApproved overrides
            // so Windows uses exactly ONE reliable mechanism (Startup folder .lnk).
            RemoveRegistryValue(LegacyRunKeyPath, ValueName);
            RemoveRegistryValue(StartupApprovedRunPath, ValueName);
            RemoveDisabledApprovalIfPresent(StartupApprovedFolderPath, ShortcutFileName);

            var lnkPath = GetStartupShortcutPath();
            if (enable)
            {
                var exePath = string.IsNullOrWhiteSpace(explicitExePath)
                    ? Environment.ProcessPath
                    : explicitExePath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    var workDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;
                    CreateShortcut(lnkPath, exePath, "--startup", workDir, "SkyPrayer Live Wallpaper");
                    Logger.Log($"StartupManager registered shortcut '{lnkPath}' -> '{exePath} --startup' (cwd='{workDir}').");
                }
            }
            else
            {
                if (File.Exists(lnkPath))
                {
                    File.Delete(lnkPath);
                    Logger.Log($"StartupManager removed shortcut '{lnkPath}'.");
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("StartupManager.SetEnabled", ex);
        }
    }

    private static void RemoveRegistryValue(string subKeyPath, string name)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKeyPath, writable: true);
            key?.DeleteValue(name, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Logger.LogError($"StartupManager.RemoveRegistryValue({subKeyPath}\\{name})", ex);
        }
    }

    private static void RemoveDisabledApprovalIfPresent(string subKeyPath, string name)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKeyPath, writable: true);
            if (key?.GetValue(name) is byte[] bytes && bytes.Length > 0 && ((bytes[0] & 0x01) == 0x01 || bytes[0] == 0x03))
            {
                key.DeleteValue(name, throwOnMissingValue: false);
                Logger.Log($"StartupManager cleared disabled StartupApproved override for '{name}'.");
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"StartupManager.RemoveDisabledApprovalIfPresent({name})", ex);
        }
    }

    private static void CreateShortcut(string lnkPath, string targetPath, string arguments, string workingDirectory, string description)
    {
        var dir = Path.GetDirectoryName(lnkPath);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(lnkPath)) File.Delete(lnkPath);

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell COM ProgID not available.");

        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType)
                ?? throw new InvalidOperationException("Failed to instantiate WScript.Shell.");
            shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                [lnkPath])
                ?? throw new InvalidOperationException("CreateShortcut returned null.");

            var scType = shortcut.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [targetPath]);
            scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, [arguments]);
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, [workingDirectory]);
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, [description]);
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, [$"{targetPath},0"]);
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut))
                Marshal.ReleaseComObject(shortcut);
            if (shell is not null && Marshal.IsComObject(shell))
                Marshal.ReleaseComObject(shell);
        }

        NativeMethods.NotifyShellIconChange();
    }
}
