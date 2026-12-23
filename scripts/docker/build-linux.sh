#!/usr/bin/env bash
# Build the Prima Linux installers (.deb, .rpm, AppImage and .tar.gz, for x64 and ARM64) in a Linux container, so
# a Mac or any machine with Docker can make them. scripts/macos/build-installers.sh --all calls this.
#
# Usage: ./scripts/docker/build-linux.sh [VERSION] [--dry-run]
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
        -h|--help) sed -n '2,5p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        -*) die "Unknown option: $1" ;;
        *) VERSION="$1"; shift ;;
    esac
done
[ -n "$VERSION" ] || VERSION="$(project_version)"
command -v docker >/dev/null 2>&1 || die "Docker was not found. Install Docker Desktop or Docker Engine."

# The repository and the NuGet cache are mounted at the same paths as on this machine, so the paths that
# restore writes into the obj folders stay valid here too.
NUGET="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
mkdir -p "$NUGET"
IMAGE="prima-installers-linux"
echo "Building the Linux packaging container..."
docker build -q -t "$IMAGE" -f "$SCRIPT_DIR/linux.Dockerfile" "$SCRIPT_DIR" >/dev/null || die "The Linux packaging container did not build."

# shellcheck disable=SC2086 # DRYRUN is empty or one flag
docker run --rm \
    -v "$REPO_ROOT:$REPO_ROOT" -v "$NUGET:$NUGET" \
    -e NUGET_PACKAGES="$NUGET" -e HOME=/tmp \
    -w "$REPO_ROOT" "$IMAGE" \
    ./scripts/linux/build-installers.sh "$VERSION" $DRYRUN
