#!/usr/bin/env bash
# Rebuilds eng/packages/TorchSharp.<version>.nupkg from the source in third_party/TorchSharp.
#
#   eng/torchsharp/build.sh [--no-linux-arm64] [--keep-version] [--from-official]
#
# What is rebuilt depends on the machine:
#   managed TorchSharp.dll   always (needs the .NET 8 SDK)
#   osx-arm64 native         on an Apple silicon Mac (needs Xcode command-line tools and cmake)
#   linux-arm64 native       with Docker (native on ARM64 hosts, emulated elsewhere); skip with --no-linux-arm64
#   linux-x64, win-x64, win-arm64 natives are carried over (official TorchSharp 0.107.0 builds of the same source)
# Native libraries that are not rebuilt are carried over from the previous package in eng/packages
# (or, the first time or with --from-official, from the official TorchSharp package of OFFICIAL_VERSION), and the
# summary says which. Use --from-official after updating third_party/TorchSharp to a new release.
#
# By default the prerelease number in eng/TorchSharp.props is incremented (0.107.1-prima.1 -> prima.2) and the
# old package is removed, so NuGet caches never serve a stale build. Commit eng/packages and eng/TorchSharp.props.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
TS="$ROOT/third_party/TorchSharp"
PROPS="$ROOT/eng/TorchSharp.props"
FEED="$ROOT/eng/packages"
CACHE="$ROOT/third_party/libtorch-cpu"
WORK="$TS/bin/prima-package"
OFFICIAL_VERSION=0.107.0
LINUX_ARM64=1; BUMP=1; FROM_OFFICIAL=0
for arg in "$@"; do
  case "$arg" in
    --no-linux-arm64) LINUX_ARM64=0 ;;
    --keep-version) BUMP=0 ;;
    --from-official) FROM_OFFICIAL=1 ;;
    -h|--help) sed -n '2,20p' "$0"; exit 0 ;;
    *) echo "unknown option $arg" >&2; exit 2 ;;
  esac
done

prop() { sed -n "s:.*<$1>\(.*\)</$1>.*:\1:p" "$PROPS"; }
OLD_VERSION="$(prop PrimaTorchSharpVersion)"
if [ "$BUMP" = 1 ]; then
  n="${OLD_VERSION##*.}"; VERSION="${OLD_VERSION%.*}.$((n + 1))"
else
  VERSION="$OLD_VERSION"
fi
mkdir -p "$WORK" "$CACHE" "$FEED"

# ---- Base package -------------------------------------------------------------------------------------------
BASE="$FEED/TorchSharp.$OLD_VERSION.nupkg"
if [ "$FROM_OFFICIAL" = 1 ] || [ ! -f "$BASE" ]; then
  BASE="$CACHE/torchsharp.$OFFICIAL_VERSION.nupkg"
  if [ ! -f "$BASE" ]; then
    echo "==> Downloading the official TorchSharp $OFFICIAL_VERSION package (base for carried-over files)"
    curl -fsSL -o "$BASE" "https://api.nuget.org/v3-flatcontainer/torchsharp/$OFFICIAL_VERSION/torchsharp.$OFFICIAL_VERSION.nupkg"
  fi
  BASE_LABEL="official TorchSharp $OFFICIAL_VERSION"
else
  BASE_LABEL="TorchSharp $OLD_VERSION (previous Prima package)"
fi
FILES=()

# ---- Managed (and the osx-arm64 native layer on Apple silicon) -------------------------------------------
if [ "$(uname -s)" = Darwin ] && [ "$(uname -m)" = arm64 ]; then
  command -v cmake >/dev/null || { echo "cmake is required (brew install cmake)" >&2; exit 1; }
  echo "==> Building TorchSharp (managed + osx-arm64 native)"
  # Without a target the library would run only on this Mac's macOS version and later. 11.0 is libtorch's minimum too.
  # CMake remembers the target of its first run, so its cache goes.
  export MACOSX_DEPLOYMENT_TARGET=11.0
  rm -f "$TS/bin/obj/arm64.Release/Native/CMakeCache.txt"
  # TorchSharp's build.sh runs 'make install' only once (.install.guard) and its install step edits rpaths, which
  # fails on an already-installed library. Remove both so every run relinks and reinstalls the native layer.
  rm -f "$TS/bin/obj/arm64.Release/Native/.install.guard" "$TS/bin/obj/arm64.Release/Native/LibTorchSharp/libLibTorchSharp.dylib"
  (cd "$TS" && dotnet build -c Release /p:SkipCuda=true /p:NuGetAudit=false -v:minimal -nologo)
  FILES+=("runtimes/osx-arm64/native/libLibTorchSharp.dylib=$TS/bin/arm64.Release/Native/libLibTorchSharp.dylib")
  SOURCE_osx_arm64="rebuilt from source"
