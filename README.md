<div align="center">

<img src="docs/app-icon.png" width="96" height="96" alt="SkyPrayer Live Wallpaper Icon" />

# SkyPrayer Live Wallpaper

Real-time dynamic sky desktop wallpaper with NASA LRO Moon &amp; Sun, live weather, Islamic prayer times, and Iqama countdown — zero API keys required.

<p>
  <a href="https://www.microsoft.com/windows"><img src="https://img.shields.io/badge/Windows-7%20%7C%208%20%7C%2010%20%7C%2011-0078D6?style=flat-square&logo=windows" alt="Windows 7/8/10/11" /></a>
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/Universal-0%25%20GPU%20%7C%20No%20WebView2-16A34A?style=flat-square" alt="Universal Edition" /></a>
  <a href="https://threejs.org/"><img src="https://img.shields.io/badge/Win11%203D-Three.js%20WebGL-111827?style=flat-square&logo=three.js" alt="Three.js 3D" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-F59E0B?style=flat-square" alt="MIT License" /></a>
</p>

<p>
  <a href="https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Universal_Win7_to_Win11.zip">
    <img src="https://img.shields.io/badge/Download_Universal_(Win_7%2F8%2F10%2F11)-Recommended_%7C_0%25_GPU-16A34A?style=for-the-badge&logo=windows&logoColor=white" alt="Download Universal Edition" />
  </a>
</p>

<p>
  <a href="https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip">
    <img src="https://img.shields.io/badge/Download_Windows_11_3D_Edition-Three.js_3D_WebGL-2563EB?style=for-the-badge&logo=three.js&logoColor=white" alt="Download Windows 11 3D Edition" />
  </a>
</p>

<p>
  <sub>
    <a href="https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest">Release Notes (v1.1.0)</a>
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
      <img src="docs/preview-night.png" alt="SkyPrayer Night Scene with NASA Moon" /><br />
      <sub><strong>Night Mode</strong> &mdash; Real NASA LRO Moon, stars &amp; live prayer HUD</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/preview-day.png" alt="SkyPrayer Day Scene with Sun and Iqama Countdown" /><br />
      <sub><strong>Day Mode</strong> &mdash; Sun, live weather &amp; active Iqama countdown</sub>
    </td>
  </tr>
</table>

---

<div dir="ltr">

## Choose Your Edition

| Edition | Best For | Engine | Size | GPU Usage |
| :--- | :--- | :--- | :--- | :--- |
| **Universal Edition** *(Recommended)* | **All PCs — Windows 7 SP1, 8, 8.1, 10 &amp; 11** | Native GDI+ (`SPI_SETDESKWALLPAPER`) — Zero black screen, zero hidden icons, no WebView2 needed | ~1 MB | **0% GPU** |
| **Windows 11 3D Edition** | Modern Windows 11 (x64) laptops/desktops | Three.js 3D WebGL + Edge WebView2 + .NET 8 self-contained | ~71 MB | ~0–3% idle |

## Quick Start

1. **Download** the edition you want above:
   - [`SkyPrayerWallpaper_Universal_Win7_to_Win11.zip`](https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Universal_Win7_to_Win11.zip) *(recommended for all PCs &amp; older laptops)*
   - [`SkyPrayerWallpaper_Win11_x64.zip`](https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip) *(Windows 11 3D WebGL)*
2. **Extract** the full archive into a permanent folder (for example, `D:\SkyPrayerWallpaper`).
3. **Run** `SkyPrayerUniversal.exe` (or `SkyPrayerWallpaper.exe`). If Windows SmartScreen prompts you, click **More info** &rarr; **Run anyway**.

> **Tip:** Search for `SkyPrayer` in the Windows Start Menu or right-click the crescent icon in the System Tray anytime to open **Settings**, preview scenes, or toggle **Start with Windows**.

## Key Features

