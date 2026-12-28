# Changelog

All notable changes to this project are documented here.
Technical entries are intended for developers and contributors.
For user-facing release notes, see the [GitHub Releases](https://github.com/exytral/DisplayProfileManager/releases) page.

---

<a id="2.4.1"></a>
## [2.4.1] - 2026-12-28

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.4.1)_

### fix — tray icon

- **Missing icon** — the tray icon could fail to appear for a copy of the application in another folder, a problem since the icon received a fixed GUID in [2.2.0](#2.2.0). Windows ties the GUID of an unsigned application to one file path and can refuse `NIM_ADD` from any other, which left the application running without a tray icon. `TrayIcon` now identifies the icon by its window and `uID`, and Windows keeps the icon's settings by file path. An icon that was pinned to the taskbar has to be pinned again once. A refused icon now logs its Win32 error.

### fix — settings and profile editor

- **Choices behind a switch that is off** — in **Settings**, the startup, rollback, and Quick Switch choices are dimmed with `UiOpacity.Inactive` and stay editable while their switch is off. Startup, rollback, and monitor choices were locked before, and Quick Switch choices were not dimmed.
- **Administrator approval for Quick Launch** — while **Start with Windows** is off, choosing **Quick Launch** or the system tray option only saves the choice. The approval question comes when startup is turned on, or when either choice changes while it is on. `SettingsCoordinator.SetStartInSystemTrayAsync` no longer fails while startup is off.
- **Enable hotkey without a key** — the check box in the profile editor is now disabled until a key is assigned. It ignored the mouse before but could still be checked from the keyboard.
- **Enable scripts** — the check box in the profile editor stays editable when a profile has scripts but none are turned on, matching the other section switches.
- **Segmented buttons without gaps** — the selected segment now fills the control up to its border and the segments beside it (`SegmentedButtonStyle`, `SegmentStyle`). It left a gap on every side since [2.4.0](#2.4.0). A divider only shows between two segments that are not selected, and the focus outline appears only during keyboard navigation, not after a click. The highlight now starts slowly, because it covered up to a third of the way before the first frame was drawn.

### test — regression coverage

- **Managed suite — 2,069 → 2,077 tests** — covers how each choice behind a switch is dimmed, and startup choices saved without calling Windows while startup is off.

### misc — source style

- **Changelog style check** — `tools/Style` now checks `CHANGELOG.md` against `styles/CHANGELOG.md`. It fixes the layout, release links, and starting test counts, and reports version headings, sections, entries, and version links that break the rules. Before, only the general Markdown and text rules applied there.

---

<a id="2.4.0"></a>
## [2.4.0] - 2026-12-27

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.4.0)_

- Adapting [PR #20](https://github.com/exytral/DisplayProfileManager/pull/20) and [PR #21](https://github.com/exytral/DisplayProfileManager/pull/21) by [@datbird](https://github.com/datbird) — per-profile mouse settings and global NVIDIA G-SYNC.
- Adapting a [commit](https://github.com/datbird/DisplayProfileManager/commit/24005919bb22f10dff1070aca2ec79d7c1d1bde4) by [@datbird](https://github.com/datbird) — audio device matching.
- Adapting a [commit](https://github.com/Tison6/DisplayProfileManager/commit/1d15b3df75b56638c782b7c92b82832bad30e855) by [@Tison6](https://github.com/Tison6) — display detection on Windows 10.

### feat — per-profile variable refresh rate

- **AMD FreeSync per display** — profiles store **Skip**, **Off**, or **On** independently per display using an optional `isFreeSyncEnabled` Boolean. When available, the native module is called through its own versioned interface. Only unique connected EDID identities with readable state are changed, after topology and NVIDIA settings. Each confirmed change is logged. Failed writes report the same non-blocking **Variable Refresh Rate** warning as G-SYNC. Both vendors share bounded display-return and refresh-rate recovery.
- **NVIDIA G-SYNC (global mode)** — profiles gain an optional `vrrSettings` section (`enabled`, `mode` = `Off` / `OnFullscreenOnly` / `On`, serialized as strings) for **Off**, **Fullscreen**, and **Fullscreen + Windowed**; `enabled` = `false` is **Skip**. It is applied through NVAPI DRS (`nvapi64.dll`/`nvapi.dll` from the driver, never shipped). Writes the five NVIDIA Control Panel G-SYNC settings in three saves, verifies readback, waits for monitor return on on/off modesets, applies the display configuration once more with `SDC_NO_OPTIMIZATION` when an NVIDIA display uses HDMI (an HDMI 2.1 link can keep a lower rate until the next mode set), and attempts to restore lowered refresh rates only when fresh topology evidence and the recovery deadline permit. Unavailable on non-NVIDIA GPUs; missing driver DLLs report unavailable without throwing. Logic adapted from [GsyncStatusTrayToggle](https://github.com/Fr0stX76/GsyncStatusTrayToggle) by [@Fr0stX76](https://github.com/Fr0stX76) (MIT).
- **NVIDIA G-SYNC per display model** — each `DisplaySetting` gains an optional `vrrModelAllow` (`DontChange` / `Allow` / `Disallow`) mapping to **Skip**, **Allow**, and **Disallow**, ported from [GsyncStatusTrayToggle](https://github.com/Fr0stX76/GsyncStatusTrayToggle) 1.2.0 (`3ac601c9`, MIT). Applies after display topology and the global G-SYNC switch, only for connected VRR-capable NVIDIA displays and only while G-SYNC is on, using a hidden NVIDIA DRS profile per EDID model (`0xMMMM:0xPPPP`, `CPL_HIDDEN_PROFILE_ID` `0x106D5CFF`, `VRR_MODE_ID` `0x1194F158`) and `NvAPI_DISP_SetAdaptiveSyncData`. Identical EDID models share one choice; conflicting choices in one profile skip that model with a warning; DRS writes occur only on difference through the same `RecoveryWriteGate` persistence check as the global switch; refused or failed writes emit a non-blocking warning without stopping the rest of the profile. Captures live per-model state when readable and **Skip** otherwise; unavailable on non-NVIDIA PCs without failing apply. `ProfileEditWindow` adds a per-display **G-SYNC** checkbox, and **Details** in `MainWindow` shows non-default per-model settings.
- **Apply ordering and no-admin safety** — After topology succeeds, global G-SYNC, model permissions, and per-display FreeSync run before layout. Display addresses are resolved again even after a driver error. No elevation or manifest change is required; refused writes or backend exceptions set `ProfileApplyResult.VrrSuccess = false` and surface as a non-blocking **Variable Refresh Rate** warning without stopping profile apply.
- **Displays section UI** — Global G-SYNC is a **Global G-SYNC** segmented button beside **Identify** in the **Displays** header of `ProfileEditWindow`, and each display has **FreeSync** and **G-SYNC** checkboxes beside **Enable**, **Primary**, **HDR**, and **WCG** (**ACM** before Windows 11 24H2). A check means on, an empty box means off, and a dash leaves the setting unchanged. Long display names shorten before the checkboxes. Explanations are tooltips. Controls stay hidden when the hardware does not support them, unless the profile has a saved choice. **Details** in `MainWindow` shows global G-SYNC under **Displays** and each display's saved FreeSync and G-SYNC choices on its card, including every display in a clone group.
- **Schema compatibility** — Absent or invalid `vrrSettings` values recover to **Skip**.

### feat — per-profile mouse settings

- **Per-profile Windows mouse settings** — profiles gain an optional `mouseSettings` section with independent `Apply*` flags for pointer speed (1-20), vertical wheel lines and horizontal wheel characters (1-100), double-click speed (200-900 ms, `GetDoubleClickTime` / `SPI_SETDOUBLECLICKTIME`), pointer precision, primary-button swap, and mouse trails (0 for off, 2-16, `SPI_GETMOUSETRAILS` / `SPI_SETMOUSETRAILS`; 1 is normalized to 0). Values are applied per-user without elevation through `SystemParametersInfo` with `SPIF_UPDATEINIFILE` after the audio stage. Only checked values that differ from current Windows values or cannot be read are written (`MouseChangePlan`), followed by off-path per-action `WM_SETTINGCHANGE` broadcasts (`SendMessageTimeout`, `SMTO_ABORTIFHUNG`). Failed or throwing mouse writes are non-blocking, set `ProfileApplyResult.MouseSuccess = false`, and surface in the apply warning summary.
- **Pointer namespace** — the capability lives in `DisplayProfileManager.Pointer` because a `DisplayProfileManager.Mouse` namespace hides WPF's `System.Windows.Input.Mouse` inside the application namespace.
- **Profile editor and details** — `ProfileEditWindow` adds a **Mouse** section between **Audio** and **Scripts** with per-setting checkboxes, sliders for pointer speed, wheel scrolling, and double-click speed (`PrimarySliderStyle`), each paired with a value box you can type in (`ValueBoxBorderStyle`; out-of-range entries are clamped when committed), segmented buttons for **Pointer Precision**, **Primary Button**, and **Mouse Trails**, and **Load** from current Windows values; the **Details** panel lists configured mouse settings.
- **Schema compatibility** — `mouseSettings` is optional and absent, null, or malformed values recover to disabled defaults.

### feat — audio device matching

- **Device re-matching** — when a saved endpoint ID is no longer active (new USB port, hub change, driver reinstall), `AudioDeviceMatcher` looks for one connected device with the same name, ignoring the number Windows adds to repeated devices (`2- `). The number in front of a monitor (`3 - `) is ignored only when the container ID shows it is the same unit. The port-independent hardware ID (`PKEY_AudioEndpoint` parent instance path without its last segment, e.g. `USB\VID_1001&PID_1002&MI_00`) identifies the model, and the container ID (`PKEY_Device_ContainerId`) identifies the unit. A device with the same name but different hardware is not used. Ambiguous matches are never guessed. The profile editor selects the matched device when it opens, and the **Details** panel uses the same match.
- **Device ID capture** — `audioSettings` gains optional `playbackHardwareId`, `captureHardwareId`, `playbackContainerId`, and `captureContainerId`, filled when the profile is saved in the editor. A successful switch also fills them in every profile that has no hardware ID and whose saved endpoint ID is connected, but a switch never stores a device it found by name. Saved details are kept while the device is unplugged or cannot be read. An invalid ID is ignored without losing the rest of `audioSettings`. Profiles with neither ID match by name.
- **Calmer results** — a device that is already the default for every Windows role is skipped. A saved device with no match is reported as `<name> not connected, skipped` instead of an Audio failure; if Windows cannot list or read every device, only the saved ID is used and anything else is a failure. `ApplyAudioSettings` returns `AudioApplyOutcome`.

### feat — profile storage

- **Profile schema 7** — version 6 profiles are migrated without changing their saved values. The new variable refresh rate and mouse choices start as **Skip** or unchecked, which leaves Windows and driver settings unchanged.

### feat — lock-key hotkeys

- **Opt-in lock-key hotkeys (`allowLockKeysAsHotkeys`)** — adds an off-by-default **Allow lock keys as hotkeys** setting in **Settings → Global Hotkeys** covering Caps Lock, Num Lock, and Scroll Lock. When enabled, lock keys can be bound as the main key (with or without modifiers) in profile hotkeys and Quick Switch, registered globally, and formatted as readable names (`Caps Lock`, `Num Lock`, `Scroll Lock`); real modifiers remain rejected.
- **Preserved bindings when disabled** — turning **Allow lock keys as hotkeys** off skips registration for existing lock-key bindings without deleting them and marks them as unavailable in **Settings**, **Details**, profile cards, the tray menu, and the profile editor until re-enabled. Using a lock key as a shortcut may also change its normal lock state.

### fix — display topology application

- **Unplugged displays are refused before anything changes** — when a display that is enabled in the profile sits on a port Windows reports empty (no monitor available, no EDID, and no monitor device, which is also when Windows Settings stops listing it), the whole switch stops before anything changes, with "Not connected: <display>. Nothing was changed." A monitor in deep sleep keeps its EDID and device and still gets the existing wait for it to wake; if Windows cannot read the port, the display is not treated as unplugged. Previously the empty port was kept as a location fallback, so the switch changed displays, failed, and had to roll back. Extends the presence-aware display handling from [2.2.0](#2.2.0).
- **A failed display stage always stops the switch** — the **Abort the profile application if display configuration fails** setting (`abortOnApplyFailure`) is removed. A topology or layout failure now always stops the switch, so no later stage runs, as the default already did. A saved `false` is ignored. This includes the previous profile's apply during a rollback: a rollback whose displays fail is reported as failed instead of running that profile's later stages and scripts. Rollback after a failed switch stays configurable and no longer depends on the removed setting.
- **Failed switches show in the window from every source** — a failed switch now sets the status line wherever it was started. It reads, for example, "Failed to switch to 'Profile A' via CLI — display layout failed — rolled back to 'Profile B'". The rollback itself is no longer announced as a separate successful apply. When the display stage stops the switch, the error lists that the rest of the profile was skipped instead of per-setting results that were never attempted.

### fix — hotkey recording

- **Clear pressed but not clicked** — while a shortcut is being recorded, pressing **Clear** and releasing the mouse elsewhere, or right-clicking it, left the recorder waiting for a save that never came, and global hotkeys stayed off until the window closed. `HotkeyEditorControl.AttachClearButton` now cancels the recording when a left press does not become a click, and a right-click no longer affects it. A shortcut recorded while another Quick Switch change is being saved is rejected instead of waiting in the same way.

### fix — command line and startup

- **Profile skipped with `--theme` or `--refresh`** — with no running instance, `--theme` with `--headless` saved the theme and exited without applying the profile, and `--refresh` or a bare `--theme` dropped a profile given with either flag. The profile is now applied (`CliOptions.WantsProfile`, `OnlyActsOnRunningInstance`).
- **Imported themes ignored by `--theme`** — with no running instance, `--theme` accepted only the built-in themes, because imported ones were not loaded yet. It now also checks the themes folder (`ThemeService.CanSaveTheme`).
- **Theme shown as System in Settings** — a theme set with `--theme` in different letter case, such as `--theme dark`, was applied, but **Settings** showed **System** as the selected theme. The name is now matched regardless of case (`SettingsWindow.SelectSavedTheme`).
- **Opening the window during a command-line switch** — when the application is started with `--profile` and launched again before that switch finishes, the second launch's request to show the window now waits until startup has loaded the theme (`MainWindowShowGate`). Previously the window failed to open at that point and only an error was logged.

### fix — display detection

- **Displays missing on Windows 10** — active display detection now leaves `QDC_VIRTUAL_REFRESH_RATE_AWARE` out of its query on Windows 10 and always includes it on Windows 11 (`WithVirtualRefreshRate`). Previously the flag was used whenever a buffer size check accepted it. Windows 10 could accept that check and then reject the query itself with Error 87, leaving no displays.

### fix — profile editor

- **Clone menu keyboard support** — the list of displays to clone can be opened, navigated, chosen, and dismissed from the keyboard. Focus returns to the matching display afterward.
- **Display order after cloning** — **Clone** and **Break Clone** keep the original display order, including after saving and reopening the profile. Cloned displays still appear together while cloned. The order could previously change after **Load**, after saving a clone, or when two displays shared a device name.
- **Audio device lists** — rows in the **Output** and **Input** lists use the same hover and selection colors as the other lists.
- **Profile editor status** — the status text starts empty and changes only after an action, instead of showing a message left over from filling in the fields.

### feat — shared controls

- **Segmented buttons** — **Global G-SYNC**, **Pointer Precision**, **Primary Button**, and **Mouse Trails** in the profile editor use one-click segmented buttons. The highlight slides to the new choice unless Windows animations are off (`SegmentSlideBehavior`).
- **Check box fade** — check marks fade in and out under the same Windows setting (`SelectionMotion`). The shared style uses existing theme colors, so imported themes need no changes.
- **Shared control height** — buttons, dropdowns, single-line text boxes, sliders, and segmented buttons in every window take one height from `ControlHeight` in `Base.xaml`, which also holds the button styles the windows used to repeat. Dropdowns and text boxes are slightly shorter than before.

### feat — Check now

- **About "Check now" action** — adds a **Check now** button (`CheckForUpdatesNowButton`) and inline status text (`UpdateCheckStatusTextBlock`) to **Settings → About**, coordinated through `AboutUpdateCheckCoordinator`. Clicking **Check now** invokes `App.CheckForUpdatesAndNotifyAsync(notify: false, force: true, bypassStartupOptOut: true)` and `IUpdateChecker.CheckAsync(bypassStartupOptOut: true)` so users can check for updates even when **Check for updates on startup** is disabled, without updating the automatic-check cache or showing a tray balloon. The button disables with `UiOpacity.Inactive` and guards against re-entrancy while the request is in flight, then reports up-to-date status, a clickable release link for newer versions, or a non-throwing error message on failure. During the three-day cooldown it names the newer release, counts the days left, recommends waiting, and still links to the release; the startup check stays silent until the cooldown ends.
- **Startup update-check label** — renames `CheckForUpdatesCheckBox` in **Settings → Startup → App Startup** from **Check for new versions on startup** to **Check for updates on startup**.

### build — release packages

- **FreeSync module** — build the x64 and x86 `AmdVrr.dll` from `DisplayProfileManager.AmdVrr/` with a pinned, SHA-256-checked copy of the MIT-licensed AMD ADLX SDK. Verify its machine type. Exclude it from ARM64 packages.
- **Build dependencies** — use Python 3.15.3 for release tools and check Builder dependency versions against the requirements file.
- **Dependency updates** — System.Management moves from 10.0.14 to 10.0.16 and MSTest from 4.5.2 to 4.5.3. Builder release pins move to PyInstaller Community Hooks 2026.11 and packaging 26.4. The build workflows use the current major versions of their GitHub Actions.
- **Dependency update warnings** — `tools/check-dependencies.py` compares pinned packages, GitHub Actions, and Python with their latest stable releases, and the AMD ADLX SDK with its newest upstream commit. Pull request builds show available updates as warnings without failing.
- **Package content check** — `validate-package-content.py` now finds build machine paths for every Windows user name; it missed some starting with `r`, `n`, `x`, or `0`. It also rejects leftover build files such as `.pdb` and `.log`.

### test — regression coverage

- **Managed suite — 1,193 → 2,069 tests** — covers FreeSync and G-SYNC recovery, address changes after driver writes, mouse settings, audio device matching, unplugged displays, failed display stages, rollback, schema migration, lock-key registration, and on-demand updates.

### misc — source style and contribution guidance

- **Source style tool** — `tools/Style` applies the mechanical rules in `styles/SOURCE.md` to every file: line width, wrapping, `=>` bodies, braces, early escapes, blank lines, comments above single members, test attributes, XAML attribute alignment, American spelling, serial commas, the application's full name, and the files listed in the solution. `dev-style.ps1` makes the automatic fixes, and the **Check source layout** step in pull request builds fails on any finding, naming the file, line, and rule. `.editorconfig` now reports redundant qualifiers and casts (IDE0001, IDE0002, IDE0004).
- **Source formatting** — the tool was run over all existing source, much of it written in the 2.3 rewrite, so many files change only in layout, comments, or log wording.
- **Pull request style** — `styles/PULL-REQUESTS.md` sets one structure for contributions and releases, with filled examples in `styles/examples/`. The pull request template uses the same sections.
- **Security policy** — `SECURITY.md` says which version gets fixes and how to report a vulnerability privately.

---

<a id="2.3.3"></a>
## [2.3.3] - 2026-10-31

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.3.3)_

### fix — display topology application

- **Post-setter topology readback reverted** — reverted the mandatory fresh topology readback after successful first and Error-31 recovery setters. No native false-success case had been demonstrated, and the readback could turn a successful Windows topology change into a reported failure. Native setter errors remain failures except for the existing bounded Error-31 recovery; Error-87 remains terminal.

### test — regression coverage

- **Managed suite — 1,153 → 1,193 tests** — Release/x64 coverage preserves virtual/plain representation selection, route and clone preflight, no-op handling, terminal Error-87 behavior, bounded Error-31 recovery, and verifies that successful setters do not issue the removed post-success topology query.

---

<a id="2.3.2"></a>
## [2.3.2] - 2026-10-30

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.3.2)_

- Adapting [PR #17](https://github.com/exytral/DisplayProfileManager/pull/17) by [@jason-murray](https://github.com/jason-murray) — capability-based topology submission for requested paths without virtual-mode support; the release implementation integrates the representation choice into the existing topology pipeline.

### fix — display topology submission and recovery

- **Capability-selected topology representation** — topology apply now starts from a virtual-mode-aware all-paths snapshot and chooses the submission representation from the requested active paths before the first state-changing call. Requests whose active paths all advertise virtual-mode support retain the virtual-aware clone encoding. If any requested active path does not, the complete requested topology is rebuilt from one fresh plain all-paths snapshot and submitted without `SDC_VIRTUAL_MODE_AWARE`; virtual-capable members remain in the transaction, while inactive nonvirtual alternatives do not force the plain route.
- **Bounded recovery and verification** — `ERROR_INVALID_PARAMETER (87)` remains terminal after representation selection instead of selecting another route after failure. `ERROR_GEN_FAILURE (31)` retries the same prepared paths with `SDC_USE_SUPPLIED_DISPLAY_CONFIG` and Windows best-mode selection, preserving the selected representation without another recovery query or reconstructed mode array. ~~Successful first applies and recoveries both require fresh readback matching the requested active targets and clone relationships.~~ *The post-setter readback was reverted in [2.3.3](#2.3.3) because no native false-success case had been demonstrated and it could turn a successful Windows topology change into a reported failure.*
- **Unavailable target-mode handling** — topology preparation accepts Windows' valid `0xFFFFFFFF` unavailable target-mode index. The stricter 2.3.1 recovery validation rejected this valid path shape.

### fix — update checking defaults

- **Enabled by default for new settings** — new or missing `CheckForUpdates` state now defaults to enabled. An explicitly persisted `false` value remains disabled. Update checking continues to be notification-only, with the existing three-day settling window and no direct download or installation.

### test — regression discrimination

- **Topology regression and mutation coverage** — tests distinguish virtual-only, mixed/nonvirtual, inactive-alternate, route-drift, clone, Error-31, terminal Error-87, sentinel, and ~~post-apply readback behavior~~. Mutation checks verify that the suite rejects unconditional virtual-aware submission, failure-driven Error-87 route switching, requested-member loss, invalid sentinel handling, and ~~skipped post-apply verification~~. *The post-apply readback-specific coverage was removed in [2.3.3](#2.3.3) when the post-setter check was reverted as a regression; the pre-submission and native-error safeguards remain.*

---

<a id="2.3.1"></a>
## [2.3.1] - 2026-10-28

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.3.1)_

- Adapting [PR #14](https://github.com/exytral/DisplayProfileManager/pull/14) by [@Stormers16](https://github.com/Stormers16) — initial full-configuration topology recovery source work for Windows display-switching failures; the release implementation integrated guarded Error-31 recovery.

### fix — display topology recovery

- ~~**Topology recovery after Windows error 31** — previously, the fallback retried with no complete mode array after the topology-only apply failed. The corrected fallback re-queries full virtual-mode-aware path and mode arrays, validates adapter-qualified targets, source/target/desktop-image indexes and clone/extend relationships, and verifies the active topology after recovery. Unsupported error 87 remains fail-closed rather than triggering the broad retry.~~ *The guarded Error-31 recovery shipped, but the affected first-setter Error-87 path reported in PR #14 remained unresolved. Corrected in [2.3.2](#2.3.2) by selecting the topology representation before the first state-changing call.*

### test — recovery safeguards

- **Managed CCD regression coverage** — adds simulated native query/set tests for virtual packed mode unions, malformed or unavailable modes, duplicate targets, clone/extend mismatches, error-code gates and supplied recovery arguments. These tests do not establish physical-display validation.

### build — dependencies

- **Dependency updates** — NLog moves from 6.2.1 to 6.2.2, System.Management from 10.0.12 to 10.0.14, and MSTest from 4.5.1 to 4.5.2. Builder release pins move to PyInstaller 6.22.3, PyInstaller Community Hooks 2026.9, and setuptools 84.2.1; the setuptools update resolves the reported build-environment vulnerability.

---

<a id="2.3.0"></a>
## [2.3.0] - 2026-10-18

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.3.0)_

### feat — profile switching and interface

- **Quick Switch overlay** — adds a compact profile overlay with a configurable global hotkey. The overlay targets the monitor under the mouse by default, with Primary and Window focus alternatives; placement respects each monitor's work area and taskbar and falls back to Primary when the selected source cannot be resolved.
- **Start Menu profile shortcuts** — optionally creates and synchronizes per-profile shortcuts using stable profile identity.
- **Profile-file access** — removes the main-window "Import" button. Existing profiles remain accessible in the managed Profiles folder, while "Create" and "Edit" continue to work with profiles managed by the application; theme, icon, and script import controls remain available.
- **Read-only layout previews** — Profile Details and thumbnails now show stored monitor coordinates and dimensions without altering the saved layout (which may include spatial gaps).
- **Smooth scrolling** — common lists and panels use consistent scrolling while preserving nested-scroll behavior and reduced-motion support.

### fix — settings and automation

- **Default-profile badge refresh** — since [2.2.1](#2.2.1), saving a profile as the default updated the stored setting after the profile list had already refreshed, leaving the visible "Default" badge stale until another apply or refresh. The main window now updates the existing profile badges after the default setting is successfully saved, without disturbing the selected or active profile.
- **Settings and hotkey reliability** — previously, settings changes could be reported as failed even after they were saved if an observer threw an exception; committed changes now remain successful and later observers can still be notified. Hotkey registration, capture, and cleanup now maintain UI-thread ownership and report incomplete shutdown instead of silently treating it as successful.
- **Profile naming and settings migration** — previously, long or colliding names could cause repeated duplicate-name attempts, and failed migration could put legacy settings at risk. Case-insensitive naming now uses a bounded search without splitting surrogate pairs, while compatible legacy settings remain recoverable when promotion fails.
- **Task Scheduler and IPC safeguards** — previously, concurrent elevated task registration could interfere through shared temporary XML, and held-open or oversized pipe messages could delay command handling. Registration now uses invocation-specific temporary files, while pipe reads are bounded and the server recovers after rejected requests.

### fix — display and color

- **Break Clone editing and legacy HDR/WCG** — previously, after breaking a clone group, later display edits could be overwritten by the original restored settings. Those values are now used only for the initial rebuild, allowing subsequent changes to be saved. On pre-24H2 Windows, legacy HDR/WCG classification no longer guesses the active color mode from RGB/YCbCr encoding; it uses supported legacy signals as a best-effort distinction. Native failures remain observable rather than being treated as successful display changes.

### fix — wallpaper, audio, and scripts

- **Wallpaper recovery** — previously, failed or partial Picture transitions could restore the Windows wallpaper mode without restoring each monitor's previous image. Prior assignments are now captured before mutation and restoration failures are reported. Mixed Picture states with a blank monitor are rejected before mutation when no faithful per-monitor restore is available.
- **Core Audio interoperability** — previously, native device property values and return codes could be interpreted using incorrect managed interop declarations. The native data layout, successful HRESULT handling, returned-value validation, and ownership-aware cleanup are corrected.
- **Fire-and-forget script launching** — previously, redirected but unread child error output could interfere with script launching. The unused redirection is removed, and the launch wrapper is released without changing the existing start-and-return contract or waiting for child completion.

### fix — themes

- **Custom-theme loading and path boundaries** — previously, unrestricted WPF XAML loading allowed resource definitions outside the supported theme vocabulary. Imported themes now use a restricted declarative resource format, with unsupported markup, external sources, excessive structures, and invalid immediate-child file paths rejected. These are lexical and parser boundaries, not a claim of race-free filesystem isolation.
- **Theme and accent updates** — previously, background-origin accent or theme changes could reach WPF-bound state from the wrong thread. Rebuilding is now dispatched to the owning UI thread, supported accent shades stay distinct, and a previously valid custom theme is retained when revalidation fails.

### fix — Windows shell integration

- **Explorer profile commands and restart** — previously, noncanonical profile IDs and insufficient argument quoting could produce incorrect menu commands, while a shell refresh could affect an unrelated Explorer session or misreport its outcome. Profile IDs and command arguments are now validated, and restart eligibility is restricted to the current session, user, and elevation level with truthful failure reporting.

### fix — Builder tools

- **DPM Shortcut Builder saves** — previously, interrupted new saves or overwrites could leave incomplete shortcuts or damage existing output. Files are staged before publication, and failed overwrites preserve or restore the previous valid folder.
- **DPM Shortcut Builder path and Unicode handling** — previously, installed application paths containing spaces or wildcard characters and generated PowerShell/VBScript containing special Unicode characters could be misinterpreted. Literal paths, quoted values, UTF-8-with-BOM PowerShell output, and bounded Unicode VBScript expressions correct the generated source; execution in installed Windows Script Host remains a separate runtime check.
- **DPM Theme Builder palette validation** — previously, malformed palette values could generate invalid theme markup. Consumed Base16/Base24 colors now require six-digit ASCII RGB; three-digit shorthand is not supported, and metadata is escaped before writing XML comments.
- **DPM Theme Builder auto-apply** — previously, an external file change could be mistaken for content saved by the Builder. The watcher checks the saved file's content hash before requesting auto-apply and rejects mismatches; this is not an atomic identity guarantee through later consumption.

### refactor — architecture

- **Capability-owned application structure** — replaces central manager and shared-helper responsibilities with feature-owned `Profiles`, `Displays`, `Wallpapers`, `Audio`, `Scripts`, `Settings`, `Hotkeys`, and `Integration` areas. `Application` coordinates use cases, `App.xaml.cs` remains the composition root, and the managed test layout follows the same capability boundaries.
- **Separated state, platform, and presentation layers** — distinguishes profile capture, persistence, application, rollback, and migration; separates settings and script storage from their live services; and keeps native display/hotkey interfaces apart from WPF windows, display projections, themes, and icons. Existing persisted profile/settings identities and CLI/shell integration contracts are preserved through the restructuring.
- **Process-scoped engineering controls** — failure/recovery overrides move out of persisted user settings, and display-event diagnostics remain disabled by default; CCD polling continues to govern display readiness.

### build — installation and dependencies

- **Existing-installation-aware Setup** — earlier installation paths could leave separate Current User and All Users registrations without clearly identifying the existing scope. Setup now detects existing installation scope and offers an explicit choice of Current User or All Users, with elevation reserved for the latter when needed.
- **Protected installer staging** — elevated Setup previously staged a child executable where tested same-administrator lower-integrity replacement classes were possible. Protected staging and guarded child creation close the independently demonstrated modification/rename paths; they do not establish universal UAC, reparse, or alternate-administrator protection.
- **MSTest dependencies** — the managed test metapackage and its adapter, framework, and analyzers are aligned on version 4.5.1.

### test — regression coverage

- **Managed suite — 573 → 1,153 tests** — the Release/x64 MSTest suite covers Quick Switch targeting and fallback, per-profile Start Menu shortcut identity, saved-layout geometry, profile editing and migration, immediate default-profile badge updates after settings persistence, settings/hotkey recovery, clone and wallpaper restoration, theme-parser restrictions, and automation boundaries.
- **Native and packaging regressions** — separate ShellExt and Setup checks exercise bounded native parsing, installer architecture and debug-symbol metadata, and staged-execution safeguards. Builder tests cover atomic saves, generated path/Unicode handling, palette validation, and saved-file auto-apply checks; package guards reject unintended frozen dependencies and unsafe archive content.

---

<a id="2.2.2"></a>
## [2.2.2] - 2026-09-18

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.2.2)_

### fix — wallpaper and personalization

- **Destination-owned wallpaper transitions** — Solid Color, Picture, Slideshow, and Desktop Spotlight are established through one explicit destination-mode transition plan instead of inheriting state from the previous mode. Solid disables desktop-background rendering; Picture and Slideshow re-establish their Windows-owned content after prior ownership is neutralized.
- **Slideshow state ownership** — slideshow capture/apply retains desktop background color and position alongside source, interval, and shuffle, while Picture preserves distinct per-monitor wallpaper paths and background color.
- **Desktop Spotlight ownership** — provider/mode state remains authoritative. When Windows does not repaint promptly, the application may bridge repaint with an existing verified Client.CBS provider-owned image over the exact active monitor domain, then reasserts and verifies Desktop Spotlight ownership and Fill presentation. Windows remains responsible for content delivery and freshness.

### fix — display and color handling

- **Adapter-qualified CCD addressing** — live display target and source IDs remain paired with their current adapter LUID wherever Windows scopes them by adapter. Profiles retain `TargetId` plus manufacturer/product EDID identity but no adapter LUID, SourceId, or path index. Current-address resolution canonicalizes adapter-qualified endpoints, follows a unique EDID identity when available, otherwise permits only an unambiguous numeric `TargetId` as the generic port/location fallback, and fails closed when current evidence is ambiguous.
- **Live Advanced Color capability** — HDR/WCG capability is no longer profile state; both capability flags are reacquired from the live resolved target while `isHdrEnabled` / `isWcgEnabled` remain durable desired state. On pre-24H2 systems, HDR intent is authorized by live HDR capability and is not reinterpreted as ACM when the live target cannot support HDR.
- **Preferred-mode native resolution** — profile `nativeWidth` / `nativeHeight` come from Windows target preferred/best mode rather than current signal timing. Migration to schema 6 invalidates earlier values and immediately backfills safely resolved active or inactive-present targets; unresolved targets or preferred-mode query failures remain `0x0` for later self-heal.
- **Windows 11 24H2 Advanced Color modes** — build 26100+ capture/apply resolves to SDR, WCG, or HDR from the active Windows color mode. HDR is a complete destination; HDR-to-SDR/WCG transitions disable HDR before establishing the requested SDR-side WCG state. Native setter return codes remain the mutation authority and stage failures remain non-blocking to the overall display/layout success boundary.
- **Advanced Color INFO_2 ABI** — `DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2` matches the native trailing field order for `colorEncoding`, `bitsPerColorChannel`, and `activeColorMode`, with deterministic layout and native-buffer mapping coverage.

### fix — profile apply and persistence

- **Ordered profile-apply authority** — all in-process profile applies enter one strict FIFO authority, preventing callers from interleaving display, wallpaper, audio, script, persistence, or rollback work. Previous-profile rollback stays inside the failing request's authority window.
- **Managed profile identity** — files under the managed Profiles directory load in deterministic order and must carry a valid GUID matching the managed filename. Invalid, mismatched, ambiguous, or duplicate identities are preserved on disk and skipped before migration or save; external imports retain safe ID regeneration.
- **Current-profile marker persistence** — a successful profile apply remains successful if saving its current-profile ID to `Settings.json` fails. The failure is reported as a secondary warning and SettingsManager restores the previous persisted-settings value instead of retaining an unsaved marker in its model.
- **Profile schema 6 / WCG terminology** — schema 5 and older `isAcmEnabled` data is translated at the profile boundary into the effective HDR/WCG destination, positive legacy-shape markers can lower an incorrectly declared schema before ordered migration, and `schemaVersion` remains the sole profile-format generation marker.

### fix — CLI, shell, themes, and scripts

- **Normal/development IPC routing** — normal and `--dev` instances use distinct session-scoped pipe namespaces. Ordinary commands route only to normal authority, explicit development commands route only to development authority, and bare `--exit` uses normal-first then development fallback.
- **CLI option-token consistency** — slash-prefixed options are recognized as options when parsing following values, so sequences such as `/theme /profile Name` no longer consume `/profile` as the theme name.
- **Bounded ShellExt JSON parsing** — Explorer's native profile reader validates strict string escapes, Unicode surrogate pairs, UTF-8, root-member semantics, duplicate keys, recursive value skipping, and bounded per-file/aggregate/profile/recursion work without a managed runtime dependency.
- **Shell registration persistence** — `--shell` compensates a newly created registration when desired-state metadata cannot be persisted, while successful `--unshell` teardown remains authoritative even if settings persistence fails.
- **Custom-theme foreground ownership** — custom themes retain their declared button foreground, including user themes shadowing packaged names; packaged themes retain automatic accent-contrast behavior.
- **Multi-script profile import** — the profile editor imports multiple selected scripts while preserving per-file validation and partial success, then reports failures once for the batch.
- **Profile hotkey editor state** — unassigned hotkeys use the editor's null-safe assigned-key state, so new profiles present Enable as inactive and Clear as unavailable; assigning a key still enables it automatically, clearing it disables it, and save normalization cannot persist an enabled hotkey without a key.
- **About library version resolution** — About resolves referenced assemblies on demand so the shipped `System.Management` version is reported before another code path loads it, while unavailable versions no longer render a dangling `v` prefix.

### misc — update behavior

- **Release notification cooldown** — newer GitHub releases are advertised after a three-day release-age threshold instead of seven days, retaining a settling window while reducing how long update-enabled installations remain on an older release.

### build — dependencies

- **MSTest update** — the managed test metapackage moves from 4.3.3 to 4.4.0.

### test — regression coverage

- **Managed suite — 314 → 573 tests** — C#/MSTest coverage exercises profile apply ordering and persistence, managed profile identity/schema migration, adapter-qualified CCD/DPI authorization, live Advanced Color capability and destination semantics, wallpaper transition/rollback ownership, CLI/IPC/shell behavior, themes, script import, and supporting helpers.
- **Native ShellExt suite — 24 checks** — the standalone JsonReader regression executable covers bounded parsing, UTF-8/escape handling, root semantics, malformed-input rejection, and menu-facing profile extraction independently of the managed suite.

---

<a id="2.2.1"></a>
## [2.2.1] - 2026-09-11

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.2.1)_

### fix — profile persistence and editing

- **Transactional profile mutations** — add/update operations persist the candidate before publishing it to the in-memory profile list, failed editor saves no longer leak working changes into the live profile, and default-profile references are updated only after the corresponding profile save succeeds. This ordering introduced a stale main-window "Default" badge after saving a changed default; the badge refresh was corrected in [2.3.0](#2.3.0).
- **Profile-load failure boundary** — an empty Profiles directory can still create the initial Default profile, while a directory containing saved profiles that all fail to load now reports failure and preserves the previous authoritative in-memory profile list instead of silently replacing it.
- **Imported profile identity** — imported profile IDs are validated as GUIDs and normalized to canonical `D` form before they can participate in profile file paths; invalid or colliding IDs receive a fresh GUID.
- **Profile schema 5** — wallpaper, audio, and script section enablement is stored with the corresponding nested settings object. Legacy root enable/script members remain accepted during deserialization and migrate to the normalized shape, with current nested values taking precedence when both forms are present. Profiles created by the application now start at the current schema version, while the parameterless constructor remains at `0` so schema-less legacy JSON still enters migration when loaded.

### fix — settings and command authority

- **Settings reload safety** — every settings reload revokes loaded-state authority before reading from disk, so a failed reload cannot subsequently save fallback defaults as though they were authoritative state.
- **Legacy settings casing** — migration of the historical lowercase `settings.json` name now requires that exact casing, avoiding needless replacement of modern `Settings.json` on case-insensitive Windows filesystems.
- **Single-instance command authority** — normal startup decides mutex ownership before local command execution. Secondary invocations wait for the primary IPC readiness boundary and fail rather than applying locally when the authoritative process exists but its pipe is not ready. `--exit` is resolved before other queued commands and always attempts the session IPC shutdown path, including when a development instance is running without the normal single-instance mutex.
- **Hotkey reload reconciliation** — successful authoritative profile reloads reconcile process-owned global hotkey registrations before refreshed profile state is observed by UI consumers.

### fix — display and color handling

- **Display-query topology races** — CCD buffer-size/query sequences retry when the topology changes between sizing and `QueryDisplayConfig`, avoiding deterministic failures from stale allocation sizes.
- **Virtual-mode source union** — topology preparation interprets the source-info mode-index union per path. Virtual-aware paths use the packed clone-group form while non-virtual paths retain the required all-invalid mode index without losing semantic clone grouping.
- **Advanced color result propagation** — HDR/ACM and color-profile stage failures remain represented in the profile-apply result instead of being overwritten by later successful work.
- **Secondary apply reporting** — successful applies summarize non-blocking Advanced Color, Color Profile, DPI, and Audio failures in application order through status text and normal successful-apply notifications. Display/layout failure remains the profile success and rollback boundary; secondary-stage failures do not independently fail or roll back the profile or create a blocking popup.
- **ICC CICP parsing** — HDR profile detection preserves the size of the discovered CICP tag when later unrelated ICC tags are scanned, allowing valid non-final CICP entries to be parsed correctly.

### fix — scripts and shell integration

- **Script path confinement** — persisted script filenames are resolved under the application-managed Scripts folder at execution time and lexical path escapes are rejected before launch.
- **Shell menu resource ownership** — native menu bitmaps are released when their menu lifetime ends instead of leaking GDI bitmap handles across repeated Explorer menu opens.
- **Shell command dispatch** — the extension respects the command-ID range provided by Explorer, launches profiles by stable persisted ID rather than display name, and propagates `ShellExecuteExW` launch failure.

### fix — packaging and attribution

- **Installer shutdown verification** — upgrades wait for the installed `DisplayProfileManager.exe` process to terminate before file replacement rather than treating early `DPM_Mutex` release as complete shutdown. The installer checks the exact `{app}` executable path, waits up to five seconds for graceful `--exit`, and scopes forced fallback to matching process IDs; 2.2.1 also retains the mutex until application exit cleanup completes.
- **Shortcut Builder dependencies** — frozen Shortcut Builder output verifies the `win32com`/`pythoncom` modules required for `.lnk` creation, excludes unused Pythonwin UI support, and no longer installs the unused `requests` dependency. Builder source requirements now reflect the Python 3.10+ syntax actually used.
- **Runtime dependency attribution** — `System.Management` is included in About/library attribution alongside the other externally packaged runtime dependencies.
- **Builder release archives** — DPM Shortcut Builder and DPM Theme Builder are published as versioned ZIPs containing the frozen executable, corresponding `.pyw` source, Builder license, and Builder third-party license document so redistribution terms remain with each downloadable tool.
- **Redistributed licenses** — installer and portable packages include the project and application third-party license documents. Builder archives include the checked-in notice covering CPython and its bundled native dependencies, PyInstaller, embedded PyInstaller Community Hooks runtime hooks, pywin32, and the redistributed Microsoft Visual C++ Runtime category.

### build — platform and dependencies

- **Windows platform metadata** — the assembly support annotation now declares Windows without a hardcoded OS build, leaving the base operating-system floor to the .NET 10 support matrix and feature-specific API gates.
- **System.Management update** — `System.Management` moves from 10.0.11 to 10.0.12.
- **Builder freeze environment** — release builds pin CPython 3.13.15 and the Python package set used by PyInstaller 6.22.2 and `pywin32` 312, constrain native dependency discovery to the selected Python and Windows system paths, and validate the frozen native payload so unrelated hosted-runner libraries cannot enter Builder artifacts.

### test — stabilization coverage

- **Regression suite — 304 → 314 tests** — focused pure unit coverage was added for profile transactionality, editor isolation, default-reference sequencing, script path validation, hotkey reload reconciliation, CCD query retries, virtual-mode topology preparation, profile schema 5, current-schema profile creation, schema-less upstream-profile compatibility, ICC parsing, settings casing/state, profile load/import boundaries, ID-first profile resolution, and secondary apply-result presentation.
- **Test-suite audit** — reviewed the test suite and removed 30 redundant, framework-only, historical API-shape, or self-contained simulation cases that did not meaningfully constrain application behavior. Existing production-behavior coverage was retained, with newer production-seam tests covering the relevant topology contracts.

### misc — contribution policy

- **Contribution and pull-request guidance** — add `CONTRIBUTING.md` and a pull-request template covering focused changes, relevant validation, changelog/release-note responsibilities, compact review records, and factual disclosure of material AI assistance while leaving contributors responsible for submitted work and reported validation.

---

<a id="2.2.0"></a>
## [2.2.0] - 2026-09-10

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.2.0)_

- Adapting [fixes](https://github.com/vivittel/DisplayProfileManager) by [vivittel](https://github.com/vivittel) — initial Windows 11 24H2 HDR/advanced-color detection fixes; the release implementation unified HDR/ACM state handling, routed 24H2 HDR/WCG setters with earlier-build fallback, and used live target IDs for color application.

### feat — wallpaper

- **Native wallpaper capture and apply** — `WallpaperHelper` wraps `IDesktopWallpaper` and captures `Solid Color`, `Picture`, `Slideshow`, and `Spotlight` state, including background color, per-monitor picture paths, fitment, slideshow options/source, and Spotlight state. Monitor joins use `EDD_GET_DEVICE_INTERFACE_NAME` and exclude detached adapters; duplicate interface paths resolve first-claim-wins.
- **Wallpaper editing and previews** — Solid Color, Picture, Slideshow, and Spotlight profiles expose mode-appropriate controls and previews. Slideshow sources use `IShellItemArray`/`SIGDN_FILESYSPATH`; missing sources, images, and disconnected monitors are skipped non-destructively. Previews use `BitmapCacheOption.OnLoad`.
- ~~**Wallpaper application preserves stored state** — slideshow sources are set before options, fitment is applied after the image, and final desktop refresh handles fitment-only changes. Background color is captured and applied for Solid Color, Picture, and Slideshow so Picture profiles using Fit or Center preserve their letterbox color.~~ *Stored wallpaper fields were introduced, but cross-mode destination ownership could leave Solid Color, Picture, or Slideshow under the previous mode's Windows ownership. Rebuilt in [2.2.2](#2.2.2).*
- ~~**Spotlight support** — detection combines the wallpaper path, `BackgroundType`, provider state, and ContentDeliveryManager state. Apply enables the provider before selecting the mode and triggers repaint through `BackgroundType`/`SPI_SETDESKWALLPAPER`; globally disabled background apps abort the apply. Displayed image is resolved from the active ContentDeliveryManager cache rather than the fixed `DesktopSpotlight\Assets\Images` set.~~ *Desktop Spotlight capture/editor support was introduced, but activation and repaint ownership were not reliably established. Rebuilt in [2.2.2](#2.2.2) around provider/mode authority and verified repaint handling.*

### feat — desktop context menu

- **Desktop profile switcher** — new native `DisplayProfileManager.ShellExt` implements `IShellExtInit`/`IContextMenu`, registers per-user under `HKCU\Software\Classes`, reads `Settings.json` and `*.dpm` at menu-open time, and exposes profiles through the **Display Profiles** submenu using `--headless`. Custom icons are shown for inactive profiles while the active profile uses a menu check marker.
- **Shell integration** — `ShellContextMenuHelper` manages `ShellExt.dll` registration, while `--shell`/`--unshell` provide explicit CLI registration actions. `--unshell` refreshes Explorer when it removes an existing registration so unloaded extension state takes effect immediately. Shell actions return `0` when they change registration, `1` on failure, and `2` when requested registration state is already satisfied. `DesktopContextMenuEnabled` toggles the feature and settings-load handlers are guarded against firing during initialization.

### feat — display engine

- **EDID-based display identity** — `ManufacturerName` and `ProductCodeID` are decoded from `DISPLAYCONFIG_TARGET_DEVICE_NAME`; `ResolveLiveDisplay` prefers captured `TargetId` when EDID matches and otherwise follows the panel to its current connector. Replacement monitors can inherit captured settings when the live identity resolves to the stored display mapping, while EDID-unavailable displays fall back to `TargetId`.
- **Dynamic refresh preservation** — Windows 11 display queries and applies use `QDC_VIRTUAL_REFRESH_RATE_AWARE` and `SDC_VIRTUAL_REFRESH_RATE_AWARE`~~, while Windows 10 retains the compatible non-VRR-aware path~~. `DisplayConfigInfo.SupportsDrr` records capability only; Windows' separate Dynamic refresh rate setting remains outside the application's control. *Active display detection still requested virtual refresh rate information on Windows 10, which could leave no displays; resolved in [2.4.0](#2.4.0).*

### feat — display recovery

- **Configurable apply recovery** — `abortOnApplyFailure` stops the pipeline at display failure and `rollbackAfterApplyFailure` enables recovery; all three recovery settings default to `true`. `rollbackToPreviousProfile` selects between reapplying the previous profile and restoring the pre-apply display snapshot, with snapshot used when no previous profile exists or previous-profile rollback is disabled. *`abortOnApplyFailure` removed in [2.4.0](#2.4.0): a failed display stage always stops the switch.*
- **Clone-aware rollback** — display snapshots preserve shared source IDs, allowing snapshot rollback to reconstruct cloned topology. Topology submission assigns one source ID per clone group and adapter, preserving the clone relationship during rollback.
- **Unified rollback path** — topology and layout failures reach the same recovery gate, snapshots are captured before mutation when required, and snapshot rollbacks clear the active-profile marker. Previous-profile rollback reuses the normal profile-apply pipeline with `_rollingBack` guard, while snapshot rollback restores display state through the same topology/layout path and therefore receives the same layout recovery behavior.

### feat — profile schema

- **Schema version 4 and EDID identity migration** — `CurrentSchemaVersion` advances from `3` to `4` and migration backfills `ManufacturerName`/`ProductCodeID` from live display configuration.
- **Default profile storage** — `Profile.isDefault` is replaced by `defaultProfileId` in `Settings.json`; migration resolves duplicate legacy defaults first-wins with a warning, and changing the default profile becomes a single settings write.

### feat — scripts

- **Per-script enable state** — each script row now exposes its own checkbox, distinct from the section-wide script toggle; disabled script entries remain stored and are skipped during apply.

### feat — UI

- **Display capability loading** — display modes are grouped from one enumeration instead of re-enumerating per resolution; scaling values are taken from the known Windows ladder; live display configuration is reused where available.
- **New profile initialization** — new profiles prefill a unique `New Profile` name, current display settings, current wallpaper settings, and current audio devices when the profile editor opens, while existing profiles retain stored settings until explicitly recaptured.
- **Audio section enable state** — profile editor exposes a section-level audio toggle; audio is saved as enabled only when that toggle and at least one playback or capture apply option are selected and enabled.
- **Overlay scrollbars** — shared `OverlayScrollViewerStyle` is applied to profile lists, details, editor, and Settings.

### feat — theming

- **Windows 11 neutral dark theme** — Dark uses neutral WinUI-style values; packaged themes derive their accents from `SystemColors.AccentColorKey`, while custom themes retain their configured accents.

### feat — notifications

- **Profile apply notifications** — successful applies from main window, tray, hotkey, CLI, and startup now produce a tray notification when notifications are enabled. Notifications identify the apply source and report the elapsed apply duration, while failure notifications retain the Windows error icon and update notifications retain the Windows information icon.

### feat — settings

- **Optional update notifications** — startup checks the GitHub API only when `checkForUpdates` is enabled; newer releases are shown after a seven-day release-age threshold and failures remain silent at Debug level. *Release-age threshold reduced to three days in [2.2.2](#2.2.2).*
- **Debug flags** — `forceApplyFailure`, `forceTopologyRecovery`, `skipSpotlightRepaint`, and `centerIconGrid` provide controlled diagnostic paths for display, recovery, Spotlight, and icon-grid behavior. *`skipSpotlightRepaint` stopped having any effect in [2.2.2](#2.2.2). [2.3.0](#2.3.0) moved `forceApplyFailure` and `forceTopologyRecovery` out of user settings and removed the other two.*

### fix — display engine

- **DPI scaling validation** — unreadable scaling ranges no longer report false success, unsupported in-range values snap to the nearest supported step, and write results are logged.
- **DPI scaling targeting** — scaling is resolved against the live display immediately before application when live display configuration is available, dropping reliance on stale device-name match.
- **Topology recovery for `ERROR_GEN_FAILURE` (31)** — `SDC_TOPOLOGY_SUPPLIED` failures now retry with `SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_SAVE_TO_DATABASE`; `SDC_ALLOW_PATH_ORDER_CHANGES` is omitted from retry while `SDC_VIRTUAL_MODE_AWARE` is retained. This recovers display topologies that Windows has not yet committed to the display configuration database, including cases where changing display identity or EDID causes previously unseen topology to be rejected by the normal database-backed path. *Replaced in [2.3.1](#2.3.1) with a guarded retry that supplies the full mode array.*
- **Presence-aware display handling** — `QDC_ALL_PATHS` membership classifies which enabled profile displays are present for stabilization without using transient `targetAvailable` as a presence gate, while `QDC_ONLY_ACTIVE_PATHS` is used by the wait itself to observe active displays. Displays absent from the all-paths snapshot are excluded from the wait without creating separate disconnected-display result state; present displays that are temporarily absent from the active query remain eligible for later polling. *Extended in [2.4.0](#2.4.0): an enabled display on an empty port stops the switch before this wait; monitors in deep sleep are still waited for.*
- **Deep-sleep layout recovery** — `ApplyDisplayConfig` captures all-paths target presence once, excludes absent displays from the stabilization wait set, defers present displays before the normal `ApplyDisplayLayout`, and preserves the full requested configuration as the layout payload. Layout-stage `ERROR_GEN_FAILURE` (31) invokes the same defer set again and retries the full layout once, allowing transient post-topology states to settle before the second submission.
- **`VerifyDisplayConfiguration` retired** — the post-failure verifier checked only the coarse live topology state, confirming the expected display enablement and clone-group SourceId sharing. It did not verify requested position, resolution, refresh rate, or other settings, so it could convert a failed layout `SetDisplayConfig` into apparent success. Verifier was removed so failed layout submission remains a failure and follows the normal error and recovery path.
- **Live-path selection** — `ApplyDisplayLayout` now prefers the active path when `QDC_ALL_PATHS` returns inactive alternates, and mutation path records which entry was live before clearing `Active`. Prevents layout, resolution, rotation, and subsequent live-display lookups from targeting an inactive route.

### fix — UI

- **Tray interaction and profile ordering** — left-click on the tray icon now opens the main window. The tray menu is presented directly rather than through a separate profile flyout, and Tray/ShellExt profile menus use the same natural name ordering as the main profile list.
- **Tray lifecycle recovery** — Explorer taskbar recreation invalidates stale notification-area registration state and re-registers the visible GUID-addressed tray icon, allowing the icon to recover without restarting Display Profile Manager. *The GUID was removed in [2.4.1](#2.4.1) because Windows could refuse it for a copy in another folder.*
- **Theme and editor refresh** — hotkey/contributor/version-link resources rebuild after theme changes; unavailable slideshow intervals are logged; disabled scripts and unavailable audio are shown distinctly; apply logs count enabled scripts only.
- **Profile list and apply state** — external applies and profile edits preserve selection and external applies report their source and elapsed duration in status text and notifications.
- **Tray menu icon rendering** — inactive profile icons are rendered at the native small-menu size with preserved transparency, avoiding oversized icons and opaque backgrounds in the native popup menu. Tray icon updates now resolve from the active profile when another profile is edited or added.
- **Presentation and sorting** — empty descriptions collapse, accent-button foregrounds derive from the system accent luminance, CLI/shell applies report success or failure, combo-box dropdown height is constrained, and names use `StrCmpLogicalW`.
- **Settings initialization** — persisted control state is initialized before the window is shown, while loaded-time work reconciles live runtime state. Auto-start reconciliation immediately updates dependent tray-start and auto-start-mode controls when live system state differs from persisted state, while preserving their stored values.
- **Auto-start state handling** — auto-start operations distinguish `Success`, `Canceled`, and `Failed`; canceled elevated Task Scheduler operations restore prior logical and UI state and show a warning, while other failures remain errors. Persistence failures restore in-memory settings and attempt external rollback, with rollback failure logged explicitly.
- **Disabled display color-profile state** — selecting a color profile on a disabled display no longer restores full opacity; color-profile control remains visually inactive until the display is enabled.
- **Unavailable audio devices** — saved playback or capture device that is no longer present is preserved as an unavailable selection rather than silently falling back to another device, remains saveable with its stored ID and name intact, and is shown as unavailable in the editor and Details panel. *Extended in [2.4.0](#2.4.0): a device that only got a new ID is found again by name and hardware, and one that is not connected is skipped instead of reported as an audio failure.*
- **UI opacity semantics** — recurring inactive application-state opacity is centralized through `UiOpacity`; inactive startup-profile selector now uses shared inactive value, and disabled-display Details hierarchy uses local named opacity constant.

### fix — profile management

- **Duplicate naming** — copies use ` - Copy` / ` - Copy (n)` naming with 60-character truncation, while import collisions retain numeric naming.
- **Profile deserialization recovery** — malformed optional profile members now fall back individually instead of discarding the entire profile. `scripts` entries that cannot deserialize, including retired legacy string-form entries, are dropped individually; `audioSettings`, `wallpaperSettings`, `hotkeyConfig`, enable flags, and descriptive metadata recover to their property defaults. `displaySettings` and `id` remain strict. Malformed `schemaVersion` now recovers to `0`, allowing the existing migration path to handle the profile instead of treating the schema value as an independent fatal field.
- **Deferred hardware self-healing** — schema migration still runs once and advances profiles even when displays are unavailable. `NativeWidth`/`NativeHeight` values of `0` and empty EDID identity fields are treated as deferred hardware sentinels; when the applied profile later sees the same `TargetId` live, missing values are repaired on the applied profile and on other loaded profiles sharing that target. No persistent pending-repair queue or ordinary profile/reload scanner is used. `ColorProfile == null` remains an explicit `Not Applied` value and is never treated as missing migration data.
- **Legacy script converter retired** — `ScriptListConverter` is no longer part of profile deserialization. Legacy string-form script entries are discarded rather than promoted, while current object-form entries continue to deserialize normally.
- **Atomic profile writes** — `.dpm` writes use unique temporary filenames so concurrent or interrupted writes cannot collide with one another.

### fix — auto-start

- **Task registration and detection** — scheduled-task XML values are escaped, and enabled state is read from `/XML` instead of localized `schtasks /FO LIST /V` output.

### fix — single instance

- **Per-session IPC** — `DPM_IpcPipe` is suffixed with `Process.GetCurrentProcess().SessionId`, preventing cross-session command forwarding on shared machines.

### fix — CLI

- **Headless execution** — `--headless` resolves profiles independently and always exits with status `0` or `1` after applying, without falling through into the normal UI startup on failure.
- **Graceful application shutdown** — `--exit` is exact-match terminal command that forwards `CMD:EXIT` to the running instance and exits without starting the application when no instance is available. Returns status `0` when command is delivered and `2` when no running instance is found.
- **IPC command ordering** — `PROFILE:{profile}` is constructed once after argument parsing so combined `--headless --profile` invocations cannot queue duplicates.
- **Pipe serialization** — `.Task.Unwrap()` ensures each IPC command finishes before the next connection is accepted.
- **CLI settings fallback** — `--theme` skips saving when `LoadSettingsAsync()` fails instead of persisting blank defaults. *Imported themes are accepted again in [2.4.0](#2.4.0).*

### fix — settings

- **Shell integration validation** — registration failures roll back the setting; enabling the context menu requires `ShellExt.dll`.
- **Partial settings recovery** — unreadable settings members fall back individually and are logged rather than discarding the entire configuration.
- **Durable atomic writes** — `Settings.json` uses unique temporary filenames; writes are flushed before replacement, transient replacement failures are retried, failed temporary files are cleaned up, and `SaveSettingsAsync` refuses to overwrite settings until valid settings have been loaded or initialized.

### fix — packaging

- **Portable package completeness** — `runtimes\` assets are included and `*.exp`/`*.lib` shell-extension byproducts are excluded.
- **Installer metadata and architecture** — `AppVerName` is set explicitly; release builds now supply and assert `TargetArch`, use matching Windows RIDs and native platforms for x64, x86, and ARM64, validate packaged PE machine types, and reject identical architecture installer outputs.
- **Installer updated for .NET 10** — Inno Setup package now consumes SDK-style Release output, including the application assembly, runtime configuration files, dependencies, native shell extension, and `runtimes\` assets; obsolete `.exe.config` and legacy AudioSwitcher files removed from upgraded installations, while debug symbols are not included in the package.
- **Per-user and per-machine installation** — installer supports installing for current user without elevation or for all users with administrative elevation, while retaining a fixed application-owned installation location instead of exposing an arbitrary destination path.
- **.NET 10 Desktop Runtime prerequisite** — installer detects required Windows Desktop Runtime through installed `dotnet` host, downloads architecture-matched Microsoft Desktop Runtime when missing, runs Microsoft installer, and blocks installation until the required runtime is detected.
- **Shell extension upgrade handling** — upgrades use existing shell-extension CLI actions to remove prior registration before replacing `ShellExt.dll` and restore it only when it was registered before the upgrade; `--unshell` refreshes Explorer when it removes an existing registration.
- **Graceful uninstall shutdown** — uninstaller requests supported application versions to exit before unregistering the shell extension and removing installer-managed auto-start state, waits for termination, and force-terminates older versions that predate the shutdown command when necessary before continuing.

### refactor — application startup

- **Startup decomposition** — `App.xaml.cs` reduced by moving window activation to `Helpers/WindowActivationHelper.cs`, IPC to `Core/IpcServer.cs`, and argument parsing to `Core/CliParser.cs`. Hotkey policy remains in `App`.
- **Pure CLI parsing** — `CliParser` returns `CliOptions` and `ShellAction` without terminating the process, separating parsing from application behavior.

### refactor — application

- **WinForms dependency removed** — managed application no longer enables WinForms. System-tray integration uses native notification-area APIs, and former WinForms cursor, monitor-enumeration, color-dialog, and generated-resource call sites use focused Windows interop or `ApplicationIconHelper` equivalents instead. `TrayIcon` owns native notification-area integration, while shell extension remains a separate native component.

### refactor — shared helpers

- **Shared helper extraction** — duplicated atomic-write, title-bar sizing, and pluralization logic moves into `Helpers/SharedHelpers.cs`.

### build — .NET 10

- **Framework migration** — `DisplayProfileManager` and tests move from .NET Framework 4.8 to `net10.0-windows` SDK-style projects; `packages.config` becomes `PackageReference`, with x86/x64/ARM64 configurations and existing output paths preserved.
- **Windows targeting and project fixes** — `AssemblyInfo.cs` is retained with `GenerateAssemblyInfo=false`, Windows support is declared explicitly, `src\App.xaml` is marked as `ApplicationDefinition`, and `App.config` is removed.
- **CI and packaging** — CI moves to `setup-dotnet`/`dotnet restore`; the installer includes `.exe`, `.dll`, `.json`, and `NLog.config`, removes stale `.exe.config` entries, and checks for .NET 10 Desktop Runtime.

### build — dependencies

- **NLog update** — NLog moves from 6.1.3 to 6.2.0.

### test — MSTest v4

- **Test suite — 173 → 304 tests** — expanded since [2.1.0](#2.1.0) with coverage for CLI parsing, clone restoration, display grouping, key conversion, natural sorting, duplicate naming, profile deserialization recovery, deferred hardware self-healing, settings recovery, update checking, wallpaper state, EDID identity, configurable rollback, live display resolution, and related profile-model behavior.
- **MSTest upgrade** — `MSTest` 3.6.3 moves to 4.3.3 metapackage; existing assertion set requires no compatibility changes.

### misc — repository maintenance

- **Runtime dependency reporting** — About-window dependency versions are read from loaded assemblies instead of duplicated constants.
- **Developer build script** — `dev-build.ps1` auto-detects the host OS architecture when `-Platform` is omitted, supplies the matching Windows RID for .NET 10 builds, preserves explicit x86/x64/ARM64 overrides, gracefully requests shutdown of a running `--dev` instance before building, and restores the shell extension when it was previously enabled.
- **General refinement** — various code cleanup, bug fixes, UI refinements, and optimizations.

---

<a id="2.1.2"></a>
## [2.1.2] - 2026-06-03

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.1.2)_

### fix — DPM Shortcut Builder

- **Pipe communications removed from generated shortcut script** — `Invoke-DpmApply` previously attempted IPC pipe apply before falling back to `--headless`. Pipe server is receive-only (`PipeDirection.In`); pipe path returned success on message delivery, not on apply completion, meaning the target could launch before display settling finished. `Get-ActiveProfileId` had the same issue — `QUERY_ACTIVE` branch could never receive a response. Both functions now use `--headless` exclusively, which blocks until apply completes and surfaces a real exit code. `$pipeName` was removed from the generated header.

---

<a id="2.1.1"></a>
## [2.1.1] - 2026-06-02

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.1.1)_

### feat — DPM Shortcut Builder

- **DPM Shortcut Builder** — `DPMShortcutBuilder.pyw` is a new standalone Python tool for creating game/app launch shortcuts. Select a target application, assign a display profile to switch to before launch, and a profile to restore on exit. Pre-start applications (or any supported script type) can be queued to run after profile switching and before the target launches, each with optional kill-on-exit and configurable delay. Shortcuts are sandboxed to `%AppData%\DisplayProfileManager\Shortcuts\<name>\` as a `.ps1` + `.lnk` + `.vbs` set. The launcher integration panel provides ready-to-paste launch options for Steam, Epic Games, GOG Galaxy, Heroic, Playnite, and Generic / Desktop shortcuts. Export copies `.lnk` to any location while keeping sandbox files in place.
- **DPMBuilder folder** — `DPMThemeBuilder/` renamed to `DPMBuilder/`.

### fix — profile editor

- **Display setting changes discarded on save for all independent displays** — `GetDisplaySettings()` incorrectly treated every independent display as though it should read restored values from the model rather than current editor controls, so resolution, refresh rate, rotation, and DPI changes were silently discarded on save. Ambiguity came from deriving `useOwnParams` from `!IsCloneSource && CloneGroupId == ""`, which is true for independent displays as well as the post-`BreakClone()` case it was intended to identify. Fixed by replacing that derivation with an explicit `[JsonIgnore]` `OriginalSettings` flag on `DisplaySetting`; `BreakClone()` sets it on attached members after restoring their pre-clone state, while other code paths leave it false, so independent displays read from the controls and restored clone members read from the model. *Restored clone values limited to the first rebuild in [2.3.0](#2.3.0), so later edits are saved.*

### fix — display

- ~~**Disconnected display detection removed** — pre-topology detection incorrectly identified deep-sleep monitors as disconnected, excluding them from defer wait and causing immediate layout failure. Reverted to original defer behavior (physically disconnected displays time out after 10s as before).~~ Rebuilt in [2.2.0](#2.2.0), where availability and active-path state are distinguished during stabilization rather than treating every absent active path as a physical disconnect.

### fix — headless exit code

- **`--headless` returned exit code 0 on apply failure** — three compounding issues: private `ApplyProfileAsync(string)` wrapper captured `ProfileApplyResult` but discarded it, headless branch called bare `Shutdown()` and therefore returned exit code 0, and the profile-not-found path fell through the same zero-exit branch. Fixed by changing `ApplyProfileAsync` to return `Task<bool>` and passing the result to `Shutdown(applySucceeded ? 0 : 1)` in the headless branch. Non-headless callers ignore return value. Profile-not-found now also exits 1.

### fix — IDD virtual monitor crash

- **`ApplyAdvancedColorState` unhandled Win32 exception on IDD paths** — software virtual monitors expose CCD paths that appear valid but lack backing kernel viewport objects. Calling `SetHdrState` or `SetAcmState` against an uninitialized IDD handle throws `ERROR_GEN_FAILURE` (31) or `ERROR_INVALID_PARAMETER` (87) immediately, unwinding out of `ApplyDisplayConfig` and aborting color-profile application for all remaining physical monitors. Wrapped the per-display HDR/ACM block in a targeted `try-catch`; IDD failures are logged as non-fatal warnings and the pipeline continues.

---

<a id="2.1.0"></a>
## [2.1.0] - 2026-05-29

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.1.0)_

### feat — color profiles

- **`ColorProfile` field on `DisplaySetting`** — nullable `string`; `null` = not applied; any other value = bare ICC/ICM filename from system color store. `[JsonIgnore]` `AdapterLuid` on `DisplaySetting` is populated at apply time from live config and is not stored.
- **`IsAcmEnabled` field on `DisplaySetting`** — bool, default `false`. Independent of `ColorProfile`. ACM forced on at apply time when `IsHdrEnabled` is true, regardless of this flag.
- **`ColorProfileHelper`** — `Helpers/ColorProfileHelper.cs` is a P/Invoke wrapper for `mscms.dll`. `GetSystemColorDirectory` resolves the system color profile directory. `GetInstalledColorProfilesFiltered(hdrOnly)` enumerates installed `.icc`/`.icm` files; when `hdrOnly = true`, restricts to profiles containing an MHC2 tag or a CICP tag with transfer function 16 (PQ) or 18 (HLG). `GetDisplayDefaultColorProfile` reads the current per-display OS association (user scope first, system scope fallback). `ApplyColorProfile` sets default via `ColorProfileSetDisplayDefaultAssociation`, enabling per-user scope if not already active.
- **`ApplyColorProfiles`** — `DisplayConfigHelper` calls it inside `ApplyDisplayConfig` after `ApplyAdvancedColorState`. Builds transient `DisplaySetting` from live config to supply the correct `AdapterLuid` and `SourceId` for the P/Invoke call.
- **Color profile combobox** — rightmost column of `DisplaySettingControl` settings row. Dropdown: Not Applied, then installed profiles (HDR-only set when HDR is active, full set otherwise). Profiles no longer installed on system appear as `(not found)` placeholders to preserve stored value.
- **Native resolution marker** — resolution dropdown appends `★` to the stored native-resolution entry. Refresh rate dropdown appends `★` to peak rate. *Native-resolution sourcing was corrected in [2.2.2](#2.2.2) to use Windows target preferred/best mode.*

### feat — advanced color state

- **`ApplyAdvancedColorState`** — replaces `ApplyHdrSettings` in `DisplayConfigHelper`. Handles HDR and ACM in single pass per display. HDR forces ACM on; ACM is independently toggleable otherwise.
- **`DisplayConfigColorIntent` enum** — `Off`, `Acm`, `Hdr`; used by `SetAdvancedColorState` to route to the correct API path.
- **`SetAdvancedColorState(LUID, uint, DisplayConfigColorIntent)`** — unified toggle using legacy `DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE` path. For `Acm` intent, resets to `Off` first so Windows selects ACM rather than HDR on dual-capable displays.
- **`SetHdrState`** — on Windows 11 24H2+, uses `DisplayConfigSetHdrState` (type 16 in `DisplayConfigDeviceInfoType`); falls back to `SetAdvancedColorState` on earlier builds.
- **`SetAcmState`** — on 24H2+, delegates to `SetWcgState` (type 17); pre-24H2, ACM is not supported on HDR-capable displays (logged as warning) and uses `SetAdvancedColorState` for SDR-only displays.
- **`IsAcmSupported(uint targetId)`** — returns true when running Windows 11 22H2+ and target reports HDR capability via `GetAdvancedColorInfo`.
- **ACM checkbox in `DisplaySettingControl`** — hidden when unsupported (`Visibility.Collapsed`), grayed out and force-checked when HDR is active. HDR state change syncs ACM checkbox.

### feat — script class

- **`Script` model** — `Core/Script.cs` introduces the typed script model, and `Profile.Scripts` moves from `List<string>` to `List<Script>`. Each script carries `FileName`, `Arguments`, and `IsEnabled`.
- ~~**`ScriptListConverter`** — custom `JsonConverter` on `Profile.Scripts` handles backward-compatible deserialization: string entries (schema <3) are parsed via `ScriptHelper.ParseScriptString` and promoted to `Script` objects; object entries deserialize normally.~~ *Retired in [2.2.0](#2.2.0).*
- **`ScriptListEntry`** — strongly typed UI class replacing `dynamic`/`ExpandoObject` in `ProfileEditWindow`. Carries `FilePath`, `FileName`, `Arguments`, `IsEnabled`, `IsDeleted`. Eliminates `Items.Refresh()` calls for property changes.

### feat — UI

- **`DisplaySettingControl` settings row** — single row replacing previous two-row layout.
- **Rotation "Not Applied"** — rotation dropdown now has "Not Applied" at index 0 (`Rotation = 0`). `ApplyDisplayLayout` skips `paths[pIdx].targetInfo.rotation` when `profile.Rotation == 0`; check `paths[pIdx].targetInfo.rotation != (uint)profile.Rotation` also guards `profile.Rotation != 0`.
- **Monitor name font size** — increased from 14 to 18 in `DisplaySettingControl` header.
- **Icon scroll bubbling** — `IconScrollViewer_PreviewMouseWheel` bubbles wheel events from icon grid inner `ScrollViewer` to outer container when inner scroll is exhausted at either end.
- **Script/hotkey controls state** — `UpdateScriptControlsState` grays out `EnableScripts` when no scripts are imported; `UpdateHotkeyEnableState` grays out hotkey enable checkbox when no key is assigned and clears `IsChecked`. Both controls become usable again when their associated content is available.

### fix — clone groups

- **Primary transfer on clone** — when the attached display owns the primary flag, transfer to the source at clone time. `GetDisplaySettings()` now reads `IsPrimary` from the data model rather than the checkbox so the value survives `RebuildDisplayControls` cycle.
- **Clone source authority through rebuild** — `IsCloneSource` records the selected source and `DisplayGroupHelper` prefers it as the group representative, so shared resolution, refresh rate, rotation, DPI, HDR/ACM, and color-profile values follow the selected source across rebuilds. This fixes 2.0.x behavior where `TargetId` ordering could make an attached display authoritative instead.
- **Break Clone restores attached display fully** — original SourceId, position, primary flag, resolution, refresh rate, rotation, DPI scaling, HDR state, ACM state, and color profile are saved at clone time via `[JsonIgnore]` fields (`OriginalSourceId`, `OriginalIsPrimary`, `OriginalPositionX/Y`, `OriginalWidth/Height`, `OriginalFrequency`, `OriginalRotation`, `OriginalDpiScaling`, `OriginalIsHdrEnabled`, `OriginalIsAcmEnabled`, `OriginalColorProfile`) and restored on break. Falls back to the native resolution and a position to the right of the source if no saved values are available.
- **Break Clone guarantees a primary** — source display is assigned primary on break; checkbox is synchronized before rebuild fires.
- **Clone params carried through rebuild** — `GetDisplaySettings()` now copies all `[JsonIgnore]` clone parameter fields so they survive control rebuild.

### fix — profile manager

- **`ApplyDisplayConfig` awaited** — `ApplyProfileAsync` now awaits `DisplayConfigHelper.ApplyDisplayConfig`, which is async. Previously, return value was captured synchronously.
- **`EnsureProfilesFolderExists` at I/O sites** — called at start of `LoadProfilesAsync`, `SaveProfileAsync`, and `ImportProfileAsync` in addition to constructor, matching pattern used by `ScriptManager` and `ThemeHelper`.
- **HDR/ACM detection fix** — `GetDisplayConfigs` now sets `IsHdrEnabled = isEnabled && isHdrEncoding` and `IsAcmEnabled = isEnabled && !isHdrEncoding`, where `isHdrEncoding` means `colorEncoding == YCbCr444`. Previously, `IsHdrEnabled` was set to `true` whenever `AdvancedColorEnabled` was set without checking encoding type, conflating HDR and ACM. *24H2+ HDR and advanced-color-state detection was fixed in [2.2.0](#2.2.0) to distinguish separate Windows HDR and ACM states.*

### fix — IPC

- **Named pipe listener** — in `App.xaml.cs`, `NamedPipeServerStream` is now created once before the listen loop and reset via `Disconnect()` after each connection rather than disposed and recreated per iteration. Recreating per iteration caused `ERROR_PIPE_BUSY` between connections, filling log files with error spam.

### fix — auto-start

- **`IsAutoStartEnabledTaskScheduler`** — switched from `/FO CSV` to `/FO LIST /V`; result now checks `output.Contains("Enabled") && !output.Contains("Disabled")`. Previously, a task that was registered but denied elevation (never actually created) was reported as enabled because the task name appeared in the CSV output regardless of state.

### refactor — script manager

- **`ExecuteScript(Script)`** — replaces the string-based overload.
- **`AddScript`, `RemoveScript`, `SortScripts` removed** — callers operate directly on `List<Script>`.
- **`FormatCommand` removed** — display formatting delegated to `Script.ToString()`.

### refactor — profile manager

- **`GetAllProfilesWithHotkeys` → `GetProfilesWithActiveHotkeys`** — returns only profiles with an enabled hotkey assigned. `GetProfilesWithHotkeys` retained for profiles with any hotkey assigned (enabled or not).
- **`ValidateCloneGroups` retired** — no longer required due to display-engine rewrite.
- **Dead methods removed** — `ExportProfileAsync`, `GetProfileByHotkey`, `HasHotkeyConflict`, `FindConflictingProfile`, `ClearHotkeyAsync`, `GetProfilesFilePath`, `GetProfilesFolder`, `EnsureAppDataFolderExists`.

### refactor — profile

- **Schema version 3** — `CurrentSchemaVersion` bumped from 2 to 3. Migration backfills `ColorProfile` per display from `ColorProfileHelper.GetDisplayDefaultColorProfile` using live config. `List<string>` → `List<Script>` promotion is handled at deserialization via `ScriptListConverter` rather than as a separate migration step.
- **`EnableAudio` field** — bool, default `true`. ~~Unused and not currently checked in `ApplyProfileAsync`;~~ `ApplyPlaybackDevice`/`ApplyCaptureDevice` on `AudioSetting` remain the operative flags. Resolved in [2.2.0](#2.2.0), field now used.
- **`ProfileCollection` class removed** — unused.
- **`AddDisplaySetting` method removed** — unused.

### refactor — P/Invoke

- **P/Invoke naming** — all P/Invoke struct, enum, and constant names were converted from `SCREAMING_SNAKE_CASE` to `PascalCase`.

### test — unit tests

- **Test suite — 212 → 173 tests** — reduced since [2.0.2](#2.0.2) through removal of obsolete clone-validation and dead-method coverage, elimination of duplicate profile-manager tests, and cleanup of one unused `GetHashCode` test, while adding coverage for new `Script` model and color-profile/ACM defaults.

### misc — application and tooling

- **`DisplayGroupHelper.cs` wired up** — `ProfileEditWindow` nested helper is removed and `DisplayGroupHelper.GroupDisplaysForUI` is called directly from both `ProfileEditWindow.LoadDisplaySettings` and `MainWindow.UpdateProfileDetails`. Details panel now renders clone groups correctly with "Clone Group" indicator and multi-member device-name stacking.
- **Refresh button reliability** — button is disabled before `LoadProfilesAsync` begins and re-enabled in `finally`, preventing duplicate default-profile generation on rapid clicks.
- **General refinement** — comment and code cleanup, consistency improvements, UI refinements, and related minor tooling changes. Version string in Settings → About is now a hyperlink to the releases page.

> **Note:** Profile editor does not commit display setting changes on save. Resolution, refresh rate, rotation, and DPI scaling changes made in the editor are discarded; the original profile values are saved instead. Resolved in [2.1.1](#2.1.1).

---

<a id="2.0.5"></a>
## [2.0.5] - 2026-05-24

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.0.5)_

### fix — CLI

- **`--headless` with no argument falls back to saved profile** — `isHeadless` now participates in startup profile resolution block alongside `isProfile`. Previously, `-h` with no argument and no running instance would skip `GetCurrentProfileId()` and fall through to the full UI initialization instead of resolving and applying the saved profile headlessly.

---

<a id="2.0.4"></a>
## [2.0.4] - 2026-05-23

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.0.4)_

### feat — custom profile icons

- **`icon` field on `Profile`** — bare filename relative to `%AppData%\DisplayProfileManager\Icons\`, or `null` for no custom icon.
- **Tray icon reflects active profile** — `TrayIcon` resolves `profile.Icon` via `IconHelper` and replaces `_notifyIcon.Icon` on each apply. Falls back to the default app icon, cached at initialization, if loading fails.
- **Profile list inline icon** — `16×16` icon appears right of the profile name, left of **Default**/**Active** badges. Image collapses when no icon is assigned. *Missing-file handling is resolved in [2.1.0](#2.1.0).*
- **Details panel inline icon** — `18×18` icon appears right of the profile name when a custom icon is set.
- **Profile editor icon picker** — full-width row between name/hotkey and Display settings. Label, `32×32` preview, filename, and Import action filtered to `.ico`; imported files are copied into icon sandbox via `IconHelper.ImportIconAsync`. Scrollable `41×41` toggle grid shows all icons in sandbox; clicking selects, clicking again deselects. Clear removes icon assignment without deleting the file.
- **`IconHelper`** — new helper owning Icons sandbox: path resolution and traversal rejection, icon loading and caching, importing, and enumeration. Cache entries auto-evict when source file is modified externally.
- **Icon import in the main window** — **Import** also accepts `.ico` files. *Removed in [2.3.0](#2.3.0).*
- **`ProfileIconConverter`** — converter mapping bare icon filenames to `ImageSource` for list-card binding.
- **`ProfileViewModel.Icon`** — pass-through to `Profile.Icon` required for list-card binding.

### feat — profile schema

- **Schema version 2** — `CurrentSchemaVersion` bumped from 1 to 2. Version 1 → 2 is no-op because `Icon` defaults to `null`.

### fix — UI alignment

- **Checkbox and RadioButton template** — `Base.xaml` now provides implicit `CheckBox` and `RadioButton` styles with custom `Grid`-based templates. WPF's default `BulletDecorator` template ignores `VerticalContentAlignment`; new template binds bullet's `VerticalAlignment` directly to `VerticalContentAlignment`, fixing alignment across application windows.

### fix — details panel

- **Consistent section spacing** — all section headers in Details panel share the same `16px` combined margin.
- **Display section renamed** — "Display Settings:" → "Display:" and "Audio Settings:" → "Audio:" for brevity, matching the profile editor header style.
- **Disabled audio devices** — "Output: Not Applied" / "Input: Not Applied" render in `TertiaryTextBrush` with no device name shown; enabled devices show device name in `SecondaryTextBrush`.

### fix — profile editor

- **Detect Current buttons** — simplified label to **Load**.
- **Checkboxes inline with monitor name** — Enable/Primary/HDR checkboxes now sit in the same header row as the monitor name for both single-display controls and clone-group controls.
- **HDR field order** — HDR now appears above DPI Scaling in both Details and profile editor.
- **DPI Scaling label** — shortened to "DPI" in Details panel.
- **Clear All Scripts button** — added alongside Import in Scripts section header. Marks all scripts `IsDeleted = true` in one click; individual restore still works per-row through toggle delete button.
- **Profile editor placement** — `Window_Loaded` sizes and positions the editor over the main window at open time.

### misc — application

- **Profile list item gap removed** — `ListBoxItem` margin reduced from `0,1` to `0`, eliminating a 2px gap that caused jitter when the Apply button appeared and the description text reflowed.
- **Profile name length limit** — `MaxLength` increased from `50` to `60`, leaving headroom below known tray notification title limit.
- **Tray refresh removed** — the tray menu no longer exposes Refresh.
- **Contributor links** — contributor entries in Settings → About include descriptive linked labels for contribution or project provenance.
- **Dependency updates** — NLog updated to 6.1.3; Newtonsoft.Json updated to 13.0.4.
- **General refinement** — various code cleanup, bug fixes, UI refinements, and optimizations.

> **Note:** Icon support in 2.0.4 — profile list cards collapse when icon file is missing from disk, and icon changes are not reflected in every UI surface outside an explicit profile apply. Resolved in [2.1.0](#2.1.0).

---

<a id="2.0.3"></a>
## [2.0.3] - 2026-05-22

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.0.3)_

### fix — audio

- **`AudioHelper` rewritten as a direct COM wrapper** — `AudioSwitcher.AudioApi` and `AudioSwitcher.AudioApi.CoreAudio` replaced with a thin P/Invoke layer targeting Windows `IMMDeviceEnumerator` and `IPolicyConfig` directly. `CoreAudioController` construction took multiple seconds and was required on every profile apply and editor open; replacement constructs and releases a bare COM object per operation and removes the persistent notification-subscription lifecycle.
- **`AudioSwitcher` dependencies removed** — `AudioSwitcher.AudioApi.dll` and `AudioSwitcher.AudioApi.CoreAudio.dll` are stripped from project compilation, installer, and portable archives.
- **Startup audio initialization removed** — `InitializeAudio()` call removed from application startup; `Dispose()` and `ReInitializeAudioController()` lifecycle stubs removed. Audio operations are self-contained per call.

### fix — profile editor

- ~~**Monitor name text box styled consistently with script names** — `_deviceTextBox` uses `TextBoxBackgroundBrush` and `TertiaryTextBrush` resource references.~~ *Removed in [2.1.0](#2.1.0).*
- **Audio device loading no longer blocks editor** — `LoadAudioDevices` is fire-and-forget at editor startup; window opens immediately and device dropdown populates asynchronously.

---

<a id="2.0.2"></a>
## [2.0.2] - 2026-05-21

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.0.2)_

- Adapting [fixes](https://github.com/xtrilla/DisplayProfileManager) by [xtrilla](https://github.com/xtrilla) — audio-operation and save-persistence reliability fixes; the release implementation used per-operation Core Audio controllers, atomic profile/settings writes, and synchronous settings persistence on exit.

### feat — profile schema

- **`SchemaVersion` field on profiles** — defaults to `0` on deserialization so existing profiles without a schema field automatically trigger migration on first load.
- **Automatic profile migration** — `LoadProfilesAsync` migrates outdated profiles on startup without changing `LastModifiedDate`. Version 0 → 1 backfills `NativeWidth`/`NativeHeight` and corrects `ReadableDeviceName` from live display data by `TargetId`. Displays unavailable during migration are skipped. *Hardware self-healing expanded to profile apply in [2.2.0](#2.2.0).*
- **`NativeWidth`/`NativeHeight` on `DisplaySetting`** — stores `targetVideoSignalInfo.activeSize` as the then-used native-resolution metadata. That value represents the active target signal size, not EDID preferred timing or a guaranteed physical panel grid. Populated during `GetCurrentDisplaySettingsAsync` ~~and used by `BreakClone` to restore the correct resolution rather than defaulting to the highest supported mode, which may be a wider DCI resolution~~. *Rewritten to restore original settings in [2.1.0](#2.1.0). Preferred/native resolution sourcing was corrected in [2.2.2](#2.2.2) to use Windows target preferred/best mode.*

### feat — scripts

- **`.vbs`, `.js`, `.ahk` script support** — VBScript and JScript run via `cscript.exe /nologo`; AutoHotkey runs via `autohotkey.exe`. File picker updated to include all new types.

### fix — audio

- ~~**`AudioHelper` transient controller** — `CoreAudioController` constructed per audio operation and disposed immediately after, eliminating a persistent WASAPI `IMMNotificationClient` subscription that drove sustained background activity.~~ *Rewritten in [2.0.3](#2.0.3).*

### fix — reliability

- **Atomic saves** — `SaveProfileAsync` and `SaveSettingsAsync` write to temporary sibling, then replace destination atomically via `File.Replace` (NTFS-atomic), closing a zero-byte corruption path left by the truncate-then-write behavior. *Hardened in [2.2.0](#2.2.0) with unique temporary filenames, flush-before-replace, transient replacement retries, and cleanup.*
- **Synchronous settings save on exit** — `OnExit` uses `.GetAwaiter().GetResult()` instead of `Task.Run(...).Wait(2s)`, closing a silent data-loss path where slow disks could exceed the timeout and abandon the save.
- **Hotkey counter clamp** — `_profileEditWindowCount` uses `Math.Max(0, count - 1)` and checks `== 0`, preventing permanent hotkey deactivation if `ProfileEditWindow` constructor fails after `Window_Loaded`.
- **Async void hardening** — `ShowNotification`/`ShowBalloonTip` calls in async-void handlers are wrapped in nested `try/catch` blocks to prevent process crashes if the tray icon is disposed during shutdown.
- **Audio load canceled on editor close** — `LoadAudioDevices` uses `CancellationTokenSource`, canceled in `OnClosed`, preventing orphaned `Task.Run` continuations from running after the editor is disposed.

### fix — display

- **Disconnected display detection** — `ApplyProfileAsync` checks enabled profile displays against live configs before topology apply. ~~Missing displays are recorded in `ProfileApplyResult.DisconnectedDisplays`, logged as warnings immediately, and excluded from defer wait. Remaining displays still apply. Previously, disconnected displays would timeout the full 10s defer before any error surfaced.~~ *Removed in [2.1.1](#2.1.1) as deep-sleep displays were misread as disconnected.*

### fix — clone

- ~~**`BreakClone` uses native resolution** — non-representative clone members now restore to `NativeWidth`/`NativeHeight` instead of `AvailableResolutions[0]`, which could be a DCI resolution wider than the actual panel pixel grid.~~ *Rewritten in [2.1.0](#2.1.0) to use full pre-clone-state restoration.*

### fix — profile management

- **Friendly monitor name** — `ReadableDeviceName` now uses the CCD friendly name from `DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME` instead of raw WMI `Win32_PnPEntity` string. Applied on new profile captures and backfilled during migration.

### fix — script import

- **`.lnk` files already in sandbox no longer duplicated** — early-return sandbox check now uses `DereferenceLinks = false` on file picker so `.lnk` paths are not resolved to their targets before directory comparison.

### fix — logs

- **Log retention fixed** — `NLog.config` now uses `maxArchiveDays="30"` instead of `maxArchiveFiles="30"`. Previous setting only capped the archive subfolder; daily log files in the root accumulated indefinitely.

### refactor — profile editor

- **Display loading and audio loading paths reduced** — ~~`LoadDisplaySettings` fetches WMI monitor IDs once per editor open instead of once per display control, with one additional display-config query when native dimensions need backfilling.~~ Audio discovery moves off the UI thread to avoid blocking editor startup. *WMI calls retired in [2.2.0](#2.2.0).*

### refactor — tests

- **Test suite — 200 → 212 tests** — expanded since [2.0.0](#2.0.0).
- **Test files reorganized** — `ProfileManagerInMemoryTests.cs` becomes `ProfileManagerTests.cs`, `SourceIdNormalizationTests.cs` becomes `DisplayConfigNormalizationTests.cs`, and `ApplyProfileScriptLogicTests` moves into `ProfileTests.cs` because it tests `Profile` model behavior. `ScriptHelperTests.cs` added for script parsing and process-launch helpers.
- **Default-value coverage attribution corrected** — `NativeWidth`, `NativeHeight`, and `SchemaVersion` default-value tests are now in `ProfileTests.cs`, removed from `DisplaySettingTests.cs`.

---

<a id="2.0.1"></a>
## [2.0.1] - 2026-05-09

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.0.1)_

### fix — script import

- **File picker extended** — filter now explicitly includes `.py` and `.exe` alongside previously supported types.
- **Sandbox import and shortcut virtualization** — `.exe` files now correctly copy to scripts sandbox and are automatically converted to `.lnk` shortcuts via late-bound `WScript.Shell`, fixing failures in the import pipeline.
- **Filename tokenization with spaces** — `.exe` paths containing spaces no longer split incorrectly during import or configuration serialization.

---

<a id="2.0.0"></a>
## [2.0.0] - 2026-05-08

_[exytral/DisplayProfileManager](https://github.com/exytral/DisplayProfileManager/releases/tag/2.0.0)_

- Adapting [PR #23](https://github.com/zac15987/DisplayProfileManager/pull/23) by [rvahilario](https://github.com/rvahilario) — partial clone fixes, clone group UI, and test infrastructure.
- Adapting [PR #14](https://github.com/zac15987/DisplayProfileManager/pull/14) by [jonathanasdf](https://github.com/jonathanasdf) — initial clone display support.

### feat — CLI

- **Command queue** — multiple commands can be issued in single invocation and executed in order.
- **Fuzzy flag matching** — flags are matched by prefix against full name.
- **`--tray`** — start minimized to tray *(retained from [v1.0.0](#v1.0.0)).*
- **`--refresh`/`--reload`/`-r`** — rescans profiles and themes folder and reapplies current theme, equivalent to pressing the **Refresh** button. Does not re-apply active display profile. Designed to support external tools, such as DPM Theme Builder, that modify theme files and need to signal the running instance to pick up changes.
- **`--theme`/`-t` + "name"** — apply named theme. With no argument, resolves and refreshes the currently active theme. With no running instance, writes the theme to `Settings.json` and exits cleanly. *Since [2.2.0](#2.2.0), only a theme that is already loaded is saved, so imported themes are refused.*
- **`--profile`/`-p` + "name/ID"** — apply named profile. With no argument, resolves and reapplies the currently active profile.
- **`--headless`/`-h` + "name/ID"** — apply profile and exit without launching main app. With no argument, reapplies the current active profile headlessly.
- **IPC via named pipe (`DPM_ProfilePipe`)** — all commands are attempted against the running instance first via pipe. Falls back to local execution only if IPC fails.
- **IPC message protocol extended** — pipe carries typed commands (`CMD:REFRESH`, `THEME:<name>`, `PROFILE:<name>`) instead of raw profile names.

### feat — custom themes

- **Theming engine rebuilt** — control styles now live in shared `Base.xaml`; individual theme files contain only brush and color definitions. Base `Color` keys (`BackgroundColor`, `SurfaceColor`, `BorderColor`, `HoverColor`, `AccentColor`) are defined per theme, reducing per-theme boilerplate while allowing granular brush-level overrides.
- **Live theme list** — `ThemeHelper.AvailableThemes` dynamically built from both built-in themes and user themes folder. Settings dropdown populates from this list at runtime rather than from a hardcoded enum. *Reworked in [2.2.0](#2.2.0) to also repopulate after opening dropdown.*
- **`ThemeHelper.RefreshThemes`** — rescans themes folder, re-registers all available themes, and reapplies current theme unconditionally. Covers live edits, additions, and deletions without restart.
- **Custom theme import** — **Import** button in main window accepts `.xaml` theme files in addition to `.dpm` profile files, validates required brush keys before copying them to themes folder, then applies and persists theme immediately. *Main-window button removed, and themes restricted to declarative resources, in [2.3.0](#2.3.0).*
- **Theme persists after import** — `SetThemeAsync` is called after `ImportThemeAsync` to ensure the newly imported theme is active and saved.
- **Refresh button** — rescans theme folder and reloads profiles while reapplying current theme.
- **User themes folder** — `.xaml` color files loaded from `%AppData%\DisplayProfileManager\Themes\`; built-in theme names can be overridden by user files of the same name. `System` is reserved and protected.
- **Theme fallback** — `InitializeTheme` detects missing saved theme key and falls back to `System`, persisting the fallback to settings.
- **Added Black theme** — new built-in theme.
- **DPM Theme Builder** — included with release. Standalone Python tool generates compatible `.xaml` theme files from [tinted-theming/schemes](https://github.com/tinted-theming/schemes) database and signals the running instance automatically when theme is saved.

### feat — scripts

- **`ScriptManager` singleton** — owns sandboxed scripts folder at `%AppData%\DisplayProfileManager\Scripts\`, script import, and execution.
- **`.exe` imports** — create `.lnk` shortcuts via late-bound Windows Script Host (`WScript.Shell`) to avoid COM reference requirement. *Nonfunctional, resolved in [2.0.1](#2.0.1).*
- **Script runners** — `.ps1` files via `powershell.exe -ExecutionPolicy Bypass`, `.bat` via `cmd.exe`, `.py` via `python.exe`, `.lnk` via shell execute.
- **Per-profile script enable/disable** — `EnableScripts` determines whether scripts run; stored scripts remain in the profile when execution is disabled.
- **Scripts panel in profile editor** — lists all scripts with file-exists validation; missing scripts are flagged in orange. Add and edit custom launch arguments.

### feat — UI

- **Double-click profile item** — applies the profile if it is not currently selected; opens the editor if it is.
- **Inline Apply button** — 32×32, MDL2 `E751/E73E` icon on profile list items. Appears on hover, collapses on mouse leave, and reads the profile directly from `DataContext` to function without requiring prior selection.
- **Edit/Delete relocated** — moved to Details panel header, right-aligned and hidden when no profile is selected.
- **Export deprecated** — button remains in code but is collapsed. *Fully removed in [2.1.0](#2.1.0).*
- **Duplicate relocated** — moved to Profiles panel header alongside **Import**/**Create**, hidden when no profile is selected.
- **Import button** — accepts both `.dpm` profile files and `.xaml` theme files, branches on extension, and validates each type. *Removed in [2.3.0](#2.3.0).*
- **Description capped at 3 display lines** — truncated with `CharacterEllipsis` in Profile list. Uncapped descriptions previously allowed profile list items to expand arbitrarily.
- **Custom scrollbar style** — thin overlay-style thumb, click-to-jump via `PART_PageUp`/`PART_PageDown` repeat buttons, with separate vertical/horizontal templates; arrow buttons removed.
- **Horizontal scroll removed from profile list** — replaced with text wrapping by disabling horizontal scrollbar.
- **Shift+scroll horizontal scrolling** — registered globally on all `ScrollViewer`s.
- **Inner `ScrollViewer` scroll bubbling** — nested viewers bubble mouse-wheel events to the outer surface; relevant handler divides delta by 3 for smoother scrolling.
- **Profile apply success popup removed** — successful applies are silent; only failures produce a `MessageBox`. *Reworked in [2.2.0](#2.2.0) to use tray notifications when notifications are enabled.*

### fix — display engine

- **Complete display engine rewrite** — `ApplyDisplayTopology` + `DeferDisplayLayoutAsync` + `ApplyDisplayLayout` + `ApplyDisplayConfig` replace earlier application path with separate topology and layout stages. Topology and layout are applied atomically within their respective phases, rather than through multiple post-call corrections.
- **`DeferDisplayLayoutAsync` replaces staged application mode** — previous staged mode configured currently active displays, applied an arbitrary delay, then configured all display settings. The delay implemented with `Thread.Sleep` occurred between active and inactive display configuration steps, rather than after inactive display wake. `DeferDisplayLayoutAsync` instead polls actual live display state every 250 ms (up to 10 seconds) and proceeds when applicable displays report ready.
- **SourceId normalization** — saved profiles can contain disabled displays, leaving remaining active displays with non-contiguous `SourceId` values such as `0, 2, 4`; `SetDisplayConfig` rejects such gaps. Active displays now receive contiguous source IDs through `BuildSourceIdMap` before submission. Single-display configurations had previously worked by coincidence because they were always assigned `SourceId 0`.
- **`ApplyHdrSettings` uses live `RawTargetId`** — stored profile `TargetId` values are lower-16-bit base IDs, while `DisplayConfigSetDeviceInfo` requires session-specific raw target ID. Fresh post-topology `GetDisplayConfigs` query matches by base `TargetId` and supplies live `RawTargetId`; `ApplyDisplayLayout` follows the same pattern because pre-topology raw identities are stale after `SetDisplayConfig`.
- **Redundancy checks** — topology, layout, and HDR application compare current live state first and skip corresponding call when no change is needed.
- **Removed erroneous `SetDisplayConfig` and `ChangeDisplaySettingsEx` calls** — `SetPrimary` and `ApplyDisplayPosition` previously issued an additional display-configuration call before topology apply, while `ChangeResolution` used legacy `ChangeDisplaySettings` API after topology. Rewritten path constructs desired layout directly and submits it atomically. Resolution/refresh and target rotation are carried through the supplied CCD layout instead of a later GDI resolution call; the [v1.3.0](#v1.3.0) post-topology GDI mode-restore boundary had already been removed in [v1.3.5](#v1.3.5).
- **`SDC_TOPOLOGY_SUPPLIED` correctly re-added to `SetDisplayConfigFlags`** — required for proper clone-group topology application.
- ~~**`VerifyDisplayConfiguration`** — moved into `ApplyDisplayLayout` so non-zero `SetDisplayConfig` result could be retained as successful when the post-apply live check confirmed the expected display topology, including enabled/disabled state and clone-group SourceId sharing.~~ *Retired in [2.2.0](#2.2.0) because verifier did not establish that requested layout values had been applied and could therefore turn failed layout submission into false success.*

### fix — clone

- **Clone group detection by `SourceId` only** — previously grouped by `DeviceName + SourceId`, which failed under certain multi-monitor clone scenarios.
- **Clone creation for non-primary displays** — `ApplyDisplayTopology` and `ApplyDisplayLayout` assign shared `SourceId` to clone-group members instead of sequentially assigning one per display. Previously, only the primary display could be cloned by coincidence.
- **`BreakClone` preserves per-member settings** — ~~early clone implementation pre-seeded per-member restoration values so broken clones could recover attached-member resolution and refresh settings.~~ *Rewritten in [2.1.0](#2.1.0).*

> **Note:** clone source authority was still implicit in 2.0.x. Editor rebuilds ordered members by `TargetId` and used the first member as the group representative, so an attached display could retain its prior rotation instead of inheriting the selected source's orientation; Break Clone also had no original-rotation snapshot. Resolved in [2.1.0](#2.1.0) with explicit source-role grouping and rotation restoration.

### fix — profile management

- **`ImportProfileAsync` validates deserialized content** — imported JSON is accepted only when deserialized object has non-null `Name` and non-null `DisplaySettings`.
- **Profile list sorted alphabetically** — profiles are sorted alphabetically rather than by internal ID.

### refactor — profile editor

- **`DisplayGroupingHelper` extracted to `DisplayGroupHelper.cs`** — ~~grouping logic was moved from `ProfileEditWindow` into standalone helper.~~ Transition was incomplete because `MainWindow` did not use the helper and `ProfileEditWindow` retained its own nested copy. *Resolved in [2.1.0](#2.1.0).*

### test — unit tests

- **Test suite — 41 → 200 tests** — expanded since the baseline in [v1.4.0](#v1.4.0) alongside display-engine rewrite, adding regression coverage for hotkey configuration, profile model, display settings, LUID parsing, SourceId normalization, clone topology, and in-memory profile-manager operations.
- **Existing tests updated for rewritten display engine** — clone-group topology, clone-group validation, and `DISPLAYCONFIG_PATH_SOURCE_INFO` bit-encoding coverage were updated to reflect new API boundaries: `EnableDisplays` consolidation into `ApplyDisplayTopology`, `ValidateCloneGroups` moving from `ProfileManager` to `DisplayConfigHelper`, and removal of `SourceModeInfoIdx` and `CloneGroupId` from the P/Invoke struct.

### misc — application and tooling

- **Reset Settings button removed** — existing function only disabled auto-start; deleting `Settings.json` provides a full reset and regeneration when needed.
- **Open folder** — uses `UseShellExecute = true` so custom file explorers and shell extensions are respected, rather than hardcoding `explorer.exe`.
- **`dev-build.ps1`** — uses `vswhere` for dynamic Visual Studio discovery and accepts `-Configuration` and `-Platform` parameters.
- **General cleanup** — comment density reduced, log messages revised for clarity, and miscellaneous code/XAML attributes cleanup.

---

<a id="v1.4.0"></a>
## [v1.4.0] - 2026-03-15 (Alpha)

_[PR #23](https://github.com/zac15987/DisplayProfileManager/pull/23) by [rvahilario](https://github.com/rvahilario)_

- Adapting [PR #14](https://github.com/zac15987/DisplayProfileManager/pull/14) by [jonathanasdf](https://github.com/jonathanasdf) — initial clone display support.

### feat — display engine

- ~~**`ValidateCloneGroups`** — validates that clone-group members share resolution, refresh rate, SourceId, and position before apply; warns on DPI mismatch.~~ *Retired in [2.1.0](#2.1.0).*
- ~~**`VerifyDisplayConfiguration`** — rewritten to verify enabled/disabled state and clone-group SourceId sharing after apply; it did not verify the requested position, resolution, refresh rate, or rotation.~~ *Retired in [2.2.0](#2.2.0) as checks were insufficient to establish that the failed layout submission had actually applied the requested layout.*
- **`GetLUIDFromString`** — reconstructs an adapter LUID from a 16-character hexadecimal string for adapter-ID mapping.
- **`DisplayGroupingHelper` ~~inner class~~** — groups displays in editor UI. *Extracted in [2.0.0](#2.0.0).*
- **Initial `SetDisplayConfig`-based apply** — further attempts to move toward atomic display configuration via `SetDisplayConfig`; separate post-calls for resolution and primary display were still required because of malformed path/mode construction. *Rewritten in [2.0.0](#2.0.0).*

### feat — CLI

- **Development CLI flag** — introduced `--dev` mode so external build scripts could launch a second instance alongside the running one for development.

### fix — clone groups

- **Clone group UI** — `ProfileEditWindow` gains **Clone** and **Break Clone** buttons, member-name stacking, and a link icon.
- **`SourceModeInfoIdx` setter** — `set => modeInfoIdx = value` previously overwrote the entire 32-bit field, including the lower 16 bits used for `CloneGroupId`. Reworked to store a plain index in the upper 16 bits only; Phase 2 sets `modeInfoIdx` directly.
- **Source mode iteration per `SourceId` group** — clone-group members now correctly share one source-mode entry. Previously, `EnableDisplays` consumed a mode entry per display rather than per unique `SourceId`, so the second display in a clone group could consume a non-existent mode entry.
- **Clone display disable loop removed** — redundant loop in topology application was disabling displays twice.
- **`CloneGroupId` getter** — simplified from `(modeInfoIdx << 16) >> 16` to `modeInfoIdx & 0xFFFF` as correctness-preserving refactor.
- **Clone group member positions synced in `ExecuteClone`** — secondary displays joining a clone group from a non-zero extended position were given mismatched coordinates, causing `SetDisplayConfig` to reject the configuration.
- ~~**`SetDisplayConfig` non-zero return treated as success when `VerifyDisplayConfiguration` confirms apply** — non-zero result was accepted when the post-apply verifier judged the resulting display topology to match the requested enabled/disabled and clone-group state.~~ *Retired in [2.2.0](#2.2.0) as the verification pass could not establish that the requested layout values, such as position, resolution, refresh rate, and rotation, had actually been applied.*

### test — unit tests

- **Test suite — 41 tests** — established first recorded test-suite baseline, with builder infrastructure and regression coverage for clone-group topology, `DISPLAYCONFIG_PATH_SOURCE_INFO` bit encoding, and clone-group validation.

> **Note:** `ApplyDisplayPosition` had been removed without restoring the desktop layout, clone creation for non-primary displays remained nonfunctional because `EnableDisplays` reassigned `SourceId`s sequentially without respecting clone groups, and `SDC_TOPOLOGY_SUPPLIED` had been removed from `SetDisplayConfigFlags` despite being required for proper clone-group topology application. Resolved in [2.0.0](#2.0.0).

---

<a id="v1.3.5"></a>
## [v1.3.5] - 2025-11-21 (Alpha)

_[PR #14](https://github.com/zac15987/DisplayProfileManager/pull/14) by [jonathanasdf](https://github.com/jonathanasdf)_

### feat — clone groups

- **Initial clone/mirror display support** — introduced clone-group topology handling.
- **`CloneGroupId` encoding** — stored in lower 16 bits of `modeInfoIdx`, with `SourceModeInfoIdx` in upper 16 bits.
- **`ResetModeAndSetCloneGroup()`** — invalidates source-mode index while setting clone group, as required for `SDC_TOPOLOGY_SUPPLIED`.
- **`DISPLAYCONFIG_PATH_SOURCE_MODE_IDX_INVALID` constant added** — required by clone-topology construction.
- **Clone group detection in `GetCurrentDisplaySettingsAsync`** — groups displays by `DeviceName + SourceId` and assigns `CloneGroupId` strings.
- **Phase 1 / Phase 2 apply pattern** — topology is submitted first with `SDC_TOPOLOGY_SUPPLIED` and null modes, followed by the full configuration with `SDC_USE_SUPPLIED_DISPLAY_CONFIG` and modes. *This removed the [v1.3.0](#v1.3.0) post-topology GDI mode-restore boundary that could fail on 90°/270° displays; the broader early supplied-config path still had separate correctness defects resolved in [2.0.0](#2.0.0).*

> **Note:** clone creation only succeeded when the primary display was part of a group because source-mode consumption iterated per display instead of per `SourceId`. `SourceModeInfoIdx` could overwrite the entire `modeInfoIdx` field, and HDR used the wrong target-ID form. Partially addressed in [v1.4.0](#v1.4.0) and later display-engine rewrites; base `TargetId`/live `RawTargetId` distinction was ultimately resolved in [2.0.0](#2.0.0).

---

<a id="v1.3.0"></a>
## [v1.3.0] - 2025-10-14

_[zac15987/DisplayProfileManager](https://github.com/zac15987/DisplayProfileManager/releases/tag/v1.3.0)_

- Incorporating [PR #8](https://github.com/zac15987/DisplayProfileManager/pull/8) by [jarandal](https://github.com/jarandal) — initial HDR and screen-rotation implementations.

### feat — display

- ~~**HDR support** — enable and disable HDR per display via `DisplayConfigSetDeviceInfo`.~~ *The profile passed a stripped base `TargetId` where the API required a live raw `TargetId`, producing `ERROR_INVALID_PARAMETER` (87). Resolved by live `RawTargetId` handling in [2.0.0](#2.0.0).*
- **Screen rotation per display** — 0°, 90°, 180°, 270°. *Capture/persistence and target orientation were implemented, while the subsequent GDI mode restore could fail on 90°/270° because quarter-turn orientations require width/height axes to be exchanged; 0°/180° preserve those axes and were not affected by this specific failure. That post-topology GDI restore was removed in [v1.3.5](#v1.3.5), and the display engine was later rewritten around supplied CCD layout in [2.0.0](#2.0.0).*
- ~~**Staged application mode** — applied settings in two phases with a configurable delay as a workaround for displays rejecting settings when waking from deep sleep.~~ *Fixed delay was non-deterministic and sat between active and inactive configuration steps, rather than after waking inactive displays. Removed in [2.0.0](#2.0.0).*
- ~~**Atomic `SetDisplayConfig`** — initial attempt at using `SetDisplayConfig` for display configuration.~~ *Separate post-calls for resolution and primary display still required due to malformed path and mode construction. Rewritten in [2.0.0](#2.0.0).*

---

<a id="v1.2.0"></a>
## [v1.2.0] - 2025-10-09

_[zac15987/DisplayProfileManager](https://github.com/zac15987/DisplayProfileManager/releases/tag/v1.2.0)_

### feat — monitor identification

- **EDID-based monitor identification** — ~~`ManufacturerName`, `ProductCodeID`, and `SerialNumberID` were read through `WmiMonitorID` and correlated with CCD display targets.~~ *`ManufacturerName` and `ProductCodeID` moved to CCD `DISPLAYCONFIG_TARGET_DEVICE_NAME` data and `WmiMonitorID` / `SerialNumberID` retired in [2.2.0](#2.2.0).*
- **Display position capture** — `(X, Y)` position is stored and restored per profile.
- **Monitor enable and disable per profile** — monitors disabled in a profile are explicitly detached on apply; ~~undefined monitors are repositioned to the rightmost position to prevent overlap.~~ *Reworked in [v1.3.5](#v1.3.5) to explicit display detachment.*
- ~~**Automatic rollback on topology failure** — captures the state before apply and restores it on `SetDisplayConfig` failure, with a user notification.~~ *Retired in [v1.3.5](#v1.3.5).*
- **Monitor identification overlay** — numbered overlays appear on each display for three seconds, triggered from the profile editor.
- **Profile duplication support in UI** — duplicate copies the profile and opens the new profile in the editor.
- **Dual auto-start modes** — Registry requires no administrator privileges; Task Scheduler provides a faster-starting administrative alternative after setup.
- **NLog 6.0.4 integration** — daily rotation and logging replace `Debug.WriteLine` calls. *`NLog.config` used `maxArchiveFiles="30"`; that setting capped only the archive subfolder and left daily log files in the root accumulating indefinitely. Replaced with `maxArchiveDays="30"` in [2.0.2](#2.0.2).*
- **Monitor capabilities stored in profiles** — resolutions, refresh rates, and DPI of detached monitors remain editable.
- **Per-device audio apply flags** — `ApplyPlaybackDevice` and `ApplyCaptureDevice` can be toggled independently.
- **Third-party library attribution** — attribution is added to the settings window.

### fix — display

- **EDID serial filtering** — monitors reporting serial `0` are skipped during EDID matching.
- **Undefined monitor positioning** — inactive entries are skipped when positioning undefined monitors.
- **Refresh rate dropdown fallback** — falls back to current rate when `GetAvailableRefreshRates` returns empty.
- **`SetWindowPos` for monitor-identification overlay positioning** — fixes WPF coordinate errors on secondary monitors with different DPI.

### refactor — display API

- **`QueryDisplayConfig` replaces legacy `ChangeDisplaySettings` API for reading display topology and state** — *legacy `ChangeDisplaySettings` API still used to set resolution. Removed in [v1.3.5](#v1.3.5).*
- **GDI retained where CCD has no equivalent** — `EnumDisplaySettings` remains responsible for enumerating supported resolutions and refresh rates because `QueryDisplayConfig` reports only currently used modes. `EnumDisplayDevices` remains responsible for GDI device names and interface paths used by other subsystems. `QueryDisplayConfig` handles display topology and current display state.
- **DPI scaling simplified** — uses stored adapter IDs directly.
- **Extensive cleanup** — obsolete WMI correlation, Levenshtein matching, registry fallbacks, and unused P/Invoke declarations are removed.
- ~~**`InitializeAudio()` called at application startup** — created a long-lived `CoreAudioController` that subscribed to WASAPI `IMMNotificationClient` for the session lifetime, generating sustained cross-process RPC traffic and kernel paged-pool token allocations while idle.~~ *Reworked in [2.0.2](#2.0.2).*

> **Note:** automatic topology-failure rollback was retired for two independent reasons. The topology path was substantially rewritten in [v1.3.5](#v1.3.5), [2.0.0](#2.0.0), and [2.2.0](#2.2.0), making the original failure case substantially less representative. Separately, the old rollback covered only the topology-stage `SetDisplayConfig` call and never protected the later layout-stage calls, so layout failures could still surface without restoring the previous display state.

---

<a id="v1.1.0"></a>
## [v1.1.0] - 2025-09-10

_[zac15987/DisplayProfileManager](https://github.com/zac15987/DisplayProfileManager/releases/tag/v1.1.0)_

### feat — hotkeys

- **Global hotkeys for profile switching** — `HotkeyConfig` per profile, `HotkeyEditorControl` for capture and editing, conflict detection, tray menu integration showing shortcuts, and notifications on hotkey-triggered switches.
- **Hotkeys disabled while editor is open** — disabled automatically when `ProfileEditWindow` is open and re-enabled when all edit windows are closed.
- **Hotkey visualization in main window profile list** — green when enabled, gray when disabled.

### feat — audio

- **Initial support for audio device switching per profile** — playback and capture device selection through AudioSwitcher, including Bluetooth devices. *Rewritten as direct COM-based audio handling in [2.0.3](#2.0.3).*
- **`AudioController` re-initialization** — refreshes device list.

### feat — application and packaging

- **`AboutHelper`** — centralizes version and settings-path management and adds community acknowledgments in Settings.
- **Semantic versioning with beta tag support** — via `AssemblyInformationalVersion`.
- **Inno Setup installer** — x64, x86, and ARM64.
- **Window resizing enabled** — available across application windows.
- **Tray settings access** — Settings can be opened from the tray icon.

### fix — audio

- **Bluetooth device naming** — fixes invalid WMI queries and cross-device name contamination through stricter filtering, GUID and MAC-based validation, and dual-layer caching.

### fix — application

- **Hotkey conflict detection uses `Key != None`** — accurate validation.
- **Single instance reliably restores foreground window** — uses thread input attachment and a dual activation strategy.

### refactor — application

- **Global hotkey toggle removed** — each profile controls its own hotkey active state.
- **Automatic update checking removed** — startup no longer performs automatic update checks. *Rebuilt in [2.2.0](#2.2.0).*
- **Version read from assembly** — no longer stored in settings.

---

<a id="v1.0.0"></a>
## [v1.0.0] - 2025-08-04

_[zac15987/DisplayProfileManager](https://github.com/zac15987/DisplayProfileManager/releases/tag/v1.0.0)_

### feat — application

- **Multi-monitor display profile management** — resolution, refresh rate, and DPI per display.
- **System tray integration** — dynamic context menu for quick profile switching.
- **Profile storage as individual JSON `.dpm` files** — in `%APPDATA%\DisplayProfileManager\Profiles\`.
- **Profile management** — add, edit, duplicate, delete, and ~~export~~ profiles. *Export was hidden in [2.0.0](#2.0.0).*
- **Light, Dark, and System themes** — WPF `ResourceDictionary` based, with dynamic switching and Windows theme detection. *Theme framework was substantially rewritten in [2.0.0](#2.0.0).*
- **Monitor-specific resolution and refresh-rate detection** — editor shows only supported values.
- **Readable monitor names** — WMI provides human-readable monitor names.
- **Primary display management** — profiles can select a primary display.
- **Auto-start with Windows** — Registry-based.
- **`--tray` CLI flag** — start minimized to system tray.
- **Close confirmation dialog** — with "Remember my choice".
- **Windows 11 Snap Layouts support** — via `WM_NCHITTEST`.
- **Custom native-style window chrome** — across all windows.
- **Single instance enforcement** — via a named mutex.
- **Print Screen detection** — pressing Print Screen opens the Snipping Tool. *Removed in [v1.2.0](#v1.2.0).*
- **Per-monitor DPI awareness (V2)** — declared in manifest.

> **Note:** display topology and mode application initially used legacy `ChangeDisplaySettings` API. Display-state reads moved to `QueryDisplayConfig` in [v1.2.0](#v1.2.0), and display mode application was later rebuilt around `SetDisplayConfig`. GDI remained where CCD had no equivalent: `EnumDisplaySettings` enumerates supported resolutions and refresh rates, while `EnumDisplayDevices` supplies device names and interface paths used by other subsystems. Both call types remain in use.
