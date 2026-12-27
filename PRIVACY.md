# Privacy Policy

This policy covers Display Profile Manager, its installer, DPM Shortcut Builder, and DPM Theme Builder.

Display Profile Manager has no account, telemetry, analytics, or advertising. Your profiles, settings, and logs stay on your PC. The developer does not collect, sell, or share any data.

## What Is Stored on Your PC

Your data is in `%AppData%\DisplayProfileManager`, in plain files you can read:

- **Profiles** — the name, description, icon, and hotkey you choose, and the settings the profile applies:
  - **Displays** — names, manufacturer and product codes, the serial number a display reports, layout, resolution, refresh rate, scaling, and color and variable refresh rate settings
  - **Wallpaper** — image and folder paths, colors, and slideshow settings
  - **Audio** — names and hardware identifiers of the selected playback and recording devices
  - **Mouse** — pointer, button, and scrolling settings
  - **Scripts** — file names and arguments
- **Scripts, themes, and icons** — the files you add
- **Shortcuts** — the scripts DPM Shortcut Builder makes, with the programs, arguments, and profiles they start
- **Settings** — your preferences and which profile is active
- **Logs** — what the application did and any errors. They can contain profile, device, and file names, file paths, and script arguments. Do not put passwords in script arguments.

If you turn on the matching options, Windows also stores a startup entry or task, Start Menu shortcuts, and a desktop right-click menu entry. The installer and the startup task setup use temporary files, which are deleted afterward.

## Network Connections

- **Update check** — asks GitHub for the latest release when the application starts and when you turn the option on. It is on by default; turn it off with **Check for updates on startup** in Settings. **Check now** in Settings asks once. Nothing is downloaded or installed.
- **Installer** — downloads the .NET Desktop Runtime from Microsoft if it is needed and missing.
- **DPM Theme Builder** — loads color schemes from GitHub. If you enter a GitHub token, it is sent only to GitHub and is not saved.

These requests contain no profile, device, or settings data. As with any web request, GitHub and Microsoft receive your IP address and the name of the requesting application. See the [GitHub](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement) and [Microsoft](https://privacy.microsoft.com/en-us/privacystatement) privacy statements.

Links open in your browser. Scripts you add run as their own programs, and this policy does not cover what they do.

## Keeping and Deleting Data

- Logs older than 30 days are deleted automatically. Display event logs, which are written only if you turn them on for troubleshooting, are deleted after 7 days. The logging component's own file, `nlog-internal.log`, stays until you delete it.
- Profiles, settings, and files you add stay until you delete them.
- Turning off a Windows option above removes its startup entry or task, shortcuts, or menu entry.
- Uninstalling removes the application and those Windows entries, unless another installation of it remains on the PC. It keeps `%AppData%\DisplayProfileManager`, so that your profiles are still there if you install it again. Delete that folder to remove everything. **Open Folder** in the main window opens it.

## Bug Reports

Nothing is reported automatically. If you attach a log or profile to a [GitHub issue](https://github.com/exytral/DisplayProfileManager/issues), it becomes public. Remove personal details first.

## Changes and Questions

Changes to this policy are published in this file, and its history is on GitHub. For questions, open a [GitHub issue](https://github.com/exytral/DisplayProfileManager/issues).
