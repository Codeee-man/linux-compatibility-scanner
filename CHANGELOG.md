# Changelog

All notable changes to this project are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project follows [Semantic Versioning](https://semver.org/).

## [0.7.0] - Initial public release

### Scanning (read-only)
- Windows apps from the Uninstall registry keys (HKLM, HKLM WOW6432Node, HKCU) with a noise filter for OS components,
  updates, runtimes, SDK parts, drivers, background services, browser PWAs and game bonus content.
- Steam games from `libraryfolders.vdf` / `appmanifest_*.acf`, GOG games from the GOG registry keys and Epic Games
  titles from the launcher's `*.item` manifests — public identifiers only, never install paths or account data.
- Duplicates merged with store entries preferred (Steam > GOG > Epic > registry); unreadable registry keys are skipped
  individually.

### Compatibility checks
- Official public sources first: verified Flathub apps, ProtonDB (Steam), the GOG catalog (GOG) and AreWeAntiCheatYet
  (anti-cheat for all games, including Epic Games and launcher-installed titles such as VALORANT).
- Store games are verified only through their platforms; the curated community database (`data/apps-db.json`, 137
  desktop apps and launchers) is the secondary source for desktop applications.
- Exactly four read-only endpoints, contacted only during a scan; catalogs are downloaded in bulk and matched locally,
  and only public numeric store IDs are ever sent.
- Offline mode: no network requests at all, community database only.

### Interface
- Flat Dark Terminal / Matrix UI: framed results table, status and type filters, search, live LOG drawer, progress
  readout and `SOURCE ↗` links (https only).
- 5 accent presets (Matrix Green, Vivid Orange, Cyan, Amber, Silver) that re-tint the whole interface, and 3 fonts
  (bundled VT323, Mono, Sans).
- Scans run off the UI thread with throttled progress updates.

### Contributing and privacy
- Export of `Unknown` apps as sanitized JSON snippets for pull requests to `data/apps-db.json`.
- No telemetry, accounts, updater or update checks; never transmits or logs paths, user, machine or domain names.
- Sanitized local `crash.log` after unexpected errors (never uploaded).

### Distribution
- `LinuxCompatChecker-Setup-0.7.0-win-x64.exe`: per-user Inno Setup installer (no admin rights / UAC), unpacked
  ReadyToRun build for fast startup, Start Menu shortcut, optional desktop shortcut, uninstaller.
- `LinuxCompatChecker-Portable-0.7.0-win-x64.exe`: single-file ReadyToRun executable, nothing installed.
- `SHA256SUMS.txt` for both files; optional Authenticode signing when a certificate is configured.

[0.7.0]: https://github.com/Codeee-man/linux-compatibility-scanner/releases/tag/v0.7.0
