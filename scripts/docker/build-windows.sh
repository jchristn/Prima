#!/usr/bin/env bash
# Build the Prima Windows installers (the Inno Setup .exe and the .zip, for x64 and ARM64) on a Mac or Linux
# machine. .NET publishes for Windows from any system; only Inno Setup needs Windows, so it runs under Wine in a
# container (scripts/docker/wine/iscc). scripts/macos/build-installers.sh --all calls this.
#
# Usage: ./scripts/docker/build-windows.sh [VERSION] [--dry-run]
set -euo pipefail
SCRIPT_DIR="$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(CDPATH='' cd -- "$SCRIPT_DIR/../.." && pwd)"
# shellcheck source=../common/installers.sh
. "$REPO_ROOT/scripts/common/installers.sh"

VERSION=""
DRYRUN=""
while [ "$#" -gt 0 ]; do
    case "$1" in
        --dry-run) DRYRUN="--dry-run"; shift ;;
        -h|--help) sed -n '2,6p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        -*) die "Unknown option: $1" ;;
        *) VERSION="$1"; shift ;;
    esac
done
[ -n "$VERSION" ] || VERSION="$(project_version)"
command -v docker >/dev/null 2>&1 || die "Docker was not found. Install Docker Desktop or Docker Engine."

build_publisher
# --force: the Windows channels normally refuse to run anywhere but Windows.
PATH="$SCRIPT_DIR/wine:$PATH" run_installer_channels windows "$VERSION" "$DRYRUN" --force
