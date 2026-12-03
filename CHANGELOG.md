# Changelog

All notable changes to this project are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project follows [Semantic Versioning](https://semver.org/).
The section matching a release tag becomes the *What's Changed* part of its GitHub Release notes.

## [Unreleased]

## [0.7.0] - 2026-12-03

Initial public release.

### Added
- Read-only scanning of installed Windows apps (Uninstall registry keys), Steam games (`libraryfolders.vdf` /
  `appmanifest_*.acf`), GOG games (GOG registry keys) and Epic Games titles (launcher `*.item` manifests), with a
  noise filter for OS components, updates, runtimes, SDK parts, drivers, background services, browser PWAs and game
  bonus content.
- Linux compatibility ratings — `Full`, `Partial`, `Bad`, `None`, `Unknown` — from official sources first: verified
  Flathub apps, ProtonDB (Steam), the GOG catalog (GOG) and AreWeAntiCheatYet (anti-cheat for all games, including
  Epic Games and launcher-installed titles such as VALORANT).
- Curated community database `data/apps-db.json` (137 desktop apps and launchers) as the secondary source for desktop
  applications; store games are verified only through their platforms.
- Offline mode: no network requests at all, community database only.
- Export of `Unknown` apps as sanitized JSON snippets for pull requests to `data/apps-db.json`.
- Flat Dark Terminal / Matrix interface: framed results table, status and type filters, search, live LOG drawer,
  progress readout, `SOURCE ↗` links (https only), 5 accent presets (Matrix Green, Vivid Orange, Cyan, Amber, Silver)
  and 3 fonts (bundled VT323, Mono, Sans).

### Security & Privacy
- No telemetry, accounts, updater or update checks; the app never modifies the system and runs without admin rights.
- Exactly four read-only endpoints, contacted only during a scan; only public numeric store IDs are sent, and the
  AreWeAntiCheatYet and Flathub catalogs are downloaded in bulk and matched locally.
- Paths, user, machine and domain names are never transmitted, logged or exported; unexpected errors write a sanitized
  local `crash.log` that is never uploaded.

### Packaging
- `LinuxCompatChecker-Setup-<version>-win-x64.exe`: per-user Inno Setup installer (no admin rights or UAC prompt),
  unpacked ReadyToRun build for fast startup, Start Menu shortcut, optional desktop shortcut, clean uninstall.
- `LinuxCompatChecker-Portable-<version>-win-x64.exe`: standalone single-file ReadyToRun executable, nothing installed.
- `SHA256SUMS.txt` for both executables; optional Authenticode signing when a certificate is configured.

[Unreleased]: https://github.com/Codeee-man/linux-compatibility-scanner/compare/v0.7.0...HEAD
[0.7.0]: https://github.com/Codeee-man/linux-compatibility-scanner/releases/tag/v0.7.0
