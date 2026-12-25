namespace SkyPrayerWallpaper.UI;

public sealed record PreviewPresetItem(string? Key, string LabelAr, string LabelEn)
{
    public override string ToString() => LabelAr;
}

public static class PreviewCatalog
{
    public static IReadOnlyList<PreviewPresetItem> Items { get; } =
    [
        new(null,             "الوضع الحقيقي (تلقائي)",    "Real-Time (Live)"),
        new("iqama-preview",  "معاينة عدّاد الإقامة (اختبار)", "Preview Iqama Countdown"),
        new("fajr",           "الفجر",                      "Fajr Dawn"),
        new("morning",        "صباح مشرق",                  "Clear Morning"),
        new("sunset",         "غروب ذهبي",                  "Golden Sunset"),
        new("cloudy",         "غائم جزئياً",                "Partly Cloudy"),
        new("night-full",     "ليل مع بدر كامل",            "Night + Full Moon"),
        new("night-crescent", "ليل مع هلال",                "Night + Crescent"),
        new("night-nomoon",   "ليل بدون قمر",               "Night (No Moon)"),
        new("rain",           "أمطار وغيوم",                "Rain & Clouds"),
        new("thunder",        "عاصفة رعدية",                "Thunderstorm"),
        new("fog",            "ضباب صباحي",                 "Morning Fog"),
        new("dust",           "أجواء مغبرة",                "Dust / Sand Haze")
    ];
}

internal sealed class DarkColorTable : ProfessionalColorTable
{
    private static readonly Color Bg = Color.FromArgb(24, 30, 46);
    private static readonly Color Hover = Color.FromArgb(42, 54, 82);
    private static readonly Color Border = Color.FromArgb(56, 68, 96);

    public override Color ToolStripDropDownBackground => Bg;
    public override Color ImageMarginGradientBegin => Bg;
    public override Color ImageMarginGradientMiddle => Bg;
    public override Color ImageMarginGradientEnd => Bg;
    public override Color MenuBorder => Border;
    public override Color MenuItemBorder => Hover;
    public override Color MenuItemSelected => Hover;
    public override Color MenuStripGradientBegin => Bg;
    public override Color MenuStripGradientEnd => Bg;
    public override Color SeparatorDark => Border;
    public override Color SeparatorLight => Border;
    public override Color CheckBackground => Color.FromArgb(14, 116, 144);
    public override Color CheckSelectedBackground => Color.FromArgb(8, 145, 178);
}

public sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Icon _icon;
    private readonly ToolStripMenuItem _reattachItem;
    private readonly ToolStripMenuItem _refreshItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _previewRoot;
    private readonly ToolStripMenuItem _settingsItem;
    private readonly ToolStripMenuItem _startupItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly List<ToolStripMenuItem> _previewItems = new();

    private bool _isEn;
    private bool _isManualPaused;
    private string? _activePreviewKey;

    public event Action? ReattachRequested;
    public event Action? RefreshRequested;
    public event Action? TogglePauseRequested;
    public event Action<string?>? PreviewRequested;
    public event Action? SettingsRequested;
    public event Action<bool>? StartupToggleRequested;
    public event Action? ExitRequested;

    public TrayManager()
    {
        _icon = AppIconFactory.CreateAppIcon();
        _menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColorTable()),
            ShowImageMargin = true,
            ForeColor = Color.FromArgb(241, 245, 249),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular)
        };

        _reattachItem = new ToolStripMenuItem();
        _reattachItem.Click += (_, _) => ReattachRequested?.Invoke();

        _refreshItem = new ToolStripMenuItem();
        _refreshItem.Click += (_, _) => RefreshRequested?.Invoke();

        _pauseItem = new ToolStripMenuItem();
        _pauseItem.Click += (_, _) => TogglePauseRequested?.Invoke();

        _previewRoot = new ToolStripMenuItem();
        foreach (var preset in PreviewCatalog.Items)
        {
            var mi = new ToolStripMenuItem { Tag = preset };
            mi.Click += (_, _) =>
            {
                _activePreviewKey = preset.Key;
                UpdateChecks();
                PreviewRequested?.Invoke(preset.Key);
            };
            _previewItems.Add(mi);
            _previewRoot.DropDownItems.Add(mi);
        }

        _settingsItem = new ToolStripMenuItem();
        _settingsItem.Click += (_, _) => SettingsRequested?.Invoke();

        _startupItem = new ToolStripMenuItem { CheckOnClick = false };
        _startupItem.Click += (_, _) => StartupToggleRequested?.Invoke(!_startupItem.Checked);

        _exitItem = new ToolStripMenuItem();
        _exitItem.Click += (_, _) => ExitRequested?.Invoke();

        _menu.Items.AddRange([
            _reattachItem,
            _refreshItem,
            _pauseItem,
            _previewRoot,
            _settingsItem,
            _startupItem,
            new ToolStripSeparator(),
            _exitItem
        ]);

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            ContextMenuStrip = _menu,
            Text = "SkyPrayer Live Wallpaper",
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => SettingsRequested?.Invoke();

        UpdateState("ar", false, false, null);
    }

    public void UpdateState(string lang, bool isManualPaused, bool startupEnabled, string? activePreviewKey)
    {
        _isEn = lang == "en";
        _isManualPaused = isManualPaused;
        _activePreviewKey = activePreviewKey;
        _startupItem.Checked = startupEnabled;

        _menu.RightToLeft = _isEn ? RightToLeft.No : RightToLeft.Yes;
        _reattachItem.Text = _isEn ? "Re-attach Wallpaper" : "إعادة إظهار الخلفية";
        _refreshItem.Text = _isEn ? "Refresh Now" : "تحديث البيانات الآن";
        _pauseItem.Text = _isManualPaused
            ? (_isEn ? "Resume Animation" : "استئناف الحركة")
            : (_isEn ? "Pause Animation" : "إيقاف مؤقت للحركة");
        _previewRoot.Text = _isEn ? "Preview Day & Weather" : "اختبار أوقات اليوم والطقس";
        _settingsItem.Text = _isEn ? "Settings" : "الإعدادات";
        _startupItem.Text = _isEn ? "Start with Windows" : "التشغيل تلقائياً مع ويندوز";
        _exitItem.Text = _isEn ? "Exit" : "خروج";

        foreach (var mi in _previewItems)
        {
            if (mi.Tag is PreviewPresetItem p)
                mi.Text = _isEn ? p.LabelEn : p.LabelAr;
        }
        UpdateChecks();
    }

    private void UpdateChecks()
    {
        foreach (var mi in _previewItems)
        {
            if (mi.Tag is PreviewPresetItem p)
                mi.Checked = p.Key == _activePreviewKey;
        }
    }

    public void ShowToast(string title, string message)
    {
        try
        {
            _notifyIcon.ShowBalloonTip(7000, title, message, ToolTipIcon.Info);
        }
        catch
        {
            // Ignore balloon failures.
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
