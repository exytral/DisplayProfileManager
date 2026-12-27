using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using NLog;

using DisplayProfileManager.Common;
using DisplayProfileManager.Pointer.Models;
using static DisplayProfileManager.Pointer.Interop.MouseNative;

namespace DisplayProfileManager.Pointer
{
    internal interface IMouseNativeAdapter
    {
        bool GetSwapButtons();
        bool TryGetDoubleClickTime(out uint milliseconds);
        bool TryGetMouseSpeed(out uint speed);
        bool TryGetMousePrecision(out bool enabled);
        bool TryGetMouseTrails(out int trails);
        bool TryGetWheelScrollLines(out uint lines);
        bool TryGetWheelScrollChars(out uint chars);
        bool SetIntPtr(uint action, uint uiParam, IntPtr pvParam, uint flags);
        bool SetIntArray(uint action, uint uiParam, int[] pvParam, uint flags);
        int GetLastError();
        void BroadcastSettingChange(uint action);
    }

    public class MouseSettingsService : IMouseSettingsService
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();
        private readonly IMouseNativeAdapter _native;
        private readonly Func<IReadOnlyList<uint>, Task> _broadcastScheduler;

        public MouseSettingsService() : this(Win32MouseNativeAdapter.Instance, null) { }

        internal MouseSettingsService(IMouseNativeAdapter native, Func<IReadOnlyList<uint>, Task> broadcastScheduler = null)
        {
            _native = native ?? throw new ArgumentNullException(nameof(native));
            _broadcastScheduler = broadcastScheduler ?? ScheduleBroadcastCore;
        }

        public MouseSetting CaptureCurrent()
        {
            var captured = CaptureCurrentDetailed();
            var current = new MouseSetting();

            if (captured.SwapButtons.HasValue)
                current.SwapButtons = captured.SwapButtons.Value;
            if (captured.DoubleClickTime.HasValue)
                current.DoubleClickTime = captured.DoubleClickTime.Value;
            if (captured.PointerSpeed.HasValue)
                current.PointerSpeed = captured.PointerSpeed.Value;
            if (captured.EnhancePointerPrecision.HasValue)
                current.EnhancePointerPrecision = captured.EnhancePointerPrecision.Value;
            if (captured.MouseTrails.HasValue)
                current.MouseTrails = captured.MouseTrails.Value;
            if (captured.VerticalScrollLines.HasValue)
                current.VerticalScrollLines = captured.VerticalScrollLines.Value;
            if (captured.HorizontalScrollChars.HasValue)
                current.HorizontalScrollChars = captured.HorizontalScrollChars.Value;

            return current;
        }

        public MouseCaptureResult CaptureCurrentDetailed()
        {
            var raw = CaptureRawCurrent();
            var skipped = new List<string>();

            int? pointerSpeed = CaptureInRange(raw.PointerSpeed, MouseSetting.MinPointerSpeed, MouseSetting.MaxPointerSpeed, "pointer speed", skipped);
            int? verticalScroll = CaptureInRange(
                raw.VerticalScrollLines,
                MouseSetting.MinScrollAmount,
                MouseSetting.MaxScrollAmount,
                "vertical scroll",
                skipped);
            int? horizontalScroll = CaptureInRange(
                raw.HorizontalScrollChars,
                MouseSetting.MinScrollAmount,
                MouseSetting.MaxScrollAmount,
                "horizontal scroll",
                skipped);
            int? doubleClick = CaptureInRange(
                raw.DoubleClickTime,
                MouseSetting.MinDoubleClickTime,
                MouseSetting.MaxDoubleClickTime,
                "double-click speed",
                skipped);
            bool? precision = raw.EnhancePointerPrecision;
            if (!precision.HasValue)
                skipped.Add("pointer precision");

            bool? swapButtons = raw.SwapButtons;
            if (!swapButtons.HasValue)
                skipped.Add("primary button");

            int? trails = CaptureTrailsInRange(raw.MouseTrails, skipped);

            return new MouseCaptureResult
            {
                SwapButtons = swapButtons,
                DoubleClickTime = doubleClick,
                PointerSpeed = pointerSpeed,
                EnhancePointerPrecision = precision,
                MouseTrails = trails,
                VerticalScrollLines = verticalScroll,
                HorizontalScrollChars = horizontalScroll,
                UnavailableOrUnsupportedFields = skipped
            };
        }

