# Display Profile Manager

[![Windows 10/11](https://img.shields.io/badge/Windows-10%2F11-blue.svg)](https://www.microsoft.com/windows)
[![.NET](https://img.shields.io/badge/.NET-10-purple.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT + Commons Clause](https://img.shields.io/badge/License-MIT%20%2B%20Commons%20Clause-green.svg)](LICENSE)

A lightweight Windows desktop application for managing display profiles — save the desktop layout, monitor settings, current wallpaper, audio devices, mouse settings, and helper scripts. Then, switch between presets on demand!

![Main Window](./docs/img/main-window.webp)

---

## ✨ Features

### 🖥️ Display Profiles

- 🗂️ **Custom display profiles** — save, edit, and switch desktop presets
- 📺 **Full per-monitor control** — configure enable/disable state, primary display, resolution, maximum and variable refresh rate, rotation, DPI, HDR/WCG, and color profile
- 🪞 **Flexible monitor layouts** — extend or clone displays in any combination
- 🛡️ **Apply failure recovery** — stop on display-configuration failure and safely roll back to the previous profile or a desktop snapshot
- 🗺️ **Saved layout preview** — view a read-only projection of each profile's stored display coordinates
- 🖼️ **Custom profile icons** — assign a `.ico` icon to profiles, displayed in profile lists and menus

### 🖼️ Wallpaper

- 📷 **Wallpaper capture and apply** — save and restore Solid Color, per-monitor Pictures, Slideshow settings, and Windows Spotlight
- 🎛️ **Picture options** — adjust background color and wallpaper fitment
- ⚙️ **Slideshow options** — customize the background color, source folder, fitment, interval, and shuffle/order
- 🔎 **Windows Spotlight** — capture and restore Spotlight wallpaper state

### 🔊 Audio

- 🔊 **Audio device switching** — switch default playback and recording devices

### 🖱️ Mouse

Save pointer speed, scrolling, double-click speed, pointer precision, primary button, and mouse trails with a profile.

### 🎨 Themes

- 🌗 **Built-in themes** — pick Light, Dark, and Black themes that follow the Windows accent color
- 🖌️ **Custom themes** — import Display Profile Manager-compatible declarative `.xaml` theme files with their own colors and accents

**🛠️ DPM Theme Builder** — included standalone Python tool for generating compatible `.xaml` themes from the [tinted-theming](https://github.com/tinted-theming/schemes) database

### ⚙️ Automation & Integration

- ⚡ **Quick Switch** — open a keyboard-invoked profile overlay on the mouse monitor by default, with Primary and Window focus alternatives
- ⌨️ **Global hotkeys** — assign a keyboard shortcut to any profile for quick switching
- 📜 **Script execution** — run `.exe`, `.lnk`, `.ps1`, `.bat`/`.cmd`, `.vbs`/`.js`, `.py`, or `.ahk` scripts, with configurable launch arguments
- 📎 **Managed Start Menu shortcuts** — optionally keep profile shortcuts synchronized in the Start Menu using stable profile identity
- 📌 **System tray** — open the profile list from the taskbar to switch profiles
- 🖱️ **Desktop context menu** — apply profiles directly from the desktop classic right-click menu
- 💻 **CLI support** — automate profile switching and application control with scripts or external tools
- 🔔 **Update checking** — check GitHub for newer releases; enabled by default with an explicit opt-out, with no direct downloads or installation

**🎮 DPM Shortcut Builder** — included standalone Python tool for creating game/app launch shortcuts that switch display profiles before launch and restore a selected profile on exit, with guided launcher integration for Steam, Epic Games, GOG Galaxy, Heroic, and Playnite

---

## 🔗 Check Out

- **[WindowAnchor](https://github.com/marvintrvl/WindowAnchor)** `MIT` — save and restore Windows workspaces with application, window, file, and browser-session restoration
- **[Icons Saver](https://github.com/KilluaZoldyck0099/Icons-Saver)** `MIT` — save and restore Windows desktop icon layouts with display-aware positioning and a scriptable CLI
- **[Microsoft PowerToys](https://github.com/microsoft/PowerToys)** `MIT` — customize and streamline Windows with utilities such as [Workspaces](https://learn.microsoft.com/en-us/windows/powertoys/workspaces) and [Power Display](https://learn.microsoft.com/en-us/windows/powertoys/power-display)
- **[tinted-theming/schemes](https://github.com/tinted-theming/schemes)** `MIT` — base color schemes used by DPM Theme Builder

---

## 🚀 Installation

- **Installer** — use the latest installer from the [Releases](../../releases) page
- **Portable** — extract the portable archive from the [Releases](../../releases) page

### Requirements

- **Windows:** A [Windows client release supported by .NET 10](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions). Windows 10 support is limited to LTSC/Enterprise releases.
- **Runtime:** [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
- **HDR:** Windows 10 version 1709 or later provides the legacy Advanced Color API path
- **ACM/WCG:** Windows 11 22H2 or later provides Auto Color Management on eligible SDR displays
- **Dedicated HDR/WCG APIs:** Windows 11 24H2 or later
- **Variable refresh rate:** a FreeSync display with an AMD GPU and the x64 or x86 edition, or a G-SYNC or G-SYNC Compatible display with an NVIDIA GPU

> The HDR and color-management versions above show when those Windows features became available; they do not mean Display Profile Manager supports every Windows release back to those versions. The application still requires a Windows version supported by .NET 10.

---

## 📖 Documentation

- **[Creating and Managing Profiles](./docs/wiki/profiles.md)** — profiles, displays, wallpaper, audio, mouse settings, scripts, and hotkeys
- **[Synthetic Desk and TV profile examples](./docs/demo/README.md)** - [Desk Setup](./docs/demo/profiles/00000000-0000-4000-8000-000000000001.dpm) and [TV Setup](./docs/demo/profiles/00000000-0000-4000-8000-000000000002.dpm) sample files; see Open Folder/Profiles copying precautions (no general profile import button)
- **[Scripts](./docs/wiki/scripts.md)** — supported types, execution, arguments, configuration, and examples
- **[Settings](./docs/wiki/settings.md)** — application settings, startup, integrations, notifications, and hotkeys
- **[Themes & DPM Theme Builder](./docs/wiki/themes.md)** — built-in themes, custom themes, and theme generation
- **[CLI & DPM Shortcut Builder](./docs/wiki/cli.md)** — command-line flags, usage examples, and shortcut creation
- **[Reporting Issues](./docs/wiki/bug_report.md)** — what to include when filing a bug report

---

## 📝 License

Display Profile Manager uses MIT + Commons Clause — see [LICENSE](LICENSE) for details. The Builder tools use the same terms with Builder-specific attribution in [DPMBuilder/LICENSE](DPMBuilder/LICENSE). Application third-party licenses: [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md). Builder third-party licenses: [DPMBuilder/THIRD-PARTY-LICENSES.md](DPMBuilder/THIRD-PARTY-LICENSES.md).

## 🙏 Acknowledgments

- **[Newtonsoft.Json](https://www.newtonsoft.com/json)** (MIT) — JSON serialization
- **[NLog](https://nlog-project.org/)** (BSD-3-Clause) — logging
- **[System.Management](https://www.nuget.org/packages/System.Management/)** (MIT) — Windows system-management APIs
- **[AMD ADLX SDK](https://github.com/GPUOpen-LibrariesAndSDKs/ADLX)** (MIT) — FreeSync support in the compiled x64 and x86 module
- **[NVIDIA NVAPI](https://github.com/NVIDIA/nvapi)** (MIT) — NVIDIA driver API structure layouts and function IDs
- **[GsyncStatusTrayToggle](https://github.com/Fr0stX76/GsyncStatusTrayToggle)** by Frost (MIT) — G-SYNC setting IDs and the save and modeset sequence, adapted in `Vrr/Nvidia/`

### 🤝 Contributors

**This Project**

- **[@vivittel](https://github.com/vivittel)** ([PR #1](https://github.com/vivittel/DisplayProfileManager/pull/1)) — Windows 11 24H2 HDR/WCG detection and dedicated Advanced Color API foundation
- **[@jason-murray](https://github.com/jason-murray)** ([PR #17](https://github.com/exytral/DisplayProfileManager/pull/17)) — Improved display topology compatibility through virtual-mode capability-aware submission
- **[@datbird](https://github.com/datbird)** ([PR #20](https://github.com/exytral/DisplayProfileManager/pull/20), [PR #21](https://github.com/exytral/DisplayProfileManager/pull/21)) — Initial per-profile mouse settings, NVIDIA G-SYNC support, and audio device matching improvements

**Original Project**

- **[@zac15987](https://github.com/zac15987)** ([Original Project](https://github.com/zac15987/DisplayProfileManager/releases)) — Display profiles, themes, system tray, auto-start, global hotkeys
- **[@jarandal](https://github.com/jarandal)** ([PR #8](https://github.com/zac15987/DisplayProfileManager/pull/8)) — Initial HDR support, screen rotation
- **[@jonathanasdf](https://github.com/jonathanasdf)** ([PR #14](https://github.com/zac15987/DisplayProfileManager/pull/14)) — Initial clone display support
- **[@rvahilario](https://github.com/rvahilario)** ([PR #23](https://github.com/zac15987/DisplayProfileManager/pull/23)) — Partial clone fixes, test infrastructure

**Community**

- **[@Catriks](https://github.com/Catriks)** ([#1](https://github.com/zac15987/DisplayProfileManager/issues/1)) — Requested audio device switching
- **[@anodynos](https://github.com/anodynos)** ([#2](https://github.com/zac15987/DisplayProfileManager/issues/2)) — Requested global hotkeys for profile switching
- **[@xtrilla](https://github.com/xtrilla)** ([#4](https://github.com/zac15987/DisplayProfileManager/issues/4)) — Requested monitor enable/disable configuration
- **[@ffgtthr](https://github.com/ffgtthr)** ([#2](https://github.com/zac15987/DisplayProfileManager/issues/2)) — Requested custom profile icons
- **[@Stormers16](https://github.com/Stormers16)** ([PR #14](https://github.com/exytral/DisplayProfileManager/pull/14)) — Investigated and reported display-topology submission failures on paths without virtual-mode support
- **[@Tison6](https://github.com/Tison6)** ([commit](https://github.com/Tison6/DisplayProfileManager/commit/1d15b3df75b56638c782b7c92b82832bad30e855)) — Investigated and fixed missing displays on Windows 10

---

## 🛠️ Development

See [CONTRIBUTING.md](./CONTRIBUTING.md) for contribution workflow and validation expectations. [AGENTS.md](./AGENTS.md) provides project structure, build guidance, and links to the detailed source and documentation rules.

### Prerequisites

- Visual Studio 2026 version 18.0 or later
- .NET 10 SDK
- Desktop development with C++ workload for the shell extension

### Building

```bash
git clone https://github.com/exytral/DisplayProfileManager.git
cd DisplayProfileManager
powershell -File dev-build.ps1
```
