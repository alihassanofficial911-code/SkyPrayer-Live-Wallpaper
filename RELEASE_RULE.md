# SkyPrayer Live Wallpaper — Release Automation Rule

All public builds of **SkyPrayer Live Wallpaper** are distributed strictly through **GitHub Releases** as two clean, standalone archives. Large build binaries and `.zip` files must **never** be committed to Git history.

## Permanent Public URLs
- **Repository:** `https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper`
- **Latest Release Page:** `https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest`
- **Universal Edition (Windows 7 / 8 / 10 / 11 — Recommended, 0% GPU):** `https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Universal_Win7_to_Win11.zip`
- **Windows 11 3D Edition (Three.js 3D WebGL, x64):** `https://github.com/alihassanofficial911-code/SkyPrayer-Live-Wallpaper/releases/latest/download/SkyPrayerWallpaper_Win11_x64.zip`

## One-Command Release Workflow

### Publish a New Version (e.g., `v1.1.0`)
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish_github_release.ps1 -Version "v1.1.0"
```

### Overwrite the Current Latest Release Assets (Keep Same Tag & URLs)
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish_github_release.ps1 -UpdateLatest
```

### Optional Flags
- `-Notes "..."` — Custom release notes for a new tag.
- `-SkipBuild` — Upload existing ZIPs in `release/` without rebuilding.
- `-BuildOnly` — Rebuild and verify both clean portable ZIPs locally without touching GitHub.

## Strict Privacy & Cleanliness Checklist
Before committing or publishing any release:
- Never commit or package `data/`, `webview2/`, `settings.json`, `cache.json`, `*.log`, `*.pdb`, or `*.xml`.
- Keep default coordinates in `Models/AppSettings.cs` and `Universal/Models.cs` generic (Cairo, Egypt `30.0444, 31.2357`).
- Never hardcode local machine usernames or private absolute paths in source files or documentation.
- Each release ZIP must contain strictly **3 root items** (`.exe`, assets/`ui` folder, and `اقرأني.txt`).

## Rule for Future Antigravity Sessions
Whenever a feature, UI, icon, or compatibility update is completed and tested, run `scripts/publish_github_release.ps1` (either with a bumped `-Version` or `-UpdateLatest`) so both permanent `releases/latest/download/...` URLs always serve the latest clean builds.