        private static int? CaptureInRange(uint? raw, int min, int max, string label, List<string> skipped)
        {
            if (raw.HasValue && raw.Value >= (uint)min && raw.Value <= (uint)max)
            {
                return (int)raw.Value;
            }

            skipped.Add(label);
            return null;
        }

        private static int? CaptureTrailsInRange(int? raw, List<string> skipped)
        {
            if (raw.HasValue && raw.Value >= 0 && raw.Value <= MouseSetting.MaxMouseTrails)
            {
                return MouseSetting.NormalizeMouseTrails(raw.Value);
            }

            skipped.Add("mouse trails");
            return null;
        }

        public bool ApplyMouseSettings(MouseSetting settings)
        {
            if (settings?.Enabled != true || !settings.AppliesAny())
            {
                return true;
            }

            try
            {
                var changes = MouseChangePlan.Build(settings, CaptureRawCurrent());
                if (changes.Count == 0)
                {
                    _logger.Info($"Mouse settings already match -> {settings}");
                    return true;
                }

                var failures = new List<string>();
                var appliedActions = new List<uint>();

                try
                {
                    // SPIF_SENDCHANGE would wait on every top-level window
                    foreach (var change in changes)
                    {
                        try
                        {
                            var (action, ok, label) = Write(change, settings);
                            if (ok && action != 0)
                                appliedActions.Add(action);
                            else if (!ok)
                                failures.Add($"{label} ({_native.GetLastError()})");
                        }
                        catch (Exception ex)
                        {
                            _logger.Warn(ex, $"Mouse setting '{change}' threw");
                            failures.Add($"{change} ({ex.Message})");
                        }
                    }
                }
                finally
                {
                    if (appliedActions.Count > 0)
                    {
                        try
                        {
                            _ = _broadcastScheduler(appliedActions);
                        }
                        catch (Exception ex)
                        {
                            _logger.Warn(ex, "Mouse setting change broadcast scheduling failed");
                        }
                    }
                }

                if (failures.Count > 0)
                {
                    _logger.Warn($"Mouse settings partly failed: {string.Join(", ", failures)}");
                    return false;
                }

                _logger.Info($"Mouse settings applied -> {settings} (changed {changes.Count})");
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Mouse settings apply failed");
                return false;
            }
        }

        private MouseCurrentSnapshot CaptureRawCurrent()
        {
            return new MouseCurrentSnapshot
            {
                SwapButtons = ReadCurrent<bool>(() => _native.GetSwapButtons(), "primary button"),
                DoubleClickTime = ReadCurrent<uint>(() => _native.TryGetDoubleClickTime(out uint doubleClick) ? doubleClick : null, "double-click speed"),
                PointerSpeed = ReadCurrent<uint>(() => _native.TryGetMouseSpeed(out uint speed) ? speed : null, "pointer speed"),
                EnhancePointerPrecision = ReadCurrent<bool>(() => _native.TryGetMousePrecision(out bool precision) ? precision : null, "pointer precision"),
                MouseTrails = ReadCurrent<int>(() => _native.TryGetMouseTrails(out int trails) ? trails : null, "mouse trails"),
                VerticalScrollLines = ReadCurrent<uint>(() => _native.TryGetWheelScrollLines(out uint lines) ? lines : null, "vertical scroll"),
                HorizontalScrollChars = ReadCurrent<uint>(() => _native.TryGetWheelScrollChars(out uint chars) ? chars : null, "horizontal scroll")
            };
        }

