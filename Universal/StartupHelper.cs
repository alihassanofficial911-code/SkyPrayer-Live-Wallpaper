using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SkyPrayerUniversal
{
    public static class AppIconHelper
    {
        public static Icon LoadAppIcon()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("SkyPrayerUniversal.app.ico"))
                {
                    if (stream != null) return new Icon(stream);
                }
            }
            catch { }

            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                return Icon.ExtractAssociatedIcon(exe) ?? SystemIcons.Application;
            }
            catch
            {
                return SystemIcons.Application;
            }
        }
    }

    public static class StartupHelper
    {
        private const string StartupLinkName = "SkyPrayerUniversal.lnk";
        private const string StartMenuLinkName = "SkyPrayer Universal Settings.lnk";

        public static string StartupShortcutPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupLinkName);

        public static string StartMenuShortcutPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), StartMenuLinkName);

        public static void SetStartWithWindows(bool enabled)
        {
            try
            {
                string exePath = GetExePath();
                if (enabled)
                {
                    CreateShortcut(StartupShortcutPath, exePath, "--startup", "SkyPrayer Universal Live Wallpaper");
                }
                else if (File.Exists(StartupShortcutPath))
                {
                    File.Delete(StartupShortcutPath);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to update startup shortcut: " + ex.Message);
            }
        }

        public static void EnsureStartMenuShortcut()
        {
            try
            {
                CreateShortcut(StartMenuShortcutPath, GetExePath(), "--settings", "SkyPrayer Universal Settings");
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to create Start Menu shortcut: " + ex.Message);
            }
        }

        private static string GetExePath()
        {
            return Process.GetCurrentProcess().MainModule.FileName;
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string arguments, string description)
        {
            string dir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            try
            {
                dynamic sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
                sc.TargetPath = targetPath;
                sc.Arguments = arguments;
                sc.WorkingDirectory = Path.GetDirectoryName(targetPath);
                sc.Description = description;
                sc.IconLocation = targetPath + ",0";
                sc.Save();
                Marshal.FinalReleaseComObject(sc);
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
