# MX Bikes Mod Manager (Linux)

[![CI](https://github.com/ViliHun609/MX-Bikes-Mod-manager-for-linux/actions/workflows/ci.yml/badge.svg)](https://github.com/ViliHun609/MX-Bikes-Mod-manager-for-linux/actions/workflows/ci.yml)

A native Linux mod manager for [MX Bikes](https://store.steampowered.com/app/655500/) —
built with **Avalonia UI** and **.NET 10**. It reads the game's mods folder directly out of
the Proton prefix, shows every mod as a card grid per type, and enables/disables mods
instantly by renaming them in place.

## Download & install

1. Open the [latest release](https://github.com/ViliHun609/MX-Bikes-Mod-manager-for-linux/releases/latest).
2. Download `MXBikesModManager-*-linux-x86_64.tar.gz`.
3. Extract it and run:

   ```bash
   ./install-desktop.sh
   ```

4. Launch **MX Bikes Mod Manager** from your app menu.

You can also download `MXBikesModManager-x86_64.AppImage` and `install-desktop.sh`
separately and place them in the same folder before running the installer. See
[`INSTALL.md`](INSTALL.md) for the checklist, manual install, uninstall and
troubleshooting.

Automatic/live updates are not configured. To update, download a newer release and run
the installer again; your config and data are preserved.

Release page:
<https://github.com/ViliHun609/MX-Bikes-Mod-manager-for-linux/releases>

![Screenshot](docs/screenshot.png)

## Features

- **Tabs per mod type** — Bikes, Tracks, Tyres, Rider, Misc, each shown as a card grid
  (all types and their folders are configurable in `appsettings.json`).
- **Instant enable/disable** — renames `mod.pkz` → `mod.pkz.disabled` (and the paired
  `mod/` asset folder), so nothing is copied and 12+ GB load instantly. State is derived
  from the filename, so manual changes made outside the app stay in sync.
- **Preview images** — cover art inside `.pkz` files is extracted and rendered
  (`capa.tga` for tracks, plus whatever preview image a mod ships), and images found in
  a mod's asset folder are used too. Bike `.pkz` files are usually PiBoSo-obfuscated,
  so tiles without any image fall back to a clean monogram.
- **Category chips** — Bikes are grouped by name rules into A-Kit, 85cc, MX1 250/450,
  MX2 125/250, MX3 300/500, SM1 450, SM2 250, SM Classic, Electric MX/SM and Adventure;
  Rider/Misc get chips from their subfolders (Helmets, Boots, Protections, Riders,
  Animations, Helmet Cams, Fonts…). Chips are ordered by mod count and the **Category**
  sort groups the grid by category, then name.
- **Install mods** — drag & drop anywhere in the window (a full-screen drop hint appears) or pick
  `.zip`, `.7z`, `.rar`, `.tar.gz`, a bare `.pkz` or a folder. Every install opens a
  confirmation dialog showing what was detected, the target path, and the type and
  subfolder — so boots go to `rider/boots`, helmets to `rider/helmets`, etc. Bare `.pkz`
  files are obfuscated, so the type is guessed from the file name and always confirmed.
- **Nested packaging normalisation** — game-layout packs wrapped several folders deep
  (`mods/rider/riders/…`, `MX Bikes/mods/rider/…`, `DownloadPack/mods/rider/…`) are
  detected for archives *and* dropped folders. Repeated `rider/rider` or `riders/riders`
  segments are collapsed, and changing the subfolder in the dialog retargets the tree
  without duplicating it.
- **Move source to Trash** — the install dialog has a checked “Move the downloaded file to
  the system Trash after installing” toggle (default controlled in Settings). Only
  successful installs are trashed; cancel/failure keeps the source. Uses `gio trash`
  (`trash-put` fallback), so it appears in the normal desktop trash and can be restored.
- **Bike paint jobs** — drop a `.pnt` file or a paint pack and the app detects it, asks
  which bike it belongs to (with a searchable bike picker, pre-filled when the bike name
  is in the file name) and installs it to `bikes/<bike>/paints/`. If the detection is
  wrong you can send it to Bikes, Rider, Tyres, Tracks or Misc instead.
- **Themes** — five dark palettes (Ember, Midnight, Forest, Violet, Mono) under
  **Settings → Theme**. Click a card to preview it live; Save keeps it, Cancel restores
  the previous one. The choice is stored as `ui.theme`, and `--theme <name>` overrides it
  for a single run.
- **Vector icons** — Bootstrap Icons and Phosphor Icons (MIT), Font Awesome Free
  (icons CC BY 4.0) and a custom dirt-bike silhouette for the Bikes tab, used across
  tabs, the install-type picker, empty states and toolbar buttons; no emoji, scales
  cleanly on HiDPI screens.
- **Non-destructive** — replaced files are backed up to `data/backups/…`, removed mods go
  to `data/trash/…`, and every operation is logged to `data/logs/app.log`.
- **Search, sort (name/category/size/newest), show all/enabled/disabled mods, bulk
  enable/disable/remove**, launch the game, open the mods folder, copy paths.
- **Responsive toolbar** — when the window is narrow, the sort, filter and bulk actions
  collapse into a single **Actions** menu, so nothing overlaps at the minimum width.
- **Smooth scrolling** — the mod grid eases mouse-wheel scrolls instead of jumping, with
  native touchpad inertia. Toggle it under **Settings → Smooth scrolling**.
- **Auto-detection** — finds the prefix via `libraryfolders.vdf` across native Steam
  libraries and Flatpak Steam; manual folder picker if that fails.
- **Portable** — config, cache, backups and logs all live inside this repo
  (or next to the AppImage), never in `~/.config`.
- **AppImage build** with `scripts/build-appimage.sh`.

## Requirements

- To build: .NET 10 SDK.
- To run the AppImage: nothing else (self-contained).
- MX Bikes installed through Steam/Proton and started at least once (so the prefix exists).

## Run from source

```bash
dotnet run --project src/MXBikesModManager
```

Headless diagnostics (no window, prints a scan summary):

```bash
dotnet run --project src/MXBikesModManager -- --scan
dotnet run --project src/MXBikesModManager -- --scan --mods "/path/to/…/MX Bikes/mods"
dotnet run --project src/MXBikesModManager -- --theme midnight
dotnet run --project src/MXBikesModManager -- --help
```

## Tests

```bash
dotnet test
```

119 tests cover scanning/pairing, name-based categories, toggling (including paired
folders that were toggled outside the app and previews surviving a rename), installs
(including zip-slip attempts, nested game layouts in archives and folders, type/subfolder
suggestions and confirmation, rider-gear paint detection, paint targeting and backups),
bulk actions, system-trash guards and category names with slashes, themes and icon
resolution, smooth-scroll maths, the enabled/disabled filter and responsive-toolbar
commands, TGA decoding (uncompressed + RLE), PiBoSo INI metadata, the metadata cache, and
Steam/Proton prefix detection.

## Configuration (`appsettings.json`)

Lookup order: `--config <path>` → next to the AppImage/executable → current directory →
repo root. The file is created automatically if it is missing.

A sanitized template is tracked as [`appsettings.example.json`](appsettings.example.json).
`appsettings.json` itself is gitignored and is created on first launch (or copy the
example if you want to customise it before starting).

```json
{
  "game": {
    "appId": "655500",
    "name": "MX Bikes",
    "modsRoot": "/home/you/.local/share/Steam/steamapps/compatdata/655500/pfx/drive_c/users/steamuser/My Documents/PiBoSo/MX Bikes/mods",
    "launchUri": "steam://rungameid/655500",
    "autoDetect": true
  },
  "data": { "root": "data" },
  "mods": {
    "disabledSuffix": ".disabled",
    "computeSizes": true
  },
  "modTypes": [
    {
      "key": "tracks",
      "folder": "tracks",
      "title": "Tracks",
      "pairedFolder": true,
      "installSubfolder": "Mods",
      "scanSubfolders": [ "Mods", "motocross", "supercross", "supermoto", "enduro" ],
      "categorizeBySubfolder": false
    }
  ],
  "ui": {
    "showPreviews": true,
    "hideDisabledByDefault": false,
    "smoothScrolling": true,
    "trashSourceAfterInstall": true,
    "theme": "ember"
  }
}
```

- `ui.theme` — one of `ember`, `midnight`, `forest`, `violet`, `mono`. Unknown values fall
  back to `ember`.
- `ui.smoothScrolling` — eased mouse-wheel scrolling in the mod grid (default `true`).
- `ui.trashSourceAfterInstall` — default state of the install dialog’s “move source to
  Trash” checkbox (default `true`).

- `modsRoot` — the game's mods folder inside the Proton prefix. Auto-detected when empty.
- `data.root` — relative paths resolve against the config file's folder, keeping
  everything in the repo (or next to the AppImage).
- `modTypes[].scanSubfolders` — subfolders to scan; `categorizeBySubfolder` turns them
  into filter chips (used for Rider/Misc).
- `modTypes[].icon` — icon key (`bike`, `track`, `tyre`, `rider`, `misc`, `paint`).
- `modTypes[].categoryRules` — ordered regex rules on the mod name for chips (first match
  wins), e.g. `{"name":"MX1 250/450","pattern":"^MX1OEM"}`. `defaultCategory` catches the
  rest; leave it empty to keep them uncategorised.
- `installSubfolder` — where installs go (tracks → `tracks/Mods`).

Everything can also be changed in the in-app **Settings** dialog.

## How enabling/disabling works

```
bikes/KTM_450SX.pkz        → bikes/KTM_450SX.pkz.disabled
bikes/KTM_450SX/paints/…   → bikes/KTM_450SX.disabled/paints/…
```

This is a rename on the same filesystem — instant, reversible, and safe for multi-GB
packs. If the game ever turns out to still scan disabled folders, remove that folder from
`scanSubfolders`.

> Close MX Bikes before toggling many mods; renaming files under a running game can
> confuse its mod cache.

## AppImage

```bash
scripts/build-appimage.sh
# → dist/MXBikesModManager-x86_64.AppImage
```

The script publishes a self-contained `linux-x64` build, assembles an `AppDir` with a
desktop entry and icon, and packages it with `appimagetool` (uses one from `PATH` or
downloads it into `data/tools/`). AppRun forwards arguments, so `--scan` works too.

When running the AppImage, put `appsettings.json` next to the `.AppImage` file (or pass
`--config`) and the app writes its `data/` folder next to it as well.

## Install from a source checkout

```bash
scripts/build-appimage.sh
scripts/install-desktop.sh
```

This copies the AppImage into `~/.local/opt/mxbikes-mod-manager/`, along with
`appsettings.json` and `data/` when they exist in the source checkout. It installs the
icon and a `.desktop` launcher, and refreshes the desktop/icon caches. No root is
required. Fresh installations create `appsettings.json` and `data/` on first launch.

- `--appimage <path>` installs a different build.
- `--uninstall` removes the launcher and AppImage and moves config/data to a timestamped backup.
- `--purge` removes everything.

See [`INSTALL.md`](INSTALL.md) for the full checklist, manual install and update notes.

Releases are published by the `Release` GitHub Actions workflow when a `v*` tag is pushed.
It builds the AppImage, creates the download bundle and attaches both to the GitHub
release. Live updates are intentionally not enabled yet.

## Project layout

```
INSTALL.md                        desktop install / update checklist
LICENSE                           MIT license
THIRD-PARTY-NOTICES.md            dependency and icon licenses
appsettings.example.json          tracked configuration template
appsettings.json                  local config (gitignored, created on first launch)
src/MXBikesModManager/
  Models/       config + mod entry models
  Services/     SteamLocator, ModScanner, PkzInspector, TgaDecoder,
                ThumbnailService, InstallService, ToggleService, SystemTrashService,
                MetadataCache, ConfigService, ThemeService, LogService
  ViewModels/   MainWindowViewModel, ModTypeViewModel, ModItemViewModel, ThemeOptionViewModel
  Behaviors/    SmoothScroll
  Views/        MainWindow, ModTypeView, Settings/InstallTarget/Message dialogs
  Assets/       icon (svg/png/ico)
tests/MXBikesModManager.Tests/    xUnit test suite
scripts/build-appimage.sh         AppImage packaging
scripts/install-desktop.sh        per-user desktop installer / uninstaller
.github/workflows/ci.yml          tests + AppImage build on push/PR
.github/workflows/release.yml     tag -> AppImage + download bundle release
data/                             runtime data (gitignored)
```

## Notes

- `.pkz` files are containers: tracks (and some tyres) are normal ZIPs, so their metadata
  and cover art can be read without extracting anything. Bike packs are obfuscated
  PiBoSo containers — metadata/preview is skipped for those.
- Previews are decoded in-process: TGA (uncompressed + RLE) is handled by a small custom
  decoder, PNG/JPEG/BMP/WebP by Avalonia/Skia.
- Scans only read ZIP central directories and file metadata, so ~200 mods / 13 GB scan in
  well under a second after the metadata cache is warm.
- Icons are from [Bootstrap Icons](https://icons.getbootstrap.com/) (MIT),
  [Phosphor Icons](https://phosphoricons.com/) (MIT) and
  [Font Awesome Free](https://fontawesome.com/) (icons CC BY 4.0), plus a custom
  dirt-bike silhouette traced from the user's reference image; all embedded as vector
  path geometries in `AppIcons`.
- Drag & drop diagnostics are written to `data/logs/app.log` (formats offered by the
  file manager, dropped item count, and resolved local paths).
- On Wayland sessions the app starts Avalonia's native Wayland backend, which supports
  file drag & drop from native file managers (the XWayland path on Hyprland cannot).
  Set `MXB_FORCE_X11=1` to force the XWayland backend if a compositor misbehaves.

## Development

GitHub Actions runs the test suite, verifies formatting, builds the AppImage and uploads
it as a workflow artifact on every push and pull request.

To publish a release, bump `<Version>` in `MXBikesModManager.csproj`, commit it, then
push a matching tag:

```bash
git tag v0.2.1
git push origin v0.2.1
```

The `Release` workflow validates the tag/version, builds the AppImage, creates the
`MXBikesModManager-0.2.1-linux-x86_64.tar.gz` bundle and attaches the assets plus
`SHA256SUMS` to the GitHub release.

## License

MIT — see [`LICENSE`](LICENSE). Third-party dependency and icon licenses are listed in
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
