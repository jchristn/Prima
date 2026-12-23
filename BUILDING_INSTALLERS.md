# Building the Installers

Prima's installers are built by **Prima.Publisher** (`src/Prima.Publisher`), a console app that reads
[`publisher.json`](publisher.json) and builds one channel (one kind of installer) at a time. This page is for
maintainers. To install Prima, see [INSTALL.md](INSTALL.md).

## What gets built

Each runtime is published once, self-contained, into one folder: the desktop app plus the terminal app (renamed
`prima`) and the three command-line tools. They share the .NET runtime and libtorch, so the installers stay small
enough for a GitHub release. Every channel packages that folder.

| System | Channel | Files |
| --- | --- | --- |
| Windows | `inno` | `prima-<v>-win-x64-setup.exe`, `prima-<v>-win-arm64-setup.exe`, and a `.zip` of each |
| macOS | `pkg`, `dmg` | `prima-<v>-osx-arm64.pkg`, `prima-<v>-osx-arm64.dmg`, `prima-<v>-osx-arm64.tar.gz` |
| Linux | `debrpm`, `appimage` | `prima_<v>_amd64.deb`, `prima_<v>_arm64.deb`, `prima-<v>-1.x86_64.rpm`, `prima-<v>-1.aarch64.rpm`, `Prima-<v>-x86_64.AppImage`, `Prima-<v>-aarch64.AppImage`, and a `.tar.gz` of each runtime |

The Windows and Linux x64 builds use CPU libtorch (`publishProperties` in `publisher.json` sets
`PrimaTorchBackend=cpu-win-x64` and `cpu-linux-x64`): the CUDA libtorch is about 5.5 GB compressed, and a release file
can be at most 2 GB. There is no `osx-x64` runtime, because PyTorch makes no libtorch for Intel Macs.

The WiX, winget, Chocolatey, Homebrew, apt and yum channels are in `publisher.json` but disabled.

## Building on your own machine

```bash
./build-installers.sh            # macOS or Linux: this system's installers
./build-installers.sh --all      # macOS: also the Linux and Windows installers, in Docker
./build-installers.sh --dry-run  # print what would be built
build-installers.bat             # Windows
```

The version comes from `<Version>` in `src/Directory.Build.props`; pass a version to override it for the file names.
Files land in `installers/<version>/<system>/`, with one `SHA256SUMS` in `installers/<version>/`. Staging folders are
in `dist/staging/`. Both folders are ignored by git.

What each system needs:

- **macOS:** the .NET 10 SDK and Xcode's command-line tools (`codesign`, `pkgbuild`, `productbuild`, `hdiutil`).
  `--all` also needs Docker; the Windows step runs the `amake/innosetup` image under x64 emulation, so on Apple
  silicon Docker Desktop needs Rosetta or QEMU emulation turned on.
- **Linux:** the .NET 10 SDK, [fpm](https://fpm.readthedocs.io) (`gem install fpm`), `rpm`, and
  [appimagetool](https://github.com/AppImage/appimagetool). `scripts/docker/linux.Dockerfile` installs exactly these.
- **Windows:** the .NET 10 SDK and [Inno Setup 6](https://jrsoftware.org/isinfo.php) with `iscc` on PATH
  (`choco install innosetup`).

How `--all` works on a Mac:

- `scripts/docker/build-linux.sh` builds a container from `scripts/docker/linux.Dockerfile` and runs
  `scripts/linux/build-installers.sh` in it. The repository and the NuGet cache are mounted at the same paths as on
  the Mac, so restore's paths stay valid.
- `scripts/docker/build-windows.sh` publishes the Windows runtimes on the Mac (.NET builds for Windows from anywhere)
  and puts `scripts/docker/wine/iscc` on PATH, which compiles the Inno Setup script with Inno Setup under Wine in a
  container.

To run one channel by hand:

```bash
dotnet build src/Prima.Publisher -c Release -f net10.0
dotnet src/Prima.Publisher/bin/Release/net10.0/Prima.Publisher.dll --validate
dotnet src/Prima.Publisher/bin/Release/net10.0/Prima.Publisher.dll --channel pkg --version 0.1.0 --dry-run
```

`--help` lists every option. `--channels-for <windows|macos|linux>` prints the enabled channels for a system.

## Signing

None of the builds are code-signed. On macOS the app is ad-hoc signed (`codesign --sign -`), which lets it run once the
user allows it; the `.pkg` and `.dmg` are not notarized. The Windows installers are unsigned. INSTALL.md and
`.github/release-install-notes.md` tell users how to get past the prompts. `signing.vaultRefs` in `publisher.json`
is where certificates would go.

## Publishing a release

1. Make sure `CHANGELOG.md` has a non-empty `## [<version>]` section and that `<Version>` in
   `src/Directory.Build.props` is the version to release. Only a person decides the version.
2. Tag the commit and push the tag:

   ```bash
   git tag -a v0.1.0 -m "Prima 0.1.0"
   git push origin v0.1.0
   ```

`.github/workflows/release.yml` then builds the installers on Windows, macOS and Linux runners, installs and runs each
one, and only when all three pass creates the GitHub release, titled *Prima <version>*. The notes are
`.github/release-install-notes.md`, then `## What's changed` and the changelog section
(`.github/scripts/release-notes.sh` builds them). A version with a hyphen, such as `0.2.0-beta.1`, is marked
pre-release.

**Without GitHub Actions** (the 0.1.0 release was made this way), build everything on a Mac and upload it with `gh`:

```bash
./build-installers.sh --all
git tag -a v0.1.0 -m "Prima 0.1.0" && git push origin v0.1.0
bash .github/scripts/release-notes.sh 0.1.0 > /tmp/notes.md
gh release create v0.1.0 --title "Prima 0.1.0" --notes-file /tmp/notes.md --latest \
  installers/0.1.0/*/* installers/0.1.0/SHA256SUMS
```

To test the release workflow without publishing, run **Release check** from the Actions tab
(`gh workflow run release-check.yml --ref main`). It builds and verifies on all three runners and publishes nothing.
It runs only when started by hand, to save Actions minutes.
