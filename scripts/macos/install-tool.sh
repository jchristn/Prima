#!/usr/bin/env bash
# Builds and installs the global command "prima" on macOS. Fails if it is installed already.
# Usage: ./scripts/macos/install-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_macos
install_tool "$@"
