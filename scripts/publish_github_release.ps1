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
$SyncDir     = Join-Path $ProjectRoot "bin\portable-sync"
$StageDir    = Join-Path $ProjectRoot "release\SkyPrayerWallpaper"
$ZipFileName = "SkyPrayerWallpaper_Win11_x64.zip"
$ZipPath     = Join-Path $ProjectRoot "release\$ZipFileName"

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

# ── Step 1: Rebuild clean self-contained portable ZIP ─────────────────────────
if (-not $SkipBuild) {
    Write-Host "==> Step 1/2: Building Release (win-x64) portable package..." -ForegroundColor Cyan
    $dotnetExe = Resolve-DotnetExe

    if (Test-Path "D:\Tools\nuget-packages") { $env:NUGET_PACKAGES = "D:\Tools\nuget-packages" }
    if (Test-Path "D:\Tools\dotnet-home")    { $env:DOTNET_CLI_HOME = "D:\Tools\dotnet-home" }
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"

    $hasRuntimeStage = (Test-Path (Join-Path $StageDir "hostfxr.dll")) -and
                       (Test-Path (Join-Path $StageDir "coreclr.dll")) -and
                       (Test-Path (Join-Path $StageDir "SkyPrayerWallpaper.runtimeconfig.json")) -and
                       (Test-Path (Join-Path $StageDir "SkyPrayerWallpaper.deps.json"))

    if ($hasRuntimeStage) {
        if (Test-Path $SyncDir) { Remove-Item $SyncDir -Recurse -Force }
        & $dotnetExe publish $CsprojPath -c Release -r win-x64 --self-contained false --no-restore -o $SyncDir
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

        # Sync updated app binaries & UI while preserving self-contained runtime files,
        # SkyPrayerWallpaper.deps.json, SkyPrayerWallpaper.runtimeconfig.json, and README.
        $filesToSync = @(
            "SkyPrayerWallpaper.exe",
            "SkyPrayerWallpaper.dll",
            "Microsoft.Web.WebView2.Core.dll",
            "Microsoft.Web.WebView2.WinForms.dll",
            "Microsoft.Windows.SDK.NET.dll",
            "WebView2Loader.dll",
            "WinRT.Runtime.dll"
        )
        foreach ($f in $filesToSync) {
            $src = Join-Path $SyncDir $f
            if (Test-Path $src) {
                Copy-Item -Path $src -Destination (Join-Path $StageDir $f) -Force
            }
        }
        $syncRuntimes = Join-Path $SyncDir "runtimes"
        if (Test-Path $syncRuntimes) {
            Copy-Item -Path $syncRuntimes -Destination $StageDir -Recurse -Force
        }
        $syncUi = Join-Path $SyncDir "ui"
        $stageUi = Join-Path $StageDir "ui"
        if (Test-Path $syncUi) {
            if (Test-Path $stageUi) { Remove-Item $stageUi -Recurse -Force }
            Copy-Item -Path $syncUi -Destination $stageUi -Recurse -Force
        }
        Remove-Item $SyncDir -Recurse -Force
    } else {
        Write-Host "  No pre-staged self-contained runtime found; running full self-contained publish..." -ForegroundColor Yellow
        if (Test-Path $StageDir) { Remove-Item $StageDir -Recurse -Force }
        & $dotnetExe publish $CsprojPath -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o $StageDir
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
    }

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
            $_.FullName -match '(settings\.json|cache\.json|app\.log|drive_release\.json|\.pdb)$'
        }
        if ($badEntries) {
            $badEntries | ForEach-Object { Write-Host "  BAD ENTRY: $($_.FullName)" -ForegroundColor Red }
            throw "ZIP contains forbidden personal/debug entries!"
        }
        Write-Host ("  ZIP verified: {0} entries, 0 personal/debug files." -f $zip.Entries.Count) -ForegroundColor Green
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
    & gh release view $targetTag --repo $RepoSlug *> $null
    $exists = ($LASTEXITCODE -eq 0)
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
