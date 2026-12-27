using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Vrr.Models;

namespace DisplayProfileManager.Vrr.Nvidia
{
    internal static class GsyncPlan
    {
        internal const int ApplicationMode = 0;
        internal const int ApplicationState = 1;
        internal const int GlobalFeature = 2;
        internal const int GlobalMode = 3;
        internal const int PreferredRefresh = 4;
        internal const int SettingCount = 5;

        // VRR_MODE, VRR_APP_OVERRIDE, VRRFEATUREINDICATOR, VRRREQUESTSTATE, REFRESH_RATE_OVERRIDE
        internal static readonly uint[] SettingIds = [0x1194F158, 0x10A879CF, 0x1094F157, 0x1094F1F7, 0x0064B541];
        internal static readonly uint[] SettingDefaults = [1, 0, 1, 1, 0];

        internal static readonly int[][] SaveGroups = [[ApplicationMode, ApplicationState], [GlobalFeature], [PreferredRefresh, GlobalMode]];

        internal static bool IsOn(VrrMode mode) => mode is VrrMode.On or VrrMode.OnFullscreenOnly;

        internal static VrrMode? Decode(uint applicationMode)
        {
            return applicationMode switch
            {
                0 => VrrMode.Off,
                1 => VrrMode.OnFullscreenOnly,
                2 => VrrMode.On,
                _ => null
            };
        }

        internal static uint[] MakeTarget(VrrMode target, uint[] current)
        {
            ArgumentNullException.ThrowIfNull(current);
            if (current.Length != SettingCount) throw new ArgumentException($"Expected {SettingCount} values", nameof(current));

            uint mode = target switch
            {
                VrrMode.Off => 0u,
                VrrMode.OnFullscreenOnly => 1u,
                VrrMode.On => 2u,
                _ => throw new ArgumentOutOfRangeException(nameof(target), target, "Unsupported VRR mode")
            };
            bool on = IsOn(target);
            uint[] plan = [mode, on ? 0u : 4u, on ? 1u : 0u, mode, on ? 1u : 0u];

            if (on && Decode(current[ApplicationMode]) is VrrMode currentMode && IsOn(currentMode))
            {
                plan[ApplicationState] = current[ApplicationState];
                plan[GlobalFeature] = current[GlobalFeature];
                plan[PreferredRefresh] = current[PreferredRefresh];
            }

            return plan;
        }

        internal static bool IsOnOffChange(uint[] current, uint[] target)
        {
            var targetMode = Decode(target[ApplicationMode]);
            if (!targetMode.HasValue)
            {
                return false;
            }

            var currentMode = Decode(current[ApplicationMode]);
            return !currentMode.HasValue || IsOn(currentMode.Value) != IsOn(targetMode.Value);
        }

        internal static bool HasCapableDisplay(IReadOnlyCollection<bool?> displays)
        {
            ArgumentNullException.ThrowIfNull(displays);
            return displays.Count == 0 || displays.Any(d => d != false);
        }

        internal static bool SameValues(uint[] a, uint[] b) => a.SequenceEqual(b);

        internal readonly record struct EdidModelKey(ushort Manufacturer, ushort Product)
        {
            public override string ToString() => FormatProfileName(this);
        }

        internal static bool TryEncodeEdidManufacturer(string manufacturerName, out ushort edidManufactureId)
        {
            edidManufactureId = 0;
            if (string.IsNullOrWhiteSpace(manufacturerName) || manufacturerName.Length != 3)
            {
                return false;
            }

            int packed = 0;
            for (int i = 0; i < 3; i++)
            {
                char ch = char.ToUpperInvariant(manufacturerName[i]);
                if (ch is < 'A' or > 'Z')
                {
                    return false;
                }

                packed = (packed << 5) | (ch - 'A' + 1);
            }

            edidManufactureId = (ushort)((packed >> 8) | (packed << 8));
            return true;
        }

        internal static bool TryCreateModelKey(string manufacturerName, string productCodeId, out EdidModelKey key)
        {
            key = default;
            if (!TryEncodeEdidManufacturer(manufacturerName, out ushort manufacturer) || string.IsNullOrWhiteSpace(productCodeId))
            {
                return false;
            }

            ReadOnlySpan<char> hex = productCodeId.AsSpan().Trim();
            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                hex = hex[2..];

            if (hex.IsEmpty || !ushort.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort product))
            {
                return false;
            }

            key = new EdidModelKey(manufacturer, product);
            return true;
        }

        internal static string FormatProfileName(EdidModelKey model) => $"0x{model.Manufacturer:X4}:0x{model.Product:X4}";

        internal static string FormatApplicationName(EdidModelKey model) => FormatProfileName(model).ToLowerInvariant();

        internal static void ReconcileModelChoices(
            IReadOnlyList<DisplaySetting> displaySettings,
            out List<(EdidModelKey Model, bool Allow)> choices,
            out List<EdidModelKey> conflicts,
            out List<string> unidentifiable)
        {
            choices = [];
            conflicts = [];
            unidentifiable = [];
            if (displaySettings == null || displaySettings.Count == 0) return;

            var byModel = new Dictionary<EdidModelKey, bool?>();
            var conflicted = new HashSet<EdidModelKey>();

            foreach (var setting in displaySettings)
            {
                if (setting == null || setting.VrrModelAllow is not (VrrModelAllow.Allow or VrrModelAllow.Disallow)) continue;

                if (!TryCreateModelKey(setting.ManufacturerName, setting.ProductCodeID, out var key))
                {
                    string label = !string.IsNullOrWhiteSpace(setting.ReadableDeviceName) ? setting.ReadableDeviceName : setting.DeviceName;
                    unidentifiable.Add(string.IsNullOrWhiteSpace(label) ? "unknown display" : label);
                    continue;
                }

                bool wantedAllow = setting.VrrModelAllow == VrrModelAllow.Allow;
                if (conflicted.Contains(key)) continue;

                if (byModel.TryGetValue(key, out bool? existing))
                {
                    if (existing != wantedAllow)
                    {
                        conflicted.Add(key);
                        byModel.Remove(key);
                        conflicts.Add(key);
                    }
                }
                else
                {
                    byModel[key] = wantedAllow;
                }
            }

            foreach (var kvp in byModel)
            {
                if (kvp.Value.HasValue)
                    choices.Add((kvp.Key, kvp.Value.Value));
            }
        }
    }
}
