using System;
using System.Collections.Generic;

using Newtonsoft.Json;

namespace DisplayProfileManager.Pointer.Models
{
    public class MouseSetting
    {
        public const int MinDoubleClickTime = 200;
        public const int MaxDoubleClickTime = 900;
        public const int MinPointerSpeed = 1;
        public const int MaxPointerSpeed = 20;
        public const int MaxMouseTrails = 16;
        public const int MinScrollAmount = 1;
        public const int MaxScrollAmount = 100;

        [JsonProperty("enabled")]
        public bool Enabled { get; set; } = false;

        // Buttons
        [JsonProperty("applySwapButtons")]
        public bool ApplySwapButtons { get; set; } = false;
        [JsonProperty("swapButtons")]
        public bool SwapButtons { get; set; } = false;
        [JsonProperty("applyDoubleClickTime")]
        public bool ApplyDoubleClickTime { get; set; } = false;
        [JsonProperty("doubleClickTime")]
        public int DoubleClickTime { get; set; } = 500;

        // Pointer
        [JsonProperty("applyPointerSpeed")]
        public bool ApplyPointerSpeed { get; set; } = false;
        [JsonProperty("pointerSpeed")]
        public int PointerSpeed { get; set; } = 10;
        [JsonProperty("applyPointerPrecision")]
        public bool ApplyPointerPrecision { get; set; } = false;
        [JsonProperty("enhancePointerPrecision")]
        public bool EnhancePointerPrecision { get; set; } = true;
        [JsonProperty("applyMouseTrails")]
        public bool ApplyMouseTrails { get; set; } = false;
        // 0 or 1 is off
        [JsonProperty("mouseTrails")]
        public int MouseTrails { get; set; } = 0;

        // Wheel
        [JsonProperty("applyVerticalScroll")]
        public bool ApplyVerticalScroll { get; set; } = false;
        [JsonProperty("verticalScrollLines")]
        public int VerticalScrollLines { get; set; } = 3;
        [JsonProperty("applyHorizontalScroll")]
        public bool ApplyHorizontalScroll { get; set; } = false;
        [JsonProperty("horizontalScrollChars")]
        public int HorizontalScrollChars { get; set; } = 3;

        public bool AppliesAny() => ApplySwapButtons || ApplyDoubleClickTime || ApplyPointerSpeed || ApplyPointerPrecision || ApplyMouseTrails || ApplyVerticalScroll || ApplyHorizontalScroll;

        public static int ClampDoubleClickTime(int milliseconds) => Math.Clamp(milliseconds, MinDoubleClickTime, MaxDoubleClickTime);

        public int ClampedPointerSpeed() => Math.Clamp(PointerSpeed, MinPointerSpeed, MaxPointerSpeed);

        public int ClampedVerticalScroll() => Math.Clamp(VerticalScrollLines, MinScrollAmount, MaxScrollAmount);

        public int ClampedHorizontalScroll() => Math.Clamp(HorizontalScrollChars, MinScrollAmount, MaxScrollAmount);

        public static int NormalizeMouseTrails(int length) => length <= 1 ? 0 : Math.Min(length, MaxMouseTrails);

        public MouseSetting Clone() => (MouseSetting)MemberwiseClone();

        public override string ToString()
        {
            var parts = new List<string>();
            if (ApplyPointerSpeed)
                parts.Add($"Pointer Speed: {PointerSpeed}");
            if (ApplyVerticalScroll)
                parts.Add($"Vertical Scroll: {VerticalScrollLines} lines");
            if (ApplyHorizontalScroll)
                parts.Add($"Horizontal Scroll: {HorizontalScrollChars} characters");
            if (ApplyDoubleClickTime)
                parts.Add($"Double-Click Speed: {DoubleClickTime} ms");
            if (ApplyPointerPrecision)
                parts.Add($"Pointer Precision: {(EnhancePointerPrecision ? "On" : "Off")}");
            if (ApplySwapButtons)
                parts.Add($"Primary Button: {(SwapButtons ? "Right" : "Left")}");
            if (ApplyMouseTrails)
                parts.Add($"Mouse Trails: {(MouseTrails > 1 ? MouseTrails.ToString() : "Off")}");

            return parts.Count > 0 ? string.Join(", ", parts) : "No mouse settings configured";
        }
    }
}
