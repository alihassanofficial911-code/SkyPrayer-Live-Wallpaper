param(
    [string]$Version,
    [switch]$UpdateLatest,
    [string]$Notes,
    [switch]$SkipBuild,
    [switch]$BuildOnly
)

$ErrorActionPreference = "Stop"

$RepoOwner   = "alihassanofficial911-code"
$RepoName    = "SkyPrayer-Live-Wallpaper"
$RepoSlug    = "$RepoOwner/$RepoName"

$ProjectRoot = Split-Path -Parent $PSScriptRoot
$Win11Csproj = Join-Path $ProjectRoot "SkyPrayerWallpaper.csproj"
$UnivCsproj  = Join-Path $ProjectRoot "Universal\SkyPrayerUniversal.csproj"

$Win11Stage  = Join-Path $ProjectRoot "release\SkyPrayerWallpaper"
$Win11ZipName = "SkyPrayerWallpaper_Win11_x64.zip"
$Win11Zip    = Join-Path $ProjectRoot "release\$Win11ZipName"

$UnivStage   = Join-Path $ProjectRoot "release\SkyPrayerUniversal"
$UnivZipName = "SkyPrayerWallpaper_Universal_Win7_to_Win11.zip"
$UnivZip     = Join-Path $ProjectRoot "release\$UnivZipName"

$ReadmeName  = "اقرأني.txt"

if (-not $BuildOnly -and -not $UpdateLatest -and [string]::IsNullOrWhiteSpace($Version)) {
    throw "Specify -Version 'v1.x.y', -UpdateLatest, or -BuildOnly."
}

function Resolve-DotnetExe {
    $candidates = @()
    if ($env:DOTNET_EXE) { $candidates += $env:DOTNET_EXE }
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { $candidates += $cmd.Source }
    $candidates += "D:\Tools\dotnet-sdk\dotnet.exe"

    foreach ($cand in ($candidates | Select-Object -Unique)) {
        if ($cand -and (Test-Path $cand)) {
            $sdks = & $cand --list-sdks 2>$null
            if ($LASTEXITCODE -eq 0 -and $sdks) {
                return $cand
            }
        }
    }
    throw ".NET 8 SDK not found. Install .NET 8 SDK or set DOTNET_EXE."
}

function Compress-AndVerifyCleanZip {
    param(
        [Parameter(Mandatory)][string]$StageDir,
        [Parameter(Mandatory)][string]$ZipPath,
        [Parameter(Mandatory)][string[]]$ExpectedRootNames,
        [Parameter(Mandatory)][string]$Label
    )

    $forbidden = Get-ChildItem -Path $StageDir -Recurse -Force | Where-Object {
        $_.FullName -match '\\(data|webview2)(\\|$)' -or
        $_.Name -in @("settings.json", "cache.json", "app.log", "drive_release.json", "original_wallpaper.txt") -or
        $_.Extension -in @(".pdb", ".xml")
    }
    if ($forbidden) {
        Write-Host "ERROR: Forbidden files found in $Label stage:" -ForegroundColor Red
        $forbidden | ForEach-Object { Write-Host "  $($_.FullName)" -ForegroundColor Red }
        throw "Aborting $Label packaging due to forbidden files."
    }

    $sortedExpected = $ExpectedRootNames | Sort-Object
    $actualItems = Get-ChildItem -Path $StageDir -Force
    $actualNames = @($actualItems | ForEach-Object { $_.Name } | Sort-Object)
    if (($actualNames.Count -ne $sortedExpected.Count) -or (Compare-Object -ReferenceObject $sortedExpected -DifferenceObject $actualNames)) {
        Write-Host "ERROR: $Label expected strictly $($sortedExpected.Count) root items ($($sortedExpected -join ', ')), found $($actualNames.Count): $($actualNames -join ', ')" -ForegroundColor Red
        throw "Aborting $Label packaging due to root item mismatch."
    }

    New-Item -ItemType Directory -Path (Split-Path -Parent $ZipPath) -Force | Out-Null
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $StageDir,
        $ZipPath,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false,
        [System.Text.Encoding]::UTF8
    )

    $zip = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        $badEntries = $zip.Entries | Where-Object {
            $_.FullName -match '(^|[\\/])(data|webview2)([\\/]|$)' -or
            $_.FullName -match '(settings\.json|cache\.json|app\.log|drive_release\.json|original_wallpaper\.txt|\.pdb|\.xml)$' -or
            $_.FullName -match '^[^\\/]+\.dll$'
        }
        if ($badEntries) {
            $badEntries | ForEach-Object { Write-Host "  BAD ENTRY: $($_.FullName)" -ForegroundColor Red }
            throw "$Label ZIP contains forbidden personal/debug/loose-DLL entries!"
        }
        $zipRootItems = @($zip.Entries | ForEach-Object { ($_.FullName -split '[\\/]')[0] } | Sort-Object -Unique)
        if ($zipRootItems.Count -ne $sortedExpected.Count) {
            throw "$Label ZIP root item count mismatch (expected $($sortedExpected.Count), got $($zipRootItems.Count))."
        }
        $info = Get-Item $ZipPath
        $mb = [math]::Round($info.Length / 1MB, 2)
        $sha = (Get-FileHash $ZipPath -Algorithm SHA256).Hash
        Write-Host ("  [{0}] ZIP OK: {1} MB, {2} entries, {3} root items ({4}), SHA-256={5}" -f $Label, $mb, $zip.Entries.Count, $zipRootItems.Count, ($zipRootItems -join ", "), $sha) -ForegroundColor Green
    }
    finally {
        $zip.Dispose()
    }
}

