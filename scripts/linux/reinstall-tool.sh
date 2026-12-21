#!/usr/bin/env bash
# Rebuilds and replaces the global command "prima" on Linux.
# Usage: ./scripts/linux/reinstall-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_linux
reinstall_tool "$@"
