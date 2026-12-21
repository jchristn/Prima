#!/usr/bin/env bash
# Rebuilds and replaces the global command "prima" on WSL 1.
# Usage: ./scripts/wsl/reinstall-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_wsl 1
reinstall_tool "$@"
