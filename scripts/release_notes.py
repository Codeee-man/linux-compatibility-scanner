#!/usr/bin/env python3
"""Build the GitHub Release body (dependency-free; used by .github/workflows/build-exe.yml).

Usage:
  python scripts/release_notes.py --tag v0.7.0 --repo owner/name --dist dist [--signed]
                                  [--changelog CHANGELOG.md] [--output release-notes.md]

The body contains: what the app does, "What's Changed" (from CHANGELOG.md via extract_changelog.py) and a downloads
table for the Setup and Portable executables and SHA256SUMS.txt with direct links, sizes and SHA-256 hashes. Fails when
an asset is missing or empty, or when SHA256SUMS.txt does not match the files.
"""

from __future__ import annotations

import argparse
import hashlib
import importlib.util
import sys
from pathlib import Path

_spec = importlib.util.spec_from_file_location("extract_changelog", Path(__file__).with_name("extract_changelog.py"))
extract_changelog = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(extract_changelog)

OVERVIEW = (
    "**Linux Compat Checker** is an open-source, read-only Windows tool that scans your installed applications and "
    "Steam, GOG and Epic Games games and rates how well each one runs on Linux: **Full**, **Partial**, **Bad**, "
    "**None** or **Unknown**. It checks official sources first ([ProtonDB](https://www.protondb.com/), "
    "[AreWeAntiCheatYet](https://areweanticheatyet.com/), the GOG catalog and verified "
    "[Flathub](https://flathub.org/) apps) and uses the community `apps-db.json` database as the secondary and "
    "offline source. Apps it does not know yet can be exported as sanitized, zero-PII JSON for a pull request.\n\n"
    "Nothing is changed on your PC: no telemetry, no updater, no admin rights. Only public store IDs are ever sent, "
    "and offline mode makes no network requests at all."
)


class ReleaseNotesError(Exception):
    """Raised when release assets are missing or inconsistent."""


def asset_names(version: str) -> tuple[str, str, str]:
    return (
        f"LinuxCompatChecker-Setup-{version}-win-x64.exe",
        f"LinuxCompatChecker-Portable-{version}-win-x64.exe",
        "SHA256SUMS.txt",
    )


def format_size(size: int) -> str:
    if size >= 1024 * 1024:
        return f"{size / (1024 * 1024):.1f} MB"
    if size >= 1024:
        return f"{size / 1024:.1f} KB"
    return f"{size} B"


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def read_checksums(path: Path) -> dict[str, str]:
    sums: dict[str, str] = {}
    for line in path.read_text(encoding="utf-8").splitlines():
        parts = line.strip().split(maxsplit=1)
        if len(parts) == 2:
            sums[parts[1].lstrip("*").strip()] = parts[0].lower()
    return sums


def build(tag: str, repo: str, dist: Path, changelog: str, signed: bool) -> str:
    version = extract_changelog.normalize_version(tag)
    setup, portable, sums_name = asset_names(version)

    files = {name: dist / name for name in (setup, portable, sums_name)}
    for name, path in files.items():
        if not path.is_file() or path.stat().st_size == 0:
            raise ReleaseNotesError(f"Release asset missing or empty: {name}")

    checksums = read_checksums(files[sums_name])
    hashes = {}
    for name in (setup, portable):
        hashes[name] = sha256(files[name])
        if checksums.get(name) != hashes[name]:
            raise ReleaseNotesError(f"SHA256SUMS.txt does not match {name}")

    section, changes = extract_changelog.extract(changelog, tag)
    base = f"https://github.com/{repo}/releases/download/{tag}"

    def row(name: str, kind: str, digest: str) -> str:
        return f"| [{name}]({base}/{name}) | {kind} | {format_size(files[name].stat().st_size)} | {digest} |"

    lines = [
        "## What this app does",
        "",
        OVERVIEW,
        "",
        "## What's Changed",
        "",
        changes,
        "",
        "## Downloads",
        "",
        "Two separate Windows 10/11 x64 builds — pick one. Both are self-contained (no .NET installation needed).",
        "",
        "| File | Type | Size | SHA-256 |",
        "|---|---|---|---|",
        row(setup, "**Setup** (installer, recommended)", f"`{hashes[setup]}`"),
        row(portable, "**Portable** (single file, no installation)", f"`{hashes[portable]}`"),
        row(sums_name, "Checksums", "—"),
        "",
        "- **Setup `.exe`** — faster launch (unpacked ReadyToRun build), installs for your user only without admin "
        "rights or a UAC prompt into `%LOCALAPPDATA%\\Programs\\LinuxCompatChecker`, adds a Start Menu shortcut and "
        "uninstalls cleanly from *Settings → Apps*.",
        "- **Portable `.exe`** — one file, nothing installed: run it from anywhere and delete it when done. The first "
        "start is slightly slower.",
        "",
    ]
    if not signed:
        lines += [
            "> **Note:** these builds are not Authenticode-signed. Windows SmartScreen (*More info → Run anyway*), "
            "Smart App Control or your antivirus may check or block them on first run — verify the SHA-256 hash first.",
            "",
        ]
    lines += [
        "Verify a download in PowerShell: `(Get-FileHash .\\<file>.exe -Algorithm SHA256).Hash.ToLower()`",
        "",
        f"Full changelog: [CHANGELOG.md](https://github.com/{repo}/blob/{tag}/CHANGELOG.md)"
        + (" (section *Unreleased*)" if section == "Unreleased" else ""),
        "",
    ]
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--tag", required=True, help="release tag, e.g. v0.7.0")
    parser.add_argument("--repo", required=True, help="owner/name")
    parser.add_argument("--dist", required=True, type=Path, help="folder with the release assets")
    parser.add_argument("--changelog", default="CHANGELOG.md", type=Path)
    parser.add_argument("--signed", action="store_true", help="the executables are Authenticode-signed")
    parser.add_argument("--output", default="release-notes.md", type=Path)
    args = parser.parse_args(argv)
    try:
        notes = build(args.tag, args.repo, args.dist, args.changelog.read_text(encoding="utf-8"), args.signed)
    except (ReleaseNotesError, extract_changelog.ChangelogError, OSError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 1
    args.output.write_text(notes, encoding="utf-8", newline="\n")
    print(f"Release notes written to {args.output.name} ({len(notes)} characters)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
