using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using SkyPrayerWallpaper.Native;
using SkyPrayerWallpaper.Services;

namespace SkyPrayerWallpaper.UI;

public sealed class WallpaperForm : Form
{
    private readonly WallpaperHost _host = new();
    private readonly WebView2 _webView;
    private readonly uint _taskbarCreatedMsg;
    private readonly System.Windows.Forms.Timer _watchdogTimer;
    private readonly System.Windows.Forms.Timer _suspendTimer;
    private readonly System.Windows.Forms.Timer _reattachDelayTimer;
    private readonly System.Windows.Forms.Timer _startupCheck10sTimer;
    private readonly System.Windows.Forms.Timer _startupCheck25sTimer;
    private readonly System.Windows.Forms.Timer _dayWatchTimer;
    private readonly System.Windows.Forms.Timer _midnightTimer;

    private DateTime _lastObservedDate = DateTime.Now.Date;
    private string _lastTimeZoneId = TimeZoneInfo.Local.Id;
    private TimeSpan _lastUtcOffset = TimeZoneInfo.Local.GetUtcOffset(DateTime.Now);

    private bool _webReady;
    private bool _isPaused;
    private bool _isSuspended;
    private bool _multiMonitorSpan;
    private string? _pendingStateJson;
    private string? _pendingPreviewPreset;
    private bool _hasPendingPreview;

    public event Action? WebUiReady;
    public event Action<bool, bool>? DayOrTimeZoneChanged; // (monthChanged, timeZoneChanged)

    public WallpaperHost Host => _host;

    public WallpaperForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(10, 18, 38);
        DoubleBuffered = false;
        Enabled = false; // Completely click-through / non-interactive