| Feature | Highlights |
| :--- | :--- |
| **Real NASA Moon &amp; Sun** | Authentic NASA LRO lunar texture with real astronomical phase shading, Earthshine, atmospheric glow, and a glowing daytime sun. |
| **Live Weather &amp; Clouds** | Powered by Open-Meteo (zero API keys) with real sky gradients, layered clouds, rain/fog atmosphere, and hourly forecast strip. |
| **Prayer Times &amp; Iqama** | Monthly Aladhan API schedule (Egyptian General Authority `method=5` default), Hijri date with `&plusmn;2` day sighting offset, and customizable post-Adhan Iqama countdown &amp; alerts. |
| **Zero-Black-Screen Reliability** | Universal Edition uses native Windows wallpaper API (`SystemParametersInfo`) with zero `WorkerW` hooks and zero Chromium/WebView2 dependencies — works cleanly on Windows 7 SP1 through Windows 11. |
| **Offline-Resilient** | Caches weather and full-month prayer schedules locally (`cache.json`) with all assets bundled offline and automatic TLS 1.2 support. |
| **Portable &amp; Clean** | Each archive contains strictly **3 root items** (`.exe`, assets folder, and Arabic guide) — no loose DLL clutter. |

<details>
<summary><strong>Developer: Build from Source &amp; Self-Test</strong></summary>

<br />

**Requirements:** Windows 10/11 (x64) and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
# Clone repository
git clone https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper.git
cd SkyPrayer-Live-Wallpaper

# Build Universal Edition (.NET Framework 4.8 — Windows 7/8/10/11)
dotnet build .\Universal\SkyPrayerUniversal.csproj -c Release
.\Universal\bin\Release\net48\SkyPrayerUniversal.exe --self-test

# Build Windows 11 3D Edition (.NET 8 — Win10/11 x64)
dotnet build .\SkyPrayerWallpaper.csproj -c Release -r win-x64

# Run astronomy math checks
node .\tests\verify_astronomy.mjs
```

</details>

</div>

---

<a id="arabic-guide"></a>

<div dir="rtl" align="right">

## الدليل بالعربية

خلفية سطح مكتب حية تعرض السماء الحقيقية مع قمر <bdi>NASA</bdi> الأصلي والشمس، وطقس لحظي، ومواقيت الصلاة، وعدّاد الإقامة بعد الأذان — بدون أي مفاتيح <bdi>API</bdi> أو اشتراكات.

### أي نسخة تختار؟

- **النسخة الشاملة <code dir="ltr">Universal</code> (موصى بها لجميع الأجهزة):** تعمل بسلاسة تامة على <bdi>Windows 7 SP1 / 8 / 8.1 / 10 / 11</bdi> بدون <code dir="ltr">WebView2</code>، وبحجم صغير جداً (~1 ميجا)، وبدون أي شاشة سوداء أو إخفاء للأيقونات، واستهلاك <code dir="ltr">0% GPU</code>.
- **نسخة ويندوز 11 ثلاثية الأبعاد <code dir="ltr">3D WebGL</code>:** مخصصة لأجهزة <bdi>Windows 11</bdi> الحديثة مع محرك <code dir="ltr">Three.js 3D</code> وغيوم وسماء ثلاثية الأبعاد حية.

### طريقة التحميل والتشغيل في 3 خطوات

1. **التحميل:** اضغط على زر التحميل الأخضر (<code dir="ltr">Universal</code>) في أعلى الصفحة لتنزيل الملف <code dir="ltr">SkyPrayerWallpaper_Universal_Win7_to_Win11.zip</code> (أو الأزرق لنسخة <code dir="ltr">Win11 3D</code>).
2. **فك الضغط:** فك ضغط الملف بالكامل داخل مجلد ثابت على جهازك، مثل <code dir="ltr">D:\SkyPrayerWallpaper</code>.
3. **التشغيل:** افتح الملف <code dir="ltr">SkyPrayerUniversal.exe</code> (أو <code dir="ltr">SkyPrayerWallpaper.exe</code>) لتعمل الخلفية فوراً مع أيقونة الهلال بجانب الساعة.

### ملاحظات مهمة

- **رسالة الحماية:** إذا ظهرت نافذة <bdi>Windows SmartScreen</bdi> عند أول تشغيل، اضغط <code dir="ltr">More info</code> ثم <code dir="ltr">Run anyway</code>.
- **فتح الإعدادات:** ابحث عن <code dir="ltr">SkyPrayer</code> في قائمة <bdi>Start</bdi>، أو اضغط كليك يمين على أيقونة الهلال بجانب الساعة في أي وقت لاختيار مدينتك وتعديل دقائق الإقامة والتاريخ الهجري (<code dir="ltr">±2</code> يوم).
- **ملفات نظيفة بدون فوضى:** كل نسخة تحتوي فقط على 3 عناصر نظيفة داخل المجلد (البرنامج، مجلد الصور/الرسوميات، وملف <code dir="ltr">اقرأني.txt</code>).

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
