namespace SkyPrayerWallpaper.Models;

public sealed class DailyPrayerSchedule
{
    public string GregorianDate { get; set; } = string.Empty; // "yyyy-MM-dd"
    public string Fajr { get; set; } = string.Empty;          // "HH:mm"
    public string Sunrise { get; set; } = string.Empty;
    public string Dhuhr { get; set; } = string.Empty;
    public string Asr { get; set; } = string.Empty;
    public string Maghrib { get; set; } = string.Empty;
    public string Isha { get; set; } = string.Empty;

    public string HijriDay { get; set; } = string.Empty;
    public string HijriMonthAr { get; set; } = string.Empty;
    public string HijriMonthEn { get; set; } = string.Empty;
    public string HijriYear { get; set; } = string.Empty;
    public string HijriWeekdayAr { get; set; } = string.Empty;
    public string HijriWeekdayEn { get; set; } = string.Empty;

    public string GetTimeByKey(string key) => key switch
    {
        "Fajr" => Fajr,
        "Sunrise" => Sunrise,
        "Dhuhr" => Dhuhr,
        "Asr" => Asr,
        "Maghrib" => Maghrib,
        "Isha" => Isha,
        _ => string.Empty
    };
}

public sealed class MonthlyPrayerCalendar
{
    public int Year { get; set; }
    public int Month { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public int Method { get; set; } = 5;
    public DateTime FetchedAtUtc { get; set; } = DateTime.UtcNow;
    public List<DailyPrayerSchedule> Days { get; set; } = new();
}

public sealed record HijriDateResult(
    string Day,
    string MonthAr,
    string MonthEn,
    string Year,
    string WeekdayAr,
    string WeekdayEn);

public sealed record IqamaWindowState(
    string PrayerKey,
    string PrayerNameAr,
    string PrayerNameEn,
    DateTime AdhanTime,
    DateTime IqamaTime,
    TimeSpan Remaining,
    bool IsIqamaNow,
    double Progress);

public sealed class PrayerStatus
{
    public DailyPrayerSchedule? Today { get; set; }
    public string NextPrayerKey { get; set; } = "Fajr";
    public string NextPrayerNameAr { get; set; } = "الفجر";
    public string NextPrayerNameEn { get; set; } = "Fajr";
    public DateTime? NextPrayerTime { get; set; }
    public DateTime? PreviousPrayerTime { get; set; }
    public TimeSpan Remaining { get; set; } = TimeSpan.Zero;
}

public static class PrayerStatusCalculator
{
    public static readonly (string Key, string NameAr, string NameEn)[] OrderedItems =
    [
        ("Fajr", "الفجر", "Fajr"),
        ("Sunrise", "الشروق", "Sunrise"),
        ("Dhuhr", "الظهر", "Dhuhr"),
        ("Asr", "العصر", "Asr"),
        ("Maghrib", "المغرب", "Maghrib"),
        ("Isha", "العشاء", "Isha")
    ];

    public static string GetArabicName(string key) => key switch
    {
        "Fajr" => "الفجر",
        "Sunrise" => "الشروق",
        "Dhuhr" => "الظهر",
        "Asr" => "العصر",
        "Maghrib" => "المغرب",
        "Isha" => "العشاء",
        _ => key
    };

    public static DailyPrayerSchedule? FindDay(DateTime date, IEnumerable<MonthlyPrayerCalendar> calendars)
    {
        var iso = date.ToString("yyyy-MM-dd");
        foreach (var cal in calendars)
        {
            var found = cal.Days.FirstOrDefault(d => d.GregorianDate == iso);
            if (found is not null) return found;
        }
        return null;
    }

    public static HijriDateResult? GetAdjustedHijri(DateTime date, int dayOffset, IEnumerable<MonthlyPrayerCalendar> calendars)
    {
        var offset = Math.Clamp(dayOffset, -2, 2);
        var today = FindDay(date.Date, calendars);
        var shifted = offset == 0 ? today : FindDay(date.Date.AddDays(offset), calendars);

        if (shifted is not null && !string.IsNullOrEmpty(shifted.HijriDay))
        {
            var weekdayAr = today?.HijriWeekdayAr ?? shifted.HijriWeekdayAr;
            var weekdayEn = today?.HijriWeekdayEn ?? shifted.HijriWeekdayEn;
            return new HijriDateResult(
                shifted.HijriDay,
                shifted.HijriMonthAr,
                shifted.HijriMonthEn,
                shifted.HijriYear,
                weekdayAr,
                weekdayEn);
        }

        if (today is null || string.IsNullOrEmpty(today.HijriDay))
            return null;

        if (int.TryParse(today.HijriDay, out var dayNum))
        {
            var adjusted = Math.Clamp(dayNum + offset, 1, 30);
            return new HijriDateResult(
                adjusted.ToString(),
                today.HijriMonthAr,
                today.HijriMonthEn,
                today.HijriYear,
                today.HijriWeekdayAr,
                today.HijriWeekdayEn);
        }

        return new HijriDateResult(
            today.HijriDay,
            today.HijriMonthAr,
            today.HijriMonthEn,
            today.HijriYear,
            today.HijriWeekdayAr,
            today.HijriWeekdayEn);
    }

