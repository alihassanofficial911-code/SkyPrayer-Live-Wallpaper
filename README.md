<div align="center">

<img src="docs/app-icon.png" width="96" height="96" alt="SkyPrayer Live Wallpaper Icon" />

# SkyPrayer Live Wallpaper

An ultra-lightweight 3D live desktop wallpaper for Windows 10/11 with real-time NASA LRO Moon & Sun, live weather, Islamic prayer times, and Iqama countdown.

<p>
  <a href="https://www.microsoft.com/windows"><img src="https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-0078D6?style=flat-square&logo=windows" alt="Windows 10/11 x64" /></a>
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet" alt=".NET 8" /></a>
  <a href="https://threejs.org/"><img src="https://img.shields.io/badge/Three.js-3D%20WebGL-111827?style=flat-square&logo=three.js" alt="Three.js 3D" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-F59E0B?style=flat-square" alt="MIT License" /></a>
</p>

<p>
  <a href="https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip">
    <img src="https://img.shields.io/badge/Download_Latest_Release-SkyPrayerWallpaper__Win11__x64.zip-16A34A?style=for-the-badge&logo=windows&logoColor=white" alt="Download Latest Release" />
  </a>
</p>

<p>
  <sub>
    <a href="https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest">Release Notes</a>
    &nbsp;&bull;&nbsp;
    <a href="#arabic-guide" dir="rtl">الدليل بالعربية</a>
    &nbsp;&bull;&nbsp;
    <a href="https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/issues">Report an Issue</a>
  </sub>
</p>

</div>

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/preview-night.png" alt="SkyPrayer Night Scene with 3D NASA Moon" /><br />
      <sub><strong>Night Mode</strong> &mdash; 3D NASA LRO Moon, stars &amp; live prayer HUD</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/preview-day.png" alt="SkyPrayer Day Scene with 3D Sun and Iqama Countdown" /><br />
      <sub><strong>Day Mode</strong> &mdash; 3D Sun, live weather &amp; active Iqama countdown</sub>
    </td>
  </tr>
</table>

---

<div dir="ltr">

## Overview

**SkyPrayer Live Wallpaper** runs silently behind your Windows desktop icons using the built-in Edge WebView2 runtime and a self-contained .NET 8 host. No API keys, no external CDNs, and no extra runtime downloads are required.

## Quick Start

1. **Download** [`SkyPrayerWallpaper_Win11_x64.zip`](https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip) using the green button above.
2. **Extract** the full archive into a permanent folder (for example, `D:\SkyPrayerWallpaper`).
3. **Run** `SkyPrayerWallpaper.exe`. If Windows SmartScreen prompts you, click **More info** &rarr; **Run anyway**.

> **Tip:** Search for `SkyPrayer` in the Windows Start Menu or right-click the crescent icon in the System Tray anytime to open **Settings**, switch preview scenes, or toggle **Start with Windows**.

## Key Features

| Feature | Highlights |
| :--- | :--- |
| **3D NASA Moon & Sun** | Real-time Three.js lunar sphere with genuine NASA LRO 2K albedo &amp; bump maps, accurate phase angle, crater relief shadows, Earthshine, and an animated 3D solar corona. |
| **Live Weather & Sky Dome** | Powered by Open-Meteo (zero API keys) with Rayleigh/Mie sky scattering, layered low/mid/high clouds, rain, lightning, fog/dust haze, and an 8-hour forecast strip. |
| **Prayer Times & Iqama** | Monthly Aladhan API schedule (Egyptian General Authority `method=5` default), Hijri date with `&plusmn;2` day sighting offset, and customizable post-Adhan Iqama countdown &amp; alerts. |
| **Wi-Fi Geolocation** | Uses native Windows `Geolocator` (rejects inaccurate cellular IP guesses) with Arabic reverse-geocoding and manual city search fallback. |
| **Smart Auto-Pause (`0% GPU`)** | Detects any maximized or fullscreen window (`EnumWindows` + `DWMWA_CLOAKED`) and Battery Saver to halt rendering completely; calm clear skies update once per minute. |
| **4K-DPI-Safe Settings** | Modern resizable WebView2 dark-mode Settings UI supporting Arabic RTL and English LTR with instant live scene previews. |
| **Offline-Resilient** | Caches weather and full-month prayer schedules locally (`cache.json`) with all 3D libraries and NASA textures bundled offline. |

<details>
<summary><strong>Developer: Build from Source &amp; Self-Test</strong></summary>

