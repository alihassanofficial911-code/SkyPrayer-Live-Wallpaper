using System;
using System.Drawing;
using System.Windows.Forms;

namespace SkyPrayerUniversal
{
    public sealed class SettingsDialog : Form
    {
        private readonly AppSettings _working;
        private readonly CheckBox _chkAutoLoc;
        private readonly TextBox _txtSearch;
        private readonly Button _btnSearch;
        private readonly ListBox _lstResults;
        private readonly TextBox _txtCity;
        private readonly NumericUpDown _numLat;
        private readonly NumericUpDown _numLon;
        private readonly ComboBox _cmbMethod;
        private readonly NumericUpDown _numHijri;
        private readonly CheckBox _chkNotifyAdhan;
        private readonly CheckBox _chkNotifyBefore;
        private readonly CheckBox _chkEnableIqama;
        private readonly CheckBox _chkNotifyIqama;
        private readonly NumericUpDown _numIqFajr;
        private readonly NumericUpDown _numIqDhuhr;
        private readonly NumericUpDown _numIqAsr;
        private readonly NumericUpDown _numIqMaghrib;
        private readonly NumericUpDown _numIqIsha;
        private readonly ComboBox _cmbLang;
        private readonly CheckBox _chkStartup;
        private readonly CheckBox _chkRestoreExit;
        private readonly Label _lblStatus;

        public AppSettings ResultSettings { get; private set; }

        public SettingsDialog(AppSettings current)
        {
            _working = (current ?? new AppSettings()).Clone();
            bool en = _working.Language == "en";

            Text = en ? "SkyPrayer Universal — Settings" : "إعدادات SkyPrayer Universal";
            Icon = AppIconHelper.LoadAppIcon();
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            BackColor = Color.FromArgb(18, 25, 42);
            ForeColor = Color.FromArgb(240, 245, 255);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(560, 480);
            RightToLeft = en ? RightToLeft.No : RightToLeft.Yes;
            RightToLeftLayout = !en;

            var wa = Screen.PrimaryScreen.WorkingArea;
            Width = Math.Min((int)(wa.Width * 0.86), 720);
            Height = Math.Min((int)(wa.Height * 0.86), 680);

            var scroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(16)
            };

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                BackColor = Color.Transparent
            };

