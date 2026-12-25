using System.Runtime.InteropServices;
using Microsoft.Win32;
using SkyPrayerWallpaper.Services;

namespace SkyPrayerWallpaper.Native;

public sealed record DesktopHierarchyInfo(
    IntPtr Progman,
    IntPtr DefViewInProgman,
    IntPtr ChildWorkerWInProgman,
    IntPtr TopLevelDefViewOwner,
    IntPtr TopLevelDefView,
    IntPtr SiblingWorkerW)
{
    public string DetectedLayout =>
        Environment.OSVersion.Version.Build >= 26100
            ? (DefViewInProgman != IntPtr.Zero
                ? $"Win11-24H2+-RaisedDesktop (Progman, Build {Environment.OSVersion.Version.Build})"
                : TopLevelDefViewOwner != IntPtr.Zero
                    ? $"Win11-24H2+-SiblingWorkerW (Build {Environment.OSVersion.Version.Build})"
                    : $"Unknown (Build {Environment.OSVersion.Version.Build})")
            : (TopLevelDefViewOwner != IntPtr.Zero
                ? $"Classic-Sibling-WorkerW (Win10/Win11<=23H2, Build {Environment.OSVersion.Version.Build})"
                : DefViewInProgman != IntPtr.Zero
                    ? $"Classic-Progman-NoWorkerW (Build {Environment.OSVersion.Version.Build})"
                    : $"Unknown (Build {Environment.OSVersion.Version.Build})");
}

public sealed class WallpaperHost
{
    public IntPtr AttachedParent { get; private set; }
    public IntPtr ShellDefViewHandle { get; private set; }
    public string Mode { get; private set; } = "Detached";

