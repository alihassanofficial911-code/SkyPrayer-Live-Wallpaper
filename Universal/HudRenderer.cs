using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

namespace SkyPrayerUniversal
{
    /// <summary>
    /// Layer B — Native GDI+ Desktop HUD Renderer with exact visual parity to the Windows 11 flagship HUD.
    /// Outputs premultiplied ARGB (Format32bppPArgb) with AntiAliasGridFit for crisp UpdateLayeredWindow rendering.
    /// </summary>
    public static class HudRenderer
    {
        public static (int width, int height) ComputeStripSize(int screenWidth, int workingAreaHeight)
        {
            float s = Math.Max(0.72f, Math.Min(2.0f, workingAreaHeight / 1040f));
            int w = Math.Max(340, Math.Min((int)(screenWidth * 0.34f), (int)Math.Round(410f * s)));
            return (w, Math.Max(480, workingAreaHeight));
        }

        public static Bitmap RenderStrip(RenderContext ctx, int stripW, int stripH)
        {
            var settings = ctx.Settings ?? new AppSettings();
            bool en = settings.Language == "en";
            var sc = NativeWallpaperRenderer.EvaluateScene(ctx);
            bool isDay = sc.IsDay;

            var schedule = DataServices.EvaluateSchedule(ctx.TodayPrayers, ctx.TomorrowPrayers, settings, ctx.Now);
            if (sc.ForceIqama && schedule.Items.Count >= 4)
            {
                var asr = schedule.Items[3];
                schedule.IsIqamaMode = true;
                schedule.IsIqamaArrivedBanner = false;
                schedule.ActiveIqamaPrayer = asr;
                schedule.ActiveIqamaTotalMinutes = Math.Max(10, settings.GetIqamaMinutes("Asr"));
                schedule.TimeUntilIqama = TimeSpan.FromMinutes(Math.Max(1, schedule.ActiveIqamaTotalMinutes - 4)).Add(TimeSpan.FromSeconds(28));
                schedule.IqamaProgress = 0.28;
                foreach (var it in schedule.Items) it.IsIqamaActive = false;
                asr.IsIqamaActive = true;
            }

            // Use premultiplied ARGB for flawless UpdateLayeredWindow alpha blending
            var bmp = new Bitmap(stripW, stripH, PixelFormat.Format32bppPArgb);
            bmp.SetResolution(96f, 96f);

            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; // Zero ClearType color fringes on transparent window

                float s = Math.Max(0.72f, Math.Min(2.0f, stripH / 1040f));
                float padR = Math.Max(14f, 16f * s);
                float padL = Math.Max(8f, 10f * s);
                float marginTop = Math.Max(14f, 16f * s);
                float marginBot = Math.Max(14f, 16f * s);
                float gap = Math.Max(10f, 11f * s);
                float cardW = stripW - padR - padL;
                float cardX = padL;
                float radius = 16f * s;

                // Card heights leaving clean OPEN SKY breathing room between Card 2 and Card 3
                float c1H = Math.Min(126f * s + 16f, stripH * 0.205f);
                float c2H = Math.Min(164f * s + 22f, stripH * 0.268f);
                float c3H = Math.Min(212f * s + 34f, stripH * 0.345f);

                // Safety clamp if viewport is unusually short
                float maxTotal = stripH - marginTop - marginBot - gap * 2f;
                if (c1H + c2H + c3H > maxTotal)
                {
                    float k = maxTotal / (c1H + c2H + c3H);
                    c1H *= k; c2H *= k; c3H *= k;
                }

                float c1Y = marginTop;
                float c2Y = c1Y + c1H + gap;
                float c3Y = stripH - marginBot - c3H;

                // ── Palette (Exact Obsidian Night vs Crisp Frosted Day) ─────────
                Color cardFill = isDay ? Color.FromArgb(215, 244, 249, 255) : Color.FromArgb(204, 12, 19, 36);
                Color cardBorder = isDay ? Color.FromArgb(190, 255, 255, 255) : Color.FromArgb(52, 148, 175, 220);
                Color cardSheen = isDay ? Color.FromArgb(210, 255, 255, 255) : Color.FromArgb(72, 186, 214, 252);
                Color dividerCol = isDay ? Color.FromArgb(42, 15, 23, 42) : Color.FromArgb(42, 148, 175, 220);

                Color textPrimary = isDay ? Color.FromArgb(255, 15, 23, 42) : Color.FromArgb(255, 248, 250, 252);
                Color textMuted = isDay ? Color.FromArgb(255, 71, 85, 105) : Color.FromArgb(255, 156, 175, 204);
                Color textSubtle = isDay ? Color.FromArgb(255, 100, 116, 139) : Color.FromArgb(255, 148, 163, 184);
                Color accentSky = isDay ? Color.FromArgb(255, 2, 132, 199) : Color.FromArgb(255, 56, 189, 248);
                Color accentMint = isDay ? Color.FromArgb(255, 5, 150, 105) : Color.FromArgb(255, 52, 211, 153);
                Color accentMintSoft = isDay ? Color.FromArgb(255, 209, 250, 229) : Color.FromArgb(255, 167, 243, 208);

                Color moonPillBg = isDay ? Color.FromArgb(30, 15, 118, 110) : Color.FromArgb(145, 15, 42, 62);
                Color moonPillBorder = isDay ? Color.FromArgb(80, 15, 118, 110) : Color.FromArgb(115, 45, 212, 191);
                Color moonPillText = isDay ? Color.FromArgb(255, 17, 94, 89) : Color.FromArgb(255, 153, 246, 228);

                Color heroBgNormal = isDay ? Color.FromArgb(215, 219, 234, 254) : Color.FromArgb(135, 30, 58, 100);
                Color heroBorderNormal = isDay ? Color.FromArgb(165, 59, 130, 246) : Color.FromArgb(100, 56, 189, 248);
                Color heroBgIqama = isDay ? Color.FromArgb(228, 5, 120, 87) : Color.FromArgb(168, 6, 95, 70);
                Color heroBorderIqama = isDay ? Color.FromArgb(220, 16, 185, 129) : Color.FromArgb(195, 52, 211, 153);

                Color gridBgNormal = isDay ? Color.FromArgb(24, 15, 23, 42) : Color.FromArgb(28, 148, 175, 220);
                Color gridBorderNormal = isDay ? Color.FromArgb(22, 15, 23, 42) : Color.FromArgb(30, 148, 175, 220);
                Color gridBgNext = isDay ? Color.FromArgb(218, 29, 78, 216) : Color.FromArgb(95, 24, 78, 138);
                Color gridBorderNext = isDay ? Color.FromArgb(240, 37, 99, 235) : Color.FromArgb(220, 56, 189, 248);
                Color gridBgIqama = isDay ? Color.FromArgb(228, 5, 120, 87) : Color.FromArgb(135, 6, 95, 70);
                Color gridBorderIqama = isDay ? Color.FromArgb(230, 16, 185, 129) : Color.FromArgb(220, 52, 211, 153);

                var sfRtlNear = MakeSf(!en, StringAlignment.Near, StringAlignment.Center);
                var sfRtlFar = MakeSf(!en, StringAlignment.Far, StringAlignment.Center);
                var sfRtlCenter = MakeSf(!en, StringAlignment.Center, StringAlignment.Center);
                var sfLtrNear = MakeSf(false, StringAlignment.Near, StringAlignment.Center);
                var sfLtrFar = MakeSf(false, StringAlignment.Far, StringAlignment.Center);
                var sfCenter = MakeSf(false, StringAlignment.Center, StringAlignment.Center);

                // ── CARD 1: Clock & Date (Top-Right) ────────────────────────────
                var r1 = new RectangleF(cardX, c1Y, cardW, c1H);
                DrawGlassCard(g, r1, radius, cardFill, cardBorder, cardSheen);

                float p = Math.Max(13f, 15f * s);
                int h12 = ctx.Now.Hour % 12; if (h12 == 0) h12 = 12;
                string ampm = ctx.Now.Hour < 12 ? (en ? "AM" : "ص") : (en ? "PM" : "م");
                string timeDigits = string.Format("{0}:{1:00}", h12, ctx.Now.Minute);

                using (var fClock = MakeFont(Math.Max(34f, 44f * s), FontStyle.Bold))
                using (var fAmPm = MakeFont(Math.Max(13f, 16f * s), FontStyle.Bold))
                using (var fHijri = MakeFont(Math.Max(12f, 13.5f * s), FontStyle.Bold))
                using (var fGreg = MakeFont(Math.Max(10.5f, 11.5f * s), FontStyle.Regular))
                using (var fCity = MakeFont(Math.Max(11f, 12.5f * s), FontStyle.Bold))
                using (var fPill = MakeFont(Math.Max(10f, 11f * s), FontStyle.Bold))
                using (var bPri = new SolidBrush(textPrimary))
                using (var bMut = new SolidBrush(textMuted))
                using (var bSub = new SolidBrush(textSubtle))
                using (var bSky = new SolidBrush(accentSky))
                using (var bPillT = new SolidBrush(moonPillText))
                {
                    // Clock row: large bold 11:07 with small م/ص right beside it
                    SizeF numSz = g.MeasureString(timeDigits, fClock, 300, sfCenter);
                    float clockTop = r1.Y + 8f * s;
                    float clockH = Math.Max(38f, 46f * s);
                    if (!en)
                    {
                        var digitsR = new RectangleF(r1.Right - p - numSz.Width + 6f, clockTop, numSz.Width, clockH);
                        g.DrawString(timeDigits, fClock, bPri, digitsR, sfCenter);
                        var apR = new RectangleF(digitsR.X - 18f * s, clockTop + 14f * s, 26f * s, 26f * s);
                        g.DrawString(ampm, fAmPm, bMut, apR, sfRtlFar);
                    }
                    else
                    {
                        var digitsR = new RectangleF(r1.X + p - 4f, clockTop, numSz.Width, clockH);
                        g.DrawString(timeDigits, fClock, bPri, digitsR, sfCenter);
                        var apR = new RectangleF(digitsR.Right, clockTop + 14f * s, 38f * s, 26f * s);
                        g.DrawString(ampm, fAmPm, bMut, apR, sfLtrNear);
                    }

                    // Preview chip (if active)
                    if (ctx.Preview != PreviewScene.Real)
                    {
                        float bw = 58f * s, bh = 18f * s;
                        var br = new RectangleF(en ? r1.Right - p - bw : r1.X + p, r1.Y + 12f * s, bw, bh);
                        FillRoundedRect(g, br, 8f * s, Color.FromArgb(205, 217, 119, 6));
                        using (var bwBrush = new SolidBrush(Color.White))
                        {
                            g.DrawString(en ? "PREVIEW" : "معاينة", fPill, bwBrush, br, sfCenter);
                        }
                    }

                    // Hijri + Gregorian date lines
                    string hijri = DataServices.FormatHijriDate(ctx.TodayPrayers, settings.HijriDayOffset, settings.Language);
                    string greg = ctx.Now.ToString(en ? "ddd, dd MMM yyyy" : "dddd، dd MMMM yyyy", en ? CultureInfo.InvariantCulture : new CultureInfo("ar-EG"));
                    float dateY = clockTop + clockH - 2f;
                    g.DrawString(hijri, fHijri, bSky, new RectangleF(r1.X + p, dateY, r1.Width - p * 2f, 20f * s), en ? sfLtrNear : sfRtlNear);
                    g.DrawString(greg, fGreg, bSub, new RectangleF(r1.X + p, dateY + 19f * s, r1.Width - p * 2f, 18f * s), en ? sfLtrNear : sfRtlNear);

                    // Bottom row: Pin + City (right) & Moon Phase teal pill (left)
                    float rowY = r1.Bottom - 26f * s - 4f;
                    float rowH = 22f * s;
                    string moonLabel = Astronomy.FormatMoonPhaseLabel(sc.MoonPhase, sc.MoonFraction, settings.Language);
                    float pillW = Math.Min(r1.Width * 0.54f, Math.Max(118f * s, g.MeasureString(moonLabel, fPill).Width + 18f * s));
                    var pillR = en
                        ? new RectangleF(r1.Right - p - pillW, rowY, pillW, rowH)
                        : new RectangleF(r1.X + p, rowY, pillW, rowH);
                    FillRoundedRect(g, pillR, rowH * 0.5f, moonPillBg);
                    DrawRoundedRect(g, pillR, rowH * 0.5f, moonPillBorder, 1f);
                    g.DrawString(moonLabel, fPill, bPillT, pillR, sfRtlCenter);

                    // Location pin + city name
                    float pinSz = 11f * s;
                    float cityAvailW = r1.Width - p * 2f - pillW - 10f * s;
                    if (!en)
                    {
                        float pinX = r1.Right - p - pinSz * 0.5f;
                        DrawLocationPin(g, pinX, rowY + rowH * 0.5f, pinSz, accentSky);
                        g.DrawString(settings.CityName, fCity, bMut, new RectangleF(r1.X + p + pillW + 6f * s, rowY, cityAvailW - pinSz - 4f, rowH), sfRtlNear);
                    }
                    else
                    {
                        float pinX = r1.X + p + pinSz * 0.5f;
                        DrawLocationPin(g, pinX, rowY + rowH * 0.5f, pinSz, accentSky);
                        g.DrawString(settings.CityName, fCity, bMut, new RectangleF(r1.X + p + pinSz + 5f, rowY, cityAvailW - pinSz - 4f, rowH), sfLtrNear);
                    }
                }

                // ── CARD 2: Weather & 7-Hour Strip (Below Clock) ────────────────
                var r2 = new RectangleF(cardX, c2Y, cardW, c2H);
                DrawGlassCard(g, r2, radius, cardFill, cardBorder, cardSheen);

                using (var fTemp = MakeFont(Math.Max(34f, 44f * s), FontStyle.Bold))
                using (var fCond = MakeFont(Math.Max(12.5f, 14.5f * s), FontStyle.Bold))
                using (var fMeta = MakeFont(Math.Max(10f, 11.5f * s), FontStyle.Regular))
                using (var fHrTime = MakeFont(Math.Max(9.5f, 10.5f * s), FontStyle.Regular))
                using (var fHrTemp = MakeFont(Math.Max(11f, 12.5f * s), FontStyle.Bold))
                using (var fFooter = MakeFont(Math.Max(9f, 10f * s), FontStyle.Regular))
                using (var bPri = new SolidBrush(textPrimary))
                using (var bMut = new SolidBrush(textMuted))
                using (var bSub = new SolidBrush(textSubtle))
                using (var bSky = new SolidBrush(accentSky))
                {
                    float topY = r2.Y + 11f * s;
                    float iconSz = Math.Max(34f, 42f * s);
                    string tempStr = string.Format("{0:0}°", sc.Weather.TemperatureC);
                    float tempW = Math.Max(72f, 88f * s);

                    if (!en)
                    {
                        DrawOutlineWeatherIcon(g, sc.Weather.WeatherCode, isDay, isDay, r2.Right - p - iconSz * 0.5f, topY + 26f * s, iconSz * 0.44f);
                        g.DrawString(tempStr, fTemp, bPri, new RectangleF(r2.Right - p - iconSz - tempW + 2f, topY - 2f, tempW, 54f * s), sfCenter);

                        float infoW = r2.Width - p * 2f - iconSz - tempW - 4f;
                        string cond = DataServices.GetWeatherLabel(sc.Weather.WeatherCode, isDay, settings.Language);
                        string feels = string.Format("المحسوسة {0:0}°", sc.Weather.ApparentTemperatureC);
                        string hw = string.Format("{0}%  •  {1:0} كم/س", sc.Weather.HumidityPercent, sc.Weather.WindSpeedKmh);
                        g.DrawString(cond, fCond, bSky, new RectangleF(r2.X + p, topY + 2f, infoW, 20f * s), sfRtlFar);
                        g.DrawString(feels, fMeta, bMut, new RectangleF(r2.X + p, topY + 22f * s, infoW, 17f * s), sfRtlFar);
                        g.DrawString(hw, fMeta, bSub, new RectangleF(r2.X + p, topY + 38f * s, infoW, 16f * s), sfRtlFar);
                    }
                    else
                    {
                        DrawOutlineWeatherIcon(g, sc.Weather.WeatherCode, isDay, isDay, r2.X + p + iconSz * 0.5f, topY + 26f * s, iconSz * 0.44f);
                        g.DrawString(tempStr, fTemp, bPri, new RectangleF(r2.X + p + iconSz - 2f, topY - 2f, tempW, 54f * s), sfCenter);

                        float infoX = r2.X + p + iconSz + tempW + 4f;
                        float infoW = r2.Right - p - infoX;
                        string cond = DataServices.GetWeatherLabel(sc.Weather.WeatherCode, isDay, settings.Language);
                        string feels = string.Format("Feels {0:0}°", sc.Weather.ApparentTemperatureC);
                        string hw = string.Format("{0}%  •  {1:0} km/h", sc.Weather.HumidityPercent, sc.Weather.WindSpeedKmh);
                        g.DrawString(cond, fCond, bSky, new RectangleF(infoX, topY + 2f, infoW, 20f * s), sfLtrFar);
                        g.DrawString(feels, fMeta, bMut, new RectangleF(infoX, topY + 22f * s, infoW, 17f * s), sfLtrFar);
                        g.DrawString(hw, fMeta, bSub, new RectangleF(infoX, topY + 38f * s, infoW, 16f * s), sfLtrFar);
                    }

                    // Thin horizontal divider
                    float divY = topY + Math.Max(54f, 60f * s);
                    using (var pen = new Pen(dividerCol, 1f))
                    {
                        g.DrawLine(pen, r2.X + p, divY, r2.Right - p, divY);
                    }

                    // Clean 7-hour forecast row directly on card surface (NO heavy boxed sub-cards!)
                    var upcoming = GetNextHourlyPoints(sc.Weather.Hourly, ctx.Now, 7);
                    float footerH = 16f * s;
                    float hourlyY = divY + 6f * s;
                    float hourlyH = Math.Max(48f, r2.Bottom - hourlyY - footerH - 13f * s);
                    float colW = (r2.Width - p * 2f) / Math.Max(1, upcoming.Count);

                    for (int i = 0; i < upcoming.Count; i++)
                    {
                        int idx = en ? i : (upcoming.Count - 1 - i);
                        var pt = upcoming[i];
                        float cx = r2.X + p + idx * colW;
                        g.DrawString(FormatHourShort(pt.TimeIso, en), fHrTime, bSub, new RectangleF(cx, hourlyY, colW, 15f * s), sfRtlCenter);
                        DrawOutlineWeatherIcon(g, pt.WeatherCode, pt.IsDay, isDay, cx + colW * 0.5f, hourlyY + hourlyH * 0.48f, Math.Min(colW, hourlyH) * 0.21f);
                        g.DrawString(string.Format("{0:0}°", pt.TemperatureC), fHrTemp, bPri, new RectangleF(cx, hourlyY + hourlyH - 17f * s, colW, 17f * s), sfCenter);
                    }

                    // Subtle sync footer
                    string syncText = BuildSyncFooter(sc.Weather, ctx.IsOffline, en);
                    g.DrawString(syncText, fFooter, bSub, new RectangleF(r2.X + p, r2.Bottom - footerH - 4f, r2.Width - p * 2f, footerH), sfRtlCenter);
                }

                // ── CARD 3: Prayer Times + Live HH:MM:SS + 2×3 Grid (Bottom-Right) ──
                var r3 = new RectangleF(cardX, c3Y, cardW, c3H);
                DrawGlassCard(g, r3, radius, cardFill, cardBorder, cardSheen);

                bool iqamaMode = schedule.IsIqamaMode && schedule.ActiveIqamaPrayer != null;
                Color heroBg = iqamaMode ? heroBgIqama : heroBgNormal;
                Color heroBorder = iqamaMode ? heroBorderIqama : heroBorderNormal;

                using (var fHdr = MakeFont(Math.Max(11.5f, 13f * s), FontStyle.Bold))
                using (var fHeroSub = MakeFont(Math.Max(10f, 11f * s), FontStyle.Regular))
                using (var fHeroName = MakeFont(Math.Max(14f, 16.5f * s), FontStyle.Bold))
                using (var fHeroTimer = MakeFont(Math.Max(21f, 25f * s), FontStyle.Bold))
                using (var fCellName = MakeFont(Math.Max(11f, 12.5f * s), FontStyle.Bold))
                using (var fCellTime = MakeFont(Math.Max(11f, 12.5f * s), FontStyle.Bold))
                using (var bPri = new SolidBrush(textPrimary))
                using (var bMut = new SolidBrush(textMuted))
                using (var bSub = new SolidBrush(textSubtle))
                using (var bSky = new SolidBrush(accentSky))
                using (var bMint = new SolidBrush(accentMint))
                using (var bWhite = new SolidBrush(Color.White))
                using (var bMintSoft = new SolidBrush(accentMintSoft))
                {
                    // Card Header
                    float hdrY = r3.Y + 9f * s;
                    float hdrH = 20f * s;
                    string hdrText = en ? "Prayer Times" : "مواقيت الصلاة";
                    g.DrawString(hdrText, fHdr, bPri, new RectangleF(r3.X + p, hdrY, r3.Width - p * 2f, hdrH), en ? sfLtrNear : sfRtlNear);

                    // Horizontal Countdown Hero Box
                    float heroY = hdrY + hdrH + 7f * s;
                    float heroH = Math.Max(52f, Math.Min(64f * s, c3H * 0.27f));
                    var heroR = new RectangleF(r3.X + p, heroY, r3.Width - p * 2f, heroH);
                    FillRoundedRect(g, heroR, 12f * s, heroBg);
                    DrawRoundedRect(g, heroR, 12f * s, heroBorder, 1.15f);

                    if (iqamaMode)
                    {
                        string pName = en ? schedule.ActiveIqamaPrayer.NameEn : schedule.ActiveIqamaPrayer.NameAr;
                        string subLabel = schedule.IsIqamaArrivedBanner
                            ? (en ? "Iqama Time" : "حان وقت الإقامة")
                            : (en ? "Iqama Remaining" : "المتبقي على الإقامة");
                        string mainLabel = en ? pName : "إقامة " + pName;
                        string timerText = schedule.IsIqamaArrivedBanner
                            ? (en ? "NOW" : "الآن")
                            : FormatTimerMmSs(schedule.TimeUntilIqama);

                        if (!en)
                        {
                            g.DrawString(timerText, fHeroTimer, bWhite, new RectangleF(heroR.X + 12f, heroR.Y, heroR.Width * 0.50f, heroR.Height), sfLtrNear);
                            g.DrawString(subLabel, fHeroSub, bMintSoft, new RectangleF(heroR.X + heroR.Width * 0.45f, heroR.Y + 8f * s, heroR.Width * 0.55f - 12f, 18f * s), sfRtlNear);
                            g.DrawString(mainLabel, fHeroName, bWhite, new RectangleF(heroR.X + heroR.Width * 0.45f, heroR.Y + 25f * s, heroR.Width * 0.55f - 12f, 24f * s), sfRtlNear);
                        }
                        else
                        {
                            g.DrawString(subLabel, fHeroSub, bMintSoft, new RectangleF(heroR.X + 12f, heroR.Y + 8f * s, heroR.Width * 0.55f - 12f, 18f * s), sfLtrNear);
                            g.DrawString(mainLabel, fHeroName, bWhite, new RectangleF(heroR.X + 12f, heroR.Y + 25f * s, heroR.Width * 0.55f - 12f, 24f * s), sfLtrNear);
                            g.DrawString(timerText, fHeroTimer, bWhite, new RectangleF(heroR.Right - heroR.Width * 0.48f - 12f, heroR.Y, heroR.Width * 0.48f, heroR.Height), sfLtrFar);
                        }
                    }
                    else if (schedule.NextPrayer != null)
                    {
                        string pName = en ? schedule.NextPrayer.NameEn : schedule.NextPrayer.NameAr;
                        string subLabel = en ? "Next Prayer" : "الصلاة القادمة";
                        string timerText = FormatTimerHhMmSs(schedule.TimeUntilNext);
                        Brush heroNameBrush = isDay ? bPri : bSky;

                        if (!en)
                        {
                            g.DrawString(timerText, fHeroTimer, bPri, new RectangleF(heroR.X + 12f, heroR.Y, heroR.Width * 0.54f, heroR.Height), sfLtrNear);
                            g.DrawString(subLabel, fHeroSub, bMut, new RectangleF(heroR.X + heroR.Width * 0.52f, heroR.Y + 8f * s, heroR.Width * 0.48f - 12f, 18f * s), sfRtlNear);
                            g.DrawString(pName, fHeroName, heroNameBrush, new RectangleF(heroR.X + heroR.Width * 0.52f, heroR.Y + 25f * s, heroR.Width * 0.48f - 12f, 24f * s), sfRtlNear);
                        }
                        else
                        {
                            g.DrawString(subLabel, fHeroSub, bMut, new RectangleF(heroR.X + 12f, heroR.Y + 8f * s, heroR.Width * 0.48f - 12f, 18f * s), sfLtrNear);
                            g.DrawString(pName, fHeroName, heroNameBrush, new RectangleF(heroR.X + 12f, heroR.Y + 25f * s, heroR.Width * 0.48f - 12f, 24f * s), sfLtrNear);
                            g.DrawString(timerText, fHeroTimer, bPri, new RectangleF(heroR.Right - heroR.Width * 0.52f - 12f, heroR.Y, heroR.Width * 0.52f, heroR.Height), sfLtrFar);
                        }
                    }

                    // Thin horizontal progress bar directly beneath hero box
                    float barY = heroR.Bottom + 7f * s;
                    float barH = Math.Max(3f, 3.5f * s);
                    FillRoundedRect(g, new RectangleF(heroR.X, barY, heroR.Width, barH), barH * 0.5f, dividerCol);
                    double progress = iqamaMode
                        ? schedule.IqamaProgress
                        : ComputeBetweenPrayerProgress(schedule, ctx.Now);
                    float fillW = Math.Max(barH, (float)(heroR.Width * Math.Max(0.02, Math.Min(1.0, progress))));
                    FillRoundedRect(g, new RectangleF(heroR.X, barY, fillW, barH), barH * 0.5f, iqamaMode ? accentMint : accentSky);

                    // 2-Column × 3-Row Compact Prayer Grid
                    // Right col: الفجر (0) | الظهر (2) | المغرب (4)
                    // Left col:  الشروق (1) | العصر (3) | العشاء (5)
                    float gridTop = barY + barH + 9f * s;
                    float gridAvailH = r3.Bottom - gridTop - 11f * s;
                    float cellGapX = 7f * s;
                    float cellGapY = 6f * s;
                    float cellW = (r3.Width - p * 2f - cellGapX) * 0.5f;
                    float cellH = Math.Max(26f, (gridAvailH - cellGapY * 2f) / 3f);

                    for (int i = 0; i < Math.Min(6, schedule.Items.Count); i++)
                    {
                        var item = schedule.Items[i];
                        int rowIdx = i / 2;
                        bool isEven = (i % 2 == 0);
                        int colIdx = en ? (isEven ? 0 : 1) : (isEven ? 1 : 0);

                        var cellR = new RectangleF(
                            r3.X + p + colIdx * (cellW + cellGapX),
                            gridTop + rowIdx * (cellH + cellGapY),
                            cellW,
                            cellH);

                        Color bg, border;
                        Brush nameB, timeB;
                        if (item.IsIqamaActive)
                        {
                            bg = gridBgIqama; border = gridBorderIqama;
                            nameB = bWhite; timeB = isDay ? bWhite : bMintSoft;
                        }
                        else if (item.IsNext)
                        {
                            bg = gridBgNext; border = gridBorderNext;
                            nameB = bWhite; timeB = bWhite;
                        }
                        else
                        {
                            bg = gridBgNormal; border = gridBorderNormal;
                            nameB = item.IsPassed ? bSub : bMut;
                            timeB = item.IsPassed ? bSub : bPri;
                        }

                        FillRoundedRect(g, cellR, 9f * s, bg);
                        DrawRoundedRect(g, cellR, 9f * s, border, (item.IsNext || item.IsIqamaActive) ? 1.25f : 0.9f);

                        string name = en ? item.NameEn : item.NameAr;
                        string timeStr = FormatTime12(item.Time, en);
                        var inner = new RectangleF(cellR.X + 9f * s, cellR.Y, cellR.Width - 18f * s, cellR.Height);
                        g.DrawString(name, fCellName, nameB, inner, en ? sfLtrNear : sfRtlNear);
                        g.DrawString(timeStr, fCellTime, timeB, inner, en ? sfLtrFar : sfRtlFar);
                    }
                }

                sfRtlNear.Dispose(); sfRtlFar.Dispose(); sfRtlCenter.Dispose();
                sfLtrNear.Dispose(); sfLtrFar.Dispose(); sfCenter.Dispose();
            }

