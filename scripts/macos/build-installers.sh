#!/usr/bin/env bash
# Build the Prima installers this Mac can make into installers/<version>/: the macOS .pkg, .dmg and .tar.gz.
#
# Usage: ./scripts/macos/build-installers.sh [VERSION] [--all] [--dry-run]
#   VERSION    defaults to <Version> in src/Directory.Build.props
#   --all      also build the Linux packages (in a Linux container) and the Windows installers (Inno Setup under
#              Wine, in a container), so one Mac makes the whole release. Needs Docker.
#   --dry-run  print what would be built, without building
#
# The release workflow (.github/workflows/release.yml) builds the same files on GitHub's runners.
set -euo pipefail
SCRIPT_DIR="$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(CDPATH='' cd -- "$SCRIPT_DIR/../.." && pwd)"
# shellcheck source=../common/installers.sh
. "$REPO_ROOT/scripts/common/installers.sh"

[ "$(uname -s)" = Darwin ] || die "This script is for macOS. On Linux run scripts/linux/build-installers.sh; on Windows, build-installers.bat."

VERSION=""
DRYRUN=""
ALL=""
while [ "$#" -gt 0 ]; do
    case "$1" in
        --dry-run) DRYRUN="--dry-run"; shift ;;
        --all) ALL="yes"; shift ;;
        -h|--help) sed -n '2,10p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        -*) die "Unknown option: $1" ;;
        *) VERSION="$1"; shift ;;
    esac
done
[ -n "$VERSION" ] || VERSION="$(project_version)"
[ -n "$VERSION" ] || die "Could not read the version. Pass it: ./scripts/macos/build-installers.sh 0.1.0"

echo "Prima installers $VERSION"
echo
build_publisher
FAILED=""
run_installer_channels macos "$VERSION" "$DRYRUN" || FAILED="$FAILED macos"

if [ -n "$ALL" ]; then
    "$REPO_ROOT/scripts/docker/build-linux.sh" "$VERSION" $DRYRUN || FAILED="$FAILED linux"
    "$REPO_ROOT/scripts/docker/build-windows.sh" "$VERSION" $DRYRUN || FAILED="$FAILED windows"
fi

[ -n "$DRYRUN" ] && { echo "Dry run done; nothing was built."; exit 0; }
write_checksums "$VERSION"
list_installers "$VERSION"
if [ -n "$FAILED" ]; then
    echo
    echo "Some installers were not built:$FAILED"
    exit 1
fi
