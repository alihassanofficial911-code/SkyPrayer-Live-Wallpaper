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
$CsprojPath  = Join-Path $ProjectRoot "SkyPrayerWallpaper.csproj"
$StageDir    = Join-Path $ProjectRoot "release\SkyPrayerWallpaper"
$ZipFileName = "SkyPrayerWallpaper_Win11_x64.zip"
$ZipPath     = Join-Path $ProjectRoot "release\$ZipFileName"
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

# ── Step 1: Rebuild clean single-file self-contained portable ZIP ─────────────
if (-not $SkipBuild) {
    Write-Host "==> Step 1/2: Building Release (win-x64) single-file self-contained portable package..." -ForegroundColor Cyan
    $dotnetExe = Resolve-DotnetExe

    if (Test-Path "D:\Tools\nuget-packages") { $env:NUGET_PACKAGES = "D:\Tools\nuget-packages" }
    if (Test-Path "D:\Tools\dotnet-home")    { $env:DOTNET_CLI_HOME = "D:\Tools\dotnet-home" }
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"

    if (Test-Path $StageDir) { Remove-Item $StageDir -Recurse -Force }
    New-Item -ItemType Directory -Path $StageDir -Force | Out-Null

    & $dotnetExe publish $CsprojPath `
        -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:PublishDocumentationFile=false `
        -p:DebugType=none -p:DebugSymbols=false `
        -o $StageDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

    # Remove NuGet XML IntelliSense documentation files emitted into the publish root
    Get-ChildItem -Path $StageDir -Filter "*.xml" -File -ErrorAction SilentlyContinue | Remove-Item -Force

    # Mirror ui\ directly from source because PublishSingleFile=true drops ui\lib\three.module.min.js
    $srcUi = Join-Path $ProjectRoot "ui"
    $stageUi = Join-Path $StageDir "ui"
    if (Test-Path $stageUi) { Remove-Item $stageUi -Recurse -Force }
    Copy-Item -Path $srcUi -Destination $stageUi -Recurse -Force

    foreach ($reqAsset in @("ui\lib\three.module.min.js", "ui\assets\moon_color_2k.jpg", "ui\assets\moon_bump_2k.jpg", "ui\index.html", "ui\settings.html")) {
        $reqPath = Join-Path $StageDir $reqAsset
        if (-not (Test-Path $reqPath) -or (Get-Item $reqPath).Length -le 0) {
            throw "Missing or empty required UI asset in stage: $reqPath"
        }
    }

    # Write Arabic user guide (UTF-8 with BOM for clean Windows Notepad RTL rendering)
    $readmeContent = @"
خلفية السماء ومواقيت الصلاة الحية (SkyPrayer Live Wallpaper)
=============================================================

طريقة التشغيل (بدون أي برامج إضافية):

1. فك الضغط بالكامل في أي فولدر ثابت على الجهاز (مثلاً: D:\SkyPrayerWallpaper).
2. شغّل SkyPrayerWallpaper.exe — هيشتغل تلقائياً كخلفية حية ورا أيقونات سطح المكتب وهيظهر كأيقونة هلال بجانب الساعة.
3. هيحدد موقعك تلقائياً عبر ويندوز (ولو الموقع مقفول، اضغط كليك يمين على أيقونة الهلال ← الإعدادات لاختيار مدينتك).
4. يعمل تلقائياً مع تشغيل ويندوز ويتوقف مؤقتاً تلقائياً (0% GPU) عند فتح أي لعبة أو برنامج بملء الشاشة.

ملاحظات:
- للتحكم في الخلفية أو اختبار أوقات اليوم والطقس (3D): اضغط كليك يمين على أيقونة الهلال بجانب الساعة.
- لإغلاق البرنامج واستعادة الخلفية العادية: كليك يمين على أيقونة الهلال ← خروج.
- لا يحتاج تثبيت .NET — يعمل مباشرة على Windows 10/11 (64-bit) باستخدام WebView2 المدمج في Windows 11.
- يحتوي المجلد فقط على: SkyPrayerWallpaper.exe ومجلد ui\ وملف اقرأني.txt.
"@
    $utf8Bom = New-Object System.Text.UTF8Encoding($true)
    [System.IO.File]::WriteAllText((Join-Path $StageDir $ReadmeName), $readmeContent.TrimEnd() + "`r`n", $utf8Bom)

    # Strict privacy & cleanliness check on stage folder
    $forbidden = Get-ChildItem -Path $StageDir -Recurse -Force | Where-Object {
        $_.FullName -match '\\(data|webview2)(\\|$)' -or
        $_.Name -in @("settings.json", "cache.json", "app.log", "drive_release.json") -or
        $_.Extension -eq ".pdb"
    }
    if ($forbidden) {
        Write-Host "ERROR: Forbidden personal/debug files found in staging folder:" -ForegroundColor Red
        $forbidden | ForEach-Object { Write-Host "  $($_.FullName)" -ForegroundColor Red }
        throw "Aborting release packaging due to forbidden files."
    }

    # Strict single-file root-item assertion: strictly 3 items (SkyPrayerWallpaper.exe, ui, اقرأني.txt)
    $expectedRoot = @("SkyPrayerWallpaper.exe", "ui", $ReadmeName) | Sort-Object
    $actualRootItems = Get-ChildItem -Path $StageDir -Force
    $actualRoot = @($actualRootItems | ForEach-Object { $_.Name } | Sort-Object)
    $rootMismatch = ($actualRoot.Count -ne 3) -or (Compare-Object -ReferenceObject $expectedRoot -DifferenceObject $actualRoot)
    if ($rootMismatch) {
        Write-Host "ERROR: Expected strictly 3 root items ($($expectedRoot -join ', ')), found $($actualRoot.Count):" -ForegroundColor Red
        $actualRootItems | ForEach-Object { Write-Host "  $($_.Name)" -ForegroundColor Red }
        throw "Aborting release packaging due to unexpected root items in stage folder."
    }
    Write-Host ("  Stage root verified: strictly 3 items ({0})." -f ($actualRoot -join ", ")) -ForegroundColor Green

    # Re-compress ZIP with UTF-8 entry names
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
            $_.FullName -match '(settings\.json|cache\.json|app\.log|drive_release\.json|\.pdb)$' -or
            $_.FullName -match '^[^\\/]+\.dll$'
        }
        if ($badEntries) {
            $badEntries | ForEach-Object { Write-Host "  BAD ENTRY: $($_.FullName)" -ForegroundColor Red }
            throw "ZIP contains forbidden personal/debug/loose-DLL entries!"
        }
        $zipRootItems = @($zip.Entries | ForEach-Object { ($_.FullName -split '[\\/]')[0] } | Sort-Object -Unique)
        if ($zipRootItems.Count -ne 3) {
            Write-Host "ERROR: ZIP has $($zipRootItems.Count) root items: $($zipRootItems -join ', ')" -ForegroundColor Red
            throw "ZIP root item count mismatch (expected 3)."
        }
        Write-Host ("  ZIP verified: {0} entries, {1} root items ({2}), 0 loose DLLs, 0 personal/debug files." -f $zip.Entries.Count, $zipRootItems.Count, ($zipRootItems -join ", ")) -ForegroundColor Green
    }
    finally {
        $zip.Dispose()
    }
}

if (-not (Test-Path $ZipPath)) {
    throw "Release ZIP not found: $ZipPath"
}

$zipInfo = Get-Item $ZipPath
$zipSizeMB = [math]::Round($zipInfo.Length / 1MB, 2)
$zipSha256 = (Get-FileHash $ZipPath -Algorithm SHA256).Hash
Write-Host "  Package: $ZipPath ($zipSizeMB MB, SHA-256: $zipSha256)"

if ($BuildOnly) {
    Write-Host "==> BuildOnly complete." -ForegroundColor Green
    exit 0
}

# ── Step 2: Publish / update GitHub Release via gh CLI ────────────────────────
Write-Host "==> Step 2/2: Publishing to GitHub Release ($RepoSlug)..." -ForegroundColor Cyan

if ($UpdateLatest) {
    $latestTag = (& gh release view --repo $RepoSlug --json tagName --jq .tagName).Trim()
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($latestTag)) {
        throw "Could not resolve latest release tag for $RepoSlug."
    }
    Write-Host "  Updating latest release '$latestTag' asset with --clobber..."
    & gh release upload $latestTag $ZipPath --repo $RepoSlug --clobber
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
        Write-Host "  Release '$targetTag' already exists; updating asset with --clobber..."
        & gh release upload $targetTag $ZipPath --repo $RepoSlug --clobber
        if ($LASTEXITCODE -ne 0) { throw "gh release upload failed." }
    } else {
        $releaseNotes = if (-not [string]::IsNullOrWhiteSpace($Notes)) {
            $Notes
        } else {
            "Release $targetTag of **SkyPrayer Live Wallpaper** for Windows 10/11 (x64).`n`nExtract ``$ZipFileName`` and run ``SkyPrayerWallpaper.exe`` (fully self-contained, zero .NET prerequisites)."
        }
        Write-Host "  Creating new GitHub Release '$targetTag'..."
        & gh release create $targetTag $ZipPath --repo $RepoSlug --title "SkyPrayer Live Wallpaper $targetTag" --notes $releaseNotes --latest
        if ($LASTEXITCODE -ne 0) { throw "gh release create failed." }
    }
}

Write-Host ""
Write-Host "=== GitHub Release Complete ===" -ForegroundColor Green
Write-Host "  Tag:                  $targetTag"
Write-Host "  Size:                 $zipSizeMB MB"
Write-Host "  SHA-256:              $zipSha256"
Write-Host "  Repository:           https://github.com/$RepoSlug"
Write-Host "  Permanent Direct URL: https://github.com/$RepoSlug/releases/latest/download/$ZipFileName" -ForegroundColor Yellow
