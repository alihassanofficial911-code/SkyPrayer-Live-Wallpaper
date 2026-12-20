using System;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace SkyPrayerUniversal
{
    internal static class Program
    {
        private const string MutexName = @"Global\SkyPrayerUniversal_SingleInstance";
        private const string OpenSettingsEventName = @"Global\SkyPrayerUniversal_OpenSettings";

        [STAThread]
        private static int Main(string[] args)
        {
            // Force base working directory so Windows Startup launching from System32 never breaks relative paths
            try { Directory.SetCurrentDirectory(AppContext.BaseDirectory); } catch { }

            // Enable TLS 1.2 on Windows 7 SP1 / 8 / 8.1 so Open-Meteo and Aladhan HTTPS requests succeed
            try
            {
                ServicePointManager.SecurityProtocol =
                    SecurityProtocolType.Tls12 | (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch { }

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                AppLogger.Error("UnhandledException", e.ExceptionObject as Exception);
            };
            Application.ThreadException += (s, e) =>
            {
                AppLogger.Error("ThreadException", e.Exception);
            };

            bool isSelfTest = HasArg(args, "--self-test");
            bool isRenderSample = HasArg(args, "--render-sample");
            bool isStartup = HasArg(args, "--startup");
            bool isSettings = HasArg(args, "--settings");

            if (isSelfTest)
            {
                return RunSelfTest();
            }

            if (isRenderSample)
            {
                string outDir = args.Length >= 2 && !args[1].StartsWith("--") ? args[1] : AppPaths.DataDir;
                return RenderSamples(outDir);
            }

            // Single-instance guard; second launch signals running instance to open Settings
            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            using (var openEvent = new EventWaitHandle(false, EventResetMode.AutoReset, OpenSettingsEventName))
            {
                if (!createdNew)
                {
                    if (!isStartup)
                    {
                        try { openEvent.Set(); } catch { }
                    }
                    return 0;
                }

                if (isStartup)
                {
                    Thread.Sleep(2500);
                }

                AppLogger.Info($"Starting SkyPrayerUniversal v1.2.0 (OS={Environment.OSVersion.VersionString}, CLR={Environment.Version}, BaseDir={AppContext.BaseDirectory})");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayAppContext(isSettings, openEvent));
                return 0;
            }
        }

        private static bool HasArg(string[] args, string flag)
        {
            if (args == null) return false;
            foreach (var a in args)
            {
                if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static int RunSelfTest()
        {
            int passed = 0, failed = 0;

            void Check(string name, Func<bool> test)
            {
                try
                {
                    bool ok = test();
                    if (ok) { passed++; Console.WriteLine("[PASS] " + name); }
                    else { failed++; Console.WriteLine("[FAIL] " + name); }
                }
                catch (Exception ex)
                {
                    failed++;
                    Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
                }
            }

            Check("TLS 1.2 enabled", () => (ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) != 0);
            Check("Moon texture exists", () => File.Exists(AppPaths.MoonTexturePath) && new FileInfo(AppPaths.MoonTexturePath).Length > 10000);
            Check("Embedded app.ico loads", () => { using (var ic = AppIconHelper.LoadAppIcon()) return ic != null && ic.Width > 0; });
            Check("Astronomy Moon/Sun math", () =>
            {
                var sun = Astronomy.GetSunPosition(new DateTime(2026, 6, 21, 10, 0, 0, DateTimeKind.Utc), 30.0444, 31.2357);
                var illum = Astronomy.GetMoonIllumination(new DateTime(2026, 12, 20, 20, 0, 0, DateTimeKind.Utc));
                return sun.AltitudeDeg > 40 && illum.Fraction >= 0 && illum.Fraction <= 1;
            });
            Check("Iqama evaluation (excludes Sunrise)", () =>
            {
                var s = new AppSettings { EnableIqamaCountdown = true, IqamaAsrMinutes = 15 };
                var day = new PrayerDayData { DateKey = "2026-12-20", Fajr = "05:10", Sunrise = "06:40", Dhuhr = "12:00", Asr = "14:50", Maghrib = "17:05", Isha = "18:30" };
                var atSunrise = DataServices.EvaluateSchedule(day, day, s, new DateTime(2026, 12, 20, 6, 42, 0));
                var duringAsr = DataServices.EvaluateSchedule(day, day, s, new DateTime(2026, 12, 20, 14, 55, 0));
                return !atSunrise.IsIqamaMode && duringAsr.IsIqamaMode && duringAsr.ActiveIqamaPrayer.Key == "Asr" && Math.Abs(duringAsr.TimeUntilIqama.TotalMinutes - 10.0) < 0.01;
            });
            Check("Layer A sky-only 1366x768 render", () =>
            {
                var ctx = new RenderContext { Width = 1366, Height = 768, WorkingAreaBottom = 728, Preview = PreviewScene.FullMoon, TodayPrayers = SamplePrayerDay() };
                using (var bmp = NativeWallpaperRenderer.RenderSkyOnly(ctx))
                {
                    return bmp.Width == 1366 && bmp.Height == 768;
                }
            });
            Check("Layer B HUD strip (32bppPArgb alpha)", () =>
            {
                var ctx = new RenderContext { Width = 1366, Height = 768, WorkingAreaBottom = 728, Preview = PreviewScene.IqamaPreview, TodayPrayers = SamplePrayerDay() };
                var (sw, sh) = HudRenderer.ComputeStripSize(1366, 728);
                using (var hud = HudRenderer.RenderStrip(ctx, sw, sh))
                {
                    return hud.Width == sw && hud.Height == sh &&
                           hud.PixelFormat == PixelFormat.Format32bppPArgb &&
                           hud.GetPixel(4, sh / 2).A == 0 && // Open sky gap stays 100% transparent
                           hud.GetPixel(sw / 2, 60).A > 150; // Top Clock card is visible
                }
            });
            Check("Composite 1366x768 Night + Day Iqama", () =>
            {
                var ctxN = new RenderContext { Width = 1366, Height = 768, WorkingAreaBottom = 728, Preview = PreviewScene.FullMoon, TodayPrayers = SamplePrayerDay() };
                var ctxD = new RenderContext { Width = 1366, Height = 768, WorkingAreaBottom = 728, Preview = PreviewScene.IqamaPreview, TodayPrayers = SamplePrayerDay() };
                using (var n = NativeWallpaperRenderer.RenderComposite(ctxN))
                using (var d = NativeWallpaperRenderer.RenderComposite(ctxD))
                {
                    return n.Width == 1366 && d.Height == 768;
                }
            });

            Console.WriteLine($"SUMMARY: {passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }

        private static int RenderSamples(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var day = SamplePrayerDay();
            var settings = new AppSettings { CityName = "القاهرة، مصر", Language = "ar", EnableIqamaCountdown = true, IqamaAsrMinutes = 15 };
            var weatherNight = new WeatherData { TemperatureC = 11, ApparentTemperatureC = 10, HumidityPercent = 72, WindSpeedKmh = 9, WeatherCode = 3, CloudCover = 82, IsDay = false, FetchedAtUtcIso = DateTime.UtcNow.ToString("o") };
            var weatherDay = new WeatherData { TemperatureC = 23, ApparentTemperatureC = 22, HumidityPercent = 42, WindSpeedKmh = 14, WeatherCode = 2, CloudCover = 38, IsDay = true, FetchedAtUtcIso = DateTime.UtcNow.ToString("o") };

            var nightCtx = new RenderContext
            {
                Width = 1366, Height = 768, WorkingAreaBottom = 728,
                Now = new DateTime(2026, 12, 20, 23, 6, 54),
                Settings = settings, Weather = weatherNight,
                TodayPrayers = day, TomorrowPrayers = day,
                Preview = PreviewScene.Real
            };
            string nightPath = Path.Combine(outDir, "universal_night_1366x768.png");
            using (var bmp = NativeWallpaperRenderer.RenderComposite(nightCtx)) bmp.Save(nightPath, ImageFormat.Png);

            var dayCtx = new RenderContext
            {
                Width = 1366, Height = 768, WorkingAreaBottom = 728,
                Now = new DateTime(2026, 12, 20, 14, 54, 32),
                Settings = settings, Weather = weatherDay,
                TodayPrayers = day, TomorrowPrayers = day,
                Preview = PreviewScene.IqamaPreview
            };
            string dayPath = Path.Combine(outDir, "universal_day_iqama_1366x768.png");
            using (var bmp = NativeWallpaperRenderer.RenderComposite(dayCtx)) bmp.Save(dayPath, ImageFormat.Png);

            Console.WriteLine("SAVED: " + nightPath);
            Console.WriteLine("SAVED: " + dayPath);
            return 0;
        }

        private static PrayerDayData SamplePrayerDay()
        {
            return new PrayerDayData
            {
                DateKey = "2026-12-20",
                HijriDay = "11",
                HijriMonthNumber = "7",
                HijriMonthAr = "رجب",
                HijriMonthEn = "Rajab",
                HijriYear = "1448",
                Fajr = "05:12",
                Sunrise = "06:44",
                Dhuhr = "11:58",
                Asr = "14:50",
                Maghrib = "17:04",
                Isha = "18:28"
            };
        }
    }
}
