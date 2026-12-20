<div align="center">

<img src="docs/app-icon.png" width="110" height="110" alt="SkyPrayer Live Wallpaper Icon" />

# SkyPrayer Live Wallpaper

**خلفية حية ثلاثية الأبعاد لويندوز 11 — سماء حقيقية، قمر وشمس NASA 3D، طقس لحظي، ومواقيت الصلاة وعدّاد الإقامة.**

*An ultra-lightweight, real-time 3D Windows 10/11 desktop wallpaper with NASA LRO Moon & Sun, live weather, Islamic prayer times, and post-Adhan Iqama countdown.*

<br />

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![Windows 10/11 x64](https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-0078D6?style=flat-square&logo=windows)](https://www.microsoft.com/windows)
[![Three.js 3D](https://img.shields.io/badge/Three.js-r170%203D-000000?style=flat-square&logo=three.js)](https://threejs.org/)
[![WebView2](https://img.shields.io/badge/WebView2-Built--in-0078D4?style=flat-square)](https://developer.microsoft.com/microsoft-edge/webview2/)
[![Zero API Keys](https://img.shields.io/badge/API%20Keys-None%20Required-10B981?style=flat-square)](#-key-features--المميزات-الرئيسية)
[![License: MIT](https://img.shields.io/badge/License-MIT-F59E0B?style=flat-square)](LICENSE)

<br />

<a href="https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip">
  <img src="https://img.shields.io/badge/⬇_Download_Latest_Release-SkyPrayerWallpaper__Win11__x64.zip-0EA5E9?style=for-the-badge&logo=windows&logoColor=white" alt="Direct Download SkyPrayer Live Wallpaper" />
</a>

**[Direct Download (ZIP)](https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip)** &nbsp;•&nbsp; **[Latest Release Notes](https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest)**

</div>

---

<div dir="rtl">

## 🚀 طريقة التحميل والتشغيل (في 10 ثوانٍ — بدون تثبيت أي برامج)

النسخة **مستقلة بالكامل (Self-Contained)** ولا تحتاج لتثبيت `.NET` أو أي إضافات خارجية:

1. **التحميل:** اضغط على زر التحميل المباشر بالأعلى لتنزيل ملف `SkyPrayerWallpaper_Win11_x64.zip`.
2. **فك الضغط:** فك الضغط بالكامل داخل مجلد ثابت على الجهاز (مثلاً `D:\SkyPrayerWallpaper`).
3. **التشغيل:** شغّل ملف `SkyPrayerWallpaper.exe` *(إذا ظهرت رسالة حماية Windows SmartScreen اضغط `More info` ← `Run anyway`)*:
   - سيظهر فوراً كخلفية حية خلف أيقونات سطح المكتب، ومع أيقونة **الهلال** بجانب الساعة.
   - سيحدد موقعك تلقائياً عبر **موقع ويندوز (Wi-Fi)** (وإذا كان مغلقاً ستفتح نافذة الإعدادات مرة واحدة لاختيار مدينتك).
   - يمكنك فتح **الإعدادات** في أي وقت بالبحث عن **`SkyPrayer`** في قائمة **Start**، أو من كليك يمين على أيقونة الهلال.

</div>

---

## ⚡ Quick Start (English — 10 Seconds, Zero Prerequisites)

The portable package is **fully self-contained** — no `.NET` runtime installation or API keys required:

1. **Download** [`SkyPrayerWallpaper_Win11_x64.zip`](https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip) from the button above.
2. **Extract** the entire archive into a permanent folder (e.g., `D:\SkyPrayerWallpaper`).
3. **Run** `SkyPrayerWallpaper.exe` *(if Windows SmartScreen appears, click `More info` → `Run anyway`)*:
   - Attaches seamlessly behind your desktop icons with a crescent icon in the System Tray.
   - Automatically detects your location via **Windows Wi-Fi Geolocation** (or opens Settings once if Location access is turned off).
   - Open **Settings** anytime by searching **`SkyPrayer`** in the Start Menu, or right-clicking the tray crescent icon.

---

## ✨ Key Features / المميزات الرئيسية

| Feature | Description (EN) | الوصف (AR) |
| :--- | :--- | :--- |
| **🌙 3D NASA LRO Moon & Sun** | Real-time Three.js sphere using genuine NASA 2K color & elevation bump textures, accurate phase angle, crater relief shadows, Earthshine, and animated 3D solar corona. | قمر ثلاثي الأبعاد بخرائط NASA الأصلية بدقة 2K مع الطور الفلكي الحقيقي وظلال الفوهات، وشمس ثلاثية الأبعاد بهالة متوهجة. |
| **☁️ Live Weather & Sky Dome** | Powered by Open-Meteo (zero API keys): Rayleigh/Mie atmospheric sky, layered clouds (`low/mid/high`), rain, lightning, fog/dust haze, and a 12-hour forecast strip. | طقس لحظي من Open-Meteo بدون أي مفاتيح: سماء متغيرة، غيوم متعددة الطبقات مطابقة للواقع، أمطار، برق، ضباب، وشريط توقعات 12 ساعة. |
| **🕌 Prayer Times & Iqama** | Monthly Aladhan API schedule (default: Egyptian General Authority `method=5`), Hijri date with `±2` day sighting offset, live countdown, and customizable post-Adhan **Iqama countdown + notifications**. | مواقيت الصلاة الشهرية (الهيئة المصرية للمساحة افتراضياً)، التاريخ الهجري مع تعديل الرؤية (`±2` يوم)، وعدّاد وإشعارات **الإقامة بعد الأذان**. |
| **📍 Accurate Wi-Fi Location** | Uses native WinRT `Geolocator` (rejects inaccurate cellular IP guesses) with Arabic reverse-geocoding and manual city search fallback. | تحديد موقع دقيق عبر موقع ويندوز (Wi-Fi) مع منع أخطاء موقع شريحة 4G، وخيار البحث اليدوي عن أي مدينة. |
| **🎮 Smart Auto-Pause (`0% GPU`)** | Detects any maximized or fullscreen window (`EnumWindows` + `DWMWA_CLOAKED`) and Battery Saver to halt rendering completely while gaming or working. On calm clear skies, renders 1 frame/min (~0% GPU). | إيقاف تلقائي كامل (`0% GPU`) عند فتح أي لعبة أو برنامج بملء الشاشة أو وضع توفير الطاقة، واستهلاك شبه صفري للسماء الصافية. |
| **🖥️ 4K-DPI-Safe Modern Settings** | Crisp, resizable WebView2 dark-mode Settings UI with RTL Arabic & LTR English, live preview modes, and Start Menu shortcut. | نافذة إعدادات حديثة متوافقة مع شاشات 4K DPI باللغتين العربية والإنجليزية مع أزرار معاينة حية لجميع حالات الطقس والقمر. |
| **📡 100% Offline-Resilient** | Caches weather and full-month prayer schedules locally (`cache.json`). All Three.js & NASA 2K textures are bundled locally — zero external CDNs. | يعمل بسلاسة عند انقطاع الإنترنت اعتماداً على الكاش المحلي، وجميع ملفات الـ 3D والصور مدمجة محلياً بدون أي CDN خارجي. |

---

## 🛠️ Build from Source

**Requirements:** Windows 10/11 (x64), [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
# Clone repository
git clone https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper.git
cd SkyPrayer-Live-Wallpaper

# Build Release
dotnet build SkyPrayerWallpaper.csproj -c Release -r win-x64

# Publish self-contained portable build
dotnet publish SkyPrayerWallpaper.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o .\publish
```

### Automated Self-Test
```powershell
.\publish\SkyPrayerWallpaper.exe --self-test
```

### Desktop Astronomy Unit Checks
```powershell
node .\tests\verify_astronomy.mjs
```

---

## 🙏 Credits & Data Sources

- **Lunar Albedo & Elevation Textures:** Public-domain NASA LRO data via [NASA Scientific Visualization Studio #4720](https://svs.gsfc.nasa.gov/4720)
- **Weather & Geocoding:** [Open-Meteo API](https://open-meteo.com/) (free, no API key required)
- **Islamic Prayer Times & Hijri Calendar:** [Aladhan API](https://aladhan.com/prayer-times-api)
- **3D Rendering:** [Three.js](https://threejs.org/) (`r170`, bundled locally)
- **Host Shell:** .NET 8 + Microsoft Edge WebView2

## 📄 License

Distributed under the **MIT License**. See [LICENSE](LICENSE) for more information.
