using System;
using System.Collections.Generic;
using System.Device.Location;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SkyPrayerUniversal
{
    public static class DataServices
    {
        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SkyPrayerUniversal/1.1.0");
            return client;
        }

        public static async Task<string> GetStringWithRetryAsync(string url, int maxAttempts = 3)
        {
            Exception last = null;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    using (var resp = await Http.GetAsync(url).ConfigureAwait(false))
                    {
                        resp.EnsureSuccessStatusCode();
                        return await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    last = ex;
                    if (attempt < maxAttempts)
                    {
                        await Task.Delay(attempt * 1000).ConfigureAwait(false);
                    }
                }
            }
            throw last ?? new HttpRequestException("Request failed: " + url);
        }

        public static async Task<WeatherData> FetchWeatherAsync(double lat, double lon)
        {
            string latS = lat.ToString("0.0000", CultureInfo.InvariantCulture);
            string lonS = lon.ToString("0.0000", CultureInfo.InvariantCulture);
            string url =
                "https://api.open-meteo.com/v1/forecast" +
                "?latitude=" + latS +
                "&longitude=" + lonS +
                "&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,cloud_cover,cloud_cover_low,cloud_cover_mid,cloud_cover_high,visibility,is_day" +
                "&hourly=temperature_2m,weather_code,precipitation_probability,is_day" +
                "&daily=sunrise,sunset" +
                "&timezone=auto&forecast_days=2";

            string json = await GetStringWithRetryAsync(url).ConfigureAwait(false);
            var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            if (root == null) return null;

            var current = GetDict(root, "current");
            var weather = new WeatherData
            {
                TemperatureC = GetDouble(current, "temperature_2m", 22),
                ApparentTemperatureC = GetDouble(current, "apparent_temperature", 22),
                HumidityPercent = GetInt(current, "relative_humidity_2m", 45),
                WindSpeedKmh = GetDouble(current, "wind_speed_10m", 10),
                WeatherCode = GetInt(current, "weather_code", 0),
                CloudCover = GetInt(current, "cloud_cover", 0),
                CloudCoverLow = GetInt(current, "cloud_cover_low", 0),
                CloudCoverMid = GetInt(current, "cloud_cover_mid", 0),
                CloudCoverHigh = GetInt(current, "cloud_cover_high", 0),
                VisibilityMeters = GetDouble(current, "visibility", 10000),
                IsDay = GetInt(current, "is_day", 1) == 1,
                FetchedAtUtcIso = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
            };

            var daily = GetDict(root, "daily");
            var sunrises = GetList(daily, "sunrise");
            var sunsets = GetList(daily, "sunset");
            if (sunrises != null && sunrises.Count > 0) weather.SunriseIso = Convert.ToString(sunrises[0], CultureInfo.InvariantCulture);
            if (sunsets != null && sunsets.Count > 0) weather.SunsetIso = Convert.ToString(sunsets[0], CultureInfo.InvariantCulture);

            var hourly = GetDict(root, "hourly");
            var times = GetList(hourly, "time");
            var temps = GetList(hourly, "temperature_2m");
            var codes = GetList(hourly, "weather_code");
            var pops = GetList(hourly, "precipitation_probability");
            var isDays = GetList(hourly, "is_day");

            if (times != null && temps != null)
            {
                int count = Math.Min(times.Count, temps.Count);
                for (int i = 0; i < count; i++)
                {
                    weather.Hourly.Add(new HourlyWeatherPoint
                    {
                        TimeIso = Convert.ToString(times[i], CultureInfo.InvariantCulture),
                        TemperatureC = ToDouble(temps[i], 22),
                        WeatherCode = codes != null && i < codes.Count ? ToInt(codes[i], 0) : 0,
                        PrecipitationProbability = pops != null && i < pops.Count ? ToInt(pops[i], 0) : 0,
                        IsDay = isDays == null || i >= isDays.Count || ToInt(isDays[i], 1) == 1
                    });
                }
            }

            return weather;
        }

        public static async Task<Dictionary<string, PrayerDayData>> FetchPrayerMonthAsync(double lat, double lon, int method, int year, int month)
        {
            string latS = lat.ToString("0.0000", CultureInfo.InvariantCulture);
            string lonS = lon.ToString("0.0000", CultureInfo.InvariantCulture);
            string url = string.Format(
                CultureInfo.InvariantCulture,
                "https://api.aladhan.com/v1/calendar/{0}/{1}?latitude={2}&longitude={3}&method={4}",
                year, month, latS, lonS, method);

            string json = await GetStringWithRetryAsync(url).ConfigureAwait(false);
            var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            var dataList = GetList(root, "data");
            var result = new Dictionary<string, PrayerDayData>();
            if (dataList == null) return result;

            foreach (var entryObj in dataList)
            {
                var entry = entryObj as Dictionary<string, object>;
                if (entry == null) continue;
                var timings = GetDict(entry, "timings");
                var dateObj = GetDict(entry, "date");
                var greg = GetDict(dateObj, "gregorian");
                var hijri = GetDict(dateObj, "hijri");
                var hijriMonth = GetDict(hijri, "month");

                string gregDateStr = GetString(greg, "date"); // dd-MM-yyyy
                if (!DateTime.TryParseExact(gregDateStr, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime gDate))
                {
                    continue;
                }
                string key = gDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                result[key] = new PrayerDayData
                {
                    DateKey = key,
                    HijriDay = GetString(hijri, "day"),
                    HijriMonthNumber = Convert.ToString(GetInt(hijriMonth, "number", 1), CultureInfo.InvariantCulture),
                    HijriMonthAr = GetString(hijriMonth, "ar"),
                    HijriMonthEn = GetString(hijriMonth, "en"),
                    HijriYear = GetString(hijri, "year"),
                    Fajr = CleanTime(GetString(timings, "Fajr")),
                    Sunrise = CleanTime(GetString(timings, "Sunrise")),
                    Dhuhr = CleanTime(GetString(timings, "Dhuhr")),
                    Asr = CleanTime(GetString(timings, "Asr")),
                    Maghrib = CleanTime(GetString(timings, "Maghrib")),
                    Isha = CleanTime(GetString(timings, "Isha"))
                };
            }

            return result;
        }

        public static async Task<CitySearchResult> TryDetectNativeLocationAsync()
        {
            try
            {
                var tcs = new TaskCompletionSource<GeoCoordinate>();
                var watcher = new GeoCoordinateWatcher(GeoPositionAccuracy.Default);

                EventHandler<GeoPositionChangedEventArgs<GeoCoordinate>> onChanged = null;
                onChanged = (s, e) =>
                {
                    if (e.Position != null && !e.Position.Location.IsUnknown)
                    {
                        tcs.TrySetResult(e.Position.Location);
                    }
                };

                watcher.PositionChanged += onChanged;
                watcher.StatusChanged += (s, e) =>
                {
                    if (e.Status == GeoPositionStatus.Disabled)
                    {
                        tcs.TrySetResult(null);
                    }
                };

                watcher.Start();
                var finished = await Task.WhenAny(tcs.Task, Task.Delay(6000)).ConfigureAwait(false);
                GeoCoordinate coord = finished == tcs.Task ? tcs.Task.Result : null;
                watcher.PositionChanged -= onChanged;
                watcher.Stop();
                watcher.Dispose();

                if (coord == null || coord.IsUnknown) return null;

                string city = await ReverseGeocodeArabicAsync(coord.Latitude, coord.Longitude).ConfigureAwait(false);
                return new CitySearchResult
                {
                    DisplayName = string.IsNullOrWhiteSpace(city)
                        ? string.Format(CultureInfo.InvariantCulture, "{0:0.00}, {1:0.00}", coord.Latitude, coord.Longitude)
                        : city,
                    Latitude = coord.Latitude,
                    Longitude = coord.Longitude
                };
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Native GeoCoordinateWatcher unavailable: " + ex.Message);
                return null;
            }
        }

        public static async Task<string> ReverseGeocodeArabicAsync(double lat, double lon)
        {
            try
            {
                string latS = lat.ToString("0.0000", CultureInfo.InvariantCulture);
                string lonS = lon.ToString("0.0000", CultureInfo.InvariantCulture);
                string url = "https://api.bigdatacloud.net/data/reverse-geocode-client?latitude=" + latS + "&longitude=" + lonS + "&localityLanguage=ar";
                string json = await GetStringWithRetryAsync(url, 2).ConfigureAwait(false);
                var root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                if (root == null) return "";

                string city = GetString(root, "city");
                if (string.IsNullOrWhiteSpace(city)) city = GetString(root, "locality");
                string admin = GetString(root, "principalSubdivision");
                string country = GetString(root, "countryName");

                if (!string.IsNullOrWhiteSpace(city) && !string.IsNullOrWhiteSpace(admin) && city != admin)
                    return city + "، " + admin;
                if (!string.IsNullOrWhiteSpace(city) && !string.IsNullOrWhiteSpace(country))
                    return city + "، " + country;
                return !string.IsNullOrWhiteSpace(city) ? city : country;
            }
            catch
            {
                return "";
            }
        }

        public static async Task<List<CitySearchResult>> SearchCitiesAsync(string query)
        {
            var results = new List<CitySearchResult>();
            if (string.IsNullOrWhiteSpace(query)) return results;

            string url = "https://geocoding-api.open-meteo.com/v1/search?name=" +
                         Uri.EscapeDataString(query.Trim()) + "&count=8&language=ar&format=json";
            string json = await GetStringWithRetryAsync(url, 2).ConfigureAwait(false);
            var root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            var list = GetList(root, "results");
            if (list == null) return results;

            foreach (var obj in list)
            {
                var d = obj as Dictionary<string, object>;
                if (d == null) continue;
                string name = GetString(d, "name");
                string admin1 = GetString(d, "admin1");
                string country = GetString(d, "country");
                string display = name;
                if (!string.IsNullOrWhiteSpace(admin1) && admin1 != name) display += "، " + admin1;
                else if (!string.IsNullOrWhiteSpace(country)) display += "، " + country;

                results.Add(new CitySearchResult
                {
                    DisplayName = display,
                    Latitude = GetDouble(d, "latitude", 30.0444),
                    Longitude = GetDouble(d, "longitude", 31.2357)
                });
            }
            return results;
        }

        public static ScheduleEvaluation EvaluateSchedule(PrayerDayData today, PrayerDayData tomorrow, AppSettings settings, DateTime now)
        {
            var eval = new ScheduleEvaluation();
            if (today == null) return eval;

            var specs = new[]
            {
                new { Key = "Fajr", Ar = "الفجر", En = "Fajr", IsFard = true },
                new { Key = "Sunrise", Ar = "الشروق", En = "Sunrise", IsFard = false },
                new { Key = "Dhuhr", Ar = "الظهر", En = "Dhuhr", IsFard = true },
                new { Key = "Asr", Ar = "العصر", En = "Asr", IsFard = true },
                new { Key = "Maghrib", Ar = "المغرب", En = "Maghrib", IsFard = true },
                new { Key = "Isha", Ar = "العشاء", En = "Isha", IsFard = true }
            };

            DateTime baseDate = now.Date;
            foreach (var s in specs)
            {
                DateTime dt = ParseTimeOnDate(baseDate, today.GetTimeString(s.Key));
                eval.Items.Add(new PrayerScheduleItem
                {
                    Key = s.Key,
                    NameAr = s.Ar,
                    NameEn = s.En,
                    Time = dt,
                    IsFard = s.IsFard,
                    IsPassed = dt <= now
                });
            }

            // Check active Iqama window (strictly excluding Sunrise)
            if (settings != null && settings.EnableIqamaCountdown)
            {
                foreach (var item in eval.Items)
                {
                    if (!item.IsFard) continue;
                    int mins = settings.GetIqamaMinutes(item.Key);
                    if (mins <= 0) continue;

                    DateTime iqamaTime = item.Time.AddMinutes(mins);
                    DateTime bannerEnd = iqamaTime.AddSeconds(60);

                    if (now >= item.Time && now < iqamaTime)
                    {
                        eval.IsIqamaMode = true;
                        eval.ActiveIqamaPrayer = item;
                        eval.TimeUntilIqama = iqamaTime - now;
                        eval.ActiveIqamaTotalMinutes = mins;
                        double totalSec = mins * 60.0;
                        double elapsed = (now - item.Time).TotalSeconds;
                        eval.IqamaProgress = Math.Max(0.0, Math.Min(1.0, elapsed / totalSec));
                        item.IsIqamaActive = true;
                        break;
                    }
                    if (now >= iqamaTime && now < bannerEnd)
                    {
                        eval.IsIqamaMode = true;
                        eval.IsIqamaArrivedBanner = true;
                        eval.ActiveIqamaPrayer = item;
                        eval.TimeUntilIqama = TimeSpan.Zero;
                        eval.ActiveIqamaTotalMinutes = mins;
                        eval.IqamaProgress = 1.0;
                        item.IsIqamaActive = true;
                        break;
                    }
                }
            }

            // Determine next upcoming prayer
            PrayerScheduleItem next = null;
            foreach (var item in eval.Items)
            {
                if (item.Time > now)
                {
                    next = item;
                    break;
                }
            }

            if (next != null)
            {
                next.IsNext = true;
                eval.NextPrayer = next;
                eval.TimeUntilNext = next.Time - now;
            }
            else
            {
                string fajrStr = tomorrow != null ? tomorrow.Fajr : today.Fajr;
                DateTime nextFajr = ParseTimeOnDate(baseDate.AddDays(1), fajrStr);
                eval.Items[0].IsNext = true;
                eval.NextPrayer = new PrayerScheduleItem
                {
                    Key = "Fajr",
                    NameAr = "الفجر",
                    NameEn = "Fajr",
                    Time = nextFajr,
                    IsNext = true,
                    IsFard = true
                };
                eval.TimeUntilNext = nextFajr - now;
            }

            return eval;
        }

        public static string GetWeatherLabel(int wmoCode, bool isDay, string lang)
        {
            bool en = lang == "en";
            switch (wmoCode)
            {
                case 0: return en ? (isDay ? "Clear Sky" : "Clear Night") : (isDay ? "سماء صافية" : "ليلة صافية");
                case 1: return en ? "Mainly Clear" : "صافية غالباً";
                case 2: return en ? "Partly Cloudy" : "غائم جزئياً";
                case 3: return en ? "Overcast" : "غائم كلياً";
                case 45:
                case 48: return en ? "Fog / Mist" : "ضباب خفيف";
                case 51:
                case 53:
                case 55:
                case 56:
                case 57: return en ? "Drizzle" : "رذاذ خفيف";
                case 61:
                case 63:
                case 66: return en ? "Rain" : "أمطار";
                case 65:
                case 67:
                case 82: return en ? "Heavy Rain" : "أمطار غزيرة";
                case 71:
                case 73:
                case 75:
                case 77:
                case 85:
                case 86: return en ? "Snow" : "ثلوج";
                case 80:
                case 81: return en ? "Rain Showers" : "زخات مطر";
                case 95:
                case 96:
                case 99: return en ? "Thunderstorm" : "عاصفة رعدية";
                default: return en ? "Fair" : "طقس معتدل";
            }
        }

        public static string FormatHijriDate(PrayerDayData day, int offsetDays, string lang)
        {
            bool en = lang == "en";
            if (day == null || string.IsNullOrWhiteSpace(day.HijriYear))
            {
                try
                {
                    var cal = new UmAlQuraCalendar();
                    DateTime adjusted = DateTime.Now.Date.AddDays(offsetDays);
                    int d = cal.GetDayOfMonth(adjusted);
                    int m = cal.GetMonth(adjusted);
                    int y = cal.GetYear(adjusted);
                    return string.Format("{0} {1} {2}", d, GetArabicHijriMonth(m, en), y) + (en ? " AH" : " هـ");
                }
                catch
                {
                    return "";
                }
            }

            if (offsetDays != 0)
            {
                try
                {
                    var cal = new UmAlQuraCalendar();
                    if (DateTime.TryParseExact(day.DateKey, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime g))
                    {
                        DateTime adjusted = g.AddDays(offsetDays);
                        int d = cal.GetDayOfMonth(adjusted);
                        int m = cal.GetMonth(adjusted);
                        int y = cal.GetYear(adjusted);
                        return string.Format("{0} {1} {2}", d, GetArabicHijriMonth(m, en), y) + (en ? " AH" : " هـ");
                    }
                }
                catch { }
            }

            string monthName = en
                ? (string.IsNullOrWhiteSpace(day.HijriMonthEn) ? day.HijriMonthAr : day.HijriMonthEn)
                : (string.IsNullOrWhiteSpace(day.HijriMonthAr) ? day.HijriMonthEn : day.HijriMonthAr);
            int parsedDay = 1;
            int.TryParse(day.HijriDay, out parsedDay);
            return string.Format("{0} {1} {2}", parsedDay, monthName, day.HijriYear) + (en ? " AH" : " هـ");
        }

        private static string GetArabicHijriMonth(int month, bool en)
        {
            string[] ar = { "محرم", "صفر", "ربيع الأول", "ربيع الآخر", "جمادى الأولى", "جمادى الآخرة", "رجب", "شعبان", "رمضان", "شوال", "ذو القعدة", "ذو الحجة" };
            string[] enArr = { "Muharram", "Safar", "Rabi' I", "Rabi' II", "Jumada I", "Jumada II", "Rajab", "Sha'ban", "Ramadan", "Shawwal", "Dhu al-Qi'dah", "Dhu al-Hijjah" };
            int idx = Math.Max(0, Math.Min(11, month - 1));
            return en ? enArr[idx] : ar[idx];
        }

        public static DateTime ParseTimeOnDate(DateTime date, string hhmm)
        {
            string clean = CleanTime(hhmm);
            string[] parts = clean.Split(':');
            int h = 0, m = 0;
            if (parts.Length >= 2)
            {
                int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out h);
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out m);
            }
            h = Math.Max(0, Math.Min(23, h));
            m = Math.Max(0, Math.Min(59, m));
            return new DateTime(date.Year, date.Month, date.Day, h, m, 0);
        }

        private static string CleanTime(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "00:00";
            int spaceIdx = raw.IndexOf(' ');
            string s = spaceIdx > 0 ? raw.Substring(0, spaceIdx) : raw;
            return s.Trim();
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v)) return null;
            return v as Dictionary<string, object>;
        }

        private static System.Collections.ArrayList GetList(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v)) return null;
            return v as System.Collections.ArrayList;
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return "";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double fallback)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            return ToDouble(v, fallback);
        }

        private static int GetInt(Dictionary<string, object> d, string key, int fallback)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            return ToInt(v, fallback);
        }

        private static double ToDouble(object v, double fallback)
        {
            if (v == null) return fallback;
            if (v is double dv) return dv;
            if (v is decimal mv) return (double)mv;
            if (v is int iv) return iv;
            if (v is long lv) return lv;
            double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out double r);
            return double.IsNaN(r) ? fallback : r;
        }

        private static int ToInt(object v, int fallback)
        {
            if (v == null) return fallback;
            if (v is int iv) return iv;
            if (v is long lv) return (int)lv;
            if (v is double dv) return (int)Math.Round(dv);
            if (v is decimal mv) return (int)Math.Round(mv);
            return (int)Math.Round(ToDouble(v, fallback));
        }

        public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371.0;
            double dLat = (lat2 - lat1) * Math.PI / 180.0;
            double dLon = (lon2 - lon1) * Math.PI / 180.0;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                       Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }
    }
}
