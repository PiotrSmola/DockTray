<p align="center"><img src="docs/assets/logo.png" alt="DockTray logo" width="112"></p>

# DockTray

Start and stop Docker containers and whole Compose projects from the system tray, without opening Docker
Desktop. A small native app for Windows 11, with ports for macOS and Linux. English and Polish.

https://docktray.pages.dev/

**[Download](https://github.com/PiotrSmola/DockTray/releases)** · [Which file do I need?](#install) · [Screenshots](#screenshots)

> Version 0.1.0, not yet tried on a physical Windows 11 PC or a Mac: see [What has been tested](#what-has-been-tested).

<p align="center">
  <img src="docs/screenshots/en_list_dark.png" width="340" alt="Container list in dark mode: a pinned container, three Compose projects and a container that exited with an error">
  <img src="docs/screenshots/en_list_light.png" width="340" alt="The same list in light mode">
</p>

## Features

- **One switch per container** – and one for the whole Compose project, which starts in `depends_on` order.
  A half-filled switch means that only some of its containers are running.
- **Docker engine control** – start and stop Docker from the tray. Click a container while the engine is off
  and it waits in a queue until Docker responds.
- **Clear errors** – when a container won't start, the app says why, for example that port 5432 is already in use.
- **Row menu** – restart, open in the browser, show logs in a terminal, copy the ID or name, open the project
  folder, pin or hide.
- **Search** across containers, images and projects.
- **Status at a glance** – the tray icon shows whether Docker is running, starting, off or has a problem. You get
  a notification when a container exits unexpectedly.
- **Keyboard** – arrows, Space, Enter, Esc and `Ctrl+F`. On Windows, `Win+Shift+D` opens the window from
  anywhere and can be changed in settings.
- **Free up RAM** (Windows) – stop Docker and shut down WSL to get its memory back.
- **Look and feel** – light and dark mode follow the system; English and Polish.

## Install

Installers are attached to each [release](https://github.com/PiotrSmola/DockTray/releases).

| System | File |
|---|---|
| Windows 11, x64 | `DockTray-win-Setup.exe` |
| Windows 11, ARM64 | `DockTray-win-arm64-Setup.exe` |
| macOS 12 or newer, Apple Silicon | `DockTray-osx-Setup.pkg` |
| Linux, x64 | `DockTray.AppImage` |

The installers are not signed, so the system will warn you the first time:

- **Windows** – in the SmartScreen window choose **More info**, then **Run anyway**. The app installs for your
  account only and needs no administrator rights.
- **macOS** – open **System Settings → Privacy & Security** and choose **Open Anyway**.
- **Linux** – run `chmod +x DockTray.AppImage` first. GNOME needs the AppIndicator extension to show the icon.

DockTray checks for a new version 30 seconds after it starts and then once a day. An update is installed when you
click **Restart** or the next time the app starts.

## Resource use

Measured on the Windows x64 release build, on a GitHub Actions machine without a graphics card:

| | Target | Result |
|---|---|---|
| CPU time and Docker requests when idle | 0 | 0 |
| Memory in the background, window never opened | 40 MB | 15 MB |
| Memory in the background, 5 minutes after closing the window | 40 MB | 50 MB (missed) |
| Memory with the window open, 30 containers | 80 MB | 53 MB |
| Opening the window, median | 100 ms | 21 ms |
| Opening it for the first time or after a 5-minute break | 300 ms | 246 ms and 128 ms |
| Size on disk | – | 70 MB |

The [full report (PL)](docs/raport-zasobow.md) covers the method, load and leak tests, Linux results and limits.

## Architecture highlights

- **Shared core, two front ends** – `Core` talks to Docker and keeps the state, `Presentation` holds the
  view models and texts. WinUI 3 draws the Windows app, Avalonia the macOS and Linux one.
- **Events instead of polling** – the app talks to the Docker API directly over a named pipe or Unix socket and
  listens to its event stream. It only checks on a timer while Docker is off or starting.
- **Native AOT** – no .NET runtime to install. Trimming and AOT warnings fail the build.
- **Memory given back** – five minutes after you close the window it is destroyed and its memory is released; the
  container state stays.
- **No Docker CLI for containers** – starting, stopping and restarting go through the API. External commands are used
  only for the engine, WSL and the log terminal.

## Tech stack

| Area | Technologies |
|---|---|
| Language | C#, .NET 10, Native AOT |
| Windows | WinUI 3 (Windows App SDK 2.7), CsWin32 |
| macOS and Linux | Avalonia 12 |
| View models | CommunityToolkit.Mvvm |
| Installers and updates | Velopack, GitHub Releases |
| Quality | xUnit v3, UI tests on a real Windows desktop, GitHub Actions |

## What has been tested

- **Logic** – 128 tests against a stand-in for the Docker API, one of them with a real Docker engine on Linux.
- **Windows app** – 7 scenarios with a real mouse and keyboard on Windows Server 2025, plus a full install, update
  and uninstall.
- **Linux app** – clicked through on a virtual screen, including an update of the AppImage.
- **Not yet on real hardware** – Windows 11 with Docker Desktop, several monitors and screen scaling, Narrator, the
  ARM64 build and the Mac app, which has been built but never run. The [checklist (PL)](docs/manual-test.md) lists what is left.

## Prerequisites

- .NET SDK 10 (exact version in `global.json`)
- On Windows, the C++ build tools from Visual Studio

## Quick start

```bash
git clone https://github.com/PiotrSmola/DockTray.git
cd DockTray
```

Windows:

```bash
dotnet publish src/DockTray.App -c Release -r win-x64 -p:Platform=x64 -o publish/win-x64
```

macOS and Linux:

```bash
dotnet run --project src/DockTray.Desktop
```

## Development commands

```bash
# tests that need no Docker
dotnet test --project tests/DockTray.Core.Tests -- --filter-not-trait "Category=Docker"

# installer (PowerShell 7), written to Releases/
dotnet tool install -g vpk --version 1.2.161
pwsh packaging/pack.ps1 -Rid win-x64 -Version 0.1.0
```

| Folder | Contents |
|---|---|
| `src/DockTray.Core` | Docker API client, container state, engine control, settings |
| `src/DockTray.Presentation` | view models, texts and updates shared by all systems |
| `src/DockTray.App` | Windows app |
| `src/DockTray.Desktop` | macOS and Linux app |
| `tests` | logic tests, Windows UI tests and the Docker stand-in |
| `site` | product page, plain HTML |

These environment variables help with testing:

| Variable | Use |
|---|---|
| `DOCKER_HOST` | another local engine (`npipe://` or `unix://`) |
| `DOCKTRAY_DATA_DIR` | another settings folder |
| `DOCKTRAY_LOG=debug` | detailed log |
| `DOCKTRAY_UPDATE_SOURCE` | a folder with update packages instead of GitHub |

## Releases

Pushing a tag `vX.Y.Z` builds all installers, publishes them on GitHub Releases and updates `site/version.json`.
Running the Release workflow (`release.yml`) by hand builds the installers without publishing them.

CI runs on pull requests that change more than documentation or the product page. The page in
`site` needs no build; the [publishing guide (PL)](docs/publikacja-strony.md) explains how to put it on Cloudflare Pages.

## Privacy

- No account, analytics or crash reporting. The only network requests are update checks on GitHub, which you can
  turn off in settings.
- Settings and logs stay on your computer, and uninstalling keeps them: `%LOCALAPPDATA%\DockTray.Data` (Windows),
  `~/Library/Application Support/DockTray.Data` (macOS), `~/.local/share/DockTray.Data` (Linux).

## Limits

- Local engine only. Remote hosts, `docker context`, Windows containers and Kubernetes are not supported.
- DockTray does not create containers or manage images, volumes and networks.
- On macOS and Linux the window opens in the corner of the screen next to the panel, and there is no global shortcut.
- Docker does not report ports of most stopped containers, so the port label usually disappears after a stop.

## Screenshots

These come from the Linux build, running against sample containers.

| Stopping a project | Port already in use | Row menu |
|---|---|---|
| <img src="docs/screenshots/en_stopping.png" width="260" alt="Three containers of the shop project are stopping"> | <img src="docs/screenshots/en_error.png" width="260" alt="A message says that port 5432 is already used by another process"> | <img src="docs/screenshots/en_menu.png" width="260" alt="Menu with pin, hide, restart, browser, logs and copy commands"> |

| Settings | Search | Docker is off |
|---|---|---|
| <img src="docs/screenshots/en_settings.png" width="260" alt="Settings: start at login, language, stop timeout, notifications and updates"> | <img src="docs/screenshots/en_search.png" width="260" alt="Searching for redis shows one container and its project"> | <img src="docs/screenshots/en_engine_off.png" width="260" alt="The app waits for Docker to start"> |

The Windows build, in Polish:

| Containers | Start Docker | Queued start |
|---|---|---|
| <img src="docs/screenshots/pl_windows_list.png" width="260" alt="Container list on Windows"> | <img src="docs/screenshots/pl_windows_engine_off.png" width="260" alt="Docker is off, with a button to start it"> | <img src="docs/screenshots/pl_windows_queue.png" width="260" alt="The shop project is queued while Docker starts"> |

## License

Copyright (C) 2026 Piotr Smoła. DockTray is available under the [GNU General Public License v3.0](LICENSE) with this exception:

> Additional permission under GNU GPL version 3 section 7
>
> If you modify this Program, or any covered work, by linking or combining it with the Microsoft Windows App SDK or
> the Microsoft Windows SDK (or modified versions of those libraries), containing parts covered by the terms of their
> Microsoft license terms, the licensors of this Program grant you additional permission to convey the resulting work.

The Windows build uses these libraries, and their license does not allow them to be covered by the GPL.

[Plan (PL)](docs/PLAN.md) · [Differences from the plan (PL)](docs/roznice-wzgledem-planu.md) · [Mockups](docs/design) · [Resource report (PL)](docs/raport-zasobow.md)
