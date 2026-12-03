#!/usr/bin/env python3
"""Print the CHANGELOG.md section for a release (dependency-free; used by .github/workflows/build-exe.yml).

Usage: python scripts/extract_changelog.py <version-or-tag> [--changelog CHANGELOG.md]

- A leading "v" is stripped from the tag (v0.7.0 -> 0.7.0).
- Returns the body of the matching "## [x.y.z]" section (a trailing " - YYYY-MM-DD" is allowed).
- Falls back to "## [Unreleased]" when no matching version section exists or it is empty.
- Exits with code 1 and a clear message when both are missing or empty.
"""

from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

HEADER = re.compile(r"^## \[(?P<name>[^\]]+)\](?P<rest>.*)$")
LINK_REFERENCE = re.compile(r"^\[[^\]]+\]:\s*\S+")


class ChangelogError(Exception):
    """Raised when no usable changelog section exists."""


def normalize_version(tag: str) -> str:
    version = tag.strip()
    if version[:1] in ("v", "V"):
        version = version[1:]
    if not version:
        raise ChangelogError("A version or tag is required.")
    return version


def sections(text: str) -> dict[str, str]:
    """Maps each "## [name]" header (case-insensitive name) to its trimmed body."""
    result: dict[str, list[str]] = {}
    current: list[str] | None = None
    for line in text.splitlines():
        match = HEADER.match(line)
        if match:
            current = []
            result.setdefault(match.group("name").strip().lower(), current)
            continue
        if line.startswith("## ") or LINK_REFERENCE.match(line):
            current = None  # another level-2 heading or the link reference block ends the section
            continue
        if current is not None:
            current.append(line)
    return {name: "\n".join(lines).strip() for name, lines in result.items()}


def extract(text: str, tag: str) -> tuple[str, str]:
    """Returns (section name, body) for the tag, falling back to Unreleased."""
    version = normalize_version(tag)
    found = sections(text)
    body = found.get(version.lower(), "")
    if body:
        return version, body
    unreleased = found.get("unreleased", "")
    if unreleased:
        return "Unreleased", unreleased
    raise ChangelogError(
        f"CHANGELOG.md has no entries for [{version}] and the [Unreleased] section is missing or empty.")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("version", help="version or tag, e.g. v0.7.0")
    parser.add_argument("--changelog", default="CHANGELOG.md", type=Path)
    args = parser.parse_args(argv)
    try:
        _, body = extract(args.changelog.read_text(encoding="utf-8"), args.version)
    except (ChangelogError, OSError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 1
    sys.stdout.reconfigure(encoding="utf-8")
    print(body)
    return 0


if __name__ == "__main__":
    sys.exit(main())
