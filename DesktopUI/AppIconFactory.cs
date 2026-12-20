using System.Drawing.Drawing2D;

namespace SkyPrayerWallpaper.UI;

public static class AppIconFactory
{
    public static Icon CreateAppIcon(int preferredSize = 64)
    {
        // 1. Load exact frame size from embedded multi-size app.ico resource
        try
        {
            using var stream = typeof(AppIconFactory).Assembly
                .GetManifestResourceStream("SkyPrayerWallpaper.app.ico");
            if (stream is not null)
            {
                return new Icon(stream, new Size(preferredSize, preferredSize));
            }
        }
        catch
        {
            // Fall through to executable icon extraction
        }

        // 2. Fallback: extract embedded application icon from the running executable
        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                using var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted is not null)
                {
                    return (Icon)extracted.Clone();
                }
            }
        }
        catch
        {
            // Fall through to procedural GDI+ fallback
        }

        // 3. Final fallback: procedural crescent-and-star icon
        const int size = 64;
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // Deep twilight circular sky background
            using var bgBrush = new LinearGradientBrush(
                new Point(0, 0), new Point(0, size),
                Color.FromArgb(255, 14, 30, 68),
                Color.FromArgb(255, 44, 82, 146));
            g.FillEllipse(bgBrush, 2, 2, size - 4, size - 4);

            // Subtle border ring
            using var pen = new Pen(Color.FromArgb(140, 147, 197, 253), 2f);
            g.DrawEllipse(pen, 2, 2, size - 4, size - 4);

            // Crescent moon (outer bright circle minus offset dark circle)
            using var moonPath = new GraphicsPath();
            moonPath.AddEllipse(16, 14, 32, 32);
            using var cutRegion = new Region(moonPath);
            using var cutPath = new GraphicsPath();
            cutPath.AddEllipse(24, 11, 28, 28);
            cutRegion.Exclude(cutPath);

            using var moonBrush = new SolidBrush(Color.FromArgb(255, 253, 230, 138));
            g.FillRegion(moonBrush, cutRegion);

            // Small golden star
            using var starBrush = new SolidBrush(Color.FromArgb(255, 255, 251, 235));
            PointF[] star =
            [
                new(43, 18), new(45, 23), new(50, 24),
                new(45, 26), new(43, 31), new(41, 26),
                new(36, 24), new(41, 23)
            ];
            g.FillPolygon(starBrush, star);
        }

        var hIcon = bmp.GetHicon();
        using var tempIcon = Icon.FromHandle(hIcon);
        var cloned = (Icon)tempIcon.Clone();
        DestroyIcon(hIcon);
        return cloned;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
