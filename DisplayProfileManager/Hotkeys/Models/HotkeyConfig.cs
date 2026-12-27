using System;
using System.Windows.Input;

using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace DisplayProfileManager.Hotkeys.Models
{
    public class HotkeyConfig : IEquatable<HotkeyConfig>
    {
        [JsonConverter(typeof(StringEnumConverter))]
        public Key Key { get; set; }
        [JsonConverter(typeof(StringEnumConverter))]
        public ModifierKeys ModifierKeys { get; set; }

        public bool IsEnabled { get; set; }

        public HotkeyConfig()
        {
            Key = Key.None;
            ModifierKeys = ModifierKeys.None;
            IsEnabled = false;
        }

        public HotkeyConfig(Key key, ModifierKeys modifiers, bool isEnabled = true)
        {
            Key = key;
            ModifierKeys = modifiers;
            IsEnabled = isEnabled;
        }

        public bool IsValid() => Key != Key.None && Key != Key.LeftAlt && Key != Key.RightAlt && Key != Key.LeftCtrl && Key != Key.RightCtrl && Key != Key.LeftShift && Key != Key.RightShift && Key != Key.LWin && Key != Key.RWin && Key != Key.System;

        public bool Equals(HotkeyConfig other)
        {
            if (other == null)
            {
                return false;
            }

            return Key == other.Key && ModifierKeys == other.ModifierKeys;
        }

        public override bool Equals(object obj) => obj is HotkeyConfig other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Key, ModifierKeys);

        public HotkeyConfig Clone()
        {
            return new HotkeyConfig
            {
                Key = Key,
                ModifierKeys = ModifierKeys,
                IsEnabled = IsEnabled
            };
        }

        public override string ToString()
        {
            if (Key == Key.None)
            {
                return string.Empty;
            }

            var parts = new System.Collections.Generic.List<string>();
            if ((ModifierKeys & ModifierKeys.Control) == ModifierKeys.Control)
                parts.Add("Ctrl");
            if ((ModifierKeys & ModifierKeys.Alt) == ModifierKeys.Alt)
                parts.Add("Alt");
            if ((ModifierKeys & ModifierKeys.Shift) == ModifierKeys.Shift)
                parts.Add("Shift");
            if ((ModifierKeys & ModifierKeys.Windows) == ModifierKeys.Windows)
                parts.Add("Win");

            parts.Add(Interop.KeyConverter.GetDisplayName(Key));

            return string.Join(" + ", parts);
        }
    }
}
