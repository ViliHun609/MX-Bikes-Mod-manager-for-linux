# MX Bikes Mod Manager (Linux)

[![CI](https://github.com/ViliHun609/MX-Bikes-Mod-manager-for-linux/actions/workflows/ci.yml/badge.svg)](https://github.com/ViliHun609/MX-Bikes-Mod-manager-for-linux/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/ViliHun609/MX-Bikes-Mod-manager-for-linux)](https://github.com/ViliHun609/MX-Bikes-Mod-manager-for-linux/releases/latest)

> [!WARNING]
>
> This project is **100% vibe coded,** the only human in the project is my vision of how should a mod manager work for MX Bikes and the basics of what is the right technical approach on each new feature.
>
> But the code is always tested multiple times before a new release by multiple AI models. 
>
> Other than that I'm prompting AI to make this project and I have not read a single line of code. 
>
> 

A native Linux desktop companion for [MX Bikes](https://store.steampowered.com/app/655500/).
It manages the game's mods folder directly inside the Proton prefix, adds bike paints and
sound packs, installs the MXBMRP3 HUD, and keeps the whole install tidy — without Wine, a
Windows file manager, or copying files by hand.

Built with **Avalonia UI** and **.NET 10**.

![Screenshot](docs/screenshot.png)

## What this app is for

MX Bikes keeps its mods inside a Proton prefix: some are `.pkz` files, others are folders
with paints, sounds or assets. Doing that by hand means remembering paths, renaming files
to disable a mod, and guessing where a download should go.

This app is meant to replace that routine:

- **See what you have** — every mod as a card, grouped by type, with previews and sizes.
- **Install without guessing** — drop an archive or folder; the app detects the type,
  shows the target, and confirms before copying.
- **Add the extras** — bike paints and sound packs go into the chosen bike's folder.
- **One-click HUD** — install, update or remove the MXBMRP3 plugin from its official zip.
- **Undo safely** — replaced files are backed up, removed mods go to an app trash, and
  every operation is logged.
- **Stay portable** — config, cache, downloads, backups and logs live next to the app.

## At a glance

| Area | What it does |
| --- | --- |
| **Mods** | Tabs for Bikes, Tracks, Tyres, Rider and Misc; previews, categories, search, sort, sizes |
| **Enable / disable** | Instant rename in place (`mod.pkz` ↔ `mod.pkz.disabled`), including paired asset folders |
| **Bulk actions** | Select all, enable, disable and remove multiple mods at once |
| **Installing** | `.zip`, `.7z`, `.rar`, `.tar.gz`, bare `.pkz` and folders; drag & drop or file picker |
| **Bike paints** | `.pnt` files and paint packs, with a searchable bike picker |
| **Bike sounds** | `sfx.cfg` / `engine.scl` + WAV packs, installed into the bike folder and tracked for clean removal |
| **HUD plugin** | MXBMRP3 install / update / uninstall, verified against the official release |
| **Housekeeping** | Storage report for mods, cache, downloads, backups, trash and logs |
| **Look & feel** | Five dark themes with live preview, vector icons, smooth scrolling and a responsive toolbar |
| **Platform** | Linux + Steam/Proton, portable data, AppImage build |

## What can I install?

| Type | What you can drop | Goes to |
| --- | --- | --- |
| **Bikes** | `.pkz` files, bike packs, folders | `mods/bikes/` |
| **Tracks** | `.pkz` files, track packs, folders | `mods/tracks/Mods/` |
| **Tyres** | `.pkz` files, tyre packs | `mods/tyres/` |
| **Rider** | Boots, helmets, protections, rider models, animations, helmet cams, fonts | `mods/rider/<subfolder>/` |
| **Misc** | Fonts, pitboards and other extras | `mods/misc/<subfolder>/` |
| **Bike paints** | `.pnt` files, paint packs | `mods/bikes/<bike>/paints/` |
| **Bike sounds** | `sfx.cfg`, `engine.scl`, `.wav` / `.ogg` packs | `mods/bikes/<bike>/` |
| **HUD plugin** | The official `mxbmrp3.zip` | `<game>/plugins/` |

Archives can be `.zip`, `.7z`, `.rar`, `.tar.gz` or a plain folder. Bare `.pkz` files are
usually obfuscated, so the type is guessed from the name and always confirmed before
installing.

## Quick start

1. Download the latest **`MXBikesModManager-*-linux-x86_64.tar.gz`** from the
   [release page](https://github.com/ViliHun609/MX-Bikes-Mod-manager-for-linux/releases/latest).
2. Extract it and run `./install-desktop.sh`.
3. Launch **MX Bikes Mod Manager** from your app menu.
4. Drop a mod archive anywhere in the window, or use **Install mod…**.

The app auto-detects the Proton prefix. If it can't, pick the mods folder in
**Settings**; the game must have been started at least once.

You can also download the raw `MXBikesModManager-x86_64.AppImage` and
`install-desktop.sh` into the same folder and run the installer. See
[`INSTALL.md`](INSTALL.md) for manual install, uninstall and troubleshooting.

> There is no built-in updater yet. To update, download a newer release and run the
> installer again — your config and data are preserved. A self-updater is planned in
> [`TODO.md`](TODO.md).

## Modding

### Cards, toggling and search

- Each mod type is a tab with a card grid: preview, name, size, category and enabled state.
- Previews come from cover art inside track `.pkz` files (`capa.tga`), images in the mod's
  asset folder, or a clean monogram fallback.
- Bikes are grouped by name rules into A-Kit, 85cc, MX1 250/450, MX2 125/250,
  MX3 300/500, SM1 450, SM2 250, SM Classic, Electric MX/SM and Adventure. Chips are
  ordered by count and the **Category** sort groups the grid.
- The checkbox on a tile enables or disables the mod instantly. A paired asset folder is
  renamed with it, and state is read from the filename, so changes made outside the app
  stay in sync.
- **Show** filters the grid to all, enabled-only or disabled-only mods. Search, sort
  (name/category/size/newest), category chips and bulk actions all work together.
- On narrow windows the sort, filter and bulk actions collapse into an **Actions** menu.

Toggling is a rename on the same filesystem — instant, reversible and safe for multi-GB
packs:

```
bikes/KTM_450SX.pkz        → bikes/KTM_450SX.pkz.disabled
bikes/KTM_450SX/paints/…   → bikes/KTM_450SX.disabled/paints/…
```

Close MX Bikes before toggling many mods; renaming files under a running game can confuse
its mod cache.

### Installing mods

- Drag & drop anywhere, or pick archives/folders from the file dialog.
- The app detects the mod type and subfolder (boots → `rider/boots`, helmets →
  `rider/helmets`, etc.) and shows the target before copying.
- Nested game layouts such as `mods/rider/riders/…`, `MX Bikes/mods/rider/…` or
  `DownloadPack/mods/rider/…` are normalised, and duplicate `rider/rider` segments are
  collapsed.
- Replaced files are backed up to `data/backups/…`; failed installs leave the source alone.
- Optionally move the downloaded archive to the system Trash after a successful install.

### Bike paints

Drop a `.pnt` file or a paint pack. The app detects it, asks which bike it belongs to
(pre-filled when the bike name is in the filename), and installs to
`bikes/<bike>/paints/`. If the detection is wrong, the destination can be changed in the
same dialog.

### Bike sounds

Sound packs are not `mods/` entries: the game reads `sfx.cfg`, `engine.scl` and the WAVs
from the bike's own folder.

- Drop the pack (folder, `.zip`, `.7z` or `.rar`) and choose **Bike sound**, then the bike.
  Packs containing `sfx.cfg`/`engine.scl` plus audio are detected automatically.
- A single wrapper folder is flattened; `paints/` and README/licence docs are skipped;
  replaced files are backed up.
- **Bikes tab → Bike sounds…** lists tracked packs. Each row has **Open folder**; removal
  deletes the files the pack added and restores the ones it replaced — paints, models and
  physics are untouched.
- The same window lists **Detected on disk** sound files that were not installed through
  the manager. Removal only deletes those detected files and warns that no backups exist.
  Stock sounds shipped with a bike mod can appear there too, so remove only what you added.
- Only manager-installed packs are tracked automatically. Manually copied files are never
  guessed at or deleted without the explicit Detected-on-disk action.

## HUD plugin (MXBMRP3)

[MXBMRP3](https://mxb-mods.com/mxbmrp3/) is an optional, widely used HUD plugin. The
manager installs it from the official `mxbmrp3.zip` release archive — not from the Windows
`.exe`/`.msi` installers, which would need Wine/Proton.

- Open **Settings → Game plugins → Manage…**, or use the status-bar **HUD plugin** button.
- Choose **Download the latest release**, a cached archive, or an `mxbmrp3.zip` you already
  have.
- Files go to `<game>/plugins/mxbmrp3.dlo` and `plugins/mxbmrp3_data/`, including the
  licence notices. The game's native `proxy64.dlo`, `proxy_udp64.dlo` and `xinput64.dli`
  are never touched.
- **Uninstall** removes the DLO, its data folder and any leftover
  `mxbmrp3_uninstall.exe`. The plugin's own settings are kept unless you tick
  **Also remove MXBMRP3's own settings, HUD profiles and logs**.
- The installed version is read from the DLO itself, so installs made with the upstream
  Setup.exe are recognised too.
- Close MX Bikes before installing, updating or removing the plugin.

The same actions are available headlessly — see [CLI](#cli).

## Storage report

**Settings → Storage report…** (or **Storage** in the status bar) shows where the space
goes:

- game mods per type, with counts, enabled/disabled split and total size;
- app data: metadata cache, downloads, backups, app trash, logs, tools, bike-sound records
  and unknown leftover folders;
- free space for the mods and data volumes;
- **Copy report** for a bug report, and **Refresh** after cleanup.

Rows are proportional to their section, with exact byte counts in tooltips.

## CLI

The AppImage and source build accept:

| Command | Purpose |
| --- | --- |
| `--scan` | Scan the mods folder and print a summary, then exit |
| `--plugin-status` | Show the MXBMRP3 install state and latest version |
| `--install-mxbmrp3` | Install or update the HUD plugin |
| `--uninstall-mxbmrp3` | Remove the HUD plugin (settings kept) |
| `--storage-report` | Print the storage report and exit |
| `--config <path>` | Use a specific `appsettings.json` |
| `--mods <folder>` | Override the mods folder for one run |
| `--game <folder>` | Override the game install folder |
| `--tab <key>` | Open on a specific mod type |
| `--theme <name>` | Override the theme for one run |
| `--help` | Show all options |

Extra flags: `--from <mxbmrp3.zip>` installs a local HUD archive, `--remove-settings`
also deletes the plugin's settings during uninstall, and `--json` makes
`--storage-report` machine-readable.

<details>
<summary><strong>CLI examples</strong></summary>

```bash
./MXBikesModManager-x86_64.AppImage --scan
./MXBikesModManager-x86_64.AppImage --scan --mods "/path/to/…/MX Bikes/mods"
./MXBikesModManager-x86_64.AppImage --plugin-status
./MXBikesModManager-x86_64.AppImage --install-mxbmrp3 --from ~/Downloads/mxbmrp3.zip
./MXBikesModManager-x86_64.AppImage --uninstall-mxbmrp3 --remove-settings
./MXBikesModManager-x86_64.AppImage --storage-report --json
./MXBikesModManager-x86_64.AppImage --theme midnight
```

</details>

## Configuration

Settings live in `appsettings.json`. The lookup order is `--config <path>` → next to the
AppImage/executable → current directory → repo root. The file is created on first launch;
[`appsettings.example.json`](appsettings.example.json) is the tracked template.

Most things can be changed in the in-app **Settings** dialog. The file is for advanced
cases: custom mod types/folders, category rules, theme defaults and release URLs.

<details>
<summary><strong>Example configuration</strong></summary>

```json
{
  "game": {
    "appId": "655500",
    "name": "MX Bikes",
    "modsRoot": "/home/you/.local/share/Steam/steamapps/compatdata/655500/pfx/drive_c/users/steamuser/My Documents/PiBoSo/MX Bikes/mods",
    "installRoot": "/home/you/.local/share/Steam/steamapps/common/MX Bikes",
    "autoDetectInstallRoot": true,
    "launchUri": "steam://rungameid/655500",
    "autoDetect": true
  },
  "data": { "root": "data", "downloads": "downloads", "sounds": "sounds" },
  "mods": { "disabledSuffix": ".disabled", "computeSizes": true },
  "plugins": {
    "mxbmrp3": {
      "downloadUrl": "https://github.com/thomas4f/mxbmrp3/releases/latest/download/mxbmrp3.zip",
      "versionUrl": "https://github.com/thomas4f/mxbmrp3/releases/latest/download/mxbmrp3.cdx.json"
    }
  },
  "ui": {
    "showPreviews": true,
    "hideDisabledByDefault": false,
    "smoothScrolling": true,
    "trashSourceAfterInstall": true,
    "theme": "ember"
  }
}
```

</details>

Key settings:

- `game.modsRoot` — the game's mods folder inside the Proton prefix; auto-detected.
- `game.installRoot` — the game folder containing `mxbikes.exe` and `plugins/`;
  auto-detected from `appmanifest_<appId>.acf`.
- `data.*` — portable data folders (`cache`, `downloads`, `backups`, `trash`, `logs`,
  `sounds`).
- `ui.theme` — `ember`, `midnight`, `forest`, `violet` or `mono`.
- `ui.hideDisabledByDefault` — start tabs on the **Enabled only** filter.
- `ui.smoothScrolling` — eased mouse-wheel scrolling in the mod grid.
- `ui.trashSourceAfterInstall` — default for the install dialog's Trash checkbox.
- `modTypes[]` — custom type folders, subfolders, icons and category regex rules.
- `plugins.mxbmrp3.*` — official HUD archive and metadata URLs; change only if the
  release moves.

<details>
<summary><strong>Advanced configuration: mod types, categories and portable data</strong></summary>

- `game.appId`, `game.name`, `game.launchUri` — used for Steam prefix detection and the
  **Launch** button.
- `game.autoDetect` — re-detect `modsRoot` on startup when it is empty.
- `data.root` — relative paths resolve against the config file's folder, so config, cache,
  downloads, backups, trash, logs and sound records stay next to the app (or the AppImage),
  never in `~/.config`.
- `mods.disabledSuffix` — suffix used for disabling (`".disabled"` by default).
- `mods.computeSizes` — compute mod sizes while scanning.

`modTypes` is fully configurable. Each entry maps a game folder to a tab:

```json
{
  "key": "rider",
  "folder": "rider",
  "title": "Rider",
  "icon": "rider",
  "pairedFolder": false,
  "installSubfolder": "",
  "scanSubfolders": [ "riders", "helmets", "boots", "protections", "animations", "helmetcams", "fonts" ],
  "categorizeBySubfolder": true,
  "categoryRules": [],
  "defaultCategory": ""
}
```

- `scanSubfolders` — subfolders to scan. With `categorizeBySubfolder`, they become filter
  chips (used by Rider/Misc).
- `installSubfolder` — where new installs go (Tracks use `Mods`).
- `icon` — `bike`, `track`, `tyre`, `rider`, `misc` or `paint`.
- `categoryRules` — ordered regex rules on the mod name (first match wins), e.g.
  `{ "name": "MX1 250/450", "pattern": "^MX1OEM" }`. `defaultCategory` catches the rest;
  leave it empty to keep them uncategorised.
- `pairedFolder` — rename a matching `<name>/` asset folder together with `<name>.pkz`
  when toggling.

</details>

## Build and run

<details>
<summary><strong>Run from source, build the AppImage, tests</strong></summary>

Run from source:

```bash
dotnet run --project src/MXBikesModManager
```

Build the AppImage:

```bash
scripts/build-appimage.sh
# → dist/MXBikesModManager-x86_64.AppImage
```

The script publishes a self-contained `linux-x64` build, assembles an `AppDir` with a
desktop entry and icon, and packages it with `appimagetool` (from `PATH` or downloaded into
`data/tools/`). AppRun forwards arguments, so `--scan` works too.

Install from a source checkout:

```bash
scripts/build-appimage.sh
scripts/install-desktop.sh
```

This copies the AppImage to `~/.local/opt/mxbikes-mod-manager/`, installs the icon and
launcher, and preserves existing config/data. `--uninstall` keeps config/data in a backup;
`--purge` removes everything. See [`INSTALL.md`](INSTALL.md) for the full checklist.

Tests:

```bash
dotnet test
```

**157 tests** cover scanning/pairing, categories, toggling, installs (zip-slip, nested
layouts, type/subfolder choices, paints and backups), bulk actions, trash guards, themes,
icons, smooth scrolling, the enabled/disabled filter, TGA/INI parsing, the metadata cache,
Steam/Proton detection, the HUD plugin, bike sounds (including untracked files) and the
storage report.

When running the AppImage, place `appsettings.json` and `data/` next to the `.AppImage`
file, or pass `--config`.

</details>

## Requirements

- To build: .NET 10 SDK.
- To run the AppImage: nothing else (self-contained).
- MX Bikes installed through Steam/Proton and started at least once, so the prefix exists.
- Internet access is only needed for the optional MXBMRP3 HUD download.

## Project notes

<details>
<summary><strong>Technical notes, project layout and development</strong></summary>

- `.pkz` files are containers: tracks (and some tyres) are normal ZIPs, so metadata and
  cover art can be read without extracting. Bike packs are obfuscated PiBoSo containers,
  so previews/metadata are skipped for those.
- Previews are decoded in-process: TGA (uncompressed + RLE) by a small custom decoder,
  PNG/JPEG/BMP/WebP by Avalonia/Skia.
- Scans read ZIP central directories and file metadata, so ~200 mods / 13 GB scan in well
  under a second after the metadata cache is warm.
- Icons come from Bootstrap Icons (MIT), Phosphor Icons (MIT) and Font Awesome Free
  (icons CC BY 4.0), plus a custom dirt-bike silhouette; all embedded as vector paths in
  `AppIcons`.
- Drag & drop diagnostics are written to `data/logs/app.log`.
- On Wayland the app starts Avalonia's native backend, which supports file drag & drop
  from native file managers. Set `MXB_FORCE_X11=1` to force XWayland if a compositor
  misbehaves.

Project layout:

```
INSTALL.md                        desktop install / update checklist
LICENSE                           MIT license
THIRD-PARTY-NOTICES.md            dependency and icon licenses
appsettings.example.json          tracked configuration template
src/MXBikesModManager/
  Models/       config + mod entry models
  Services/     SteamLocator, ModScanner, PkzInspector, TgaDecoder,
                ThumbnailService, InstallService, ToggleService, SystemTrashService,
                PluginInstaller, BikeSoundService, StorageReportService,
                MetadataCache, ConfigService, ThemeService, LogService
  ViewModels/   MainWindowViewModel, ModTypeViewModel, ModItemViewModel
  Views/        MainWindow, ModTypeView, Settings/InstallTarget/PluginInstall/
                BikeSounds/StorageReport/Message dialogs
  Assets/       icon (svg/png/ico)
tests/MXBikesModManager.Tests/    xUnit test suite
scripts/build-appimage.sh         AppImage packaging
scripts/install-desktop.sh        per-user desktop installer / uninstaller
.github/workflows/                CI and release workflows
data/                             runtime data (gitignored)
```

Releases are published by the `Release` workflow when a `v*` tag is pushed. The tag must
match `<Version>` in `MXBikesModManager.csproj`:

```bash
git tag v0.2.6
git push origin v0.2.6
```

The workflow runs tests, builds the AppImage and bundle, and attaches both plus
`SHA256SUMS` to the GitHub release.

</details>

## License

MIT — see [`LICENSE`](LICENSE). Third-party dependency and icon licenses are listed in
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