        _taskbarCreatedMsg = NativeMethods.RegisterWindowMessage("TaskbarCreated");

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(10, 18, 38),
            Enabled = false
        };
        Controls.Add(_webView);

        _watchdogTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        _watchdogTimer.Tick += (_, _) =>
        {
            if (IsHandleCreated && !_host.IsStillAttached(Handle))
            {
                Logger.Log("Watchdog detected detached wallpaper; re-attaching...");
                ReattachWallpaper();
            }
        };

        _suspendTimer = new System.Windows.Forms.Timer { Interval = 8000 };
        _suspendTimer.Tick += async (_, _) =>
        {
            _suspendTimer.Stop();
            if (_isPaused && _webReady && !_isSuspended && _webView.CoreWebView2 is not null)
            {
                try
                {
                    _isSuspended = await _webView.CoreWebView2.TrySuspendAsync();
                }
                catch
                {
                    _isSuspended = false;
                }
            }
        };

        _reattachDelayTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _reattachDelayTimer.Tick += (_, _) =>
        {
            _reattachDelayTimer.Stop();
            ReattachWallpaper();
        };

        _startupCheck10sTimer = new System.Windows.Forms.Timer { Interval = 10_000 };
        _startupCheck10sTimer.Tick += (_, _) =>
        {
            _startupCheck10sTimer.Stop();
            Logger.Log("Startup verification (+10s): ensuring wallpaper sits behind desktop icons.");
            ReattachWallpaper();
        };

        _startupCheck25sTimer = new System.Windows.Forms.Timer { Interval = 25_000 };
        _startupCheck25sTimer.Tick += (_, _) =>
        {
            _startupCheck25sTimer.Stop();
            Logger.Log("Startup verification (+25s): ensuring wallpaper sits behind desktop icons.");
            ReattachWallpaper();
        };

        _dayWatchTimer = new System.Windows.Forms.Timer { Interval = 30_000 }; // Check every 30 seconds
        _dayWatchTimer.Tick += (_, _) => CheckDayOrTimeZoneChange();

        _midnightTimer = new System.Windows.Forms.Timer();
        _midnightTimer.Tick += (_, _) =>
        {
            _midnightTimer.Stop();
            CheckDayOrTimeZoneChange();
            ScheduleNextMidnightTick();
        };

        var bounds = ComputeTargetBounds(false);
        Bounds = bounds;
    }

    private void ScheduleNextMidnightTick()
    {
        var now = DateTime.Now;
        var nextMidnight = now.Date.AddDays(1).AddSeconds(1); // 00:00:01 sharp
        var delayMs = Math.Clamp((nextMidnight - now).TotalMilliseconds, 1000, int.MaxValue - 1000);
        _midnightTimer.Interval = (int)delayMs;
        _midnightTimer.Start();
    }

    private void CheckDayOrTimeZoneChange()
    {
        TimeZoneInfo.ClearCachedData();
        var now = DateTime.Now;
        var tz = TimeZoneInfo.Local;
        var offset = tz.GetUtcOffset(now);

        var dayChanged = now.Date != _lastObservedDate;
        var monthChanged = now.Year != _lastObservedDate.Year || now.Month != _lastObservedDate.Month;
        var tzChanged = !string.Equals(tz.Id, _lastTimeZoneId, StringComparison.Ordinal) || offset != _lastUtcOffset;

        if (dayChanged || tzChanged)
        {
            _lastObservedDate = now.Date;
            _lastTimeZoneId = tz.Id;
            _lastUtcOffset = offset;
            Logger.Log($"Day/TimeZone change detected (dayChanged={dayChanged}, monthChanged={monthChanged}, tzChanged={tzChanged}, date={now:yyyy-MM-dd}, offset={offset}).");
            DayOrTimeZoneChanged?.Invoke(monthChanged, tzChanged);
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= (int)(NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT);
            cp.ExStyle &= ~(int)NativeMethods.WS_EX_APPWINDOW;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_NCHITTEST)
        {
            m.Result = new IntPtr(NativeMethods.HTTRANSPARENT);
            return;
        }

        if (_taskbarCreatedMsg != 0 && m.Msg == _taskbarCreatedMsg)
        {
            Logger.Log("Explorer restarted (TaskbarCreated); scheduling wallpaper re-attach.");
            _reattachDelayTimer.Stop();
            _reattachDelayTimer.Start();
        }
        else if (m.Msg == NativeMethods.WM_DISPLAYCHANGE)
        {
            _reattachDelayTimer.Stop();
            _reattachDelayTimer.Start();
        }

        base.WndProc(ref m);
    }

    public Rectangle ComputeTargetBounds(bool multiMonitorSpan)
    {
        if (multiMonitorSpan)
        {
            var v = SystemInformation.VirtualScreen;
            return new Rectangle(v.Left, v.Top, v.Width, v.Height);
        }

        var primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        return primary;
    }

    public async Task InitializeAsync(bool multiMonitorSpan, bool isStartupLaunch = false)
    {
        _multiMonitorSpan = multiMonitorSpan;
        var targetBounds = ComputeTargetBounds(multiMonitorSpan);
        Bounds = targetBounds;

        // Ensure handle exists
        _ = Handle;

        if (isStartupLaunch)
        {
            Logger.Log("Cold-boot --startup mode: waiting 5s for Explorer/DWM initialization...");
            await Task.Delay(5000);
        }

        // Attach strictly behind desktop icons (30s retry window on cold boot, 15s otherwise)
        var maxWaitMs = isStartupLaunch ? 30_000 : 15_000;
        var attached = await _host.AttachWithRetryAsync(
            Handle,
            () => ComputeTargetBounds(_multiMonitorSpan),
            maxWaitMs: maxWaitMs,
            pollIntervalMs: 500);
        if (!attached)
        {
            Hide();
            Logger.Log("WallpaperForm.InitializeAsync: attach failed; keeping form hidden so desktop icons remain visible.");
        }
        _watchdogTimer.Start();
        _dayWatchTimer.Start();
        ScheduleNextMidnightTick();

        if (isStartupLaunch)
        {
            _startupCheck10sTimer.Stop();
            _startupCheck10sTimer.Start();
            _startupCheck25sTimer.Stop();
            _startupCheck25sTimer.Start();
        }

        try
        {
            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = AppPaths.WebView2BrowserArgs
            };
            var env = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: AppPaths.WebView2UserDataDir,
                options: options);

            await _webView.EnsureCoreWebView2Async(env);
            var core = _webView.CoreWebView2;

            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPinchZoomEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;

            core.SetVirtualHostNameToFolderMapping(
                "app.local",
                AppPaths.UiFolderPath,
                CoreWebView2HostResourceAccessKind.Allow);

            core.WebMessageReceived += (_, e) =>
            {
                try
                {
                    var text = e.TryGetWebMessageAsString();
                    using var doc = JsonDocument.Parse(text);
                    if (doc.RootElement.TryGetProperty("type", out var t) && t.GetString() == "ready")
                    {
                        _webReady = true;
                        FlushPendingMessages();
                        WebUiReady?.Invoke();
                    }
                }
                catch
                {
                    // Ignore malformed message
                }
            };

            core.NavigationCompleted += (_, e) =>
            {
                if (e.IsSuccess && !_webReady)
                {
                    _webReady = true;
                    FlushPendingMessages();
                    WebUiReady?.Invoke();
                }
            };

            core.Navigate("https://app.local/index.html");
            Logger.Log("WebView2 initialized and navigated to https://app.local/index.html");
        }
        catch (Exception ex)
        {
            Logger.LogError("WallpaperForm.InitializeAsync", ex);
        }
    }

    private void FlushPendingMessages()
    {
        if (_pendingStateJson is not null)
        {
            PostRawMessage(_pendingStateJson);
            _pendingStateJson = null;
        }
        if (_hasPendingPreview)
        {
            SetPreviewPreset(_pendingPreviewPreset);
            _hasPendingPreview = false;
        }
        if (_isPaused)
        {
            PostRawMessage(JsonSerializer.Serialize(new { type = "powerState", paused = true }));
        }
    }

    public void PushStateJson(string jsonPayload)
    {
        if (!_webReady || _webView.CoreWebView2 is null)
        {
            _pendingStateJson = jsonPayload;
            return;
        }

        ResumeIfSuspended();
        PostRawMessage(jsonPayload);
    }

    public void SetPreviewPreset(string? presetKey)
    {
        if (!_webReady || _webView.CoreWebView2 is null)
        {
            _pendingPreviewPreset = presetKey;
            _hasPendingPreview = true;
            return;
        }

        ResumeIfSuspended();
        var msg = JsonSerializer.Serialize(new { type = "preview", preset = presetKey });
        PostRawMessage(msg);
    }

    public void SetPaused(bool paused)
    {
        if (_isPaused == paused) return;
        _isPaused = paused;

        if (!_webReady || _webView.CoreWebView2 is null) return;

        if (paused)
        {
            PostRawMessage(JsonSerializer.Serialize(new { type = "powerState", paused = true }));
            _suspendTimer.Stop();
            _suspendTimer.Start();
        }
        else
        {
            _suspendTimer.Stop();
            ResumeIfSuspended();
            PostRawMessage(JsonSerializer.Serialize(new { type = "powerState", paused = false }));
        }
    }

    private void ResumeIfSuspended()
    {
        if (_isSuspended && _webView.CoreWebView2 is not null)
        {
            try
            {
                _webView.CoreWebView2.Resume();
            }
            catch
            {
                // Ignore if already resumed
            }
            _isSuspended = false;
        }
    }

    public void ApplyMonitorBounds(bool multiMonitorSpan)
    {
        _multiMonitorSpan = multiMonitorSpan;
        var bounds = ComputeTargetBounds(multiMonitorSpan);
        if (_host.IsStillAttached(Handle))
        {
            _host.Reposition(Handle, bounds);
        }
        else
        {
            _host.Attach(Handle, bounds);
        }
    }

    public void ReattachWallpaper()
    {
        if (!IsHandleCreated || IsDisposed) return;
        var bounds = ComputeTargetBounds(_multiMonitorSpan);
        if (!_host.Attach(Handle, bounds))
        {
            Hide();
            Logger.Log("WallpaperForm.ReattachWallpaper: attach failed; keeping form hidden so desktop icons remain visible.");
        }
    }

    private void PostRawMessage(string json)
    {
        try
        {
            _webView.CoreWebView2?.PostWebMessageAsString(json);
        }
        catch (Exception ex)
        {
            Logger.LogError("WallpaperForm.PostRawMessage", ex);
        }
    }

    public void CleanShutdown()
    {
        _watchdogTimer.Stop();
        _suspendTimer.Stop();
        _reattachDelayTimer.Stop();
        _startupCheck10sTimer.Stop();
        _startupCheck25sTimer.Stop();
        _dayWatchTimer.Stop();
        _midnightTimer.Stop();
        try
        {
            _host.DetachAndRestoreWallpaper(Handle);
        }
        catch (Exception ex)
        {
            Logger.LogError("WallpaperForm.CleanShutdown", ex);
        }
        Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _watchdogTimer.Dispose();
            _suspendTimer.Dispose();
            _reattachDelayTimer.Dispose();
            _startupCheck10sTimer.Dispose();
            _startupCheck25sTimer.Dispose();
            _dayWatchTimer.Dispose();
            _midnightTimer.Dispose();
            _webView.Dispose();
        }
        base.Dispose(disposing);
    }
}