# ── Step 1: Build both clean portable ZIPs ────────────────────────────────────
if (-not $SkipBuild) {
    $dotnetExe = Resolve-DotnetExe
    if (Test-Path "D:\Tools\nuget-packages") { $env:NUGET_PACKAGES = "D:\Tools\nuget-packages" }
    if (Test-Path "D:\Tools\dotnet-home")    { $env:DOTNET_CLI_HOME = "D:\Tools\dotnet-home" }
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
    $utf8Bom = New-Object System.Text.UTF8Encoding($true)

    # 1A. Universal Edition (Windows 7 SP1 / 8 / 8.1 / 10 / 11 — .NET Framework 4.8)
    Write-Host "==> Step 1A: Building Universal Edition (net48, Win7-to-Win11, 0% GPU)..." -ForegroundColor Cyan
    & $dotnetExe build $UnivCsproj -c Release
    if ($LASTEXITCODE -ne 0) { throw "Universal build failed with exit code $LASTEXITCODE" }

    $univBin = Join-Path $ProjectRoot "Universal\bin\Release\net48"
    if (Test-Path $UnivStage) { Remove-Item $UnivStage -Recurse -Force }
    New-Item -ItemType Directory -Path (Join-Path $UnivStage "assets") -Force | Out-Null

    Copy-Item (Join-Path $univBin "SkyPrayerUniversal.exe") (Join-Path $UnivStage "SkyPrayerUniversal.exe") -Force
    Copy-Item (Join-Path $ProjectRoot "ui\assets\moon_color_2k.jpg") (Join-Path $UnivStage "assets\moon_color_2k.jpg") -Force

    $univReadme = @"
خلفية السماء ومواقيت الصلاة الحية — النسخة الشاملة (SkyPrayer Universal)
========================================================================

تعمل على جميع إصدارات ويندوز: Windows 7 SP1 / 8 / 8.1 / 10 / 11
(بدون WebView2 — بدون شاشة سوداء — بدون إخفاء أيقونات — استهلاك 0% GPU)

طريقة التشغيل:
1. فك الضغط بالكامل في أي فولدر ثابت على الجهاز (مثلاً: D:\SkyPrayerUniversal).
2. شغّل SkyPrayerUniversal.exe — ستظهر الخلفية فوراً مع أيقونة الهلال بجانب الساعة.
3. عند أول تشغيل ستفتح نافذة الإعدادات لاختيار مدينتك وتعديل دقائق الإقامة والتاريخ الهجري.
4. يعمل تلقائياً مع تشغيل ويندوز ويتحدث كل دقيقة بهدوء تام (وكل 15 ثانية أثناء عدّاد الإقامة).

ملاحظات:
- للتحكم أو اختبار أوقات اليوم والطقس (معاينة الإقامة، بدر مكتمل، غروب، مطر): كليك يمين على أيقونة الهلال.
- لإغلاق البرنامج واستعادة خلفيتك الأصلية: كليك يمين على أيقونة الهلال ← خروج.
- يحتوي المجلد فقط على 3 عناصر: SkyPrayerUniversal.exe ومجلد assets\ وملف اقرأني.txt.
"@
    [System.IO.File]::WriteAllText((Join-Path $UnivStage $ReadmeName), $univReadme.TrimEnd() + "`r`n", $utf8Bom)

    Compress-AndVerifyCleanZip -StageDir $UnivStage -ZipPath $UnivZip -ExpectedRootNames @("SkyPrayerUniversal.exe", "assets", $ReadmeName) -Label "Universal"

    # 1B. Windows 11 3D Edition (.NET 8 single-file self-contained + Three.js WebGL)
    Write-Host "==> Step 1B: Building Windows 11 3D Edition (net8.0, single-file self-contained)..." -ForegroundColor Cyan
    if (Test-Path $Win11Stage) { Remove-Item $Win11Stage -Recurse -Force }
    New-Item -ItemType Directory -Path $Win11Stage -Force | Out-Null

    & $dotnetExe publish $Win11Csproj `
        -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:PublishDocumentationFile=false `
        -p:DebugType=none -p:DebugSymbols=false `
        -o $Win11Stage
    if ($LASTEXITCODE -ne 0) { throw "Win11 3D publish failed with exit code $LASTEXITCODE" }

    Get-ChildItem -Path $Win11Stage -Filter "*.xml" -File -ErrorAction SilentlyContinue | Remove-Item -Force

    # Mirror ui\ directly from source because PublishSingleFile=true drops ui\lib\three.module.min.js
    $srcUi = Join-Path $ProjectRoot "ui"
    $stageUi = Join-Path $Win11Stage "ui"
    if (Test-Path $stageUi) { Remove-Item $stageUi -Recurse -Force }
    Copy-Item -Path $srcUi -Destination $stageUi -Recurse -Force

    foreach ($reqAsset in @("ui\lib\three.module.min.js", "ui\assets\moon_color_2k.jpg", "ui\assets\moon_bump_2k.jpg", "ui\index.html", "ui\settings.html")) {
        $reqPath = Join-Path $Win11Stage $reqAsset
        if (-not (Test-Path $reqPath) -or (Get-Item $reqPath).Length -le 0) {
            throw "Missing or empty required UI asset in Win11 stage: $reqPath"
        }
    }

    $win11Readme = @"
خلفية السماء ومواقيت الصلاة الحية (SkyPrayer Live Wallpaper — Win11 3D)
=======================================================================

طريقة التشغيل (بدون أي برامج إضافية):

1. فك الضغط بالكامل في أي فولدر ثابت على الجهاز (مثلاً: D:\SkyPrayerWallpaper).
2. شغّل SkyPrayerWallpaper.exe — هيشتغل تلقائياً كخلفية حية ورا أيقونات سطح المكتب وهيظهر كأيقونة هلال بجانب الساعة.
3. هيحدد موقعك تلقائياً عبر ويندوز (ولو الموقع مقفول، اضغط كليك يمين على أيقونة الهلال ← الإعدادات لاختيار مدينتك).
4. يعمل تلقائياً مع تشغيل ويندوز ويتوقف مؤقتاً تلقائياً (0% GPU) عند فتح أي لعبة أو برنامج بملء الشاشة.

ملاحظات:
- للتحكم في الخلفية أو اختبار أوقات اليوم والطقس (3D): اضغط كليك يمين على أيقونة الهلال بجانب الساعة.
- لإغلاق البرنامج واستعادة الخلفية العادية: كليك يمين على أيقونة الهلال ← خروج.
- لا يحتاج تثبيت .NET — يعمل مباشرة على Windows 11 (64-bit) باستخدام WebView2 المدمج في النظام.
- للأجهزة الأقدم (Windows 7/8/10) أو عند ظهور شاشة سوداء، يُنصح باستخدام النسخة الشاملة SkyPrayerWallpaper_Universal_Win7_to_Win11.zip.
- يحتوي المجلد فقط على: SkyPrayerWallpaper.exe ومجلد ui\ وملف اقرأني.txt.
"@
    [System.IO.File]::WriteAllText((Join-Path $Win11Stage $ReadmeName), $win11Readme.TrimEnd() + "`r`n", $utf8Bom)

    Compress-AndVerifyCleanZip -StageDir $Win11Stage -ZipPath $Win11Zip -ExpectedRootNames @("SkyPrayerWallpaper.exe", "ui", $ReadmeName) -Label "Win11-3D"
}

if (-not (Test-Path $UnivZip))  { throw "Universal ZIP not found: $UnivZip" }
if (-not (Test-Path $Win11Zip)) { throw "Win11 3D ZIP not found: $Win11Zip" }

if ($BuildOnly) {
    Write-Host "==> BuildOnly complete (both ZIPs verified)." -ForegroundColor Green
    exit 0
}

# ── Step 2: Publish / update GitHub Release with BOTH ZIPs ────────────────────
Write-Host "==> Step 2/2: Publishing BOTH ZIPs to GitHub Release ($RepoSlug)..." -ForegroundColor Cyan

if ($UpdateLatest) {
    $latestTag = (& gh release view --repo $RepoSlug --json tagName --jq .tagName).Trim()
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($latestTag)) {
        throw "Could not resolve latest release tag for $RepoSlug."
    }
    Write-Host "  Updating latest release '$latestTag' assets with --clobber..."
    & gh release upload $latestTag $UnivZip $Win11Zip --repo $RepoSlug --clobber
    if ($LASTEXITCODE -ne 0) { throw "gh release upload failed." }
    $targetTag = $latestTag
} else {
    $targetTag = $Version
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    & gh release view $targetTag --repo $RepoSlug *> $null
    $exists = ($LASTEXITCODE -eq 0)
    $ErrorActionPreference = $prevEap
    if ($exists) {
        Write-Host "  Release '$targetTag' already exists; updating assets with --clobber..."
        & gh release upload $targetTag $UnivZip $Win11Zip --repo $RepoSlug --clobber
        if ($LASTEXITCODE -ne 0) { throw "gh release upload failed." }
    } else {
        $releaseNotes = if (-not [string]::IsNullOrWhiteSpace($Notes)) {
            $Notes
        } else {
            @"
### SkyPrayer Live Wallpaper $targetTag

Now available in **two clean editions** (each ZIP contains strictly 3 items):

1. **Universal Edition (Recommended for All PCs — Windows 7 SP1 / 8 / 8.1 / 10 / 11)**
   - File: ``$UnivZipName``
   - Native GDI+ wallpaper renderer (`SPI_SETDESKWALLPAPER`) — **0% GPU**, **zero black screens**, **zero hidden desktop icons**, **no WebView2 required**.
   - Real NASA LRO Moon phase shading, live weather & hourly strip, prayer times & emerald Iqama countdown, Arabic RTL glassmorphic HUD, and TLS 1.2 for Windows 7 SP1.

2. **Windows 11 3D Edition (Three.js 3D WebGL, x64)**
   - File: ``$Win11ZipName``
   - Real-time 3D NASA LRO Moon & Sun, atmospheric scattering sky dome, volumetric clouds, and 4K-DPI-safe WebView2 Settings UI.
"@
        }
        Write-Host "  Creating new GitHub Release '$targetTag'..."
        & gh release create $targetTag $UnivZip $Win11Zip --repo $RepoSlug --title "SkyPrayer Live Wallpaper $targetTag" --notes $releaseNotes --latest
        if ($LASTEXITCODE -ne 0) { throw "gh release create failed." }
    }
}

Write-Host ""
Write-Host "=== GitHub Release Complete ===" -ForegroundColor Green
Write-Host "  Tag:                  $targetTag"
Write-Host "  Repository:           https://github.com/$RepoSlug"
Write-Host "  Universal Direct URL: https://github.com/$RepoSlug/releases/latest/download/$UnivZipName" -ForegroundColor Yellow
Write-Host "  Win11 3D Direct URL:  https://github.com/$RepoSlug/releases/latest/download/$Win11ZipName" -ForegroundColor Yellow
