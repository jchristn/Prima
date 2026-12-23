## Installing

> [!IMPORTANT]
> **These builds are not code-signed, so Windows and macOS block the first launch.** This is expected and does not
> mean the download is damaged. Prima is free, open-source software, and signing certificates are an ongoing cost we
> choose not to pass on. The steps to allow Prima are below. To confirm a file is the one published here, check it
> against `SHA256SUMS`.

### macOS: "Prima" Not Opened

macOS shows *"Prima" Not Opened. Apple could not verify "Prima" is free of malware that may harm your Mac or compromise
your privacy.* with **Move to Trash** and **Done** buttons. To open it anyway:

1. Click **Done**. Do not click Move to Trash.
2. Open **System Settings > Privacy & Security** and scroll down to **Security**.
3. Next to *"Prima" was blocked to protect your Mac*, click **Open Anyway**. The button only appears for about an hour
   after the blocked attempt; if it is missing, try to open Prima again first.
4. Click **Open Anyway** again in the dialog that follows and enter your password. You only do this once.

The same steps apply to the `.pkg` installer, which macOS names after the file. Or skip the prompt in Terminal:

```bash
xattr -dr com.apple.quarantine ~/Downloads/prima-{version}-osx-arm64.pkg   # before opening the .pkg
sudo installer -pkg ~/Downloads/prima-{version}-osx-arm64.pkg -target /    # or install it with no prompt at all
xattr -dr com.apple.quarantine /Applications/Prima.app                     # after copying the app from the .dmg
```

On macOS 15 and later, Control-click > **Open** no longer bypasses this prompt.

### Windows: "Windows protected your PC"

Click **More info**, then **Run anyway**. If your browser warns that the file *isn't commonly downloaded*, choose
**Keep** (in Edge: the **...** menu on the download, **Keep**, then **Show more > Keep anyway**). For a `.zip`, run
`Unblock-File` on it (or right-click > Properties > Unblock) before extracting.

### Linux

No prompt. `sudo apt install ./prima_{version}_amd64.deb`, `sudo dnf install ./prima-{version}-1.x86_64.rpm`, or
`chmod +x` the AppImage and run it (older distributions need `libfuse2` for AppImages).

### Which file to download

| Platform | File |
| --- | --- |
| Windows (x64) | `prima-{version}-win-x64-setup.exe` |
| Windows (ARM64, for example Snapdragon X) | `prima-{version}-win-arm64-setup.exe` |
| macOS (Apple silicon) | `prima-{version}-osx-arm64.pkg` (recommended) or `prima-{version}-osx-arm64.dmg` |
| Debian / Ubuntu | `prima_{version}_amd64.deb` (or `_arm64.deb`) |
| Fedora / RHEL | `prima-{version}-1.x86_64.rpm` (or `.aarch64.rpm`) |
| Any Linux | `Prima-{version}-x86_64.AppImage` (or `-aarch64.AppImage`) |
| Scripts and containers | `prima-{version}-<rid>.tar.gz` / `.zip` (unpack and run; nothing to install) |

Every installer includes the Prima desktop app, the `prima` terminal app, and the `Prima.Training`,
`Prima.FineTuning` and `Prima.Inference` command-line tools. The `.pkg`, the Windows installer and the `.deb`/`.rpm`
put the commands on your PATH; open a new terminal and run `prima`.

**GPUs.** The macOS build trains on the Apple silicon GPU (Metal). The Windows and Linux x64 installers carry the CPU
build of libtorch and train on the CPU until you add NVIDIA GPU support, PyTorch's own CUDA build (a 2.9 GB download
on Windows, 3.9 GB on Linux). On a computer with an NVIDIA driver the Windows installer offers it as a checked box;
otherwise use Settings > Compute device > Download GPU support, or run `prima gpu install`, then start Prima again.
There is no build for Intel Macs, because PyTorch no longer makes libtorch for them.

Not sure which Mac you have? Apple menu > **About This Mac**: "Chip: Apple M..." is Apple silicon, "Processor: Intel"
is Intel.

Full instructions: [INSTALL.md](https://github.com/jchristn/Prima/blob/main/INSTALL.md). To build from source, use the
**Source code** archives below and follow [DEVELOPER_GUIDE.md](https://github.com/jchristn/Prima/blob/main/DEVELOPER_GUIDE.md).
