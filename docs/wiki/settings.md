# Settings

Open Settings from the **"Settings"** button in the main window or in the system tray menu.

![Settings](../img/settings.png)

---

## Theme

Select a theme from the dropdown. The change applies immediately.

The built-in theme options are **Light**, **Dark**, **Black**, and **System**. System follows the Windows light/dark setting, and the packaged visual themes use the Windows accent color.

> See [Themes](./themes.md) for custom theme files and DPM Theme Builder.

---

## Start with Windows

Enable **"Start with Windows"** to launch Display Profile Manager automatically when you sign in. **"Start in system tray when Windows starts"** and the auto-start method can be chosen while it is off, and take effect when it is turned on.

**Auto-Start Method** offers two modes:

- **Standard (No admin required)** — uses the per-user Registry startup entry.
- **Quick Launch (One-time admin for setup)** — uses Task Scheduler and requires administrator approval during setup, which starts when **"Start with Windows"** is turned on, or right away if it is already on.

When an elevated Task Scheduler operation is canceled, Settings restores the previous auto-start state and shows a warning. Other failures show an error and restore the previous state.

---

## App Startup

Configure actions that occur when Display Profile Manager launches.

- **Check for updates on startup** — enabled by default with an explicit opt-out. When enabled, Display Profile Manager checks GitHub for a newer release immediately and at startup. Newer releases are shown in the status bar, About section, and Windows notifications after the three-day age threshold.
- **Apply startup profile on launch** — apply a selected profile when Display Profile Manager starts.

Update checking is not continuously polled. Display Profile Manager checks release metadata only; it does not download, install, or execute updates.

---

## Window Behavior

### Closing the app

- **"Minimize to system tray"** — keep Display Profile Manager running in the background.
- **"Exit application"** — shut Display Profile Manager down immediately.
- **"Remember my choice"** — suppress the close prompt and always use the selected behavior.

### Notifications

- **"Show notifications when profiles are applied"** — control tray/Windows notifications for supported profile-apply entry points.

### Integration

- **"Add profile switcher to desktop right-click menu"** — register the native shell extension as a per-user integration. The extension applies profiles through the `--headless` command path.
- **"Manage Start Menu profile shortcuts"** — keep application-managed profile shortcuts synchronized in the Start Menu. Shortcut launches use stable profile identity, so renaming a profile does not break its managed shortcut.

---

## Display Recovery

When a profile's display setup cannot be applied, the switch stops and the rest of the profile is skipped. If a display the profile turns on is not connected, nothing is changed at all. These settings control what happens after any other display failure. By default, rollback is on and reapplies the previous profile.

- **Roll back if the display configuration fails** — perform recovery after a failed display stage.
- **Reapply the previous profile** — use the previously active profile when one exists; otherwise fall back to the pre-apply display snapshot. Its wallpaper, audio, mouse settings, and scripts run only if its displays apply.
- **Restore the pre-apply display snapshot** — use the pre-apply snapshot directly. Snapshot rollback restores display state only and does not leave a profile marked active.

---

## Global Hotkeys

- **Allow lock keys as hotkeys** — off by default. When enabled, Caps Lock, Num Lock, and Scroll Lock can be assigned as the main key (with or without modifiers) in profile hotkeys and Quick Switch. Using a lock key as a shortcut may also change its normal lock state. Turning this option off keeps any stored lock-key bindings saved, skips registering them, and shows them as unavailable until the option is turned back on. They can still be replaced with another key.

Quick Switch controls follow in this Settings section:

- **"Enable Quick Switch profile switcher overlay"** — enable or disable the compact profile switcher overlay.
- **"Quick Switch hotkey"** — configure the global hotkey that opens Quick Switch.
- **"Use active monitor"** — enabled by default. When active-monitor targeting is enabled, **"Mouse position"** is the default source and **"Window focus"** is the alternate source. When **"Use active monitor"** is off, Quick Switch opens on the primary monitor. **"Mouse position"** and **"Window focus"** never fall back to each other; if the enabled active source cannot resolve a monitor, Quick Switch falls back only to the primary monitor.
- **"Configured Hotkeys"** — read-only list of configured profile hotkeys and their current enabled state. Edit a profile in the Profile Editor to add or change its hotkey.

---

## About

Shows the current application version, a **Check now** button, the settings-file path, dependency metadata, and contributors. Clicking **Check now** checks GitHub for a newer release even when **Check for updates on startup** is turned off and displays the result inline without showing a tray notification. A release less than three days old is shown with the days left in its cooldown and a link to it; waiting is recommended.
