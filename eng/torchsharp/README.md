# TorchSharp in Prima

Prima builds TorchSharp from its own copy of the source, so TorchSharp changes can be made, tested and shipped from this repository without waiting for an upstream release. Changes are meant to go upstream too; once a change is merged and released, the local copy is updated and the patch goes away.

**What this covers:** the layout, which patches are applied, how to rebuild the package, how to send a change upstream, and how to update to a new TorchSharp release.
**Who it's for:** contributors changing TorchSharp itself. Building Prima needs none of this: a plain `dotnet build` restores the committed package.

## Layout

| Path | What it is |
|---|---|
| `third_party/TorchSharp/` | TorchSharp source, imported with `git subtree` from [dotnet/TorchSharp](https://github.com/dotnet/TorchSharp) at the 0.107.0 release commit (`c20b6a1c`), plus the patches below. MIT licensed; see its `LICENSE.txt` and `THIRD-PARTY-NOTICES.TXT`. |
| `eng/packages/TorchSharp.<version>.nupkg` | The TorchSharp package built from that source (about 4 MB). It is committed, so a clone builds without a C++ toolchain. |
| `nuget.config` | Adds `eng/packages` as a package source and maps the `TorchSharp` package to it; everything else comes from nuget.org. |
| `eng/TorchSharp.props` | The package version (`PrimaTorchSharpVersion`), the libtorch version, and the pinned Linux ARM64 libtorch wheel. |
| `eng/LinuxArm64Libtorch.targets` | Downloads (once, checksum-verified) and copies libtorch into applications built for `linux-arm64`, where nuget.org has no libtorch package. |
| `eng/torchsharp/build.sh` | Rebuilds the package from `third_party/TorchSharp`. |
| `eng/torchsharp/upstream.sh` | Sends Prima commits that change `third_party/TorchSharp` to a branch on your TorchSharp fork, optionally opening a pull request. |
| `eng/torchsharp/linux-native.sh`, `repack.py` | Helpers called by `build.sh`: the Linux native build inside the container, and the repackaging step. Not meant to be run directly. |

The libtorch binaries themselves (70 MB to several GB per platform) are not rebuilt: Prima uses PyTorch's official builds, through the `libtorch-*` packages on nuget.org or, for Linux ARM64, PyTorch's official CPU wheel.

## Patches on Top of TorchSharp 0.107.0

| Patch | Why Prima needs it | Upstream |
|---|---|---|
| Linux ARM64 (aarch64) CPU support: `linux-arm64` native layer, runtime detection, packaging | Prima runs on Linux ARM64 (Graviton, Grace, Ampere, DGX Spark, Raspberry Pi 5) | [dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587) (open) |
| `torch.manual_seed` also seeds the Apple Metal (MPS) generator, as in PyTorch | Seeded training on Apple silicon GPUs is reproducible | [dotnet/TorchSharp#1588](https://github.com/dotnet/TorchSharp/pull/1588) (open) |
| A `Scalar` stays alive until the native call that uses it is over (`Scalar.cs`) | The garbage collector could free a number while libtorch still read it, which crashed training in Release builds | [dotnet/TorchSharp#1589](https://github.com/dotnet/TorchSharp/pull/1589) (open) |
| On macOS, load the `libomp` from the libtorch package before libtorch (`Torch.cs`) | libtorch refers to it by its Homebrew path, so without `brew install libomp` nothing worked | [dotnet/TorchSharp#1590](https://github.com/dotnet/TorchSharp/pull/1590) (open) |
| `NativeLibraryLocation.LibTorchDirectory`: load libtorch from a given folder (`NativeLibraryLocation.cs`, `Torch.cs`) | The Windows and Linux x64 installers ship CPU libtorch and load PyTorch's CUDA build from the folder `prima gpu install` puts it in. Managed code only, so the carried-over native layers are unchanged | [dotnet/TorchSharp#1592](https://github.com/dotnet/TorchSharp/pull/1592) (open) |

`git log -- third_party/TorchSharp` lists them.

## What the Package Contains

| Part | Source |
|---|---|
| Managed `TorchSharp.dll` (`net8.0`, `netstandard2.0`) | Built from `third_party/TorchSharp` |
| `osx-arm64` native layer | Built from `third_party/TorchSharp` on an Apple silicon Mac, for macOS 11 and later |
| `linux-arm64` native layer | Built from `third_party/TorchSharp` in a `manylinux_2_28` container (needs glibc 2.17 or later) |
| `linux-x64`, `win-x64`, `win-arm64` native layers | Official TorchSharp 0.107.0 binaries, built by upstream from the same source commit |

The carried-over native layers are binary-compatible with the managed assembly because the import is the exact commit TorchSharp 0.107.0 was built from (its 1,164 native exports match). A patch that changes native code used on those platforms needs a Windows or Linux x64 build before it can ship; the build script prints which layers were rebuilt and which were carried over.

## Rebuilding the Package

After changing `third_party/TorchSharp`:

```bash
eng/torchsharp/build.sh
```

On an Apple silicon Mac this needs the .NET 8 SDK, the Xcode command-line tools, `cmake` (`brew install cmake`) and Docker. It takes about two and a half minutes and:

1. Builds TorchSharp (managed and the `osx-arm64` native layer) with TorchSharp's own build, downloading libtorch for macOS once.
2. Builds the `linux-arm64` native layer in Docker (`--no-linux-arm64` skips it).
3. Repackages: starts from the previous package in `eng/packages`, replaces what was rebuilt, raises the prerelease number in `eng/TorchSharp.props` (`0.107.1-prima.1` becomes `prima.2`, so NuGet caches never serve an old build), and replaces the package in `eng/packages`.

On Linux or Windows the script rebuilds the managed assembly (and Linux ARM64 with Docker) and carries the macOS layer over. Then build Prima, run the tests, and commit `eng/packages`, `eng/TorchSharp.props` and the source change together.

To run TorchSharp's own tests against your change:

```bash
cd third_party/TorchSharp
dotnet build -c Release /p:SkipCuda=true /p:NuGetAudit=false
dotnet test test/TorchSharpTest/TorchSharpTest.csproj -c Release --no-build -- xUnit.ParallelizeTestCollections=false
```

> [!NOTE]
> TorchSharp's `src/Native/build.sh` runs `make install` only once per build folder. `eng/torchsharp/build.sh` clears that guard; when building by hand after a native change, delete `third_party/TorchSharp/bin/obj/arm64.Release/Native/.install.guard` and `.../Native/LibTorchSharp/libLibTorchSharp.dylib` first.

## Sending a Change Upstream

Make the change as its own Prima commit that touches only `third_party/TorchSharp` (plus tests there), then:

```bash
eng/torchsharp/upstream.sh my-branch <commit> [<commit>...] [--pr]
```

The script turns the commits into patches relative to `third_party/TorchSharp`, applies them on top of `dotnet/TorchSharp` `main` in a work clone (`third_party/TorchSharp/bin/upstream`), and pushes `my-branch` to your fork (`TORCHSHARP_FORK`, default `<your GitHub login>/TorchSharp`). With `--pr` it also opens the pull request with the GitHub CLI. Add the pull request to the table above.

## Updating to a New TorchSharp Release

```bash
git subtree pull --prefix=third_party/TorchSharp https://github.com/dotnet/TorchSharp <release-commit> --squash
```

1. Resolve conflicts. Patches that were merged upstream disappear; remove them from the table above.
2. Update `eng/TorchSharp.props`: `LibTorchVersion` (the `libtorch-*` package references follow it), the Linux ARM64 wheel URL, file name and SHA-256, and `PrimaTorchSharpVersion` (for example `0.108.1-prima.1`). Set `OFFICIAL_VERSION` in `eng/torchsharp/build.sh` to the new release.
3. Rebuild with `eng/torchsharp/build.sh --keep-version --from-official`, so the carried-over native layers come from the new official package, then build and test Prima.

Use the commit the release was built from, not the tip of `main`, so that carried-over native layers match. When no patches remain, Prima can go back to the official `TorchSharp` package: delete `eng/packages`, the `prima-torchsharp` source in `nuget.config`, and set `PrimaTorchSharpVersion` to the official version.
