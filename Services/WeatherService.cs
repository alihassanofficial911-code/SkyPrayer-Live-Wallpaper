using System.Globalization;
using System.Text.Json;
using SkyPrayerWallpaper.Models;

namespace SkyPrayerWallpaper.Services;

public sealed class WeatherService
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly int[] RetryBackoffMs = [3000, 8000];

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SkyPrayerLiveWallpaper/2.0");
        return client;
    }

    public async Task<WeatherSnapshot?> FetchAsync(double latitude, double longitude, CancellationToken ct = default)
    {
        var latStr = latitude.ToString("F4", CultureInfo.InvariantCulture);
        var lonStr = longitude.ToString("F4", CultureInfo.InvariantCulture);
        var url = $"https://api.open-meteo.com/v1/forecast?latitude={latStr}&longitude={lonStr}" +
                  "&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,cloud_cover,cloud_cover_low,cloud_cover_mid,cloud_cover_high,visibility,precipitation,rain,is_day" +
                  "&hourly=temperature_2m,weather_code,precipitation_probability,cloud_cover,cloud_cover_low,cloud_cover_mid,cloud_cover_high,visibility,is_day" +
                  "&daily=sunrise,sunset&timezone=auto&forecast_days=2";

        const int maxAttempts = 3;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                using var resp = await Http.GetAsync(url, ct);
                if (!resp.IsSuccessStatusCode)
                {
                    var code = (int)resp.StatusCode;
                    var isTransientStatus = code == 429 || code >= 500;
                    if (isTransientStatus && attempt < maxAttempts)
                    {
                        var delay = RetryBackoffMs[Math.Min(attempt - 1, RetryBackoffMs.Length - 1)];
                        Logger.Log($"WeatherService HTTP {code} (attempt {attempt}/{maxAttempts}); retrying in {delay / 1000}s...");
                        await Task.Delay(delay, ct);
                        continue;
                    }
                    resp.EnsureSuccessStatusCode();
                }

                await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                var root = doc.RootElement;

                var snap = new WeatherSnapshot
                {
                    FetchedAtUtc = DateTime.UtcNow,
                    Latitude = latitude,
                    Longitude = longitude,
                    Timezone = root.TryGetProperty("timezone", out var tzEl) ? tzEl.GetString() ?? "" : ""
                };

                if (root.TryGetProperty("current", out var cur))
                {
                    snap.Current = new CurrentWeather
                    {
                        Time = GetString(cur, "time"),
                        Temperature = GetDouble(cur, "temperature_2m"),
                        ApparentTemperature = GetDouble(cur, "apparent_temperature"),
                        Humidity = GetInt(cur, "relative_humidity_2m"),
                        WindSpeed = GetDouble(cur, "wind_speed_10m"),
                        WeatherCode = GetInt(cur, "weather_code"),
                        CloudCover = GetInt(cur, "cloud_cover"),
                        CloudCoverLow = GetInt(cur, "cloud_cover_low"),
                        CloudCoverMid = GetInt(cur, "cloud_cover_mid"),
                        CloudCoverHigh = GetInt(cur, "cloud_cover_high"),
                        Visibility = GetDouble(cur, "visibility", 24000),
                        Precipitation = GetDouble(cur, "precipitation"),
                        Rain = GetDouble(cur, "rain"),
                        IsDay = GetInt(cur, "is_day", 1)
                    };
                }

                if (root.TryGetProperty("hourly", out var hourly))
                {
                    var times = GetStringArray(hourly, "time");
                    var temps = GetDoubleArray(hourly, "temperature_2m");
                    var codes = GetIntArray(hourly, "weather_code");
                    var pops = GetIntArray(hourly, "precipitation_probability");
                    var cc = GetIntArray(hourly, "cloud_cover");
                    var ccLow = GetIntArray(hourly, "cloud_cover_low");
                    var ccMid = GetIntArray(hourly, "cloud_cover_mid");
                    var ccHigh = GetIntArray(hourly, "cloud_cover_high");
                    var vis = GetDoubleArray(hourly, "visibility");
                    var isDays = GetIntArray(hourly, "is_day");

                    var count = times.Count;
                    for (var i = 0; i < count; i++)
                    {
                        snap.Hourly.Add(new HourlyForecastPoint
                        {
                            Time = times[i],
                            Temperature = i < temps.Count ? temps[i] : 0,
                            WeatherCode = i < codes.Count ? codes[i] : 0,
                            PrecipitationProbability = i < pops.Count ? pops[i] : 0,
                            CloudCover = i < cc.Count ? cc[i] : 0,
                            CloudCoverLow = i < ccLow.Count ? ccLow[i] : 0,
                            CloudCoverMid = i < ccMid.Count ? ccMid[i] : 0,
                            CloudCoverHigh = i < ccHigh.Count ? ccHigh[i] : 0,
                            Visibility = i < vis.Count ? vis[i] : 24000,
                            IsDay = i < isDays.Count ? isDays[i] : 1
                        });
                    }
                }

                if (root.TryGetProperty("daily", out var daily))
                {
                    var dates = GetStringArray(daily, "time");
                    var sunrises = GetStringArray(daily, "sunrise");
                    var sunsets = GetStringArray(daily, "sunset");

                    for (var i = 0; i < dates.Count; i++)
                    {
                        snap.Daily.Add(new DailySunTimes
                        {
                            Date = dates[i],
                            Sunrise = i < sunrises.Count ? sunrises[i] : "",
                            Sunset = i < sunsets.Count ? sunsets[i] : ""
                        });
                    }
                }

                return snap;
            }
            catch (Exception ex) when ((ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested)) && attempt < maxAttempts)
            {
                var delay = RetryBackoffMs[Math.Min(attempt - 1, RetryBackoffMs.Length - 1)];
                Logger.Log($"WeatherService transient failure ({ex.GetType().Name}, attempt {attempt}/{maxAttempts}); retrying in {delay / 1000}s...");
                await Task.Delay(delay, ct);
            }
            catch (Exception ex)
            {
                Logger.LogError("WeatherService.FetchAsync", ex);
                return null;
            }
        }
        return null;
    }

    private static string GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() ?? "" : "";

    private static double GetDouble(JsonElement obj, string prop, double fallback = 0.0) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number ? el.GetDouble() : fallback;

    private static int GetInt(JsonElement obj, string prop, int fallback = 0) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number ? el.GetInt32() : fallback;

    private static List<string> GetStringArray(JsonElement obj, string prop)
    {
        var list = new List<string>();
        if (obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
                list.Add(item.ValueKind == JsonValueKind.String ? item.GetString() ?? "" : "");
        }
        return list;
    }

    private static List<double> GetDoubleArray(JsonElement obj, string prop)
    {
        var list = new List<double>();
        if (obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
                list.Add(item.ValueKind == JsonValueKind.Number ? item.GetDouble() : 0.0);
        }
        return list;
    }

    private static List<int> GetIntArray(JsonElement obj, string prop)
    {
        var list = new List<int>();
        if (obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
                list.Add(item.ValueKind == JsonValueKind.Number ? item.GetInt32() : 0);
        }
        return list;
    }
}