    public static bool TryParseTimeOnDate(DateTime date, string hhmm, out DateTime result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(hhmm)) return false;
        var clean = hhmm.Split(' ')[0].Trim();
        var parts = clean.Split(':');
        if (parts.Length < 2) return false;
        if (int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var m) && h is >= 0 and <= 23 && m is >= 0 and <= 59)
        {
            result = new DateTime(date.Year, date.Month, date.Day, h, m, 0, DateTimeKind.Local);
            return true;
        }
        return false;
    }

    public static PrayerStatus GetStatus(DateTime localNow, List<MonthlyPrayerCalendar> calendars)
    {
        var status = new PrayerStatus();
        var today = FindDay(localNow.Date, calendars);
        status.Today = today;
        if (today is null) return status;

        var entries = new List<(string Key, string Ar, string En, DateTime Time)>();
        foreach (var (key, ar, en) in OrderedItems)
        {
            if (TryParseTimeOnDate(localNow.Date, today.GetTimeByKey(key), out var dt))
            {
                entries.Add((key, ar, en, dt));
            }
        }

        if (entries.Count == 0) return status;

        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Time > localNow)
            {
                status.NextPrayerKey = entries[i].Key;
                status.NextPrayerNameAr = entries[i].Ar;
                status.NextPrayerNameEn = entries[i].En;
                status.NextPrayerTime = entries[i].Time;
                status.Remaining = entries[i].Time - localNow;

                if (i > 0)
                {
                    status.PreviousPrayerTime = entries[i - 1].Time;
                }
                else
                {
                    var yesterday = FindDay(localNow.Date.AddDays(-1), calendars);
                    if (yesterday is not null && TryParseTimeOnDate(localNow.Date.AddDays(-1), yesterday.Isha, out var yIsha))
                    {
                        status.PreviousPrayerTime = yIsha;
                    }
                    else
                    {
                        status.PreviousPrayerTime = entries[i].Time.AddHours(-6);
                    }
                }
                return status;
            }
        }

        // After Isha -> roll over to tomorrow's Fajr.
        var tomorrowDate = localNow.Date.AddDays(1);
        var tomorrow = FindDay(tomorrowDate, calendars) ?? today;
        if (TryParseTimeOnDate(tomorrowDate, tomorrow.Fajr, out var nextFajr))
        {
            status.NextPrayerKey = "Fajr";
            status.NextPrayerNameAr = "الفجر";
            status.NextPrayerNameEn = "Fajr";
            status.NextPrayerTime = nextFajr;
            status.PreviousPrayerTime = entries[^1].Time;
            status.Remaining = nextFajr - localNow;
        }

        return status;
    }

    public static IqamaWindowState? GetActiveIqamaWindow(
        DateTime localNow,
        DailyPrayerSchedule? today,
        AppSettings settings)
    {
        if (!settings.EnableIqamaCountdown || today is null) return null;

        foreach (var (key, ar, en) in OrderedItems)
        {
            if (key == "Sunrise") continue;
            var iqamaMinutes = settings.GetIqamaMinutes(key);
            if (iqamaMinutes <= 0) continue;

            if (!TryParseTimeOnDate(localNow.Date, today.GetTimeByKey(key), out var adhanTime))
                continue;

            var iqamaTime = adhanTime.AddMinutes(iqamaMinutes);
            var bannerEnd = iqamaTime.AddSeconds(60);

            if (localNow >= adhanTime && localNow < iqamaTime)
            {
                var total = Math.Max(1.0, (iqamaTime - adhanTime).TotalSeconds);
                var elapsed = Math.Clamp((localNow - adhanTime).TotalSeconds, 0.0, total);
                return new IqamaWindowState(
                    key, ar, en, adhanTime, iqamaTime,
                    iqamaTime - localNow,
                    IsIqamaNow: false,
                    Progress: elapsed / total);
            }

            if (localNow >= iqamaTime && localNow < bannerEnd)
            {
                return new IqamaWindowState(
                    key, ar, en, adhanTime, iqamaTime,
                    TimeSpan.Zero,
                    IsIqamaNow: true,
                    Progress: 1.0);
            }
        }

        return null;
    }
}
