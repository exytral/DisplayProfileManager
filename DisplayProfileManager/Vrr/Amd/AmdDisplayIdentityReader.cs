using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Linq;

using Microsoft.Win32;

using DisplayProfileManager.Displays.Models;

namespace DisplayProfileManager.Vrr.Amd
{
    internal static class AmdDisplayIdentityReader
    {
        internal static AmdDisplayIdentity? Read(DisplayConfigInfo display)
        {
            if (display == null || !display.IsEnabled || string.IsNullOrWhiteSpace(display.MonitorDevicePath))
            {
                return null;
            }

            var parts = display.MonitorDevicePath.Split('#');
            if (parts.Length != 4 ||
                !string.Equals(parts[0], @"\\?\DISPLAY", StringComparison.OrdinalIgnoreCase) ||
                parts[1].Length == 0 ||
                parts[2].Length == 0 ||
                parts[1].Contains('\\') ||
                parts[2].Contains('\\'))
            {
                return null;
            }

            try
            {
                using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}\{parts[2]}\Device Parameters");
                return Decode(display, key?.GetValue("EDID") as byte[]);
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static AmdDisplayIdentity? Decode(DisplayConfigInfo display, byte[] edid)
        {
            if (edid == null || edid.Length < 128)
            {
                return null;
            }

            byte[] header = [0, 255, 255, 255, 255, 255, 255, 0];
            if (!edid.AsSpan(0, 8).SequenceEqual(header) || edid.Take(128).Sum(b => b) % 256 != 0)
            {
                return null;
            }

            int manufacturer = BinaryPrimitives.ReadUInt16BigEndian(edid.AsSpan(8, 2));
            string letters = new([Letter(manufacturer >> 10), Letter(manufacturer >> 5), Letter(manufacturer)]);
            uint product = BinaryPrimitives.ReadUInt16LittleEndian(edid.AsSpan(10, 2));
            uint serial = BinaryPrimitives.ReadUInt32LittleEndian(edid.AsSpan(12, 4));
            var identity = new AmdDisplayIdentity(letters, product, serial, display.FriendlyName);
            bool sameMaker = string.Equals(letters, display.ManufacturerName, StringComparison.OrdinalIgnoreCase);
            if (!identity.IsValid ||
                !sameMaker ||
                !uint.TryParse(display.ProductCodeID, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint ccdProduct) ||
                ccdProduct != product)
            {
                return null;
            }

            return identity;
        }

        private static char Letter(int packed) => (char)('A' + (packed & 31) - 1);
    }
}
