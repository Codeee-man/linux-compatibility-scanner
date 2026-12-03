# Linux Compat Checker

A small, open-source, **read-only** Windows desktop app that lists the applications and games installed on your PC
and tells you how well each one works on Linux — before you switch.

- Scans the Windows registry, Steam, GOG and the Epic Games Launcher (read-only, nothing is changed).
- Checks official public sources first (verified Flathub apps, ProtonDB, the GOG catalog, AreWeAntiCheatYet) and a
  curated community database second.
- Works offline, sends no telemetry and never transmits your app list, paths or user name.
- Exports apps it does not know yet as sanitized JSON so you can contribute a rating.

## Compatibility tiers

| Tier | Meaning |
|---|---|
| **Full** | Runs smoothly on Linux with performance equal to or better than Windows. |
| **Partial** | Runs within acceptable limits, but with lower performance or minor workarounds. |
| **Bad** | Runs with significantly degraded performance, major issues or broken functionality. |
| **None** | Does not work on Linux. |
| **Unknown** | No verdict yet: not in any source, or (for games) no platform rating. Desktop apps can be exported and [contributed](CONTRIBUTING.md). |

Ratings describe the **Windows desktop application itself**, running natively or through Wine / Proton. A web app,
PWA or native alternative never raises a rating — such apps are `None`, and the notes point to the alternatives.

## How it works

1. **Scan (read-only).**
   - **Windows apps:** the Uninstall registry keys. OS components, runtimes, SDK parts, drivers, background
     services/updaters, browser-installed web apps (PWAs) and game bonus content are filtered out.
   - **Steam:** `libraryfolders.vdf` and `appmanifest_*.acf` files.
   - **GOG:** the GOG registry keys (public game ID and name only).
   - **Epic Games:** the launcher's install manifests (`*.item`) — title, public catalog identifiers and
     install/category flags only, never install locations, executables or account IDs. Incomplete installs, Unreal
     Engine builds, plugins and DLC are skipped.
