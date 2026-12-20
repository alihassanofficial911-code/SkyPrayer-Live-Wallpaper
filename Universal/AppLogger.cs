using System;
using System.IO;
using System.Text;

namespace SkyPrayerUniversal
{
    public static class AppLogger
    {
        private static readonly object Sync = new object();

        public static void Info(string message) => Write("INFO", message);
        public static void Warn(string message) => Write("WARN", message);
        public static void Error(string message, Exception ex = null)
        {
            string full = ex == null ? message : message + " | " + ex.GetType().Name + ": " + ex.Message;
            Write("ERROR", full);
        }

        private static void Write(string level, string message)
        {
            try
            {
                lock (Sync)
                {
                    string path = AppPaths.LogPath;
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    // Keep log compact (< 1 MB)
                    if (File.Exists(path) && new FileInfo(path).Length > 1024 * 1024)
                    {
                        string backup = path + ".old";
                        if (File.Exists(backup)) File.Delete(backup);
                        File.Move(path, backup);
                    }

                    string line = string.Format(
                        "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}{3}",
                        DateTime.Now, level, message, Environment.NewLine);
                    File.AppendAllText(path, line, Encoding.UTF8);
                }
            }
            catch
            {
                // Never crash on logging
            }
        }
    }
}
