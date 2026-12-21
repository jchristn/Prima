#!/usr/bin/env bash
# Removes the global command "prima" on WSL 2. Models, data and settings stay.
# Usage: ./scripts/wsl2/remove-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_wsl 2
remove_tool "$@"
