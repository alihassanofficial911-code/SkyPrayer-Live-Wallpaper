using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SkyPrayerUniversal
{
    public enum PreviewScene
    {
        Real = 0,
        Morning = 1,
        GoldenSunset = 2,
        FullMoon = 3,
        CrescentMoon = 4,
        NightNoMoon = 5,
        Cloudy = 6,
        Rain = 7,
        IqamaPreview = 8
    }

    public sealed class AppSettings
    {
        public string CityName { get; set; } = "القاهرة، مصر";
        public double Latitude { get; set; } = 30.0444;
        public double Longitude { get; set; } = 31.2357;
        public bool AutoDetectLocation { get; set; } = true;
        public int PrayerMethod { get; set; } = 5; // Egyptian General Authority of Survey
        public int HijriDayOffset { get; set; } = 0;
        public string Language { get; set; } = "ar";
        public bool StartWithWindows { get; set; } = true;
        public bool NotifyAtPrayer { get; set; } = true;
        public bool NotifyBeforePrayer { get; set; } = true;
        public bool EnableIqamaCountdown { get; set; } = true;
        public bool NotifyAtIqama { get; set; } = true;
        public int IqamaFajrMinutes { get; set; } = 20;
        public int IqamaDhuhrMinutes { get; set; } = 15;
        public int IqamaAsrMinutes { get; set; } = 15;
        public int IqamaMaghribMinutes { get; set; } = 10;
        public int IqamaIshaMinutes { get; set; } = 15;
        public bool RestoreWallpaperOnExit { get; set; } = true;

        public int GetIqamaMinutes(string key)
        {
            switch (key)
            {
                case "Fajr": return Clamp(IqamaFajrMinutes, 0, 45);
                case "Dhuhr": return Clamp(IqamaDhuhrMinutes, 0, 45);
                case "Asr": return Clamp(IqamaAsrMinutes, 0, 45);
                case "Maghrib": return Clamp(IqamaMaghribMinutes, 0, 45);
                case "Isha": return Clamp(IqamaIshaMinutes, 0, 45);
                default: return 0; // Sunrise has no Iqama
            }
        }

        public AppSettings Clone()
        {
            return (AppSettings)MemberwiseClone();
        }

        public void Sanitize()
        {
            if (string.IsNullOrWhiteSpace(CityName)) CityName = "القاهرة، مصر";
            if (double.IsNaN(Latitude) || Latitude < -90 || Latitude > 90) Latitude = 30.0444;
            if (double.IsNaN(Longitude) || Longitude < -180 || Longitude > 180) Longitude = 31.2357;
            HijriDayOffset = Clamp(HijriDayOffset, -2, 2);
            IqamaFajrMinutes = Clamp(IqamaFajrMinutes, 0, 45);
            IqamaDhuhrMinutes = Clamp(IqamaDhuhrMinutes, 0, 45);
            IqamaAsrMinutes = Clamp(IqamaAsrMinutes, 0, 45);
            IqamaMaghribMinutes = Clamp(IqamaMaghribMinutes, 0, 45);
            IqamaIshaMinutes = Clamp(IqamaIshaMinutes, 0, 45);
            if (Language != "en") Language = "ar";
            if (PrayerMethod <= 0) PrayerMethod = 5;
        }

        private static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);
    }

    public sealed class HourlyWeatherPoint
    {
        public string TimeIso { get; set; } = "";
        public double TemperatureC { get; set; }
        public int WeatherCode { get; set; }
        public int PrecipitationProbability { get; set; }
        public bool IsDay { get; set; }
    }

    public sealed class WeatherData
    {
        public double TemperatureC { get; set; } = 22;
        public double ApparentTemperatureC { get; set; } = 22;
        public int HumidityPercent { get; set; } = 45;
        public double WindSpeedKmh { get; set; } = 10;
        public int WeatherCode { get; set; } = 0;
        public int CloudCover { get; set; } = 0;
        public int CloudCoverLow { get; set; } = 0;
        public int CloudCoverMid { get; set; } = 0;
        public int CloudCoverHigh { get; set; } = 0;
        public double VisibilityMeters { get; set; } = 10000;
        public bool IsDay { get; set; } = true;
        public string SunriseIso { get; set; } = "";
        public string SunsetIso { get; set; } = "";
        public string FetchedAtUtcIso { get; set; } = "";
        public List<HourlyWeatherPoint> Hourly { get; set; } = new List<HourlyWeatherPoint>();
    }

    public sealed class PrayerDayData
    {
        public string DateKey { get; set; } = ""; // yyyy-MM-dd
        public string HijriDay { get; set; } = "";
        public string HijriMonthNumber { get; set; } = "";
        public string HijriMonthAr { get; set; } = "";
        public string HijriMonthEn { get; set; } = "";
        public string HijriYear { get; set; } = "";
        public string Fajr { get; set; } = "05:00";
        public string Sunrise { get; set; } = "06:30";
        public string Dhuhr { get; set; } = "12:00";
        public string Asr { get; set; } = "15:15";
        public string Maghrib { get; set; } = "17:45";
        public string Isha { get; set; } = "19:05";

        public string GetTimeString(string key)
        {
            switch (key)
            {
                case "Fajr": return Fajr;
                case "Sunrise": return Sunrise;
                case "Dhuhr": return Dhuhr;
                case "Asr": return Asr;
                case "Maghrib": return Maghrib;
                case "Isha": return Isha;
                default: return "00:00";
            }
        }
    }

    public sealed class PrayerScheduleItem
    {
        public string Key { get; set; } = "";
        public string NameAr { get; set; } = "";
        public string NameEn { get; set; } = "";
        public DateTime Time { get; set; }
        public bool IsNext { get; set; }
        public bool IsIqamaActive { get; set; }
        public bool IsPassed { get; set; }
        public bool IsFard { get; set; }
    }

    public sealed class ScheduleEvaluation
    {
        public List<PrayerScheduleItem> Items { get; set; } = new List<PrayerScheduleItem>();
        public PrayerScheduleItem NextPrayer { get; set; }
        public TimeSpan TimeUntilNext { get; set; }
        public bool IsIqamaMode { get; set; }
        public bool IsIqamaArrivedBanner { get; set; }
        public PrayerScheduleItem ActiveIqamaPrayer { get; set; }
        public TimeSpan TimeUntilIqama { get; set; }
        public double IqamaProgress { get; set; } // 0..1
        public int ActiveIqamaTotalMinutes { get; set; }
    }

    public sealed class AppCacheData
    {
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public int PrayerMethod { get; set; }
        public string WeatherMonthKey { get; set; } = "";
        public WeatherData Weather { get; set; }
        public Dictionary<string, PrayerDayData> PrayerDays { get; set; } = new Dictionary<string, PrayerDayData>();
    }

    public sealed class CitySearchResult
    {
        public string DisplayName { get; set; } = "";
        public double Latitude { get; set; }
        public double Longitude { get; set; }

        public override string ToString() => DisplayName;
    }

    public static class JsonStore
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        }

        public static T Load<T>(string path) where T : class, new()
        {
            try
            {
                if (!File.Exists(path)) return null;
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return null;
                return CreateSerializer().Deserialize<T>(json);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to read JSON " + path + ": " + ex.Message);
                return null;
            }
        }

        public static void Save<T>(string path, T value)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string json = CreateSerializer().Serialize(value);
                string temp = path + ".tmp";
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to save JSON " + path, ex);
            }
        }
    }
}
