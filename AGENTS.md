# Project guide

This file provides project guidance for human contributors and AI assistants working in this codebase.

## Project Overview

Display Profile Manager is a Windows desktop application for managing display profiles (resolution, maximum and variable refresh rate, rotation, DPI, HDR, color profile, wallpaper, audio devices, mouse settings, and scripts), with control through the main window, an overlay, the system tray, the desktop context menu, global hotkeys, and the command line. Built with C# (.NET 10) and WPF.

This is a fork by [exytral](https://github.com/exytral) based on [zac15987/DisplayProfileManager](https://github.com/zac15987/DisplayProfileManager).

## Maintaining This Guide

- **No hard wrapping** — keep each paragraph on one line. Fixed-column wrapping adds visual noise for human readers and causes unrelated lines to reflow when a paragraph is edited, making diffs harder to review.
- **Current and durable only** — keep this root guide limited to stable project-wide guidance and routing. Describe current behavior or structure only when it materially helps navigation; source remains authoritative for implementation details, while historical changes belong in `CHANGELOG.md`.
- **Avoid duplicated policy** — when a dedicated authority exists, link to it instead of restating its rules here.

## Build and Run Commands

```bash
# Build
cmd.exe //c "msbuild DisplayProfileManager.sln /p:Configuration=Debug"
cmd.exe //c "msbuild DisplayProfileManager.sln /p:Configuration=Release"

# Clean and Rebuild
cmd.exe //c "msbuild DisplayProfileManager.sln /t:Rebuild /p:Configuration=Debug"

# Run
cmd.exe //c "start DisplayProfileManager\bin\Debug\DisplayProfileManager.exe"

# Build for Specific Platforms (x86, x64, ARM64 supported)
cmd.exe //c "msbuild DisplayProfileManager.sln /p:Configuration=Release /p:Platform=x64"

# Dev Script (auto-discovers Visual Studio and, when -Platform is omitted, the current OS architecture)
powershell -File dev-build.ps1 [-Configuration Debug|Release] [-Platform x86|x64|ARM64]
powershell -File dev-style.ps1 [-Check]
```

## Development Guidelines

### Source Style

Source-code structure, comments, logging, tests, XAML, and supporting-format conventions are maintained in `styles/SOURCE.md`. Read that authority before changing source or source-adjacent comments.

### Changelog Relationship

`CHANGELOG.md` is the technical historical record for developers and contributors. It may contain implementation details, historical reasoning, API names, error codes, and lifecycle information that do not belong in this current-state guide or in user-facing release notes.

Detailed changelog-writing rules are maintained in `styles/CHANGELOG.md`.

### Pull Requests

Before drafting or editing a pull request description, read `styles/PULL-REQUESTS.md` and start from the matching file in `styles/examples/`. Do not work from memory or from older pull requests.

### Release Documentation Preflight

Before drafting, editing, or handing off release prose, read `styles/GENERAL.md`, `styles/CHANGELOG.md`, and `styles/RELEASE-NOTES.md`. Treat the changelog and release notes as separate outputs for different audiences, and check the actual diff against all three authorities before handoff. Confirm terminology, user-facing versus technical detail, test/validation placement, release version/date, and historical test counts rather than relying on memory or a prior release's shape.

## Engineering documentation routing

Read docs/engineering/ARCHITECTURE.md for current application architecture and subsystem ownership. Read docs/engineering/DISPLAY-CONFIGURATION.md before changing display topology, configuration, identity, clone behavior, or recovery. Read docs/engineering/VARIABLE-REFRESH-RATE.md before changing FreeSync, G-SYNC, or refresh rate recovery.

## Architecture Quick Map

- `DisplayProfileManager/App.xaml.cs` is the manual composition root; the application does not use a DI container or process-global profile/settings/script manager singletons.
- `DisplayProfileManager/Application/` owns cross-capability command, single-instance, editor, settings, and shell use-case coordination.
- `DisplayProfileManager/Profiles/`, `Displays/`, `Vrr/`, `Wallpapers/`, `Audio/`, `Pointer/`, `Scripts/`, `Settings/`, and `Hotkeys/` own their capability models, policies, services, persistence, and native boundaries as appropriate.
- `DisplayProfileManager/Integration/` owns auto-start, update, IPC, shell registration, and window activation.
- `DisplayProfileManager/Common/` contains only genuinely cross-cutting utilities.
- `DisplayProfileManager/UI/` owns WPF windows, controls, view models, presentation helpers, themes, tray behavior, icons, and UI-specific interop.
- `DisplayProfileManager.ShellExt/` is the native Explorer COM extension; `DisplayProfileManager.ShellExt.Tests/` is its separate native test executable.
- `DisplayProfileManager.AmdVrr/` is the native x64 and x86 FreeSync module. Its build downloads a pinned copy of the AMD ADLX SDK and checks its SHA-256.
- `DisplayProfileManager.Tests/` contains managed MSTest coverage.
- `DPMBuilder/` is a separate Python tooling boundary.
- `tools/check-dependencies.py` compares pinned dependencies with their latest stable releases.
- Capability-local folders are deliberate; avoid generic top-level `Models/`, `Services/`, `Repositories/`, `Interfaces/`, `Platform/`, and `Infrastructure/` buckets.
- The technical C# root namespace is `DisplayProfileManager`; capability-aligned namespaces follow the current source structure.

## Compatibility and Release Guardrails

Preserve compatibility identities unless the active task explicitly authorizes changing them: `DisplayProfileManager` and `DisplayProfileManager.Tests` assembly/root namespaces, `DisplayProfileManager.App` XAML identity, `InternalsVisibleTo("DisplayProfileManager.Tests")`, executable/DLL/product names, AppData locations and persisted schemas, mutex/show-event/pipe names, CLI flags/exit codes, registry/task/shell/COM identities, ShellExt identity, installer AppIds/architecture naming, theme resource identities, and update/release semantics.

Managed output layout is load-bearing: explicit project output paths keep binaries under `bin\<Platform>\<Configuration>\`, and ShellExt, installer, packaging, and release automation depend on that arrangement. Do not redesign it casually.

## Interface changes

Follow [the GUI guide](styles/GUI.md) for new controls and [source style](styles/SOURCE.md) for implementation. Test device behavior with fakes. Run the checks in `.github/workflows/pr-validation.yml` before opening a pull request.
