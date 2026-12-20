using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using SkyPrayerWallpaper.Native;

namespace SkyPrayerWallpaper.Services;

public sealed class PerformanceGuard : IDisposable
{
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly uint _ownPid;
    private readonly HashSet<string> _ignoredClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "TopLevelOverflowWindow",
        "Xaml_WindowedPopupClass",
        "Windows.UI.Core.CoreWindow",
        "MultitaskingViewFrame",
        "ForegroundStaging",
        "EdgeUiInputTopWndClass",
        "Shell_InputSwitchTopLevelWindow",
        "TaskListThumbnailWnd",
        "DummyDWMListenerWindow",
        "ApplicationManager_DesktopShellWindow"
    };

    private bool _enabled = true;
    private bool _multiMonitorSpan;
    private bool _isSessionLocked;
    private bool _lastShouldPause;
    private string _lastReason = "";
    private Rectangle _targetBounds;
    private bool _disposed;

    public event Action<bool, string>? AutoPauseChanged;

    public bool IsAutoPaused => _lastShouldPause;
    public string PauseReason => _lastReason;

    public PerformanceGuard()
    {
        _ownPid = (uint)Environment.ProcessId;
        _targetBounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);

        _pollTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _pollTimer.Tick += (_, _) => Evaluate();

        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    public void Start() => _pollTimer.Start();
    public void Stop() => _pollTimer.Stop();

    public void Configure(bool enabled, bool multiMonitorSpan, Rectangle targetBounds)
    {
        _enabled = enabled;
        _multiMonitorSpan = multiMonitorSpan;
        _targetBounds = targetBounds;
        Evaluate();
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
            _isSessionLocked = true;
        else if (e.Reason == SessionSwitchReason.SessionUnlock)
            _isSessionLocked = false;

        Evaluate();
    }

    private void Evaluate()
    {
        bool shouldPause = false;
        string reason = "";

        if (_isSessionLocked)
        {
            shouldPause = true;
            reason = "locked";
        }
        else if (_enabled)
        {
            if (IsBatterySaverActive())
            {
                shouldPause = true;
                reason = "battery-saver";
            }
            else if (IsAnyWindowCoveringDesktop(out var coverReason))
            {
                shouldPause = true;
                reason = coverReason;
            }
        }

        if (shouldPause != _lastShouldPause || reason != _lastReason)
        {
            _lastShouldPause = shouldPause;
            _lastReason = reason;
            Logger.Log($"PerformanceGuard: paused={shouldPause} (reason={(string.IsNullOrEmpty(reason) ? "desktop-clear" : reason)})");
            AutoPauseChanged?.Invoke(shouldPause, reason);
        }
    }

    private static bool IsBatterySaverActive()
    {
        try
        {
            if (NativeMethods.GetSystemPowerStatus(out var status))
            {
                return status.SystemStatusFlag == 1;
            }
        }
        catch
        {
            // Ignore power query failures.
        }
        return false;
    }

    /// <summary>
    /// Enumerates ALL visible top-level windows (not only GetForegroundWindow) so that
    /// even when a small window (e.g. Task Manager) sits on top of a maximized browser/app,
    /// the wallpaper stays paused at 0% GPU.
    /// </summary>
    private bool IsAnyWindowCoveringDesktop(out string reason)
    {
        bool found = false;
        string foundReason = "";
        var primaryWorkArea = Screen.PrimaryScreen?.WorkingArea ?? _targetBounds;

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (hwnd == IntPtr.Zero) return true;

            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == _ownPid) return true;

            if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd)) return true;

            // Skip cloaked UWP / virtual-desktop-hidden windows
            if (IsWindowCloaked(hwnd)) return true;

            // Skip floating tool windows
            var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
            if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;

            var className = GetWindowClass(hwnd);
            if (_ignoredClasses.Contains(className)) return true;

            if (!NativeMethods.GetWindowRect(hwnd, out var rect)) return true;
            var winRect = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            if (winRect.Width < 200 || winRect.Height < 150) return true;

            var workArea = primaryWorkArea;
            if (_multiMonitorSpan)
            {
                var hMon = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
                var mi = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
                if (NativeMethods.GetMonitorInfo(hMon, ref mi))
                {
                    workArea = Rectangle.FromLTRB(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
                }
            }
            else if (!winRect.IntersectsWith(workArea))
            {
                return true;
            }

            if (NativeMethods.IsZoomed(hwnd))
            {
                found = true;
                foundReason = "maximized";
                return false;
            }

            var intersect = Rectangle.Intersect(winRect, workArea);
            var workAreaPx = (long)workArea.Width * workArea.Height;
            if (workAreaPx > 0)
            {
                var coveredPx = (long)intersect.Width * intersect.Height;
                if ((double)coveredPx / workAreaPx >= 0.80)
                {
                    found = true;
                    foundReason = "covered";
                    return false;
                }
            }

            return true;
        }, IntPtr.Zero);

        reason = foundReason;
        return found;
    }

    private static bool IsWindowCloaked(IntPtr hwnd)
    {
        try
        {
            var hr = NativeMethods.DwmGetWindowAttribute(
                hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int));
            return hr == 0 && cloaked != 0;
        }
        catch
        {
            return false;
        }
    }

    private static string GetWindowClass(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        var len = NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString() : string.Empty;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _pollTimer.Stop();
        _pollTimer.Dispose();
    }
}
