# CLAUDE.md — Linux Compat Checker

Permanent instructions for AI assistants and human contributors working in this repository.
These rules are **non-negotiable**. If a request conflicts with them, stop and ask.

---

## 1. Project rules

### Single purpose
The application does exactly three things:
1. Scan locally installed Windows applications and games.
2. Check their Linux compatibility against the curated community database (`data/apps-db.json`) and public
   compatibility sources.
3. Let the user export unrecognized (`Unknown`) entries as sanitized JSON snippets ready for a community pull
   request into `data/apps-db.json`.

Do **not** add: auto-updaters, update checks or update notifications, telemetry, analytics, crash reporting
to remote services, accounts/sign-in, ads, system-modifying tools (installers, tweakers, cleaners, registry
editors, Wine/Proton managers), or any unrelated feature.

### Read-only
The app never modifies the system: no registry writes, no file changes outside its own settings file
(`%APPDATA%\LinuxCompatChecker\settings.json`), its local sanitized crash summary
(`%LOCALAPPDATA%\LinuxCompatChecker\crash.log`, written only after an unhandled exception, never uploaded) and files
the user explicitly exports, no elevation (`app.manifest` stays `asInvoker`), no background services, no scheduled
tasks.

### Zero telemetry, zero PII (privacy-by-design)
- No personal data may ever be transmitted externally or written into exported JSON: **no local file paths,
  Windows user names, machine names, domain names, SIDs, hardware IDs, e-mail addresses, install locations,
  uninstall strings or registry key paths.**
- Exports go only through `UnknownAppExportEntry.TryCreate(...)` + `UnknownAppExporter.ToJson(...)`, which run
  every text field through `ExportSanitizer`. Never serialize raw scan data.
- Never add a property to `UnknownAppExportEntry` that can carry a path or identity (a test enforces this).
- Network calls may send **only** public numeric store IDs (Steam AppID, GOG game ID) — never installed application
  names (that would leak the user's software inventory), never anything machine- or user-specific — and must not send
  identifying headers beyond a generic User-Agent. Catalog-style sources download a public bulk file once per scan and
  match locally in memory. Never query a search endpoint with installed app names.
- Local settings contain UI preferences only (accent, font, offline mode, auto-open log).
- `crash.log` is built only by `CrashReportFormatter` (exception type names, `ExportSanitizer`-sanitized messages,
  stack frames with source-file locations removed, app/OS version). Never write raw `Exception.ToString()`, paths or
  identities to it; the LOG drawer shows only the exception type name.

## 2. Branch & PR workflow

- **Never commit or push directly to `main`.**
- All work happens on `dev` (create it from `main` if it does not exist).
- When builds and tests pass, push `dev` and open a pull request **`dev` → `main`**.
- **Always assign every new pull request to the maintainer `Codeee-man` for review** (as assignee, e.g.
  `gh api -X POST repos/Codeee-man/linux-compatibility-scanner/issues/<n>/assignees -f "assignees[]=Codeee-man"`).
  PRs opened through the maintainer's own account cannot carry a formal review request (GitHub rejects requesting a
  review from the PR author), so the assignment is the review signal.
- Conventional commits (`feat:`, `fix:`, `docs:`, `ci:`, `test:`, `chore:`, `refactor:`, `data:`).
- **Changelog:** every feature, fix or database PR on `dev` MUST add a concise, user-facing bullet under
  `## [Unreleased]` in `CHANGELOG.md` (Keep a Changelog subsections such as `### Added`, `### Fixed`, `### Changed`).
  Before tagging a release, move the `## [Unreleased]` entries under `## [<version>] - YYYY-MM-DD`, leave a fresh empty
  `## [Unreleased]` header at the top and update the link references at the bottom. That section becomes the
  *What's Changed* part of the GitHub Release notes.
- Never commit `bin/`, `obj/`, `publish/`, test results, local settings files, exports or secrets.

## 3. Build, test & architecture

