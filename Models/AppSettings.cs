using System.Text.Encodings.Web;
using System.Text.Json;
using SkyPrayerWallpaper.Services;

namespace SkyPrayerWallpaper.Models;

public sealed class AppSettings
{
    public const double DefaultLatitude = 30.0444;
    public const double DefaultLongitude = 31.2357;
    public const string DefaultCityName = "القاهرة، مصر";

    public bool AutoDetectLocation { get; set; } = true;
    public int HijriDayOffset { get; set; } = 0; // -2 .. +2
    public string LastCountryCode { get; set; } = "EG";
    public double Latitude { get; set; } = DefaultLatitude;
    public double Longitude { get; set; } = DefaultLongitude;
    public string CityName { get; set; } = DefaultCityName;
    public int CalculationMethod { get; set; } = 5; // Egyptian General Authority of Survey
    public string Language { get; set; } = "ar";    // "ar" or "en"
    public double HudOpacity { get; set; } = 0.85;  // 0.40 .. 1.00
    public bool AutoPauseEnabled { get; set; } = true;
    public bool MultiMonitorSpan { get; set; } = false;
    public bool NotifyAtPrayerTime { get; set; } = true;
    public int NotifyBeforeMinutes { get; set; } = 10; // 0 = disabled
    public bool EnableIqamaCountdown { get; set; } = true;
    public bool NotifyAtIqama { get; set; } = true;
    public int IqamaFajrMinutes { get; set; } = 20;
    public int IqamaDhuhrMinutes { get; set; } = 15;
    public int IqamaAsrMinutes { get; set; } = 15;
    public int IqamaMaghribMinutes { get; set; } = 10;
    public int IqamaIshaMinutes { get; set; } = 15;
    public bool StartWithWindows { get; set; } = true;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public AppSettings Clone() => new()
    {
        AutoDetectLocation = AutoDetectLocation,
        HijriDayOffset = HijriDayOffset,
        LastCountryCode = LastCountryCode,
        Latitude = Latitude,
        Longitude = Longitude,
        CityName = CityName,
        CalculationMethod = CalculationMethod,
        Language = Language,
        HudOpacity = HudOpacity,
        AutoPauseEnabled = AutoPauseEnabled,
        MultiMonitorSpan = MultiMonitorSpan,
        NotifyAtPrayerTime = NotifyAtPrayerTime,
        NotifyBeforeMinutes = NotifyBeforeMinutes,
        EnableIqamaCountdown = EnableIqamaCountdown,
        NotifyAtIqama = NotifyAtIqama,
        IqamaFajrMinutes = IqamaFajrMinutes,
        IqamaDhuhrMinutes = IqamaDhuhrMinutes,
        IqamaAsrMinutes = IqamaAsrMinutes,
        IqamaMaghribMinutes = IqamaMaghribMinutes,
        IqamaIshaMinutes = IqamaIshaMinutes,
        StartWithWindows = StartWithWindows
    };

    public void Normalize()
    {
        HijriDayOffset = Math.Clamp(HijriDayOffset, -2, 2);
        Latitude = Math.Clamp(Latitude, -90.0, 90.0);
        Longitude = Math.Clamp(Longitude, -180.0, 180.0);
        if (string.IsNullOrWhiteSpace(CityName)) CityName = DefaultCityName;
        if (string.IsNullOrWhiteSpace(LastCountryCode)) LastCountryCode = "EG";
        if (Language is not ("ar" or "en")) Language = "ar";
        HudOpacity = Math.Clamp(HudOpacity, 0.40, 1.00);
        if (NotifyBeforeMinutes < 0) NotifyBeforeMinutes = 0;
        if (NotifyBeforeMinutes > 60) NotifyBeforeMinutes = 60;
        IqamaFajrMinutes = Math.Clamp(IqamaFajrMinutes, 0, 45);
        IqamaDhuhrMinutes = Math.Clamp(IqamaDhuhrMinutes, 0, 45);
        IqamaAsrMinutes = Math.Clamp(IqamaAsrMinutes, 0, 45);
        IqamaMaghribMinutes = Math.Clamp(IqamaMaghribMinutes, 0, 45);
        IqamaIshaMinutes = Math.Clamp(IqamaIshaMinutes, 0, 45);
    }

    public int GetIqamaMinutes(string prayerKey) => prayerKey switch
    {
        "Fajr" => Math.Clamp(IqamaFajrMinutes, 0, 45),
        "Dhuhr" => Math.Clamp(IqamaDhuhrMinutes, 0, 45),
        "Asr" => Math.Clamp(IqamaAsrMinutes, 0, 45),
        "Maghrib" => Math.Clamp(IqamaMaghribMinutes, 0, 45),
        "Isha" => Math.Clamp(IqamaIshaMinutes, 0, 45),
        _ => 0 // Sunrise and unknown keys have NO Iqama
    };

    public static AppSettings Load()
    {
        try
        {
            var path = AppPaths.SettingsPath;
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("AppSettings.Load", ex);
        }

        return new AppSettings();
    }

    public void Save()
    {
        Normalize();
        try
        {
            var path = AppPaths.SettingsPath;
            var tmp = path + ".tmp";
            var json = JsonSerializer.Serialize(this, JsonOptions);
            File.WriteAllText(tmp, json, System.Text.Encoding.UTF8);
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Logger.LogError("AppSettings.Save", ex);
        }
    }
}
