using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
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

    /// <summary>
    /// High-craft native GDI+ wallpaper renderer for Windows 7 SP1, 8, 8.1, 10, and 11.
    /// Produces crisp full-resolution wallpapers with real NASA Moon lighting, dynamic sky,
    /// subtle stars, real-world clouds, vector weather icons, and Arabic RTL glassmorphic HUD.
    /// </summary>
    public static class NativeWallpaperRenderer
    {
        private static readonly object MoonLoadSync = new object();
        private static Bitmap _cachedMoonSource;
        private static string _cachedMoonSourcePath = "";

        public static Bitmap Render(RenderContext ctx)
        {
            int w = Math.Max(800, ctx.Width);
            int h = Math.Max(600, ctx.Height);
            int workBottom = ctx.WorkingAreaBottom > 400 && ctx.WorkingAreaBottom <= h ? ctx.WorkingAreaBottom : h - (int)(h * 0.055);
            var settings = ctx.Settings ?? new AppSettings();
            bool en = settings.Language == "en";

            // Apply PreviewScene overrides cleanly on cloned state so real data is untouched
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

            bool isDay = sunAlt > -1.5;
            double cloudCover = Math.Max(0, Math.Min(100, weather.CloudCover));
            bool hasMoonVisible = moonAlt > 0.0 && moonFrac >= 0.03 && sunAlt < 6.0;
            bool isNight = sunAlt < -6.0;

            var schedule = DataServices.EvaluateSchedule(ctx.TodayPrayers, ctx.TomorrowPrayers, settings, ctx.Now);
            if (forceIqama && schedule.Items.Count >= 4)
            {
                var asr = schedule.Items[3];
                schedule.IsIqamaMode = true;
                schedule.IsIqamaArrivedBanner = false;
                schedule.ActiveIqamaPrayer = asr;
                schedule.ActiveIqamaTotalMinutes = Math.Max(10, settings.GetIqamaMinutes("Asr"));
                schedule.TimeUntilIqama = TimeSpan.FromMinutes(Math.Max(1, schedule.ActiveIqamaTotalMinutes - 4)).Add(TimeSpan.FromSeconds(28));
                schedule.IqamaProgress = 0.30;
                foreach (var it in schedule.Items) it.IsIqamaActive = false;
                asr.IsIqamaActive = true;
            }

            var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            bmp.SetResolution(96f, 96f);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                // 1. Dynamic Atmospheric Sky Gradient
                DrawSkyDome(g, w, h, sunAlt, cloudCover);

                // 2. Celestial body positions strictly inside open-sky safe zone (never behind left icons or right HUD)
                float moonX = (float)(w * Math.Max(0.35, Math.Min(0.58, 0.36 + (moonPos.AzimuthDeg - 90.0) / 180.0 * 0.22)));
                float moonY = (float)(h * Math.Max(0.18, Math.Min(0.45, 0.44 - Math.Max(0, Math.Min(70, moonAlt)) / 70.0 * 0.24)));
                if (overrideMoonAlt.HasValue)
                {
                    moonX = (float)(w * 0.47);
                    moonY = (float)(h * 0.30);
                }

                float sunX = (float)(w * Math.Max(0.35, Math.Min(0.58, 0.36 + (sunPos.AzimuthDeg - 90.0) / 180.0 * 0.22)));
                float sunY = (float)(h * Math.Max(0.18, Math.Min(0.48, 0.47 - Math.Max(0, Math.Min(75, sunAlt)) / 75.0 * 0.27)));
                if (overrideSunAlt.HasValue)
                {
                    sunX = (float)(w * 0.47);
                    sunY = overrideSunAlt.Value < 10 ? (float)(h * 0.43) : (float)(h * 0.24);
                }

                // 3. Wide Moonlight Atmospheric Scatter Glow (smooth quadratic falloff, zero banding)
                if (hasMoonVisible)
                {
                    float glowOpacity = (float)(Math.Min(1.0, moonFrac) * (1.0 - cloudCover / 140.0) * 0.24);
                    DrawSmoothRadialGlow(g, moonX, moonY, Math.Min(w, h) * 0.48f, Color.FromArgb((int)(255 * glowOpacity), 116, 158, 232));
                }

                // 4. Subtle Realistic City Stars (only when cloud_cover < 25% and night/dusk)
                if (sunAlt < -4.0 && cloudCover < 25.0)
                {
                    double starStrength = Math.Min(1.0, (-sunAlt - 4.0) / 8.0) * Math.Max(0.0, 1.0 - cloudCover / 25.0);
                    DrawStars(g, w, h, starStrength, hasMoonVisible, moonX, moonY, moonFrac, sceneTime);
                }

                // 5. Sun (Day / Golden Hour)
                if (sunAlt > -2.0)
                {
                    DrawSun(g, w, h, sunX, sunY, sunAlt, cloudCover);
                }

                // 6. Real NASA LRO Moon (Night / Twilight, strictly when altitude > 0 and illum >= 3%)
                if (hasMoonVisible)
                {
                    float moonRadius = Math.Max(46f, Math.Min(132f, Math.Min(w, h) * 0.096f));
                    DrawNasaMoon(g, moonX, moonY, moonRadius, moonPhase, moonFrac, cloudCover, sunAlt);
                }

                // 7. Real-World Layered Clouds (ZERO clouds when cloud_cover < 15%)
                if (cloudCover >= 15.0)
                {
                    DrawClouds(g, w, h, cloudCover, isDay, sunAlt, hasMoonVisible, moonX, moonY, sunX, sunY);
                }

                // 8. Weather Atmosphere: Fog/Haze or Rain Streaks
                int wmo = weather.WeatherCode;
                if (weather.VisibilityMeters < 4000 || wmo == 45 || wmo == 48)
                {
                    DrawFogHaze(g, w, h, isDay, wmo == 45 || wmo == 48 ? 0.34f : 0.20f);
                }
                if (IsRainCode(wmo))
                {
                    DrawRain(g, w, h, wmo >= 65 || wmo == 82 || wmo >= 95 ? 110 : 62, isDay);
                }

                // 9. Right-Side Glassmorphic Arabic RTL HUD
                DrawHud(g, w, h, workBottom, ctx.Now, settings, weather, ctx.TodayPrayers, schedule, moonPhase, moonFrac, isDay, ctx.IsOffline, ctx.Preview);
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

            if (sunAlt <= -12) // Deep night
            {
                top = Color.FromArgb(6, 11, 24);
                mid = Color.FromArgb(13, 24, 48);
                horizon = Color.FromArgb(24, 39, 70);
            }
            else if (sunAlt <= -4) // Astronomical / Nautical dawn-dusk
            {
                double t = (sunAlt + 12) / 8.0;
                top = Lerp(Color.FromArgb(6, 11, 24), Color.FromArgb(22, 34, 70), t);
                mid = Lerp(Color.FromArgb(13, 24, 48), Color.FromArgb(62, 62, 108), t);
                horizon = Lerp(Color.FromArgb(24, 39, 70), Color.FromArgb(168, 96, 86), t);
            }
            else if (sunAlt <= 8) // Sunrise / Sunset / Golden Hour
            {
                double t = (sunAlt + 4) / 12.0;
                top = Lerp(Color.FromArgb(22, 34, 70), Color.FromArgb(46, 98, 166), t);
                mid = Lerp(Color.FromArgb(62, 62, 108), Color.FromArgb(118, 152, 198), t);
                horizon = Lerp(Color.FromArgb(228, 128, 72), Color.FromArgb(242, 200, 156), t);
            }
            else if (sunAlt <= 22) // Morning / Late afternoon
            {
                double t = (sunAlt - 8) / 14.0;
                top = Lerp(Color.FromArgb(46, 98, 166), Color.FromArgb(28, 98, 178), t);
                mid = Lerp(Color.FromArgb(118, 152, 198), Color.FromArgb(88, 158, 224), t);
                horizon = Lerp(Color.FromArgb(242, 200, 156), Color.FromArgb(196, 226, 248), t);
            }
            else // Midday
            {
                top = Color.FromArgb(22, 86, 168);
                mid = Color.FromArgb(72, 146, 218);
                horizon = Color.FromArgb(192, 224, 248);
            }

            // Overcast desaturation
            if (cloudCover > 35)
            {
                double c = Math.Min(0.65, (cloudCover - 35) / 65.0 * 0.65);
                Color overcastTone = sunAlt > 0 ? Color.FromArgb(128, 142, 160) : Color.FromArgb(20, 26, 38);
                top = Lerp(top, overcastTone, c * 0.75);
                mid = Lerp(mid, overcastTone, c * 0.85);
                horizon = Lerp(horizon, overcastTone, c * 0.65);
            }

            using (var brush = new LinearGradientBrush(new Rectangle(0, 0, w, h), top, horizon, LinearGradientMode.Vertical))
            {
                var blend = new ColorBlend(4)
                {
                    Colors = new[] { top, mid, Lerp(mid, horizon, 0.68), horizon },
                    Positions = new[] { 0.0f, 0.44f, 0.78f, 1.0f }
                };
                brush.InterpolationColors = blend;
                g.FillRectangle(brush, 0, 0, w, h);
            }

            // Subtle horizon airglow band
            Color airglow = sunAlt > -4 && sunAlt < 10
                ? Color.FromArgb(52, 255, 168, 96)
                : (sunAlt > 0 ? Color.FromArgb(30, 225, 242, 255) : Color.FromArgb(28, 66, 98, 152));
            using (var glowBrush = new LinearGradientBrush(new Rectangle(0, (int)(h * 0.72), w, h - (int)(h * 0.72)), Color.FromArgb(0, airglow), airglow, LinearGradientMode.Vertical))
            {
                g.FillRectangle(glowBrush, 0, (int)(h * 0.72), w, h - (int)(h * 0.72));
            }
        }

        private static void DrawStars(Graphics g, int w, int h, double strength, bool hasMoon, float moonX, float moonY, double moonFrac, DateTime seedTime)
        {
            var rng = new Random(1337);
            int count = hasMoon && moonFrac > 0.6 ? 48 : 68;
            float glareRadius = Math.Min(w, h) * (float)(0.20 + moonFrac * 0.14);

            for (int i = 0; i < count; i++)
            {
                float x = (float)(rng.NextDouble() * w);
                float y = (float)(rng.NextDouble() * h * 0.68);
                double baseBright = 0.35 + rng.NextDouble() * 0.65;
                float size = i < 10 ? 1.5f + (float)rng.NextDouble() * 1.1f : 0.9f + (float)rng.NextDouble() * 0.8f;

                // Fade gently toward horizon light pollution
                double horizonFade = Math.Max(0.0, 1.0 - Math.Pow(y / (h * 0.68), 1.8));
                double moonFade = 1.0;
                if (hasMoon)
                {
                    float dx = x - moonX;
                    float dy = y - moonY;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (dist < glareRadius)
                    {
                        moonFade = Math.Max(0.12, dist / glareRadius);
                    }
                }

                // Organic minute-by-minute shimmer
                double shimmer = 0.85 + 0.15 * Math.Sin(seedTime.Minute * 0.7 + i * 2.13);
                int alpha = (int)Math.Max(0, Math.Min(245, 245 * strength * baseBright * horizonFade * moonFade * shimmer));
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

            // Crisp radiant solar disk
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

            // Soft smooth atmospheric halo around the 3D-shaded NASA Moon (zero ring edge)
            int haloA = (int)(Math.Min(1.0, fraction + 0.15) * 76 * masterAlpha);
            DrawSmoothRadialGlow(g, cx, cy, radius * 4.2f, Color.FromArgb(haloA, 172, 204, 248));
            DrawSmoothRadialGlow(g, cx, cy, radius * 2.0f, Color.FromArgb((int)(haloA * 0.95), 224, 236, 255));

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

            // Convert phase (0=New, 0.25=FirstQ, 0.5=Full, 0.75=LastQ) to sunlight direction vector
            // Northern hemisphere view: First Quarter is lit on the right (+X), Last Quarter on the left (-X).
            double phaseAngle = (phase - 0.5) * 2.0 * Math.PI;
            double sx = -Math.Sin(phaseAngle);
            double sy = -0.08;
            double sz = Math.Cos(phaseAngle);
            double sLen = Math.Sqrt(sx * sx + sy * sy + sz * sz);
            sx /= sLen; sy /= sLen; sz /= sLen;

            var rect = new Rectangle(0, 0, size, size);
            var outData = result.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

            Bitmap scaledSrc = null;
            BitmapData srcData = null;
            byte[] srcBytes = null;
            int srcStride = 0;

            if (src != null)
            {
                scaledSrc = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (var sg = Graphics.FromImage(scaledSrc))
                {
                    sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    // Center-crop equirectangular NASA LRO lunar texture onto the visible nearside hemisphere
                    int sw = src.Width;
                    int sh = src.Height;
                    Rectangle crop = new Rectangle(sw / 4, 0, sw / 2, sh);
                    sg.DrawImage(src, rect, crop, GraphicsUnit.Pixel);
                }
                srcData = scaledSrc.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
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
                int srcRowOff = y * srcStride;
                for (int x = 0; x < size; x++)
                {
                    double nx = (x - half) * invR;
                    double r2 = nx * nx + ny * ny;
                    if (r2 > 1.02) continue;

                    double rDist = Math.Sqrt(r2);
                    // Anti-aliased outer limb edge
                    double edgeAlpha = rDist <= 0.985 ? 1.0 : Math.Max(0.0, (1.02 - rDist) / 0.035);
                    double nz = Math.Sqrt(Math.Max(0.0, 1.0 - r2));

                    // Spherical UV mapping for subtle 3D foreshortening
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
                        // Smooth fallback if moon texture missing
                        double maria = 0.78 + 0.14 * Math.Sin(nx * 3.1 + ny * 2.2) * Math.Cos(ny * 4.3);
                        texR = 228 * maria; texG = 226 * maria; texB = 220 * maria;
                    }

                    // Physical Lambertian lighting + soft terminator curve
                    double dot = nx * sx + ny * sy + nz * sz;
                    double lit = dot <= -0.08 ? 0.0 : Math.Pow(Math.Max(0.0, (dot + 0.08) / 1.08), 0.78);
                    double limbDarken = 0.80 + 0.20 * Math.Pow(nz, 0.45);

                    // Subtle cool-blue Earthshine on dark side so the full lunar sphere reads cleanly
                    double earthR = texR * 0.075 + 11.0;
                    double earthG = texG * 0.095 + 18.0;
                    double earthB = texB * 0.140 + 32.0;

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
            // Fast 4-octave 2D value-noise fBM horizontal cloud layer on a 320x180 offscreen bitmap
            const int cw = 320;
            const int ch = 180;
            var cloudBmp = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, cw, ch);
            var data = cloudBmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            byte[] buf = new byte[Math.Abs(data.Stride) * ch];

            float lightNx = Math.Max(0f, Math.Min(1f, (isDay ? sunX : moonX) / Math.Max(1f, w)));
            float lightNy = Math.Max(0f, Math.Min(1f, (isDay ? sunY : moonY) / Math.Max(1f, h)));

            bool golden = isDay && sunAlt < 10;
            Color darkBase = isDay
                ? (golden ? Color.FromArgb(148, 126, 134) : Color.FromArgb(156, 174, 198))
                : Color.FromArgb(18, 26, 44);
            Color litTop = isDay
                ? (golden ? Color.FromArgb(252, 214, 178) : Color.FromArgb(248, 251, 255))
                : (hasMoon ? Color.FromArgb(120, 146, 188) : Color.FromArgb(46, 62, 92));

            // Map cloudCover (15..100%) to density threshold & max opacity
            double cov = Math.Max(0.15, Math.Min(1.0, cloudCover / 100.0));
            double threshold = 0.62 - cov * 0.34; // lower threshold => fuller organic cover
            double maxAlpha = (isDay ? 0.50 : 0.44) + cov * (isDay ? 0.36 : 0.34);

            for (int y = 0; y < ch; y++)
            {
                double ny = (double)y / (ch - 1);
                // Smooth continuous vertical sky envelope (zero horizontal seam/cutoff)
                double nyClamped = Math.Min(1.0, ny / 0.86);
                double vertBand = ny >= 0.86 ? 0.0 : Math.Pow(Math.Sin(nyClamped * Math.PI), 1.25);
                if (vertBand <= 0.01) continue;

                int row = y * data.Stride;
                for (int x = 0; x < cw; x++)
                {
                    double nx = (double)x / (cw - 1);

                    // Horizontally stretched coordinates with gentle organic domain warping
                    double u = nx * 4.2;
                    double v = ny * 7.6;
                    double warpX = Fbm2D(u * 0.6 + 11.3, v * 0.6 + 4.7, 2) * 0.85;
                    double warpY = Fbm2D(u * 0.6 + 23.1, v * 0.6 + 9.2, 2) * 0.45;

                    double n = Fbm2D(u + warpX, v + warpY, 4);
                    // Sample slightly higher/toward light for organic underside vs top-rim shading
                    double nLit = Fbm2D(u + warpX + (lightNx - nx) * 0.18, v + warpY - 0.14, 3);

                    double density = (n - threshold) / (1.0 - threshold);
                    if (density <= 0.0) continue;
                    density = Math.Min(1.0, density * 1.35);
                    density = density * density * (3.0 - 2.0 * density); // smoothstep

                    // Edge scattering + underside thickness shading
                    double edgeRim = Math.Max(0.0, Math.Min(1.0, 0.55 + (n - nLit) * 2.1));
                    double dx = nx - lightNx;
                    double dy = ny - lightNy;
                    double lightProximity = Math.Max(0.0, 1.0 - Math.Sqrt(dx * dx + dy * dy) * 1.35);
                    double litMix = Math.Max(0.0, Math.Min(1.0, edgeRim * 0.72 + lightProximity * (hasMoon || isDay ? 0.42 : 0.08) - density * 0.25));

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
            double value = 0.0;
            double amp = 0.5;
            double freq = 1.0;
            double norm = 0.0;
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
            int ix = (int)Math.Floor(x);
            int iy = (int)Math.Floor(y);
            double fx = x - ix;
            double fy = y - iy;
            double ux = fx * fx * (3.0 - 2.0 * fx);
            double uy = fy * fy * (3.0 - 2.0 * fy);

            double a = Hash2D(ix, iy);
            double b = Hash2D(ix + 1, iy);
            double c = Hash2D(ix, iy + 1);
            double d = Hash2D(ix + 1, iy + 1);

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
            Color c = isDay ? Color.FromArgb((int)(255 * strength), 214, 224, 236) : Color.FromArgb((int)(255 * strength), 46, 58, 78);
            using (var b = new LinearGradientBrush(new Rectangle(0, (int)(h * 0.35), w, h - (int)(h * 0.35)), Color.FromArgb(0, c), c, LinearGradientMode.Vertical))
            {
                g.FillRectangle(b, 0, (int)(h * 0.35), w, h - (int)(h * 0.35));
            }
        }

        private static void DrawRain(Graphics g, int w, int h, int count, bool isDay)
        {
            var rng = new Random(9011);
            Color c = isDay ? Color.FromArgb(88, 220, 236, 255) : Color.FromArgb(72, 180, 210, 250);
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
            // Render at half-res with subtle triangular dithering to eliminate 8-bit concentric banding on dark skies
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
                    // Smooth cosine-squared falloff to exact 0 at boundary
                    double t = Math.Cos(d * Math.PI * 0.5);
                    double a = baseA * t * t * t;
                    // Fast xorshift dither in [-0.75, +0.75]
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
            try
            {
                g.DrawImage(glowBmp, cx - radius, cy - radius, radius * 2f, radius * 2f);
            }
            finally
            {
                glowBmp.Dispose();
            }
        }

        private static void DrawHud(
            Graphics g, int w, int h, int workBottom,
            DateTime now, AppSettings settings, WeatherData weather,
            PrayerDayData todayPrayers, ScheduleEvaluation schedule,
            double moonPhase, double moonFrac, bool isDay, bool isOffline, PreviewScene preview)
        {
            bool en = settings.Language == "en";
            // Responsive scale factor tuned for 1366x768 (~0.70), 1920x1080 (1.0), and 3840x2400 (~2.0)
            float s = Math.Max(0.68f, Math.Min(2.15f, Math.Min(w / 1920f, workBottom / 1040f)));

            float marginR = Math.Max(20f, 26f * s);
            float marginTop = Math.Max(16f, 20f * s);
            float marginBottom = Math.Max(16f, 18f * s);
            float gap = Math.Max(10f, 13f * s);
            float panelW = Math.Max(316f, Math.Min(w * 0.31f, 455f * s));
            float panelX = w - marginR - panelW;
            float availH = workBottom - marginTop - marginBottom;

            // Allocate clean heights proportionally so all 3 cards fit cleanly inside WorkingArea
            float c1H = Math.Min(196f * s, availH * 0.250f);
            float c2H = Math.Min(280f * s, availH * 0.330f);
            float c3H = Math.Max(240f, availH - c1H - c2H - gap * 2f);
            float c1Y = marginTop;
            float c2Y = c1Y + c1H + gap;
            float c3Y = c2Y + c2H + gap;

            // High-contrast Apple Weather-grade glass palette (gamma-safe fills, distinct Night/Dusk vs Daytime)
            Color cardFillTop = isDay ? Color.FromArgb(232, 245, 250, 255) : Color.FromArgb(228, 11, 18, 36);
            Color cardFillBot = isDay ? Color.FromArgb(240, 232, 242, 252) : Color.FromArgb(236, 8, 14, 28);
            Color cardBorder = isDay ? Color.FromArgb(210, 255, 255, 255) : Color.FromArgb(95, 148, 184, 238);
            Color cardSheen = isDay ? Color.FromArgb(230, 255, 255, 255) : Color.FromArgb(135, 186, 214, 252);
            Color dividerCol = isDay ? Color.FromArgb(180, 203, 213, 225) : Color.FromArgb(150, 38, 54, 88);

            Color textPrimary = isDay ? Color.FromArgb(255, 15, 23, 42) : Color.FromArgb(255, 248, 250, 252);
            Color textMuted = isDay ? Color.FromArgb(255, 71, 85, 105) : Color.FromArgb(255, 203, 213, 225);
            Color textPassed = isDay ? Color.FromArgb(255, 100, 116, 139) : Color.FromArgb(255, 148, 163, 184);
            Color accentCity = isDay ? Color.FromArgb(255, 29, 78, 216) : Color.FromArgb(255, 252, 211, 77);
            Color accentCond = isDay ? Color.FromArgb(255, 3, 105, 161) : Color.FromArgb(255, 125, 211, 252);
            Color accentPillFill = isDay ? Color.FromArgb(235, 224, 234, 250) : Color.FromArgb(225, 24, 38, 68);
            Color accentPillBorder = isDay ? Color.FromArgb(200, 147, 197, 253) : Color.FromArgb(140, 96, 132, 188);
            Color accentPillText = isDay ? Color.FromArgb(255, 30, 58, 138) : Color.FromArgb(255, 226, 232, 240);
            Color cellFill = isDay ? Color.FromArgb(235, 226, 235, 247) : Color.FromArgb(225, 20, 31, 56);
            Color cellBorder = isDay ? Color.FromArgb(180, 203, 213, 225) : Color.FromArgb(120, 51, 72, 112);

            Color nextRowFill = isDay ? Color.FromArgb(245, 29, 78, 216) : Color.FromArgb(235, 30, 64, 175);
            Color nextRowBorder = isDay ? Color.FromArgb(255, 59, 130, 246) : Color.FromArgb(245, 96, 165, 250);
            Color nextHeroLabelCol = isDay ? Color.FromArgb(255, 219, 234, 254) : Color.FromArgb(255, 191, 219, 254);

            Color iqamaFill = isDay ? Color.FromArgb(245, 5, 120, 87) : Color.FromArgb(235, 6, 95, 70);
            Color iqamaBorder = isDay ? Color.FromArgb(255, 16, 185, 129) : Color.FromArgb(245, 52, 211, 153);
            Color iqamaLabelCol = isDay ? Color.FromArgb(255, 209, 250, 229) : Color.FromArgb(255, 167, 243, 208);
            Color iqamaBarFill = Color.FromArgb(255, 52, 211, 153);

            Color rowAltA = isDay ? Color.FromArgb(235, 226, 235, 247) : Color.FromArgb(220, 21, 33, 59);
            Color rowAltB = isDay ? Color.FromArgb(235, 238, 245, 252) : Color.FromArgb(200, 14, 23, 44);
            Color whiteText = Color.FromArgb(255, 255, 255, 255);

            var sfRtl = CreateStringFormat(!en, StringAlignment.Near, StringAlignment.Center);
            var sfRtlFar = CreateStringFormat(!en, StringAlignment.Far, StringAlignment.Center);
            var sfRtlCenter = CreateStringFormat(!en, StringAlignment.Center, StringAlignment.Center);
            var sfCenter = CreateStringFormat(false, StringAlignment.Center, StringAlignment.Center);
            var sfLtrNear = CreateStringFormat(false, StringAlignment.Near, StringAlignment.Center);
            var sfLtrFar = CreateStringFormat(false, StringAlignment.Far, StringAlignment.Center);

            // ── CARD 1: Clock, City, Hijri & Gregorian Dates, Moon Phase ─────────
            var r1 = new RectangleF(panelX, c1Y, panelW, c1H);
            DrawGlassCard(g, r1, 20f * s, cardFillTop, cardFillBot, cardBorder, cardSheen);

            float pad = 18f * s;
            int h12 = now.Hour % 12; if (h12 == 0) h12 = 12;
            string ampm = now.Hour < 12 ? (en ? "AM" : "ص") : (en ? "PM" : "م");
            string clockNum = string.Format("{0}:{1:00}", h12, now.Minute);

            using (var fClock = MakeFont(48f * s, FontStyle.Bold))
            using (var fCity = MakeFont(18f * s, FontStyle.Bold))
            using (var fDate = MakeFont(14f * s, FontStyle.Regular))
            using (var fPill = MakeFont(13f * s, FontStyle.Bold))
            using (var fBadge = MakeFont(11.5f * s, FontStyle.Bold))
            using (var bPri = new SolidBrush(textPrimary))
            using (var bMut = new SolidBrush(textMuted))
            using (var bCity = new SolidBrush(accentCity))
            using (var bPillText = new SolidBrush(accentPillText))
            using (var bWhite = new SolidBrush(whiteText))
            {
                // Preview badge (clean corner pill, never overlapping clock)
                float badgeSpace = 0f;
                if (preview != PreviewScene.Real)
                {
                    float bw = 76f * s, bh = 24f * s;
                    var badgeR = new RectangleF(en ? r1.Right - pad - bw : r1.X + pad, r1.Y + 14f * s, bw, bh);
                    FillRoundedRect(g, badgeR, 10f * s, Color.FromArgb(210, 217, 119, 6));
                    g.DrawString(en ? "PREVIEW" : "معاينة", fBadge, bWhite, badgeR, sfCenter);
                    badgeSpace = bw + 8f * s;
                }

                // Time row (top, crisp spacing)
                var timeRect = en
                    ? new RectangleF(r1.X + pad, r1.Y + 10f * s, r1.Width - pad * 2f - badgeSpace, 56f * s)
                    : new RectangleF(r1.X + pad + badgeSpace, r1.Y + 10f * s, r1.Width - pad * 2f - badgeSpace, 56f * s);
                g.DrawString(clockNum + " " + ampm, fClock, bPri, timeRect, en ? sfLtrNear : sfRtl);

                // City
                var cityRect = new RectangleF(r1.X + pad, r1.Y + 70f * s, r1.Width - pad * 2f, 26f * s);
                g.DrawString(settings.CityName, fCity, bCity, cityRect, en ? sfLtrNear : sfRtl);

                // Hijri & Gregorian dates
                string hijri = DataServices.FormatHijriDate(todayPrayers, settings.HijriDayOffset, settings.Language);
                string greg = now.ToString("dd MMMM yyyy", en ? CultureInfo.InvariantCulture : new CultureInfo("ar-EG"));
                var dateRect = new RectangleF(r1.X + pad, r1.Y + 100f * s, r1.Width - pad * 2f, 24f * s);
                g.DrawString(hijri + "  •  " + greg, fDate, bMut, dateRect, en ? sfLtrNear : sfRtl);

                // Everyday Arabic Moon Phase pill
                string moonLabel = Astronomy.FormatMoonPhaseLabel(moonPhase, moonFrac, settings.Language);
                float pillH = 30f * s;
                float pillY = r1.Bottom - 14f * s - pillH;
                var pillRect = new RectangleF(r1.X + pad, pillY, r1.Width - pad * 2f, pillH);
                FillRoundedRect(g, pillRect, 14f * s, accentPillFill);
                DrawRoundedRect(g, pillRect, 14f * s, accentPillBorder, 1f);
                g.DrawString(moonLabel, fPill, bPillText, new RectangleF(pillRect.X + 8f * s, pillRect.Y, pillRect.Width - 16f * s, pillRect.Height), sfRtlCenter);
            }

            // ── CARD 2: Current Weather + 6-Hour Forecast Strip ─────────────────
            var r2 = new RectangleF(panelX, c2Y, panelW, c2H);
            DrawGlassCard(g, r2, 20f * s, cardFillTop, cardFillBot, cardBorder, cardSheen);

            using (var fTemp = MakeFont(48f * s, FontStyle.Bold))
            using (var fCond = MakeFont(17f * s, FontStyle.Bold))
            using (var fMeta = MakeFont(13f * s, FontStyle.Regular))
            using (var fHrTime = MakeFont(12f * s, FontStyle.Regular))
            using (var fHrTemp = MakeFont(14.5f * s, FontStyle.Bold))
            using (var fFooter = MakeFont(11.5f * s, FontStyle.Regular))
            using (var bPri = new SolidBrush(textPrimary))
            using (var bMut = new SolidBrush(textMuted))
            using (var bCond = new SolidBrush(accentCond))
            {
                float topSecH = 82f * s;
                float iconSize = 50f * s;
                float iconX = en ? r2.X + pad : r2.Right - pad - iconSize;
                float iconY = r2.Y + 20f * s;
                DrawWeatherVectorIcon(g, weather.WeatherCode, isDay, isDay, iconX + iconSize / 2f, iconY + iconSize / 2f, iconSize * 0.44f);

                // Temperature next to icon (wide enough so 2 digits + ° never clip)
                var tempRect = en
                    ? new RectangleF(iconX + iconSize + 8f * s, r2.Y + 14f * s, 118f * s, 60f * s)
                    : new RectangleF(iconX - 120f * s, r2.Y + 14f * s, 118f * s, 60f * s);
                g.DrawString(string.Format("{0:0}°", weather.TemperatureC), fTemp, bPri, tempRect, sfCenter);

                // Condition & stats on opposite side
                float infoW = r2.Width - pad * 2f - iconSize - 126f * s;
                float infoX = en ? r2.Right - pad - infoW : r2.X + pad;
                string condLabel = DataServices.GetWeatherLabel(weather.WeatherCode, isDay, settings.Language);
                g.DrawString(condLabel, fCond, bCond, new RectangleF(infoX, r2.Y + 16f * s, infoW, 26f * s), en ? sfLtrFar : sfRtlFar);
                string feelsLabel = en
                    ? string.Format("Feels {0:0}°", weather.ApparentTemperatureC)
                    : string.Format("المحسوسة {0:0}°", weather.ApparentTemperatureC);
                string humWind = en
                    ? string.Format("{0}%  •  {1:0} km/h", weather.HumidityPercent, weather.WindSpeedKmh)
                    : string.Format("رطوبة {0}%  •  {1:0} كم/س", weather.HumidityPercent, weather.WindSpeedKmh);
                g.DrawString(feelsLabel, fMeta, bMut, new RectangleF(infoX, r2.Y + 44f * s, infoW, 20f * s), en ? sfLtrFar : sfRtlFar);
                g.DrawString(humWind, fMeta, bMut, new RectangleF(infoX, r2.Y + 65f * s, infoW, 20f * s), en ? sfLtrFar : sfRtlFar);

                // Divider line
                float divY = r2.Y + topSecH + 10f * s;
                using (var pen = new Pen(dividerCol, 1f))
                {
                    g.DrawLine(pen, r2.X + pad, divY, r2.Right - pad, divY);
                }

                // 6-Hour Forecast Strip
                var upcoming = GetNextHourlyPoints(weather.Hourly, now, 6);
                float stripY = divY + 12f * s;
                float footerH = 22f * s;
                float stripH = Math.Max(74f * s, r2.Bottom - stripY - footerH - 12f * s);
                float cellGap = 7f * s;
                float cellW = (r2.Width - pad * 2f - cellGap * (upcoming.Count - 1)) / Math.Max(1, upcoming.Count);

                for (int i = 0; i < upcoming.Count; i++)
                {
                    int idx = en ? i : (upcoming.Count - 1 - i);
                    var pt = upcoming[i];
                    var cell = new RectangleF(r2.X + pad + idx * (cellW + cellGap), stripY, cellW, stripH);
                    FillRoundedRect(g, cell, 12f * s, cellFill);
                    DrawRoundedRect(g, cell, 12f * s, cellBorder, 0.8f);

                    string hrText = FormatHourShort(pt.TimeIso, en);
                    g.DrawString(hrText, fHrTime, bMut, new RectangleF(cell.X, cell.Y + 8f * s, cell.Width, 20f * s), sfRtlCenter);
                    DrawWeatherVectorIcon(g, pt.WeatherCode, pt.IsDay, isDay, cell.X + cell.Width * 0.5f, cell.Y + cell.Height * 0.50f, Math.Min(cell.Width, cell.Height) * 0.19f);
                    g.DrawString(string.Format("{0:0}°", pt.TemperatureC), fHrTemp, bPri, new RectangleF(cell.X, cell.Bottom - 28f * s, cell.Width, 22f * s), sfCenter);
                }

                // Status footer (last sync / offline)
                string syncText = BuildSyncFooter(weather, isOffline, en);
                g.DrawString(syncText, fFooter, bMut, new RectangleF(r2.X + pad, r2.Bottom - footerH - 6f * s, r2.Width - pad * 2f, footerH), sfRtlCenter);
            }

            // ── CARD 3: Prayer Times + Hero Countdown / Iqama Mode (Zero Seconds) ──
            var r3 = new RectangleF(panelX, c3Y, panelW, c3H);
            DrawGlassCard(g, r3, 20f * s, cardFillTop, cardFillBot, cardBorder, cardSheen);

            float heroH = Math.Min(88f * s, c3H * 0.27f);
            var heroRect = new RectangleF(r3.X + pad, r3.Y + 13f * s, r3.Width - pad * 2f, heroH);

            bool iqamaMode = schedule.IsIqamaMode && schedule.ActiveIqamaPrayer != null;
            Color heroBg = iqamaMode ? iqamaFill : nextRowFill;
            Color heroBorder = iqamaMode ? iqamaBorder : nextRowBorder;
            FillRoundedRect(g, heroRect, 14f * s, heroBg);
            DrawRoundedRect(g, heroRect, 14f * s, heroBorder, 1.3f);

            using (var fHeroLabel = MakeFont(14.5f * s, FontStyle.Bold))
            using (var fHeroTime = MakeFont(23f * s, FontStyle.Bold))
            using (var fRowName = MakeFont(16f * s, FontStyle.Bold))
            using (var fRowTime = MakeFont(15.5f * s, FontStyle.Bold))
            using (var bPri = new SolidBrush(textPrimary))
            using (var bPass = new SolidBrush(textPassed))
            using (var bWhite = new SolidBrush(whiteText))
            using (var bNextLbl = new SolidBrush(nextHeroLabelCol))
            using (var bIqLbl = new SolidBrush(iqamaLabelCol))
            {
                if (iqamaMode)
                {
                    string pName = en ? schedule.ActiveIqamaPrayer.NameEn : schedule.ActiveIqamaPrayer.NameAr;
                    string label = schedule.IsIqamaArrivedBanner
                        ? (en ? "Iqama time for " + pName : "حان وقت إقامة " + pName)
                        : (en ? "Iqama for " + pName : "إقامة صلاة " + pName);
                    string timer;
                    if (schedule.IsIqamaArrivedBanner)
                    {
                        timer = en ? "Now" : "الآن";
                    }
                    else if (schedule.TimeUntilIqama.TotalSeconds < 60.0)
                    {
                        timer = en ? "Less than 1 min" : "أقل من دقيقة";
                    }
                    else
                    {
                        int iqMins = (int)Math.Ceiling(schedule.TimeUntilIqama.TotalMinutes);
                        timer = en ? $"{iqMins} min left" : $"المتبقي على الإقامة: {iqMins} دقيقة";
                    }

                    g.DrawString(label, fHeroLabel, bIqLbl, new RectangleF(heroRect.X + 12f * s, heroRect.Y + 8f * s, heroRect.Width - 24f * s, 23f * s), sfRtlCenter);
                    g.DrawString(timer, fHeroTime, bWhite, new RectangleF(heroRect.X + 12f * s, heroRect.Y + 32f * s, heroRect.Width - 24f * s, 32f * s), sfRtlCenter);

                    // Progress bar from Adhan to Iqama
                    float barX = heroRect.X + 18f * s;
                    float barW = heroRect.Width - 36f * s;
                    float barH = 6f * s;
                    float barY = heroRect.Bottom - barH - 9f * s;
                    FillRoundedRect(g, new RectangleF(barX, barY, barW, barH), 3f * s, Color.FromArgb(75, 255, 255, 255));
                    float fillW = Math.Max(6f, (float)(barW * schedule.IqamaProgress));
                    FillRoundedRect(g, new RectangleF(barX, barY, fillW, barH), 3f * s, iqamaBarFill);
                }
                else if (schedule.NextPrayer != null)
                {
                    string pName = en ? schedule.NextPrayer.NameEn : schedule.NextPrayer.NameAr;
                    string label = en ? "Next Prayer: " + pName : "الصلاة القادمة: " + pName;
                    int totalMins = Math.Max(1, (int)Math.Ceiling(schedule.TimeUntilNext.TotalMinutes));
                    int hrs = totalMins / 60;
                    int mins = totalMins % 60;
                    string timer = en
                        ? (hrs > 0 ? $"{hrs}h {mins}m" : $"{mins}m")
                        : (hrs > 0 ? $"{hrs} س  {mins} د" : $"{mins} دقيقة");

                    g.DrawString(label, fHeroLabel, bNextLbl, new RectangleF(heroRect.X + 12f * s, heroRect.Y + 12f * s, heroRect.Width - 24f * s, 25f * s), sfRtlCenter);
                    g.DrawString(timer, fHeroTime, bWhite, new RectangleF(heroRect.X + 12f * s, heroRect.Y + 39f * s, heroRect.Width - 24f * s, 36f * s), sfRtlCenter);
                }

                // 6 Prayer rows with high-contrast alternating surfaces
                float listTop = heroRect.Bottom + 11f * s;
                float listAvail = r3.Bottom - listTop - 12f * s;
                int rowCount = Math.Max(1, schedule.Items.Count);
                float rowGap = 5f * s;
                float rowH = Math.Max(26f, (listAvail - rowGap * (rowCount - 1)) / rowCount);

                for (int i = 0; i < schedule.Items.Count; i++)
                {
                    var item = schedule.Items[i];
                    var row = new RectangleF(r3.X + pad, listTop + i * (rowH + rowGap), r3.Width - pad * 2f, rowH);

                    Brush nameBrush;
                    Brush timeBrush;
                    if (item.IsIqamaActive)
                    {
                        FillRoundedRect(g, row, 10f * s, iqamaFill);
                        DrawRoundedRect(g, row, 10f * s, iqamaBorder, 1.2f);
                        nameBrush = bWhite;
                        timeBrush = bIqLbl;
                    }
                    else if (item.IsNext)
                    {
                        FillRoundedRect(g, row, 10f * s, nextRowFill);
                        DrawRoundedRect(g, row, 10f * s, nextRowBorder, 1.2f);
                        nameBrush = bWhite;
                        timeBrush = bWhite;
                    }
                    else
                    {
                        FillRoundedRect(g, row, 9f * s, (i % 2 == 0) ? rowAltA : rowAltB);
                        nameBrush = item.IsPassed ? bPass : bPri;
                        timeBrush = item.IsPassed ? bPass : bPri;
                    }

                    string name = en ? item.NameEn : item.NameAr;
                    string timeStr = FormatTime12(item.Time, en);

                    var nameRect = new RectangleF(row.X + 14f * s, row.Y, row.Width - 28f * s, row.Height);
                    var timeRect = new RectangleF(row.X + 14f * s, row.Y, row.Width - 28f * s, row.Height);
                    g.DrawString(name, fRowName, nameBrush, nameRect, en ? sfLtrNear : sfRtl);
                    g.DrawString(timeStr, fRowTime, timeBrush, timeRect, en ? sfLtrFar : sfRtlFar);
                }
            }

            sfRtl.Dispose();
            sfRtlFar.Dispose();
            sfRtlCenter.Dispose();
            sfCenter.Dispose();
            sfLtrNear.Dispose();
            sfLtrFar.Dispose();
        }

        private static void DrawWeatherVectorIcon(Graphics g, int code, bool iconIsDay, bool lightCardBg, float cx, float cy, float r)
        {
            if (code == 0 || code == 1)
            {
                if (iconIsDay)
                {
                    Color sunCol = lightCardBg ? Color.FromArgb(255, 245, 158, 11) : Color.FromArgb(255, 255, 206, 76);
                    using (var b = new SolidBrush(sunCol))
                    using (var p = new Pen(sunCol, Math.Max(1.4f, r * 0.16f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        float sunR = r * 0.56f;
                        g.FillEllipse(b, cx - sunR, cy - sunR, sunR * 2, sunR * 2);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4.0;
                            g.DrawLine(p, cx + (float)Math.Cos(a) * r * 0.74f, cy + (float)Math.Sin(a) * r * 0.74f,
                                          cx + (float)Math.Cos(a) * r * 1.02f, cy + (float)Math.Sin(a) * r * 1.02f);
                        }
                    }
                }
                else
                {
                    // Clean crescent icon (slate-indigo on light daytime cards, soft silver on dark night cards)
                    Color moonCol = lightCardBg ? Color.FromArgb(255, 51, 65, 85) : Color.FromArgb(255, 224, 236, 255);
                    using (var path = new GraphicsPath())
                    {
                        path.AddEllipse(cx - r * 0.68f, cy - r * 0.68f, r * 1.36f, r * 1.36f);
                        var reg = new Region(path);
                        using (var cut = new GraphicsPath())
                        {
                            cut.AddEllipse(cx - r * 0.30f, cy - r * 0.85f, r * 1.24f, r * 1.24f);
                            reg.Exclude(cut);
                        }
                        using (var b = new SolidBrush(moonCol))
                        {
                            g.FillRegion(b, reg);
                        }
                        reg.Dispose();
                    }
                }
                return;
            }

            // Cloud base for cloudy/rain/fog/storm
            Color cloudColor = lightCardBg
                ? ((code >= 61 || code >= 95) ? Color.FromArgb(240, 71, 85, 105) : Color.FromArgb(240, 100, 116, 139))
                : ((code >= 61 || code >= 95) ? Color.FromArgb(235, 176, 194, 218) : Color.FromArgb(245, 236, 242, 250));
            if (code == 2) // Partly cloudy sun/moon peek
            {
                Color peekCol = iconIsDay
                    ? (lightCardBg ? Color.FromArgb(255, 245, 158, 11) : Color.FromArgb(255, 255, 206, 76))
                    : (lightCardBg ? Color.FromArgb(220, 71, 85, 105) : Color.FromArgb(220, 214, 228, 255));
                using (var sb = new SolidBrush(peekCol))
                {
                    g.FillEllipse(sb, cx - r * 0.05f, cy - r * 0.82f, r * 0.88f, r * 0.88f);
                }
            }
            using (var b = new SolidBrush(cloudColor))
            {
                g.FillEllipse(b, cx - r * 0.82f, cy - r * 0.12f, r * 0.92f, r * 0.72f);
                g.FillEllipse(b, cx - r * 0.44f, cy - r * 0.48f, r * 0.96f, r * 0.86f);
                g.FillEllipse(b, cx + r * 0.06f, cy - r * 0.16f, r * 0.78f, r * 0.74f);
                g.FillRectangle(b, cx - r * 0.50f, cy + r * 0.14f, r * 0.98f, r * 0.46f);
            }

            if (IsRainCode(code))
            {
                Color rainCol = lightCardBg ? Color.FromArgb(240, 2, 132, 199) : Color.FromArgb(240, 108, 192, 255);
                using (var rp = new Pen(rainCol, Math.Max(1.4f, r * 0.14f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(rp, cx - r * 0.36f, cy + r * 0.62f, cx - r * 0.48f, cy + r * 0.94f);
                    g.DrawLine(rp, cx, cy + r * 0.64f, cx - r * 0.12f, cy + r * 0.96f);
                    g.DrawLine(rp, cx + r * 0.36f, cy + r * 0.62f, cx + r * 0.24f, cy + r * 0.94f);
                }
            }
        }

        private static List<HourlyWeatherPoint> GetNextHourlyPoints(List<HourlyWeatherPoint> all, DateTime now, int count)
        {
            var outList = new List<HourlyWeatherPoint>();
            if (all != null)
            {
                DateTime cutoff = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
                foreach (var pt in all)
                {
                    if (DateTime.TryParse(pt.TimeIso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTime dt))
                    {
                        if (dt >= cutoff)
                        {
                            outList.Add(pt);
                            if (outList.Count >= count) break;
                        }
                    }
                }
            }

            while (outList.Count < count)
            {
                DateTime fake = now.AddHours(outList.Count + 1);
                outList.Add(new HourlyWeatherPoint
                {
                    TimeIso = fake.ToString("yyyy-MM-ddTHH:00", CultureInfo.InvariantCulture),
                    TemperatureC = 22 - Math.Abs(fake.Hour - 14) * 0.35,
                    WeatherCode = 0,
                    IsDay = fake.Hour >= 6 && fake.Hour < 18
                });
            }
            return outList;
        }

        private static string FormatHourShort(string iso, bool en)
        {
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTime dt))
            {
                int h = dt.Hour % 12; if (h == 0) h = 12;
                return h + (dt.Hour < 12 ? (en ? "a" : " ص") : (en ? "p" : " م"));
            }
            return "--";
        }

        private static string FormatTime12(DateTime dt, bool en)
        {
            int h = dt.Hour % 12; if (h == 0) h = 12;
            string ap = dt.Hour < 12 ? (en ? "AM" : "ص") : (en ? "PM" : "م");
            return string.Format("{0}:{1:00} {2}", h, dt.Minute, ap);
        }

        private static string BuildSyncFooter(WeatherData weather, bool isOffline, bool en)
        {
            if (isOffline) return en ? "Offline mode (cached data)" : "وضع أوفلاين (بيانات محفوظة)";
            if (!string.IsNullOrWhiteSpace(weather.FetchedAtUtcIso) &&
                DateTime.TryParse(weather.FetchedAtUtcIso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime utc))
            {
                DateTime local = utc.ToLocalTime();
                return (en ? "Updated " : "آخر تحديث: ") + FormatTime12(local, en);
            }
            return en ? "Live weather & prayers" : "بيانات حية محدثة";
        }

        private static void DrawGlassCard(Graphics g, RectangleF r, float radius, Color top, Color bottom, Color border, Color sheen)
        {
            // Subtle drop shadow
            var shadow = new RectangleF(r.X + 2f, r.Y + 6f, r.Width, r.Height);
            FillRoundedRect(g, shadow, radius, Color.FromArgb(62, 0, 0, 0));

            using (var path = CreateRoundedRectPath(r, radius))
            using (var bg = new LinearGradientBrush(r, top, bottom, LinearGradientMode.Vertical))
            {
                g.FillPath(bg, path);
            }
            // Subtle top specular sheen line (VisionOS glass edge)
            using (var pen = new Pen(sheen, 1.0f))
            {
                g.DrawLine(pen, r.X + radius, r.Y + 1f, r.Right - radius, r.Y + 1f);
            }
            DrawRoundedRect(g, r, radius, border, 1.15f);
        }

        private static void FillRoundedRect(Graphics g, RectangleF r, float radius, Color color)
        {
            using (var path = CreateRoundedRectPath(r, radius))
            using (var brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        private static void DrawRoundedRect(Graphics g, RectangleF r, float radius, Color color, float width)
        {
            using (var path = CreateRoundedRectPath(r, radius))
            using (var pen = new Pen(color, width))
            {
                g.DrawPath(pen, path);
            }
        }

        private static GraphicsPath CreateRoundedRectPath(RectangleF r, float radius)
        {
            float d = Math.Min(Math.Min(r.Width, r.Height), radius * 2f);
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Font MakeFont(float sizePx, FontStyle style)
        {
            // Use GraphicsUnit.Pixel so typography is 100% DPI-independent across 96 DPI Win7 and 250% 4K Win11
            float safe = Math.Max(9f, sizePx);
            return new Font("Segoe UI", safe, style, GraphicsUnit.Pixel);
        }

        private static StringFormat CreateStringFormat(bool rtl, StringAlignment align, StringAlignment lineAlign)
        {
            var sf = new StringFormat
            {
                Alignment = align,
                LineAlignment = lineAlign,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            };
            if (rtl) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            return sf;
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

        private static bool IsRainCode(int code)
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