### Commands
```bash
dotnet restore
dotnet build -c Release            # must produce 0 warnings (TreatWarningsAsErrors is on)
dotnet test -c Release
```

Validate the database against its schema (same as CI):
```bash
pip install check-jsonschema==0.35.0
check-jsonschema --schemafile data/apps-db.schema.json data/apps-db.json
```

Publish exactly like `build-exe.yml` (both builds are self-contained win-x64 with **ReadyToRun** for fast startup):
```bash
# Installer payload: unpacked folder (fastest startup), packaged by installer/LinuxCompatChecker.iss
dotnet publish src/LinuxCompatChecker.App/LinuxCompatChecker.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishReadyToRun=true -p:DebugType=none -o publish/installer
# Portable run-only exe: single file WITHOUT compression (no decompression on launch)
dotnet publish src/LinuxCompatChecker.App/LinuxCompatChecker.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:PublishReadyToRun=true -p:DebugType=none -o publish/portable
```
The same settings live in `Properties/PublishProfiles/installer-win-x64.pubxml` and `portable-win-x64.pubxml`.
Build the installer on Windows with Inno Setup 6.3+: `iscc /DMyAppVersion=0.7.0 installer\LinuxCompatChecker.iss`
(add `/DEnableSigning "/Slccsign=pwsh -NoProfile -File $q<repo>\installer\sign.ps1$q -Path $f"` to sign).

