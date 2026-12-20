using System.Globalization;
using System.Text.Json;
using Windows.Devices.Geolocation;

namespace SkyPrayerWallpaper.Services;

public enum WindowsLocationStatus
{
    Allowed,
    Denied,
    RejectedIpSource,
    Unavailable
}

public sealed record GeoLocationResult(
    string DisplayName,
    string City,
    string Admin1,
    string Country,
    double Latitude,
    double Longitude,
    string CountryCode = "")
{
    public override string ToString() => DisplayName;
}

public sealed record AutoLocationResult(
    string DisplayName,
    double Latitude,
    double Longitude,
    string CountryCode,
    string Source,
    string PositionSourceName);

public sealed record WindowsGeolocationOutcome(
    WindowsLocationStatus Status,
    AutoLocationResult? Location,
    string Detail);

public sealed class LocationService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SkyPrayerLiveWallpaper/3.0");
        return client;
    }

    public static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }

    private static double ToRad(double deg) => deg * (Math.PI / 180.0);

    public static bool IsEgyptCoordinates(double lat, double lon, string? countryCode = null)
    {
        if (string.Equals(countryCode, "EG", StringComparison.OrdinalIgnoreCase))
            return true;
        return lat is >= 21.8 and <= 31.8 && lon is >= 24.7 and <= 36.9;
    }

    /// <summary>
    /// Exact Windows Wi-Fi/GPS Geolocation ONLY (never uses inaccurate cellular IP geolocation).
    /// Rejects PositionSource.IPAddress so 4G SIM routers in Egypt never override the real city.
    /// </summary>
    public async Task<WindowsGeolocationOutcome> DetectViaWindowsGeolocatorAsync(string lang = "ar", CancellationToken ct = default)
    {
        try
        {
            var access = await Geolocator.RequestAccessAsync();
            if (access == GeolocationAccessStatus.Denied)
            {
                Logger.Log("Windows Geolocator access denied by OS privacy settings.");
                return new WindowsGeolocationOutcome(WindowsLocationStatus.Denied, null, "Access Denied");
            }
            if (access != GeolocationAccessStatus.Allowed)
            {
                Logger.Log($"Windows Geolocator status: {access}");
                return new WindowsGeolocationOutcome(WindowsLocationStatus.Unavailable, null, access.ToString());
            }

            var geolocator = new Geolocator
            {
                DesiredAccuracy = PositionAccuracy.Default
            };

            var pos = await geolocator.GetGeopositionAsync(
                maximumAge: TimeSpan.FromMinutes(10),
                timeout: TimeSpan.FromSeconds(10));

            if (pos?.Coordinate?.Point?.Position is not { } point)
            {
                return new WindowsGeolocationOutcome(WindowsLocationStatus.Unavailable, null, "Empty coordinate");
            }

            var posSrc = pos.Coordinate.PositionSource;
            if (posSrc == PositionSource.IPAddress)
            {
                Logger.Log("Windows Geolocator returned PositionSource.IPAddress — rejected to avoid wrong cellular city.");
                return new WindowsGeolocationOutcome(
                    WindowsLocationStatus.RejectedIpSource,
                    null,
                    "Rejected PositionSource.IPAddress");
            }

            var lat = point.Latitude;
            var lon = point.Longitude;
            if (double.IsNaN(lat) || double.IsNaN(lon) || lat is < -90 or > 90 || lon is < -180 or > 180)
            {
                return new WindowsGeolocationOutcome(WindowsLocationStatus.Unavailable, null, "Invalid coordinates");
            }

            var friendlySource = posSrc switch
            {
                PositionSource.WiFi => "Wi-Fi",
                PositionSource.Satellite => "GPS",
                PositionSource.Cellular => "Cellular",
                PositionSource.Obfuscated => "Windows",
                _ => posSrc.ToString()
            };

            var rev = await ReverseGeocodeAsync(lat, lon, lang, ct);
            var displayName = rev?.DisplayName ?? $"{lat:F4}, {lon:F4}";
            var cc = rev?.CountryCode ?? (IsEgyptCoordinates(lat, lon) ? "EG" : "");

            var result = new AutoLocationResult(
                DisplayName: displayName,
                Latitude: lat,
                Longitude: lon,
                CountryCode: cc,
                Source: $"Windows-{friendlySource}",
                PositionSourceName: friendlySource);

            Logger.Log($"Windows Geolocator resolved '{displayName}' ({lat:F4}, {lon:F4}) via {friendlySource}");
            return new WindowsGeolocationOutcome(WindowsLocationStatus.Allowed, result, friendlySource);
        }
        catch (UnauthorizedAccessException ex)
        {
            Logger.LogError("LocationService.DetectViaWindowsGeolocatorAsync(Unauthorized)", ex);
            return new WindowsGeolocationOutcome(WindowsLocationStatus.Denied, null, ex.Message);
        }
        catch (Exception ex)
        {
            Logger.LogError("LocationService.DetectViaWindowsGeolocatorAsync", ex);
            return new WindowsGeolocationOutcome(WindowsLocationStatus.Unavailable, null, ex.Message);
        }
    }

    public async Task<(string DisplayName, string CountryCode)?> ReverseGeocodeAsync(
        double lat, double lon, string lang = "ar", CancellationToken ct = default)
    {
        var langCode = lang == "en" ? "en" : "ar";
        var sep = langCode == "ar" ? "، " : ", ";

        try
        {
            var latStr = lat.ToString("F4", CultureInfo.InvariantCulture);
            var lonStr = lon.ToString("F4", CultureInfo.InvariantCulture);
            var url = $"https://api.bigdatacloud.net/data/reverse-geocode-client?latitude={latStr}&longitude={lonStr}&localityLanguage={langCode}";
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            var city = GetString(root, "city");
            if (string.IsNullOrWhiteSpace(city)) city = GetString(root, "locality");
            var subdivision = GetString(root, "principalSubdivision");
            var country = GetString(root, "countryName");
            var cc = GetString(root, "countryCode");

            // Clean Arabic Egypt town + governorate formatting: "المدينة، المحافظة"
            if (langCode == "ar" && string.Equals(cc, "EG", StringComparison.OrdinalIgnoreCase))
            {
                var gov = subdivision
                    .Replace("محافظة ", "", StringComparison.Ordinal)
                    .Trim();

                if (!string.IsNullOrWhiteSpace(city) && !string.IsNullOrWhiteSpace(gov) &&
                    !string.Equals(city.Trim(), gov, StringComparison.OrdinalIgnoreCase))
                {
                    return ($"{city.Trim()}{sep}{gov}", cc);
                }
                if (!string.IsNullOrWhiteSpace(city))
                    return ($"{city.Trim()}{sep}{(string.IsNullOrWhiteSpace(country) ? "مصر" : country)}", cc);
            }

            if (string.IsNullOrWhiteSpace(city)) city = subdivision;
            if (!string.IsNullOrWhiteSpace(city) || !string.IsNullOrWhiteSpace(country))
            {
                var display = !string.IsNullOrWhiteSpace(city) && !string.IsNullOrWhiteSpace(country)
                    ? $"{city.Trim()}{sep}{country.Trim()}"
                    : !string.IsNullOrWhiteSpace(city) ? city.Trim() : country.Trim();
                return (display, cc);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("LocationService.ReverseGeocodeAsync", ex);
        }

        return null;
    }

    public async Task<List<GeoLocationResult>> SearchCitiesAsync(string query, string lang = "ar", CancellationToken ct = default)
    {
        var results = new List<GeoLocationResult>();
        if (string.IsNullOrWhiteSpace(query)) return results;

        try
        {
            var langCode = lang == "en" ? "en" : "ar";
            var url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(query.Trim())}&count=8&language={langCode}&format=json";
            using var resp = await Http.GetAsync(url, ct);
            resp.EnsureSuccessStatusCode();
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            if (!doc.RootElement.TryGetProperty("results", out var arr) || arr.ValueKind != JsonValueKind.Array)
                return results;

            foreach (var item in arr.EnumerateArray())
            {
                var name = GetString(item, "name");
                var admin1 = GetString(item, "admin1");
                var country = GetString(item, "country");
                var cc = GetString(item, "country_code");
                var lat = item.TryGetProperty("latitude", out var latEl) ? latEl.GetDouble() : 0;
                var lon = item.TryGetProperty("longitude", out var lonEl) ? lonEl.GetDouble() : 0;

                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(name)) parts.Add(name);
                if (!string.IsNullOrWhiteSpace(admin1) && !string.Equals(admin1, name, StringComparison.OrdinalIgnoreCase))
                    parts.Add(admin1);
                if (!string.IsNullOrWhiteSpace(country)) parts.Add(country);

                var sep = langCode == "ar" ? "، " : ", ";
                results.Add(new GeoLocationResult(string.Join(sep, parts), name, admin1, country, lat, lon, cc));
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("LocationService.SearchCitiesAsync", ex);
        }

        return results;
    }

    private static string GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() ?? "" : "";
}
