using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SkyPrayerUniversal
{
    public sealed class TrayAppContext : ApplicationContext
    {
        private readonly NotifyIcon _tray;
        private readonly System.Windows.Forms.Timer _tickTimer;
        private readonly System.Windows.Forms.Timer _renderTimer;
        private readonly HashSet<string> _firedNotifications = new HashSet<string>();
        private readonly bool _openSettingsOnStart;
        private readonly bool _isFirstRun;
        private readonly EventWaitHandle _openSettingsEvent;
        private readonly SynchronizationContext _uiSync;

        private AppSettings _settings;
        private AppCacheData _cache;
        private PreviewScene _preview = PreviewScene.Real;
        private DateTime _lastWeatherRefreshUtc = DateTime.MinValue;
        private DateTime _lastRenderedDate = DateTime.MinValue;
        private bool _isOffline;
        private bool _isRefreshingData;
        private bool _settingsOpen;
        private SettingsDialog _activeDialog;
        private bool _exiting;

        public TrayAppContext(bool openSettingsOnStart, EventWaitHandle openSettingsEvent)
        {
            _openSettingsOnStart = openSettingsOnStart;
            _openSettingsEvent = openSettingsEvent;
            _uiSync = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

            _isFirstRun = !File.Exists(AppPaths.SettingsPath);
            _settings = JsonStore.Load<AppSettings>(AppPaths.SettingsPath) ?? new AppSettings();
            _settings.Sanitize();
            _cache = JsonStore.Load<AppCacheData>(AppPaths.CachePath) ?? new AppCacheData();

            if (_settings.StartWithWindows)
            {
                StartupHelper.SetStartWithWindows(true);
            }
            StartupHelper.EnsureStartMenuShortcut();

            _tray = new NotifyIcon
            {
                Icon = AppIconHelper.LoadAppIcon(),
                Text = "SkyPrayer Universal",
                Visible = true,
                ContextMenuStrip = BuildContextMenu()
            };
            _tray.DoubleClick += (s, e) => OpenSettings();

            SystemEvents.DisplaySettingsChanged += OnDisplayOrPowerChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;

            // Listen for --settings IPC signal from second launches
            if (_openSettingsEvent != null)
            {
                ThreadPool.RegisterWaitForSingleObject(_openSettingsEvent, (state, timedOut) =>
                {
                    if (!_exiting && !timedOut)
                    {
                        _uiSync.Post(_ => OpenSettings(), null);
                    }
                }, null, -1, false);
            }

            // Lightweight 1-second timer strictly for notifications, midnight rollover, and 15-min weather sync
            _tickTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _tickTimer.Tick += OnTick;
            _tickTimer.Start();

            // Exact minute-boundary wallpaper refresh timer (second == 0 + 250ms buffer) — 0% GPU, zero flicker
            _renderTimer = new System.Windows.Forms.Timer();
            _renderTimer.Tick += OnMinuteBoundaryRender;

            // Render immediately from cached/default data so desktop lights up in <1 second
            RenderAndApplyNow();
            ScheduleNextMinuteRender();

            // Kick off background live sync + optional auto-location
            Task.Run(StartupSyncAsync);

            if (_openSettingsOnStart)
            {
                _uiSync.Post(_ => OpenSettings(), null);
            }
        }

        private ContextMenuStrip BuildContextMenu()
        {
            bool en = _settings.Language == "en";
            var menu = new ContextMenuStrip { RightToLeft = en ? RightToLeft.No : RightToLeft.Yes };

            var miRefresh = new ToolStripMenuItem(en ? "Refresh Now" : "تحديث الآن");
            miRefresh.Click += async (s, e) => await RefreshLiveDataAsync(force: true);

            var miSettings = new ToolStripMenuItem(en ? "Settings..." : "الإعدادات...");
            miSettings.Click += (s, e) => OpenSettings();

            var miPreview = new ToolStripMenuItem(en ? "Preview Day & Weather" : "اختبار أوقات اليوم والطقس");
            AddPreviewItem(miPreview, PreviewScene.Real, en ? "Live (Auto)" : "الوضع الحقيقي (تلقائي)");
            miPreview.DropDownItems.Add(new ToolStripSeparator());
            AddPreviewItem(miPreview, PreviewScene.Morning, en ? "Clear Morning" : "صباح مشمس");
            AddPreviewItem(miPreview, PreviewScene.GoldenSunset, en ? "Golden Sunset" : "غروب ذهبي");
            AddPreviewItem(miPreview, PreviewScene.FullMoon, en ? "Full Moon (NASA)" : "ليلة بدر مكتمل");
            AddPreviewItem(miPreview, PreviewScene.CrescentMoon, en ? "Crescent Moon" : "ليلة هلال");
            AddPreviewItem(miPreview, PreviewScene.NightNoMoon, en ? "Night (No Moon)" : "ليل بدون قمر");
            AddPreviewItem(miPreview, PreviewScene.Cloudy, en ? "Cloudy" : "غائم");
            AddPreviewItem(miPreview, PreviewScene.Rain, en ? "Rain" : "ممطر");
            AddPreviewItem(miPreview, PreviewScene.IqamaPreview, en ? "Preview Iqama Countdown" : "معاينة عدّاد الإقامة (اختبار)");

            var miStartup = new ToolStripMenuItem(en ? "Start with Windows" : "التشغيل تلقائياً مع ويندوز")
            {
                CheckOnClick = true,
                Checked = _settings.StartWithWindows
            };
            miStartup.Click += (s, e) =>
            {
                _settings.StartWithWindows = miStartup.Checked;
                JsonStore.Save(AppPaths.SettingsPath, _settings);
                StartupHelper.SetStartWithWindows(_settings.StartWithWindows);
            };

            var miExit = new ToolStripMenuItem(en ? "Exit" : "خروج");
            miExit.Click += (s, e) => ExitApplication();

            menu.Items.Add(miRefresh);
            menu.Items.Add(miSettings);
            menu.Items.Add(miPreview);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miStartup);
            menu.Items.Add(miExit);
            return menu;
        }

        private void AddPreviewItem(ToolStripMenuItem parent, PreviewScene scene, string label)
        {
            var item = new ToolStripMenuItem(label) { Checked = _preview == scene };
            item.Click += (s, e) =>
            {
                _preview = scene;
                _tray.ContextMenuStrip = BuildContextMenu();
                RenderAndApplyNow();
            };
            parent.DropDownItems.Add(item);
        }

        private async Task StartupSyncAsync()
        {
            try
            {
                bool detected = false;
                if (_settings.AutoDetectLocation)
                {
                    var loc = await DataServices.TryDetectNativeLocationAsync().ConfigureAwait(false);
                    if (loc != null)
                    {
                        detected = true;
                        double dist = DataServices.DistanceKm(_settings.Latitude, _settings.Longitude, loc.Latitude, loc.Longitude);
                        if (_isFirstRun || dist > 5.0)
                        {
                            _settings.CityName = loc.DisplayName;
                            _settings.Latitude = loc.Latitude;
                            _settings.Longitude = loc.Longitude;
                            JsonStore.Save(AppPaths.SettingsPath, _settings);
                            AppLogger.Info("Auto-detected location: " + loc.DisplayName);
                        }
                    }
                }

                await RefreshLiveDataAsync(force: true).ConfigureAwait(false);

                // First-run friend experience: open Settings once if location wasn't auto-detected
                if (_isFirstRun && !detected && !_openSettingsOnStart)
                {
                    JsonStore.Save(AppPaths.SettingsPath, _settings);
                    _uiSync.Post(_ => OpenSettings(), null);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("StartupSyncAsync warning: " + ex.Message);
            }
        }

        private async Task RefreshLiveDataAsync(bool force)
        {
            if (_isRefreshingData || _exiting) return;
            _isRefreshingData = true;
            try
            {
                string monthKey = DateTime.Now.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                bool locChanged = DataServices.DistanceKm(_cache.Latitude, _cache.Longitude, _settings.Latitude, _settings.Longitude) > 1.0
                                  || _cache.PrayerMethod != _settings.PrayerMethod;

                var weather = await DataServices.FetchWeatherAsync(_settings.Latitude, _settings.Longitude).ConfigureAwait(false);
                if (weather != null)
                {
                    _cache.Weather = weather;
                    _lastWeatherRefreshUtc = DateTime.UtcNow;
                    _isOffline = false;
                }

                if (force || locChanged || _cache.WeatherMonthKey != monthKey || _cache.PrayerDays.Count == 0)
                {
                    var monthDays = await DataServices.FetchPrayerMonthAsync(
                        _settings.Latitude, _settings.Longitude, _settings.PrayerMethod,
                        DateTime.Now.Year, DateTime.Now.Month).ConfigureAwait(false);
                    if (monthDays.Count > 0)
                    {
                        _cache.PrayerDays = monthDays;
                        _cache.WeatherMonthKey = monthKey;
                        _cache.Latitude = _settings.Latitude;
                        _cache.Longitude = _settings.Longitude;
                        _cache.PrayerMethod = _settings.PrayerMethod;
                    }
                }

                JsonStore.Save(AppPaths.CachePath, _cache);
                _uiSync.Post(_ => RenderAndApplyNow(), null);
            }
            catch (Exception ex)
            {
                _isOffline = true;
                AppLogger.Warn("Live sync offline/failed: " + ex.Message);
                _uiSync.Post(_ => RenderAndApplyNow(), null);
            }
            finally
            {
                _isRefreshingData = false;
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_exiting) return;
            DateTime now = DateTime.Now;

            // Midnight rollover
            if (_lastRenderedDate != DateTime.MinValue && now.Date != _lastRenderedDate.Date)
            {
                _firedNotifications.Clear();
                Task.Run(() => RefreshLiveDataAsync(force: now.Month != _lastRenderedDate.Month));
            }

            // 15-minute weather refresh
            if ((DateTime.UtcNow - _lastWeatherRefreshUtc).TotalMinutes >= 15.0)
            {
                Task.Run(() => RefreshLiveDataAsync(force: false));
            }

            // Notification checks (Adhan + 10 min reminder + Iqama)
            var (today, tomorrow) = GetTodayAndTomorrow();
            var schedule = DataServices.EvaluateSchedule(today, tomorrow, _settings, now);
            CheckNotifications(schedule, now);
        }

        private void OnMinuteBoundaryRender(object sender, EventArgs e)
        {
            if (_exiting) return;
            _renderTimer.Stop();
            RenderAndApplyNow();
            ScheduleNextMinuteRender();
        }

        private void ScheduleNextMinuteRender()
        {
            if (_exiting) return;
            DateTime now = DateTime.Now;
            int delayMs = Math.Max(500, 60000 - (now.Second * 1000 + now.Millisecond) + 250);
            _renderTimer.Interval = delayMs;
            _renderTimer.Start();
        }

        private void CheckNotifications(ScheduleEvaluation schedule, DateTime now)
        {
            string dateKey = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            bool en = _settings.Language == "en";

            foreach (var item in schedule.Items)
            {
                if (!item.IsFard) continue;
                string name = en ? item.NameEn : item.NameAr;

                if (_settings.NotifyBeforePrayer)
                {
                    double diffMin = (item.Time - now).TotalMinutes;
                    if (diffMin > 9.0 && diffMin <= 10.1)
                    {
                        string key = dateKey + ":pre:" + item.Key;
                        if (_firedNotifications.Add(key))
                        {
                            ShowBalloon(
                                en ? "Upcoming Prayer: " + name : "اقتربت صلاة " + name,
                                en ? "In about 10 minutes" : "بعد حوالي 10 دقائق");
                        }
                    }
                }

                if (_settings.NotifyAtPrayer)
                {
                    double secSince = (now - item.Time).TotalSeconds;
                    if (secSince >= 0 && secSince < 30)
                    {
                        string key = dateKey + ":adhan:" + item.Key;
                        if (_firedNotifications.Add(key))
                        {
                            int iqMins = _settings.EnableIqamaCountdown ? _settings.GetIqamaMinutes(item.Key) : 0;
                            string body = iqMins > 0
                                ? (en ? $"Iqama in {iqMins} minutes" : $"المتبقي على الإقامة: {iqMins} دقيقة")
                                : (en ? "May Allah accept your prayer" : "تقبل الله طاعتكم");
                            ShowBalloon(
                                en ? $"Time for {name} Adhan" : $"حان الآن موعد أذان {name}",
                                body);
                        }
                    }
                }

                if (_settings.EnableIqamaCountdown && _settings.NotifyAtIqama)
                {
                    int iqMins = _settings.GetIqamaMinutes(item.Key);
                    if (iqMins > 0)
                    {
                        DateTime iqTime = item.Time.AddMinutes(iqMins);
                        double secSinceIq = (now - iqTime).TotalSeconds;
                        if (secSinceIq >= 0 && secSinceIq < 30)
                        {
                            string key = dateKey + ":iqama:" + item.Key;
                            if (_firedNotifications.Add(key))
                            {
                                ShowBalloon(
                                    en ? $"Iqama time for {name}" : $"حان الآن وقت إقامة صلاة {name}",
                                    en ? "Line up for prayer" : "أقيموا الصلاة");
                            }
                        }
                    }
                }
            }
        }

        private void ShowBalloon(string title, string body)
        {
            try
            {
                _tray.ShowBalloonTip(7000, title, body, ToolTipIcon.Info);
            }
            catch { }
        }

        private void RenderAndApplyNow()
        {
            try
            {
                var screen = Screen.PrimaryScreen;
                DateTime now = DateTime.Now;
                var (today, tomorrow) = GetTodayAndTomorrow();
                var schedule = DataServices.EvaluateSchedule(today, tomorrow, _settings, now);

                var ctx = new RenderContext
                {
                    Width = screen.Bounds.Width,
                    Height = screen.Bounds.Height,
                    WorkingAreaBottom = screen.WorkingArea.Bottom - screen.Bounds.Top,
                    Now = now,
                    Settings = _settings,
                    Weather = _cache.Weather ?? new WeatherData(),
                    TodayPrayers = today,
                    TomorrowPrayers = tomorrow,
                    IsOffline = _isOffline,
                    Preview = _preview
                };

                using (var bmp = NativeWallpaperRenderer.Render(ctx))
                {
                    NativeWallpaperApplier.ApplyBitmap(bmp);
                }

                _lastRenderedDate = now.Date;
                if (_renderTimer != null && !_exiting)
                {
                    ScheduleNextMinuteRender();
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("RenderAndApplyNow failed", ex);
            }
        }

        private (PrayerDayData today, PrayerDayData tomorrow) GetTodayAndTomorrow()
        {
            string tKey = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string nKey = DateTime.Now.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            PrayerDayData today = null, tomorrow = null;
            _cache.PrayerDays?.TryGetValue(tKey, out today);
            _cache.PrayerDays?.TryGetValue(nKey, out tomorrow);
            return (today, tomorrow);
        }

        private void OpenSettings()
        {
            if (_settingsOpen && _activeDialog != null)
            {
                if (_activeDialog.WindowState == FormWindowState.Minimized) _activeDialog.WindowState = FormWindowState.Normal;
                _activeDialog.Activate();
                return;
            }

            _settingsOpen = true;
            try
            {
                using (var dlg = new SettingsDialog(_settings))
                {
                    _activeDialog = dlg;
                    if (dlg.ShowDialog() == DialogResult.OK && dlg.ResultSettings != null)
                    {
                        _settings = dlg.ResultSettings;
                        JsonStore.Save(AppPaths.SettingsPath, _settings);
                        StartupHelper.SetStartWithWindows(_settings.StartWithWindows);
                        _tray.ContextMenuStrip = BuildContextMenu();
                        RenderAndApplyNow();
                        Task.Run(() => RefreshLiveDataAsync(force: true));
                    }
                }
            }
            finally
            {
                _activeDialog = null;
                _settingsOpen = false;
            }
        }

        private void OnDisplayOrPowerChanged(object sender, EventArgs e)
        {
            _uiSync.Post(_ => RenderAndApplyNow(), null);
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
            {
                _uiSync.Post(_ => RenderAndApplyNow(), null);
                Task.Run(() => RefreshLiveDataAsync(force: true));
            }
        }

        private void OnNetworkChanged(object sender, EventArgs e)
        {
            Task.Run(async () =>
            {
                await Task.Delay(5000).ConfigureAwait(false);
                if (!_exiting) await RefreshLiveDataAsync(force: false).ConfigureAwait(false);
            });
        }

        private void ExitApplication()
        {
            _exiting = true;
            _tickTimer.Stop();
            _tickTimer.Dispose();
            _renderTimer.Stop();
            _renderTimer.Dispose();
            SystemEvents.DisplaySettingsChanged -= OnDisplayOrPowerChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            NetworkChange.NetworkAddressChanged -= OnNetworkChanged;

            if (_settings.RestoreWallpaperOnExit)
            {
                NativeWallpaperApplier.RestoreOriginalWallpaper();
            }

            _tray.Visible = false;
            _tray.Dispose();
            ExitThread();
        }
    }
}
