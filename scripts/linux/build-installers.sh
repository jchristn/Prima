#!/usr/bin/env bash
# Build the Prima installers this Linux machine can make into installers/<version>/: .deb, .rpm, AppImage and
# .tar.gz, for x64 and ARM64. Needs fpm, rpm and appimagetool (see BUILDING_INSTALLERS.md).
#
# Usage: ./scripts/linux/build-installers.sh [VERSION] [--dry-run]
#   VERSION    defaults to <Version> in src/Directory.Build.props
#   --dry-run  print what would be built, without building
set -euo pipefail
SCRIPT_DIR="$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(CDPATH='' cd -- "$SCRIPT_DIR/../.." && pwd)"
# shellcheck source=../common/installers.sh
. "$REPO_ROOT/scripts/common/installers.sh"

[ "$(uname -s)" = Linux ] || die "This script is for Linux. On macOS run scripts/macos/build-installers.sh; on Windows, build-installers.bat."

VERSION=""
DRYRUN=""
while [ "$#" -gt 0 ]; do
    case "$1" in
        --dry-run) DRYRUN="--dry-run"; shift ;;
        -h|--help) sed -n '2,7p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        -*) die "Unknown option: $1" ;;
        *) VERSION="$1"; shift ;;
    esac
done
[ -n "$VERSION" ] || VERSION="$(project_version)"
[ -n "$VERSION" ] || die "Could not read the version. Pass it: ./scripts/linux/build-installers.sh 0.1.0"

for tool in fpm rpmbuild appimagetool; do
    command -v "$tool" >/dev/null 2>&1 || [ -n "$DRYRUN" ] || die "$tool was not found. Install it as BUILDING_INSTALLERS.md describes."
done

echo "Prima installers $VERSION"
echo
build_publisher
run_installer_channels linux "$VERSION" "$DRYRUN"
[ -n "$DRYRUN" ] || list_installers "$VERSION"
