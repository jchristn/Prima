#!/usr/bin/env bash
# Builds the GitHub Release body for a version, or checks that it can be built.
#
#   .github/scripts/release-notes.sh <version>           print the notes
#   .github/scripts/release-notes.sh <version> --check   exit non-zero if CHANGELOG.md lacks the section
#
# The body is .github/release-install-notes.md (the Installing section, with {version} substituted), then
# .github/release-highlights/<version>.md when it exists, then "## What's changed" and the CHANGELOG.md section
# whose heading starts with "## [<version>]".
set -euo pipefail

v="${1:-}"
[ -n "$v" ] || { echo "usage: $0 <version> [--check]" >&2; exit 2; }
root="$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)"

section="$(tr -d '\r' < "$root/CHANGELOG.md" | awk -v h="## [$v]" '
    index($0, h) == 1 { on = 1; next }
    on && /^## \[/ { exit }
    on { print }
')"

if [ -z "$(printf '%s' "$section" | tr -d '[:space:]')" ]; then
    echo "CHANGELOG.md has no non-empty section whose heading starts with '## [$v]'." >&2
    exit 1
fi
[ "${2:-}" = "--check" ] && exit 0

tr -d '\r' < "$root/.github/release-install-notes.md" | sed "s/{version}/$v/g"
highlights="$root/.github/release-highlights/$v.md"
if [ -f "$highlights" ]; then
    echo
    tr -d '\r' < "$highlights"
fi
echo
echo "## What's changed"
# Links to repository files are relative in CHANGELOG.md; a release page needs them absolute.
repo_url="https://github.com/jchristn/Prima/blob/main"
printf '%s\n' "$section" | sed -E "s#\]\(([A-Za-z0-9_./-]+\.md)(\#[A-Za-z0-9_-]+)?\)#](${repo_url}/\1\2)#g"
