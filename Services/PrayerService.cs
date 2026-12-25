using System.Globalization;
using System.Text.Json;
using SkyPrayerWallpaper.Models;

namespace SkyPrayerWallpaper.Services;

public sealed record PrayerMethodOption(int Id, string NameAr, string NameEn);

public sealed class PrayerService
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly int[] RetryBackoffMs = [3000, 8000];

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SkyPrayerLiveWallpaper/1.0");
        return client;
    }

    public static IReadOnlyList<PrayerMethodOption> GetSupportedMethods() =>
    [
        new(5, "5 - الهيئة المصرية العامة للمساحة", "5 - Egyptian General Authority of Survey"),
        new(4, "4 - أم القرى (مكة المكرمة)", "4 - Umm Al-Qura University, Makkah"),
        new(3, "3 - رابطة العالم الإسلامي", "3 - Muslim World League"),
        new(2, "2 - الجمعية الإسلامية لأمريكا الشمالية (ISNA)", "2 - ISNA (North America)"),
        new(1, "1 - جامعة العلوم الإسلامية بكراتشي", "1 - University of Islamic Sciences, Karachi"),
        new(8, "8 - منطقة الخليج", "8 - Gulf Region"),
        new(9, "9 - الكويت", "9 - Kuwait"),
        new(10, "10 - قطر", "10 - Qatar"),
        new(13, "13 - رئاسة الشؤون الدينية التركية (ديانت)", "13 - Diyanet İşleri Başkanlığı")
    ];

    public async Task<MonthlyPrayerCalendar?> FetchMonthAsync(
        int year, int month, double latitude, double longitude, int method = 5, CancellationToken ct = default)
    {
        var latStr = latitude.ToString("F4", CultureInfo.InvariantCulture);
        var lonStr = longitude.ToString("F4", CultureInfo.InvariantCulture);
        var url = $"https://api.aladhan.com/v1/calendar/{year}/{month}?latitude={latStr}&longitude={lonStr}&method={method}";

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
                        Logger.Log($"PrayerService HTTP {code} (attempt {attempt}/{maxAttempts}); retrying in {delay / 1000}s...");
                        await Task.Delay(delay, ct);
                        continue;
                    }
                    resp.EnsureSuccessStatusCode();
                }

                await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                var root = doc.RootElement;

                if (!root.TryGetProperty("data", out var dataArr) || dataArr.ValueKind != JsonValueKind.Array)
                {
                    Logger.Log($"PrayerService: Unexpected JSON shape for {year}-{month}");
                    return null;
                }

                var cal = new MonthlyPrayerCalendar
                {
                    Year = year,
                    Month = month,
                    Latitude = latitude,
                    Longitude = longitude,
                    Method = method,
                    FetchedAtUtc = DateTime.UtcNow
                };

                foreach (var dayEl in dataArr.EnumerateArray())
                {
                    var schedule = new DailyPrayerSchedule();

                    if (dayEl.TryGetProperty("timings", out var timings))
                    {
                        schedule.Fajr = CleanTime(timings, "Fajr");
                        schedule.Sunrise = CleanTime(timings, "Sunrise");
                        schedule.Dhuhr = CleanTime(timings, "Dhuhr");
                        schedule.Asr = CleanTime(timings, "Asr");
                        schedule.Maghrib = CleanTime(timings, "Maghrib");
                        schedule.Isha = CleanTime(timings, "Isha");
                    }

                    if (dayEl.TryGetProperty("date", out var dateObj))
                    {
                        if (dateObj.TryGetProperty("gregorian", out var greg) &&
                            greg.TryGetProperty("date", out var gDateEl) &&
                            gDateEl.ValueKind == JsonValueKind.String)
                        {
                            // Aladhan returns "DD-MM-YYYY" -> normalize to "yyyy-MM-dd"
                            var raw = gDateEl.GetString() ?? "";
                            if (DateTime.TryParseExact(raw, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                            {
                                schedule.GregorianDate = parsed.ToString("yyyy-MM-dd");
                            }
                        }

                        if (dateObj.TryGetProperty("hijri", out var hijri))
                        {
                            schedule.HijriDay = GetString(hijri, "day");
                            schedule.HijriYear = GetString(hijri, "year");

                            if (hijri.TryGetProperty("month", out var hMonth))
                            {
                                schedule.HijriMonthAr = GetString(hMonth, "ar");
                                schedule.HijriMonthEn = GetString(hMonth, "en");
                            }

                            if (hijri.TryGetProperty("weekday", out var hWeek))
                            {
                                schedule.HijriWeekdayAr = GetString(hWeek, "ar");
                                schedule.HijriWeekdayEn = GetString(hWeek, "en");
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(schedule.GregorianDate))
                    {
                        cal.Days.Add(schedule);
                    }
                }

                return cal.Days.Count > 0 ? cal : null;
            }
            catch (Exception ex) when ((ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested)) && attempt < maxAttempts)
            {
                var delay = RetryBackoffMs[Math.Min(attempt - 1, RetryBackoffMs.Length - 1)];
                Logger.Log($"PrayerService transient failure ({ex.GetType().Name}, attempt {attempt}/{maxAttempts}); retrying in {delay / 1000}s...");
                await Task.Delay(delay, ct);
            }
            catch (Exception ex)
            {
                Logger.LogError($"PrayerService.FetchMonthAsync({year}-{month})", ex);
                return null;
            }
        }
        return null;
    }

    private static string CleanTime(JsonElement timings, string key)
    {
        var raw = GetString(timings, key);
        if (string.IsNullOrWhiteSpace(raw)) return "";
        // Strip timezone suffix such as "05:14 (EET)"
        var idx = raw.IndexOf(' ');
        return (idx > 0 ? raw[..idx] : raw).Trim();
    }

    private static string GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() ?? "" : "";
}