        private static T? ReadCurrent<T>(Func<T?> read, string label) where T : struct
        {
            try
            {
                return read();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, $"Mouse setting '{label}' could not be read");
                return null;
            }
        }

        private (uint Action, bool Ok, string Label) Write(MouseChange change, MouseSetting settings)
        {
            switch (change)
            {
                case MouseChange.SwapButtons:
                    return (SpiSetMouseButtonSwap, _native.SetIntPtr(
                        SpiSetMouseButtonSwap,
                        settings.SwapButtons ? 1u : 0u,
                        IntPtr.Zero,
                        SpifUpdateIniFile), "button swap");
                case MouseChange.DoubleClickTime:
                    return (SpiSetDoubleClickTime, _native.SetIntPtr(
                        SpiSetDoubleClickTime,
                        (uint)MouseSetting.ClampDoubleClickTime(settings.DoubleClickTime),
                        IntPtr.Zero,
                        SpifUpdateIniFile), "double-click speed");
                case MouseChange.PointerSpeed:
                    return (SpiSetMouseSpeed, _native.SetIntPtr(SpiSetMouseSpeed, 0, settings.ClampedPointerSpeed(), SpifUpdateIniFile), "pointer speed");
                case MouseChange.PointerPrecision:
                    int[] acceleration = settings.EnhancePointerPrecision ? [.. PrecisionOn] : [.. PrecisionOff];
                    return (SpiSetMouse, _native.SetIntArray(SpiSetMouse, 0, acceleration, SpifUpdateIniFile), "pointer precision");
                case MouseChange.MouseTrails:
                    return (SpiSetMouseTrails, _native.SetIntPtr(
                        SpiSetMouseTrails,
                        (uint)MouseSetting.NormalizeMouseTrails(settings.MouseTrails),
                        IntPtr.Zero,
                        SpifUpdateIniFile), "mouse trails");
                case MouseChange.VerticalScroll:
                    return (SpiSetWheelScrollLines, _native.SetIntPtr(
                        SpiSetWheelScrollLines,
                        (uint)settings.ClampedVerticalScroll(),
                        IntPtr.Zero,
                        SpifUpdateIniFile), "scroll lines");
                case MouseChange.HorizontalScroll:
                    return (SpiSetWheelScrollChars, _native.SetIntPtr(
                        SpiSetWheelScrollChars,
                        (uint)settings.ClampedHorizontalScroll(),
                        IntPtr.Zero,
                        SpifUpdateIniFile), "horizontal scroll");
                default:
                    return (0, true, change.ToString());
            }
        }

        private Task ScheduleBroadcastCore(IReadOnlyList<uint> actions)
        {
            // Broadcast each applied action off the apply path so a slow window can't stall the switch
            return Task.Run(() =>
            {
                var started = Environment.TickCount64;
                foreach (var action in actions)
                {
                    try
                    {
                        _native.BroadcastSettingChange(action);
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, $"Mouse setting change broadcast failed for action 0x{action:X}");
                    }
                }

                _logger.Debug($"Mouse setting change broadcast ({actions.Count}) took {Environment.TickCount64 - started} ms");
            });
        }

        private sealed class Win32MouseNativeAdapter : IMouseNativeAdapter
        {
            internal static readonly Win32MouseNativeAdapter Instance = new();

            public bool GetSwapButtons() => GetSystemMetrics(SmSwapButton) != 0;

            public bool TryGetDoubleClickTime(out uint milliseconds)
            {
                milliseconds = GetDoubleClickTime();
                return milliseconds > 0;
            }

            public bool TryGetMouseSpeed(out uint speed)
            {
                speed = 0;
                return SystemParametersInfo(SpiGetMouseSpeed, 0, ref speed, 0);
            }

            public bool TryGetMousePrecision(out bool enabled)
            {
                var acceleration = new int[3];
                bool ok = SystemParametersInfo(SpiGetMouse, 0, acceleration, 0);
                enabled = ok && acceleration[2] != 0;
                return ok;
            }

            public bool TryGetMouseTrails(out int trails)
            {
                trails = 0;
                return SystemParametersInfo(SpiGetMouseTrails, 0, ref trails, 0);
            }

            public bool TryGetWheelScrollLines(out uint lines)
            {
                lines = 0;
                return SystemParametersInfo(SpiGetWheelScrollLines, 0, ref lines, 0);
            }

            public bool TryGetWheelScrollChars(out uint chars)
            {
                chars = 0;
                return SystemParametersInfo(SpiGetWheelScrollChars, 0, ref chars, 0);
            }

            public bool SetIntPtr(uint action, uint uiParam, IntPtr pvParam, uint flags) => SystemParametersInfo(action, uiParam, pvParam, flags);

            public bool SetIntArray(uint action, uint uiParam, int[] pvParam, uint flags) => SystemParametersInfo(action, uiParam, pvParam, flags);

            public int GetLastError() => Marshal.GetLastWin32Error();

            public void BroadcastSettingChange(uint action) => SendSettingChange(action, SendMessageTimeout);
        }
    }
}