    public static DesktopHierarchyInfo InspectDesktopHierarchy()
    {
        var progman = NativeMethods.FindWindow("Progman", null);
        var defViewInProgman = progman != IntPtr.Zero
            ? NativeMethods.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null)
            : IntPtr.Zero;
        var childWorkerW = progman != IntPtr.Zero
            ? NativeMethods.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null)
            : IntPtr.Zero;

        IntPtr topOwner = IntPtr.Zero;
        IntPtr topDefView = IntPtr.Zero;
        IntPtr siblingWorkerW = IntPtr.Zero;

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            var dv = NativeMethods.FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (dv != IntPtr.Zero)
            {
                topOwner = hwnd;
                topDefView = dv;
                if (hwnd != progman)
                {
                    siblingWorkerW = NativeMethods.FindWindowEx(IntPtr.Zero, hwnd, "WorkerW", null);
                }
                return false;
            }
            return true;
        }, IntPtr.Zero);

        return new DesktopHierarchyInfo(
            progman, defViewInProgman, childWorkerW, topOwner, topDefView, siblingWorkerW);
    }

    public static bool IsDesktopShellReady()
    {
        var info = InspectDesktopHierarchy();
        return info.DefViewInProgman != IntPtr.Zero || info.TopLevelDefView != IntPtr.Zero;
    }

    public async Task<bool> AttachWithRetryAsync(
        IntPtr windowHandle,
        Func<Rectangle> boundsProvider,
        int maxWaitMs = 15_000,
        int pollIntervalMs = 500)
    {
        var deadline = Environment.TickCount64 + maxWaitMs;
        var loggedWait = false;

        while (Environment.TickCount64 < deadline)
        {
            if (IsDesktopShellReady())
            {
                var bounds = boundsProvider();
                if (Attach(windowHandle, bounds))
                    return true;
            }

            if (!loggedWait)
            {
                Logger.Log($"Waiting for desktop shell (Progman + SHELLDLL_DefView) to become ready (up to {maxWaitMs / 1000}s)...");
                loggedWait = true;
            }

            await Task.Delay(pollIntervalMs);
        }

        Logger.Log("Desktop shell wait reached timeout; attempting final Attach.");
        return Attach(windowHandle, boundsProvider());
    }

    public bool Attach(IntPtr windowHandle, Rectangle targetScreenBounds)
    {
        if (windowHandle == IntPtr.Zero) return false;

        var progman = NativeMethods.FindWindow("Progman", null);
        if (progman == IntPtr.Zero)
        {
            Logger.Log("WallpaperHost.Attach: Progman not found.");
            return false;
        }

        var osBuild = Environment.OSVersion.Version.Build;
        var isWin11_24H2OrLater = osBuild >= 26100;

        // Request Windows to spawn/raise the desktop WorkerW layer behind icons.
        NativeMethods.SendMessageTimeout(
            progman, 0x052C, new IntPtr(0x0D), new IntPtr(0x01),
            NativeMethods.SMTO_NORMAL | NativeMethods.SMTO_ABORTIFHUNG, 1000, out _);

        var info = InspectDesktopHierarchy();

        if (!isWin11_24H2OrLater)
        {
            // Strict Windows 10 & Windows 11 <= 23H2 path (Build < 26100):
            // NEVER parent directly to Progman, because on Windows 10 that covers SHELLDLL_DefView (desktop icons).
            if (info.SiblingWorkerW == IntPtr.Zero)
            {
                NativeMethods.SendMessageTimeout(
                    progman, 0x052C, IntPtr.Zero, IntPtr.Zero,
                    NativeMethods.SMTO_NORMAL | NativeMethods.SMTO_ABORTIFHUNG, 1000, out _);
                info = InspectDesktopHierarchy();
            }

            // Give Windows 10 Explorer up to ~500ms to finish spawning the sibling WorkerW behind SHELLDLL_DefView.
            for (int attempt = 0; attempt < 5 && info.SiblingWorkerW == IntPtr.Zero; attempt++)
            {
                Thread.Sleep(100);
                info = InspectDesktopHierarchy();
            }

            if (info.SiblingWorkerW != IntPtr.Zero)
            {
                PrepareAsEmbeddedWallpaperWindow(windowHandle);

                var prevParent = NativeMethods.SetParent(windowHandle, info.SiblingWorkerW);
                var setParentErr = Marshal.GetLastWin32Error();
                if (prevParent == IntPtr.Zero)
                {
                    Logger.Log($"WallpaperHost.Attach: SetParent returned NULL on OSBuild={osBuild} (WorkerW=0x{info.SiblingWorkerW:X}, LastWin32Error={setParentErr}).");
                }

                var rect = new NativeMethods.RECT
                {
                    Left = targetScreenBounds.Left,
                    Top = targetScreenBounds.Top,
                    Right = targetScreenBounds.Right,
                    Bottom = targetScreenBounds.Bottom
                };
                NativeMethods.MapWindowPoints(IntPtr.Zero, info.SiblingWorkerW, ref rect, 2);

                NativeMethods.SetWindowPos(
                    windowHandle,
                    IntPtr.Zero,
                    rect.Left,
                    rect.Top,
                    rect.Right - rect.Left,
                    rect.Bottom - rect.Top,
                    NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);

                var actualParent = NativeMethods.GetAncestor(windowHandle, NativeMethods.GA_PARENT);
                if (actualParent != info.SiblingWorkerW)
                {
                    NativeMethods.ShowWindow(windowHandle, NativeMethods.SW_HIDE);
                    AttachedParent = IntPtr.Zero;
                    ShellDefViewHandle = IntPtr.Zero;
                    Mode = "Detached";
                    Logger.Log($"WallpaperHost.Attach: SAFETY HIDE on OSBuild={osBuild} — GetAncestor(GA_PARENT)=0x{actualParent:X} != WorkerW=0x{info.SiblingWorkerW:X} (SetParentLastError={setParentErr}).");
                    return false;
                }

                AttachedParent = info.SiblingWorkerW;
                ShellDefViewHandle = info.TopLevelDefView != IntPtr.Zero ? info.TopLevelDefView : info.DefViewInProgman;
                Mode = "Classic-Sibling-WorkerW";
                Logger.Log($"WallpaperHost attached via {Mode} (OSBuild={osBuild}, WorkerW=0x{info.SiblingWorkerW:X}, DefViewOwner=0x{info.TopLevelDefViewOwner:X}, ClientRect=({rect.Left},{rect.Top},{rect.Right - rect.Left}x{rect.Bottom - rect.Top}))");
                return true;
            }

            NativeMethods.ShowWindow(windowHandle, NativeMethods.SW_HIDE);
            Logger.Log($"WallpaperHost.Attach: sibling WorkerW not ready on OSBuild={osBuild} (Progman=0x{progman:X}, TopLevelDefViewOwner=0x{info.TopLevelDefViewOwner:X}); hidden and refusing to parent to Progman so desktop icons stay visible.");
            return false;
        }

        // Branch A (Windows 11 24H2+ / Build >= 26100): raised desktop — SHELLDLL_DefView lives directly under Progman.
        if (info.DefViewInProgman != IntPtr.Zero)
        {
            PrepareAsEmbeddedWallpaperWindow(windowHandle);
            NativeMethods.SetParent(windowHandle, progman);

            var pt = new NativeMethods.POINT { X = targetScreenBounds.Left, Y = targetScreenBounds.Top };
            NativeMethods.ScreenToClient(progman, ref pt);

            // Place strictly immediately behind SHELLDLL_DefView (desktop icons) and above WorkerW wallpaper layer.
            NativeMethods.SetWindowPos(
                windowHandle,
                info.DefViewInProgman,
                pt.X, pt.Y,
                targetScreenBounds.Width, targetScreenBounds.Height,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_FRAMECHANGED);

            var actualParent = NativeMethods.GetAncestor(windowHandle, NativeMethods.GA_PARENT);
            AttachedParent = progman;
            ShellDefViewHandle = info.DefViewInProgman;
            Mode = "Win11-24H2-Progman";
            Logger.Log($"WallpaperHost attached via {Mode} (OSBuild={osBuild}, Progman=0x{progman:X}, DefView=0x{info.DefViewInProgman:X}, ChildWorkerW=0x{info.ChildWorkerWInProgman:X}, Ancestor=0x{actualParent:X}, Bounds={targetScreenBounds})");
            return actualParent == progman;
        }

        // Branch B (Win11 24H2+ fallback if classic sibling WorkerW layout is active).
        if (info.TopLevelDefViewOwner != IntPtr.Zero && info.SiblingWorkerW != IntPtr.Zero)
        {
            PrepareAsEmbeddedWallpaperWindow(windowHandle);
            var prevParent = NativeMethods.SetParent(windowHandle, info.SiblingWorkerW);
            var setParentErr = Marshal.GetLastWin32Error();
            if (prevParent == IntPtr.Zero)
            {
                Logger.Log($"WallpaperHost.Attach(BranchB): SetParent returned NULL (WorkerW=0x{info.SiblingWorkerW:X}, LastWin32Error={setParentErr}).");
            }

            var rect = new NativeMethods.RECT
            {
                Left = targetScreenBounds.Left,
                Top = targetScreenBounds.Top,
                Right = targetScreenBounds.Right,
                Bottom = targetScreenBounds.Bottom
            };
            NativeMethods.MapWindowPoints(IntPtr.Zero, info.SiblingWorkerW, ref rect, 2);

            NativeMethods.SetWindowPos(
                windowHandle,
                IntPtr.Zero,
                rect.Left,
                rect.Top,
                rect.Right - rect.Left,
                rect.Bottom - rect.Top,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);

            var actualParent = NativeMethods.GetAncestor(windowHandle, NativeMethods.GA_PARENT);
            if (actualParent != info.SiblingWorkerW)
            {
                NativeMethods.ShowWindow(windowHandle, NativeMethods.SW_HIDE);
                AttachedParent = IntPtr.Zero;
                ShellDefViewHandle = IntPtr.Zero;
                Mode = "Detached";
                Logger.Log($"WallpaperHost.Attach(BranchB): SAFETY HIDE — GetAncestor(GA_PARENT)=0x{actualParent:X} != WorkerW=0x{info.SiblingWorkerW:X}.");
                return false;
            }

            AttachedParent = info.SiblingWorkerW;
            ShellDefViewHandle = info.TopLevelDefView;
            Mode = "Classic-Sibling-WorkerW";
            Logger.Log($"WallpaperHost attached via {Mode} (OSBuild={osBuild}, WorkerW=0x{info.SiblingWorkerW:X}, DefViewOwner=0x{info.TopLevelDefViewOwner:X}, Bounds={targetScreenBounds})");
            return true;
        }

        // Branch C (Win11 24H2+ only): Fallback directly under child WorkerW or Progman at HWND_BOTTOM.
        var fallbackParent = info.ChildWorkerWInProgman != IntPtr.Zero ? info.ChildWorkerWInProgman : progman;
        PrepareAsEmbeddedWallpaperWindow(windowHandle);
        NativeMethods.SetParent(windowHandle, fallbackParent);

        var fbPt = new NativeMethods.POINT { X = targetScreenBounds.Left, Y = targetScreenBounds.Top };
        NativeMethods.ScreenToClient(fallbackParent, ref fbPt);

        NativeMethods.SetWindowPos(
            windowHandle,
            NativeMethods.HWND_BOTTOM,
            fbPt.X, fbPt.Y,
            targetScreenBounds.Width, targetScreenBounds.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_FRAMECHANGED);

        AttachedParent = fallbackParent;
        ShellDefViewHandle = info.TopLevelDefView;
        Mode = "Fallback";
        Logger.Log($"WallpaperHost attached via {Mode} (OSBuild={osBuild}, Parent=0x{fallbackParent:X}, Bounds={targetScreenBounds})");
        return true;
    }

    public void Reposition(IntPtr windowHandle, Rectangle targetScreenBounds)
    {
        if (windowHandle == IntPtr.Zero || AttachedParent == IntPtr.Zero) return;

        var rect = new NativeMethods.RECT
        {
            Left = targetScreenBounds.Left,
            Top = targetScreenBounds.Top,
            Right = targetScreenBounds.Right,
            Bottom = targetScreenBounds.Bottom
        };
        NativeMethods.MapWindowPoints(IntPtr.Zero, AttachedParent, ref rect, 2);

        if (Mode == "Classic-Sibling-WorkerW")
        {
            NativeMethods.SetWindowPos(
                windowHandle,
                IntPtr.Zero,
                rect.Left,
                rect.Top,
                rect.Right - rect.Left,
                rect.Bottom - rect.Top,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            return;
        }

        var insertAfter = Mode == "Win11-24H2-Progman" && ShellDefViewHandle != IntPtr.Zero && NativeMethods.IsWindow(ShellDefViewHandle)
            ? ShellDefViewHandle
            : NativeMethods.HWND_BOTTOM;

        NativeMethods.SetWindowPos(
            windowHandle,
            insertAfter,
            rect.Left,
            rect.Top,
            rect.Right - rect.Left,
            rect.Bottom - rect.Top,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
    }

    public bool IsStillAttached(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero || AttachedParent == IntPtr.Zero) return false;
        if (!NativeMethods.IsWindow(AttachedParent)) return false;
        if (!NativeMethods.IsWindowVisible(windowHandle)) return false;
        if (NativeMethods.GetAncestor(windowHandle, NativeMethods.GA_PARENT) != AttachedParent) return false;

        if (Mode == "Win11-24H2-Progman" && ShellDefViewHandle != IntPtr.Zero && !NativeMethods.IsWindow(ShellDefViewHandle))
            return false;

        return true;
    }

    public void DetachAndRestoreWallpaper(IntPtr windowHandle)
    {
        try
        {
            if (windowHandle != IntPtr.Zero)
            {
                NativeMethods.ShowWindow(windowHandle, 0); // SW_HIDE
                NativeMethods.SetParent(windowHandle, IntPtr.Zero);
            }

            // Refresh desktop wallpaper cleanly so no stale frame remains behind icons.
            var wallpaperPath = ReadCurrentWallpaperPath();
            if (!string.IsNullOrWhiteSpace(wallpaperPath) && File.Exists(wallpaperPath))
            {
                NativeMethods.SystemParametersInfo(
                    NativeMethods.SPI_SETDESKWALLPAPER, 0, wallpaperPath,
                    NativeMethods.SPIF_SENDCHANGE);
            }

            var progman = NativeMethods.FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                NativeMethods.RedrawWindow(
                    progman, IntPtr.Zero, IntPtr.Zero,
                    NativeMethods.RDW_INVALIDATE | NativeMethods.RDW_ERASE |
                    NativeMethods.RDW_ALLCHILDREN | NativeMethods.RDW_UPDATENOW);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("WallpaperHost.DetachAndRestoreWallpaper", ex);
        }
        finally
        {
            AttachedParent = IntPtr.Zero;
            ShellDefViewHandle = IntPtr.Zero;
            Mode = "Detached";
        }
    }

    private static void PrepareAsEmbeddedWallpaperWindow(IntPtr hwnd)
    {
        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE);
        style &= ~(NativeMethods.WS_POPUP |
                   NativeMethods.WS_CAPTION |
                   NativeMethods.WS_THICKFRAME |
                   NativeMethods.WS_MINIMIZEBOX |
                   NativeMethods.WS_MAXIMIZEBOX |
                   NativeMethods.WS_SYSMENU);
        style |= NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE | NativeMethods.WS_CLIPSIBLINGS;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE, style);

        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
    }

    private static string? ReadCurrentWallpaperPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: false);
            return key?.GetValue("WallPaper") as string;
        }
        catch
        {
            return null;
        }
    }
}
