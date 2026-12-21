#!/usr/bin/env bash
# Rebuilds and replaces the global command "prima" on WSL 2.
# Usage: ./scripts/wsl2/reinstall-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_wsl 2
reinstall_tool "$@"
