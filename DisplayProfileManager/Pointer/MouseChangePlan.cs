using System.Collections.Generic;

using DisplayProfileManager.Pointer.Models;

namespace DisplayProfileManager.Pointer
{
    public enum MouseChange
    {
        SwapButtons,
        DoubleClickTime,
        PointerSpeed,
        PointerPrecision,
        MouseTrails,
        VerticalScroll,
        HorizontalScroll
    }

    internal sealed class MouseCurrentSnapshot
    {
        public bool? SwapButtons { get; set; }
        public uint? DoubleClickTime { get; set; }
        public uint? PointerSpeed { get; set; }
        public bool? EnhancePointerPrecision { get; set; }
        public int? MouseTrails { get; set; }
        public uint? VerticalScrollLines { get; set; }
        public uint? HorizontalScrollChars { get; set; }
    }

    public static class MouseChangePlan
    {
        internal static IReadOnlyList<MouseChange> Build(MouseSetting desired, MouseCurrentSnapshot current)
        {
            var changes = new List<MouseChange>();
            if (desired == null)
            {
                return changes;
            }

            current ??= new MouseCurrentSnapshot();

            if (desired.ApplySwapButtons && current.SwapButtons != desired.SwapButtons)
                changes.Add(MouseChange.SwapButtons);
            if (desired.ApplyDoubleClickTime && current.DoubleClickTime != (uint)MouseSetting.ClampDoubleClickTime(desired.DoubleClickTime))
                changes.Add(MouseChange.DoubleClickTime);
            if (desired.ApplyPointerSpeed && current.PointerSpeed != (uint)desired.ClampedPointerSpeed())
                changes.Add(MouseChange.PointerSpeed);
            if (desired.ApplyPointerPrecision && current.EnhancePointerPrecision != desired.EnhancePointerPrecision)
                changes.Add(MouseChange.PointerPrecision);
            if (desired.ApplyMouseTrails && !MouseTrailsMatches(MouseSetting.NormalizeMouseTrails(desired.MouseTrails), current.MouseTrails))
                changes.Add(MouseChange.MouseTrails);
            if (desired.ApplyVerticalScroll && current.VerticalScrollLines != (uint)desired.ClampedVerticalScroll())
                changes.Add(MouseChange.VerticalScroll);
            if (desired.ApplyHorizontalScroll && current.HorizontalScrollChars != (uint)desired.ClampedHorizontalScroll())
                changes.Add(MouseChange.HorizontalScroll);

            return changes;
        }

        private static bool MouseTrailsMatches(int desiredNormalized, int? currentRaw)
        {
            if (!currentRaw.HasValue || currentRaw.Value < 0 || currentRaw.Value > MouseSetting.MaxMouseTrails)
            {
                return false;
            }

            int currentNormalized = currentRaw.Value <= 1 ? 0 : currentRaw.Value;
            return currentNormalized == desiredNormalized;
        }
    }
}