<br />

**Requirements:** Windows 10/11 (x64) and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
# Clone repository
git clone https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper.git
cd SkyPrayer-Live-Wallpaper

# Build Release
dotnet build SkyPrayerWallpaper.csproj -c Release -r win-x64

# Publish self-contained portable release
dotnet publish SkyPrayerWallpaper.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o .\publish

# Run automated self-test
.\publish\SkyPrayerWallpaper.exe --self-test

# Run astronomy math checks
node .\tests\verify_astronomy.mjs
```

</details>

</div>

---

<a id="arabic-guide"></a>

<div dir="rtl" align="right">

## الدليل بالعربية

خلفية سطح مكتب حية ثلاثية الأبعاد لويندوز <bdi>10/11</bdi> تعمل بخفة تامة خلف الأيقونات، مع قمر وشمس ثلاثي الأبعاد بخرائط <bdi>NASA</bdi> الأصلية، وطقس لحظي، ومواقيت الصلاة وعدّاد الإقامة بعد الأذان. النسخة مستقلة بالكامل ولا تحتاج إلى تثبيت <code dir="ltr">.NET</code> أو أي مفاتيح <bdi>API</bdi>.

### طريقة التحميل والتشغيل في 3 خطوات

1. **التحميل:** اضغط على زر التحميل الأخضر في أعلى الصفحة لتنزيل الملف <code dir="ltr">SkyPrayerWallpaper_Win11_x64.zip</code>.
2. **فك الضغط:** فك ضغط الملف بالكامل داخل مجلد ثابت على جهازك، مثل <code dir="ltr">D:\SkyPrayerWallpaper</code>.
3. **التشغيل:** افتح الملف <code dir="ltr">SkyPrayerWallpaper.exe</code> ليعمل فوراً كخلفية حية خلف أيقونات سطح المكتب مع أيقونة الهلال بجانب الساعة.

### ملاحظات مهمة

- **رسالة الحماية:** إذا ظهرت لك نافذة <bdi>Windows SmartScreen</bdi> عند أول تشغيل، اضغط <code dir="ltr">More info</code> ثم <code dir="ltr">Run anyway</code>.
- **فتح الإعدادات:** ابحث عن <code dir="ltr">SkyPrayer</code> في قائمة <bdi>Start</bdi>، أو اضغط كليك يمين على أيقونة الهلال بجانب الساعة في أي وقت.
- **تحديد الموقع:** يحدد التطبيق مدينتك تلقائياً عبر خدمة موقع ويندوز (<code dir="ltr">Wi-Fi</code>)؛ وإذا كانت الخدمة متوقفة ستفتح نافذة الإعدادات مرة واحدة لاختيار مدينتك يدوياً.
- **توفير البطارية وكارت الشاشة:** يتوقف الرسم تلقائياً بالكامل (<code dir="ltr">0% GPU</code>) عند فتح أي لعبة أو برنامج بملء الشاشة أو تفعيل وضع توفير الطاقة، ويدعم شاشات <code dir="ltr">4K</code> بوضوح تام.

### أبرز المميزات

- قمر ثلاثي الأبعاد بخرائط <bdi>NASA LRO</bdi> بدقة <code dir="ltr">2K</code> مع الطور الفلكي الحقيقي وظلال الفوهات، وشمس ثلاثية الأبعاد بهالة متوهجة.
- طقس لحظي من <bdi>Open-Meteo</bdi> مع غيوم متعددة الطبقات وأمطار وبرق وضباب وشريط توقعات للساعات القادمة.
- مواقيت الصلاة الشهرية من <bdi>Aladhan</bdi> مع التاريخ الهجري وإمكانية تعديل يوم الرؤية (<code dir="ltr">±2</code> يوم)، وعدّاد وإشعارات الإقامة بعد الأذان.
- عمل مستمر عند انقطاع الإنترنت اعتماداً على الكاش المحلي <code dir="ltr">cache.json</code> دون الحاجة إلى أي اتصال خارجي لملفات التصميم أو الرسوميات.

</div>

---

<div align="center">

<sub>
  Credits: <a href="https://svs.gsfc.nasa.gov/4720">NASA SVS #4720</a> &bull;
  <a href="https://open-meteo.com/">Open-Meteo</a> &bull;
  <a href="https://aladhan.com/prayer-times-api">Aladhan API</a> &bull;
  <a href="https://threejs.org/">Three.js</a> &bull;
  <a href="LICENSE">MIT License</a>
</sub>

</div>