            return bmp;
        }

        private static double ComputeBetweenPrayerProgress(ScheduleEvaluation schedule, DateTime now)
        {
            if (schedule.NextPrayer == null || schedule.Items.Count == 0) return 0.25;
            DateTime prev = now.Date;
            foreach (var it in schedule.Items)
            {
                if (it.Time <= now && it.Time > prev) prev = it.Time;
            }
            double total = (schedule.NextPrayer.Time - prev).TotalSeconds;
            if (total <= 1.0) return 0.5;
            return Math.Max(0.03, Math.Min(1.0, (now - prev).TotalSeconds / total));
        }

        private static void DrawLocationPin(Graphics g, float cx, float cy, float size, Color color)
        {
            float r = size * 0.36f;
            using (var pen = new Pen(color, Math.Max(1.3f, size * 0.14f)))
            using (var path = new GraphicsPath())
            {
                path.AddArc(cx - r, cy - size * 0.44f, r * 2f, r * 2f, 180, 180);
                path.AddLine(cx + r, cy - size * 0.08f, cx, cy + size * 0.46f);
                path.AddLine(cx, cy + size * 0.46f, cx - r, cy - size * 0.08f);
                path.CloseFigure();
                g.DrawPath(pen, path);
            }
            using (var b = new SolidBrush(color))
            {
                g.FillEllipse(b, cx - size * 0.12f, cy - size * 0.20f, size * 0.24f, size * 0.24f);
            }
        }

