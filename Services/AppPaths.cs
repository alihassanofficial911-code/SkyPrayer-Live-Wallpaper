namespace SkyPrayerWallpaper.Services;

public static class AppPaths
{
    private static readonly Lazy<string> ResolvedDataDir = new(ResolveDataDirectory);

    public static string BaseDirectory => AppContext.BaseDirectory;

    public static string DataDirectory => ResolvedDataDir.Value;

    private static string ResolveDataDirectory()
    {
        var baseDir = BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        // If running inside bin\Debug\... or bin\Release\..., keep data at project root on D:\
        string candidate;
        var normalized = baseDir.Replace('/', '\\');
        var binIdx = normalized.IndexOf(@"\bin\", StringComparison.OrdinalIgnoreCase);
        if (binIdx > 0)
        {
            var projectRoot = normalized[..binIdx];
            candidate = Path.Combine(projectRoot, "data");
        }
        else
        {
            candidate = Path.Combine(baseDir, "data");
        }

        if (TryEnsureWritable(candidate))
            return candidate;

        // Fallback for read-only installation folders (e.g. C:\Program Files)
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var fallback = Path.Combine(localAppData, "SkyPrayerWallpaper", "data");
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    private static bool TryEnsureWritable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, $".write_test_{Environment.ProcessId}");
            using (var fs = File.Create(probe))
            {
                fs.WriteByte(0x01);
            }
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string CachePath => Path.Combine(DataDirectory, "cache.json");
    public static string WebView2UserDataDir
    {
        get
        {
            var dir = Path.Combine(DataDirectory, "webview2");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public const string WebView2BrowserArgs =
        "--disable-background-timer-throttling --disable-renderer-backgrounding --disable-features=TranslateUI";

    public static string LogPath => Path.Combine(DataDirectory, "app.log");
    public static string UiFolderPath => Path.Combine(BaseDirectory, "ui");
}

public static class Logger
{
    private static readonly object SyncRoot = new();
    private const long MaxLogBytes = 1024 * 1024; // 1 MB

    public static void Log(string message)
    {
        try
        {
            lock (SyncRoot)
            {
                var path = AppPaths.LogPath;
                if (File.Exists(path) && new FileInfo(path).Length > MaxLogBytes)
                {
                    var trimmed = File.ReadAllLines(path).TakeLast(500);
                    File.WriteAllLines(path, trimmed);
                }

                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}";
                File.AppendAllText(path, line);
            }
        }
        catch
        {
            // Never crash on logging failures.
        }
    }

    public static void LogError(string context, Exception ex)
    {
        Log($"ERROR [{context}]: {ex.GetType().Name}: {ex.Message}");
    }

    public static void LogFatal(string context, Exception? ex)
    {
        Log($"FATAL [{context}]: {ex?.ToString() ?? "(null exception)"}");
    }
}
