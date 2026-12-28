# Interface guidelines

## Add a setting

Put each control next to the choice it affects. Keep machine-wide options in Settings and saved choices in the profile editor. Explicitly label global, model-wide, and per-display effects.

Default new settings to leaving the system unchanged. Keep an existing choice visible when hardware becomes unavailable so the user can clear it. Loading values fills the editor. Only applying the profile should change the system. Show the enabled choices in Details in editor order.

## Layout and interaction

Put a short Title Case label above each control and place related controls side by side on the shared column grid. Size a control to its values. `ControlHeight` in `Base.xaml` sets the height of buttons, dropdowns, text boxes, and segmented buttons in every window; set no height on the control itself. A button beside a label uses a `Small` button style. Show a unit inside its box. Group dropdowns and typed values so each row fills the section. Use a three-state checkbox for an on, off, or unchanged choice, with a dash for unchanged. Use a slider for a number in a fixed range, beside a value box (`ValueBoxBorderStyle` around a borderless TextBox and an optional unit) where the number can be typed. Use a segmented button (`SegmentedButtonStyle` with `SegmentStyle`) for a few fixed choices with short labels that fit in one row, and set `BorderThickness="0"` on its first segment, which has no line before it. Turn on `SegmentSlideBehavior.IsEnabled` on the button. Use a dropdown for longer or changing lists. Keep radio buttons for choices nested under another option or needing their own description. Keep explanations in tooltips.

Use existing theme resources for backgrounds, foregrounds, accents, and focus. Test custom accents in addition to Light, Dark, and Black. Selected rows must keep readable text without overpowering the primary action. Pressed buttons keep their text size and position.

Keep keyboard traversal in visual order, provide accessible names, and show focus. Give repeated controls distinct labels, including when only one clone member is visible. Wrap long names or move controls to a second row before reducing text size. Check minimum window size, keyboard-only use, and 100%, 150%, and 200% scaling.

## Dimming

- **Soft dim** — the choice has no effect now, because the switch above it is off, and changing it only saves the value. It stays editable. Set `UiOpacity.Inactive` and leave the control enabled. Ask for any approval when the switch is turned on, not when the choice is changed. A switch that is itself off or unchanged can have the same look.
- **Hard dim** — there is nothing for the control to act on, or another choice sets its value. Disable it, so that the mouse and the keyboard both skip it. Where the disabled style alone does not make it fainter than a soft dim, lower its opacity too. When both dims fit, use the hard one.
- **Faint but editable** — the profile editor uses `UiOpacity.Blocked` on an enabled control in three cases: a value whose own checkbox is off, a section switch with nothing turned on under it, and a choice for hardware that is missing, so that it can still be cleared. These cases override a hard dim.
- **Several switches off** — dim a control once. Do not multiply opacities through nested panels.

## Feedback

Explain a system-wide effect or lock-state change in the control's tooltip. Do not add permanent help text for it. Keep unavailable devices separate from refused writes in the warning summary. Disable a pending action until it finishes. Report the result next to the action and retain the user's input when an operation fails.

## Review

Compare a new profile, a saved selection, disabled controls, missing hardware, and a failed action. Check that the same label and scope appear in the editor, Details, help, and keyboard navigation. See [source style](SOURCE.md) for XAML organization.
