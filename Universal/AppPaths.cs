using System;
using System.IO;

namespace SkyPrayerUniversal
{
    public static class AppPaths
    {
        private static string _dataDir;

        public static string BaseDir => AppContext.BaseDirectory;

        public static string DataDir
        {
            get
            {
                if (_dataDir != null) return _dataDir;
                string portable = Path.Combine(BaseDir, "data");
                if (IsDirectoryWritable(portable))
                {
                    _dataDir = portable;
                }
                else
                {
                    string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    _dataDir = Path.Combine(localApp, "SkyPrayerUniversal", "data");
                    Directory.CreateDirectory(_dataDir);
                }
                return _dataDir;
            }
        }

        public static string SettingsPath => Path.Combine(DataDir, "settings.json");
        public static string CachePath => Path.Combine(DataDir, "cache.json");
        public static string LogPath => Path.Combine(DataDir, "app.log");
        public static string MoonTexturePath => Path.Combine(BaseDir, "assets", "moon_color_2k.jpg");
        public static string WallpaperPathA => Path.Combine(DataDir, "wp_a.bmp");
        public static string WallpaperPathB => Path.Combine(DataDir, "wp_b.bmp");
        public static string OriginalWallpaperPathFile => Path.Combine(DataDir, "original_wallpaper.txt");

        private static bool IsDirectoryWritable(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                string probe = Path.Combine(path, ".write_test_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
