namespace SkyPrayerWallpaper.Models;

public sealed class CurrentWeather
{
    public string Time { get; set; } = string.Empty;
    public double Temperature { get; set; }
    public double ApparentTemperature { get; set; }
    public int Humidity { get; set; }
    public double WindSpeed { get; set; }
    public int WeatherCode { get; set; }
    public int CloudCover { get; set; }
    public int CloudCoverLow { get; set; }
    public int CloudCoverMid { get; set; }
    public int CloudCoverHigh { get; set; }
    public double Visibility { get; set; } = 24000;
    public double Precipitation { get; set; }
    public double Rain { get; set; }
    public int IsDay { get; set; } = 1;
}

public sealed class HourlyForecastPoint
{
    public string Time { get; set; } = string.Empty; // ISO local e.g. "2026-12-19T18:00"
    public double Temperature { get; set; }
    public int WeatherCode { get; set; }
    public int PrecipitationProbability { get; set; }
    public int CloudCover { get; set; }
    public int CloudCoverLow { get; set; }
    public int CloudCoverMid { get; set; }
    public int CloudCoverHigh { get; set; }
    public double Visibility { get; set; } = 24000;
    public int IsDay { get; set; } = 1;
}

public sealed class DailySunTimes
{
    public string Date { get; set; } = string.Empty;    // "2026-12-19"
    public string Sunrise { get; set; } = string.Empty; // "2026-12-19T06:44"
    public string Sunset { get; set; } = string.Empty;  // "2026-12-19T16:59"
}

public sealed class WeatherSnapshot
{
    public DateTime FetchedAtUtc { get; set; } = DateTime.UtcNow;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Timezone { get; set; } = string.Empty;
    public CurrentWeather Current { get; set; } = new();
    public List<HourlyForecastPoint> Hourly { get; set; } = new();
    public List<DailySunTimes> Daily { get; set; } = new();

    /// <summary>
    /// If cached data is older than 25 minutes or offline, resolve the closest hourly
    /// forecast entry to keep temperature, weather code, cloud layers, visibility, and day/night accurate offline.
    /// </summary>
    public CurrentWeather ResolveEffectiveCurrent(DateTime localNow)
    {
        var ageMinutes = (DateTime.UtcNow - FetchedAtUtc).TotalMinutes;
        if (ageMinutes <= 25 && !string.IsNullOrEmpty(Current.Time))
        {
            return Current;
        }

        HourlyForecastPoint? best = null;
        double bestDiff = double.MaxValue;
        foreach (var h in Hourly)
        {
            if (DateTime.TryParse(h.Time, out var dt))
            {
                var diff = Math.Abs((dt - localNow).TotalMinutes);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = h;
                }
            }
        }

        if (best is not null && bestDiff <= 180)
        {
            return new CurrentWeather
            {
                Time = best.Time,
                Temperature = best.Temperature,
                ApparentTemperature = best.Temperature + (Current.ApparentTemperature - Current.Temperature),
                Humidity = Current.Humidity,
                WindSpeed = Current.WindSpeed,
                WeatherCode = best.WeatherCode,
                CloudCover = best.CloudCover > 0 || best.CloudCoverLow > 0 || best.CloudCoverMid > 0 || best.CloudCoverHigh > 0
                    ? best.CloudCover
                    : Current.CloudCover,
                CloudCoverLow = best.CloudCoverLow,
                CloudCoverMid = best.CloudCoverMid,
                CloudCoverHigh = best.CloudCoverHigh,
                Visibility = best.Visibility > 0 ? best.Visibility : Current.Visibility,
                Precipitation = Current.Precipitation,
                Rain = Current.Rain,
                IsDay = best.IsDay
            };
        }

        return Current;
    }
}
