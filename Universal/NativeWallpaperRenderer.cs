using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace SkyPrayerUniversal
{
    public sealed class RenderContext
    {
        public int Width { get; set; } = 1920;
        public int Height { get; set; } = 1080;
        public int WorkingAreaBottom { get; set; } = 1040;
        public DateTime Now { get; set; } = DateTime.Now;
        public AppSettings Settings { get; set; } = new AppSettings();
        public WeatherData Weather { get; set; } = new WeatherData();
        public PrayerDayData TodayPrayers { get; set; }
        public PrayerDayData TomorrowPrayers { get; set; }
        public bool IsOffline { get; set; }
        public PreviewScene Preview { get; set; } = PreviewScene.Real;
    }

    public sealed class SceneEvaluation
    {
        public DateTime SceneTime { get; set; }
        public WeatherData Weather { get; set; }
        public double SunAlt { get; set; }
        public double MoonAlt { get; set; }
        public double MoonPhase { get; set; }
        public double MoonFraction { get; set; }
        public bool IsDay { get; set; }
        public bool HasMoonVisible { get; set; }
        public double CloudCover { get; set; }
        public CelestialPosition SunPos { get; set; }
        public CelestialPosition MoonPos { get; set; }
        public bool ForceIqama { get; set; }
    }

    /// <summary>
    /// Layer A — Sky-only native wallpaper renderer (Sky Dome, NASA LRO Moon, Sun, Stars, Organic fBM Clouds).
    /// Zero HUD baked in; refreshes every 5 minutes via SPI_SETDESKWALLPAPER (0% GPU, zero flicker).
    /// </summary>
    public static class NativeWallpaperRenderer
    {
        private static readonly object MoonLoadSync = new object();
        private static Bitmap _cachedMoonSource;
        private static string _cachedMoonSourcePath = "";

        public static SceneEvaluation EvaluateScene(RenderContext ctx)
        {
            var settings = ctx.Settings ?? new AppSettings();
            DateTime sceneTime = ctx.Now;
            WeatherData weather = CloneWeather(ctx.Weather);
            double? overrideSunAlt = null;
            double? overrideMoonAlt = null;
            double? overrideMoonPhase = null;
            double? overrideMoonFrac = null;
            bool forceIqama = false;

            ApplyPreviewOverrides(ctx.Preview, ref sceneTime, ref weather, ref overrideSunAlt, ref overrideMoonAlt, ref overrideMoonPhase, ref overrideMoonFrac, ref forceIqama);

            var sunPos = Astronomy.GetSunPosition(sceneTime, settings.Latitude, settings.Longitude);
            var moonPos = Astronomy.GetMoonPosition(sceneTime, settings.Latitude, settings.Longitude);
            var moonIllum = Astronomy.GetMoonIllumination(sceneTime);

            double sunAlt = overrideSunAlt ?? sunPos.AltitudeDeg;
            double moonAlt = overrideMoonAlt ?? moonPos.AltitudeDeg;
            double moonPhase = overrideMoonPhase ?? moonIllum.Phase;
            double moonFrac = overrideMoonFrac ?? moonIllum.Fraction;
            double cloudCover = Math.Max(0, Math.Min(100, weather.CloudCover));

            return new SceneEvaluation
            {
                SceneTime = sceneTime,
                Weather = weather,
                SunAlt = sunAlt,
                MoonAlt = moonAlt,
                MoonPhase = moonPhase,
                MoonFraction = moonFrac,
                IsDay = sunAlt > -1.5,
                HasMoonVisible = moonAlt > 0.0 && moonFrac >= 0.03 && sunAlt < 6.0,
                CloudCover = cloudCover,
                SunPos = sunPos,
                MoonPos = moonPos,
                ForceIqama = forceIqama
            };
        }

        public static Bitmap RenderSkyOnly(RenderContext ctx)
        {
            int w = Math.Max(800, ctx.Width);
            int h = Math.Max(600, ctx.Height);
            var sc = EvaluateScene(ctx);

            var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            bmp.SetResolution(96f, 96f);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                // 1. Deep Atmospheric Sky Dome
                DrawSkyDome(g, w, h, sc.SunAlt, sc.CloudCover);

                // 2. Celestial body positions strictly inside open-sky safe zone (never behind left icons or right HUD)
                float moonX = (float)(w * Math.Max(0.35, Math.Min(0.58, 0.36 + (sc.MoonPos.AzimuthDeg - 90.0) / 180.0 * 0.22)));
                float moonY = (float)(h * Math.Max(0.18, Math.Min(0.45, 0.44 - Math.Max(0, Math.Min(70, sc.MoonAlt)) / 70.0 * 0.24)));
                if (ctx.Preview == PreviewScene.FullMoon || ctx.Preview == PreviewScene.CrescentMoon)
                {
                    moonX = (float)(w * 0.48);
                    moonY = (float)(h * 0.29);
                }

                float sunX = (float)(w * Math.Max(0.35, Math.Min(0.58, 0.36 + (sc.SunPos.AzimuthDeg - 90.0) / 180.0 * 0.22)));
                float sunY = (float)(h * Math.Max(0.18, Math.Min(0.48, 0.47 - Math.Max(0, Math.Min(75, sc.SunAlt)) / 75.0 * 0.27)));
                if (ctx.Preview == PreviewScene.Morning || ctx.Preview == PreviewScene.GoldenSunset ||
                    ctx.Preview == PreviewScene.Cloudy || ctx.Preview == PreviewScene.Rain || ctx.Preview == PreviewScene.IqamaPreview)
                {
                    sunX = (float)(w * 0.48);
                    sunY = sc.SunAlt < 10 ? (float)(h * 0.43) : (float)(h * 0.24);
                }

                // 3. Wide Moonlight Atmospheric Scatter Glow (subtle, calm midnight mood)
                if (sc.HasMoonVisible)
                {
                    float glowOpacity = (float)(Math.Min(1.0, sc.MoonFraction) * (1.0 - sc.CloudCover / 145.0) * 0.19);
                    DrawSmoothRadialGlow(g, moonX, moonY, Math.Min(w, h) * 0.46f, Color.FromArgb((int)(255 * glowOpacity), 92, 134, 210));
                }

                // 4. Subtle Realistic City Stars (only when cloud_cover < 25% and night/dusk)
                if (sc.SunAlt < -4.0 && sc.CloudCover < 25.0)
                {
                    double starStrength = Math.Min(1.0, (-sc.SunAlt - 4.0) / 8.0) * Math.Max(0.0, 1.0 - sc.CloudCover / 25.0);
                    DrawStars(g, w, h, starStrength, sc.HasMoonVisible, moonX, moonY, sc.MoonFraction, sc.SceneTime);
                }

                // 5. Radiant Sun (Day / Golden Hour)
                if (sc.SunAlt > -2.0)
                {
                    DrawSun(g, w, h, sunX, sunY, sc.SunAlt, sc.CloudCover);
                }

                // 6. Real NASA LRO Moon (Night / Twilight, strictly when altitude > 0 and illum >= 3%)
                if (sc.HasMoonVisible)
                {
                    float moonRadius = Math.Max(46f, Math.Min(132f, Math.Min(w, h) * 0.095f));
                    DrawNasaMoon(g, moonX, moonY, moonRadius, sc.MoonPhase, sc.MoonFraction, sc.CloudCover, sc.SunAlt);
                }

                // 7. Organic 4-Octave fBM Clouds (ZERO clouds when cloud_cover < 15%)
                if (sc.CloudCover >= 15.0)
                {
                    DrawClouds(g, w, h, sc.CloudCover, sc.IsDay, sc.SunAlt, sc.HasMoonVisible, moonX, moonY, sunX, sunY);
                }

                // 8. Weather Atmosphere: Fog/Haze or Rain Streaks
                int wmo = sc.Weather.WeatherCode;
                if (sc.Weather.VisibilityMeters < 4000 || wmo == 45 || wmo == 48)
                {
                    DrawFogHaze(g, w, h, sc.IsDay, wmo == 45 || wmo == 48 ? 0.30f : 0.18f);
                }
                if (IsRainCode(wmo))
                {
                    DrawRain(g, w, h, wmo >= 65 || wmo == 82 || wmo >= 95 ? 110 : 62, sc.IsDay);
                }
            }

            return bmp;
        }

        /// <summary>
        /// Renders a full composite preview (Layer A Sky + Layer B HUD strip) for sample inspection & tests.
        /// </summary>
        public static Bitmap RenderComposite(RenderContext ctx)
        {
            var bmp = RenderSkyOnly(ctx);
            int workBottom = ctx.WorkingAreaBottom > 400 && ctx.WorkingAreaBottom <= bmp.Height
                ? ctx.WorkingAreaBottom
                : bmp.Height - (int)(bmp.Height * 0.052);
            var (stripW, stripH) = HudRenderer.ComputeStripSize(bmp.Width, workBottom);
            using (var hud = HudRenderer.RenderStrip(ctx, stripW, stripH))
            using (var g = Graphics.FromImage(bmp))
            {
                g.CompositingMode = CompositingMode.SourceOver;
                g.DrawImage(hud, bmp.Width - stripW, 0, stripW, stripH);
            }
            return bmp;
        }

        private static void ApplyPreviewOverrides(
            PreviewScene preview,
            ref DateTime sceneTime,
            ref WeatherData weather,
            ref double? sunAlt,
            ref double? moonAlt,
            ref double? moonPhase,
            ref double? moonFrac,
            ref bool forceIqama)
        {
            switch (preview)
            {
                case PreviewScene.Morning:
                    sunAlt = 34; moonAlt = -20; weather.CloudCover = 8; weather.WeatherCode = 0; weather.IsDay = true; weather.TemperatureC = 24;
                    break;
                case PreviewScene.GoldenSunset:
                    sunAlt = 5.5; moonAlt = -10; weather.CloudCover = 28; weather.WeatherCode = 1; weather.IsDay = true; weather.TemperatureC = 21;
                    break;
                case PreviewScene.FullMoon:
                    sunAlt = -28; moonAlt = 42; moonPhase = 0.50; moonFrac = 0.99; weather.CloudCover = 8; weather.WeatherCode = 0; weather.IsDay = false; weather.TemperatureC = 16;
                    break;
                case PreviewScene.CrescentMoon:
                    sunAlt = -24; moonAlt = 28; moonPhase = 0.14; moonFrac = 0.17; weather.CloudCover = 5; weather.WeatherCode = 0; weather.IsDay = false; weather.TemperatureC = 15;
                    break;
                case PreviewScene.NightNoMoon:
                    sunAlt = -32; moonAlt = -18; moonPhase = 0.0; moonFrac = 0.0; weather.CloudCover = 0; weather.WeatherCode = 0; weather.IsDay = false; weather.TemperatureC = 14;
                    break;
                case PreviewScene.Cloudy:
                    sunAlt = 25; moonAlt = -15; weather.CloudCover = 78; weather.WeatherCode = 3; weather.IsDay = true; weather.TemperatureC = 19;
                    break;
                case PreviewScene.Rain:
                    sunAlt = 14; moonAlt = -12; weather.CloudCover = 92; weather.WeatherCode = 63; weather.IsDay = true; weather.TemperatureC = 15;
                    break;
                case PreviewScene.IqamaPreview:
                    sunAlt = 26; moonAlt = -15; weather.CloudCover = 12; weather.WeatherCode = 0; weather.IsDay = true; weather.TemperatureC = 23;
                    forceIqama = true;
                    break;
            }
        }

        private static void DrawSkyDome(Graphics g, int w, int h, double sunAlt, double cloudCover)
        {
            Color top, mid, horizon;

            if (sunAlt <= -12) // Calm deep midnight-navy matching Windows 11 3D edition
            {
                top = Color.FromArgb(7, 13, 29);       // #070D1D
                mid = Color.FromArgb(10, 20, 43);      // #0A142B
                horizon = Color.FromArgb(13, 27, 54);  // #0D1B36
            }
            else if (sunAlt <= -4) // Astronomical / Nautical dawn-dusk
            {
                double t = (sunAlt + 12) / 8.0;
                top = Lerp(Color.FromArgb(7, 13, 29), Color.FromArgb(19, 30, 62), t);
                mid = Lerp(Color.FromArgb(10, 20, 43), Color.FromArgb(52, 54, 96), t);
                horizon = Lerp(Color.FromArgb(13, 27, 54), Color.FromArgb(156, 88, 78), t);
            }
            else if (sunAlt <= 8) // Sunrise / Sunset / Golden Hour
            {
                double t = (sunAlt + 4) / 12.0;
                top = Lerp(Color.FromArgb(19, 30, 62), Color.FromArgb(42, 92, 160), t);
                mid = Lerp(Color.FromArgb(52, 54, 96), Color.FromArgb(112, 148, 194), t);
                horizon = Lerp(Color.FromArgb(224, 124, 68), Color.FromArgb(238, 198, 152), t);
            }
            else if (sunAlt <= 22) // Morning / Late afternoon
            {
                double t = (sunAlt - 8) / 14.0;
                top = Lerp(Color.FromArgb(42, 92, 160), Color.FromArgb(28, 98, 178), t);
                mid = Lerp(Color.FromArgb(112, 148, 194), Color.FromArgb(88, 158, 224), t);
                horizon = Lerp(Color.FromArgb(238, 198, 152), Color.FromArgb(196, 226, 248), t);
            }
            else // Midday
            {
                top = Color.FromArgb(22, 86, 168);
                mid = Color.FromArgb(72, 146, 218);
                horizon = Color.FromArgb(192, 224, 248);
            }

            if (cloudCover > 35)
            {
                double c = Math.Min(0.55, (cloudCover - 35) / 65.0 * 0.55);
                Color overcastTone = sunAlt > 0 ? Color.FromArgb(128, 142, 160) : Color.FromArgb(12, 18, 32);
                top = Lerp(top, overcastTone, c * 0.70);
                mid = Lerp(mid, overcastTone, c * 0.80);
                horizon = Lerp(horizon, overcastTone, c * 0.60);
            }

            using (var brush = new LinearGradientBrush(new Rectangle(0, 0, w, h), top, horizon, LinearGradientMode.Vertical))
            {
                brush.InterpolationColors = new ColorBlend(4)
                {
                    Colors = new[] { top, mid, Lerp(mid, horizon, 0.68), horizon },
                    Positions = new[] { 0.0f, 0.44f, 0.78f, 1.0f }
                };
                g.FillRectangle(brush, 0, 0, w, h);
            }

            // Subtle horizon airglow
            Color airglow = sunAlt > -4 && sunAlt < 10
                ? Color.FromArgb(48, 255, 168, 96)
                : (sunAlt > 0 ? Color.FromArgb(28, 225, 242, 255) : Color.FromArgb(16, 44, 72, 118));
            int glowTop = (int)(h * 0.74);
            using (var glowBrush = new LinearGradientBrush(new Rectangle(0, glowTop, w, h - glowTop), Color.FromArgb(0, airglow), airglow, LinearGradientMode.Vertical))
            {
                g.FillRectangle(glowBrush, 0, glowTop, w, h - glowTop);
            }
        }

        private static void DrawStars(Graphics g, int w, int h, double strength, bool hasMoon, float moonX, float moonY, double moonFrac, DateTime seedTime)
        {
            var rng = new Random(1337);
            int count = hasMoon && moonFrac > 0.6 ? 46 : 68;
            float glareRadius = Math.Min(w, h) * (float)(0.20 + moonFrac * 0.14);

            for (int i = 0; i < count; i++)
            {
                float x = (float)(rng.NextDouble() * w);
                float y = (float)(rng.NextDouble() * h * 0.68);
                double baseBright = 0.35 + rng.NextDouble() * 0.65;
                float size = i < 10 ? 1.5f + (float)rng.NextDouble() * 1.1f : 0.9f + (float)rng.NextDouble() * 0.8f;

                double horizonFade = Math.Max(0.0, 1.0 - Math.Pow(y / (h * 0.68), 1.8));
                double moonFade = 1.0;
                if (hasMoon)
                {
                    float dx = x - moonX;
                    float dy = y - moonY;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (dist < glareRadius) moonFade = Math.Max(0.12, dist / glareRadius);
                }

                double shimmer = 0.85 + 0.15 * Math.Sin(seedTime.Minute * 0.7 + i * 2.13);
                int alpha = (int)Math.Max(0, Math.Min(235, 225 * strength * baseBright * horizonFade * moonFade * shimmer));
                if (alpha < 12) continue;

                Color starColor = (i % 5 == 0) ? Color.FromArgb(alpha, 198, 222, 255)
                                : (i % 7 == 0) ? Color.FromArgb(alpha, 255, 240, 212)
                                : Color.FromArgb(alpha, 242, 246, 255);

                using (var b = new SolidBrush(starColor))
                {
                    g.FillEllipse(b, x - size * 0.5f, y - size * 0.5f, size, size);
                }

                if (i < 8 && alpha > 90)
                {
                    using (var pen = new Pen(Color.FromArgb(alpha / 3, starColor), 0.8f))
                    {
                        g.DrawLine(pen, x - size * 2.2f, y, x + size * 2.2f, y);
                        g.DrawLine(pen, x, y - size * 2.2f, x, y + size * 2.2f);
                    }
                }
            }
        }

        private static void DrawSun(Graphics g, int w, int h, float cx, float cy, double sunAlt, double cloudCover)
        {
            double cloudAtten = Math.Max(0.28, 1.0 - cloudCover / 130.0);
            bool low = sunAlt < 12;
            Color coreColor = low ? Color.FromArgb(255, 244, 210) : Color.FromArgb(255, 252, 238);
            Color coronaColor = low ? Color.FromArgb((int)(180 * cloudAtten), 255, 168, 84) : Color.FromArgb((int)(155 * cloudAtten), 255, 232, 168);
            Color outerGlow = low ? Color.FromArgb((int)(90 * cloudAtten), 255, 128, 62) : Color.FromArgb((int)(65 * cloudAtten), 255, 224, 152);

            float minDim = Math.Min(w, h);
            float diskR = Math.Max(34f, minDim * 0.056f);
            DrawSmoothRadialGlow(g, cx, cy, minDim * 0.42f, outerGlow);
            DrawSmoothRadialGlow(g, cx, cy, diskR * 4.2f, coronaColor);

            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - diskR, cy - diskR, diskR * 2, diskR * 2);
                using (var pgb = new PathGradientBrush(path))
                {
                    pgb.CenterColor = Color.FromArgb((int)(255 * Math.Min(1.0, cloudAtten + 0.25)), coreColor);
                    pgb.SurroundColors = new[] { Color.FromArgb((int)(235 * Math.Min(1.0, cloudAtten + 0.2)), low ? Color.FromArgb(255, 198, 118) : Color.FromArgb(255, 242, 196)) };
                    g.FillEllipse(pgb, cx - diskR, cy - diskR, diskR * 2, diskR * 2);
                }
            }
        }

        private static void DrawNasaMoon(Graphics g, float cx, float cy, float radius, double phase, double fraction, double cloudCover, double sunAlt)
        {
            double cloudFade = Math.Max(0.32, 1.0 - cloudCover / 120.0);
            double twilightFade = sunAlt > -4 ? Math.Max(0.35, 1.0 - (sunAlt + 4) / 10.0) : 1.0;
            double masterAlpha = cloudFade * twilightFade;

            int haloA = (int)(Math.Min(1.0, fraction + 0.15) * 60 * masterAlpha);
            DrawSmoothRadialGlow(g, cx, cy, radius * 4.2f, Color.FromArgb(haloA, 156, 190, 238));
            DrawSmoothRadialGlow(g, cx, cy, radius * 1.95f, Color.FromArgb((int)(haloA * 0.90), 214, 228, 252));

            int size = Math.Max(96, (int)Math.Round(radius * 2f));
            using (var moonSphere = BuildShadedMoonBitmap(size, phase, masterAlpha))
            {
                g.DrawImage(moonSphere, cx - radius, cy - radius, radius * 2f, radius * 2f);
            }
        }

        private static Bitmap BuildShadedMoonBitmap(int size, double phase, double masterAlpha)
        {
            var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            Bitmap src = LoadMoonSourceTexture();

            double phaseAngle = (phase - 0.5) * 2.0 * Math.PI;
            double sx = -Math.Sin(phaseAngle);
            double sy = -0.08;
            double sz = Math.Cos(phaseAngle);
            double sLen = Math.Sqrt(sx * sx + sy * sy + sz * sz);
            sx /= sLen; sy /= sLen; sz /= sLen;

            var rect = new Rectangle(0, 0, size, size);
            var outData = result.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

            byte[] srcBytes = null;
            int srcStride = 0;

            if (src != null)
            {
                var scaledSrc = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (var sg = Graphics.FromImage(scaledSrc))
                {
                    sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    int sw = src.Width;
                    int sh = src.Height;
                    sg.DrawImage(src, rect, new Rectangle(sw / 4, 0, sw / 2, sh), GraphicsUnit.Pixel);
                }
                var srcData = scaledSrc.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                srcStride = srcData.Stride;
                srcBytes = new byte[Math.Abs(srcStride) * size];
                Marshal.Copy(srcData.Scan0, srcBytes, 0, srcBytes.Length);
                scaledSrc.UnlockBits(srcData);
                scaledSrc.Dispose();
            }

            byte[] outBytes = new byte[Math.Abs(outData.Stride) * size];
            double half = (size - 1) * 0.5;
            double invR = 1.0 / (size * 0.49);

            for (int y = 0; y < size; y++)
            {
                double ny = (y - half) * invR;
                int rowOff = y * outData.Stride;
                for (int x = 0; x < size; x++)
                {
                    double nx = (x - half) * invR;
                    double r2 = nx * nx + ny * ny;
                    if (r2 > 1.02) continue;

                    double rDist = Math.Sqrt(r2);
                    double edgeAlpha = rDist <= 0.985 ? 1.0 : Math.Max(0.0, (1.02 - rDist) / 0.035);
                    double nz = Math.Sqrt(Math.Max(0.0, 1.0 - r2));

                    double texR, texG, texB;
                    if (srcBytes != null)
                    {
                        double u = 0.5 + Math.Asin(Math.Max(-1, Math.Min(1, nx))) / Math.PI;
                        double v = 0.5 + Math.Asin(Math.Max(-1, Math.Min(1, ny))) / Math.PI;
                        int tx = Math.Max(0, Math.Min(size - 1, (int)(u * (size - 1))));
                        int ty = Math.Max(0, Math.Min(size - 1, (int)(v * (size - 1))));
                        int si = ty * srcStride + tx * 4;
                        texB = srcBytes[si];
                        texG = srcBytes[si + 1];
                        texR = srcBytes[si + 2];
                    }
                    else
                    {
                        double maria = 0.78 + 0.14 * Math.Sin(nx * 3.1 + ny * 2.2) * Math.Cos(ny * 4.3);
                        texR = 228 * maria; texG = 226 * maria; texB = 220 * maria;
                    }

                    double dot = nx * sx + ny * sy + nz * sz;
                    double lit = dot <= -0.08 ? 0.0 : Math.Pow(Math.Max(0.0, (dot + 0.08) / 1.08), 0.78);
                    double limbDarken = 0.80 + 0.20 * Math.Pow(nz, 0.45);

                    double earthR = texR * 0.06 + 8.0;
                    double earthG = texG * 0.08 + 14.0;
                    double earthB = texB * 0.12 + 26.0;

                    double outR = earthR + (texR * 1.12 * limbDarken - earthR) * lit;
                    double outG = earthG + (texG * 1.10 * limbDarken - earthG) * lit;
                    double outB = earthB + (texB * 1.04 * limbDarken - earthB) * lit;

                    int oi = rowOff + x * 4;
                    outBytes[oi] = (byte)Math.Max(0, Math.Min(255, outB));
                    outBytes[oi + 1] = (byte)Math.Max(0, Math.Min(255, outG));
                    outBytes[oi + 2] = (byte)Math.Max(0, Math.Min(255, outR));
                    outBytes[oi + 3] = (byte)Math.Max(0, Math.Min(255, edgeAlpha * masterAlpha * 255.0));
                }
            }

            Marshal.Copy(outBytes, 0, outData.Scan0, outBytes.Length);
            result.UnlockBits(outData);
            return result;
        }

        private static Bitmap LoadMoonSourceTexture()
        {
            lock (MoonLoadSync)
            {
                string path = AppPaths.MoonTexturePath;
                if (_cachedMoonSource != null && _cachedMoonSourcePath == path) return _cachedMoonSource;
                if (!File.Exists(path)) return null;
                try
                {
                    using (var temp = new Bitmap(path))
                    {
                        _cachedMoonSource?.Dispose();
                        _cachedMoonSource = new Bitmap(temp);
                        _cachedMoonSourcePath = path;
                    }
                    return _cachedMoonSource;
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Could not load moon texture " + path + ": " + ex.Message);
                    return null;
                }
            }
        }

        private static void DrawClouds(Graphics g, int w, int h, double cloudCover, bool isDay, double sunAlt, bool hasMoon, float moonX, float moonY, float sunX, float sunY)
        {
            const int cw = 320;
            const int ch = 180;
            var cloudBmp = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, cw, ch);
            var data = cloudBmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            byte[] buf = new byte[Math.Abs(data.Stride) * ch];

            float lightNx = Math.Max(0f, Math.Min(1f, (isDay ? sunX : moonX) / Math.Max(1f, w)));
            float lightNy = Math.Max(0f, Math.Min(1f, (isDay ? sunY : moonY) / Math.Max(1f, h)));

            bool golden = isDay && sunAlt < 10;
            // Softer, calmer dark-slate moonlight clouds at night matching Win11 3D aesthetic
            Color darkBase = isDay
                ? (golden ? Color.FromArgb(148, 126, 134) : Color.FromArgb(156, 174, 198))
                : Color.FromArgb(14, 22, 38);
            Color litTop = isDay
                ? (golden ? Color.FromArgb(252, 214, 178) : Color.FromArgb(248, 251, 255))
                : (hasMoon ? Color.FromArgb(88, 114, 158) : Color.FromArgb(34, 48, 76));

            double cov = Math.Max(0.15, Math.Min(1.0, cloudCover / 100.0));
            double threshold = 0.62 - cov * 0.34;
            double maxAlpha = (isDay ? 0.50 : 0.38) + cov * (isDay ? 0.36 : 0.28);

            for (int y = 0; y < ch; y++)
            {
                double ny = (double)y / (ch - 1);
                double nyClamped = Math.Min(1.0, ny / 0.86);
                double vertBand = ny >= 0.86 ? 0.0 : Math.Pow(Math.Sin(nyClamped * Math.PI), 1.25);
                if (vertBand <= 0.01) continue;

                int row = y * data.Stride;
                for (int x = 0; x < cw; x++)
                {
                    double nx = (double)x / (cw - 1);
                    double u = nx * 4.2;
                    double v = ny * 7.6;
                    double warpX = Fbm2D(u * 0.6 + 11.3, v * 0.6 + 4.7, 2) * 0.85;
                    double warpY = Fbm2D(u * 0.6 + 23.1, v * 0.6 + 9.2, 2) * 0.45;

                    double n = Fbm2D(u + warpX, v + warpY, 4);
                    double nLit = Fbm2D(u + warpX + (lightNx - nx) * 0.18, v + warpY - 0.14, 3);

                    double density = (n - threshold) / (1.0 - threshold);
                    if (density <= 0.0) continue;
                    density = Math.Min(1.0, density * 1.35);
                    density = density * density * (3.0 - 2.0 * density);

                    double edgeRim = Math.Max(0.0, Math.Min(1.0, 0.55 + (n - nLit) * 2.1));
                    double dx = nx - lightNx;
                    double dy = ny - lightNy;
                    double lightProximity = Math.Max(0.0, 1.0 - Math.Sqrt(dx * dx + dy * dy) * 1.35);
                    double litMix = Math.Max(0.0, Math.Min(1.0, edgeRim * 0.72 + lightProximity * (hasMoon || isDay ? 0.38 : 0.06) - density * 0.25));

                    Color c = Lerp(darkBase, litTop, litMix);
                    int alpha = (int)Math.Max(0, Math.Min(235, density * vertBand * maxAlpha * 255.0));
                    if (alpha == 0) continue;

                    int idx = row + x * 4;
                    buf[idx] = c.B;
                    buf[idx + 1] = c.G;
                    buf[idx + 2] = c.R;
                    buf[idx + 3] = (byte)alpha;
                }
            }

            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            cloudBmp.UnlockBits(data);
            try
            {
                var prevInterp = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(cloudBmp, new Rectangle(0, 0, w, h));
                g.InterpolationMode = prevInterp;
            }
            finally
            {
                cloudBmp.Dispose();
            }
        }

        private static double Fbm2D(double x, double y, int octaves)
        {
            double value = 0.0, amp = 0.5, freq = 1.0, norm = 0.0;
            for (int i = 0; i < octaves; i++)
            {
                value += amp * ValueNoise2D(x * freq, y * freq);
                norm += amp;
                freq *= 2.04;
                amp *= 0.5;
            }
            return norm > 0 ? value / norm : 0.0;
        }

        private static double ValueNoise2D(double x, double y)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            double fx = x - ix, fy = y - iy;
            double ux = fx * fx * (3.0 - 2.0 * fx);
            double uy = fy * fy * (3.0 - 2.0 * fy);
            double a = Hash2D(ix, iy), b = Hash2D(ix + 1, iy);
            double c = Hash2D(ix, iy + 1), d = Hash2D(ix + 1, iy + 1);
            return a + (b - a) * ux + (c - a) * uy + (a - b - c + d) * ux * uy;
        }

        private static double Hash2D(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                h = h ^ (h >> 16);
                return (h & 0x00FFFFFFu) / 16777215.0;
            }
        }

        private static void DrawFogHaze(Graphics g, int w, int h, bool isDay, float strength)
        {
            Color c = isDay ? Color.FromArgb((int)(255 * strength), 214, 224, 236) : Color.FromArgb((int)(255 * strength), 28, 38, 56);
            int topY = (int)(h * 0.35);
            using (var b = new LinearGradientBrush(new Rectangle(0, topY, w, h - topY), Color.FromArgb(0, c), c, LinearGradientMode.Vertical))
            {
                g.FillRectangle(b, 0, topY, w, h - topY);
            }
        }

        private static void DrawRain(Graphics g, int w, int h, int count, bool isDay)
        {
            var rng = new Random(9011);
            Color c = isDay ? Color.FromArgb(88, 220, 236, 255) : Color.FromArgb(62, 168, 200, 244);
            using (var pen = new Pen(c, Math.Max(1.0f, h / 900f)))
            {
                for (int i = 0; i < count; i++)
                {
                    float x = (float)(rng.NextDouble() * w);
                    float y = (float)(rng.NextDouble() * h);
                    float len = (float)(h * (0.032 + rng.NextDouble() * 0.038));
                    g.DrawLine(pen, x, y, x - len * 0.22f, y + len);
                }
            }
        }

        private static void DrawSmoothRadialGlow(Graphics g, float cx, float cy, float radius, Color inner)
        {
            if (inner.A <= 1 || radius <= 2f) return;
            int sz = Math.Max(64, Math.Min(256, (int)Math.Round(radius * 0.6f)));
            var glowBmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, sz, sz);
            var data = glowBmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            byte[] buf = new byte[Math.Abs(data.Stride) * sz];
            double half = (sz - 1) * 0.5;
            double invR = 1.0 / half;
            double baseA = inner.A;
            byte cr = inner.R, cg = inner.G, cb = inner.B;
            uint rngState = 2463534242u;

            for (int y = 0; y < sz; y++)
            {
                double ny = (y - half) * invR;
                int row = y * data.Stride;
                for (int x = 0; x < sz; x++)
                {
                    double nx = (x - half) * invR;
                    double d2 = nx * nx + ny * ny;
                    if (d2 >= 1.0) continue;
                    double d = Math.Sqrt(d2);
                    double t = Math.Cos(d * Math.PI * 0.5);
                    double a = baseA * t * t * t;
                    rngState ^= rngState << 13; rngState ^= rngState >> 17; rngState ^= rngState << 5;
                    double dither = ((rngState & 0xFF) / 255.0 - 0.5) * 1.5;
                    int ai = (int)Math.Max(0, Math.Min(255, a + dither));
                    if (ai == 0) continue;
                    int idx = row + x * 4;
                    buf[idx] = cb;
                    buf[idx + 1] = cg;
                    buf[idx + 2] = cr;
                    buf[idx + 3] = (byte)ai;
                }
            }
            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            glowBmp.UnlockBits(data);
            try { g.DrawImage(glowBmp, cx - radius, cy - radius, radius * 2f, radius * 2f); }
            finally { glowBmp.Dispose(); }
        }

        private static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static bool IsRainCode(int code)
        {
            return (code >= 51 && code <= 67) || (code >= 80 && code <= 82) || (code >= 95 && code <= 99);
        }

        private static WeatherData CloneWeather(WeatherData src)
        {
            if (src == null) return new WeatherData();
            return new WeatherData
            {
                TemperatureC = src.TemperatureC,
                ApparentTemperatureC = src.ApparentTemperatureC,
                HumidityPercent = src.HumidityPercent,
                WindSpeedKmh = src.WindSpeedKmh,
                WeatherCode = src.WeatherCode,
                CloudCover = src.CloudCover,
                CloudCoverLow = src.CloudCoverLow,
                CloudCoverMid = src.CloudCoverMid,
                CloudCoverHigh = src.CloudCoverHigh,
                VisibilityMeters = src.VisibilityMeters,
                IsDay = src.IsDay,
                SunriseIso = src.SunriseIso,
                SunsetIso = src.SunsetIso,
                FetchedAtUtcIso = src.FetchedAtUtcIso,
                Hourly = src.Hourly != null ? new List<HourlyWeatherPoint>(src.Hourly) : new List<HourlyWeatherPoint>()
            };
        }
    }
}
