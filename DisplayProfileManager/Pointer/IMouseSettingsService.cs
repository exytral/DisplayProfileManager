using DisplayProfileManager.Pointer.Models;

namespace DisplayProfileManager.Pointer
{
    public sealed class MouseCaptureResult
    {
        public bool? SwapButtons { get; init; }
        public int? DoubleClickTime { get; init; }
        public int? PointerSpeed { get; init; }
        public bool? EnhancePointerPrecision { get; init; }
        public int? MouseTrails { get; init; }
        public int? VerticalScrollLines { get; init; }
        public int? HorizontalScrollChars { get; init; }
        public System.Collections.Generic.IReadOnlyList<string> UnavailableOrUnsupportedFields { get; init; } = [];
        public bool IsComplete => UnavailableOrUnsupportedFields.Count == 0;

        public static MouseCaptureResult FromSetting(MouseSetting setting)
        {
            setting ??= new MouseSetting();
            return new MouseCaptureResult
            {
                SwapButtons = setting.SwapButtons,
                DoubleClickTime = setting.DoubleClickTime,
                PointerSpeed = setting.PointerSpeed,
                EnhancePointerPrecision = setting.EnhancePointerPrecision,
                MouseTrails = setting.MouseTrails,
                VerticalScrollLines = setting.VerticalScrollLines,
                HorizontalScrollChars = setting.HorizontalScrollChars
            };
        }
    }

    public interface IMouseSettingsService
    {
        MouseSetting CaptureCurrent();
        MouseCaptureResult CaptureCurrentDetailed() => MouseCaptureResult.FromSetting(CaptureCurrent());
        bool ApplyMouseSettings(MouseSetting settings);
    }
}
