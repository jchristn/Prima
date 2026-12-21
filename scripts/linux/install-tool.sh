#!/usr/bin/env bash
# Builds and installs the global command "prima" on Linux. Fails if it is installed already.
# Usage: ./scripts/linux/install-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_linux
install_tool "$@"