else
  echo "==> Building managed TorchSharp"
  (cd "$TS" && dotnet build src/TorchSharp/TorchSharp.csproj -c Release /p:SkipNative=true /p:NuGetAudit=false -v:minimal -nologo)
fi
for tfm in net8.0 netstandard2.0; do
  FILES+=("lib/$tfm/TorchSharp.dll=$TS/bin/AnyCPU.Release/TorchSharp/$tfm/TorchSharp.dll")
done

# ---- Linux native layers in Docker --------------------------------------------------------------------------
fetch() {  # fetch <url> <file> <sha256>
  if [ ! -f "$CACHE/$2" ]; then
    echo "==> Downloading $1"
    curl -fsSL -o "$CACHE/$2.partial" "$1"
    echo "$3  $CACHE/$2.partial" | shasum -a 256 -c - >/dev/null
    mv "$CACHE/$2.partial" "$CACHE/$2"
  fi
}
linux_native() {  # linux_native <rid> <docker platform> <image> <archive> <arch>
  echo "==> Building $1 native layer in Docker ($3)"
  mkdir -p "$WORK/$1"
  docker run --rm --platform "$2" -v "$TS:/src:ro" -v "$CACHE:/cache:ro" -v "$WORK/$1:/out" \
    -v "$ROOT/eng/torchsharp/linux-native.sh:/linux-native.sh:ro" "$3" bash /linux-native.sh "$4" "$5"
  FILES+=("runtimes/$1/native/libLibTorchSharp.so=$WORK/$1/libLibTorchSharp.so")
  eval "SOURCE_${1//-/_}=\"rebuilt from source\""
}
if [ "$LINUX_ARM64" = 1 ]; then
  command -v docker >/dev/null || { echo "Docker is required for linux-arm64 (or pass --no-linux-arm64)" >&2; exit 1; }
  fetch "$(prop PrimaLinuxArm64WheelUrl | sed 's/%25/%/g')" "$(prop PrimaLinuxArm64WheelFile)" "$(prop PrimaLinuxArm64WheelSha256)"
  linux_native linux-arm64 linux/arm64 quay.io/pypa/manylinux_2_28_aarch64 "$(prop PrimaLinuxArm64WheelFile)" arm64
fi

# ---- Package ----------------------------------------------------------------------------------------------
OUT="$WORK/TorchSharp.$VERSION.nupkg"
ARGS=()
for f in "${FILES[@]}"; do ARGS+=(--file "$f"); done
python3 -I "$ROOT/eng/torchsharp/repack.py" --base "$BASE" --out "$OUT" --version "$VERSION" \
  --note "Built for Prima from third_party/TorchSharp (TorchSharp $OFFICIAL_VERSION plus the patches in eng/torchsharp/README.md)." \
  "${ARGS[@]}"

rm -f "$FEED"/TorchSharp.*.nupkg
cp "$OUT" "$FEED/"
if [ "$VERSION" != "$OLD_VERSION" ]; then
  sed -i.bak "s:<PrimaTorchSharpVersion>$OLD_VERSION</PrimaTorchSharpVersion>:<PrimaTorchSharpVersion>$VERSION</PrimaTorchSharpVersion>:" "$PROPS" && rm -f "$PROPS.bak"
fi

echo
echo "TorchSharp $VERSION -> eng/packages/TorchSharp.$VERSION.nupkg ($(du -h "$FEED/TorchSharp.$VERSION.nupkg" | cut -f1))"
echo "  managed      rebuilt from source"
for rid in osx-arm64 linux-arm64 linux-x64 win-x64 win-arm64; do
  var="SOURCE_${rid//-/_}"
  printf "  %-12s %s\n" "$rid" "${!var:-carried over from $BASE_LABEL}"
done
echo "Next: dotnet build src/Prima.sln, run the tests, and commit eng/packages and eng/TorchSharp.props."
