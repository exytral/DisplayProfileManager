using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Input;

using DisplayProfileManager.Hotkeys.Models;
using DpmKeyConverter = DisplayProfileManager.Hotkeys.Interop.KeyConverter;

namespace DisplayProfileManager.UI.Windows
{
    internal sealed record QuickSwitchKeycap(string Label, bool IsWindowsModifier);

    internal static class QuickSwitchHotkeyPresentation
    {
        internal static IReadOnlyList<QuickSwitchKeycap> Build(HotkeyConfig hotkey)
        {
            if (hotkey == null || hotkey.Key == Key.None)
            {
                return [];
            }

            var keycaps = new List<QuickSwitchKeycap>();
            if ((hotkey.ModifierKeys & ModifierKeys.Control) == ModifierKeys.Control)
                keycaps.Add(new QuickSwitchKeycap("Ctrl", false));
            if ((hotkey.ModifierKeys & ModifierKeys.Alt) == ModifierKeys.Alt)
                keycaps.Add(new QuickSwitchKeycap("Alt", false));
            if ((hotkey.ModifierKeys & ModifierKeys.Shift) == ModifierKeys.Shift)
                keycaps.Add(new QuickSwitchKeycap("Shift", false));
            if ((hotkey.ModifierKeys & ModifierKeys.Windows) == ModifierKeys.Windows)
                keycaps.Add(new QuickSwitchKeycap("Windows", true));

            keycaps.Add(new QuickSwitchKeycap(DpmKeyConverter.GetDisplayName(hotkey.Key), false));
            return new ReadOnlyCollection<QuickSwitchKeycap>(keycaps);
        }
    }
}
