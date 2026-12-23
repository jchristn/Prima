#!/usr/bin/env bash
# Shared by scripts/macos/build-installers.sh and scripts/linux/build-installers.sh (sourced, not run).
# Builds Prima.Publisher and runs every channel publisher.json enables for one operating system.
#
# run_installer_channels OS VERSION DRYRUN [publisher options...]
#   OS       windows, macos or linux: whose channels to run
#   VERSION  the release version, for the file names
#   DRYRUN   --dry-run to print the plan only, or empty

PRIMA_TFM="net10.0"

die() { echo "Error: $*" >&2; exit 1; }

# The version is set in one place, src/Directory.Build.props.
project_version() {
    sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$REPO_ROOT/src/Directory.Build.props" | head -n 1
}

build_publisher() {
    command -v dotnet >/dev/null 2>&1 || die "dotnet was not found on PATH. Install the .NET 10 SDK: https://dotnet.microsoft.com/download"
    echo "Building Prima.Publisher..."
    dotnet build "$REPO_ROOT/src/Prima.Publisher/Prima.Publisher.csproj" -c Release -f "$PRIMA_TFM" -p:TargetFrameworks="$PRIMA_TFM" -v quiet -nologo \
        || die "Prima.Publisher did not build."
    PUBLISHER="$REPO_ROOT/src/Prima.Publisher/bin/Release/$PRIMA_TFM/Prima.Publisher.dll"
}

run_installer_channels() {
    local os="$1" version="$2" dryrun="$3"
    shift 3
    local out="$REPO_ROOT/installers/$version"
    local staging="$REPO_ROOT/dist/staging/$os"
    local channels failed="" ch

    channels="$(dotnet "$PUBLISHER" --channels-for "$os" --repo "$REPO_ROOT")" || die "Prima.Publisher could not list the $os channels."
    if [ -z "$channels" ]; then
        echo "No enabled channels for $os in publisher.json."
        return 0
    fi

    # Each run publishes every runtime once, and the channels after the first reuse it.
    rm -rf "$staging"
    mkdir -p "$out" "$staging"
    echo "Channels for $os: $channels"
    echo
    for ch in $channels; do
        echo "==> $ch"
        # shellcheck disable=SC2086 # dryrun is empty or one flag
        if ! dotnet "$PUBLISHER" --framework "$PRIMA_TFM" --channel "$ch" --version "$version" --repo "$REPO_ROOT" \
            --out "$out" --staging "$staging" $dryrun "$@"; then
            echo "    (channel '$ch' failed; is its packaging tool installed?)"
            failed="$failed $ch"
        fi
        echo
    done

    if [ -n "$failed" ]; then
        echo "Channels that failed for $os:$failed"
        return 1
    fi
    return 0
}

list_installers() {
    local out="$REPO_ROOT/installers/$1"
    echo "Installers in $out:"
    find "$out" -maxdepth 2 -type f ! -name 'SHA256SUMS' | sed "s|$out/|  |" | sort
}

# One SHA256SUMS over every file in installers/<version>, as the release has.
write_checksums() {
    local out="$REPO_ROOT/installers/$1"
    (
        cd "$out" || exit 1
        find . -mindepth 2 -maxdepth 2 -type f | sed 's|^\./||' | sort | while read -r file; do
            if command -v sha256sum >/dev/null 2>&1; then
                (cd "$(dirname "$file")" && sha256sum "$(basename "$file")")
            else
                (cd "$(dirname "$file")" && shasum -a 256 "$(basename "$file")")
            fi
        done > SHA256SUMS
    )
    echo "Wrote $out/SHA256SUMS"
}
