# Prima TUI plan

**Status:** done on 2026-12-20. The [terminal app guide](../TUI.md) describes the result.

What turned out differently:

- The parity test reads the desktop app's views and the terminal app's source. `parity.json` lists only what the terminal app leaves out, with reasons.
- The menu stays open from 100 columns. The app asks for more room below 60 by 18.
- Real use exposed a crash in Release builds: the garbage collector freed tensors and numbers that libtorch was still using. It affected every Prima app and is fixed in `Prima.Core` and in Prima's TorchSharp.
- Closing the terminal window during training saves a checkpoint too.
- Not run: the scripts on a real WSL machine, and training on an NVIDIA GPU. WSL detection was tested with a simulated kernel name, and the CUDA package was built and installed on a Mac. The tests and install scripts pass on Windows, Linux and macOS in GitHub Actions.

A terminal app for Prima that does what the desktop app does, plus the parts of the interactive console the desktop app lacks. It installs as a global .NET tool, so you open it by typing `prima`.

## Goals

- Every screen and action in the desktop app has a home in the TUI, with the same data, the same validation and the same wording.
- Everything works from the keyboard, over SSH, at 80 by 24. The mouse works too.
- Models, datasets, settings and run history are shared with the desktop app, in the same data folder.
- One command installs it on macOS, Linux, WSL 1, WSL 2 and Windows.
- Tests drive the real screens without a terminal, and a parity test fails when a desktop feature has no TUI counterpart.

Not in scope: replacing the CLIs, new training features, a published NuGet package, CI, and version bumps.

## What the reference apps taught

- **Armada:** the app is built from a composition root that takes a terminal backend, so tests run the real thing. Header, sidebar, main area and status bar; the sidebar shrinks and then hides on narrow terminals; one command palette reaches everything; a parity file is checked by a test; a clear "terminal too small" screen.
- **Armor:** a splash with the logo, tagline and links that any key dismisses; confirmations that say what will be lost; a failure is written to a file and shown after the terminal is restored.
- **Mux:** global tool packaging, and the script set (`install-tool`, `reinstall-tool`, `remove-tool`) with numbered steps, checks before changes and clear errors.
- **TUIKit:** always show which pane has focus, never advertise a key that would type a letter, offer F1 as well as `?`, fall back to ASCII, and test on `HeadlessBackend`.

## Architecture

The desktop app's data access, services and view models hold almost no UI code. They move to a new library that both apps use, so parity is shared code instead of a copy.

| Project | Role |
|---|---|
| `Prima.Workbench` (new) | Data, models, services and view models from `Prima.Desktop`. No Avalonia, no charts, no icons. |
| `Prima.Desktop` | Views, converters, controls, dialogs, theme. Behavior unchanged. |
| `Prima.Tui` (new) | TUIKit shell, screens, dialogs, themes, text catalog. Packed as the tool `prima`. |

What replaces the UI ties in the view models:

- `Dispatcher.UIThread` and `DispatcherTimer`: `IUiDispatcher` with a timer.
- Clipboard: `IClipboardService`.
- Theme, accent and font size: `IAppearanceService`.
- LiveCharts series: the desktop chart is built from `LossHistory` in the view; the TUI draws the same history as a braille line chart.
- Material icons: converters in the desktop project, chosen by navigation key and status.
- Service registration, startup migration and backup: shared `WorkbenchHost`.

TUIKit's loop moves between thread pool threads, and view models resume after `await`. The TUI therefore runs commands under a synchronization context that posts back to the TUIKit loop, so view model state only changes between frames.

## Screens

| Screen | Contents |
|---|---|
| Home | What Prima does, getting-started steps, library summary, links |
| Training | Data, JSONL options, model, tokenizer, training settings, device and safety, output; live progress, loss chart, log; pause, resume, stop; interrupted runs; what to do next |
| Fine-Tuning | Base model, data, compatibility warnings, settings, output; the same live view |
| Inference | Load a model, prompt, streaming output, sampling settings, templates, history, limits, copy and save |
| Models | Search, filter, sort, details and lineage, rename, duplicate, relocate, import, delete, send to another screen |
| Data | Search, filter, import, preview, validate, statistics, models trained on it, send to another screen |
| Convert | GGUF and ONNX options, estimates, queue, history |
| Monitor | Device metrics, history chart, thermal events with filter and export |
| Tools | Tokenizer inspector, sample data generator, hardware detection details |
| Settings | Appearance, folders, device, safety, limits, checkpoints, export, import and reset |

