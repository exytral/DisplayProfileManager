# Creating and Managing Profiles

Profiles store display settings such as monitor layout, resolution, refresh rate, variable refresh rate, rotation, HDR/WCG state, and DPI scaling. A profile can also store wallpaper, audio, mouse, scripts, and a global hotkey.

---

## Creating a profile

New profiles open with the current live display configuration already loaded. Click **"Create"** in the main window, adjust the settings, give the profile a name, and click **"Save"**.

**"Load"** recaptures the current display configuration into an existing editor session.

**Duplicating a profile** — select a profile in the main window, click **"Duplicate"**, then adjust the copy before saving.

For example configurations, see the [synthetic Desk Setup and TV Setup references](../demo/README.md). They can be loaded using **Open Folder** → **Profiles** with the [copying precautions](../demo/README.md#load-samples-through-file-management), or adapted through **Create/Edit**.

![Main Window Details](../img/main-window-details.png)

The selected-profile Details panel includes a read-only saved-layout preview projected from the profile's stored display settings. The preview renders the stored coordinates and dimensions literally, so saved coordinate gaps remain visible even when Windows later normalizes the applied layout differently. The application does not reflow or repair the profile geometry for preview presentation.

---

## Per-monitor settings

The profile editor shows one panel per detected monitor under **Displays**. Each panel can expose:

- **Enable** — include or exclude the monitor from the profile
- **Primary** — designate the primary display
- **HDR** — desired HDR state on HDR-capable displays
- **WCG** — desired Wide Color Gamut state where supported; on eligible SDR displays this uses Windows Auto Color Management
- **Resolution** — width × height
- **Refresh Rate** — desired refresh rate in Hz
- **Rotation** — Not Applied, 0°, 90°, 180°, or 270°
- **DPI** — desired Windows scaling percentage
- **SDR/HDR Color** — ICC/ICM color profile association
- **FreeSync** — whether AMD FreeSync is on for the display
- **G-SYNC** — whether NVIDIA G-SYNC may be used on the monitor model

> See [Variable refresh rate](#variable-refresh-rate) for the FreeSync and G-SYNC choices.

Click **"Identify"** to briefly overlay each physical monitor with its number.

Click **"Load"** to replace the current editor display settings with the live display configuration.

![Profile Editor](../img/profile-editor.png)

---

## Mirror/clone display configuration

To mirror two displays, use the **"Clone"** control on a display and select another display. The initiating monitor becomes the clone source and supplies the shared clone configuration.

The grouped displays share the relevant display controls. The source is labeled **(Source)** and the attached display **(Clone)**. **"Break Clone"** splits the group again.

When a clone is broken, attached members restore their saved pre-clone display state. If saved pre-clone state is unavailable, the attached member uses the fallback restoration behavior.

Clone groups can coexist with independent extended displays in the same profile.

---

## Variable refresh rate

Variable refresh rate lets a display follow the frame rate of a game or video. The controls are in the **Displays** section and appear when your hardware supports them or the profile already stores a choice.

| Control                    | Location            | Choices                                         |
| -------------------------- | ------------------- | ----------------------------------------------- |
| **FreeSync** (AMD)         | Each display        | Skip, Off, or On                                |
| **G-SYNC** (NVIDIA)        | Each display        | Skip, Disallow, or Allow                        |
| **Global G-SYNC** (NVIDIA) | **Displays** header | Skip, Off, Fullscreen, or Fullscreen + Windowed |

On a display's checkbox, a check means **On** or **Allow**, an empty box means **Off** or **Disallow**, and a dash means **Skip**. **Skip** leaves the current setting unchanged.

FreeSync has its own switch for each display. NVIDIA has one main switch for the whole PC, and each monitor model is then allowed or not allowed to use it. A display's **G-SYNC** choice therefore has no effect while G-SYNC is off.

- Identical monitors share one **G-SYNC** choice. If a profile allows one and disallows the other, both are skipped with a warning.
- NVIDIA's instructions ask for the G-SYNC display to be the primary display. Display Profile Manager does not check this.
- **Global G-SYNC** stays in effect until another profile or the NVIDIA Control Panel changes it.
- Cloned displays keep their **G-SYNC** choices. Break the clone to change them.
- FreeSync is not available in the ARM64 edition. When two displays cannot be told apart, their FreeSync choices are skipped with a warning.

Displays can go dark for a moment when these settings change. If the graphics driver refuses a change, the rest of the profile is still applied and a **Variable Refresh Rate** warning is shown. Applications that are already running may need to restart to pick up the change.

---

## Wallpaper

When **Enable Wallpaper** is active, the profile applies its saved Windows wallpaper state.

| Mode            | Stored state                                                          |
| --------------- | --------------------------------------------------------------------- |
| **Solid Color** | Background color                                                      |
| **Picture**     | Per-monitor image path, background color, and fitment                 |
| **Slideshow**   | Background color, fitment, interval, shuffle state, and source folder |
| **Spotlight**   | Desktop Spotlight-enabled state                                       |

The profile editor shows a wallpaper preview and provides mode-specific controls. **Solid Color** and **Picture** include a color picker, while **Picture** also provides fitment options. **Slideshow** restores its saved background color and provides fitment, interval, shuffle/order, and source-folder controls. **Spotlight** provides a preview only and is restored with Fill presentation; online Spotlight image delivery remains owned by Windows.

## Audio

When **Enable Audio** is active, the profile applies its configured playback and recording devices. Each playback or recording row has an **Apply** setting that controls whether that endpoint changes when the profile runs.

Windows can give a device a new ID, for example after you move it to another USB port. The profile then looks for the device again:

1. The name must match. A number that Windows adds, such as `2-`, is ignored. The number in front of a monitor's name is ignored only when it is the same monitor.
2. The same physical device is used first, then the same model.
3. If nothing fits, or several devices do, the default device does not change. The notification shows the saved device as **not connected, skipped**. If Windows cannot read every device, no other device is tried and an **Audio** warning is shown.

The profile keeps its saved device until you open and save it, which stores the new ID. A device you renamed in Windows may need to be chosen again after its ID changes.

The dropdowns list connected devices. A saved device that is not connected stays selected and is shown as **Unavailable**.

---

## Mouse

When **Enable Mouse** is active, the profile applies each checked mouse setting. Unchecked settings are left unchanged.

Pointer speed, scrolling, and double-click speed each have a slider and a box you can type in. Moving the slider updates the box, and typing a number moves the slider. A number outside the range Windows supports is pulled into range when you press Enter or leave the box. Changing either one checks the setting.

| Setting                | Values                                                                    |
| ---------------------- | ------------------------------------------------------------------------- |
| **Pointer Speed**      | 1 (slowest) to 20 (fastest); 10 is the Windows default                    |
| **Vertical Scroll**    | 1 to 100 lines per wheel notch                                            |
| **Horizontal Scroll**  | 1 to 100 characters per horizontal wheel notch                            |
| **Double-Click Speed** | 200 to 900 ms between clicks; 500 is the Windows default                  |
| **Pointer Precision**  | On or Off (Windows mouse acceleration)                                    |
| **Primary Button**     | Left or Right                                                             |
| **Mouse Trails**       | Off or 2–7. Loading an existing value of 8–16 keeps that value available. |

**Load** fills available, supported values from the current Windows mouse settings without changing which settings are checked. Unavailable or unsupported values are kept as they were and listed in the editor status. New profiles start from the current Windows values with every setting unchecked. The settings are the per-user values from the Windows Mouse control panel and apply to every connected mouse.

---

## Scripts

When **Enable Scripts** is active, the profile runs its enabled scripts after the display, wallpaper, audio, and mouse stages. Imported scripts are copied into the application-managed Scripts folder.

Each script has its own enable checkbox. Disabling a row keeps the script, its file, and its arguments in the profile but skips that script during apply.

The **"Enable"** toggle in the Scripts section header controls whether the script section runs at all. Disabling the section does not remove its stored scripts.

> See [Scripts](./scripts.md) for supported file types, arguments, and examples.

---

## Global hotkeys

Assign or clear a system-wide hotkey from a profile in the profile editor. Configured hotkeys are listed under [Settings → Global Hotkeys](./settings.md#global-hotkeys).

Caps Lock, Num Lock, and Scroll Lock can be bound as the main key (with or without modifiers) only when **Allow lock keys as hotkeys** is enabled under [Settings → Global Hotkeys](./settings.md#global-hotkeys). If that setting is later turned off, existing lock-key bindings stay saved in the profile, are not active, and appear as unavailable until the setting is re-enabled. Using a lock key as a shortcut may also change its normal lock state.

---

## Profile icons

Each profile can have a custom `.ico` icon. Imported icons are copied into the application's Icons folder and can be selected from the profile editor.

Click **"Clear"** to remove the icon assignment without deleting the underlying imported icon file.

---

## Applying a profile

A profile can be applied from several places:

- the **Apply** button on a profile card;
- double-clicking an unselected profile card;
- the system tray menu;
- the desktop context menu when the shell extension is enabled;
- a configured global hotkey;
- the Quick Switch overlay;
- a managed Start Menu profile shortcut when that integration is enabled;
- the command line.

Double-clicking an already selected profile opens the profile editor.

> See [CLI Reference](./cli.md) for command-line application.

---

## Profile files

Profiles are stored as `.dpm` files.

Profiles contain display identity information and are therefore hardware-specific. A profile from another machine can load, but it may not map cleanly to the current displays.

The application uses stored target and EDID identity information when resolving displays. A display that has moved to another output can still be matched through its panel identity when available. During profile application, display availability is evaluated separately from the active-path state so that a temporarily missing active path does not automatically mean the display is physically disconnected.

Profile files are stored at:

```text
%AppData%\DisplayProfileManager\Profiles\
```
