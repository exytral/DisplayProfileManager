# Variable Refresh Rate Engineering Reference

This document explains how Display Profile Manager changes AMD FreeSync and NVIDIA G-SYNC, and why each step exists. [DISPLAY-CONFIGURATION.md](./DISPLAY-CONFIGURATION.md) defines where this stage sits in a profile switch. [ARCHITECTURE.md](./ARCHITECTURE.md) lists the classes that own it.

## AMD FreeSync

`DisplayProfileManager.AmdVrr` is a native C++ DLL that calls AMD's driver through the ADLX SDK. It builds for x64 and x86 and writes `AmdVrr.dll` beside the application. Use `dev-build.ps1 -Platform x64` or `-Platform x86`, or build the solution with `/p:Platform=x64` or `/p:Platform=x86`; ARM64, Any CPU, and application-only builds leave it out. AMD publishes no ARM64 Windows driver, so there is no ARM64 runtime to call. Each build runs `Fetch-Sdk.ps1`, which downloads the SDK at a pinned commit and stops if its SHA-256 differs. The first build needs network access. Later builds reuse the downloaded archive. `ABI.md` documents the C interface.

The application runs without the module; FreeSync controls then stay hidden unless a profile already has a saved choice.

FreeSync is set for each display. `AmdVrrBackend` matches the maker, product, serial number when there is one, and name. A display is skipped when two match. If any active display's identity cannot be read, no FreeSync choice is written and the stage reports a failure. The match is made again before every write, and every accepted choice is checked again at the end, because each change can alter the state of another display.

## NVIDIA G-SYNC

### Driver settings

The G-SYNC switch in NVIDIA Control Panel covers five settings in the global driver profile. `GsyncPlan` changes them together:

| Setting                 | Off | Fullscreen only | Fullscreen and windowed |
| ----------------------- | --- | --------------- | ----------------------- |
| `VRR_MODE`              | 0   | 1               | 2                       |
| `VRR_APP_OVERRIDE`      | 4   | 0               | 0                       |
| `VRRFEATUREINDICATOR`   | 0   | 1               | 1                       |
| `VRRREQUESTSTATE`       | 0   | 1               | 2                       |
| `REFRESH_RATE_OVERRIDE` | 0   | 1               | 1                       |

Switching between the two on modes keeps the user's values for `VRR_APP_OVERRIDE`, `VRRFEATUREINDICATOR`, and `REFRESH_RATE_OVERRIDE`.

The settings are saved in three groups: the mode and application override, then the feature indicator after the displays return, then the request state and preferred refresh rate.

### Driver interface

NVAPI exports one function, `nvapi_QueryInterface`, and returns every other function by its interface ID. The structures in `NvApiNative` are read and written by offset.

G-SYNC counts as unavailable only when at least one display answered and every answer was no. A missing answer counts as available, because an older driver may not support the question.

### Displays and models

