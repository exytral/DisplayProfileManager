using System;
using System.Linq;
using System.Text.RegularExpressions;

using DisplayProfileManager.Audio.Models;

namespace DisplayProfileManager.Audio
{
    public enum AudioMatchKind { None, Id, Container, Hardware, Name }

    public static partial class AudioDeviceMatcher
    {
        private static readonly Guid _computerContainer = new("00000000-0000-0000-ffff-ffffffffffff");

        public static (AudioDeviceInfo Device, AudioMatchKind Kind) Resolve(AudioDeviceInfo saved, AudioDeviceList active)
        {
            var byId = active.Devices.FirstOrDefault(d => string.Equals(d.Id, saved.Id, StringComparison.OrdinalIgnoreCase));
            if (byId != null)
            {
                return (byId, AudioMatchKind.Id);
            }

            if (!active.Complete)
            {
                return (null, AudioMatchKind.None);
            }

            var sameName = active.Devices.Where(d => SameName(d, saved.SystemName)).ToList();
            var sameContainer = active.Devices
                .Where(d => SameText(d.ContainerId, saved.ContainerId) && SameName(d, saved.SystemName, ignoreMonitorNumber: true))
                .ToList();
            if (sameContainer.Count == 1)
            {
                return (sameContainer[0], AudioMatchKind.Container);
            }

            if (string.IsNullOrEmpty(saved.HardwareId))
            {
                // Without a hardware ID, only the saved container can confirm the device
                return string.IsNullOrEmpty(saved.ContainerId) && sameName.Count == 1 ? (sameName[0], AudioMatchKind.Name) : (null, AudioMatchKind.None);
            }

            var sameHardware = sameName.Where(d => SameText(d.HardwareId, saved.HardwareId)).ToList();
            return sameHardware.Count == 1 ? (sameHardware[0], AudioMatchKind.Hardware) : (null, AudioMatchKind.None);
        }

        public static string ToContainerId(Guid containerId) => containerId == Guid.Empty || containerId == _computerContainer ? string.Empty : containerId.ToString();

        public static string ToHardwareId(string parentInstancePath)
        {
            if (string.IsNullOrWhiteSpace(parentInstancePath))
            {
                return string.Empty;
            }

            string path = parentInstancePath.Trim();
            if (path.StartsWith("{"))
            {
                int dot = path.IndexOf("}.", StringComparison.Ordinal);
                if (dot >= 0) path = path[(dot + 2)..];
            }

            int last = path.LastIndexOf('\\');
            return last > 0 ? path[..last].ToUpperInvariant() : string.Empty;
        }

        private static bool SameText(string first, string second) => !string.IsNullOrEmpty(first) && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

        private static bool SameName(AudioDeviceInfo device, string name, bool ignoreMonitorNumber = false)
        {
            return !string.IsNullOrEmpty(name) &&
                   string.Equals(
                       WithoutNumber(device.SystemName, ignoreMonitorNumber),
                       WithoutNumber(name, ignoreMonitorNumber),
                       StringComparison.OrdinalIgnoreCase);
        }

        private static string WithoutNumber(string name, bool ignoreMonitorNumber)
        {
            if (name == null)
            {
                return null;
            }

            string withoutCopy = CopyNumber().Replace(name, "(");
            return ignoreMonitorNumber ? MonitorNumber().Replace(withoutCopy, string.Empty) : withoutCopy;
        }

        [GeneratedRegex(@"\(\d+- ")]
        private static partial Regex CopyNumber();

        [GeneratedRegex(@"^\d+ - ")]
        private static partial Regex MonitorNumber();
    }
}
