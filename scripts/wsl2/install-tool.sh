#!/usr/bin/env bash
# Builds and installs the global command "prima" on WSL 2. Fails if it is installed already.
# Usage: ./scripts/wsl2/install-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_wsl 2
install_tool "$@"