- Turning G-SYNC on or off disconnects and reconnects NVIDIA displays. The waits follow that removal and return.
- A reconnect can give a display a new NVIDIA ID without changing the Windows topology, so IDs are read again before each write and before the final check.
- The driver reports whether each display can use G-SYNC, and that answer decides what is written. [NVIDIA's instructions](https://www.nvidia.com/content/Control-Panel-Help/vLatest/en-us/mergedProjects/Display/To_use_variable_refresh_rates.htm) also ask for the G-SYNC display to be the primary display. That is not checked, and the layout stage sets the primary display only after this stage. Whether a driver refuses a display that is not primary has not been tested.
- Displays of the same model share one Allow choice. A model counts as allowed when every capable display of that model allows G-SYNC.
- If a capable display or a cloned display cannot be read, no model choice is written and the stage reports a failure, because a shared choice could reach that display.

### HDMI redraw

After G-SYNC is turned on or off, `RedrawDisplays` applies the current display configuration once more when an NVIDIA display uses HDMI. The resolution and refresh rate stay the same. The purpose is to make the driver set up the HDMI link again.

**Why HDMI needs it:**

1. HDMI 2.1 can send video over a Fixed Rate Link (FRL), which runs at one of several rates. DisplayPort does not use FRL.
2. The graphics driver chooses the rate for a display mode and trains the link at that rate when the mode is set.
3. Turning G-SYNC on or off makes the driver reconnect the display, but Windows does not set the mode again. The link can come back at a lower rate than the mode would get.
4. The picture looks normal at the lower rate. When a program later makes Windows set the mode, the link can be trained again at the higher rate, and the screen blinks.
5. Setting the mode during the switch moves that blink to a moment when the screen already goes dark.

Windows normally skips a mode that is already active. `SDC_NO_OPTIMIZATION` forces it down to the driver.

**What is certain:** step 1 is part of HDMI 2.1. Step 2 is how NVIDIA's open driver for Linux works, where [`hdmiQueryFRLConfigC671`](https://github.com/NVIDIA/open-gpu-kernel-modules/blob/620.85.02/src/common/modeset/hdmipacket/nvhdmipkt_C671.c) chooses the rate and [`nvHdmiFrlSetConfig`](https://github.com/NVIDIA/open-gpu-kernel-modules/blob/620.85.02/src/nvidia-modeset/src/nvkms-hdmi.c) trains the link. The flag is described in [`SetDisplayConfig`](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setdisplayconfig). Steps 3 to 5 were measured on Windows with one HDMI 2.1 display at 4K 120 Hz on an RTX 5090, with the link rate read from the display's registers. Without a redraw, the link stayed at FRL rate 4 through four on and off switches, then went to rate 5 with a blink when another program started. With a redraw, it was at rate 5 the whole time and that blink did not appear. Without a redraw, the blink did not happen every time. The cause of the lower rate is not known: the Linux driver also trains the link when a display connects, and the Windows driver is closed.

**Limits:**

- Without an NVIDIA display on HDMI there is no redraw and no extra reset.
- `SDC_NO_OPTIMIZATION` has no choice of display, so the redraw resets every active display. Leaving a display out of the supplied configuration would turn it off.
- `ChangeDisplaySettingsEx` can name one display, but it did not force a redraw in a test. On an RTX 3080 with one HDMI and one DisplayPort display (Windows build 26300), setting the HDMI display to its current mode with `CDS_RESET` returned success three times without interrupting the signal. The redraw with `SDC_NO_OPTIMIZATION` interrupted both displays for about a quarter of a second each time.
- Windows reports the connector but not the link type, so HDMI displays without FRL are redrawn too.
- A display that returned at a lower refresh rate is restored instead. That also sets the mode, so there is no second redraw.
- If the redraw is refused or the time limit has passed, the G-SYNC change is kept and a warning is logged, because the display mode is already correct.
- FreeSync and per-model G-SYNC changes do not redraw. The lower rate is known only after a global on or off change.

## Recovery

Both backends share `VrrRecoveryBackend`. A driver change can bring a display back at a lower refresh rate, so the backend keeps a snapshot from before the change and restores it only when the topology still matches.

After the displays return, a time limit of 2.5 seconds starts:

- **Restoring a display mode** is allowed only inside the limit and only on a matching topology.
- **Saving driver settings** after the return needs a snapshot with a matching topology. The limit is checked when each group starts and again right before the save, because preparing the save can use up the time. Once the limit has passed, a new snapshot must show the same topology and no lower refresh rate.
- **A refused save** discards the prepared settings. Nothing is written to undo earlier groups.
- **The first group** is saved before the displays disconnect, so the limit does not cover it. Switching between the two on modes does not reconnect displays and has no limit.
- **A driver call that has started** cannot be interrupted, so the refresh rate is always checked at the end, even after the limit.

The wait for displays to return has its own limits. The backend waits up to 500 ms for a display to disconnect. If none does, it waits 1.5 seconds and goes on. If one does, it waits up to 4 seconds for it to return, and a failed query does not restart that wait. It then lets the display settle for 600 ms.
