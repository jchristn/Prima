#!/usr/bin/env bash
# Removes the global command "prima" on macOS. Models, data and settings stay.
# Usage: ./scripts/macos/remove-tool.sh [--help]
set -euo pipefail

# shellcheck source=scripts/common/tool.sh
. "$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/../common/tool.sh"
require_macos
remove_tool "$@"
