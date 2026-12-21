#!/usr/bin/env bash
# Rebuilds and replaces the global command "prima" on macOS.
# Usage: ./scripts/macos/reinstall-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_macos
reinstall_tool "$@"