Splash and welcome guide follow the desktop app. Notifications appear as toasts and stay in a history.

## Keys

- `Ctrl+K` command palette, `F1` or `?` help, `Ctrl+Q` quit, `Ctrl+B` sidebar, `Esc` back to the sidebar.
- `Alt+1` to `Alt+9` and `Alt+0` open screens. The digits alone work in the sidebar.
- `F9` runs the screen's main action (train, generate, convert). `F8` stops it. `F7` pauses or resumes.
- `F5` refreshes, `F2` renames, `Delete` removes, `/` searches.
- `Ctrl+N` notification history.

The status bar shows only keys that work where the focus is. Quitting during training asks first and saves a checkpoint.

## Command line

`prima [--screen NAME] [--data-dir PATH] [--theme NAME] [--lang CODE] [--no-splash] [--ascii] [--version] [--help]`

Unknown options print a hint and return 2. Without an interactive terminal it explains itself and returns 1.

## Requirements from ~/Code/Agents

- **CODE_STYLE:** new code follows it, with warnings as errors in `Prima.Tui`. Code moved from the desktop project keeps its style, so the move stays reviewable.
- **BACKEND_TEST_ARCHITECTURE:** Touchstone suites in `Test.Shared`, run by `Test.Automated`, xUnit and NUnit.
- **I18N:** every string the TUI owns comes from a catalog with a fallback, a missing-key test and a pseudo-locale. Text from the shared view models stays English, as in the desktop app. English ships first; translating means doing the shared text too, which is separate work.
- **SIMULATED_USER_TESTING:** the installed tool is run in a real pseudo-terminal at several sizes.
- **REPOSITORY_REQUIREMENTS and WRITING_DOCUMENTS:** README, CHANGELOG and guides updated; AOT support stated.

## Tests

1. View models without a UI: dispatcher, icons and library boundary (the workbench references no Avalonia).
2. Shell: every screen opens at 80x24, 100x30 and 160x50, the too-small screen, sidebar modes, palette, help, themes and ASCII.
3. Focus: TUIKit's focus audit on every screen; letters typed in fields never trigger commands.
4. Screens: each action against a temporary data folder with none, one and many records.
5. Dialogs: confirm, input, choice and file pickers, including cancel.
6. End to end: train a tiny model from the Training screen, generate from it, fine-tune it, convert it.
7. Parity: `parity.json` lists each public command and editable setting of the shared view models and where the TUI offers it. The test compares it with the code by reflection.
8. Command line: options, exit codes, no terminal.
9. Text: missing and unused keys, pseudo-locale, no em-dashes.
10. Scripts: every folder has all three, options agree, shell syntax is valid, Windows files use CRLF.

## Scripts

`scripts/{linux,wsl,wsl2,macos}/{install-tool,reinstall-tool,remove-tool}.sh` and `scripts/windows/*.bat`. Each checks the platform, .NET and whether `prima` is running, then packs, installs and verifies. They pass `--framework` to pick a .NET version. The packages contain the native engine for the machine they were built on, so they are built locally and not shared.

## Steps

- [x] 1. Create `Prima.Workbench`, move the shared code, keep the desktop app and existing tests green
- [x] 2. `Prima.Tui`: host, theme, text catalog, shell, palette, help, splash, dialogs, command line
- [x] 3. Screens
- [x] 4. Tests, including parity and end to end
- [x] 5. Tool packaging and scripts; install, run, reinstall and remove on this Mac; Linux in a container
- [x] 6. Use it like a user in a real terminal and fix what turns up
- [x] 7. README, `TUI.md`, CHANGELOG, DEVELOPER_GUIDE
- [x] 8. Move this plan to `archive/`, commit, push
