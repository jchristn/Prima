#!/usr/bin/env bash
# Builds libLibTorchSharp.so for Linux inside a manylinux_2_28 container (glibc 2.28, GCC toolset).
# Called by eng/torchsharp/build.sh; not meant to be run directly.
#   /src    third_party/TorchSharp (read-only)
#   /cache  third_party/libtorch-cpu (downloaded libtorch archives)
#   /out    where libLibTorchSharp.so is written
# Arguments: <libtorch archive in /cache> <arch: arm64|x64>
set -euo pipefail
archive="$1"; arch="$2"

mkdir -p /work/src /work/bin/obj /work/libtorch
cp -r /src/src/Native /work/src/Native

case "$archive" in
  *.whl) unzip -q "/cache/$archive" 'torch/lib/*' 'torch/include/*' 'torch/share/*' -d /work/libtorch
         cmake_dir=/work/libtorch/torch/share/cmake/Torch ;;
  *.zip) unzip -q "/cache/$archive" -d /work/libtorch
         cmake_dir=/work/libtorch/libtorch/share/cmake/Torch ;;
  *) echo "unknown archive type: $archive" >&2; exit 1 ;;
esac

bash /work/src/Native/build.sh --configuration Release --arch "$arch" --stripsymbols --libtorchpath "$cmake_dir"
cp "/work/bin/$arch.Release/Native/libLibTorchSharp.so" /out/
echo "glibc symbol versions required:"
objdump -T /out/libLibTorchSharp.so | grep -oE 'GLIBC_[0-9.]+' | sort -Vu | tail -1
