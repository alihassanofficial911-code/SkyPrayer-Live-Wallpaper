import SkyEngine from './sky-engine.js';

(function () {
    'use strict';

    const PREVIEW_PRESETS = {
        'fajr':           { labelAr: 'معاينة: الفجر',            labelEn: 'Preview: Fajr Dawn',          sunAltDeg: -7.5, sunAzDeg: 115, cloudCover: 14, cloudCoverLow: 0,  cloudCoverMid: 0,  cloudCoverHigh: 18, visibility: 18000, weatherCode: 0,   windSpeed: 6,  moonVisible: true,  moonAltDeg: 36, moonAzDeg: 205, moonFraction: 0.24, moonPhase: 0.80, moonAngle: 0.35 },
        'morning':        { labelAr: 'معاينة: صباح مشرق',        labelEn: 'Preview: Clear Morning',      sunAltDeg: 28,   sunAzDeg: 150, cloudCover: 6,  cloudCoverLow: 0,  cloudCoverMid: 0,  cloudCoverHigh: 4,  visibility: 24000, weatherCode: 0,   windSpeed: 8,  moonVisible: false },
        'sunset':         { labelAr: 'معاينة: غروب ذهبي',        labelEn: 'Preview: Golden Sunset',      sunAltDeg: 2.0,  sunAzDeg: 235, cloudCover: 34, cloudCoverLow: 10, cloudCoverMid: 28, cloudCoverHigh: 42, visibility: 16000, weatherCode: 2,   windSpeed: 10, moonVisible: false },
        'cloudy':         { labelAr: 'معاينة: غائم جزئياً',      labelEn: 'Preview: Partly Cloudy',      sunAltDeg: 22,   sunAzDeg: 168, cloudCover: 56, cloudCoverLow: 32, cloudCoverMid: 48, cloudCoverHigh: 40, visibility: 18000, weatherCode: 2,   windSpeed: 12, moonVisible: false },
        'night-full':     { labelAr: 'معاينة: ليل مع بدر كامل',  labelEn: 'Preview: Night + Full Moon',  sunAltDeg: -22,  sunAzDeg: 0,   cloudCover: 4,  cloudCoverLow: 0,  cloudCoverMid: 0,  cloudCoverHigh: 2,  visibility: 24000, weatherCode: 0,   windSpeed: 5,  moonVisible: true,  moonAltDeg: 44, moonAzDeg: 180, moonFraction: 0.99, moonPhase: 0.50, moonAngle: 0 },
        'night-crescent': { labelAr: 'معاينة: ليل مع هلال',      labelEn: 'Preview: Night + Crescent',   sunAltDeg: -20,  sunAzDeg: 0,   cloudCover: 5,  cloudCoverLow: 0,  cloudCoverMid: 0,  cloudCoverHigh: 3,  visibility: 24000, weatherCode: 0,   windSpeed: 5,  moonVisible: true,  moonAltDeg: 34, moonAzDeg: 160, moonFraction: 0.14, moonPhase: 0.12, moonAngle: -0.35 },
        'night-nomoon':   { labelAr: 'معاينة: ليل بدون قمر',     labelEn: 'Preview: Night No Moon',      sunAltDeg: -24,  sunAzDeg: 0,   cloudCover: 2,  cloudCoverLow: 0,  cloudCoverMid: 0,  cloudCoverHigh: 0,  visibility: 24000, weatherCode: 0,   windSpeed: 4,  moonVisible: false, moonFraction: 0.01, moonPhase: 0.0 },
        'rain':           { labelAr: 'معاينة: أمطار وغيوم',      labelEn: 'Preview: Rain & Clouds',      sunAltDeg: 14,   sunAzDeg: 175, cloudCover: 92, cloudCoverLow: 88, cloudCoverMid: 78, cloudCoverHigh: 60, visibility: 3200,  weatherCode: 63,  windSpeed: 22, rain: 2.5, precipitation: 2.5, moonVisible: false },
        'thunder':        { labelAr: 'معاينة: عاصفة رعدية',      labelEn: 'Preview: Thunderstorm',       sunAltDeg: -6,   sunAzDeg: 210, cloudCover: 98, cloudCoverLow: 95, cloudCoverMid: 90, cloudCoverHigh: 75, visibility: 2200,  weatherCode: 95,  windSpeed: 32, rain: 6.0, precipitation: 6.0, moonVisible: false },
        'fog':            { labelAr: 'معاينة: ضباب صباحي',       labelEn: 'Preview: Morning Fog',        sunAltDeg: 8,    sunAzDeg: 145, cloudCover: 78, cloudCoverLow: 70, cloudCoverMid: 25, cloudCoverHigh: 0,  visibility: 850,   weatherCode: 45,  windSpeed: 4,  moonVisible: false },
        'dust':           { labelAr: 'معاينة: أجواء مغبرة',      labelEn: 'Preview: Dust / Sand Haze',   sunAltDeg: 18,   sunAzDeg: 195, cloudCover: 20, cloudCoverLow: 0,  cloudCoverMid: 15, cloudCoverHigh: 20, visibility: 1800,  weatherCode: 999, windSpeed: 36, moonVisible: false }
    };

    const PRAYERS = [
        { key: 'Fajr',    ar: 'الفجر',   en: 'Fajr',    icon: 'fajr' },
        { key: 'Sunrise', ar: 'الشروق',  en: 'Sunrise', icon: 'sunrise' },
        { key: 'Dhuhr',   ar: 'الظهر',   en: 'Dhuhr',   icon: 'dhuhr' },
        { key: 'Asr',     ar: 'العصر',   en: 'Asr',     icon: 'asr' },
        { key: 'Maghrib', ar: 'المغرب',  en: 'Maghrib', icon: 'maghrib' },
        { key: 'Isha',    ar: 'العشاء',  en: 'Isha',    icon: 'isha' }
    ];

    function getWmoLabel(code, lang) {
        const isEn = lang === 'en';
        const map = {
            0: isEn ? 'Clear Sky' : 'سماء صافية',
            1: isEn ? 'Mainly Clear' : 'صافية غالباً',
            2: isEn ? 'Partly Cloudy' : 'غائم جزئياً',
            3: isEn ? 'Overcast' : 'غائم كلياً',
            45: isEn ? 'Fog' : 'ضباب',
            48: isEn ? 'Rime Fog' : 'ضباب متجمد',
            51: isEn ? 'Light Drizzle' : 'رذاذ خفيف',
            53: isEn ? 'Drizzle' : 'رذاذ متوسط',
            55: isEn ? 'Heavy Drizzle' : 'رذاذ كثيف',
            61: isEn ? 'Light Rain' : 'أمطار خفيفة',
            63: isEn ? 'Moderate Rain' : 'أمطار متوسطة',
            65: isEn ? 'Heavy Rain' : 'أمطار غزيرة',
            71: isEn ? 'Light Snow' : 'ثلوج خفيفة',
            73: isEn ? 'Snowfall' : 'تساقط ثلوج',
            75: isEn ? 'Heavy Snow' : 'ثلوج غزيرة',
            80: isEn ? 'Rain Showers' : 'زخات مطر',
            81: isEn ? 'Moderate Showers' : 'زخات مطر متوسطة',
            82: isEn ? 'Heavy Showers' : 'زخات مطر غزيرة',
            95: isEn ? 'Thunderstorm' : 'عاصفة رعدية',
            96: isEn ? 'Thunderstorm & Hail' : 'عاصفة رعدية وبَرَد',
            99: isEn ? 'Severe Storm' : 'عاصفة شديدة',
            999: isEn ? 'Dust / Sand Haze' : 'عوالق ترابية'
        };
        return map[code] || (isEn ? 'Partly Cloudy' : 'غائم جزئياً');
    }

    function weatherSvg(code, isDay) {
        if (code >= 95 && code < 999) {
            return `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M17.5 19H7a4 4 0 0 1-.8-7.92A5.5 5.5 0 0 1 16.9 9.5a3.5 3.5 0 0 1 .6 9.5Z"/><path d="M13 13l-2 4h3l-2 4" stroke="#facc15"/></svg>`;
        }
        if ((code >= 51 && code <= 67) || (code >= 80 && code <= 82)) {
            return `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M17.5 15H7a4 4 0 0 1-.8-7.92A5.5 5.5 0 0 1 16.9 5.5a3.5 3.5 0 0 1 .6 9.5Z"/><path d="M8 18l-1 3M12 18l-1 3M16 18l-1 3" stroke="#38bdf8"/></svg>`;
        }
        if (code === 45 || code === 48) {
            return `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"><path d="M4 10h16M6 14h12M8 18h8"/></svg>`;
        }
        if (code === 999) {
            return `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"><path d="M3 9h13a2.5 2.5 0 1 0-2.5-2.5M3 13h16a2 2 0 1 1-2 2M3 17h9"/></svg>`;
        }
        if (code === 3) {
            return `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M17.5 18H7a4 4 0 0 1-.8-7.92A5.5 5.5 0 0 1 16.9 8.5a3.5 3.5 0 0 1 .6 9.5Z"/></svg>`;
        }
        if (code === 2 || code === 1) {
            return isDay
                ? `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="15" cy="8" r="3" stroke="#fbbf24"/><path d="M15 2v1M20.5 8H22M18.9 4.1l.7-.7"/><path d="M16.5 19H7a4 4 0 0 1-.8-7.92A5 5 0 0 1 16 11a3 3 0 0 1 .5 8Z"/></svg>`
                : `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M16.5 19H7a4 4 0 0 1-.8-7.92A5 5 0 0 1 16 11a3 3 0 0 1 .5 8Z"/><path d="M18 4a4 4 0 0 0 3 3.8A4.2 4.2 0 1 1 18 4Z" stroke="#cbd5e1"/></svg>`;
        }
        return isDay
            ? `<svg viewBox="0 0 24 24" fill="none" stroke="#fbbf24" stroke-width="1.8" stroke-linecap="round"><circle cx="12" cy="12" r="4.5"/><path d="M12 2.5v2M12 19.5v2M2.5 12h2M19.5 12h2M5.3 5.3l1.4 1.4M17.3 17.3l1.4 1.4M18.7 5.3l-1.4 1.4M6.7 17.3l-1.4 1.4"/></svg>`
            : `<svg viewBox="0 0 24 24" fill="none" stroke="#e2e8f0" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M20.2 14.4A8.5 8.5 0 0 1 9.6 3.8a8.5 8.5 0 1 0 10.6 10.6Z"/></svg>`;
    }

    let appData = {
        lang: 'ar',
        hudOpacity: 0.85,
        cityName: 'القاهرة، مصر',
        latitude: 30.0444,
        longitude: 31.2357,
        hijriDayOffset: 0,
        weatherFetchedAtUtc: null,
        isOffline: false,
        weather: null,
        prayerCalendars: [],
        previewPreset: null,
        iqama: { enabled: true, fajr: 20, dhuhr: 15, asr: 15, maghrib: 10, isha: 15 }
    };

    let currentTheme = 'theme-night';
    let lastMoonText = '';
    let tickTimer = null;
    let isPaused = false;
    let iqamaPreviewStartedAtMs = null;

    const el = {
        root: document.documentElement,
        body: document.body,
        hudContainer: document.getElementById('hudContainer'),
        clockTime: document.getElementById('clockTime'),
        clockPeriod: document.getElementById('clockPeriod'),
        hijriDate: document.getElementById('hijriDate'),
        gregDate: document.getElementById('gregDate'),
        locationName: document.getElementById('locationName'),
        statusBadge: document.getElementById('statusBadge'),
        moonPhaseTag: document.getElementById('moonPhaseTag'),
        weatherIcon: document.getElementById('weatherIcon'),
        tempCurrent: document.getElementById('tempCurrent'),
        weatherDesc: document.getElementById('weatherDesc'),
        feelsLike: document.getElementById('feelsLike'),
        humidity: document.getElementById('humidity'),
        windSpeed: document.getElementById('windSpeed'),
        hourlyStrip: document.getElementById('hourlyStrip'),
        weatherSyncFooter: document.getElementById('weatherSyncFooter'),
        prayerCard: document.querySelector('.prayer-card'),
        prayerTitle: document.getElementById('prayerTitle'),
        nextPrayerLabel: document.getElementById('nextPrayerLabel'),
        nextPrayerName: document.getElementById('nextPrayerName'),
        countdownTimer: document.getElementById('countdownTimer'),
        prayerProgressBar: document.getElementById('prayerProgressBar'),
        prayerList: document.getElementById('prayerList')
    };

    function pad2(n) {
        return n < 10 ? '0' + n : '' + n;
    }

    function format12h(hours, minutes, lang) {
        const isPm = hours >= 12;
        const h12 = hours % 12 || 12;
        const period = lang === 'en' ? (isPm ? 'PM' : 'AM') : (isPm ? 'م' : 'ص');
        return { text: `${h12}:${pad2(minutes)}`, period };
    }

    function formatPrayerTime(hhmm, lang) {
        if (!hhmm) return '--:--';
        const parts = hhmm.split(':');
        if (parts.length < 2) return hhmm;
        const h = parseInt(parts[0], 10);
        const m = parseInt(parts[1], 10);
        if (Number.isNaN(h) || Number.isNaN(m)) return hhmm;
        const f = format12h(h, m, lang);
        return `${f.text} ${f.period}`;
    }

    function findDaySchedule(date) {
        const iso = `${date.getFullYear()}-${pad2(date.getMonth() + 1)}-${pad2(date.getDate())}`;
        for (const cal of (appData.prayerCalendars || [])) {
            const match = (cal.days || []).find(d => d.gregorianDate === iso);
            if (match) return match;
        }
        return null;
    }

    function parseTimeOnDate(date, hhmm) {
        if (!hhmm) return null;
        const parts = hhmm.split(' ')[0].split(':');
        if (parts.length < 2) return null;
        const h = parseInt(parts[0], 10);
        const m = parseInt(parts[1], 10);
        if (Number.isNaN(h) || Number.isNaN(m)) return null;
        return new Date(date.getFullYear(), date.month !== undefined ? date.month : date.getMonth(), date.getDate(), h, m, 0, 0);
    }

    function updateClockAndDates(now) {
        const lang = appData.lang;
        const isEn = lang === 'en';
        const f = format12h(now.getHours(), now.getMinutes(), lang);
        el.clockTime.textContent = f.text;
        el.clockPeriod.textContent = f.period;
        el.locationName.textContent = appData.cityName || (isEn ? 'Cairo, Egypt' : 'القاهرة، مصر');

        const gregFmt = new Intl.DateTimeFormat(isEn ? 'en-US' : 'ar-EG', {
            weekday: 'long',
            day: 'numeric',
            month: 'long',
            year: 'numeric'
        });
        el.gregDate.textContent = gregFmt.format(now);

        const offset = Math.max(-2, Math.min(2, appData.hijriDayOffset || 0));
        const shiftedDate = new Date(now.getFullYear(), now.getMonth(), now.getDate() + offset);
        const shiftedSched = offset === 0 ? findDaySchedule(now) : findDaySchedule(shiftedDate);
        const today = findDaySchedule(now);

        if (shiftedSched && shiftedSched.hijriDay) {
            el.hijriDate.textContent = isEn
                ? `${shiftedSched.hijriDay} ${shiftedSched.hijriMonthEn} ${shiftedSched.hijriYear} AH`
                : `${shiftedSched.hijriDay} ${shiftedSched.hijriMonthAr} ${shiftedSched.hijriYear} هـ`;
        } else if (today && today.hijriDay) {
            const adj = Math.max(1, Math.min(30, parseInt(today.hijriDay, 10) + offset));
            el.hijriDate.textContent = isEn
                ? `${adj} ${today.hijriMonthEn} ${today.hijriYear} AH`
                : `${adj} ${today.hijriMonthAr} ${today.hijriYear} هـ`;
        } else {
            el.hijriDate.textContent = '';
        }

        // Badge strictly for Preview mode (never show distracting red offline badge on Clock card)
        const preset = appData.previewPreset ? PREVIEW_PRESETS[appData.previewPreset] : null;
        if (appData.previewPreset === 'iqama-preview') {
            el.statusBadge.textContent = isEn ? 'Preview: Iqama Countdown' : 'معاينة: عدّاد الإقامة';
            el.statusBadge.className = 'status-badge preview';
            el.statusBadge.hidden = false;
        } else if (preset) {
            el.statusBadge.textContent = isEn ? preset.labelEn : preset.labelAr;
            el.statusBadge.className = 'status-badge preview';
            el.statusBadge.hidden = false;
        } else {
            el.statusBadge.hidden = true;
        }

        if (lastMoonText) {
            el.moonPhaseTag.textContent = lastMoonText;
            el.moonPhaseTag.hidden = false;
        } else {
            el.moonPhaseTag.hidden = true;
        }
    }

    function updateWeatherUI(now) {
        const lang = appData.lang;
        const isEn = lang === 'en';
        const w = appData.weather;
        const preset = appData.previewPreset ? PREVIEW_PRESETS[appData.previewPreset] : null;

        if (!w || !w.current) {
            el.tempCurrent.textContent = '--°';
            el.weatherDesc.textContent = isEn ? 'Loading weather...' : 'جاري تحميل الطقس...';
            return;
        }

        const cur = w.current;
        const effCode = preset ? preset.weatherCode : cur.weatherCode;
        const effIsDay = preset ? (preset.sunAltDeg > 0 ? 1 : 0) : cur.isDay;

        el.weatherIcon.innerHTML = weatherSvg(effCode, effIsDay === 1);
        el.tempCurrent.textContent = `${Math.round(cur.temperature)}°`;
        el.weatherDesc.textContent = getWmoLabel(effCode, lang);
        el.feelsLike.textContent = isEn
            ? `Feels like ${Math.round(cur.apparentTemperature)}°`
            : `المحسوسة ${Math.round(cur.apparentTemperature)}°`;
        el.humidity.textContent = `${isEn ? 'Humidity' : 'الرطوبة'} ${cur.humidity}%`;
        el.windSpeed.textContent = `${isEn ? 'Wind' : 'الرياح'} ${Math.round(cur.windSpeed)} ${isEn ? 'km/h' : 'كم/س'}`;

        // Render next 8 upcoming hours relative to now
        const hourly = w.hourly || [];
        const upcoming = [];
        for (const h of hourly) {
            const dt = new Date(h.time);
            if (!Number.isNaN(dt.getTime()) && dt.getTime() >= now.getTime() - 25 * 60 * 1000) {
                upcoming.push({ dt, data: h });
                if (upcoming.length === 8) break;
            }
        }

        if (upcoming.length === 0) {
            el.hourlyStrip.innerHTML = '';
            return;
        }

        const html = upcoming.map((item, idx) => {
            const lbl = idx === 0
                ? (isEn ? 'Now' : 'الآن')
                : (() => {
                    const f = format12h(item.dt.getHours(), 0, lang);
                    return `${f.text.split(':')[0]} ${f.period}`;
                })();
            const pop = item.data.precipitationProbability || 0;
            const popHtml = pop >= 15 ? `<span class="h-pop">${pop}%</span>` : `<span class="h-pop"></span>`;
            return `<div class="hour-item">
                <span class="h-time">${lbl}</span>
                <span class="h-icon">${weatherSvg(item.data.weatherCode, item.data.isDay === 1)}</span>
                <span class="h-temp">${Math.round(item.data.temperature)}°</span>
                ${popHtml}
            </div>`;
        }).join('');
        el.hourlyStrip.innerHTML = html;

        // Subtle live sync / stale-cache (>= 2h offline) muted footer note
        if (el.weatherSyncFooter) {
            let timeText = '';
            let ageMs = 0;
            const rawUtc = appData.weatherFetchedAtUtc || w.fetchedAtUtc;
            if (rawUtc) {
                const syncDt = new Date(rawUtc);
                if (!Number.isNaN(syncDt.getTime())) {
                    const sf = format12h(syncDt.getHours(), syncDt.getMinutes(), lang);
                    timeText = `${sf.text} ${sf.period}`;
                    ageMs = Math.max(0, now.getTime() - syncDt.getTime());
                }
            }
            const isStaleOffline = appData.isOffline && ageMs >= 2 * 60 * 60 * 1000;
            if (isStaleOffline) {
                el.weatherSyncFooter.textContent = timeText
                    ? (isEn ? `Cached • Last sync: ${timeText}` : `محفوظ • آخر تحديث: ${timeText}`)
                    : (isEn ? 'Cached weather' : 'بيانات محفوظة');
            } else if (timeText) {
                el.weatherSyncFooter.textContent = isEn
                    ? `Last sync: ${timeText}`
                    : `آخر تحديث: ${timeText}`;
            } else {
                el.weatherSyncFooter.textContent = '';
            }
        }
    }

    function getIqamaMinutesForKey(key) {
        const cfg = appData.iqama;
        if (!cfg || !cfg.enabled || key === 'Sunrise') return 0;
        const val = Number(cfg[key.charAt(0).toLowerCase() + key.slice(1)] ?? 0);
        return Number.isFinite(val) ? Math.max(0, Math.min(45, Math.round(val))) : 0;
    }

    function formatCountdown(diffSec, allowShortMmSs) {
        const safe = Math.max(0, Math.floor(diffSec));
        const hh = Math.floor(safe / 3600);
        const mm = Math.floor((safe % 3600) / 60);
        const ss = safe % 60;
        if (allowShortMmSs && hh === 0) {
            return `${pad2(mm)}:${pad2(ss)}`;
        }
        return `${pad2(hh)}:${pad2(mm)}:${pad2(ss)}`;
    }

    function resolveActiveIqama(now, entries) {
        if (appData.previewPreset === 'iqama-preview') {
            if (iqamaPreviewStartedAtMs === null) {
                iqamaPreviewStartedAtMs = now.getTime();
            }
            const totalMs = 15 * 60 * 1000;
            const elapsedStartMs = 8 * 60 * 1000 + 45 * 1000; // Start preview at 06:15 remaining
            const elapsedMs = elapsedStartMs + Math.max(0, now.getTime() - iqamaPreviewStartedAtMs);
            const remMs = totalMs - elapsedMs;
            if (remMs > 0) {
                return {
                    key: 'Asr',
                    ar: 'العصر',
                    en: 'Asr',
                    isNow: false,
                    remainingSec: remMs / 1000,
                    progress: Math.min(1, elapsedMs / totalMs)
                };
            }
            if (remMs > -60 * 1000) {
                return {
                    key: 'Asr',
                    ar: 'العصر',
                    en: 'Asr',
                    isNow: true,
                    remainingSec: 0,
                    progress: 1
                };
            }
            // Loop preview smoothly so the user can keep inspecting it
            iqamaPreviewStartedAtMs = now.getTime();
            return {
                key: 'Asr',
                ar: 'العصر',
                en: 'Asr',
                isNow: false,
                remainingSec: (totalMs - elapsedStartMs) / 1000,
                progress: elapsedStartMs / totalMs
            };
        }

        if (!appData.iqama || !appData.iqama.enabled) return null;
        const nowMs = now.getTime();
        for (const item of entries) {
            if (item.key === 'Sunrise') continue;
            const mins = getIqamaMinutesForKey(item.key);
            if (mins <= 0) continue;

            const adhanMs = item.dt.getTime();
            const iqamaMs = adhanMs + mins * 60 * 1000;
            if (nowMs >= adhanMs && nowMs < iqamaMs) {
                const total = Math.max(1, iqamaMs - adhanMs);
                return {
                    key: item.key,
                    ar: item.ar,
                    en: item.en,
                    isNow: false,
                    remainingSec: (iqamaMs - nowMs) / 1000,
                    progress: Math.max(0, Math.min(1, (nowMs - adhanMs) / total))
                };
            }
            if (nowMs >= iqamaMs && nowMs < iqamaMs + 60 * 1000) {
                return {
                    key: item.key,
                    ar: item.ar,
                    en: item.en,
                    isNow: true,
                    remainingSec: 0,
                    progress: 1
                };
            }
        }
        return null;
    }

    function updatePrayersUI(now) {
        const lang = appData.lang;
        const isEn = lang === 'en';
        el.prayerTitle.textContent = isEn ? 'Prayer Times' : 'مواقيت الصلاة';

        const today = findDaySchedule(now);
        const entries = today
            ? PRAYERS.map(p => ({
                ...p,
                raw: today[p.key.charAt(0).toLowerCase() + p.key.slice(1)] || '',
                dt: parseTimeOnDate(now, today[p.key.charAt(0).toLowerCase() + p.key.slice(1)] || '')
            })).filter(x => x.dt !== null)
            : [];

        const activeIqama = resolveActiveIqama(now, entries);

        if (activeIqama) {
            if (el.prayerCard) {
                el.prayerCard.classList.add('iqama-active');
                el.prayerCard.classList.toggle('iqama-now', activeIqama.isNow);
            }
            if (activeIqama.isNow) {
                el.nextPrayerLabel.textContent = isEn ? 'Iqama Now' : 'وقت الإقامة';
                el.nextPrayerName.textContent = isEn
                    ? `Iqama time for ${activeIqama.en}`
                    : `حان وقت إقامة ${activeIqama.ar}`;
                el.countdownTimer.textContent = '00:00';
                el.prayerProgressBar.style.width = '100%';
            } else {
                el.nextPrayerLabel.textContent = isEn
                    ? `Iqama for ${activeIqama.en} in`
                    : `المتبقي على إقامة ${activeIqama.ar}`;
                el.nextPrayerName.textContent = isEn
                    ? `${activeIqama.en} Iqama`
                    : `إقامة صلاة ${activeIqama.ar}`;
                el.countdownTimer.textContent = formatCountdown(activeIqama.remainingSec, true);
                el.prayerProgressBar.style.width = `${(activeIqama.progress * 100).toFixed(1)}%`;
            }

            if (entries.length > 0) {
                el.prayerList.innerHTML = entries.map(item => {
                    const isIqamaRow = item.key === activeIqama.key;
                    const isPast = item.dt.getTime() <= now.getTime() && !isIqamaRow;
                    return `<div class="prayer-row${isIqamaRow ? ' is-iqama' : ''}${isPast ? ' is-past' : ''}">
                        <span class="p-name">${isEn ? item.en : item.ar}</span>
                        <span class="p-time">${formatPrayerTime(item.raw, lang)}</span>
                    </div>`;
                }).join('');
            }
            return;
        }

        if (el.prayerCard) {
            el.prayerCard.classList.remove('iqama-active', 'iqama-now');
        }
        el.nextPrayerLabel.textContent = isEn ? 'Next Prayer' : 'الصلاة القادمة';

        if (!today) {
            el.nextPrayerName.textContent = '--';
            el.countdownTimer.textContent = '--:--:--';
            el.prayerList.innerHTML = `<div class="prayer-empty">${isEn ? 'Waiting for prayer schedule...' : 'جاري تحميل مواقيت الصلاة...'}</div>`;
            return;
        }

        let next = null;
        let prevDt = null;
        for (let i = 0; i < entries.length; i++) {
            if (entries[i].dt.getTime() > now.getTime()) {
                next = entries[i];
                prevDt = i > 0 ? entries[i - 1].dt : new Date(entries[i].dt.getTime() - 6 * 3600 * 1000);
                break;
            }
        }

        // Roll over to tomorrow's Fajr after Isha
        if (!next && entries.length > 0) {
            const tomorrow = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1);
            const tSched = findDaySchedule(tomorrow) || today;
            const tFajrDt = parseTimeOnDate(tomorrow, tSched.fajr);
            if (tFajrDt) {
                next = { key: 'Fajr', ar: 'الفجر', en: 'Fajr', raw: tSched.fajr, dt: tFajrDt };
                prevDt = entries[entries.length - 1].dt;
            }
        }

        if (next) {
            el.nextPrayerName.textContent = isEn ? next.en : next.ar;
            el.countdownTimer.textContent = formatCountdown((next.dt.getTime() - now.getTime()) / 1000, false);

            if (prevDt) {
                const total = Math.max(1, next.dt.getTime() - prevDt.getTime());
                const done = Math.max(0, Math.min(total, now.getTime() - prevDt.getTime()));
                el.prayerProgressBar.style.width = `${((done / total) * 100).toFixed(1)}%`;
            }
        }

        const listHtml = entries.map(item => {
            const isNext = next && next.key === item.key && (item.dt.getDate() === now.getDate() || item.key === 'Fajr');
            const isPast = item.dt.getTime() <= now.getTime() && !isNext;
            return `<div class="prayer-row${isNext ? ' is-next' : ''}${isPast ? ' is-past' : ''}">
                <span class="p-name">${isEn ? item.en : item.ar}</span>
                <span class="p-time">${formatPrayerTime(item.raw, lang)}</span>
            </div>`;
        }).join('');
        el.prayerList.innerHTML = listHtml;
    }

    function applyLocaleAndOpacity() {
        const isEn = appData.lang === 'en';
        el.root.setAttribute('lang', isEn ? 'en' : 'ar');
        el.root.setAttribute('dir', isEn ? 'ltr' : 'rtl');
        el.root.style.setProperty('--hud-opacity', String(Math.max(0.4, Math.min(1, appData.hudOpacity || 0.85))));
    }

    const engine = SkyEngine || window.SkyEngine;

    function pushToSkyEngine() {
        if (!engine || typeof engine.updateState !== 'function') return;
        const preset = appData.previewPreset ? PREVIEW_PRESETS[appData.previewPreset] : null;
        const cur = (appData.weather && appData.weather.current) || {};
        try {
            engine.updateState({
                lat: appData.latitude,
                lon: appData.longitude,
                cloudCover: preset ? preset.cloudCover : (cur.cloudCover ?? 0),
                cloudCoverLow: preset ? (preset.cloudCoverLow ?? 0) : (cur.cloudCoverLow ?? 0),
                cloudCoverMid: preset ? (preset.cloudCoverMid ?? 0) : (cur.cloudCoverMid ?? 0),
                cloudCoverHigh: preset ? (preset.cloudCoverHigh ?? 0) : (cur.cloudCoverHigh ?? 0),
                visibility: preset ? (preset.visibility ?? 24000) : (cur.visibility ?? 24000),
                precipitation: preset ? (preset.precipitation ?? 0) : (cur.precipitation ?? 0),
                rain: preset ? (preset.rain ?? 0) : (cur.rain ?? 0),
                weatherCode: preset ? preset.weatherCode : (cur.weatherCode ?? 0),
                windSpeed: preset ? preset.windSpeed : (cur.windSpeed ?? 8),
                preview: preset || null
            });
        } catch (err) {
            try { console.warn('[HUD] SkyEngine.updateState failed:', err); } catch (_) { }
        }
    }

    function refreshAll() {
        const now = new Date();
        updateClockAndDates(now);
        updateWeatherUI(now);
        updatePrayersUI(now);
    }

    function startTick() {
        if (tickTimer !== null) return;
        tickTimer = setInterval(() => {
            if (!isPaused) refreshAll();
        }, 1000);
    }

    function stopTick() {
        if (tickTimer !== null) {
            clearInterval(tickTimer);
            tickTimer = null;
        }
    }

    function handleIncomingMessage(raw) {
        const msg = typeof raw === 'string' ? JSON.parse(raw) : raw;
        if (!msg || !msg.type) return;

        if (msg.type === 'state' && msg.payload) {
            appData = Object.assign({}, appData, msg.payload);
            if (appData.previewPreset !== 'iqama-preview') {
                iqamaPreviewStartedAtMs = null;
            }
            applyLocaleAndOpacity();
            pushToSkyEngine();
            refreshAll();
        } else if (msg.type === 'powerState') {
            isPaused = !!msg.paused;
            try {
                if (engine && typeof engine.setPaused === 'function') engine.setPaused(isPaused);
            } catch (err) {
                try { console.warn('[HUD] SkyEngine.setPaused failed:', err); } catch (_) { }
            }
            if (isPaused) {
                stopTick();
            } else {
                refreshAll();
                startTick();
            }
        } else if (msg.type === 'preview') {
            appData.previewPreset = msg.preset || null;
            iqamaPreviewStartedAtMs = msg.preset === 'iqama-preview' ? Date.now() : null;
            pushToSkyEngine();
            refreshAll();
            try {
                if (engine && typeof engine.renderOnce === 'function') engine.renderOnce();
            } catch (err) {
                try { console.warn('[HUD] SkyEngine.renderOnce failed:', err); } catch (_) { }
            }
        }
    }

    if (window.chrome && window.chrome.webview) {
        window.chrome.webview.addEventListener('message', (evt) => {
            try {
                handleIncomingMessage(evt.data);
            } catch (e) {
                // Ignore malformed message
            }
        });
        // Signal ready to host
        try {
            window.chrome.webview.postMessage(JSON.stringify({ type: 'ready' }));
        } catch (e) {
            // Ignore
        }
    }

    applyLocaleAndOpacity();
    refreshAll();
    startTick();

    try {
        if (engine && typeof engine.start === 'function') {
            engine.start((themeClass, scene) => {
                if (themeClass !== currentTheme) {
                    el.body.classList.remove('theme-day', 'theme-dusk', 'theme-night');
                    el.body.classList.add(themeClass);
                    currentTheme = themeClass;
                }

                // Dynamic celestial light & shadow casting on Apple Weather / VisionOS HUD cards
                if (scene && scene.celestialLight) {
                    const cl = scene.celestialLight;
                    const s = el.root.style;
                    s.setProperty('--celestial-light-rgb', `${cl.r}, ${cl.g}, ${cl.b}`);
                    s.setProperty('--celestial-light-color', `rgb(${cl.r}, ${cl.g}, ${cl.b})`);
                    s.setProperty('--celestial-glow-x', `${cl.glowX}%`);
                    s.setProperty('--celestial-glow-y', `${cl.glowY}%`);
                    s.setProperty('--celestial-intensity', String(cl.intensity));
                    s.setProperty('--hud-tint', cl.hudTint);
                    s.setProperty('--hud-shadow-angle', `${cl.shadowAngleDeg}deg`);
                    s.setProperty('--hud-shadow-x', `${cl.shadowX}px`);
                    s.setProperty('--hud-shadow-y', `${cl.shadowY}px`);
                }

                // Natural everyday Arabic moon phase label
                const isNightish = scene.sunAltDeg < 2;
                const qualifies = scene.moonVisibleOverride !== undefined
                    ? (scene.moonVisibleOverride && scene.moonFraction >= 0.03)
                    : (scene.moonAltDeg > 0 && scene.moonFraction >= 0.03);

                if (isNightish && qualifies) {
                    lastMoonText = window.Astronomy.formatMoonPhaseLabel(scene.moonPhase, scene.moonFraction, appData.lang);
                } else if (isNightish && (scene.moonFraction < 0.03 || scene.moonVisibleOverride === false)) {
                    lastMoonText = window.Astronomy.formatMoonPhaseLabel(0, 0, appData.lang);
                } else {
                    lastMoonText = '';
                }

                if (el.moonPhaseTag) {
                    if (lastMoonText) {
                        el.moonPhaseTag.textContent = lastMoonText;
                        el.moonPhaseTag.hidden = false;
                    } else {
                        el.moonPhaseTag.hidden = true;
                    }
                }
            });
        }
    } catch (err) {
        try { console.warn('[HUD] SkyEngine.start failed; continuing with HUD only:', err); } catch (_) { }
    }

    // Expose hook for manual preview testing in dev/browser
    window.SkyPrayerHUD = { handleIncomingMessage, PREVIEW_PRESETS };
})();