            // ── Section 1: Location ──
            var grpLoc = MakeGroup(en ? "Location & City" : "الموقع والمدينة");
            var tblLoc = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Padding = new Padding(8) };
            tblLoc.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            tblLoc.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));

            _chkAutoLoc = MakeCheck(en ? "Auto-detect location via Windows (if available)" : "تحديد الموقع تلقائياً عبر ويندوز (إن توفر)", _working.AutoDetectLocation);
            tblLoc.Controls.Add(_chkAutoLoc, 0, 0);
            tblLoc.SetColumnSpan(_chkAutoLoc, 2);

            var searchPanel = new Panel { Dock = DockStyle.Fill, Height = 30 };
            _btnSearch = MakeButton(en ? "Search" : "بحث", Color.FromArgb(37, 99, 235));
            _btnSearch.Dock = en ? DockStyle.Right : DockStyle.Left;
            _btnSearch.Width = 86;
            _txtSearch = MakeTextBox("");
            _txtSearch.Dock = DockStyle.Fill;
            searchPanel.Controls.Add(_txtSearch);
            searchPanel.Controls.Add(_btnSearch);
            tblLoc.Controls.Add(MakeLabel(en ? "Search City:" : "ابحث عن مدينتك:"), 0, 1);
            tblLoc.Controls.Add(searchPanel, 1, 1);

            _lstResults = new ListBox
            {
                Dock = DockStyle.Fill,
                Height = 68,
                BackColor = Color.FromArgb(28, 38, 62),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Visible = false
            };
            tblLoc.Controls.Add(_lstResults, 1, 2);

            _txtCity = MakeTextBox(_working.CityName);
            tblLoc.Controls.Add(MakeLabel(en ? "Display Name:" : "اسم المدينة:"), 0, 3);
            tblLoc.Controls.Add(_txtCity, 1, 3);

            var coordPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            _numLat = MakeDecimal(-90, 90, (decimal)_working.Latitude, 4, 110);
            _numLon = MakeDecimal(-180, 180, (decimal)_working.Longitude, 4, 110);
            coordPanel.Controls.Add(MakeLabel("Lat:"));
            coordPanel.Controls.Add(_numLat);
            coordPanel.Controls.Add(MakeLabel("  Lon:"));
            coordPanel.Controls.Add(_numLon);
            tblLoc.Controls.Add(MakeLabel(en ? "Coordinates:" : "الإحداثيات:"), 0, 4);
            tblLoc.Controls.Add(coordPanel, 1, 4);
            grpLoc.Controls.Add(tblLoc);
            root.Controls.Add(grpLoc);

            // ── Section 2: Prayer & Hijri ──
            var grpPrayer = MakeGroup(en ? "Prayer Times & Notifications" : "مواقيت الصلاة والإشعارات");
            var tblP = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Padding = new Padding(8) };
            tblP.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
            tblP.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));

            _cmbMethod = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(28, 38, 62),
                ForeColor = Color.White
            };
            _cmbMethod.Items.AddRange(new object[]
            {
                new MethodItem(5, en ? "Egyptian General Authority (Default)" : "الهيئة المصرية العامة للمساحة (افتراضي)"),
                new MethodItem(4, en ? "Umm Al-Qura, Makkah" : "أم القرى - مكة المكرمة"),
                new MethodItem(3, en ? "Muslim World League" : "رابطة العالم الإسلامي"),
                new MethodItem(2, en ? "ISNA (North America)" : "أمريكا الشمالية (ISNA)"),
                new MethodItem(1, en ? "University of Islamic Sciences, Karachi" : "كراتشي")
            });
            SelectMethod(_working.PrayerMethod);
            tblP.Controls.Add(MakeLabel(en ? "Calculation Method:" : "طريقة الحساب:"), 0, 0);
            tblP.Controls.Add(_cmbMethod, 1, 0);

            _numHijri = MakeDecimal(-2, 2, _working.HijriDayOffset, 0, 80);
            tblP.Controls.Add(MakeLabel(en ? "Hijri Offset (days):" : "تعديل التاريخ الهجري (± يوم):"), 0, 1);
            tblP.Controls.Add(_numHijri, 1, 1);

            _chkNotifyAdhan = MakeCheck(en ? "Notify at Adhan time" : "إشعار عند دخول وقت الأذان", _working.NotifyAtPrayer);
            _chkNotifyBefore = MakeCheck(en ? "Remind 10 minutes before prayer" : "تذكير قبل الصلاة بـ 10 دقائق", _working.NotifyBeforePrayer);
            tblP.Controls.Add(_chkNotifyAdhan, 0, 2); tblP.SetColumnSpan(_chkNotifyAdhan, 2);
            tblP.Controls.Add(_chkNotifyBefore, 0, 3); tblP.SetColumnSpan(_chkNotifyBefore, 2);
            grpPrayer.Controls.Add(tblP);
            root.Controls.Add(grpPrayer);

            // ── Section 3: Iqama Countdown ──
            var grpIq = MakeGroup(en ? "Iqama Countdown (Minutes after Adhan)" : "عدّاد الإقامة بعد الأذان (بالدقائق)");
            var tblIq = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, Padding = new Padding(8) };
            for (int c = 0; c < 5; c++) tblIq.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));

            _chkEnableIqama = MakeCheck(en ? "Enable Iqama Countdown on wallpaper" : "تفعيل عدّاد الإقامة على الخلفية", _working.EnableIqamaCountdown);
            _chkNotifyIqama = MakeCheck(en ? "Notify when Iqama time arrives" : "إشعار عند دخول وقت الإقامة", _working.NotifyAtIqama);
            tblIq.Controls.Add(_chkEnableIqama, 0, 0); tblIq.SetColumnSpan(_chkEnableIqama, 5);
            tblIq.Controls.Add(_chkNotifyIqama, 0, 1); tblIq.SetColumnSpan(_chkNotifyIqama, 5);

            string[] labels = en ? new[] { "Fajr", "Dhuhr", "Asr", "Maghrib", "Isha" } : new[] { "الفجر", "الظهر", "العصر", "المغرب", "العشاء" };
            _numIqFajr = MakeDecimal(0, 45, _working.IqamaFajrMinutes, 0, 68);
            _numIqDhuhr = MakeDecimal(0, 45, _working.IqamaDhuhrMinutes, 0, 68);
            _numIqAsr = MakeDecimal(0, 45, _working.IqamaAsrMinutes, 0, 68);
            _numIqMaghrib = MakeDecimal(0, 45, _working.IqamaMaghribMinutes, 0, 68);
            _numIqIsha = MakeDecimal(0, 45, _working.IqamaIshaMinutes, 0, 68);
            NumericUpDown[] iqNums = { _numIqFajr, _numIqDhuhr, _numIqAsr, _numIqMaghrib, _numIqIsha };
            for (int i = 0; i < 5; i++)
            {
                tblIq.Controls.Add(MakeLabel(labels[i]), i, 2);
                tblIq.Controls.Add(iqNums[i], i, 3);
            }
            grpIq.Controls.Add(tblIq);
            root.Controls.Add(grpIq);

            // ── Section 4: Display & Startup ──
            var grpApp = MakeGroup(en ? "Display & Startup" : "العرض والتشغيل");
            var tblApp = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Padding = new Padding(8) };
            tblApp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
            tblApp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));

            _cmbLang = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(28, 38, 62),
                ForeColor = Color.White
            };
            _cmbLang.Items.Add(new LangItem("ar", "العربية"));
            _cmbLang.Items.Add(new LangItem("en", "English"));
            _cmbLang.SelectedIndex = en ? 1 : 0;
            tblApp.Controls.Add(MakeLabel(en ? "Language:" : "اللغة:"), 0, 0);
            tblApp.Controls.Add(_cmbLang, 1, 0);

            _chkStartup = MakeCheck(en ? "Start automatically with Windows" : "التشغيل تلقائياً مع ويندوز", _working.StartWithWindows);
            _chkRestoreExit = MakeCheck(en ? "Restore original wallpaper on exit" : "استعادة الخلفية الأصلية عند الخروج", _working.RestoreWallpaperOnExit);
            tblApp.Controls.Add(_chkStartup, 0, 1); tblApp.SetColumnSpan(_chkStartup, 2);
            tblApp.Controls.Add(_chkRestoreExit, 0, 2); tblApp.SetColumnSpan(_chkRestoreExit, 2);
            grpApp.Controls.Add(tblApp);
            root.Controls.Add(grpApp);

            scroll.Controls.Add(root);

            // ── Bottom Action Bar ──
            var bottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 58,
                BackColor = Color.FromArgb(12, 18, 32),
                Padding = new Padding(14, 10, 14, 10)
            };

            _lblStatus = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(148, 197, 255),
                Text = en ? "Universal Edition — Works on Windows 7/8/10/11 (0% GPU)" : "النسخة الشاملة — تعمل على ويندوز 7/8/10/11 بدون شاشة سوداء"
            };

            var btnSave = MakeButton(en ? "Save & Apply" : "حفظ وتطبيق", Color.FromArgb(16, 185, 129));
            btnSave.Width = 128;
            btnSave.Dock = en ? DockStyle.Right : DockStyle.Left;
            btnSave.Click += OnSave;

            var btnCancel = MakeButton(en ? "Cancel" : "إلغاء", Color.FromArgb(55, 65, 85));
            btnCancel.Width = 96;
            btnCancel.Dock = en ? DockStyle.Right : DockStyle.Left;
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            var spacer = new Panel { Width = 8, Dock = en ? DockStyle.Right : DockStyle.Left };

            bottom.Controls.Add(_lblStatus);
            bottom.Controls.Add(spacer);
            bottom.Controls.Add(btnCancel);
            bottom.Controls.Add(new Panel { Width = 8, Dock = en ? DockStyle.Right : DockStyle.Left });
            bottom.Controls.Add(btnSave);

            Controls.Add(scroll);
            Controls.Add(bottom);

            _btnSearch.Click += OnSearchCity;
            _lstResults.SelectedIndexChanged += (s, e) =>
            {
                if (_lstResults.SelectedItem is CitySearchResult sel)
                {
                    _txtCity.Text = sel.DisplayName;
                    _numLat.Value = (decimal)Math.Max(-90, Math.Min(90, sel.Latitude));
                    _numLon.Value = (decimal)Math.Max(-180, Math.Min(180, sel.Longitude));
                    _chkAutoLoc.Checked = false;
                }
            };
        }

        private async void OnSearchCity(object sender, EventArgs e)
        {
            string q = _txtSearch.Text.Trim();
            if (q.Length < 2) return;
            _btnSearch.Enabled = false;
            _lblStatus.Text = _working.Language == "en" ? "Searching cities..." : "جاري البحث عن المدينة...";
            try
            {
                var results = await DataServices.SearchCitiesAsync(q);
                _lstResults.Items.Clear();
                foreach (var r in results) _lstResults.Items.Add(r);
                _lstResults.Visible = results.Count > 0;
                _lblStatus.Text = results.Count > 0
                    ? (_working.Language == "en" ? $"Found {results.Count} results. Select one above." : $"تم العثور على {results.Count} نتائج. اختر مدينتك من القائمة.")
                    : (_working.Language == "en" ? "No cities found." : "لم يتم العثور على نتائج.");
            }
            catch (Exception ex)
            {
                _lblStatus.Text = ex.Message;
            }
            finally
            {
                _btnSearch.Enabled = true;
            }
        }

        private void OnSave(object sender, EventArgs e)
        {
            _working.AutoDetectLocation = _chkAutoLoc.Checked;
            _working.CityName = string.IsNullOrWhiteSpace(_txtCity.Text) ? "القاهرة، مصر" : _txtCity.Text.Trim();
            _working.Latitude = (double)_numLat.Value;
            _working.Longitude = (double)_numLon.Value;
            _working.PrayerMethod = (_cmbMethod.SelectedItem as MethodItem)?.Id ?? 5;
            _working.HijriDayOffset = (int)_numHijri.Value;
            _working.NotifyAtPrayer = _chkNotifyAdhan.Checked;
            _working.NotifyBeforePrayer = _chkNotifyBefore.Checked;
            _working.EnableIqamaCountdown = _chkEnableIqama.Checked;
            _working.NotifyAtIqama = _chkNotifyIqama.Checked;
            _working.IqamaFajrMinutes = (int)_numIqFajr.Value;
            _working.IqamaDhuhrMinutes = (int)_numIqDhuhr.Value;
            _working.IqamaAsrMinutes = (int)_numIqAsr.Value;
            _working.IqamaMaghribMinutes = (int)_numIqMaghrib.Value;
            _working.IqamaIshaMinutes = (int)_numIqIsha.Value;
            _working.Language = (_cmbLang.SelectedItem as LangItem)?.Code ?? "ar";
            _working.StartWithWindows = _chkStartup.Checked;
            _working.RestoreWallpaperOnExit = _chkRestoreExit.Checked;
            _working.Sanitize();

            ResultSettings = _working;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void SelectMethod(int id)
        {
            for (int i = 0; i < _cmbMethod.Items.Count; i++)
            {
                if (((MethodItem)_cmbMethod.Items[i]).Id == id)
                {
                    _cmbMethod.SelectedIndex = i;
                    return;
                }
            }
            _cmbMethod.SelectedIndex = 0;
        }

        private static GroupBox MakeGroup(string title) => new GroupBox
        {
            Text = title,
            Dock = DockStyle.Top,
            AutoSize = true,
            ForeColor = Color.FromArgb(251, 198, 92),
            Padding = new Padding(6, 10, 6, 8),
            Margin = new Padding(0, 0, 0, 12)
        };

        private static Label MakeLabel(string text) => new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = Color.FromArgb(226, 234, 248),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Padding = new Padding(0, 5, 0, 5)
        };

        private static CheckBox MakeCheck(string text, bool isChecked) => new CheckBox
        {
            Text = text,
            Checked = isChecked,
            AutoSize = true,
            ForeColor = Color.FromArgb(240, 245, 255),
            Padding = new Padding(0, 4, 0, 4)
        };

        private static TextBox MakeTextBox(string text) => new TextBox
        {
            Text = text,
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(28, 38, 62),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };

        private static NumericUpDown MakeDecimal(decimal min, decimal max, decimal val, int places, int width) => new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            DecimalPlaces = places,
            Value = Math.Max(min, Math.Min(max, val)),
            Width = width,
            BackColor = Color.FromArgb(28, 38, 62),
            ForeColor = Color.White
        };

        private static Button MakeButton(string text, Color bg) => new Button
        {
            Text = text,
            BackColor = bg,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Height = 34,
            Cursor = Cursors.Hand,
            FlatAppearance = { BorderSize = 0 }
        };

        private sealed class MethodItem
        {
            public int Id { get; }
            public string Title { get; }
            public MethodItem(int id, string title) { Id = id; Title = title; }
            public override string ToString() => Title;
        }

        private sealed class LangItem
        {
            public string Code { get; }
            public string Title { get; }
            public LangItem(string code, string title) { Code = code; Title = title; }
            public override string ToString() => Title;
        }
    }
}
