using System;

namespace SkyPrayerUniversal
{
    public struct CelestialPosition
    {
        public double AzimuthRad;
        public double AltitudeRad;
        public double AzimuthDeg;  // 0 = North, 90 = East, 180 = South, 270 = West
        public double AltitudeDeg;
    }

    public struct MoonIlluminationInfo
    {
        public double Fraction; // 0..1
        public double Phase;    // 0 = New, 0.25 = First Quarter, 0.5 = Full, 0.75 = Last Quarter
        public double Angle;    // bright-limb angle in radians
    }

    /// <summary>
    /// Exact C# port of ui/astronomy.js (SunCalc equations) for zero-dependency native sky rendering.
    /// </summary>
    public static class Astronomy
    {
        private const double PI = Math.PI;
        private const double Rad = PI / 180.0;
        private const double Deg = 180.0 / PI;
        private const double J2000 = 2451545.0;
        private const double Obliquity = Rad * 23.4397;
        private static readonly DateTime UnixEpochUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static double ToDays(DateTime date)
        {
            DateTime utc = date.Kind == DateTimeKind.Utc ? date : date.ToUniversalTime();
            double julian = (utc - UnixEpochUtc).TotalDays - 0.5 + 2440588.0;
            return julian - J2000;
        }

        private static double RightAscension(double l, double b)
        {
            return Math.Atan2(
                Math.Sin(l) * Math.Cos(Obliquity) - Math.Tan(b) * Math.Sin(Obliquity),
                Math.Cos(l));
        }

        private static double Declination(double l, double b)
        {
            return Math.Asin(
                Math.Sin(b) * Math.Cos(Obliquity) + Math.Cos(b) * Math.Sin(Obliquity) * Math.Sin(l));
        }

        private static double Azimuth(double H, double phi, double dec)
        {
            return Math.Atan2(
                Math.Sin(H),
                Math.Cos(H) * Math.Sin(phi) - Math.Tan(dec) * Math.Cos(phi));
        }

        private static double Altitude(double H, double phi, double dec)
        {
            return Math.Asin(
                Math.Sin(phi) * Math.Sin(dec) + Math.Cos(phi) * Math.Cos(dec) * Math.Cos(H));
        }

        private static double SiderealTime(double d, double lw)
        {
            return Rad * (280.16 + 360.9856235 * d) - lw;
        }

        private static double AstroRefraction(double h)
        {
            if (h < 0) h = 0;
            return 0.0002967 / Math.Tan(h + 0.00312536 / (h + 0.08901179));
        }

        private static void SunCoords(double d, out double ra, out double dec)
        {
            double M = Rad * (357.5291 + 0.98560028 * d);
            double C = Rad * (1.9148 * Math.Sin(M) + 0.02 * Math.Sin(2 * M) + 0.0003 * Math.Sin(3 * M));
            double P = Rad * 102.9372;
            double L = M + C + P + PI;
            dec = Declination(L, 0);
            ra = RightAscension(L, 0);
        }

        private static void MoonCoords(double d, out double ra, out double dec, out double dist)
        {
            double L = Rad * (218.316 + 13.176396 * d);
            double M = Rad * (134.963 + 13.064993 * d);
            double F = Rad * (93.272 + 13.229350 * d);

            double l = L + Rad * 6.289 * Math.Sin(M);
            double b = Rad * 5.128 * Math.Sin(F);
            dist = 385001.0 - 20905.0 * Math.Cos(M);
            ra = RightAscension(l, b);
            dec = Declination(l, b);
        }

        public static CelestialPosition GetSunPosition(DateTime date, double lat, double lon)
        {
            double lw = Rad * -lon;
            double phi = Rad * lat;
            double d = ToDays(date);
            SunCoords(d, out double ra, out double dec);
            double H = SiderealTime(d, lw) - ra;
            double alt = Altitude(H, phi, dec);
            double az = Azimuth(H, phi, dec);

            return new CelestialPosition
            {
                AzimuthRad = az,
                AltitudeRad = alt,
                AzimuthDeg = ((az * Deg) + 180.0 + 360.0) % 360.0,
                AltitudeDeg = alt * Deg
            };
        }

        public static CelestialPosition GetMoonPosition(DateTime date, double lat, double lon)
        {
            double lw = Rad * -lon;
            double phi = Rad * lat;
            double d = ToDays(date);
            MoonCoords(d, out double ra, out double dec, out _);
            double H = SiderealTime(d, lw) - ra;
            double h = Altitude(H, phi, dec);
            h += AstroRefraction(h);
            double az = Azimuth(H, phi, dec);

            return new CelestialPosition
            {
                AzimuthRad = az,
                AltitudeRad = h,
                AzimuthDeg = ((az * Deg) + 180.0 + 360.0) % 360.0,
                AltitudeDeg = h * Deg
            };
        }

        public static MoonIlluminationInfo GetMoonIllumination(DateTime date)
        {
            double d = ToDays(date);
            SunCoords(d, out double sRa, out double sDec);
            MoonCoords(d, out double mRa, out double mDec, out double mDist);
            const double sDist = 149598000.0;

            double cosPhi = Math.Sin(sDec) * Math.Sin(mDec) +
                            Math.Cos(sDec) * Math.Cos(mDec) * Math.Cos(sRa - mRa);
            cosPhi = Math.Max(-1.0, Math.Min(1.0, cosPhi));
            double phi = Math.Acos(cosPhi);
            double inc = Math.Atan2(sDist * Math.Sin(phi), mDist - sDist * Math.Cos(phi));
            double angle = Math.Atan2(
                Math.Cos(sDec) * Math.Sin(sRa - mRa),
                Math.Sin(sDec) * Math.Cos(mDec) -
                Math.Cos(sDec) * Math.Sin(mDec) * Math.Cos(sRa - mRa));

            double fraction = (1.0 + Math.Cos(inc)) / 2.0;
            double phase = 0.5 + 0.5 * inc * (angle < 0 ? -1.0 : 1.0) / PI;

            return new MoonIlluminationInfo
            {
                Fraction = fraction,
                Phase = phase,
                Angle = angle
            };
        }

        public static string GetMoonPhaseName(double phase, double fraction, string lang)
        {
            bool isEn = lang == "en";
            if (fraction < 0.03) return isEn ? "New Moon (No Moon)" : "محاق (لا يوجد قمر)";
            if (fraction < 0.45)
            {
                return phase < 0.5
                    ? (isEn ? "Crescent" : "هلال")
                    : (isEn ? "Late Crescent" : "هلال آخر الشهر");
            }
            if (fraction <= 0.55) return isEn ? "Half Moon" : "نصف قمر";
            if (fraction < 0.95) return isEn ? "Nearly Full Moon" : "قمر شبه مكتمل";
            return isEn ? "Full Moon" : "بدر مكتمل";
        }

        public static string FormatMoonPhaseLabel(double phase, double fraction, string lang)
        {
            string name = GetMoonPhaseName(phase, fraction, lang);
            if (fraction < 0.03) return name;
            int pct = (int)Math.Round(fraction * 100.0);
            return string.Format("{0} • {1}%", name, pct);
        }
    }
}
