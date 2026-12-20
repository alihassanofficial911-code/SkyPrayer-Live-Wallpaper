using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using SkyPrayerWallpaper.Models;
using SkyPrayerWallpaper.Native;
using SkyPrayerWallpaper.Services;

namespace SkyPrayerWallpaper.UI;

public sealed class SettingsForm : Form
{
    private readonly AppSettings _working;
    private readonly string? _currentPreview;
    private readonly WindowsLocationStatus _locationStatus;
    private readonly string _locationSourceLabel;
    private readonly LocationService _locationService = new();
    private readonly Action<AppSettings> _onSave;
    private readonly Action<string?> _onPreview;
    private readonly WebView2 _webView;
    private readonly Icon _bigIcon;
    private readonly Icon _smallIcon;

    private static readonly JsonSerializerOptions CamelJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public SettingsForm(
        AppSettings currentSettings,
        string? currentPreview,
        WindowsLocationStatus locationStatus,
        string locationSourceLabel,
        Action<AppSettings> onSave,
        Action<string?> onPreview)
    {
        _working = currentSettings.Clone();
        _currentPreview = currentPreview;
        _locationStatus = locationStatus;
        _locationSourceLabel = locationSourceLabel;
        _onSave = onSave;
        _onPreview = onPreview;

        var isEn = _working.Language == "en";
        Text = isEn ? "SkyPrayer Live Wallpaper — Settings" : "إعدادات SkyPrayer Live Wallpaper";
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(11, 17, 32);
        ForeColor = Color.FromArgb(248, 250, 252);
        _bigIcon = AppIconFactory.CreateAppIcon(256);
        _smallIcon = AppIconFactory.CreateAppIcon(32);
        Icon = _bigIcon;
        AutoScaleMode = AutoScaleMode.Dpi;

        // DPI-safe logical sizing: 860x740 DIPs clamped to 90% of WorkingArea (looks spacious on 4K 250% & 1080p 100%)
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        var scale = Math.Max(1.0, DeviceDpi / 96.0);
        var targetW = Math.Min((int)Math.Round(860 * scale), (int)(work.Width * 0.90));
        var targetH = Math.Min((int)Math.Round(740 * scale), (int)(work.Height * 0.90));
        var minW = Math.Min((int)Math.Round(720 * scale), (int)(work.Width * 0.85));
        var minH = Math.Min((int)Math.Round(560 * scale), (int)(work.Height * 0.85));
        Size = new Size(targetW, targetH);
        MinimumSize = new Size(minW, minH);

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(11, 17, 32)
        };
        Controls.Add(_webView);

        Load += async (_, _) =>
        {
            NativeMethods.ApplyDarkTitleBar(Handle);
            ApplyWindowIcons();
            await InitializeWebViewAsync();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyWindowIcons();
    }

