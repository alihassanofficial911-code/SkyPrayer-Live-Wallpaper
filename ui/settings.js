(function () {
    'use strict';

    const PREVIEW_BUTTONS = [
        { key: null,             ar: 'الوضع الحقيقي',  en: 'Live Real-Time' },
        { key: 'morning',        ar: 'الصباح',         en: 'Morning' },
        { key: 'sunset',         ar: 'الغروب',         en: 'Sunset' },
        { key: 'night-full',     ar: 'ليل وبدر',       en: 'Full Moon' },
        { key: 'night-crescent', ar: 'هلال',           en: 'Crescent' },
        { key: 'cloudy',         ar: 'غائم',           en: 'Cloudy' },
        { key: 'rain',           ar: 'مطر',            en: 'Rain' },
        { key: 'iqama-preview',  ar: 'معاينة الإقامة', en: 'Iqama Preview', cls: 'iqama' }
    ];

    const STR = {
        ar: {
            titleMain: 'إعدادات SkyPrayer',
            titleSub: 'خلفية السماء ومواقيت الصلاة الحية',
            secLocTitle: 'الموقع والمدينة',
            lblAutoLoc: 'تحديد الموقع تلقائياً عبر ويندوز (Wi-Fi / GPS)',
            hintAutoLoc: 'يتجاهل موقع IP غير الدقيق ويستخدم موقع ويندوز الحقيقي.',
            btnDetectWin: 'تحديث عبر ويندوز',
            btnOpenWinLoc: 'فتح إعدادات الموقع في ويندوز',
            placeholderSearch: 'ابحث عن مدينة (مثلاً: القاهرة، الإسكندرية، الرياض)...',
            btnSearchCity: 'بحث',
            lblCityName: 'اسم المدينة المعروض',
            lblLat: 'خط العرض (Lat)',
            lblLon: 'خط الطول (Lon)',
            secPrayerTitle: 'مواقيت الصلاة والإشعارات',
            lblMethod: 'طريقة حساب المواقيت',
            lblHijri: 'تعديل التاريخ الهجري (± يوم)',
            lblNotifyAdhan: 'إشعار عند دخول وقت الأذان',
            hintNotifyAdhan: 'يعرض إشعار ويندوز يتضمن الوقت المتبقي على الإقامة.',
            lblNotifyBefore: 'تذكير قبل الصلاة (بالدقائق)',
            hintNotifyBefore: 'ضع 0 لإيقاف التذكير المسبق.',
            secIqamaTitle: 'عدّاد الإقامة بعد الأذان',
            lblNoSunriseIqama: 'الشروق بدون إقامة',
            lblEnableIqama: 'تفعيل عدّاد الإقامة بعد الأذان',
            lblNotifyIqama: 'إشعار عند دخول وقت الإقامة',
            lblIqFajr: 'الفجر',
            lblIqDhuhr: 'الظهر',
            lblIqAsr: 'العصر',
            lblIqMaghrib: 'المغرب',
            lblIqIsha: 'العشاء',
            secDisplayTitle: 'العرض والأداء والمعاينة المباشرة',
            lblLang: 'لغة الواجهة',
            lblOpacity: 'شفافية اللوحة',
            lblStartWin: 'التشغيل تلقائياً مع ويندوز',
            lblAutoPause: 'الإيقاف التلقائي الذكي (0% GPU مع الألعاب والبرامج)',
            lblMultiMon: 'تمديد الخلفية على الشاشات المتعددة',
            lblPreviewTitle: 'معاينة فورية على سطح المكتب',
            lblPreviewHint: 'اضغط "الوضع الحقيقي" للعودة',
            btnSave: 'حفظ وتطبيق',
            btnCancel: 'إلغاء',
            savedMsg: 'تم حفظ الإعدادات وتطبيقها بنجاح!',
            searching: 'جاري البحث عن المدينة...',
            detecting: 'جاري تحديد الموقع عبر ويندوز...',
            noResults: 'لم يتم العثور على نتائج.',
            invalidCoords: 'قيم خط العرض أو الطول غير صالحة.'
        },
        en: {
            titleMain: 'SkyPrayer Settings',
            titleSub: 'Live 3D Sky & Prayer Times Wallpaper',
            secLocTitle: 'Location & City',
            lblAutoLoc: 'Auto-detect exact location (Windows Wi-Fi / GPS)',
            hintAutoLoc: 'Ignores inaccurate cellular IP and uses Windows Location.',
            btnDetectWin: 'Detect via Windows',
            btnOpenWinLoc: 'Open Windows Location Settings',
            placeholderSearch: 'Search city (e.g. Cairo, Alexandria, Riyadh)...',
            btnSearchCity: 'Search',
            lblCityName: 'Display City Name',
            lblLat: 'Latitude',
            lblLon: 'Longitude',
            secPrayerTitle: 'Prayer Times & Notifications',
            lblMethod: 'Calculation Method',
            lblHijri: 'Hijri Date Offset (± days)',
            lblNotifyAdhan: 'Notify at Adhan time',
            hintNotifyAdhan: 'Shows a Windows toast including remaining Iqama time.',
            lblNotifyBefore: 'Pre-prayer reminder (minutes)',
            hintNotifyBefore: 'Set to 0 to disable pre-prayer reminder.',
            secIqamaTitle: 'Post-Adhan Iqama Countdown',
            lblNoSunriseIqama: 'Sunrise has no Iqama',
            lblEnableIqama: 'Enable Iqama countdown after Adhan',
            lblNotifyIqama: 'Notify at Iqama time',
            lblIqFajr: 'Fajr',
            lblIqDhuhr: 'Dhuhr',
            lblIqAsr: 'Asr',
            lblIqMaghrib: 'Maghrib',
            lblIqIsha: 'Isha',
            secDisplayTitle: 'Display, Performance & Live Preview',
            lblLang: 'Interface Language',
            lblOpacity: 'HUD Opacity',
            lblStartWin: 'Start automatically with Windows',
            lblAutoPause: 'Smart Auto-Pause (0% GPU in games/apps)',
            lblMultiMon: 'Span across multiple monitors',
            lblPreviewTitle: 'Instant Desktop Preview',
            lblPreviewHint: 'Click "Live Real-Time" to return',
            btnSave: 'Save & Apply',
            btnCancel: 'Cancel',
            savedMsg: 'Settings saved & applied!',
            searching: 'Searching city...',
            detecting: 'Querying Windows Location...',
            noResults: 'No results found.',
            invalidCoords: 'Invalid latitude/longitude values.'
        }
    };

    let currentLang = 'ar';
    let currentPreview = null;
    let lastCountryCode = 'EG';
    let methodsCache = [];
    let searchResults = [];

    const $ = (id) => document.getElementById(id);

    function post(msg) {
        if (window.chrome && window.chrome.webview) {
            window.chrome.webview.postMessage(JSON.stringify(msg));
        }
    }

    function setToast(text, kind) {
        const el = $('toastMsg');
        el.textContent = text || '';
        el.className = 'toast' + (kind ? ' ' + kind : '');
    }

    function applyLocale(lang) {
        currentLang = lang === 'en' ? 'en' : 'ar';
        const isEn = currentLang === 'en';
        const s = STR[currentLang];

        document.documentElement.lang = currentLang;
        document.documentElement.dir = isEn ? 'ltr' : 'rtl';
        document.title = s.titleMain;

        for (const [id, val] of Object.entries(s)) {
            if (id === 'placeholderSearch' || ['savedMsg', 'searching', 'detecting', 'noResults', 'invalidCoords'].includes(id)) continue;
            const node = $(id);
            if (node) node.textContent = val;
        }
        $('txtCitySearch').placeholder = s.placeholderSearch;

        renderMethods($('selMethod').value);
        renderPreviewButtons();
    }

    function renderMethods(selectedId) {
        const sel = $('selMethod');
        const keep = selectedId || sel.value;
        sel.innerHTML = '';
        for (const m of methodsCache) {
            const opt = document.createElement('option');
            opt.value = String(m.id);
            opt.textContent = currentLang === 'en' ? m.nameEn : m.nameAr;
            sel.appendChild(opt);
        }
        if (keep) sel.value = String(keep);
    }

    function renderPreviewButtons() {
        const box = $('previewPills');
        box.innerHTML = '';
        for (const p of PREVIEW_BUTTONS) {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'pill-btn' + (p.cls ? ' ' + p.cls : '') + (p.key === currentPreview ? ' active' : '');
            btn.textContent = currentLang === 'en' ? p.en : p.ar;
            btn.addEventListener('click', () => {
                currentPreview = p.key;
                renderPreviewButtons();
                post({ type: 'previewScene', preset: p.key });
                setToast(currentLang === 'en'
                    ? (p.key ? `Preview active: ${p.en}` : 'Returned to live sky.')
                    : (p.key ? `المعاينة مفعلة: ${p.ar}` : 'تمت العودة للوضع الحقيقي.'), '');
            });
            box.appendChild(btn);
        }
    }

    function syncManualLocationState() {
        const manual = !$('chkAutoLoc').checked;
        ['txtCitySearch', 'btnSearchCity', 'selCityResults', 'txtCityName', 'txtLat', 'txtLon'].forEach(id => {
            $(id).disabled = !manual;
        });
    }

    function syncIqamaState() {
        const on = $('chkEnableIqama').checked;
        $('chkNotifyIqama').disabled = !on;
        $('iqamaGrid').classList.toggle('disabled', !on);
        ['numIqFajr', 'numIqDhuhr', 'numIqAsr', 'numIqMaghrib', 'numIqIsha'].forEach(id => {
            $(id).disabled = !on;
        });
        document.querySelectorAll('#iqamaGrid .step-btn').forEach(b => { b.disabled = !on; });
    }

    function clampNum(input) {
        const min = Number(input.min);
        const max = Number(input.max);
        let v = Math.round(Number(input.value));
        if (!Number.isFinite(v)) v = min;
        v = Math.max(min, Math.min(max, v));
        input.value = String(v);
        return v;
    }

    function handleIncoming(raw) {
        const msg = typeof raw === 'string' ? JSON.parse(raw) : raw;
        if (!msg || !msg.type) return;

        if (msg.type === 'init') {
            const st = msg.settings;
            methodsCache = msg.methods || [];
            currentPreview = msg.currentPreview ?? null;
            lastCountryCode = st.lastCountryCode || 'EG';

            $('chkAutoLoc').checked = !!st.autoDetectLocation;
            $('txtCityName').value = st.cityName || '';
            $('txtLat').value = Number(st.latitude).toFixed(4);
            $('txtLon').value = Number(st.longitude).toFixed(4);
            $('headerLocPill').textContent = st.cityName || '--';

            const badge = $('locSourceBadge');
            badge.textContent = msg.locationSourceLabel || '--';
            badge.classList.toggle('warn', msg.locationStatus === 'Denied' || msg.locationStatus === 'RejectedIpSource');
            $('btnOpenWinLoc').hidden = msg.locationStatus !== 'Denied';

            $('numHijriOffset').value = String(st.hijriDayOffset ?? 0);
            $('chkNotifyAdhan').checked = !!st.notifyAtPrayerTime;
            $('numNotifyBefore').value = String(st.notifyBeforeMinutes ?? 10);

            $('chkEnableIqama').checked = !!st.enableIqamaCountdown;
            $('chkNotifyIqama').checked = !!st.notifyAtIqama;
            $('numIqFajr').value = String(st.iqamaFajrMinutes ?? 20);
            $('numIqDhuhr').value = String(st.iqamaDhuhrMinutes ?? 15);
            $('numIqAsr').value = String(st.iqamaAsrMinutes ?? 15);
            $('numIqMaghrib').value = String(st.iqamaMaghribMinutes ?? 10);
            $('numIqIsha').value = String(st.iqamaIshaMinutes ?? 15);

            $('selLang').value = st.language === 'en' ? 'en' : 'ar';
            const op = Math.round((st.hudOpacity ?? 0.85) * 100);
            $('rngOpacity').value = String(op);
            $('opacityPct').textContent = `${op}%`;

            $('chkStartWin').checked = !!st.startWithWindows;
            $('chkAutoPause').checked = !!st.autoPauseEnabled;
            $('chkMultiMon').checked = !!st.multiMonitorSpan;

            applyLocale(st.language);
            renderMethods(String(st.calculationMethod ?? 5));
            syncManualLocationState();
            syncIqamaState();
        } else if (msg.type === 'locationDetected') {
            $('btnDetectWin').disabled = false;
            const badge = $('locSourceBadge');
            $('btnOpenWinLoc').hidden = msg.status !== 'Denied';
            badge.textContent = msg.label || '--';
            badge.classList.toggle('warn', msg.status !== 'Allowed');

            if (msg.status === 'Allowed' && msg.location) {
                $('txtCityName').value = msg.location.displayName;
                $('txtLat').value = Number(msg.location.latitude).toFixed(4);
                $('txtLon').value = Number(msg.location.longitude).toFixed(4);
                $('headerLocPill').textContent = msg.location.displayName;
                lastCountryCode = msg.location.countryCode || lastCountryCode;
                setToast(msg.location.displayName, 'success');
            } else {
                setToast(msg.message || '', 'error');
            }
        } else if (msg.type === 'cityResults') {
            $('btnSearchCity').disabled = false;
            searchResults = msg.results || [];
            const sel = $('selCityResults');
            sel.innerHTML = '';
            if (searchResults.length === 0) {
                sel.hidden = true;
                setToast(STR[currentLang].noResults, 'error');
                return;
            }
            searchResults.forEach((r, idx) => {
                const opt = document.createElement('option');
                opt.value = String(idx);
                opt.textContent = `${r.displayName} (${Number(r.latitude).toFixed(2)}, ${Number(r.longitude).toFixed(2)})`;
                sel.appendChild(opt);
            });
            sel.hidden = false;
            applySelectedSearchResult(0);
            setToast('', '');
        } else if (msg.type === 'saved') {
            $('headerLocPill').textContent = $('txtCityName').value.trim() || '--';
            setToast(STR[currentLang].savedMsg, 'success');
        } else if (msg.type === 'error') {
            setToast(msg.message || 'Error', 'error');
        }
    }

    function applySelectedSearchResult(idx) {
        const item = searchResults[idx];
        if (!item) return;
        $('txtCityName').value = item.displayName;
        $('txtLat').value = Number(item.latitude).toFixed(4);
        $('txtLon').value = Number(item.longitude).toFixed(4);
        lastCountryCode = item.countryCode || lastCountryCode;
    }

    // Bind events
    $('chkAutoLoc').addEventListener('change', syncManualLocationState);
    $('chkEnableIqama').addEventListener('change', syncIqamaState);

    $('selLang').addEventListener('change', (e) => applyLocale(e.target.value));

    $('rngOpacity').addEventListener('input', (e) => {
        $('opacityPct').textContent = `${e.target.value}%`;
    });

    $('btnDetectWin').addEventListener('click', () => {
        $('btnDetectWin').disabled = true;
        setToast(STR[currentLang].detecting, '');
        post({ type: 'detectLocation', lang: currentLang });
    });

    $('btnOpenWinLoc').addEventListener('click', () => {
        post({ type: 'openWindowsLocationSettings' });
    });

    $('btnSearchCity').addEventListener('click', () => {
        const q = $('txtCitySearch').value.trim();
        if (!q) return;
        $('btnSearchCity').disabled = true;
        setToast(STR[currentLang].searching, '');
        post({ type: 'searchCity', query: q, lang: currentLang });
    });

    $('txtCitySearch').addEventListener('keydown', (e) => {
        if (e.key === 'Enter') $('btnSearchCity').click();
    });

    $('selCityResults').addEventListener('change', (e) => {
        applySelectedSearchResult(Number(e.target.value));
    });

    const stepMap = {
        hijriOffset: 'numHijriOffset',
        notifyBefore: 'numNotifyBefore',
        iqFajr: 'numIqFajr',
        iqDhuhr: 'numIqDhuhr',
        iqAsr: 'numIqAsr',
        iqMaghrib: 'numIqMaghrib',
        iqIsha: 'numIqIsha'
    };

    document.querySelectorAll('.step-btn').forEach(btn => {
        btn.addEventListener('click', () => {
            const input = $(stepMap[btn.dataset.step]);
            if (!input || input.disabled) return;
            input.value = String(Number(input.value) + Number(btn.dataset.delta));
            clampNum(input);
        });
    });

    $('btnSave').addEventListener('click', () => {
        const lat = Number($('txtLat').value);
        const lon = Number($('txtLon').value);
        if (!Number.isFinite(lat) || !Number.isFinite(lon)) {
            setToast(STR[currentLang].invalidCoords, 'error');
            return;
        }
        post({
            type: 'saveSettings',
            settings: {
                autoDetectLocation: $('chkAutoLoc').checked,
                cityName: $('txtCityName').value.trim(),
                latitude: lat,
                longitude: lon,
                lastCountryCode,
                calculationMethod: Number($('selMethod').value) || 5,
                hijriDayOffset: clampNum($('numHijriOffset')),
                notifyAtPrayerTime: $('chkNotifyAdhan').checked,
                notifyBeforeMinutes: clampNum($('numNotifyBefore')),
                enableIqamaCountdown: $('chkEnableIqama').checked,
                notifyAtIqama: $('chkNotifyIqama').checked,
                iqamaFajrMinutes: clampNum($('numIqFajr')),
                iqamaDhuhrMinutes: clampNum($('numIqDhuhr')),
                iqamaAsrMinutes: clampNum($('numIqAsr')),
                iqamaMaghribMinutes: clampNum($('numIqMaghrib')),
                iqamaIshaMinutes: clampNum($('numIqIsha')),
                language: $('selLang').value === 'en' ? 'en' : 'ar',
                hudOpacity: Number($('rngOpacity').value) / 100,
                startWithWindows: $('chkStartWin').checked,
                autoPauseEnabled: $('chkAutoPause').checked,
                multiMonitorSpan: $('chkMultiMon').checked
            }
        });
    });

    $('btnCancel').addEventListener('click', () => post({ type: 'close' }));

    if (window.chrome && window.chrome.webview) {
        window.chrome.webview.addEventListener('message', (evt) => {
            try { handleIncoming(evt.data); } catch (e) { /* ignore */ }
        });
        post({ type: 'loadSettings' });
    }
})();
