#!/usr/bin/env bash
# Builds, installs and removes the global .NET tool "prima". Used by the scripts in scripts/<os>; do not run it directly.

TOOL_PACKAGE="Prima.Tui"
TOOL_COMMAND="prima"
REPO_ROOT="$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)"
TOOL_WORK="$REPO_ROOT/artifacts/tool"
TFM=""
TORCH=""
STEP=0
STEPS=0

die() { echo "Error: $*" >&2; exit 1; }
step() { STEP=$((STEP + 1)); echo; echo "[$STEP/$STEPS] $*"; }

# Prints 1 for WSL 1, 2 for WSL 2 and 0 anywhere else, including containers on a WSL kernel.
wsl_version() {
    if [ -z "${WSL_DISTRO_NAME:-}" ] && [ ! -d /run/WSL ]; then
        echo 0
        return 0
    fi
    case "$(uname -r)" in
        *microsoft-standard*|*WSL2*) echo 2 ;;
        *Microsoft*) echo 1 ;;
        *) echo 0 ;;
    esac
}

require_macos() {
    [ "$(uname -s)" = Darwin ] || die "This script is for macOS. Use the scripts for your system under scripts/."
}

require_linux() {
    [ "$(uname -s)" = Linux ] || die "This script is for Linux. Use the scripts for your system under scripts/."
    [ "$(wsl_version)" = 0 ] || die "This is WSL $(wsl_version). Use scripts/wsl (WSL 1) or scripts/wsl2 (WSL 2)."
}

