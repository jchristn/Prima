#!/usr/bin/env bash
# Builds and installs the global command "prima" on WSL 1. Fails if it is installed already.
# Usage: ./scripts/wsl/install-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_wsl 1
install_tool "$@"