    private void ApplyWindowIcons()
    {
        if (!IsHandleCreated) return;
        NativeMethods.SendMessage(Handle, NativeMethods.WM_SETICON, new IntPtr(NativeMethods.ICON_BIG), _bigIcon.Handle);
        NativeMethods.SendMessage(Handle, NativeMethods.WM_SETICON, new IntPtr(NativeMethods.ICON_SMALL), _smallIcon.Handle);
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            // Must use identical AdditionalBrowserArguments as WallpaperForm when sharing WebView2UserDataDir
            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = AppPaths.WebView2BrowserArgs
            };
            var env = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: AppPaths.WebView2UserDataDir,
                options: options);

            await _webView.EnsureCoreWebView2Async(env);
            var core = _webView.CoreWebView2;

            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPinchZoomEnabled = false;

            core.SetVirtualHostNameToFolderMapping(
                "app.local",
                AppPaths.UiFolderPath,
                CoreWebView2HostResourceAccessKind.Allow);

            core.WebMessageReceived += async (_, e) =>
            {
                try
                {
                    var text = e.TryGetWebMessageAsString();
                    await HandleWebMessageAsync(text);
                }
                catch (Exception ex)
                {
                    Logger.LogError("SettingsForm.WebMessageReceived", ex);
                    SendJson(new { type = "error", message = ex.Message });
                }
            };

            core.Navigate("https://app.local/settings.html");
            Logger.Log("SettingsForm WebView2 initialized (https://app.local/settings.html).");
        }
        catch (Exception ex)
        {
            Logger.LogError("SettingsForm.InitializeWebViewAsync", ex);
        }
    }

    private async Task HandleWebMessageAsync(string rawJson)
    {
        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;
        if (!root.TryGetProperty("type", out var typeProp)) return;
        var type = typeProp.GetString();

        switch (type)
        {
            case "loadSettings":
                SendJson(new
                {
                    type = "init",
                    settings = _working,
                    methods = PrayerService.GetSupportedMethods(),
                    currentPreview = _currentPreview,
                    locationStatus = _locationStatus.ToString(),
                    locationSourceLabel = _locationSourceLabel
                });
                break;

            case "detectLocation":
                {
                    var lang = root.TryGetProperty("lang", out var l) ? l.GetString() ?? _working.Language : _working.Language;
                    var isEn = lang == "en";
                    var outcome = await _locationService.DetectViaWindowsGeolocatorAsync(lang);
                    if (outcome.Status == WindowsLocationStatus.Allowed && outcome.Location is { } loc)
                    {
                        _working.LastCountryCode = loc.CountryCode;
                        SendJson(new
                        {
                            type = "locationDetected",
                            status = outcome.Status.ToString(),
                            label = isEn
                                ? $"Exact Windows Location ({loc.PositionSourceName})"
                                : $"تحديد دقيق عبر موقع ويندوز ({loc.PositionSourceName})",
                            location = new
                            {
                                displayName = loc.DisplayName,
                                latitude = loc.Latitude,
                                longitude = loc.Longitude,
                                countryCode = loc.CountryCode
                            }
                        });
                    }
                    else
                    {
                        var msg = outcome.Status switch
                        {
                            WindowsLocationStatus.Denied => isEn
                                ? "Enable Location access for desktop apps in Windows Settings."
                                : "يرجى تفعيل صلاحية الموقع لتطبيقات سطح المكتب من إعدادات ويندوز.",
                            WindowsLocationStatus.RejectedIpSource => isEn
                                ? "IP source rejected (inaccurate on 4G). Turn on Wi-Fi or search manually."
                                : "تم تجاهل موقع IP غير الدقيق. شغّل الواي فاي أو ابحث يدوياً.",
                            _ => isEn
                                ? "Windows Location unavailable right now."
                                : "موقع ويندوز غير متاح حالياً."
                        };
                        SendJson(new
                        {
                            type = "locationDetected",
                            status = outcome.Status.ToString(),
                            label = msg,
                            message = msg
                        });
                    }
                    break;
                }

            case "searchCity":
                {
                    var query = root.TryGetProperty("query", out var q) ? q.GetString() ?? "" : "";
                    var lang = root.TryGetProperty("lang", out var l) ? l.GetString() ?? _working.Language : _working.Language;
                    var results = await _locationService.SearchCitiesAsync(query, lang);
                    SendJson(new
                    {
                        type = "cityResults",
                        results = results.Select(r => new
                        {
                            displayName = r.DisplayName,
                            latitude = r.Latitude,
                            longitude = r.Longitude,
                            countryCode = r.CountryCode
                        })
                    });
                    break;
                }

            case "openWindowsLocationSettings":
                try
                {
                    Process.Start(new ProcessStartInfo("ms-settings:privacy-location") { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Logger.LogError("OpenWindowsLocationSettings", ex);
                }
                break;

            case "previewScene":
                {
                    string? preset = null;
                    if (root.TryGetProperty("preset", out var p) && p.ValueKind == JsonValueKind.String)
                        preset = p.GetString();
                    _onPreview(preset);
                    break;
                }

            case "saveSettings":
                if (root.TryGetProperty("settings", out var s))
                {
                    ApplyIncomingSettings(s);
                    _onSave(_working);
                    SendJson(new { type = "saved" });
                }
                break;

            case "close":
                Close();
                break;
        }
    }

    private void ApplyIncomingSettings(JsonElement s)
    {
        if (s.TryGetProperty("autoDetectLocation", out var v)) _working.AutoDetectLocation = v.GetBoolean();
        if (s.TryGetProperty("cityName", out v) && v.ValueKind == JsonValueKind.String) _working.CityName = v.GetString()?.Trim() ?? _working.CityName;
        if (s.TryGetProperty("latitude", out v)) _working.Latitude = v.GetDouble();
        if (s.TryGetProperty("longitude", out v)) _working.Longitude = v.GetDouble();
        if (s.TryGetProperty("lastCountryCode", out v) && v.ValueKind == JsonValueKind.String) _working.LastCountryCode = v.GetString() ?? _working.LastCountryCode;
        if (s.TryGetProperty("calculationMethod", out v)) _working.CalculationMethod = v.GetInt32();
        if (s.TryGetProperty("hijriDayOffset", out v)) _working.HijriDayOffset = v.GetInt32();
        if (s.TryGetProperty("notifyAtPrayerTime", out v)) _working.NotifyAtPrayerTime = v.GetBoolean();
        if (s.TryGetProperty("notifyBeforeMinutes", out v)) _working.NotifyBeforeMinutes = v.GetInt32();
        if (s.TryGetProperty("enableIqamaCountdown", out v)) _working.EnableIqamaCountdown = v.GetBoolean();
        if (s.TryGetProperty("notifyAtIqama", out v)) _working.NotifyAtIqama = v.GetBoolean();
        if (s.TryGetProperty("iqamaFajrMinutes", out v)) _working.IqamaFajrMinutes = v.GetInt32();
        if (s.TryGetProperty("iqamaDhuhrMinutes", out v)) _working.IqamaDhuhrMinutes = v.GetInt32();
        if (s.TryGetProperty("iqamaAsrMinutes", out v)) _working.IqamaAsrMinutes = v.GetInt32();
        if (s.TryGetProperty("iqamaMaghribMinutes", out v)) _working.IqamaMaghribMinutes = v.GetInt32();
        if (s.TryGetProperty("iqamaIshaMinutes", out v)) _working.IqamaIshaMinutes = v.GetInt32();
        if (s.TryGetProperty("language", out v) && v.ValueKind == JsonValueKind.String) _working.Language = v.GetString() == "en" ? "en" : "ar";
        if (s.TryGetProperty("hudOpacity", out v)) _working.HudOpacity = v.GetDouble();
        if (s.TryGetProperty("startWithWindows", out v)) _working.StartWithWindows = v.GetBoolean();
        if (s.TryGetProperty("autoPauseEnabled", out v)) _working.AutoPauseEnabled = v.GetBoolean();
        if (s.TryGetProperty("multiMonitorSpan", out v)) _working.MultiMonitorSpan = v.GetBoolean();
        _working.Normalize();
    }

    private void SendJson(object obj)
    {
        if (IsDisposed || _webView.CoreWebView2 is null) return;
        try
        {
            var json = JsonSerializer.Serialize(obj, CamelJson);
            _webView.CoreWebView2.PostWebMessageAsString(json);
        }
        catch (Exception ex)
        {
            Logger.LogError("SettingsForm.SendJson", ex);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _webView.Dispose();
            _bigIcon.Dispose();
            _smallIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
