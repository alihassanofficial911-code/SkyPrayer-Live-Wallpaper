using System.Text.Encodings.Web;
using System.Text.Json;
using SkyPrayerWallpaper.Services;

namespace SkyPrayerWallpaper.Models;

public sealed class CacheData
{
    public WeatherSnapshot? Weather { get; set; }
    public List<MonthlyPrayerCalendar> PrayerCalendars { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static CacheData Load(string? overridePath = null)
    {
        var path = overridePath ?? AppPaths.CachePath;
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var data = JsonSerializer.Deserialize<CacheData>(json, JsonOptions);
                if (data is not null)
                {
                    data.PrayerCalendars ??= new List<MonthlyPrayerCalendar>();
                    return data;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("CacheData.Load", ex);
        }

        return new CacheData();
    }

    public void Save(string? overridePath = null)
    {
        var path = overridePath ?? AppPaths.CachePath;
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var tmp = path + ".tmp";
            var json = JsonSerializer.Serialize(this, JsonOptions);
            File.WriteAllText(tmp, json, System.Text.Encoding.UTF8);
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Logger.LogError("CacheData.Save", ex);
        }
    }

    public void UpsertCalendar(MonthlyPrayerCalendar calendar)
    {
        PrayerCalendars.RemoveAll(c =>
            c.Year == calendar.Year &&
            c.Month == calendar.Month &&
            c.Method == calendar.Method &&
            Math.Abs(c.Latitude - calendar.Latitude) < 0.01 &&
            Math.Abs(c.Longitude - calendar.Longitude) < 0.01);

        PrayerCalendars.Add(calendar);

        // Keep only the most recent 4 calendars to keep cache compact.
        if (PrayerCalendars.Count > 4)
        {
            PrayerCalendars = PrayerCalendars
                .OrderByDescending(c => c.FetchedAtUtc)
                .Take(4)
                .ToList();
        }
    }

    public MonthlyPrayerCalendar? FindCalendar(int year, int month, double lat, double lon, int method)
    {
        return PrayerCalendars.FirstOrDefault(c =>
            c.Year == year &&
            c.Month == month &&
            c.Method == method &&
            Math.Abs(c.Latitude - lat) < 0.05 &&
            Math.Abs(c.Longitude - lon) < 0.05);
    }
}
