# Display Profile Manager

## Display profiles, audio, automation, and customization

### 🖥️ Display Profiles

Manage complex multi-monitor desktop configurations from preset profiles. Configure per-monitor enable/disable state, primary display, resolution, refresh rate, rotation, DPI, HDR/WCG, and color profiles; extend or clone displays in any combination; and reliably restore configurations when displays change, wake from deep sleep, or an apply fails. Preview saved layouts directly in profile Details, capture and restore wallpaper, switch default playback and recording devices, and attach helper scripts to run after display configuration has finished.

### 🖱️ Variable refresh rate and mouse

Use one profile for a desk and another for a TV or remote session. Each can set AMD FreeSync or NVIDIA G-SYNC on supported displays, and the mouse settings you choose.

### 💻 CLI

Control the application through scripts and external tools, with commands that work against the running application or independently when it is not running.

**🎮 DPM Shortcut Builder** — included standalone Python tool for creating game/app launch shortcuts that switch display profiles before launch and restore a selected profile on exit, with guided launcher integration for Steam, Epic Games, GOG Galaxy, Heroic, and Playnite.

### 🎨 UI

Customize the application with shared control styles and packaged Light, Dark, and Black themes, or import compatible declarative `.xaml` themes. Supported theme accents integrate with Windows accent colors; executable or dynamic external WPF XAML is not supported.