Building on Linux/macOS works through `EnableWindowsTargeting` (the WPF app compiles but cannot run), but it
requires a **Microsoft-built** .NET SDK; distro source-built SDKs (e.g. Ubuntu's `dotnet-sdk-8.0`) lack the
`Microsoft.NET.Sdk.WindowsDesktop` targets. Tests (Core + Presentation view models) run on any OS.

### Solution layout
```
LinuxCompatChecker.sln
├─ src/LinuxCompatChecker.Core/        net8.0 class library, no UI dependencies
│  ├─ Models/                          CompatibilityStatus, AppDatabaseEntry, UnknownAppExportEntry,
│  │                                   AppSettings, AccentPreset, FontPreset
│  ├─ Data/                            CompatJson (shared JSON options), AppDatabase (embedded apps-db.json)
│  ├─ Scanning/                        ScannedApp, IAppScanner, ScanResultDeduplicator (store entries win)
│  │  ├─ Registry/                     IRegistryReader, WindowsRegistryReader (read-only), WindowsRegistryScanner,
│  │  │                                RegistryNoiseFilter
│  │  ├─ Steam/                        VdfParser, SteamFileParser, SteamLocator, SteamLibraryScanner
│  │  ├─ Gog/                          GogLibraryScanner (reads only gameID / gameName)
│  │  └─ Epic/                         EpicGamesScanner (*.item manifests; public fields only), EpicManifest
│  ├─ Compatibility/                   NameNormalizer, LocalAppDatabaseResolver, ProtonDbClient, GogCatalogClient,
│  │  │                                AntiCheatClient, AntiCheatDataset, CompatibilityResult, ScanOrchestrator
│  │  └─ External/                     IExternalAppCompatibilitySource, FlathubAppStreamClient/Parser/Catalog
│  ├─ Diagnostics/                     ScanLog, ScanLogEvent (LOG drawer feed), CrashReportFormatter (zero-PII crash.log)
│  ├─ IO/                              IFileSystem, PhysicalFileSystem (read-only)
│  ├─ Export/                          ExportSanitizer, IdGenerator, UnknownAppExporter
│  └─ Theming/ThemePalette.cs          single source of truth for design-system colors, fonts, sizes
├─ src/LinuxCompatChecker.Presentation/ net8.0 WPF-free presentation layer (unit-tested on any OS)
│  ├─ Mvvm/                            ObservableObject, RelayCommand, AsyncRelayCommand
│  ├─ ViewModels/                      MainViewModel, ScanResultRowViewModel, SettingsViewModel,
│  │                                   FilterOptionViewModel, PresetOptionViewModel, ScanState
│  ├─ Services/                        SettingsService (local JSON), IScanService, IDialogService, IExportService,
│  │                                   IUrlLauncher + SafeUrl (https-only guard), IUiDispatcher
│  └─ Theming/                         ThemeKeys (resource keys), ThemeResourcePlan (settings → key values)
├─ src/LinuxCompatChecker.App/         net8.0-windows WPF app (AssemblyName: LinuxCompatChecker) — views + adapters
│  ├─ Services/ThemeService.cs         applies ThemeResourcePlan as DynamicResource brushes/fonts, live redraw
│  ├─ Services/ScanServices.cs         IScanService composition root (idle until the user starts a scan)
│  ├─ Services/WpfDialogService.cs     SaveFileDialog + modal SettingsWindow
│  ├─ Services/ShellUrlLauncher.cs     re-validates https before Process.Start(UseShellExecute = true)
│  ├─ Services/WpfDispatcher.cs        IUiDispatcher over the WPF Dispatcher
│  ├─ Themes/Theme.xaml                accent-tinted flat terminal control styles (buttons, CTA, tabs, checkbox,
│  │                                   search box, scrollbars, virtualized list, table frame, progress bar, tooltip)
│  ├─ Interop/DwmWindowStyling.cs      flat dark native title bar (best effort)
│  ├─ Assets/Fonts/VT323-Regular.ttf   bundled font (SIL OFL 1.1, see OFL.txt)
│  ├─ Services/CrashLogWriter.cs       sanitized local crash.log (Dispatcher/AppDomain/TaskScheduler handlers in App)
│  ├─ Properties/PublishProfiles/      installer-win-x64 (unpacked R2R) and portable-win-x64 (single-file R2R)
│  ├─ MainWindow.xaml                  top bar, filter bar, framed results table, LOG drawer, status & action area
│  └─ SettingsWindow.xaml              compact [ SETTINGS ] modal dialog
├─ installer/LinuxCompatChecker.iss   Inno Setup script (per-user, no UAC, optional SignTool); packaging only
├─ installer/sign.ps1                 optional Authenticode signing (only when both PFX secrets are configured)
├─ scripts/extract_changelog.py       prints the CHANGELOG.md section for a tag (falls back to [Unreleased])
├─ scripts/release_notes.py           builds the GitHub Release body (overview, changes, downloads table)
├─ tests/LinuxCompatChecker.Tests/     xUnit tests (net8.0)
├─ data/apps-db.json                   curated community database (embedded into Core at build time)
├─ data/apps-db.schema.json            JSON Schema (Draft 2020-12)
└─ CHANGELOG.md, README.md, CONTRIBUTING.md, LICENSE (MIT), THIRD-PARTY-NOTICES.md (VT323 OFL, .NET runtime)
```

### Rating policy — desktop applications only (no web interfaces)
- Rate the **Windows desktop application itself**, never a web interface, PWA or third-party alternative.
- A status (`Full`, `Partial`, `Bad`, `None`) reflects whether that desktop app runs on Linux — via a native Linux
  build or Wine / Proton / another compatibility layer.
- If the desktop app does not run on Linux, the status **must be `None`**, even if the service has a working
  browser web app or PWA, or if native third-party alternatives exist. Mention the web app and native
  alternatives in `notes` (encouraged), but they must never raise the status above `None`.
- A desktop app whose core function cannot work on Linux (e.g. it needs NTFS Master File Table access, Windows
  kernel drivers, Windows input hooks or Windows screen-capture APIs) is `None`, even if its window opens under Wine.
- A community-maintained Linux build of the *same* upstream open-source codebase (e.g. `shiftkey/desktop` for GitHub Desktop) counts as the app itself (typically `Partial` if unofficial); a separate third-party client or plugin does not.

### Data rules
- `data/apps-db.json` is the **secondary / offline** source for desktop applications: it is consulted after the
  official sources (or alone in offline mode). Statuses are only `Full`, `Partial`, `Bad`, `None`; `Unknown` is for
  scan results and exports only.
- **`data/apps-db.json` is for desktop applications and launchers only — never add individual Steam, GOG or Epic Games
  titles; games are verified via their platforms.** Launchers/store clients (`steam`, `gog-galaxy`,
  `epic-games-launcher`, `ea-app`, `ubisoft-connect`, `battle-net`, `paradox-launcher`, `riot-client`,
  `wargaming-net-game-center`) are desktop apps and stay. Never hard-code game titles in filters either.
- Do not add personal or niche tools (e.g. `AMS2CM`). Exception: the sister project `driver-installer`
  (official native Linux builds) is listed deliberately.
- Entries are sorted by `id`; names/aliases must not collide across entries after normalization; aliases should
  include real Windows `DisplayName` variants; `sourceUrl` only for canonical official / Flathub / WineHQ pages.
- Aliases are locale-neutral: never hard-code `- en-us`, `(x64 en-US)`, `- English` etc. `NameNormalizer` strips
  locale and language suffixes, so `"Microsoft 365 Apps for enterprise"` matches every localized variant.
- IDs are unique kebab-case (`^[a-z0-9]+(?:-[a-z0-9]+)*$`); `aliases` is non-empty.
- Any schema change must be mirrored in `AppDatabaseEntry`, `UnknownAppExportEntry` and the tests.

### Scan pipeline rules
- **Official/external sources first, community database second.** With offline mode off, `ScanOrchestrator` resolves:
  - Steam games: AreWeAntiCheatYet (`storeIds.steam` / title) + ProtonDB → `Unknown`.
  - GOG games: AreWeAntiCheatYet (title) + `GogCatalogClient` (`content_system_compatibility.linux`) → `Unknown`.
  - Epic games: AreWeAntiCheatYet (`storeIds.epic.namespace` = manifest `CatalogNamespace`, or title) → `None` when
    `Broken`/`Denied`, otherwise `Unknown` with `EpicAntiCheatSupportedNote` (Supported/Running) or
    `EpicWindowsReleaseNote`. No per-item request (matched locally).
  - **Store games (Steam/GOG/Epic) never fall back to `apps-db.json`.**
  - Desktop apps: `IExternalAppCompatibilitySource` chain (`FlathubAppStreamClient`) → `apps-db.json` → AreWeAntiCheatYet
    title fallback for registry-only launcher games (Riot, Battle.net, EA app, Ubisoft; `Broken`/`Denied` → `None`,
    `Supported`/`Running` → `Unknown` with `AntiCheatSupportedNote`; guarded by `AntiCheatDataset.FindByDistinctiveTitle`:
    exact normalized title, ambiguous titles and single words under 6 characters skipped) → `Unknown`. It never overrides
    a Flathub or `apps-db.json` result and is skipped in offline mode. The AreWeAntiCheatYet dataset is downloaded once
    per online scan whenever anything was found.
  - AreWeAntiCheatYet `Broken`/`Denied` always forces `None`. Offline mode: desktop apps `apps-db.json` → `Unknown`;
    all games `Unknown` (`Offline / lookup unavailable`).
  - The LOG reports how many items each source resolved.
- **External sources contacted (only these four, only during a scan, never in offline mode):**
  `https://www.protondb.com/api/v1/reports/summaries/{appId}.json` (max 5 concurrent, 8 s),
  `https://api.gog.com/products/{gameId}` (max 5 concurrent, 8 s),
  `https://raw.githubusercontent.com/AreWeAntiCheatYet/AreWeAntiCheatYet/master/games.json` (once per scan),
  `https://dl.flathub.org/repo/appstream/x86_64/appstream.xml.gz` (once per scan, streamed `GZipStream` +
  `XmlReader`, DTDs ignored, size-capped). Requests carry only a generic User-Agent and Accept header — no cookies,
  credentials or bodies. Per-item sources trip a circuit breaker after 5 consecutive failures.
- **Flathub matching is strict:** only `desktop-application`/`desktop` components with
  `flathub::verification::verified = true`; exact `NameNormalizer` key match; keys shared by several verified
  components are ambiguous and skipped; single-word names also need a publisher token match against the Flathub
  developer name or verified website domain. A match resolves as `Full` with source `Flathub (Verified)`.
- Scanners are read-only: registry keys are opened with `writable: false`. The registry scanner reads only
  `DisplayName`, `Publisher`, `DisplayVersion`, `SystemComponent`, `ParentKeyName`, `ReleaseType`; the GOG scanner
  only `gameID` and `gameName` (never install locations, executables or uninstall strings). Steam files are only read;
  library paths are used locally and never stored in results. `EpicGamesScanner` reads `*.item` manifests from
  `%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests` (fallback: HKLM `Epic Games\EpicGamesLauncher` `AppDataPath`)
  and extracts only `EpicGamesScanner.ManifestFields` (`DisplayName`, `AppName`, `CatalogItemId`, `CatalogNamespace`,
  `MainGameAppName`, `bIsIncompleteInstall`, `AppCategories`) — never `InstallLocation`, executables, launch arguments
  or account IDs; it skips incomplete installs, `UE_*` engines, plugins, add-ons/DLC and non-`games` items.
- `RegistryNoiseFilter` hides: system components, updates/KB patches, runtimes/redistributables, SDK parts, Windows
  OS functionality (speech packs, compatibility/health tools, WebView2, App Runtime, GameInput, Gaming Services, Xbox
  services, DirectX, ODBC/SQL native clients, MSXML, VS Installer/Build Tools), hardware drivers and OEM driver
  utilities in English/Czech/German/French/Spanish/Polish (NVIDIA/AMD/Intel/Realtek/Killer/Npcap…), background
  services/updaters, browser PWAs (Publisher like `BraveSoftware\Brave-Browser`), bonus content/soundtracks/artbooks.
  The retention corpus in `RegistryNoiseCorpusTests` (VS Code, Visual Studio, Microsoft 365, Edge, PowerShell,
  Windows Terminal, PowerToys, Teams, OneDrive, NVIDIA App, Firefox, Thunderbird, Chrome, AutoCAD, Fusion…) must
  always pass.
- Deduplication prefers store entries: Steam, then GOG, then Epic, then registry; distinct IDs of one store never merge.
- Testable logic lives behind `IRegistryReader` / `IFileSystem` / injectable `HttpMessageHandler`; tests never
  touch the real registry, file system or network.
- An unreadable registry key (ACL denied, corrupt: `RegistryAccess.IsAccessFailure`) skips only that entry and adds
  one count-only `Warning` per scanner; other exceptions are not swallowed.
- Offline never crashes a scan: unreachable sources log one warning and fall back to the community database; games
  that stay unresolved become `Unknown` with `Offline / lookup unavailable`.
- Log messages must never contain paths or identities (log exception type names, not messages).
- Matching is deterministic (`NameNormalizer`): exact name → normalized name → exact alias → normalized alias;
  ambiguous tiers are skipped. No fuzzy matching.
- `NameNormalizer` strips trademark symbols, architecture tags, locale codes (only from a fixed ISO 639-1 list, and
  only after `" - "`, in parentheses or next to an architecture tag), installer language names (`- Czech`,
  `(Deutsch)`), version keywords, dotted/semver versions including build metadata (`21.0.6+7`), hyphen-attached
  versions (`Make-3.81`) and release years. Single-digit sequel/season numbers stay (`Portal 2`, `Season 1`,
  `Sublime Text 4`) unless preceded by `v`/`version`/`release`/`update`/`build`. The normalized key treats `": "` as a
  separator (`GnuWin32: Make` → `gnuwin32 make`); export names keep it. Names like `CS:GO`, `De-Esser`, `Wi-Fi`,
  `English Tutor` and `Microsoft 365` must stay intact; add a test for every new rule.

### Distribution & release pipeline
- `ci.yml` (PRs to `main`, pushes to `dev`): build, tests, schema validation. It never publishes executables.
- `build-exe.yml` runs **only** on `release: published` and `workflow_dispatch` — merging into `main` builds nothing.
  Steps, in order: tests → schema validation → version from the release tag (`v1.2.3` → `1.2.3`; manual runs use
  `Directory.Build.props`; version resources get the numeric part only) → unpacked R2R publish → optional signing of
  the payload `LinuxCompatChecker.exe` → `iscc` (runner or Chocolatey) → `LinuxCompatChecker-Setup-<version>-win-x64.exe`
  → single-file R2R publish → `LinuxCompatChecker-Portable-<version>-win-x64.exe` → optional signing of the portable exe
  → PE metadata check (`ProductName`, `CompanyName`, `FileVersion`, copyright) on both `.exe` files → silent
  `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART` install smoke test (exe, Start Menu shortcut and `unins000.exe` must exist
  under `%LOCALAPPDATA%\Programs\LinuxCompatChecker`) and silent `unins000.exe` uninstall (everything must be gone) →
  `SHA256SUMS.txt` over both `.exe` files → asset check (both `.exe` files and `SHA256SUMS.txt` present and non-empty)
  → `scripts/release_notes.py` writes `release-notes.md` (what the app does, *What's Changed* from `CHANGELOG.md`,
  downloads table with direct links, sizes and SHA-256, unsigned notice unless Authenticode-signed; shown in the job
  summary) → release upload of the three assets (`gh release upload --clobber`) and
  `gh release edit <tag> --notes-file release-notes.md`, or, for manual runs, workflow artifacts including
  `release-notes.md` (dry run).
- The release scripts are dependency-free Python (Python is already set up for schema validation) and are covered by
  `ReleaseNotesTests`; never add third-party packages to them.
- **Signing** (`installer/sign.ps1`): runs only when both `secrets.WINDOWS_PFX_BASE64` and
  `secrets.WINDOWS_PFX_PASSWORD` are configured; neither → unsigned build continues; only one → the build fails.
  Inno Setup gets `/DEnableSigning` + the `lccsign` sign tool (`SignTool=lccsign`, `SignedUninstaller=yes`) only then,
  so its engine, uninstaller and the Setup `.exe` are signed. Uses the newest Windows SDK `signtool.exe` (SHA-256,
  RFC 3161 timestamp, `verify /pa`), strips whitespace from the base64 and always deletes the temporary PFX. Never echo
  or log the secrets.
- To ship: bump `<Version>` in `Directory.Build.props` and the `MyAppVersion` default in the `.iss` (a test keeps
  them equal), move `## [Unreleased]` to `## [<version>] - YYYY-MM-DD` in `CHANGELOG.md`, merge, then publish a GitHub
  Release tagged `v<version>` — the workflow attaches the assets and replaces the release body.
- The installer is packaging only: per-user (`PrivilegesRequired=lowest`, `{autopf}` → `%LOCALAPPDATA%\Programs`),
  uninstaller, Start Menu shortcut, optional desktop shortcut and launch checkbox; no registry/`[Code]` changes. Its
  `AppId` must never change. The app itself never installs, updates or checks for updates.

### UI behavior rules
- No scan and no network request at launch; scans start only from `Scan System` / `SCAN` / `RESCAN`.
- Scans always run off the UI thread (`MainViewModel` wraps the scan in `Task.Run`); Core library awaits use
  `ConfigureAwait(false)`. Progress redraws are throttled to `MainViewModel.ProgressThrottle` (75–100 ms); phase
  changes, the last item of a phase and completion always flush.
- Unhandled exceptions (Dispatcher, AppDomain, TaskScheduler) are written to `crash.log` via `CrashLogWriter` and
  surfaced as a clean error status (`MainViewModel.ReportUnexpectedError`) — never a raw exception dialog.
- Offline mode (`AppSettings.OfflineMode`) passes `ScanOptions.OfflineMode` to `ScanOrchestrator`: no ProtonDB, GOG,
  Flathub or AreWeAntiCheatYet requests at all.
- Links open only through `IUrlLauncher`; `SafeUrl` accepts well-formed absolute `https://` URLs only (no `http`,
  `file`, `javascript:`, paths, credentials, whitespace or shell metacharacters) and is re-checked right before
  `Process.Start` with `UseShellExecute = true`.
- View models contain no WPF types; views contain no logic beyond presentation (code-behind only for native caption
  styling and LOG auto-scroll).
- The LOG drawer never shows full paths: exports log only the file name.

## 4. Mandatory UI design system — Flat Dark Terminal / Matrix UI

Every window, dialog and control **must** follow these rules.

### Philosophy
Minimalist, flat, high-contrast dark terminal interface with sharp lines.
**Strictly NO glow effects, NO blur, NO drop-shadows, NO gradients, NO rounded modern cards.**
Sharp `1px solid` borders; `CornerRadius` `0` (maximum `2`). Popups/tooltips set `HasDropShadow="False"`.
Never use `DropShadowEffect`, `BlurEffect`, `LinearGradientBrush` or `RadialGradientBrush`.

### Accent-tinted palette (aligned with the "Driver Installer" sister project)
No cold neutral grays: all structural colors are **derived from the active accent** in `ThemePalette.GetAccentShades`
(accent desaturated 25 % toward mid-gray, then mixed into the background) and re-tint the whole UI on every preset
change.

| Token (`ThemeKeys`) | Role | Mix into background | Matrix Green |
|---|---|---|---|
| `BackgroundBrush` | window / track background | — | `#080A08` |
| `AccentSurfaceBrush` | buttons, header row, row hover/selection, secondary CTA | 8 % | `#0A1B10` |
| `AccentDividerBrush` | 1px row separators inside the table | 15 % | `#0C2A17` |
| `AccentBorderBrush` | 1px table/log frame, buttons, inputs, progress track border | 26 % | `#0E4122` |
| `AccentDimBrush` | metadata sublines, column headers, inactive labels | 60 % | `#168A45` |
| `AccentBrush` | item names, title, prompt, active controls, progress fill | 100 % | `#00FF66` |
| `AccentForegroundBrush` | dark inverse text on solid accent | — | `#060806` |
| `TextPrimaryBrush` | long-form text only (LOG messages, tooltips) | — | `#D6DCD6` |

Dim inactive / resolved rows (reduced opacity) so actionable `UNKNOWN` rows stand out.

### Accent presets (persisted in local JSON, instant full-UI redraw via `ThemeService`)
| # | Preset | Hex |
|---|---|---|
| 1 | `Matrix Green` — **default** | `#00FF66` |
| 2 | `Vivid Orange` | `#FF6B1A` |
| 3 | `Cyan` | `#00E5FF` |
| 4 | `Amber` | `#FFB000` |
| 5 | `Silver` | `#E4E8EF` |

### Semantic status colors (independent of the selected accent)
| Status | Meaning | Hex |
|---|---|---|
| `FULL` | verified / success | `#00FF66` |
| `PARTIAL` | warning / acceptable | `#FFB000` |
| `BAD` | severely degraded | `#FF6B1A` |
| `NONE` | blocked / not working | `#FF4444` |
| `UNKNOWN` | neutral / unlisted | `#555E55` |

### Typography (3 presets in local JSON)
- **Default:** bundled `VT323` (slightly enlarged for legibility: base 20 / small 17 / title 32).
- **`Mono`:** `Consolas` / `JetBrains Mono` / system monospace (14 / 12 / 22).
- **`Sans`:** `Segoe UI` (14 / 12 / 22).
- `UPPERCASE` for column headers, status badges, filter tabs and top-bar terminal controls (`LOG`, `[ SETTINGS ]`,
  `RESCAN`, `CANCEL`). Title Case for the window title (`Linux Compat Checker`) and the CTA (`Scan System`,
  `Export Unknown (N)`); sentence case for prompts (`> Ready.`, `> Complete: 92 items — 11 unknown`).

### Layout anatomy
1. **Top bar** (`1px` accent-border divider): `LOG` toggle (left; no update badges) | bold centered Title Case title
   in the accent | `[ SETTINGS ]` + `RESCAN`/`CANCEL` (right). Buttons: `CornerRadius="2"`, `AccentBorderBrush`.
2. **Filter & search bar** inset to the table width: status tabs with counts, `ALL/APPS/GAMES`, search box.
3. **Framed table** inset `16,8,16,10` in one `TableFrameStyle` border: header row `APPLICATION` | `STATUS` |
   `SOURCE / EXPORT`; rows with `1px` `AccentDividerBrush` separators only (no vertical gridlines), padding `14,10`;
   name in `AccentBrush`, subline `APP · Publisher · note` / `GAME · Steam ID 730 · ProtonDB: Gold` in
   `AccentDimBrush`; compact status badge; `SOURCE ↗` (or `—`) plus the export checkbox for `UNKNOWN` rows.
4. **Collapsible `LOG` drawer** in the same inset frame: `HH:MM:SS` local timestamps, color-coded categories,
   auto-scroll, `CLEAR`.
5. **Two-row status & action area** inset to the table width: `>` prompt (left) | `75 / 201` readout + 8px framed
   progress bar (indeterminate moving block while the total is unknown) (right); then `Select all unknown (N)` (left) |
   wide CTA (`CtaButtonStyle`, `MinWidth 210`, `Height 36`): solid accent for `Scan System` / `Export Unknown (N)`,
   quiet tinted surface for `Rescan` / `Scanning...`.
6. **Compact `[ SETTINGS ]` modal dialog** with the same tokens: accent swatches, font presets, two toggles.

### Rule for every new UI element
Every new window, dialog or control **must** inherit its dynamic accent and font from the central
`ThemeService` / `SettingsService` module and follow this flat terminal style without glow effects:
- Consume colors/fonts only via `{DynamicResource ...}` keys from `ThemeKeys` (`AccentBrush`, `AppFontFamily`,
  `StatusFullBrush`, `LogWarningBrush`, …). Never hard-code hex colors or font names in XAML or code-behind; add new
  values to `ThemePalette` + `ThemeResourcePlan` (+ a design-time default in `Theme.xaml`) instead.
- `XamlDesignSystemTests` audits every XAML file (no effects/gradients, `CornerRadius` ≤ 2, only known `ThemeKeys`
  via `DynamicResource`, no hard-coded colors or fonts outside `Theme.xaml`, no update badges) — keep it green.
- Windows use `Style="{StaticResource TerminalWindowStyle}"`.
- Reuse the styles in `Themes/Theme.xaml` (`Button`, `CtaButtonStyle`, `FilterTabButtonStyle`, `PresetButtonStyle`,
  `LinkButtonStyle`, `TerminalToggleButtonStyle`, `CheckBox`, `SearchBoxStyle`, `ToolTip`, `ScrollBar`,
  `TerminalListBoxStyle`, `TableFrameStyle`, `TableHeaderStyle`, `TerminalProgressBarStyle`, `WorkspaceRowStyle`,
  `StatusBadgeStyle`, `ColumnHeaderTextStyle`) and extend that file for new control types rather than styling
  controls inline. Never reintroduce neutral structural grays; use the accent-tinted tokens.
- Change settings only through `SettingsService.Update(...)`; `ThemeService` redraws the UI automatically.
