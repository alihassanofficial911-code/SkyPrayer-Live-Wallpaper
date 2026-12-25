using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using SkyPrayerWallpaper.Models;
using SkyPrayerWallpaper.Native;
using SkyPrayerWallpaper.Services;
using SkyPrayerWallpaper.UI;

namespace SkyPrayerWallpaper;

internal static class Program
{
    private static Mutex? _singleInstanceMutex;

    [STAThread]
    static int Main(string[] args)
    {
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Logger.LogFatal("AppDomain.UnhandledException", e.ExceptionObject as Exception);
        Application.ThreadException += (_, e) =>
            Logger.LogFatal("Application.ThreadException", e.Exception);

        try
        {
            if (args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
            {
                return RunSelfTestAsync().GetAwaiter().GetResult();
            }

            _singleInstanceMutex = new Mutex(initiallyOwned: true, @"Global\SkyPrayerWallpaper_SingleInstance", out var createdNew);
            if (!createdNew)
            {
                try
                {
                    if (args.Contains("--settings", StringComparer.OrdinalIgnoreCase) &&
                        EventWaitHandle.TryOpenExisting(@"Global\SkyPrayerWallpaper_ExplicitSettings", out var explicitEvt))
                    {
                        using (explicitEvt)
                        {
                            explicitEvt.Set();
                        }
                    }
                    if (EventWaitHandle.TryOpenExisting(@"Global\SkyPrayerWallpaper_OpenSettings", out var openEvt))
                    {
                        using (openEvt)
                        {
                            openEvt.Set();
                        }
                    }
                }
                catch { }
                return 0;
            }

            var isStartupLaunch = args.Contains("--startup", StringComparer.OrdinalIgnoreCase);
            var openSettingsOnLaunch = args.Contains("--settings", StringComparer.OrdinalIgnoreCase);
            Logger.Log($"SkyPrayerWallpaper starting (startup={isStartupLaunch}, settings={openSettingsOnLaunch}, cwd={Environment.CurrentDirectory}, exe={Environment.ProcessPath})");

            ApplicationConfiguration.Initialize();
            if (!EnsureWebView2RuntimeInstalled())
            {
                _singleInstanceMutex.ReleaseMutex();
                _singleInstanceMutex.Dispose();
                return 0;
            }
            try
            {
                using var controller = new AppController(isStartupLaunch, openSettingsOnLaunch);
                controller.Start();
                Application.Run();
            }
            catch (Exception ex)
            {
                Logger.LogFatal("Program.Main(controller)", ex);
                return 1;
            }
            finally
            {
                _singleInstanceMutex.ReleaseMutex();
                _singleInstanceMutex.Dispose();
            }
            return 0;
        }
        catch (Exception ex)
        {
            Logger.LogFatal("Program.Main(top-level)", ex);
            return 1;
        }
    }

    private static async Task<int> RunSelfTestAsync()
    {
        if (!AttachConsole(-1)) AllocConsole();
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        int passed = 0;
        int failed = 0;
        void Check(string name, bool ok, string detail)
        {
            if (ok) { passed++; Console.WriteLine($"[PASS] {name}: {detail}"); }
            else { failed++; Console.WriteLine($"[FAIL] {name}: {detail}"); }
        }

        Console.WriteLine("=== SkyPrayer Live Wallpaper v3 — Automated Self-Test ===");
        var settings = new AppSettings(); // Default: Cairo, Egypt (30.0444, 31.2357)

        // 1. Windows Wi-Fi Geolocator status (strictly NO IP fallback)
        var locSvc = new LocationService();
        var geoOutcome = await locSvc.DetectViaWindowsGeolocatorAsync("ar");
        var noIpAccepted = geoOutcome.Status != WindowsLocationStatus.Allowed
            || (geoOutcome.Location is not null && !string.Equals(geoOutcome.Location.PositionSourceName, "IPAddress", StringComparison.OrdinalIgnoreCase));
        Check("Windows Geolocator (no IP override)",
            noIpAccepted,
            geoOutcome.Status == WindowsLocationStatus.Allowed && geoOutcome.Location is not null
                ? $"status=Allowed, city='{geoOutcome.Location.DisplayName}' ({geoOutcome.Location.Latitude:F4}, {geoOutcome.Location.Longitude:F4}), src={geoOutcome.Location.PositionSourceName}"
                : $"status={geoOutcome.Status} ({geoOutcome.Detail}) -> fallback to default '{settings.CityName}'");

        // 2. Reverse-geocode Arabic check for default location
        var rev = await locSvc.ReverseGeocodeAsync(AppSettings.DefaultLatitude, AppSettings.DefaultLongitude, "ar");
        Check("Default location Arabic reverse-geocode",
            rev is not null && !string.IsNullOrWhiteSpace(rev.Value.DisplayName) && rev.Value.CountryCode == "EG",
            rev is null ? "null" : $"display='{rev.Value.DisplayName}', cc={rev.Value.CountryCode}");

        // 3. Open-Meteo live weather & layered clouds
        var weatherSvc = new WeatherService();
        var weather = await weatherSvc.FetchAsync(AppSettings.DefaultLatitude, AppSettings.DefaultLongitude);
        Check("Open-Meteo weather",
            weather is not null && weather.Hourly.Count >= 24 && weather.Daily.Count >= 1,
            weather is null
                ? "null response"
                : $"temp={weather.Current.Temperature}°C, wmo={weather.Current.WeatherCode}, cloud={weather.Current.CloudCover}% (low={weather.Current.CloudCoverLow}%, mid={weather.Current.CloudCoverMid}%, high={weather.Current.CloudCoverHigh}%), vis={weather.Current.Visibility}m");

        // 4. Aladhan method=5 prayer times + Hijri offset + midnight rollover
        var now = DateTime.Now;
        var prayerSvc = new PrayerService();
        var cal = await prayerSvc.FetchMonthAsync(now.Year, now.Month, AppSettings.DefaultLatitude, AppSettings.DefaultLongitude, 5);
        var cals = cal is not null ? new List<MonthlyPrayerCalendar> { cal } : new List<MonthlyPrayerCalendar>();
        var today = PrayerStatusCalculator.FindDay(now.Date, cals);
        var hZero = PrayerStatusCalculator.GetAdjustedHijri(now.Date, 0, cals);
        Check("Aladhan method=5 prayers",
            cal is not null && today is not null && hZero is not null && !today.Fajr.Contains(' '),
            today is null
                ? "null"
                : $"date={today.GregorianDate}, Fajr={today.Fajr}, Dhuhr={today.Dhuhr}, Asr={today.Asr}, Maghrib={today.Maghrib}, Isha={today.Isha}, Hijri={hZero?.Day} {hZero?.MonthEn} {hZero?.Year}");

        // 5. Offline cache round-trip
        var testCachePath = Path.Combine(AppPaths.DataDirectory, "selftest_cache.json");
        var cache = new CacheData { Weather = weather };
        if (cal is not null) cache.UpsertCalendar(cal);
        cache.Save(testCachePath);
        var reloaded = CacheData.Load(testCachePath);
        Check("Offline cache.json round-trip",
            reloaded.Weather is not null && reloaded.PrayerCalendars.Count == 1,
            $"bytes={(File.Exists(testCachePath) ? new FileInfo(testCachePath).Length : 0)}");
        try { if (File.Exists(testCachePath)) File.Delete(testCachePath); } catch { }

        // 6. Win32 desktop hierarchy inspection
        var info = WallpaperHost.InspectDesktopHierarchy();
        Check("Win32 Desktop Hierarchy",
            info.Progman != IntPtr.Zero && (info.DefViewInProgman != IntPtr.Zero || info.TopLevelDefView != IntPtr.Zero),
            $"layout={info.DetectedLayout}, Progman=0x{info.Progman:X}, DefViewInProgman=0x{info.DefViewInProgman:X}");

        // 7. Local 3D WebGL bundle integrity (Three.js + NASA LRO 2K lunar textures)
        var threePath = Path.Combine(AppPaths.UiFolderPath, "lib", "three.module.min.js");
        var moonColorPath = Path.Combine(AppPaths.UiFolderPath, "assets", "moon_color_2k.jpg");
        var moonBumpPath = Path.Combine(AppPaths.UiFolderPath, "assets", "moon_bump_2k.jpg");
        var threeSize = File.Exists(threePath) ? new FileInfo(threePath).Length : 0;
        var colorSize = File.Exists(moonColorPath) ? new FileInfo(moonColorPath).Length : 0;
        var bumpSize = File.Exists(moonBumpPath) ? new FileInfo(moonBumpPath).Length : 0;
        Check("3D WebGL Local Assets",
            threeSize > 400_000 && colorSize > 50_000 && bumpSize > 50_000,
            $"three={threeSize}B, moon_color_2k={colorSize}B, moon_bump_2k={bumpSize}B");

        // 8. Windows Startup folder shortcut verification (single clean mechanism, no duplicate Run key)
        var shortcutPath = StartupManager.GetStartupShortcutPath();
        var duplicateRunKey = StartupManager.GetLegacyRunKeyValue();
        var startupOk = File.Exists(shortcutPath)
            && StartupManager.IsEnabled()
            && string.IsNullOrWhiteSpace(duplicateRunKey);
        Check("Windows Startup Shortcut",
            startupOk,
            $"lnk='{shortcutPath}' (exists={File.Exists(shortcutPath)}), enabled={StartupManager.IsEnabled()}, legacyRunKey={(duplicateRunKey ?? "none")}");

        // 9. Iqama window calculation (before Adhan, active countdown, exact rollover, +65s expired, Sunrise excluded)
        var iqDay = new DailyPrayerSchedule
        {
            GregorianDate = "2026-12-20",
            Fajr = "05:12",
            Sunrise = "06:40",
            Dhuhr = "11:54",
            Asr = "14:46",
            Maghrib = "17:05",
            Isha = "18:26"
        };
        var iqCfg = new AppSettings { EnableIqamaCountdown = true, IqamaAsrMinutes = 15 };
        var dBase = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Local);
        var beforeAsr = PrayerStatusCalculator.GetActiveIqamaWindow(dBase.AddHours(14).AddMinutes(41), iqDay, iqCfg);
        var duringAsr = PrayerStatusCalculator.GetActiveIqamaWindow(dBase.AddHours(14).AddMinutes(51), iqDay, iqCfg);
        var exactIqama = PrayerStatusCalculator.GetActiveIqamaWindow(dBase.AddHours(15).AddMinutes(1), iqDay, iqCfg);
        var afterBanner = PrayerStatusCalculator.GetActiveIqamaWindow(dBase.AddHours(15).AddMinutes(2).AddSeconds(5), iqDay, iqCfg);
        var afterSunrise = PrayerStatusCalculator.GetActiveIqamaWindow(dBase.AddHours(6).AddMinutes(45), iqDay, iqCfg);
        var iqOk = beforeAsr is null
            && duringAsr is { PrayerKey: "Asr", IsIqamaNow: false } && Math.Abs(duringAsr.Remaining.TotalMinutes - 10.0) < 0.01 && Math.Abs(duringAsr.Progress - (1.0 / 3.0)) < 0.01
            && exactIqama is { PrayerKey: "Asr", IsIqamaNow: true } && exactIqama.Remaining == TimeSpan.Zero
            && afterBanner is null
            && afterSunrise is null;
        Check("Iqama Window Calculation",
            iqOk,
            $"before={beforeAsr is null}, during={duringAsr?.PrayerKey}:{duringAsr?.Remaining.TotalMinutes:F0}m, exactNow={exactIqama?.IsIqamaNow}, after65s={afterBanner is null}, sunriseExcluded={afterSunrise is null}");

        // 10. WebView2 Runtime availability check
        string? webView2Version = null;
        string? webView2Error = null;
        try
        {
            webView2Version = CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (Exception ex)
        {
            webView2Error = ex.Message;
        }
        Check("WebView2 Runtime",
            !string.IsNullOrWhiteSpace(webView2Version),
            !string.IsNullOrWhiteSpace(webView2Version) ? $"version={webView2Version}" : $"missing ({webView2Error})");

        Console.WriteLine($"=== Summary: {passed} passed, {failed} failed ===");
        return failed == 0 ? 0 : 1;
    }

    private static bool EnsureWebView2RuntimeInstalled()
    {
        const string downloadUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
        try
        {
            var version = CoreWebView2Environment.GetAvailableBrowserVersionString();
            if (!string.IsNullOrWhiteSpace(version))
            {
                Logger.Log($"WebView2 Runtime detected: {version}");
                return true;
            }
            Logger.Log("WebView2 Runtime returned empty version string.");
        }
        catch (Exception ex)
        {
            Logger.LogError("WebView2 Runtime check failed", ex);
        }

        const string msg =
            "برنامج Microsoft Edge WebView2 Runtime غير مثبت على هذا الجهاز (مطلوب على بعض أجهزة Windows 10).\n" +
            "هل تريد فتح صفحة التحميل الرسمية من Microsoft الآن؟\n\n" +
            "Microsoft Edge WebView2 Runtime is required to run SkyPrayer Live Wallpaper.\n" +
            "Open the official Microsoft download page now?";

        var result = MessageBox.Show(
            msg,
            "SkyPrayer Live Wallpaper — WebView2 Required",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (result == DialogResult.Yes)
        {
            try
            {
                Process.Start(new ProcessStartInfo(downloadUrl) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to open WebView2 download URL", ex);
            }
        }
        return false;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();
}

internal sealed class AppController : IDisposable
{
    private readonly AppSettings _settings;
    private readonly CacheData _cache;
    private readonly WeatherService _weatherService = new();
    private readonly PrayerService _prayerService = new();
    private readonly LocationService _locationService = new();
    private readonly WallpaperForm _wallpaperForm;
    private readonly TrayManager _tray;
    private readonly PerformanceGuard _perfGuard;
    private readonly System.Windows.Forms.Timer _weatherTimer;
    private readonly System.Windows.Forms.Timer _prayerTimer;
    private readonly System.Windows.Forms.Timer _autoLocationTimer;
    private readonly System.Windows.Forms.Timer _networkDebounceTimer;
    private readonly System.Windows.Forms.Timer _notifyTimer;
    private readonly System.Windows.Forms.Timer _resumeDelayTimer;
    private readonly System.Windows.Forms.Timer _fastRetryTimer;
    private readonly HashSet<string> _sentNotifications = new();

    private readonly bool _isStartupLaunch;
    private readonly bool _openSettingsOnLaunch;
    private readonly bool _isFirstRun;
    private readonly EventWaitHandle _openSettingsEvent;
    private readonly EventWaitHandle _explicitSettingsEvent;
    private readonly ManualResetEvent _shutdownEvent = new(false);
    private readonly Thread _openSettingsListenerThread;
    private SettingsForm? _settingsForm;
    private WindowsLocationStatus _lastLocationStatus = WindowsLocationStatus.Unavailable;
    private string _lastPositionSourceName = "";
    private bool _manualPaused;
    private bool _isOffline;
    private bool _isRefreshing;
    private bool _isCheckingLocation;
    private string? _activePreviewKey;
    private int _lastCheckedMonth;

    private static readonly JsonSerializerOptions CamelJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public AppController(bool isStartupLaunch, bool openSettingsOnLaunch)
    {
        _isStartupLaunch = isStartupLaunch;
        _openSettingsOnLaunch = openSettingsOnLaunch;
        _isFirstRun = !File.Exists(AppPaths.SettingsPath);
        _settings = AppSettings.Load();

        if (_isFirstRun)
        {
            // Clean portable first-run fallback for new users (does not affect existing settings.json)
            _settings.CityName = "القاهرة، مصر";
            _settings.Latitude = 30.0444;
            _settings.Longitude = 31.2357;
            _settings.CalculationMethod = 5;
            _settings.LastCountryCode = "EG";
        }

        if (_settings.StartWithWindows)
        {
            StartupManager.SetEnabled(true);
        }
        StartupManager.EnsureStartMenuSettingsShortcut();
        _settings.StartWithWindows = StartupManager.IsEnabled();

        _explicitSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Global\SkyPrayerWallpaper_ExplicitSettings");
        _openSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Global\SkyPrayerWallpaper_OpenSettings");
        _openSettingsListenerThread = new Thread(ListenForOpenSettingsSignal)
        {
            IsBackground = true,
            Name = "OpenSettingsSignalListener"
        };
        _openSettingsListenerThread.Start();

        _cache = CacheData.Load();
        _lastCheckedMonth = DateTime.Now.Month;

        _wallpaperForm = new WallpaperForm();
        _wallpaperForm.WebUiReady += () => PushStateToUi();
        _wallpaperForm.DayOrTimeZoneChanged += OnDayOrTimeZoneChanged;

        _tray = new TrayManager();
        _tray.ReattachRequested += () =>
        {
            Logger.Log("Tray requested manual wallpaper re-attach.");
            _wallpaperForm.ReattachWallpaper();
        };
        _tray.RefreshRequested += async () =>
        {
            await CheckAutoLocationAsync("manual-refresh");
            await RefreshAllDataAsync(forceCalendar: true);
        };
        _tray.TogglePauseRequested += ToggleManualPause;
        _tray.PreviewRequested += SetPreview;
        _tray.SettingsRequested += OpenSettings;
        _tray.StartupToggleRequested += enable =>
        {
            StartupManager.SetEnabled(enable);
            _settings.StartWithWindows = StartupManager.IsEnabled();
            _settings.Save();
            SyncTrayState();
        };
        _tray.ExitRequested += ExitApp;

        _perfGuard = new PerformanceGuard();
        _perfGuard.AutoPauseChanged += (_, _) => ApplyPauseState();

        _weatherTimer = new System.Windows.Forms.Timer { Interval = 15 * 60 * 1000 }; // 15 min live sync
        _weatherTimer.Tick += async (_, _) => await RefreshWeatherAsync();

        _prayerTimer = new System.Windows.Forms.Timer { Interval = 6 * 60 * 60 * 1000 }; // 6 hours
        _prayerTimer.Tick += async (_, _) => await EnsurePrayerCalendarAsync(force: false);

        _autoLocationTimer = new System.Windows.Forms.Timer { Interval = 6 * 60 * 60 * 1000 }; // 6 hours
        _autoLocationTimer.Tick += async (_, _) => await CheckAutoLocationAsync("scheduled-6h");

        _networkDebounceTimer = new System.Windows.Forms.Timer { Interval = 5000 }; // 5s debounce
        _networkDebounceTimer.Tick += async (_, _) =>
        {
            _networkDebounceTimer.Stop();
            await CheckAutoLocationAsync("network-change");
            await RefreshWeatherAsync();
        };

        _notifyTimer = new System.Windows.Forms.Timer { Interval = 15 * 1000 }; // 15 seconds
        _notifyTimer.Tick += (_, _) => CheckPrayerNotifications();

        _resumeDelayTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        _resumeDelayTimer.Tick += async (_, _) =>
        {
            _resumeDelayTimer.Stop();
            TimeZoneInfo.ClearCachedData();
            _wallpaperForm.ReattachWallpaper();
            await CheckAutoLocationAsync("power-resume");
            await RefreshAllDataAsync(forceCalendar: false);
        };

        _fastRetryTimer = new System.Windows.Forms.Timer { Interval = 2 * 60 * 1000 }; // 2 min fast retry on transient failure
        _fastRetryTimer.Tick += async (_, _) =>
        {
            _fastRetryTimer.Stop();
            if (!NetworkInterface.GetIsNetworkAvailable()) return;
            Logger.Log("Fast retry (2m): retrying transient weather/prayer fetch...");
            await RefreshWeatherAsync();
            var today = PrayerStatusCalculator.FindDay(DateTime.Now.Date, _cache.PrayerCalendars);
            if (today is null)
            {
                await EnsurePrayerCalendarAsync(force: false);
                PushStateToUi();
            }
        };

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
    }

    public async void Start()
    {
        SyncTrayState();
        await _wallpaperForm.InitializeAsync(_settings.MultiMonitorSpan, _isStartupLaunch);

        _perfGuard.Configure(
            _settings.AutoPauseEnabled,
            _settings.MultiMonitorSpan,
            _wallpaperForm.ComputeTargetBounds(_settings.MultiMonitorSpan));
        _perfGuard.Start();

        PushStateToUi();

        if (_openSettingsOnLaunch)
        {
            OpenSettings();
        }

        _weatherTimer.Start();
        _prayerTimer.Start();
        _autoLocationTimer.Start();
        _notifyTimer.Start();

        await CheckAutoLocationAsync("startup");

        if (_isFirstRun)
        {
            _settings.Save();
            if (_lastLocationStatus != WindowsLocationStatus.Allowed)
            {
                PushStateToUi();
                Logger.Log("First-run: Windows Location unavailable/denied; defaulting to Cairo and opening Settings.");
                OpenSettings();
            }
        }

        await RefreshAllDataAsync(forceCalendar: false);
    }

    private string GetCurrentLocationSourceLabel()
    {
        var isEn = _settings.Language == "en";
        if (!_settings.AutoDetectLocation)
        {
            return isEn
                ? $"Manual — {_settings.CityName}"
                : $"يدوي — {_settings.CityName}";
        }

        return _lastLocationStatus switch
        {
            WindowsLocationStatus.Allowed when !string.IsNullOrWhiteSpace(_lastPositionSourceName) => isEn
                ? $"Exact Windows Location ({_lastPositionSourceName})"
                : $"تحديد دقيق عبر موقع ويندوز ({_lastPositionSourceName})",
            WindowsLocationStatus.Denied => isEn
                ? $"Windows Location Denied — Default: {_settings.CityName}"
                : $"موقع ويندوز معطل — الافتراضي: {_settings.CityName}",
            WindowsLocationStatus.RejectedIpSource => isEn
                ? $"IP Source Rejected — Using: {_settings.CityName}"
                : $"تم تجاهل موقع IP — المستخدم: {_settings.CityName}",
            _ => isEn
                ? $"Default / Saved — {_settings.CityName}"
                : $"الافتراضي / المحفوظ — {_settings.CityName}"
        };
    }

    private async void OnDayOrTimeZoneChanged(bool monthChanged, bool tzChanged)
    {
        TimeZoneInfo.ClearCachedData();
        _sentNotifications.Clear();
        PushStateToUi();

        var now = DateTime.Now;
        var hasToday = PrayerStatusCalculator.FindDay(now.Date, _cache.PrayerCalendars) is not null;
        if (monthChanged || tzChanged || !hasToday)
        {
            await EnsurePrayerCalendarAsync(force: true);
            PushStateToUi();
        }
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        if (_wallpaperForm.IsDisposed || !_wallpaperForm.IsHandleCreated) return;
        try
        {
            _wallpaperForm.BeginInvoke(() =>
            {
                _networkDebounceTimer.Stop();
                _networkDebounceTimer.Start();
            });
        }
        catch { }
    }

    private void OnNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (!e.IsAvailable)
        {
            _isOffline = true;
            if (!_wallpaperForm.IsDisposed && _wallpaperForm.IsHandleCreated)
                try { _wallpaperForm.BeginInvoke(PushStateToUi); } catch { }
            return;
        }
        OnNetworkChanged(sender, e);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_wallpaperForm.IsDisposed) return;
        _wallpaperForm.BeginInvoke(() =>
        {
            _wallpaperForm.ApplyMonitorBounds(_settings.MultiMonitorSpan);
            _wallpaperForm.ReattachWallpaper();
            _perfGuard.Configure(
                _settings.AutoPauseEnabled,
                _settings.MultiMonitorSpan,
                _wallpaperForm.ComputeTargetBounds(_settings.MultiMonitorSpan));
        });
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume && !_wallpaperForm.IsDisposed)
        {
            _wallpaperForm.BeginInvoke(() =>
            {
                _resumeDelayTimer.Stop();
                _resumeDelayTimer.Start();
            });
        }
    }

    private async Task CheckAutoLocationAsync(string trigger)
    {
        if (!_settings.AutoDetectLocation || _isCheckingLocation) return;
        _isCheckingLocation = true;
        try
        {
            var outcome = await _locationService.DetectViaWindowsGeolocatorAsync(_settings.Language);
            _lastLocationStatus = outcome.Status;

            if (outcome.Status != WindowsLocationStatus.Allowed || outcome.Location is null)
            {
                _lastPositionSourceName = "";
                Logger.Log($"AutoLocation ({trigger}): {outcome.Status} ({outcome.Detail}); keeping '{_settings.CityName}'.");
                return;
            }

            var detected = outcome.Location;
            _lastPositionSourceName = detected.PositionSourceName;

            var distKm = LocationService.HaversineKm(
                _settings.Latitude, _settings.Longitude,
                detected.Latitude, detected.Longitude);

            var countryChanged = !string.Equals(_settings.LastCountryCode, detected.CountryCode, StringComparison.OrdinalIgnoreCase) &&
                                 !string.IsNullOrWhiteSpace(detected.CountryCode);

            if (distKm > 5.0 || countryChanged || string.IsNullOrWhiteSpace(_settings.CityName))
            {
                var prevCity = _settings.CityName;
                _settings.Latitude = detected.Latitude;
                _settings.Longitude = detected.Longitude;
                _settings.CityName = detected.DisplayName;
                _settings.LastCountryCode = detected.CountryCode;
                if (LocationService.IsEgyptCoordinates(detected.Latitude, detected.Longitude, detected.CountryCode))
                    _settings.CalculationMethod = 5;

                _settings.Save();
                Logger.Log($"AutoLocation ({trigger}): moved {distKm:F1} km from '{prevCity}' to '{detected.DisplayName}' via {detected.Source}");
                await RefreshAllDataAsync(forceCalendar: true);
            }
            else if (!string.Equals(_settings.CityName, detected.DisplayName, StringComparison.Ordinal))
            {
                _settings.CityName = detected.DisplayName;
                _settings.Save();
                PushStateToUi();
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"CheckAutoLocationAsync({trigger})", ex);
        }
        finally
        {
            _isCheckingLocation = false;
        }
    }

    private async Task RefreshAllDataAsync(bool forceCalendar)
    {
        if (_isRefreshing) return;
        _isRefreshing = true;
        try
        {
            var weatherTask = _weatherService.FetchAsync(_settings.Latitude, _settings.Longitude);
            var calTask = EnsurePrayerCalendarAsync(forceCalendar);
            var weather = await weatherTask;
            await calTask;

            if (weather is not null)
            {
                _cache.Weather = weather;
                _isOffline = false;
                _fastRetryTimer.Stop();
            }
            else
            {
                _isOffline = true;
                ScheduleFastRetryIfOnline();
            }

            _cache.Save();
            PushStateToUi();
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private async Task RefreshWeatherAsync()
    {
        var weather = await _weatherService.FetchAsync(_settings.Latitude, _settings.Longitude);
        if (weather is not null)
        {
            _cache.Weather = weather;
            _isOffline = false;
            _fastRetryTimer.Stop();
            _cache.Save();
        }
        else
        {
            _isOffline = true;
            ScheduleFastRetryIfOnline();
        }
        PushStateToUi();
    }

    private void ScheduleFastRetryIfOnline()
    {
        if (!NetworkInterface.GetIsNetworkAvailable()) return;
        if (_wallpaperForm.IsDisposed) return;
        try
        {
            if (_wallpaperForm.InvokeRequired)
            {
                _wallpaperForm.BeginInvoke(() =>
                {
                    _fastRetryTimer.Stop();
                    _fastRetryTimer.Start();
                });
            }
            else
            {
                _fastRetryTimer.Stop();
                _fastRetryTimer.Start();
            }
        }
        catch { }
    }

    private async Task EnsurePrayerCalendarAsync(bool force)
    {
        var now = DateTime.Now;
        if (now.Month != _lastCheckedMonth)
        {
            _lastCheckedMonth = now.Month;
            _sentNotifications.Clear();
            force = true;
        }

        var method = _settings.CalculationMethod;
        var current = _cache.FindCalendar(now.Year, now.Month, _settings.Latitude, _settings.Longitude, method);
        if (force || current is null || (DateTime.UtcNow - current.FetchedAtUtc).TotalDays > 15)
        {
            var fetched = await _prayerService.FetchMonthAsync(now.Year, now.Month, _settings.Latitude, _settings.Longitude, method);
            if (fetched is not null)
            {
                _cache.UpsertCalendar(fetched);
                _cache.Save();
            }
        }

        if (_settings.HijriDayOffset < 0 && now.Day <= 2)
        {
            var prevDate = now.AddMonths(-1);
            if (_cache.FindCalendar(prevDate.Year, prevDate.Month, _settings.Latitude, _settings.Longitude, method) is null)
            {
                var fetchedPrev = await _prayerService.FetchMonthAsync(prevDate.Year, prevDate.Month, _settings.Latitude, _settings.Longitude, method);
                if (fetchedPrev is not null)
                {
                    _cache.UpsertCalendar(fetchedPrev);
                    _cache.Save();
                }
            }
        }

        if (now.Day >= DateTime.DaysInMonth(now.Year, now.Month) - 2)
        {
            var nextDate = now.AddMonths(1);
            if (_cache.FindCalendar(nextDate.Year, nextDate.Month, _settings.Latitude, _settings.Longitude, method) is null)
            {
                var fetchedNext = await _prayerService.FetchMonthAsync(nextDate.Year, nextDate.Month, _settings.Latitude, _settings.Longitude, method);
                if (fetchedNext is not null)
                {
                    _cache.UpsertCalendar(fetchedNext);
                    _cache.Save();
                }
            }
        }
    }

    private void PushStateToUi()
    {
        var now = DateTime.Now;
        WeatherSnapshot? effectiveWeather = null;
        if (_cache.Weather is not null)
        {
            effectiveWeather = new WeatherSnapshot
            {
                FetchedAtUtc = _cache.Weather.FetchedAtUtc,
                Latitude = _cache.Weather.Latitude,
                Longitude = _cache.Weather.Longitude,
                Timezone = _cache.Weather.Timezone,
                Current = _cache.Weather.ResolveEffectiveCurrent(now),
                Hourly = _cache.Weather.Hourly,
                Daily = _cache.Weather.Daily
            };
        }

        var payload = new
        {
            type = "state",
            payload = new
            {
                lang = _settings.Language,
                hudOpacity = _settings.HudOpacity,
                cityName = _settings.CityName,
                latitude = _settings.Latitude,
                longitude = _settings.Longitude,
                autoDetectLocation = _settings.AutoDetectLocation,
                hijriDayOffset = _settings.HijriDayOffset,
                weatherFetchedAtUtc = _cache.Weather?.FetchedAtUtc.ToString("o"),
                isOffline = _isOffline,
                weather = effectiveWeather,
                prayerCalendars = _cache.PrayerCalendars,
                previewPreset = _activePreviewKey,
                iqama = new
                {
                    enabled = _settings.EnableIqamaCountdown,
                    fajr = _settings.IqamaFajrMinutes,
                    dhuhr = _settings.IqamaDhuhrMinutes,
                    asr = _settings.IqamaAsrMinutes,
                    maghrib = _settings.IqamaMaghribMinutes,
                    isha = _settings.IqamaIshaMinutes
                }
            }
        };

        var json = JsonSerializer.Serialize(payload, CamelJson);
        _wallpaperForm.PushStateJson(json);
    }

    private void ToggleManualPause()
    {
        _manualPaused = !_manualPaused;
        SyncTrayState();
        ApplyPauseState();
    }

    private void ApplyPauseState()
    {
        var shouldPause = _manualPaused || (_settings.AutoPauseEnabled && _perfGuard.IsAutoPaused);
        _wallpaperForm.SetPaused(shouldPause);
    }

    private void SetPreview(string? presetKey)
    {
        _activePreviewKey = presetKey;
        SyncTrayState();
        _wallpaperForm.SetPreviewPreset(presetKey);
    }

    private void ListenForOpenSettingsSignal()
    {
        WaitHandle[] handles = [_shutdownEvent, _openSettingsEvent];
        while (true)
        {
            var idx = WaitHandle.WaitAny(handles);
            if (idx == 0) break; // shutdown
            var explicitSettings = _explicitSettingsEvent.WaitOne(0);
            if (_wallpaperForm.IsDisposed || !_wallpaperForm.IsHandleCreated) continue;
            try
            {
                _wallpaperForm.BeginInvoke(() =>
                {
                    var wasRecovered = _wallpaperForm.EnsureVisibleAndAttached();
                    if (explicitSettings || !wasRecovered)
                        OpenSettings();
                    else
                        Logger.Log("Second-instance launch recovered hidden/detached wallpaper cleanly.");
                });
            }
            catch { }
        }
    }

    private void OpenSettings()
    {
        if (_settingsForm is not null && !_settingsForm.IsDisposed)
        {
            if (_settingsForm.WindowState == FormWindowState.Minimized)
                _settingsForm.WindowState = FormWindowState.Normal;
            _settingsForm.Show();
            _settingsForm.BringToFront();
            _settingsForm.Activate();
            return;
        }

        _settingsForm = new SettingsForm(
            _settings,
            _activePreviewKey,
            _lastLocationStatus,
            GetCurrentLocationSourceLabel(),
            async updated =>
            {
                var autoTurnedOn = updated.AutoDetectLocation && !_settings.AutoDetectLocation;
                var locationOrMethodChanged =
                    Math.Abs(updated.Latitude - _settings.Latitude) > 0.001 ||
                    Math.Abs(updated.Longitude - _settings.Longitude) > 0.001 ||
                    updated.CalculationMethod != _settings.CalculationMethod;
                var monitorChanged = updated.MultiMonitorSpan != _settings.MultiMonitorSpan;

                _settings.AutoDetectLocation = updated.AutoDetectLocation;
                _settings.HijriDayOffset = updated.HijriDayOffset;
                _settings.LastCountryCode = updated.LastCountryCode;
                _settings.Latitude = updated.Latitude;
                _settings.Longitude = updated.Longitude;
                _settings.CityName = updated.CityName;
                _settings.CalculationMethod = updated.CalculationMethod;
                _settings.Language = updated.Language;
                _settings.HudOpacity = updated.HudOpacity;
                _settings.AutoPauseEnabled = updated.AutoPauseEnabled;
                _settings.MultiMonitorSpan = updated.MultiMonitorSpan;
                _settings.NotifyAtPrayerTime = updated.NotifyAtPrayerTime;
                _settings.NotifyBeforeMinutes = updated.NotifyBeforeMinutes;
                _settings.EnableIqamaCountdown = updated.EnableIqamaCountdown;
                _settings.NotifyAtIqama = updated.NotifyAtIqama;
                _settings.IqamaFajrMinutes = updated.IqamaFajrMinutes;
                _settings.IqamaDhuhrMinutes = updated.IqamaDhuhrMinutes;
                _settings.IqamaAsrMinutes = updated.IqamaAsrMinutes;
                _settings.IqamaMaghribMinutes = updated.IqamaMaghribMinutes;
                _settings.IqamaIshaMinutes = updated.IqamaIshaMinutes;
                _settings.StartWithWindows = updated.StartWithWindows;
                _settings.Save();

                StartupManager.SetEnabled(_settings.StartWithWindows);

                if (monitorChanged)
                    _wallpaperForm.ApplyMonitorBounds(_settings.MultiMonitorSpan);

                _perfGuard.Configure(
                    _settings.AutoPauseEnabled,
                    _settings.MultiMonitorSpan,
                    _wallpaperForm.ComputeTargetBounds(_settings.MultiMonitorSpan));

                SyncTrayState();
                ApplyPauseState();
                PushStateToUi();

                if (autoTurnedOn)
                    await CheckAutoLocationAsync("settings-enabled");
                if (locationOrMethodChanged)
                    await RefreshAllDataAsync(forceCalendar: true);
            },
            SetPreview);

        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void CheckPrayerNotifications()
    {
        var wantIqamaToast = _settings.EnableIqamaCountdown && _settings.NotifyAtIqama;
        if (!_settings.NotifyAtPrayerTime && _settings.NotifyBeforeMinutes <= 0 && !wantIqamaToast) return;

        var now = DateTime.Now;
        var today = PrayerStatusCalculator.FindDay(now.Date, _cache.PrayerCalendars);
        if (today is null) return;

        var isEn = _settings.Language == "en";
        foreach (var (key, nameAr, nameEn) in PrayerStatusCalculator.OrderedItems)
        {
            if (key == "Sunrise") continue;
            if (!PrayerStatusCalculator.TryParseTimeOnDate(now.Date, today.GetTimeByKey(key), out var pTime))
                continue;

            var deltaMin = (pTime - now).TotalMinutes;
            var displayName = isEn ? nameEn : nameAr;
            var iqamaMins = _settings.GetIqamaMinutes(key);

            if (_settings.NotifyAtPrayerTime && deltaMin <= 0.1 && deltaMin >= -1.2)
            {
                var id = $"{now:yyyy-MM-dd}|{key}|adhan";
                if (_sentNotifications.Add(id))
                {
                    var title = isEn ? $"Time for {displayName} Adhan" : $"حان الآن موعد أذان {displayName}";
                    var body = (_settings.EnableIqamaCountdown && iqamaMins > 0)
                        ? (isEn ? $"Iqama in {iqamaMins} minutes" : $"المتبقي على الإقامة: {iqamaMins} دقيقة")
                        : $"{_settings.CityName} — {pTime:hh:mm tt}";
                    _tray.ShowToast(title, body);
                }
            }

            if (wantIqamaToast && iqamaMins > 0)
            {
                var iqamaTime = pTime.AddMinutes(iqamaMins);
                var iqamaDeltaMin = (iqamaTime - now).TotalMinutes;
                if (iqamaDeltaMin <= 0.1 && iqamaDeltaMin >= -1.2)
                {
                    var id = $"{now:yyyy-MM-dd}|{key}|iqama";
                    if (_sentNotifications.Add(id))
                    {
                        var title = isEn ? $"Iqama time for {displayName}" : $"حان الآن وقت إقامة صلاة {displayName}";
                        var body = $"{_settings.CityName} — {iqamaTime:hh:mm tt}";
                        _tray.ShowToast(title, body);
                    }
                }
            }

            if (_settings.NotifyBeforeMinutes > 0 &&
                deltaMin <= _settings.NotifyBeforeMinutes + 0.1 &&
                deltaMin >= _settings.NotifyBeforeMinutes - 0.8)
            {
                var id = $"{now:yyyy-MM-dd}|{key}|pre{_settings.NotifyBeforeMinutes}";
                if (_sentNotifications.Add(id))
                {
                    var title = isEn ? $"Upcoming Prayer: {displayName}" : $"تذكير: صلاة {displayName} قريباً";
                    var body = isEn
                        ? $"{_settings.NotifyBeforeMinutes} minutes remaining."
                        : $"متبقي {_settings.NotifyBeforeMinutes} دقائق على الأذان.";
                    _tray.ShowToast(title, body);
                }
            }
        }
    }

    private void SyncTrayState()
    {
        _tray.UpdateState(_settings.Language, _manualPaused, _settings.StartWithWindows, _activePreviewKey);
    }

    private void ExitApp()
    {
        Dispose();
        Application.Exit();
    }

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;

        _weatherTimer.Stop();
        _prayerTimer.Stop();
        _autoLocationTimer.Stop();
        _networkDebounceTimer.Stop();
        _notifyTimer.Stop();
        _resumeDelayTimer.Stop();
        _fastRetryTimer.Stop();

        _weatherTimer.Dispose();
        _prayerTimer.Dispose();
        _autoLocationTimer.Dispose();
        _networkDebounceTimer.Dispose();
        _notifyTimer.Dispose();
        _resumeDelayTimer.Dispose();
        _fastRetryTimer.Dispose();

        _perfGuard.Dispose();
        _settingsForm?.Dispose();
        _wallpaperForm.CleanShutdown();
        _tray.Dispose();
        _shutdownEvent.Set();
        _openSettingsListenerThread.Join(500);
        _openSettingsEvent.Dispose();
        _explicitSettingsEvent.Dispose();
        _shutdownEvent.Dispose();
    }
}
