using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Pointer;
using DisplayProfileManager.Pointer.Interop;
using DisplayProfileManager.Pointer.Models;
using DisplayProfileManager.UI.Windows;

namespace DisplayProfileManager.Tests.Pointer
{
    [TestClass]
    public class MouseSettingsServiceTests
    {
        private const uint SpifSendChange = 0x0002;

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_AllSevenChanged_WritesExactActionsFlagsAndBroadcasts()
        {
            var fake = new FakeMouseNativeAdapter();
            var service = CreateService(fake);
            var settings = new MouseSetting
            {
                Enabled = true,
                ApplySwapButtons = true,
                SwapButtons = true,
                ApplyDoubleClickTime = true,
                DoubleClickTime = 350,
                ApplyPointerSpeed = true,
                PointerSpeed = 14,
                ApplyPointerPrecision = true,
                EnhancePointerPrecision = false,
                ApplyMouseTrails = true,
                MouseTrails = 4,
                ApplyVerticalScroll = true,
                VerticalScrollLines = 6,
                ApplyHorizontalScroll = true,
                HorizontalScrollChars = 5
            };

            bool ok = service.ApplyMouseSettings(settings);

            Assert.IsTrue(ok);
            Assert.AreEqual(7, fake.Writes.Count);
            Assert.IsTrue(fake.Writes.All(w => w.Flags == MouseNative.SpifUpdateIniFile && (w.Flags & SpifSendChange) == 0));

            AssertWrite(fake, MouseNative.SpiSetMouseButtonSwap, 1u, IntPtr.Zero);
            AssertWrite(fake, MouseNative.SpiSetDoubleClickTime, 350u, IntPtr.Zero);
            AssertWrite(fake, MouseNative.SpiSetMouseSpeed, 0u, 14);
            AssertWriteArray(fake, MouseNative.SpiSetMouse, 0u, MouseNative.PrecisionOff);
            AssertWrite(fake, MouseNative.SpiSetMouseTrails, 4u, IntPtr.Zero);
            AssertWrite(fake, MouseNative.SpiSetWheelScrollLines, 6u, IntPtr.Zero);
            AssertWrite(fake, MouseNative.SpiSetWheelScrollChars, 5u, IntPtr.Zero);

            CollectionAssert.AreEqual(
                new[]
                {
                    MouseNative.SpiSetMouseButtonSwap,
                    MouseNative.SpiSetDoubleClickTime,
                    MouseNative.SpiSetMouseSpeed,
                    MouseNative.SpiSetMouse,
                    MouseNative.SpiSetMouseTrails,
                    MouseNative.SpiSetWheelScrollLines,
                    MouseNative.SpiSetWheelScrollChars
                },
                fake.Broadcasts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_OutOfRangeValues_AreClampedBeforeWriting()
        {
            var fake = new FakeMouseNativeAdapter { AllGetsFail = true, ButtonsSwapped = true };
            var settings = new MouseSetting
            {
                Enabled = true,
                ApplyPointerSpeed = true,
                PointerSpeed = 99,
                ApplyPointerPrecision = true,
                EnhancePointerPrecision = true,
                ApplySwapButtons = true,
                SwapButtons = false,
                ApplyMouseTrails = true,
                MouseTrails = 1
            };

            Assert.IsTrue(CreateService(fake).ApplyMouseSettings(settings));

            Assert.AreEqual(4, fake.Writes.Count);
            AssertWrite(fake, MouseNative.SpiSetMouseSpeed, 0u, 20);
            AssertWriteArray(fake, MouseNative.SpiSetMouse, 0u, [6, 10, 1]);
            AssertWrite(fake, MouseNative.SpiSetMouseButtonSwap, 0u, IntPtr.Zero);
            AssertWrite(fake, MouseNative.SpiSetMouseTrails, 0u, IntPtr.Zero);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_NullOrNoApplyFlags_DoesNothing()
        {
            var fake = new FakeMouseNativeAdapter();
            var service = CreateService(fake);

            Assert.IsTrue(service.ApplyMouseSettings(null));
            Assert.IsTrue(service.ApplyMouseSettings(new MouseSetting { Enabled = true }));
            Assert.IsTrue(service.ApplyMouseSettings(new MouseSetting { Enabled = false, ApplyPointerSpeed = true, PointerSpeed = 15 }));
            Assert.AreEqual(0, fake.Writes.Count);
            Assert.AreEqual(0, fake.Broadcasts.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_UncheckedAndUnchangedValues_SkipsWritesAndBroadcasts()
        {
            var fake = new FakeMouseNativeAdapter();
            var service = CreateService(fake);
            var settings = new MouseSetting
            {
                Enabled = true,
                ApplyPointerSpeed = true,
                PointerSpeed = 10,
                ApplyVerticalScroll = false,
                VerticalScrollLines = 9
            };

            bool ok = service.ApplyMouseSettings(settings);

            Assert.IsTrue(ok);
            Assert.AreEqual(0, fake.Writes.Count);
            Assert.AreEqual(0, fake.Broadcasts.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_UnknownReads_WritesCheckedSettings()
        {
            var fake = new FakeMouseNativeAdapter { AllGetsFail = true };
            var service = CreateService(fake);
            var settings = new MouseSetting
            {
                Enabled = true,
                ApplyDoubleClickTime = true,
                DoubleClickTime = 500,
                ApplyPointerSpeed = true,
                PointerSpeed = 10
            };

            bool ok = service.ApplyMouseSettings(settings);

            Assert.IsTrue(ok);
            Assert.AreEqual(2, fake.Writes.Count);
            CollectionAssert.AreEqual(new[] { MouseNative.SpiSetDoubleClickTime, MouseNative.SpiSetMouseSpeed }, fake.Broadcasts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_PartialFailure_BroadcastsOnlySuccessfulActionsAndReturnsFalse()
        {
            var fake = new FakeMouseNativeAdapter();
            fake.FailingActions.Add(MouseNative.SpiSetWheelScrollLines);
            var service = CreateService(fake);
            var settings = new MouseSetting
            {
                Enabled = true,
                ApplySwapButtons = true,
                SwapButtons = true,
                ApplyPointerSpeed = true,
                PointerSpeed = 15,
                ApplyVerticalScroll = true,
                VerticalScrollLines = 6
            };

            bool ok = service.ApplyMouseSettings(settings);

            Assert.IsFalse(ok);
            Assert.AreEqual(3, fake.Writes.Count);
            CollectionAssert.AreEqual(new[] { MouseNative.SpiSetMouseButtonSwap, MouseNative.SpiSetMouseSpeed }, fake.Broadcasts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_NativeThrows_ReturnsFalseWithoutThrowing()
        {
            var fake = new FakeMouseNativeAdapter { ThrowOnSet = new InvalidOperationException("SPI failed") };
            var service = CreateService(fake);
            var settings = new MouseSetting { Enabled = true, ApplyPointerSpeed = true, PointerSpeed = 15 };

            bool ok = service.ApplyMouseSettings(settings);

            Assert.IsFalse(ok);
            Assert.AreEqual(0, fake.Broadcasts.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_ExceptionBetweenSuccesses_ContinuesWritesBroadcastsSuccessesAndReturnsFalse()
        {
            var fake = new FakeMouseNativeAdapter { ThrowOnAction = MouseNative.SpiSetWheelScrollLines };
            var service = CreateService(fake);
            var settings = new MouseSetting
            {
                Enabled = true,
                ApplySwapButtons = true,
                SwapButtons = true,
                ApplyPointerSpeed = true,
                PointerSpeed = 15,
                ApplyVerticalScroll = true,
                VerticalScrollLines = 6
            };

            bool ok = service.ApplyMouseSettings(settings);

            Assert.IsFalse(ok);
            Assert.AreEqual(2, fake.Writes.Count);
            CollectionAssert.AreEqual(new[] { MouseNative.SpiSetMouseButtonSwap, MouseNative.SpiSetMouseSpeed }, fake.Broadcasts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_BroadcastSchedulerThrows_ReturnsTrueWhenWritesSucceeded()
        {
            var fake = new FakeMouseNativeAdapter();
            var service = new MouseSettingsService(fake, _ => throw new InvalidOperationException("scheduler failed"));
            var settings = new MouseSetting { Enabled = true, ApplyPointerSpeed = true, PointerSpeed = 15 };

            bool ok = service.ApplyMouseSettings(settings);

            Assert.IsTrue(ok);
            Assert.AreEqual(1, fake.Writes.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyMouseSettings_IndividualBroadcastThrows_ContinuesRemainingBroadcasts()
        {
            var fake = new FakeMouseNativeAdapter { ThrowOnBroadcastAction = MouseNative.SpiSetMouseSpeed };
            Task broadcastTask = null;
            var service = new MouseSettingsService(fake, actions =>
            {
                var fallback = new MouseSettingsService(fake);
                var method = typeof(MouseSettingsService).GetMethod(
                    "ScheduleBroadcastCore",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                broadcastTask = (Task)method.Invoke(fallback, [actions]);
                return broadcastTask;
            });
            var settings = new MouseSetting
            {
                Enabled = true,
                ApplyPointerSpeed = true,
                PointerSpeed = 15,
                ApplySwapButtons = true,
                SwapButtons = true
            };

            bool ok = service.ApplyMouseSettings(settings);
            await broadcastTask;

            Assert.IsTrue(ok);
            CollectionAssert.AreEqual(new[] { MouseNative.SpiSetMouseButtonSwap }, fake.Broadcasts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CaptureCurrentDetailed_ThrowingGetter_PreservesOtherFieldsAndStoredIntent()
        {
            var fake = new FakeMouseNativeAdapter { ThrowOnWheelScrollLines = true, WheelScrollCharsValue = 8 };
            var service = CreateService(fake);
            var stored = new MouseSetting { Enabled = true, ApplyVerticalScroll = true, VerticalScrollLines = 12 };

            var captured = service.CaptureCurrentDetailed();
            var (updated, status) = ProfileEditWindow.MergeCapturedMouseSettings(stored, captured);

            Assert.IsFalse(captured.IsComplete);
            Assert.IsNull(captured.VerticalScrollLines);
            Assert.AreEqual(10, captured.PointerSpeed);
            Assert.AreEqual(8, captured.HorizontalScrollChars);
            Assert.AreEqual(12, updated.VerticalScrollLines);
            Assert.IsTrue(updated.ApplyVerticalScroll);
            Assert.IsTrue(updated.Enabled);
            Assert.IsFalse(updated.ApplyHorizontalScroll);
            Assert.AreEqual(8, updated.HorizontalScrollChars);
            StringAssert.Contains(status, "vertical scroll");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyMouseSettings_UnrelatedGetterThrows_StillAppliesCheckedSetting()
        {
            var fake = new FakeMouseNativeAdapter { ThrowOnWheelScrollLines = true };
            var service = CreateService(fake);
            var settings = new MouseSetting { Enabled = true, ApplyPointerSpeed = true, PointerSpeed = 15 };

            Assert.IsTrue(service.ApplyMouseSettings(settings));
            Assert.AreEqual(1, fake.Writes.Count);
            CollectionAssert.AreEqual(new[] { MouseNative.SpiSetMouseSpeed }, fake.Broadcasts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CaptureCurrentDetailed_FailedGetters_ReturnsNullFieldsAndDisclosesIncomplete()
        {
            var fake = new FakeMouseNativeAdapter { AllGetsFail = true };
            var service = CreateService(fake);

            var captured = service.CaptureCurrentDetailed();

            Assert.IsFalse(captured.IsComplete);
            Assert.IsNotNull(captured.SwapButtons);
            Assert.IsNull(captured.DoubleClickTime);
            Assert.IsNull(captured.PointerSpeed);
            Assert.IsNull(captured.EnhancePointerPrecision);
            Assert.IsNull(captured.MouseTrails);
            Assert.IsNull(captured.VerticalScrollLines);
            Assert.IsNull(captured.HorizontalScrollChars);
            Assert.AreEqual(6, captured.UnavailableOrUnsupportedFields.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CaptureCurrentDetailed_WheelPageScrollAndZero_ReturnsNullScrollFieldsWithoutClamping()
        {
            var fake = new FakeMouseNativeAdapter
            {
                WheelScrollLinesValue = uint.MaxValue,
                WheelScrollCharsValue = 0
            };
            var service = CreateService(fake);

            var captured = service.CaptureCurrentDetailed();

            Assert.IsFalse(captured.IsComplete);
            Assert.IsNull(captured.VerticalScrollLines);
            Assert.IsNull(captured.HorizontalScrollChars);
            CollectionAssert.Contains(captured.UnavailableOrUnsupportedFields.ToArray(), "vertical scroll");
            CollectionAssert.Contains(captured.UnavailableOrUnsupportedFields.ToArray(), "horizontal scroll");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MergeCapturedMouseSettings_IncompleteCapture_LeavesStoredValuesAndApplyFlagsUnchanged()
        {
            var fake = new FakeMouseNativeAdapter
            {
                WheelScrollLinesValue = uint.MaxValue,
                WheelScrollCharsValue = 0
            };
            var service = CreateService(fake);
            var stored = new MouseSetting
            {
                Enabled = true,
                ApplyPointerSpeed = false,
                PointerSpeed = 8,
                ApplyVerticalScroll = true,
                VerticalScrollLines = 12,
                ApplyHorizontalScroll = false,
                HorizontalScrollChars = 7
            };

            var captured = service.CaptureCurrentDetailed();
            var (updated, status) = ProfileEditWindow.MergeCapturedMouseSettings(stored, captured);

            Assert.AreEqual(10, updated.PointerSpeed);
            Assert.IsFalse(updated.ApplyPointerSpeed);
            Assert.AreEqual(12, updated.VerticalScrollLines);
            Assert.IsTrue(updated.ApplyVerticalScroll);
            Assert.AreEqual(7, updated.HorizontalScrollChars);
            Assert.IsFalse(updated.ApplyHorizontalScroll);
            StringAssert.Contains(status, "vertical scroll");
            StringAssert.Contains(status, "horizontal scroll");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SendSettingChange_NativeTimeout_ReportsFailure()
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => MouseNative.SendSettingChange(MouseNative.SpiSetMouseSpeed,
                (IntPtr hwnd, uint message, UIntPtr action, IntPtr param, uint flags, uint timeout, out UIntPtr result) =>
                {
                    result = UIntPtr.Zero;
                    return IntPtr.Zero;
                }));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SendSettingChange_NativeSuccess_UsesExpectedBroadcastParameters()
        {
            int calls = 0;
            MouseNative.SendSettingChange(MouseNative.SpiSetMouseSpeed,
                (IntPtr hwnd, uint message, UIntPtr action, IntPtr param, uint flags, uint timeout, out UIntPtr result) =>
                {
                    calls++;
                    Assert.AreEqual(new IntPtr(0xFFFF), hwnd);
                    Assert.AreEqual(0x001Au, message);
                    Assert.AreEqual(MouseNative.SpiSetMouseSpeed, action);
                    Assert.AreEqual(IntPtr.Zero, param);
                    Assert.AreEqual(0x0002u, flags);
                    Assert.AreEqual(MouseNative.BroadcastTimeoutMs, timeout);
                    result = UIntPtr.Zero;
                    return new IntPtr(1);
                });
            Assert.AreEqual(1, calls);
        }

        private static MouseSettingsService CreateService(FakeMouseNativeAdapter fake)
        {
            return new MouseSettingsService(fake, actions =>
            {
                foreach (uint action in actions)
                    fake.BroadcastSettingChange(action);
                return Task.CompletedTask;
            });
        }

        private static void AssertWrite(FakeMouseNativeAdapter fake, uint action, uint uiParam, IntPtr pvParam)
        {
            var match = fake.Writes.FirstOrDefault(w => w.Action == action);
            Assert.AreEqual(action, match.Action);
            Assert.AreEqual(uiParam, match.UiParam);
            Assert.AreEqual(pvParam, match.PvParam);
        }

        private static void AssertWriteArray(FakeMouseNativeAdapter fake, uint action, uint uiParam, int[] expected)
        {
            var match = fake.Writes.FirstOrDefault(w => w.Action == action);
            Assert.AreEqual(action, match.Action);
            Assert.AreEqual(uiParam, match.UiParam);
            CollectionAssert.AreEqual(expected, match.ArrayParam);
        }

        private sealed class FakeMouseNativeAdapter : IMouseNativeAdapter
        {
            internal List<(uint Action, uint UiParam, IntPtr PvParam, int[] ArrayParam, uint Flags)> Writes { get; } = [];
            internal List<uint> Broadcasts { get; } = [];
            internal HashSet<uint> FailingActions { get; } = [];
            internal bool AllGetsFail { get; set; }
            internal bool ButtonsSwapped { get; set; }
            internal bool ThrowOnWheelScrollLines { get; set; }
            internal Exception ThrowOnSet { get; set; }
            internal uint? ThrowOnAction { get; set; }
            internal uint? ThrowOnBroadcastAction { get; set; }
            internal uint WheelScrollLinesValue { get; set; } = 3u;
            internal uint WheelScrollCharsValue { get; set; } = 3u;

            public bool GetSwapButtons() => ButtonsSwapped;

            public bool TryGetDoubleClickTime(out uint milliseconds)
            {
                milliseconds = AllGetsFail ? 0u : 500u;
                return !AllGetsFail;
            }

            public bool TryGetMouseSpeed(out uint speed)
            {
                speed = AllGetsFail ? 0u : 10u;
                return !AllGetsFail;
            }

            public bool TryGetMousePrecision(out bool enabled)
            {
                enabled = !AllGetsFail;
                return !AllGetsFail;
            }

            public bool TryGetMouseTrails(out int trails)
            {
                trails = 0;
                return !AllGetsFail;
            }

            public bool TryGetWheelScrollLines(out uint lines)
            {
                if (ThrowOnWheelScrollLines) throw new InvalidOperationException("Wheel read failed");
                lines = AllGetsFail ? 0u : WheelScrollLinesValue;
                return !AllGetsFail;
            }

            public bool TryGetWheelScrollChars(out uint chars)
            {
                chars = AllGetsFail ? 0u : WheelScrollCharsValue;
                return !AllGetsFail;
            }

            public bool SetIntPtr(uint action, uint uiParam, IntPtr pvParam, uint flags)
            {
                if (ThrowOnSet != null) throw ThrowOnSet;
                if (ThrowOnAction == action) throw new InvalidOperationException($"SPI {action} failed");
                Writes.Add((action, uiParam, pvParam, null, flags));
                return !FailingActions.Contains(action);
            }

            public bool SetIntArray(uint action, uint uiParam, int[] pvParam, uint flags)
            {
                if (ThrowOnSet != null) throw ThrowOnSet;
                if (ThrowOnAction == action) throw new InvalidOperationException($"SPI {action} failed");
                Writes.Add((action, uiParam, IntPtr.Zero, [.. pvParam], flags));
                return !FailingActions.Contains(action);
            }

            public int GetLastError() => 5;

            public void BroadcastSettingChange(uint action)
            {
                if (ThrowOnBroadcastAction == action) throw new InvalidOperationException($"Broadcast {action} failed");
                Broadcasts.Add(action);
            }
        }
    }
}
