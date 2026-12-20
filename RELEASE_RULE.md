# SkyPrayer Live Wallpaper — Release Automation Rule

All public builds of **SkyPrayer Live Wallpaper** are distributed strictly through **GitHub Releases** as a clean, self-contained Windows x64 archive (`SkyPrayerWallpaper_Win11_x64.zip`). Large build binaries and `.zip` files must **never** be committed to Git history.

## Permanent Public URLs
- **Repository:** `https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper`
- **Latest Release Page:** `https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest`
- **Permanent Direct Download:** `https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip`

## One-Command Release Workflow

### Publish a New Version (e.g., `v1.1.0`)
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish_github_release.ps1 -Version "v1.1.0"
```

### Overwrite the Current Latest Release Asset (Keep Same Tag & URL)
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish_github_release.ps1 -UpdateLatest
```

### Optional Flags
- `-Notes "..."` — Custom release notes for a new tag.
- `-SkipBuild` — Upload the existing `release/SkyPrayerWallpaper_Win11_x64.zip` without rebuilding.
- `-BuildOnly` — Rebuild and verify the clean portable ZIP locally without touching GitHub.

## Strict Privacy & Cleanliness Checklist
Before committing or publishing any release:
- Never commit or package `data/`, `webview2/`, `settings.json`, `cache.json`, `*.log`, or `*.pdb`.
- Keep default coordinates in `Models/AppSettings.cs` generic (Cairo, Egypt `30.0444, 31.2357`).
- Never hardcode local machine usernames or private absolute paths in source files or documentation.
- Always preserve the bundled offline assets (`ui/lib/three.module.min.js`, `ui/assets/moon_color_2k.jpg`, `ui/assets/moon_bump_2k.jpg`, `ui/settings.*`).

## Rule for Future Antigravity Sessions
Whenever a feature, UI, icon, or performance update is completed and tested, run `scripts/publish_github_release.ps1` (either with a bumped `-Version` or `-UpdateLatest`) so the permanent `releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip` URL always serves the latest clean build.
