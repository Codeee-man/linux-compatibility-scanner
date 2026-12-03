# Contributing

Thanks for helping map Windows software to Linux! The most valuable contribution is a rating for a desktop app the
checker does not know yet (`Unknown`).

## Ground rules

- The app is single-purpose, read-only, zero-telemetry and zero-PII (see [CLAUDE.md](CLAUDE.md)). Pull requests that
  add unrelated features (updaters, telemetry, accounts, system tweaks, …) will not be accepted.
- Base your work on the **`dev`** branch and open pull requests into **`main`**.
- Never include personal data (paths, user or machine names, screenshots showing them) in issues or pull requests.

## What belongs in `data/apps-db.json`

The checker consults official sources first (verified Flathub apps, ProtonDB, the GOG catalog, AreWeAntiCheatYet) and
uses `data/apps-db.json` as the secondary database for **desktop applications** — and as the only source in offline
mode. Contributions matter most for Windows apps without an official Linux listing.

**Desktop applications and launchers only:**

- ✅ Windows desktop applications (editors, tools, utilities, clients) and game launchers / store clients (Steam,
  GOG GALAXY, Epic Games Launcher, EA app, Ubisoft Connect, Battle.net, Paradox Launcher, Riot Client,
  Wargaming.net Game Center).
- ❌ **Individual Steam, GOG or Epic Games titles.** Games are verified only through their platforms — ProtonDB for
  Steam, the GOG catalog for GOG and AreWeAntiCheatYet for Epic Games and launcher-installed games — and the app never
  looks them up in the community database. Report game compatibility on [ProtonDB](https://www.protondb.com/) or
  [AreWeAntiCheatYet](https://areweanticheatyet.com/) instead, and leave exported `GAME` rows out of your pull request.
- ❌ Web apps, PWAs and browser extensions — the rating is always about the Windows desktop app.
- ❌ Personal or niche tools that other people are unlikely to have installed.

## Submitting Unknown apps

### 1. Export them

1. Run Linux Compat Checker and click **`Scan System`**.
2. Filter by `UNKNOWN`, tick the desktop-app rows you want to contribute (or `Select all unknown (N)`) and click
   **`Export Unknown (N)`**.
3. Save the file (default name `unknown-apps.json`). It contains only sanitized public metadata, for example:

```json
[
  {
    "id": "some-tool",
    "name": "Some Tool",
    "aliases": ["Some Tool"],
    "publisher": "Acme",
    "status": "Unknown",
    "notes": "",
    "sourceUrl": ""
  }
]
```

Double-check the file anyway: if you spot anything personal (a path, your user name, your PC name), remove it and
please open an issue so the sanitizer can be improved.

### 2. Fill in the rating

| Field | What to do |
|---|---|
| `id` | Keep the suggested kebab-case id or simplify it (`some-tool`, not `some-tool-2-4-1-x64`). Must be unique. |
| `name` | Clean product name without version or architecture noise. |
| `aliases` | Keep the exported names (they are how Windows lists the app) and add common variants, without locale suffixes such as `- en-us`. At least one. |
| `publisher` | Vendor name, or delete the field if unknown. |
| `status` | Replace `Unknown` with **`Full`**, **`Partial`**, **`Bad`** or **`None`** (see [Compatibility tiers](README.md#compatibility-tiers) and the rating policy below). `Unknown` is not allowed in the database. |
| `notes` | Short and factual: native build? Wine/Proton? Workarounds? Delete the field if empty. |
| `sourceUrl` | A canonical public `https://` page backing the rating (vendor download page, Flathub, WineHQ AppDB). Delete the field if you have none. |

#### Rating policy

- Rate the **Windows desktop application itself** — not its web interface, PWA or a third-party alternative.
- The status says whether that desktop app runs on Linux, as a native Linux build or through Wine / Proton / another
  compatibility layer.
- If the desktop app does not run on Linux, use **`None`** — even when the service works in a browser or good native
  alternatives exist. Mention the web app and alternatives in `notes`; they never raise the status.
- If the app's core function cannot work on Linux (it needs NTFS Master File Table access, Windows kernel drivers,
  Windows input hooks or Windows screen-capture APIs), use `None` even if its window opens under Wine.
- A community-maintained Linux build of the *same* upstream open-source codebase (e.g. `shiftkey/desktop` for GitHub
  Desktop) counts as the app itself (typically `Partial` if unofficial); a separate third-party client does not.

Examples: WhatsApp → `None` (note: "WhatsApp Web works in any Linux browser"); Everything → `None` (note: FSearch,
plocate); Discord → `Full` (official native Linux client).

#### Aliases

Keep aliases locale-neutral: `"Microsoft 365 Apps for enterprise"`, not `"Microsoft 365 Apps for enterprise - en-us"`;
`"Mozilla Firefox"`, not `"Mozilla Firefox (x64 en-US)"`. The app strips locale codes, installer language names,
architecture tags and version numbers automatically, so one clean alias matches every localized Windows install.

### 3. Add it to `data/apps-db.json`

1. Fork the repository and create a branch from `dev`.
2. Insert your entries into the JSON array **in alphabetical order by `id`** (valid JSON: commas between objects, no
   trailing comma).
3. Validate locally:

   ```bash
   pip install check-jsonschema==0.35.0
   check-jsonschema --schemafile data/apps-db.schema.json data/apps-db.json
   dotnet test -c Release
   ```

### 4. Open a pull request

- Target branch: `main`. Title: `data: add <app name>` (or `data: update <app name>` for a changed rating).
- Briefly describe how you tested (distribution, Wine/Proton version, hardware class — no personal identifiers).
- Add a bullet such as `- Added rating for Some Tool.` under `## [Unreleased]` → `### Added` in `CHANGELOG.md`.
- CI validates the schema, sorting, unique kebab-case ids, non-colliding names/aliases and allowed statuses.

## Code contributions

- Branch from `dev` and open the pull request into `main` (see [CLAUDE.md](CLAUDE.md#2-branch--pr-workflow)).
- `dotnet build -c Release` must produce **zero warnings**; `dotnet test -c Release` must pass.
- UI work must follow the Flat Dark Terminal design system in
  [CLAUDE.md](CLAUDE.md#4-mandatory-ui-design-system--flat-dark-terminal--matrix-ui) and take all colors and fonts from
  `ThemeService`.
- Use conventional commit messages (`feat:`, `fix:`, `docs:`, `test:`, `ci:`, `data:`, `chore:`, `refactor:`).
- Add a short, user-facing bullet under `## [Unreleased]` in [CHANGELOG.md](CHANGELOG.md) for every feature, fix or
  database change — it becomes part of the next release notes.