**🛠️ DPM Theme Builder** — included standalone Python tool for generating compatible `.xaml` themes from the [tinted-theming/schemes](https://github.com/tinted-theming/schemes) database.

### ⚙️ Automation & integration

Create, edit, and switch display profiles through the application, Quick Switch, the system tray, global hotkeys, the desktop context menu, and optional Start Menu shortcuts. Profile files remain in the managed Profiles folder; the main-window "Import" button is no longer available. Theme, icon, and script imports remain supported. The CLI supports external automation, while update checking is enabled by default with an explicit opt-out and notifies about newer releases without downloading or installing them.

---

## 2.4.0 — Variable refresh rate, mouse settings, and audio matching

### 🖥️ Displays

- **AMD FreeSync** — choose On, Off, or Skip for each supported display in the x64 and x86 editions. The AMD driver must support FreeSync. If two displays cannot be told apart, the app skips them and shows a warning.
- **NVIDIA G-SYNC** — choose Off, fullscreen only, or fullscreen and windowed. The mode affects all displays. Identical monitor models share one Allow or Disallow choice. The global control adapts [@datbird’s work](https://github.com/exytral/DisplayProfileManager/pull/21) and the global and model controls draw on [Frost’s GsyncStatusTrayToggle](https://github.com/Fr0stX76/GsyncStatusTrayToggle).
- **Windows 10** — fixes displays not being detected, adapted from [@Tison6’s fix](https://github.com/Tison6/DisplayProfileManager/commit/1d15b3df75b56638c782b7c92b82832bad30e855).
- **Switching displays** — a screen can briefly go black when the driver changes modes. Check the warning summary if a setting could not be restored.
- **Unplugged displays** — switching to a profile with an unplugged display enabled now stops before anything changes and names the display. A monitor that is only asleep is still waited for.
- **Failed display changes** — if the displays cannot be switched, the rest of the profile is no longer applied. The **Abort the profile application if display configuration fails** setting is removed because this is now always the case.
- **Failed switches** — if a switch fails, the status line shows what failed and, when rollback is on, what was restored, including for switches from the command line, tray, a hotkey, or Quick Switch.

### 🖱️ Mouse and shortcuts

- **Per-profile mouse settings** — adapted from [@datbird’s contribution](https://github.com/exytral/DisplayProfileManager/pull/20). Use **Load** to read current Windows settings, then check the ones to apply. Changes stay in effect until another profile or a Windows setting changes them.
- **Lock keys** — opt in under **Settings → Global Hotkeys** to use Caps Lock, Num Lock, or Scroll Lock for a profile or Quick Switch. A shortcut may also toggle its lock state. Turning the option off preserves the shortcuts and stops registering them.
- **Command line** — a profile given together with `--theme` or `--refresh` is now applied when the app is not running. `--theme` now also accepts imported themes when the app is not running.
- **Manual update checks** — use **Check now** under **About** even when startup checks are off.

### 🔊 Audio

- **Audio devices with a new ID** — a profile looks for its saved playback or recording device again after a USB port change or driver reinstall, and uses it when exactly one connected device fits. Adapted from [@datbird’s change](https://github.com/datbird/DisplayProfileManager/commit/24005919bb22f10dff1070aca2ec79d7c1d1bde4). A device that is not connected is skipped and named in the notification instead of reported as a failure. If Windows cannot read every device, Display Profile Manager only looks for the saved ID and reports an audio failure when it is missing.

### Upgrading

Saved profiles upgrade automatically the first time this version runs. Earlier versions cannot open the upgraded files.

---

## 2.3.3 — Display topology correction

- **Topology readback reverted** — Reverted an over-eager post-setter topology readback since no native false-success case had been demonstrated and it could occasionally turn a successful Windows topology change into a reported failure.

---

## 2.3.2 — Display topology compatibility

- Adapted from [PR #17](https://github.com/exytral/DisplayProfileManager/pull/17) by @jason-murray — capability-based topology submission for requested paths without virtual-mode support, integrated with the existing topology pipeline.
- **Display switching across mixed path capabilities** — Topology apply now chooses Windows' representation from the requested active display paths before applying a change. Fully virtual-mode-capable requests keep the virtual-aware topology path; requests containing a path that does not advertise virtual-mode support use the plain CCD representation for the complete requested topology instead of failing with Error 87.
- **Simpler bounded recovery** — Error 31 retries the same prepared topology with Windows best-mode selection, while successful applies and recoveries are verified against fresh active-topology readback. Error 87 remains a terminal invalid-parameter failure after the correct representation has been selected.
- **Update checks enabled by default** — new or missing settings enable update notifications by default. An existing explicit opt-out remains disabled, and update checks still do not download or install updates.

---

## 2.3.1 — Display topology recovery

- **More reliable topology recovery** — adapted fixes from @Stormers16 in [PR #14](https://github.com/exytral/DisplayProfileManager/pull/14) improve topology recovery when Windows rejects a display change with error 31. The application retries with a validated complete display configuration, verifies the resulting active monitors, and adds safeguards for cloned and extended layouts while ambiguous configurations still fail conservatively.

---

## 2.3.0 — Quick Switch, profile shortcuts, and layout previews

### ✨ Profiles and interface

- **Quick Switch** — open a compact profile overlay with a configurable hotkey. Its placement follows the monitor under the mouse by default, with Primary and Window focus alternatives.
- **Start Menu shortcuts** — optionally create and maintain shortcuts for individual profiles.
- **Saved-layout previews** — inspect a profile's stored monitor arrangement without applying it.
- **Profile access** — the main-window "Import" button has been removed. Profile files remain accessible through the Profiles folder, and existing profiles can still be edited in "Create" and "Edit".

### 📦 Installation

- **Existing-installation detection** — The x64, x86, and ARM64 Setup packages identify an installed Current User or All Users copy so you can see the existing scope and make an explicit installation choice. Elevation is requested only when necessary for All Users installation.

### 🎨 Themes and Builders

- **Safer custom themes** — imported themes must use compatible declarative XAML rather than arbitrary executable WPF resources.
- **Builder corrections** — DPM Shortcut Builder handles failed overwrites and unusual paths more safely. DPM Theme Builder requires six-digit RGB palette colors and checks saved-file content before requesting automatic application.

### 🛡️ Reliability

- **Profile and display corrections** — edits made after "Break Clone" now save properly. Wallpaper recovery better preserves per-monitor images, and unsupported blank-monitor restoration fails safely. Legacy HDR/WCG detection is improved within pre-24H2 Windows limitations.
- **Settings and integration** — saved settings, global-hotkey cleanup, and the Explorer context menu now handle failures and process ownership more consistently.

---

## 2.2.2 — Wallpaper restoration and multi-adapter correctness

### 🖼️ Wallpaper

- **Reliable wallpaper mode switching** — Solid Color, Picture, Slideshow, and Desktop Spotlight now establish their own Windows wallpaper mode instead of inheriting unrelated state from the previous profile. Picture keeps per-monitor assignments and background color; Slideshow restores background color, fitment, source, timing, and shuffle/order.
- **Desktop Spotlight restoration** — Spotlight restores Windows provider mode with Fill presentation over the active monitor set. If Windows is slow to repaint, the application can reuse an already verified Windows Spotlight provider image while Windows remains responsible for future content and freshness.

### 🖥️ Display and color

- **Multi-adapter display addressing** — display source and target IDs stay paired with the live Windows adapter during operations, while profiles keep only durable display identity/address hints. Ambiguous current mappings fail safely instead of selecting an endpoint by stale adapter or enumeration order.
- **Live HDR/WCG capability** — profiles keep the requested HDR/WCG state but no longer persist capability flags that can become stale. Capability is read from the live target when editing or applying a profile.
- **Windows 11 24H2 Advanced Color correctness** — profiles restore one effective Advanced Color destination: SDR, WCG, or HDR. HDR transitions no longer issue an irrelevant second WCG mutation, and unsupported requested HDR remains a non-blocking color-stage failure rather than a display-layout rollback.
- **Preferred native resolution** — stored native display dimensions now use Windows' preferred/best target mode instead of the currently active signal timing.

### 🛡️ Reliability

- **Ordered profile switching** — profile applies from the window, tray, hotkeys, CLI, startup, and IPC no longer overlap inside one running process, including rollback work.
- **Safer managed profiles** — malformed or conflicting profile identities in the managed Profiles folder are preserved and skipped rather than migrated or overwritten. Older recognized profile shapes still receive the required migration, while unsupported future schemas remain untouched.
- **Current-profile marker warnings** — if the profile itself applies but saving its current-profile ID to `Settings.json` fails, the apply remains successful, a warning is surfaced, and the previous persisted settings value is restored in memory.
- **Shorter update settling window** — optional update checking now advertises newer releases after three days instead of seven, while continuing to leave update installation entirely under user control.



### 💻 CLI and integration

- **Normal/development command isolation** — normal and `--dev` instances use separate IPC endpoints, with bare `--exit` retaining normal-first, development-fallback behavior.
- **Slash-prefixed CLI options** — slash-form flags are accepted without being mistaken for values belonging to the preceding option.
- **Desktop context menu parsing** — the Explorer extension uses strict bounded native JSON parsing, including escaped/Unicode profile names and independent rejection of malformed profile files.
- **Shell state consistency** — enabling the desktop context menu rolls back a new registration if settings cannot be saved; disabling it keeps successful external teardown authoritative for installer safety.
- **Multi-script import** — multiple helper scripts can be selected and imported at once; successful imports remain available when another selected file fails, and failures are summarized together.
- **Keyboard shortcut editor** — new profiles now present an unassigned shortcut as inactive, and clearing an assigned shortcut immediately refreshes its editor state.

### 🎨 Themes

- **Custom button foregrounds** — custom themes retain ownership of their declared button foreground instead of being shadowed by packaged-theme accent contrast behavior.


---
## 2.2.1 — Stability and correctness

### 🛡️ Reliability

- **Safer profile saves and editing** — profile changes are committed only after persistence succeeds, canceling or failing an edit no longer leaks partial working state, and default-profile references no longer advance ahead of the saved profile.
- **Safer profile loading and imports** — a broken set of saved profiles no longer looks like an empty first-run folder, and imported profile IDs are normalized before they are used for storage.
- **Safer settings reloads** — failed settings reloads cannot authorize saving fallback defaults, and legacy lowercase settings-file migration no longer mistakes the modern file for the old one on Windows.
- **Single-instance command safety** — additional command-line invocations wait for the authoritative application instance to become ready rather than falling back to a second local apply while the first process is still starting. Graceful `--exit` now takes precedence over other combined CLI actions and can shut down a running development instance even though development mode bypasses the normal single-instance mutex.

### 🖥️ Display and color

- **Display-query retry** — display queries now recover from Windows topology changes that occur between buffer sizing and the actual query.
- **Mixed virtual-mode topology handling** — clone/extend preparation now honors the source-info union format used by each individual display path, including mixed virtual and non-virtual paths.
- **Apply-result reporting** — successful profile applies now report non-blocking Advanced Color, Color Profile, DPI, and Audio failures in status text and the normal apply notification instead of presenting those secondary stages as fully successful. Display/layout failures retain the existing failure and rollback behavior.
- **ICC HDR detection** — valid CICP tags are detected correctly even when they are followed by other ICC tags.

### ⚙️ Integration

- **Global hotkey reloads** — refreshing profiles reconciles the registered hotkeys before refreshed profile state is published.
- **Desktop context menu hardening** — Explorer command-ID bounds are respected, profile launches use stable profile IDs, failed launches are reported, and native menu bitmap resources are released correctly.
- **Script path validation** — stored script paths are checked against the application-managed Scripts folder again at execution time before launch.

### 📦 Packaging

- **Upgrade shutdown handling** — upgrades now wait for the installed application process to finish exiting before replacing files, preventing the redundant automatic/force-close prompt that could appear after a graceful shutdown request.
- **Standalone Builders** — DPM Shortcut Builder now includes the COM support required for `.lnk` creation, while both Builder downloads are versioned ZIPs containing the standalone executable, Python source, Builder license, and third-party notices.

---

## 2.2.0 — Wallpaper, desktop context menu, HDR, display recovery & more

### 🖼️ Wallpaper

- **Wallpaper capture and apply** — profiles can capture and restore Solid Color, per-monitor Pictures, Slideshow settings, and Windows Spotlight, with configurable settings.

### 🖱️ Desktop context menu

- **Desktop profile switcher** — apply profiles directly from the desktop's classic right-click menu through a new **Display Profiles** submenu.
- **Shell integration** — the context-menu extension is installed per user and can apply profiles without requiring the app to be already running.

### 🖥️ Display

- **EDID-based display matching** — profiles can follow the same physical monitor when it moves to another connector, using stored panel identity when available.
- **Dynamic refresh-rate support** — supported displays preserve virtual refresh-rate information during profile queries and application.
- **Display wake handling** — displays that are unavailable are kept out of the stabilization wait, while displays that are temporarily missing from the active path during wake-up remain eligible for later polling.
- **HDR and ACM detection** — adapted fixes from @vivittel, HDR and Auto Color Management state are read from Windows directly, improving detection on systems where the previous detection could conflate the two states.
- **Display recovery** — certain Windows display-configuration failures can now recover through the supplied display configuration instead of failing unconditionally.

### 🛡️ Reliability

- **Configurable rollback** — when enabled, a failed display application can stop the pipeline and restore either the previous profile or the desktop state captured before the apply.
- **Clone-aware recovery** — pre-apply display state preserves cloned topology so rollback can reconstruct mirror configurations.
- **Safer saved state** — profile and settings saves are hardened against transient or interrupted file-system operations.

### 🎨 Themes and UI

- **Neutral Dark theme** — the packaged Dark theme now uses neutral Windows-style values while retaining Windows accent integration.
- **Theme accent behavior** — packaged themes use the Windows accent color while custom themes retain their configured accents.
- **Overlay scrollbars** — shared overlay scrollbars reduce the layout space consumed by scrolling controls.
- **Per-script enable state** — each script row now has its own enable checkbox, allowing individual scripts to be skipped without removing them from the profile.

### ⚙️ Settings and updates

- **Optional update checking** — update checks are disabled by default. When enabled, the application checks GitHub immediately and at startup. Newer releases are shown in the status bar, About section, and Windows notifications after the seven-day age threshold.

### 🧰 Project modernization

- **.NET 10** — the application and test projects move from .NET Framework 4.8 to the SDK-style .NET 10 Windows target.
- **Updated build and testing** — the build, packaging, and test infrastructure are updated from MSTest 3.6.3 to 4.3.3.

### 🔧 General refinement

- **General refinement** — various code cleanup, bug fixes, reliability improvements, refactors, UI refinements, and optimizations.

---

## 2.1.2 — DPM Shortcut Builder fix

### 🎮 DPM Shortcut Builder

- **Apply completion** — generated shortcuts now wait for a headless profile apply to finish before continuing, preventing launches or restore actions from starting before the display change has completed.

---

## 2.1.1 — Profile editor, CLI, virtual monitor fixes

### 🖥️ Display

- **Profile editor save** — resolution, refresh rate, rotation, DPI, HDR, ACM, and color-profile changes made in the editor are now saved correctly.
- **Disconnected monitor handling** — deep-sleep monitors are no longer incorrectly treated as physically disconnected during profile application.
- **IDD virtual monitor crash** — software virtual monitors no longer cause an unhandled exception during profile switches.

### 💻 CLI

- **`--headless` exit code** — `--headless` now returns exit code `1` on apply failure or profile not found instead of always returning `0`, allowing external tools to determine whether the application succeeded.

### 🎮 DPM Shortcut Builder

- **Shortcut creation** — create game and app shortcuts that automatically switch to a chosen display profile before launch and restore the previous or chosen profile on exit.
- **Pre-start applications** — queue scripts or executables to run after the profile switch but before the target launches, with optional kill-on-exit and a configurable delay up to 10 seconds.
- **Launcher integration** — built-in guides for Steam, Epic Games, GOG Galaxy, Heroic, Playnite, and generic desktop shortcuts.
- **Save and export** — generated shortcuts are stored under `%AppData%\DisplayProfileManager\Shortcuts\`, while the `.lnk` can be exported elsewhere.

---

## 2.1.0 — Color profiles, ACM, Clone fixes, Polish

### 🎨 Color profiles

- **Per-display color profiles** — assign a ICC/ICM color profile per monitor. HDR-capable profiles are shown when HDR is active, while all installed profiles are shown otherwise. `Not Applied` leaves Windows' existing assignment untouched.

### 🖥️ Display

- **ACM support** — Auto Color Management can be configured per display when supported and is forced on while HDR is active. Dedicated Windows 11 24H2+ support is used where available.
- **Clone group fixes** — any display can be explicitly selected as the clone source, attached displays inherit the source configuration including rotation, primary ownership transfers correctly, and "Break Clone" restores the attached display's saved pre-clone state.
- **Clone group details** — clone groups are rendered correctly in the Details panel.
- **Rotation "Not Applied"** — rotation can be left unchanged when applying a profile.
- **Native resolution markers** — the stored native-resolution value and peak refresh rate are marked with `★` (star).

### 🛡️ Reliability

- **Auto-start detection** — Task Scheduler auto-start is no longer reported as enabled when registration was denied elevation.
- **IPC pipe reliability** — the named pipe no longer fills logs with `ERROR_PIPE_BUSY` between connections.

### 🖼️ Profile icons

- **Icon state fixes** — profile icons collapse correctly when files are deleted and are reflected in the tray and other profile surfaces outside an explicit apply.

### 🔧 Other changes

- **General cleanup** — various dead-code cleanup, refactors, UI refinements, and optimizations.

---

## 2.0.5 — CLI headless fallback fix

### 💻 CLI

- **`--headless` without a profile argument** — now correctly reapplies the saved profile. Previously, running `-h` with no argument and no existing instance could launch the full UI instead of applying the current profile and exiting.

---

## 2.0.4 — Custom icons and UI fixes

### 🖼️ Profile icons

- **Profile icon picker** — import `.ico` files, choose from saved icons in a scrollable grid, or clear the assignment without deleting the file.
- **Profile icon display** — custom icons appear in the profile list, Details panel, and system tray.

### 📦 Dependencies

- **Dependency updates** — NLog updated to 6.1.3 and Newtonsoft.Json updated to 13.0.4.

### 🔧 General refinement

- **General refinement** — various code cleanup and UI refinements.

---

## 2.0.3 — Audio rewrite and fixes

### 🔊 Audio

- **Audio API rewrite** — AudioSwitcher is replaced with a direct Windows audio API implementation.
- **Background audio loading** — the profile editor loads the audio device list asynchronously so device discovery does not block the initial profile editor window launch.

---

## 2.0.2 — Schema migration, script types, disconnected display handling

### 📜 Scripts

- **Script support** — `.vbs`, `.js`, and `.ahk` scripts are now supported.
- **`.lnk` import** — `.lnk` files already in the scripts sandbox are no longer duplicated during import.

### 🖥️ Display

- **Disconnected display handling** — disconnected displays are detected before apply and skipped instead of waiting through full timeout.
- **Clone restoration** — broken clone members restore to their native panel resolution instead of the highest available resolution.
- **Monitor names** — display names now use the friendly monitor name instead of the raw WMI string.

### 🗂️ Profiles

- **Profile schema migration** — profiles now carry a schema version and are migrated automatically when the format changes.

### 🛡️ Reliability

- **Reliability fixes** — adapted fixes from @xtrilla reduce idle audio resource usage and make profile/settings saves and application exit safer against interrupted writes.

---

## 2.0.1 — Script file bug fixes

### 📜 Scripts

- **Script file picker** — `.py` and `.exe` files are now included in the script import filter.
- **`.exe` script imports** — `.exe` files are now converted to `.lnk` shortcuts correctly during import.
- **Script filenames with spaces** — filenames containing spaces are no longer split incorrectly during import or save.

---

## 2.0.0 — Display Engine Rewrite, CLI, Scripts, Custom Themes, and More

#### 🎉 A complete overhaul of the display engine, a full CLI rewrite, script execution, custom themes, and more; based on the original project by @zac15987, @jarandal, @jonathanasdf, @rvahilario, and other contributors.

### 🖥️ Display engine rewrite

Display configuration is now handled through a more reliable, atomic application pipeline.

- **Topology and layout separated** — enable/disable and clone grouping are applied separately from position, resolution, refresh rate, and rotation changes.
- **Mirror display support** — profiles support pure mirror, pure extended, and mixed configurations.
- **HDR fixed** — HDR enable/disable now uses the live display identity expected by Windows, correcting past target-ID failures.
- **Reliable display wake** — the application polls live display state instead of relying on a fixed delay when monitors are waking from deep sleep.
- **Redundancy checks** — topology, layout, HDR, and DPI changes are skipped when the live state already matches the profile.

### 📜 Scripts

- **Script execution** — profiles can run PowerShell, batch, Python, and executable-based scripts with custom arguments.
- **Per-profile enable/disable** — scripts remain stored when the script section is disabled.

### 💻 CLI

- **Command-line profile and theme control** — apply profiles, switch themes, and refresh state whether or not the application is already running.
- **Prefix-matched flags** — common command flags accept unambiguous shortened forms.
- **Named-pipe forwarding** — commands are sent to the existing application instance when one is running; otherwise supported commands fall back to local execution.

### 🎨 Custom themes

- **Rebuilt theme engine** — shared control styles live in a common base resource dictionary while individual themes provide their colors and brushes.
- **User themes** — custom `.xaml` files can be added to the themes folder and loaded without restarting the application.
- **Black theme** — new built-in dark theme.

**🛠️ DPM Theme Builder** — included standalone Python tool for generating compatible `.xaml` themes from the [tinted-theming](https://github.com/tinted-theming) database.

### ✨ UI

- **Inline Apply button** — apply profiles directly from their cards without selecting them first.
- **Double-click behavior** — double-click an unselected profile to apply it; double-click the selected profile to open the editor.

### 🔧 Other changes

- **General refinement** — various code cleanup, bug fixes, reliability improvements, refactors, UI refinements, and optimizations.

For a full technical breakdown, see [CHANGELOG.md](CHANGELOG.md).

---

# Current Release Assets

### 📥 Downloads

| File                                                   | Description              |
| ------------------------------------------------------ | ------------------------ |
| `DisplayProfileManager-{{VERSION}}-arm64-Portable.zip` | Portable — arm64         |
| `DisplayProfileManager-{{VERSION}}-arm64-Setup.exe`    | Installer — arm64        |
| `DisplayProfileManager-{{VERSION}}-x64-Portable.zip`   | Portable — 64-bit        |
| `DisplayProfileManager-{{VERSION}}-x64-Setup.exe`      | Installer — x64          |
| `DisplayProfileManager-{{VERSION}}-x86-Portable.zip`   | Portable — x86           |
| `DisplayProfileManager-{{VERSION}}-x86-Setup.exe`      | Installer — x86          |
| `DPMShortcutBuilder-{{VERSION}}.zip`                   | Shortcut Builder package |
| `DPMThemeBuilder-{{VERSION}}.zip`                      | Theme Builder package    |

### Requirements

- **Windows:** A [Windows client release supported by .NET 10](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions). Windows 10 support is limited to LTSC/Enterprise releases.
- **Runtime:** [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
- **HDR:** Windows 10 version 1709 or later provides the legacy Advanced Color API path
- **ACM:** Windows 11 22H2 or later on supported displays
- **Dedicated HDR/ACM APIs:** Windows 11 24H2 or later

> The HDR and color-management versions above show when those Windows features became available; they do not mean Display Profile Manager supports every Windows release back to those versions. The application still requires a Windows version supported by .NET 10.