require_wsl() {
    [ "$(uname -s)" = Linux ] || die "This script is for WSL $1. Use the scripts for your system under scripts/."
    [ "$(wsl_version)" != 0 ] || die "This is not WSL. Use scripts/linux."
    [ "$(wsl_version)" = "$1" ] || die "This is WSL $(wsl_version), not WSL $1. Use the other WSL scripts."
    case "$REPO_ROOT" in
        /mnt/*) echo "Note: the repository is on a Windows drive, which makes building slow. A clone inside WSL is faster." ;;
    esac
}

usage() {
    echo "Usage: $(basename "$0") [options]"
    echo
    echo "$1"
    if [ "$2" = build ]; then
        echo
        echo "Options:"
        echo "  --framework TFM   net8.0 or net10.0 (default: the newest one the installed SDK can build)"
        echo "  --cuda            Linux x64: include NVIDIA support, up to 10 GB on disk (default when an NVIDIA GPU is found)"
        echo "  --cpu             Linux x64: leave NVIDIA support out"
        echo "  --help            Show this help"
    fi
}

# parse_options <description> <build|remove> [arguments]
parse_options() {
    _description="$1"
    _kind="$2"
    shift 2
    while [ $# -gt 0 ]; do
        case "$1" in
            -h|--help) usage "$_description" "$_kind"; exit 0 ;;
            --framework|-f)
                [ "$_kind" = build ] || die "Unknown option $1."
                [ -n "${2:-}" ] || die "$1 needs a value: net8.0 or net10.0."
                TFM="$2"; shift 2 ;;
            --cpu|--cuda)
                [ "$_kind" = build ] || die "Unknown option $1."
                TORCH="${1#--}"; shift ;;
            *) die "Unknown option $1. Try --help." ;;
        esac
    done
    case "$TFM" in
        ''|net8.0|net10.0) ;;
        *) die "Unsupported framework '$TFM'. Use net8.0 or net10.0." ;;
    esac
}

# User-local installs of .NET are often not on PATH, above all in non-interactive shells.
find_dotnet() {
    if ! command -v dotnet >/dev/null 2>&1 && [ -x "$HOME/.dotnet/dotnet" ]; then
        PATH="$HOME/.dotnet:$PATH"
        export PATH DOTNET_ROOT="$HOME/.dotnet"
    fi
    command -v dotnet >/dev/null 2>&1 || die "The .NET SDK was not found. Install .NET 10 from https://dotnet.microsoft.com/download"
    export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
}

is_installed() {
    dotnet tool list --global 2>/dev/null | awk -v id="$TOOL_PACKAGE" 'tolower($1) == tolower(id) { found = 1 } END { exit !found }'
}

require_not_running() {
    if command -v pgrep >/dev/null 2>&1 && pgrep -x "$TOOL_COMMAND" >/dev/null 2>&1; then
        die "Prima is running. Quit it first (Ctrl+Q), so that a training can save its progress."
    fi
}

choose_build() {
    _sdks="$(dotnet --list-sdks 2>/dev/null)"
    if [ -z "$TFM" ]; then
        if echo "$_sdks" | grep -q '^1[0-9]\.'; then TFM=net10.0; else TFM=net8.0; fi
    fi
    case "$TFM" in
        net10.0) echo "$_sdks" | grep -q '^1[0-9]\.' || die "net10.0 needs the .NET 10 SDK or later. Installed: $(echo "$_sdks" | awk '{ print $1 }' | tr '\n' ' ')" ;;
        net8.0) dotnet --list-runtimes | grep -q '^Microsoft.NETCore.App 8\.' || die "net8.0 needs the .NET 8 runtime." ;;
    esac

    BACKEND=""
    case "$(uname -s)-$(uname -m)" in
        Darwin-arm64|Linux-aarch64|Linux-arm64)
            [ -z "$TORCH" ] || die "--$TORCH is only for Linux x64." ;;
        Linux-x86_64)
            if [ -z "$TORCH" ]; then
                if command -v nvidia-smi >/dev/null 2>&1 || [ -x /usr/lib/wsl/lib/nvidia-smi ]; then TORCH=cuda; else TORCH=cpu; fi
            fi
            BACKEND="$TORCH-linux-x64" ;;
        Darwin-x86_64) die "There is no libtorch for Intel Macs, so Prima cannot run here. See COMPATIBILITY.md. (On Apple silicon, use a terminal and a .NET SDK that do not run under Rosetta.)" ;;
        *) die "Prima does not support $(uname -s) on $(uname -m). See COMPATIBILITY.md." ;;
    esac
}

build_package() {
    echo "Framework: $TFM"
    [ -z "$BACKEND" ] || echo "libtorch:  $TORCH (change it with --cpu or --cuda)"
    rm -rf "$TOOL_WORK"
    mkdir -p "$TOOL_WORK"
    set -- "$REPO_ROOT/src/Prima.Tui/Prima.Tui.csproj" --configuration Release --output "$TOOL_WORK/package" -p:TargetFrameworks="$TFM" --verbosity quiet
    [ -z "$BACKEND" ] || set -- "$@" -p:PrimaTorchBackend="$BACKEND"
    dotnet pack "$@" || die "The build failed."
    PACKAGE="$(find "$TOOL_WORK/package" -name "$TOOL_PACKAGE.*.nupkg" | head -n 1)"
    [ -n "$PACKAGE" ] || die "The build made no package."
    VERSION="$(basename "$PACKAGE" .nupkg)"
    VERSION="${VERSION#"$TOOL_PACKAGE".}"
    echo "Built $TOOL_PACKAGE $VERSION ($(du -h "$PACKAGE" | awk '{ print $1 }'))"
}

# The repository's nuget.config maps packages to sources, which "dotnet tool install" cannot combine with a local folder.
# The separate package folder makes sure that a rebuilt package with the same version is not taken from a cache.
install_package() {
    cat > "$TOOL_WORK/nuget.config" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <config>
    <add key="globalPackagesFolder" value="cache" />
  </config>
  <packageSources>
    <clear />
    <add key="local" value="package" />
  </packageSources>
  <packageSourceMapping>
    <clear />
  </packageSourceMapping>
</configuration>
EOF
    (cd "$TOOL_WORK" && dotnet tool install --global "$TOOL_PACKAGE" --version "$VERSION" --framework "$TFM" --configfile "$TOOL_WORK/nuget.config") || die "The installation failed."
}

verify_tool() {
    _tool="${DOTNET_CLI_HOME:-$HOME}/.dotnet/tools/$TOOL_COMMAND"
    [ -x "$_tool" ] || die "$_tool is missing after the installation."
    _version="$("$_tool" --version)" || die "$_tool does not start."
    rm -rf "$TOOL_WORK"
    echo "prima $_version works."
    echo
    case ":$PATH:" in
        *":$(dirname "$_tool"):"*|*":$HOME/.dotnet/tools:"*) echo "Done. Start it with: prima" ;;
        *)
            echo "Done, but $(dirname "$_tool") is not on your PATH. Add this line to your shell profile (~/.zshrc or ~/.bashrc) and open a new terminal:"
            echo "  export PATH=\"\$PATH:$(dirname "$_tool")\""
            echo "Then start it with: prima" ;;
    esac
}

install_tool() {
    parse_options "Builds Prima from this repository and installs it as the global command 'prima'. Fails if it is installed already." build "$@"
    STEPS=4
    step "Checking"
    find_dotnet
    if is_installed; then die "Prima is installed already. Use reinstall-tool.sh to replace it."; fi
    choose_build
    step "Building"
    build_package
    step "Installing"
    install_package
    step "Verifying"
    verify_tool
}

# The new package is built before the old one goes, so a failed build changes nothing.
reinstall_tool() {
    parse_options "Builds Prima from this repository and replaces the installed 'prima', or installs it. Your models, data and settings stay." build "$@"
    STEPS=5
    step "Checking"
    find_dotnet
    require_not_running
    choose_build
    step "Building"
    build_package
    step "Removing the old version"
    if is_installed; then dotnet tool uninstall --global "$TOOL_PACKAGE" || die "The old version could not be removed."; else echo "None installed."; fi
    step "Installing"
    install_package
    step "Verifying"
    verify_tool
}

remove_tool() {
    parse_options "Removes the global command 'prima'. Your models, data and settings stay." remove "$@"
    find_dotnet
    if ! is_installed; then
        echo "Prima is not installed as a tool. Nothing to do."
        return 0
    fi
    require_not_running
    dotnet tool uninstall --global "$TOOL_PACKAGE" || die "Prima could not be removed."
    echo "Your models, data and settings were not touched."
}