2. **Check.**
   - **Steam games:** [ProtonDB](https://www.protondb.com/) by public AppID.
   - **GOG games:** the official GOG product API by public game ID (native Linux build available?).
   - **Epic Games titles:** [AreWeAntiCheatYet](https://areweanticheatyet.com/), matched locally by catalog
     namespace or title. Blocked anti-cheat → `None`; otherwise `Unknown` with a pointer to Heroic / Lutris / Wine.
   - **Anti-cheat:** anti-cheat that AreWeAntiCheatYet lists as *Broken* or *Denied* on Linux marks any game `None`.
   - **Desktop apps:** Flathub's AppStream catalog (*verified* publishers only), then the community database
     [`data/apps-db.json`](data/apps-db.json). Games installed by their own launchers (Riot Client, Battle.net, EA app,
     Ubisoft Connect) appear only in the registry; when neither source knows them, their exact title is checked
     against the AreWeAntiCheatYet data already downloaded for the scan (e.g. VALORANT → `None`).
   - Store games are verified **only** through their platforms, never through the community database.
3. **Contribute.** Export `Unknown` desktop apps as sanitized JSON and add a rating via pull request
   ([CONTRIBUTING.md](CONTRIBUTING.md)).

## Download

Every [GitHub Release](../../releases) ships two Windows 10/11 x64 executables (no .NET installation required) and
`SHA256SUMS.txt`:

| File | When to use |
|---|---|
| `LinuxCompatChecker-Setup-<version>-win-x64.exe` | **Installer (recommended, fastest startup).** Installs for your user only — no admin rights or UAC prompt — into `%LOCALAPPDATA%\Programs\LinuxCompatChecker`, with a Start Menu shortcut, an optional desktop shortcut and a normal uninstaller in *Settings → Apps*. Silent install: `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`. |
| `LinuxCompatChecker-Portable-<version>-win-x64.exe` | **Portable.** A single file, nothing installed — just run it. The first start is slightly slower than the installed version. |

Verify a download in PowerShell and compare it with `SHA256SUMS.txt`:

```powershell
(Get-FileHash .\LinuxCompatChecker-Setup-0.7.0-win-x64.exe -Algorithm SHA256).Hash.ToLower()
```

**Unsigned builds.** Releases are Authenticode-signed only when the maintainers have a code-signing certificate
configured; until then they are **unsigned**. Windows SmartScreen may show *"Windows protected your PC"* on first run
(*More info → Run anyway*), **Smart App Control** (Windows 11) may block unsigned apps outright, and some antivirus
products may scan or briefly quarantine a new file. Check the SHA-256 checksum before allowing it, or build from source.
Whether a file is signed is shown under *Properties → Digital Signatures*.

The app never updates itself or checks for updates; get new versions from the Releases page.

## Using the app

Nothing is scanned and no network request is made until you click **`Scan System`**.

- **Top bar:** `LOG` toggles the live scan log, `[ SETTINGS ]` opens the settings, `SCAN` / `RESCAN` starts a scan and
  becomes `CANCEL` while one runs.
- **Filters:** `ALL` / `FULL` / `PARTIAL` / `BAD` / `NONE` / `UNKNOWN` tabs with live counts, `ALL` / `APPS` / `GAMES`,
  and a search box (name or publisher).
- **Results:** one row per app or game with a dim subline (`APP · Publisher · note`, `GAME · Steam ID 730 · ProtonDB:
  Gold`, `GAME · Epic Games · …`), a colored status badge, a `SOURCE ↗` link (https only, opens in your browser) and,
  for `UNKNOWN` rows, an export checkbox.
- **Settings:** 5 accent colors (Matrix Green, Vivid Orange, Cyan, Amber, Silver — the whole interface is re-tinted),
  3 fonts (VT323, Mono, Sans), **offline mode** and auto-open log. Saved to `%APPDATA%\LinuxCompatChecker\settings.json`.

**Offline mode** makes no network requests at all: desktop apps are checked against the bundled community database
only, and games are shown as `Unknown` (*Offline / lookup unavailable*).

**Exporting Unknown apps:** tick the `UNKNOWN` rows (or `Select all unknown`), click `Export Unknown (N)` and save
`unknown-apps.json`. It contains only sanitized public metadata (`id`, `name`, `aliases`, `publisher`, `status`,
`notes`, `sourceUrl`), ready to complete and submit (see [CONTRIBUTING.md](CONTRIBUTING.md)).

## Privacy

- **Single purpose and read-only.** The app only scans, checks and exports. It never modifies your system, never asks
  for administrator rights, has no updater, ads, accounts or telemetry. It writes only its settings file, the files
  you export and, after an unexpected error, a local `crash.log`.
- **Network.** With offline mode off, a scan contacts exactly these four public, read-only endpoints — nothing at
  launch, nothing in offline mode. Requests carry only a generic User-Agent; no cookies, credentials or bodies.

  | Endpoint | What is sent |
  |---|---|
  | `https://www.protondb.com/api/v1/reports/summaries/{appId}.json` | a public Steam AppID |
  | `https://api.gog.com/products/{gameId}` | a public numeric GOG game ID |
  | `https://raw.githubusercontent.com/AreWeAntiCheatYet/AreWeAntiCheatYet/master/games.json` | nothing (bulk download, matched locally) |
  | `https://dl.flathub.org/repo/appstream/x86_64/appstream.xml.gz` | nothing (bulk download, matched locally) |

  Installed application names are never sent anywhere.
- **No personal data.** File paths, Windows user, machine and domain names, SIDs and hardware IDs are never
  transmitted, logged or written to exports.
- **Local crash log.** After an unexpected error the app shows *Unexpected error — details saved to crash.log.* The
  summary in `%LOCALAPPDATA%\LinuxCompatChecker\crash.log` (overwritten each time, never uploaded) contains only the
  app and OS version, exception type names, sanitized messages and method names. Attach it to a bug report only if
  you want to.

## Building from source

Requirements: the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). The app runs on Windows 10/11; the
solution also builds and its tests run on Linux and macOS (with a Microsoft-built SDK).

```bash
dotnet restore
dotnet build -c Release
dotnet test -c Release
```

Publish the two release builds (the same settings as `.github/workflows/build-exe.yml`, which runs only when a GitHub
Release is published or when started manually):

```bash
dotnet publish src/LinuxCompatChecker.App/LinuxCompatChecker.App.csproj -p:PublishProfile=installer-win-x64
dotnet publish src/LinuxCompatChecker.App/LinuxCompatChecker.App.csproj -p:PublishProfile=portable-win-x64
```

Then build the installer on Windows with [Inno Setup 6.3+](https://jrsoftware.org/isinfo.php):
`iscc installer\LinuxCompatChecker.iss` (output in `dist\`).

## Repository layout

```
├─ src/
│  ├─ LinuxCompatChecker.Core/          scanners (registry, Steam, GOG, Epic), compatibility sources, community
│  │                                    database loader, export and crash-log sanitizers, design-system palette
│  ├─ LinuxCompatChecker.Presentation/  WPF-free view models and services (unit-tested on any OS)
│  └─ LinuxCompatChecker.App/           WPF desktop app: views, flat terminal theme, publish profiles, VT323 font
├─ tests/LinuxCompatChecker.Tests/      xUnit tests (scanners, sources, view models, database, privacy, packaging)
├─ data/
│  ├─ apps-db.json                      curated community database (desktop apps and launchers)
│  └─ apps-db.schema.json               JSON Schema (Draft 2020-12)
├─ installer/
│  ├─ LinuxCompatChecker.iss            Inno Setup script (per-user Setup .exe)
│  └─ sign.ps1                          optional Authenticode signing used by the release workflow
├─ scripts/                             release-notes helpers (changelog extraction, GitHub Release body)
├─ .github/workflows/                   ci.yml (build, test, schema) · build-exe.yml (release builds)
├─ CHANGELOG.md · CONTRIBUTING.md · CLAUDE.md (project rules and design system)
└─ LICENSE · THIRD-PARTY-NOTICES.md
```

## Contributing

Ratings for desktop apps the checker does not know yet are very welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE). Third-party components (the bundled VT323 font under the SIL Open Font License 1.1 and the .NET
runtime included in the self-contained builds) are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
