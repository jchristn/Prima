#!/usr/bin/env bash
# Removes the global command "prima" on Linux. Models, data and settings stay.
# Usage: ./scripts/linux/remove-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_linux
remove_tool "$@"
