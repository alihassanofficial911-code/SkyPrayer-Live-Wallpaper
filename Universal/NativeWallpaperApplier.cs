using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace SkyPrayerUniversal
{
    /// <summary>
    /// Applies wallpapers natively via Windows SystemParametersInfo (SPI_SETDESKWALLPAPER).
    /// Zero WorkerW hacks, zero WebView2, zero black screens on Windows 7 SP1, 8, 8.1, 10, and 11.
    /// </summary>
    public static class NativeWallpaperApplier
    {
        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPI_GETDESKWALLPAPER = 0x0073;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDCHANGE = 0x02;

        private static bool _useSlotA = true;
        private static readonly object ApplySync = new object();

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, StringBuilder lpvParam, int fuWinIni);

        public static void CaptureOriginalWallpaperIfNeeded()
        {
            try
            {
                if (File.Exists(AppPaths.OriginalWallpaperPathFile)) return;
                string current = GetCurrentWallpaperPath();
                if (!string.IsNullOrWhiteSpace(current) && !IsOurWallpaper(current) && File.Exists(current))
                {
                    File.WriteAllText(AppPaths.OriginalWallpaperPathFile, current, Encoding.UTF8);
                    AppLogger.Info("Saved original wallpaper path: " + current);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Could not save original wallpaper path: " + ex.Message);
            }
        }

        public static string GetCurrentWallpaperPath()
        {
            var sb = new StringBuilder(512);
            if (SystemParametersInfo(SPI_GETDESKWALLPAPER, sb.Capacity, sb, 0))
            {
                return sb.ToString();
            }
            return "";
        }

        public static bool ApplyBitmap(Bitmap bitmap)
        {
            lock (ApplySync)
            {
                try
                {
                    CaptureOriginalWallpaperIfNeeded();
                    EnsureFillStyle();

                    string targetPath = _useSlotA ? AppPaths.WallpaperPathA : AppPaths.WallpaperPathB;
                    _useSlotA = !_useSlotA;

                    string dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    // Save 24-bit BMP for universal Windows 7/8/10/11 instant decoding (no PNG artifacts)
                    bitmap.Save(targetPath, ImageFormat.Bmp);

                    bool ok = SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, targetPath, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
                    if (!ok)
                    {
                        int err = Marshal.GetLastWin32Error();
                        AppLogger.Warn("SPI_SETDESKWALLPAPER returned false, Win32Error=" + err);
                    }
                    return ok;
                }
                catch (Exception ex)
                {
                    AppLogger.Error("Failed to apply wallpaper bitmap", ex);
                    return false;
                }
            }
        }

        public static void RestoreOriginalWallpaper()
        {
            lock (ApplySync)
            {
                try
                {
                    if (!File.Exists(AppPaths.OriginalWallpaperPathFile)) return;
                    string original = File.ReadAllText(AppPaths.OriginalWallpaperPathFile, Encoding.UTF8).Trim();
                    if (!string.IsNullOrWhiteSpace(original) && File.Exists(original) && !IsOurWallpaper(original))
                    {
                        SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, original, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
                        AppLogger.Info("Restored original wallpaper: " + original);
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Could not restore original wallpaper: " + ex.Message);
                }
            }
        }

        private static void EnsureFillStyle()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true))
                {
                    if (key == null) return;
                    if (Convert.ToString(key.GetValue("WallpaperStyle")) != "10")
                        key.SetValue("WallpaperStyle", "10", RegistryValueKind.String);
                    if (Convert.ToString(key.GetValue("TileWallpaper")) != "0")
                        key.SetValue("TileWallpaper", "0", RegistryValueKind.String);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Could not set WallpaperStyle=10: " + ex.Message);
            }
        }

        private static bool IsOurWallpaper(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string name = Path.GetFileName(path);
            return string.Equals(name, "wp_a.bmp", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "wp_b.bmp", StringComparison.OrdinalIgnoreCase);
        }
    }
}