        private static void DrawOutlineWeatherIcon(Graphics g, int code, bool iconIsDay, bool lightCardBg, float cx, float cy, float r)
        {
            Color stroke = lightCardBg ? Color.FromArgb(255, 51, 65, 85) : Color.FromArgb(255, 226, 232, 240);
            Color sunCol = lightCardBg ? Color.FromArgb(255, 245, 158, 11) : Color.FromArgb(255, 252, 211, 77);
            float pw = Math.Max(1.3f, r * 0.16f);

            if (code == 0 || code == 1)
            {
                if (iconIsDay)
                {
                    using (var pen = new Pen(sunCol, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        float sr = r * 0.48f;
                        g.DrawEllipse(pen, cx - sr, cy - sr, sr * 2f, sr * 2f);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4.0;
                            g.DrawLine(pen,
                                cx + (float)Math.Cos(a) * r * 0.70f, cy + (float)Math.Sin(a) * r * 0.70f,
                                cx + (float)Math.Cos(a) * r * 0.96f, cy + (float)Math.Sin(a) * r * 0.96f);
                        }
                    }
                }
                else
                {
                    using (var pen = new Pen(stroke, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    using (var path = new GraphicsPath())
                    {
                        path.AddArc(cx - r * 0.65f, cy - r * 0.65f, r * 1.3f, r * 1.3f, 35, 250);
                        g.DrawPath(pen, path);
                    }
                }
                return;
            }

            // Minimalist crisp cloud outline
            using (var pen = new Pen(stroke, pw) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var path = new GraphicsPath())
            {
                path.AddArc(cx - r * 0.85f, cy - r * 0.08f, r * 0.72f, r * 0.70f, 90, 180);
                path.AddArc(cx - r * 0.48f, cy - r * 0.48f, r * 0.92f, r * 0.84f, 180, 165);
                path.AddArc(cx + r * 0.14f, cy - r * 0.14f, r * 0.70f, r * 0.76f, 260, 190);
                path.CloseFigure();
                g.DrawPath(pen, path);
            }

            if (NativeWallpaperRenderer.IsRainCode(code))
            {
                Color rainCol = lightCardBg ? Color.FromArgb(255, 2, 132, 199) : Color.FromArgb(255, 56, 189, 248);
                using (var rp = new Pen(rainCol, Math.Max(1.2f, r * 0.13f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(rp, cx - r * 0.34f, cy + r * 0.68f, cx - r * 0.44f, cy + r * 0.96f);
                    g.DrawLine(rp, cx + r * 0.02f, cy + r * 0.68f, cx - r * 0.08f, cy + r * 0.96f);
                    g.DrawLine(rp, cx + r * 0.38f, cy + r * 0.68f, cx + r * 0.28f, cy + r * 0.96f);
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
                    if (DateTime.TryParse(pt.TimeIso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTime dt) && dt >= cutoff)
                    {
                        outList.Add(pt);
                        if (outList.Count >= count) break;
                    }
                }
            }
            while (outList.Count < count)
            {
                DateTime fake = now.AddHours(outList.Count + 1);
                outList.Add(new HourlyWeatherPoint
                {
                    TimeIso = fake.ToString("yyyy-MM-ddTHH:00", CultureInfo.InvariantCulture),
                    TemperatureC = 14 - Math.Abs(fake.Hour - 14) * 0.25,
                    WeatherCode = 2,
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

        private static string FormatTimerHhMmSs(TimeSpan ts)
        {
            if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
            return string.Format("{0:00}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
        }

        private static string FormatTimerMmSs(TimeSpan ts)
        {
            if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
            return string.Format("{0:00}:{1:00}", (int)ts.TotalMinutes, ts.Seconds);
        }

        private static string BuildSyncFooter(WeatherData weather, bool isOffline, bool en)
        {
            if (isOffline) return en ? "Offline mode (cached data)" : "وضع أوفلاين (بيانات محفوظة)";
            if (!string.IsNullOrWhiteSpace(weather.FetchedAtUtcIso) &&
                DateTime.TryParse(weather.FetchedAtUtcIso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime utc))
            {
                return (en ? "Updated " : "آخر تحديث: ") + FormatTime12(utc.ToLocalTime(), en);
            }
            return en ? "Live weather & prayers" : "بيانات حية محدثة";
        }

        private static void DrawGlassCard(Graphics g, RectangleF r, float radius, Color fill, Color border, Color sheen)
        {
            using (var path = CreateRoundedRectPath(r, radius))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }
            using (var pen = new Pen(sheen, 1.0f))
            {
                g.DrawLine(pen, r.X + radius, r.Y + 0.8f, r.Right - radius, r.Y + 0.8f);
            }
            DrawRoundedRect(g, r, radius, border, 1.0f);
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
            return new Font("Segoe UI", Math.Max(9f, sizePx), style, GraphicsUnit.Pixel);
        }

        private static StringFormat MakeSf(bool rtl, StringAlignment align, StringAlignment lineAlign)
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
    }
}
