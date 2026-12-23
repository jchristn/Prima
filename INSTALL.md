# Installing Prima

Download Prima from the **[latest release](https://github.com/jchristn/Prima/releases/latest)**. Every installer
holds the same four things, which share one copy of the .NET runtime and libtorch, so nothing else needs installing:

- **Prima**, the desktop app;
- **`prima`**, the terminal app (see [TUI.md](TUI.md));
- **`Prima.Training`**, **`Prima.FineTuning`** and **`Prima.Inference`**, the command-line tools (see [CLI.md](CLI.md)).

To build from source instead, see the [Developer Guide](DEVELOPER_GUIDE.md).

## Which file to download

| Platform | File | Commands on PATH |
| --- | --- | --- |
| Windows x64 | `prima-<version>-win-x64-setup.exe` | yes |
| Windows on ARM64 (for example Snapdragon X) | `prima-<version>-win-arm64-setup.exe` | yes |
| macOS on Apple silicon | `prima-<version>-osx-arm64.pkg` (recommended) | yes |
| macOS on Apple silicon, drag and drop | `prima-<version>-osx-arm64.dmg` | link them yourself |
| Debian, Ubuntu | `prima_<version>_amd64.deb` or `prima_<version>_arm64.deb` | yes |
| Fedora, RHEL | `prima-<version>-1.x86_64.rpm` or `prima-<version>-1.aarch64.rpm` | yes |
| Any Linux | `Prima-<version>-x86_64.AppImage` or `Prima-<version>-aarch64.AppImage` | no |
| Portable, scripts and containers | `prima-<version>-<rid>.zip` (Windows) or `.tar.gz` (macOS, Linux) | no |

Not sure which Mac you have? Apple menu > **About This Mac**: "Chip: Apple M..." is Apple silicon. There is no build for
Intel Macs, because PyTorch no longer makes libtorch for them.

To check a download, compare it with `SHA256SUMS` from the same release:
`shasum -a 256 -c SHA256SUMS --ignore-missing` (macOS), `sha256sum -c SHA256SUMS --ignore-missing` (Linux), or
`Get-FileHash <file>` in PowerShell (Windows).

## GPUs

| Installer | Trains on |
| --- | --- |
| macOS | The Apple silicon GPU (Metal), or the CPU |
| Windows x64, Linux x64 | The CPU |
| Windows ARM64, Linux ARM64 | The CPU |

The Windows and Linux x64 installers use the CPU build of libtorch because the CUDA build is several gigabytes, larger
than a release download can be. The small models Prima trains still train on the CPU, just more slowly. To train on an
NVIDIA GPU, build Prima from source (`dotnet build` picks the CUDA build on Windows and Linux x64), or install the
terminal app with the script for your system in `scripts/`, which builds it for your GPU (see [TUI.md](TUI.md)).
[COMPATIBILITY.md](COMPATIBILITY.md) has the full list.

## Windows

1. Run `prima-<version>-win-x64-setup.exe` (or `-win-arm64-setup.exe`).
2. Windows shows **"Windows protected your PC"** because the installer is not code-signed. Click **More info**, then
   **Run anyway**. If your browser warns that the file *isn't commonly downloaded*, choose **Keep** (in Edge: the
   **...** menu on the download, **Keep**, then **Show more > Keep anyway**).
3. Accept the MIT license and choose where to install. The default is `C:\Program Files\Prima`.

Prima appears in the Start menu. The installer adds its folder to the system PATH, so a new terminal can run `prima`,
`Prima.Training`, `Prima.FineTuning` and `Prima.Inference`.

**Portable `.zip`:** unblock it first (right-click > **Properties** > **Unblock**, or `Unblock-File` in PowerShell), then
extract it anywhere and run `Prima.Desktop.exe` or `prima.exe` from the folder.

**Uninstall:** **Settings > Apps > Installed apps > Prima > Uninstall**. Your datasets and models stay where you saved
them, and Prima's settings stay in `%APPDATA%\Prima`.

## macOS

### The .pkg (recommended)

1. Open `prima-<version>-osx-arm64.pkg`.
2. macOS says *"prima-<version>-osx-arm64.pkg" Not Opened* because the package is not signed with an Apple Developer
   ID. Click **Done** (not Move to Trash), open **System Settings > Privacy & Security**, scroll to **Security**, click
   **Open Anyway** next to the message about the package, and confirm with your password. The button shows for about
   an hour after the blocked attempt.
3. Follow the installer. It puts **Prima** in Applications and links the four commands into `/usr/local/bin`.

To skip the prompt, install from Terminal: `sudo installer -pkg ~/Downloads/prima-<version>-osx-arm64.pkg -target /`

The first time you open **Prima** itself, macOS may block it the same way. Use **Open Anyway** again, or run
`xattr -dr com.apple.quarantine /Applications/Prima.app`. On macOS 15 and later, Control-click > **Open** no longer
gets past this prompt.

### The .dmg

Open the disk image and drag **Prima** to **Applications**. Then clear the download flag, which the app needs before it
will open:

```bash
xattr -dr com.apple.quarantine /Applications/Prima.app
```

The disk image also has a note, *If Prima won't open.txt*, with the same steps. The `.dmg` does not put the commands on
your PATH; to have them, link them yourself:

```bash
sudo mkdir -p /usr/local/bin
for c in prima Prima.Training Prima.FineTuning Prima.Inference; do
  sudo ln -sf "/Applications/Prima.app/Contents/MacOS/$c" "/usr/local/bin/$c"
done
```

**Uninstall:** drag **Prima** from Applications to the Trash, then remove the command links:
`sudo rm -f /usr/local/bin/prima /usr/local/bin/Prima.Training /usr/local/bin/Prima.FineTuning /usr/local/bin/Prima.Inference`

## Linux

There is no prompt on Linux.

**Debian and Ubuntu:**

```bash
sudo apt install ./prima_<version>_amd64.deb      # or _arm64.deb
```

**Fedora and RHEL:**

```bash
sudo dnf install ./prima-<version>-1.x86_64.rpm    # or .aarch64.rpm
```

Both install Prima in `/opt/prima`, add **Prima** to the applications menu, and link `prima`, `Prima.Training`,
`Prima.FineTuning` and `Prima.Inference` into `/usr/bin`. Uninstall with `sudo apt remove prima` or
`sudo dnf remove prima`.

**AppImage**, for any distribution: make it executable and run it. It opens the desktop app.

```bash
chmod +x Prima-<version>-x86_64.AppImage
./Prima-<version>-x86_64.AppImage
```

Older distributions need `libfuse2` to run AppImages (`sudo apt install libfuse2`). Without FUSE, run it with
`--appimage-extract-and-run`.

**Portable `.tar.gz`:** `tar -xzf prima-<version>-linux-x64.tar.gz`, then run `./prima` or `./Prima.Desktop` from the
folder.

## After installing

Open **Prima**, or run `prima` in a new terminal. To check that training will use the device you expect:

```bash
Prima.Training --device-info
```

The [README](README.md#quick-start) walks through a first model in a few minutes. If something goes wrong, see
[TROUBLESHOOTING.md](TROUBLESHOOTING.md).
