#!/usr/bin/env bash
# Build the Prima installers this machine's operating system can make, into installers/<version>/.
# macOS makes the .pkg, .dmg and .tar.gz, and with --all also the Linux and Windows installers (needs Docker).
# Linux makes the .deb, .rpm, AppImage and .tar.gz. On Windows run build-installers.bat.
#
# Usage: ./build-installers.sh [VERSION] [--all] [--dry-run]
# VERSION defaults to <Version> in src/Directory.Build.props. See BUILDING_INSTALLERS.md.
set -euo pipefail
ROOT="$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
case "$(uname -s)" in
    Darwin) exec "$ROOT/scripts/macos/build-installers.sh" "$@" ;;
    Linux) exec "$ROOT/scripts/linux/build-installers.sh" "$@" ;;
    *) echo "Error: unsupported operating system $(uname -s). On Windows run build-installers.bat." >&2; exit 1 ;;
esac
