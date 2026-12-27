using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Vrr;
using DisplayProfileManager.Vrr.Models;
using DisplayProfileManager.Vrr.Nvidia;
using DisplayProfileManager.Vrr.Nvidia.Interop;
using static DisplayProfileManager.Displays.Interop.DisplayConfigNative;

namespace DisplayProfileManager.Tests.Vrr
{
    [TestClass]
    public class VrrBackendSeamTests
    {
        #region Global G-SYNC and driver sessions

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_MissingDriverDll_ReportsUnavailableWithoutThrowing()
        {
            var backend = new NvidiaVrrBackend((out string error) =>
            {
                error = NvidiaVrrBackend.NvapiUnavailable;
                return null;
            });

            var capability = backend.GetCapability();

            Assert.IsFalse(capability.IsAvailable);
            Assert.IsFalse(capability.HasNvidia);
            Assert.IsFalse(backend.Apply(VrrMode.On));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(2)]
        [DataRow(3)]
        [DataRow(4)]
        [DataRow(5)]
        [DataRow(6)]
        [DataRow(7)]
        public void NvidiaBackend_DisplayEnumerationIncomplete_PreservesUnknownCapability(int failureStage)
        {
            var api = new NvApiNative.Api
            {
                EnumPhysicalGpus = (IntPtr[] handles, out uint count) =>
                {
                    handles[0] = new IntPtr(1);
                    handles[1] = new IntPtr(2);
                    count = failureStage == 3 ? (uint)handles.Length + 1 : 2u;
                    return NvApiNative.NvapiOk;
                },
                GetConnectedDisplayIds = (IntPtr gpu, byte[] ids, ref uint count, uint flags) =>
                {
                    if (gpu == new IntPtr(2) && ((failureStage == 1 && ids == null) || (failureStage == 2 && ids != null)))
                    {
                        return -1;
                    }

                    count = gpu == new IntPtr(2) && ids == null && failureStage is 6 or 7
                        ? (failureStage == 6 ? 129u : 128u)
                        : failureStage == 4 && gpu == new IntPtr(2) && ids != null ? 2u : 1u;
                    return NvApiNative.NvapiOk;
                },
                GetVrrInfo = (_, _) => failureStage == 5 ? -1 : NvApiNative.NvapiOk
            };
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend((out string error) => { error = null; return session; }, () => NvidiaVrrBackend.QueryDisplayVrrSupport(api));

            Assert.AreEqual(failureStage is not (0 or 7), backend.GetCapability().IsAvailable);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_RefusedWrite_ReturnsFalseWithoutThrowing()
        {
            var capabilitySession = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var session = new FakeNvidiaSession(initialValues: [0, 4, 0, 0, 0], saveResult: false);
            var sessions = new Queue<INvidiaDrsSession>([capabilitySession, session]);
            var backend = new NvidiaVrrBackend(
                (out string error) =>
                {
                    error = null;
                    return sessions.Dequeue();
                },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            Assert.IsTrue(backend.GetCapability().HasNvidia);
            Assert.IsTrue(capabilitySession.Disposed);
            Assert.AreEqual(0, capabilitySession.SaveAttempts);
            Assert.IsFalse(backend.Apply(VrrMode.OnFullscreenOnly));
            Assert.IsTrue(session.SaveAttempts > 0);
            Assert.IsTrue(session.Disposed);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_SaveThrowsUnauthorized_ReturnsFalseWithoutThrowing()
        {
            var session = new FakeNvidiaSession(initialValues: [0, 4, 0, 0, 0], throwOnSave: new UnauthorizedAccessException("Access denied"));
            var backend = new NvidiaVrrBackend(
                (out string error) =>
                {
                    error = null;
                    return session;
                },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            Assert.IsFalse(backend.Apply(VrrMode.On));
            Assert.IsTrue(session.Disposed);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_ModesetTimeout_ReturnsNonBlockingFailureWithoutApplyingStaleSnapshot()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var missing = FakeSnapshot.Create();
            var clock = new FakeClock();
            var watch = new FakeWatch(isListening: true, waitRemoved: true, waitArrived: false);
            var backend = CreateBackend([0, 4, 0, 0, 0], [initial, missing, missing, missing, missing], watch, clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
            Assert.AreEqual(0, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void NvidiaBackend_TargetReturnsDuringSettleAfterTimeout_RefusesLateRecovery(bool returnedBeforeTimeout)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var missing = FakeSnapshot.Create();
            var slower = FakeSnapshot.Create((11u, true, 60));
            var clock = new FakeClock();
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () =>
                {
                    if (session.SaveAttempts == 0 || initial.ApplyCount > 0)
                    {
                        return initial;
                    }

                    long elapsed = clock.TickCount64 - 1000;
                    return elapsed >= (returnedBeforeTimeout ? 3950 : 4100) ? slower : missing;
                },
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: false),
                clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.AreEqual(returnedBeforeTimeout ? 3 : 1, session.SaveAttempts);
            Assert.AreEqual(returnedBeforeTimeout ? 1 : 0, initial.ApplyCount);
            Assert.AreEqual(returnedBeforeTimeout, applied);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(3000, 1)]
        [DataRow(4100, 0)]
        public void NvidiaBackend_ReturnQueryThrows_PreservesMonitorReturnDeadline(int elapsed, int expectedRestores)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var clock = new FakeClock();
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            bool threw = false;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () =>
                {
                    if (session.SaveAttempts == 0 || initial.ApplyCount > 0)
                    {
                        return initial;
                    }

                    if (!threw)
                    {
                        threw = true;
                        clock.Sleep(elapsed);
                        throw new InvalidOperationException("Return query failed");
                    }

                    return slower;
                },
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: false),
                clock);

            Assert.IsFalse(backend.Apply(VrrMode.On));
            Assert.AreEqual(1, session.SaveAttempts);
            Assert.AreEqual(expectedRestores, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_UnavailableNotifications_VerifiesReturnAndWatchesRefresh()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var returned = FakeSnapshot.Create((11u, true, 144));
            var clock = new FakeClock();
            var watch = new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false);
            var snapshots = new Queue<IDisplaySnapshot>([initial, returned, returned, returned]);
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => snapshots.Count > 0 ? snapshots.Dequeue() : returned,
                _ => watch,
                clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsTrue(applied);
            Assert.AreEqual(5000L, clock.TickCount64);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_MissingTargetAfterModeset_ReturnsFailureWithoutApplyingSnapshot()
        {
            var initial = FakeSnapshot.Create((11u, true, 144), (22u, true, 120));
            var partial = FakeSnapshot.Create((11u, true, 144));
            var clock = new FakeClock();
            var watch = new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true);
            var backend = CreateBackend([0, 4, 0, 0, 0], [initial, partial, partial], watch, clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
            Assert.AreEqual(0, initial.ApplyCount);
            Assert.AreEqual(0, partial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_CrossedRefreshOnTwoNvidiaMonitors_RefusesToApplyEitherSnapshot()
        {
            var initial = FakeSnapshot.Create((11u, true, 144), (22u, true, 60));
            var crossed = FakeSnapshot.Create((11u, true, 60), (22u, true, 144));
            var clock = new FakeClock();
            var watch = new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true);
            var backend = CreateBackend([0, 4, 0, 0, 0], [initial, crossed, crossed], watch, clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
            Assert.AreEqual(0, initial.ApplyCount);
            Assert.AreEqual(0, crossed.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_UnrelatedDisplayChange_RefusesFullDesktopRestore()
        {
            var initial = FakeSnapshot.Create((11u, true, 144), (22u, false, 60));
            var unrelatedChanged = FakeSnapshot.Create((11u, true, 60), (22u, false, 75));
            var clock = new FakeClock();
            var watch = new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true);
            var backend = CreateBackend([0, 4, 0, 0, 0], [initial, unrelatedChanged, unrelatedChanged], watch, clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
            Assert.AreEqual(0, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_SnapshotQueryFailsDuringRecovery_ReturnsFailure()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var clock = new FakeClock();
            var watch = new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true);
            var backend = CreateBackend([0, 4, 0, 0, 0], [initial, initial, null], watch, clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_SlowerNvidiaRefreshComparableTopology_RestoresAndVerifiesReadback()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var verified = FakeSnapshot.Create((11u, true, 144));
            var clock = new FakeClock();
            var watch = new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true);
            var backend = CreateBackend([0, 4, 0, 0, 0], [initial, initial, initial, slower, verified, verified], watch, clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsTrue(applied);
            Assert.AreEqual(1, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_SameRefreshOnReturn_NoOpRestorationWithoutApply()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var current = FakeSnapshot.Create((11u, true, 144));
            var clock = new FakeClock();
            var watch = new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true);
            var backend = CreateBackend([0, 4, 0, 0, 0], [initial, current, current, current], watch, clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsTrue(applied);
            Assert.AreEqual(0, initial.ApplyCount);
            Assert.AreEqual(0, current.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(VrrMode.On)]
        [DataRow(VrrMode.Off)]
        public void NvidiaBackend_HdmiSameRefreshOnReturn_RedrawsOnceBeforeTheFinalSave(VrrMode target)
        {
            var saves = new List<int>();
            var session = new FakeNvidiaSession(target == VrrMode.On ? [0, 4, 0, 0, 0] : [2, 0, 1, 2, 1]);
            var initial = HdmiSnapshot(144, () => { saves.Add(session.SaveAttempts); return true; });

            Assert.IsTrue(CreateHdmiBackend(session, () => initial, new FakeClock()).Apply(target));
            CollectionAssert.AreEqual(new[] { 2 }, saves);
            Assert.AreEqual(3, session.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_HdmiSwitchBetweenOnModes_DoesNotRedraw()
        {
            var initial = HdmiSnapshot(144);

            Assert.IsTrue(CreateHdmiBackend(new FakeNvidiaSession([1, 0, 1, 1, 1]), () => initial, new FakeClock()).Apply(VrrMode.On));
            Assert.AreEqual(0, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_HdmiLowerRefreshOnReturn_RestoresOnce()
        {
            var initial = HdmiSnapshot(144);
            var lowered = HdmiSnapshot(60);
            bool returned = false;
            var clock = new FakeClock(_ => returned = true);

            Assert.IsTrue(CreateHdmiBackend(
                new FakeNvidiaSession([0, 4, 0, 0, 0]),
                () => returned && initial.ApplyCount == 0 ? lowered : initial,
                clock).Apply(VrrMode.On));
            Assert.AreEqual(1, initial.ApplyCount);
            Assert.AreEqual(0, lowered.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, 1)]
        [DataRow(true, 0)]
        public void NvidiaBackend_HdmiRedrawRefusedOrTooLate_KeepsTheChange(bool expired, int redraws)
        {
            var initial = HdmiSnapshot(144, () => false);
            var clock = new FakeClock();
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], onSave: attempt =>
            {
                if (expired && attempt == 2)
                    clock.Sleep(2500);
            });

            Assert.IsTrue(CreateHdmiBackend(session, () => initial, clock).Apply(VrrMode.On));
            Assert.AreEqual(redraws, initial.ApplyCount);
            Assert.AreEqual(3, session.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_HdmiSecondSaveFails_StillRedrawsTheReconnectedDisplay()
        {
            var initial = HdmiSnapshot(144);
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], failAtAttempt: 2);

            Assert.IsFalse(CreateHdmiBackend(session, () => initial, new FakeClock()).Apply(VrrMode.On));
            Assert.AreEqual(1, initial.ApplyCount);
            Assert.AreEqual(2, session.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public void NvidiaBackend_HdmiRedrawChangesDisplays_SkipsTheFinalSave(bool lost)
        {
            var changed = lost ? null : FakeSnapshot.Create((11u, true, 144), (12u, true, 144));
            var initial = HdmiSnapshot(144);
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);

            Assert.IsFalse(CreateHdmiBackend(session, () => initial.ApplyCount > 0 ? changed : initial, new FakeClock()).Apply(VrrMode.On));
            Assert.AreEqual(1, initial.ApplyCount);
            Assert.AreEqual(2, session.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(DisplayConfigVideoOutputTechnology.Hdmi, true, true)]
        [DataRow(DisplayConfigVideoOutputTechnology.Hdmi, false, false)]
        [DataRow(DisplayConfigVideoOutputTechnology.DisplayPortExternal, true, false)]
        [DataRow(DisplayConfigVideoOutputTechnology.Dvi, true, false)]
        public void DisplaySnapshot_HasNvidiaHdmiTarget_NeedsHdmiOnThisVendor(DisplayConfigVideoOutputTechnology technology, bool isVendor, bool expected)
        {
            var hdmi = CreateCcdPath(1u, 11u, 144u, 1u, 0u, 1u);
            hdmi.targetInfo.outputTechnology = technology;
            var other = CreateCcdPath(1u, 12u, 144u, 1u, 0u, 1u);
            other.targetInfo.adapterId.LowPart = 2u;
            other.targetInfo.outputTechnology = DisplayConfigVideoOutputTechnology.DisplayPortExternal;

            var snapshot = VrrRecoveryBackend.DisplaySnapshot.Create([other, hdmi], [], luid => luid.LowPart == 2u || isVendor, _ => "monitor");

            Assert.AreEqual(expected, snapshot.HasNvidiaHdmiTarget());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvApiNative_MissingExportOrRequiredDelegate_FreesLoadedLibrary()
        {
            var fakeHandle = new IntPtr(0x1234);
            int freedCount = 0;

            var missingExport = NvApiNative.TryLoadFromLibrary(_ => fakeHandle, (_, _) => IntPtr.Zero, _ => freedCount++);

            Assert.IsNull(missingExport);
            Assert.AreEqual(1, freedCount);

            freedCount = 0;
            var missingDelegate = NvApiNative.TryLoadFromLibrary(_ => fakeHandle, (_, _) => new IntPtr(0x5678), _ => freedCount++, _ => _ => IntPtr.Zero);

            Assert.IsNull(missingDelegate);
            Assert.AreEqual(1, freedCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DrsSession_OpenAndDispose_BalancesInitializeAndUnloadAndChecksDestroySession()
        {
            var fake = new FakeNvApiState { DestroyStatus = -1 };
            using (var session = NvidiaVrrBackend.OpenDrsSession(() => fake.Api, out string error))
            {
                Assert.IsNotNull(session);
                Assert.IsNull(error);
                Assert.AreEqual(1, fake.InitializeCount);
                Assert.AreEqual(1, fake.CreateSessionCount);
                Assert.AreEqual(0, fake.UnloadCount);
            }

            Assert.AreEqual(1, fake.DestroySessionCount);
            Assert.AreEqual(1, fake.UnloadCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DrsSession_CreateSessionOrReloadFails_BalancesUnloadWithoutLeaking()
        {
            var createFails = new FakeNvApiState { CreateSessionStatus = -1 };
            Assert.IsNull(NvidiaVrrBackend.OpenDrsSession(() => createFails.Api, out _));
            Assert.AreEqual(1, createFails.InitializeCount);
            Assert.AreEqual(1, createFails.UnloadCount);

            var reloadFails = new FakeNvApiState { LoadSettingsStatus = -1 };
            Assert.IsNull(NvidiaVrrBackend.OpenDrsSession(() => reloadFails.Api, out _));
            Assert.AreEqual(1, reloadFails.InitializeCount);
            Assert.AreEqual(1, reloadFails.DestroySessionCount);
            Assert.AreEqual(1, reloadFails.UnloadCount);

            var initFails = new FakeNvApiState { InitializeStatus = -1 };
            Assert.IsNull(NvidiaVrrBackend.OpenDrsSession(() => initFails.Api, out _));
            Assert.AreEqual(1, initFails.InitializeCount);
            Assert.AreEqual(0, initFails.UnloadCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task NvidiaBackend_ConcurrentCapabilityAndApply_CoordinatesWithoutLeaking()
        {
            var fake = new FakeNvApiState();
            var backend = new NvidiaVrrBackend(
                (out string error) => NvidiaVrrBackend.OpenDrsSession(() => fake.Api, out error),
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            var tasks = Enumerable.Range(0, 8).Select(i => Task.Run(() =>
            {
                if (i % 2 == 0)
                {
                    Assert.IsTrue(backend.GetCapability().HasNvidia);
                }
                else
                {
                    Assert.IsTrue(backend.Apply(VrrMode.Off));
                }
            })).ToArray();

            await Task.WhenAll(tasks);

            Assert.AreEqual(fake.InitializeCount, fake.UnloadCount);
            Assert.AreEqual(fake.CreateSessionCount, fake.DestroySessionCount);
            Assert.IsGreaterThanOrEqualTo(8, fake.InitializeCount);
            Assert.AreEqual(1, fake.MaxOpen);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_InvalidTargetMode_RefusesWithoutOpeningSession()
        {
            bool opened = false;
            var backend = new NvidiaVrrBackend((out string error) =>
            {
                opened = true;
                error = null;
                return new FakeNvidiaSession([0, 4, 0, 0, 0]);
            });

            bool applied = backend.Apply((VrrMode)99);

            Assert.IsFalse(applied);
            Assert.IsFalse(opened);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_NoOpWhenAlreadyAtTarget_ReturnsTrueWithoutSaving()
        {
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsTrue(applied);
            Assert.AreEqual(0, session.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(2, false)]
        [DataRow(2, true)]
        [DataRow(3, false)]
        [DataRow(3, true)]
        public void NvidiaBackend_LaterSaveFails_RestoresRefreshRateAndReturnsFalse(int failedSave, bool throws)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            bool dropped = false;
            var session = new FakeNvidiaSession(
                [0, 4, 0, 0, 0],
                failAtAttempt: throws ? 0 : failedSave,
                throwAtAttempt: throws ? failedSave : 0,
                onSave: attempt => dropped |= attempt == failedSave);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => dropped && initial.ApplyCount == 0 ? slower : initial,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            Assert.IsFalse(backend.Apply(VrrMode.On));
            Assert.AreEqual(failedSave, session.SaveAttempts);
            Assert.AreEqual(1, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_ReloadFailsAfterSave_ReturnsFalse()
        {
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], reloadResult: false);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            Assert.IsFalse(backend.Apply(VrrMode.On));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(VrrMode.Off, VrrMode.On)]
        [DataRow(VrrMode.Off, VrrMode.OnFullscreenOnly)]
        [DataRow(VrrMode.On, VrrMode.OnFullscreenOnly)]
        [DataRow(VrrMode.OnFullscreenOnly, VrrMode.On)]
        [DataRow(VrrMode.On, VrrMode.Off)]
        [DataRow(VrrMode.OnFullscreenOnly, VrrMode.Off)]
        public void NvidiaBackend_AllValidTransitions_Succeed(VrrMode start, VrrMode target)
        {
            uint[] initial = start switch
            {
                VrrMode.Off => [0, 4, 0, 0, 0],
                VrrMode.OnFullscreenOnly => [1, 0, 1, 1, 1],
                _ => [2, 0, 1, 2, 1]
            };
            var session = new FakeNvidiaSession(initial);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            Assert.IsTrue(backend.Apply(target));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_FullApplyWithFakeNativeDelegates_ExecutesSaveReloadRecoveryAndDisposeInOrder()
        {
            var events = new List<string>();
            var settings = new Dictionary<uint, uint>();
            var api = new NvApiNative.Api
            {
                Initialize = () => { events.Add("Initialize"); return NvApiNative.NvapiOk; },
                Unload = () => { events.Add("Unload"); return NvApiNative.NvapiOk; },
                CreateSession = (out IntPtr s) => { events.Add("CreateSession"); s = new IntPtr(0x100); return NvApiNative.NvapiOk; },
                DestroySession = _ => { events.Add("DestroySession"); return NvApiNative.NvapiOk; },
                LoadSettings = _ => { events.Add("LoadSettings"); return NvApiNative.NvapiOk; },
                SaveSettings = _ => { events.Add("SaveSettings"); return NvApiNative.NvapiOk; },
                GetBaseProfile = (IntPtr _, out IntPtr p) => { events.Add("GetBaseProfile"); p = new IntPtr(0x200); return NvApiNative.NvapiOk; },
                GetSetting = (_, _, id, buffer) =>
                {
                    if (!settings.TryGetValue(id, out uint value))
                    {
                        return NvApiNative.NvapiSettingNotFound;
                    }
                    BitConverter.TryWriteBytes(buffer.AsSpan(NvApiNative.SettingTypeOffset), NvApiNative.DwordType);
                    BitConverter.TryWriteBytes(buffer.AsSpan(NvApiNative.CurrentValueOffset), value);
                    return NvApiNative.NvapiOk;
                },
                SetSetting = (_, _, buffer) =>
                {
                    uint id = BitConverter.ToUInt32(buffer, NvApiNative.SettingIdOffset);
                    settings[id] = NvApiNative.ReadCurrentValue(buffer);
                    return NvApiNative.NvapiOk;
                }
            };

            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var verified = FakeSnapshot.Create((11u, true, 144));
            var snapshots = new Queue<IDisplaySnapshot>([initial, initial, initial, slower, verified, verified]);
            var backend = new NvidiaVrrBackend(
                (out string error) => NvidiaVrrBackend.OpenDrsSession(() => api, out error),
                () => [true],
                () =>
                {
                    events.Add("QuerySnapshot");
                    return snapshots.Count > 0 ? snapshots.Dequeue() : verified;
                },
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true, onWaitRemoved: () => events.Add("WaitRemoved")),
                new FakeClock());

            bool applied = backend.Apply(VrrMode.Off);

            Assert.IsTrue(applied);
            Assert.AreEqual(1, initial.ApplyCount);
            Assert.IsTrue(events.IndexOf("Initialize") < events.IndexOf("CreateSession"));
            Assert.IsTrue(events.IndexOf("SaveSettings") < events.IndexOf("WaitRemoved"));
            Assert.IsTrue(events.LastIndexOf("LoadSettings") > events.LastIndexOf("SaveSettings"));
            Assert.IsTrue(events.IndexOf("DestroySession") < events.IndexOf("Unload"));
            Assert.AreEqual(0u, settings[GsyncPlan.SettingIds[GsyncPlan.ApplicationMode]]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DrsSession_ReloadThrows_DestroysSessionAndUnloadsOnce()
        {
            var loadThrows = new FakeNvApiState { ThrowOnLoadSettings = new InvalidOperationException("load boom") };
            Assert.ThrowsExactly<InvalidOperationException>(() => NvidiaVrrBackend.OpenDrsSession(() => loadThrows.Api, out _));
            Assert.AreEqual(1, loadThrows.DestroySessionCount);
            Assert.AreEqual(1, loadThrows.UnloadCount);

            var baseProfileThrows = new FakeNvApiState { ThrowOnGetBaseProfile = new InvalidOperationException("profile boom") };
            Assert.ThrowsExactly<InvalidOperationException>(() => NvidiaVrrBackend.OpenDrsSession(() => baseProfileThrows.Api, out _));
            Assert.AreEqual(1, baseProfileThrows.DestroySessionCount);
            Assert.AreEqual(1, baseProfileThrows.UnloadCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvApiNative_BindOrResolveThrows_FreesLoadedLibraryOnce()
        {
            var fakeHandle = new IntPtr(0x1234);
            int freedCount = 0;

            Assert.ThrowsExactly<InvalidOperationException>(() => NvApiNative.TryLoadFromLibrary(
                _ => fakeHandle,
                (_, _) => throw new InvalidOperationException("export boom"),
                _ => freedCount++));
            Assert.AreEqual(1, freedCount);

            freedCount = 0;
            Assert.ThrowsExactly<InvalidOperationException>(() => NvApiNative.TryLoadFromLibrary(
                _ => fakeHandle,
                (_, _) => new IntPtr(0x5678),
                _ => freedCount++,
                _ => throw new InvalidOperationException("bind boom")));
            Assert.AreEqual(1, freedCount);

            freedCount = 0;
            Assert.ThrowsExactly<InvalidOperationException>(() => NvApiNative.TryLoadFromLibrary(
                _ => fakeHandle,
                (_, _) => new IntPtr(0x5678),
                _ => freedCount++,
                _ => _ => throw new InvalidOperationException("resolve boom")));
            Assert.AreEqual(1, freedCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_RecoveryThrowsAfterGroup0_SuppressesRemainingGroupsAndReturnsFalse()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => initial,
                _ => new FakeWatch(
                    isListening: true,
                    waitRemoved: true,
                    waitArrived: true,
                    onWaitRemoved: () => throw new InvalidOperationException("watch boom")),
                new FakeClock());

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
            Assert.AreEqual(1, session.SaveAttempts);
            Assert.IsTrue(session.Disposed);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void NvidiaBackend_ReturnSettleThrows_PreservesRemainingRecoveryWindow(bool expired)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var clock = new FakeClock();
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            int queries = 0;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () =>
                {
                    queries++;
                    if (queries == 1)
                    {
                        return initial;
                    }

                    if (queries == 2)
                    {
                        if (expired)
                            clock.Sleep(2500);

                        throw new InvalidOperationException("return snapshot failed");
                    }

                    return initial.ApplyCount == 0 ? slower : initial;
                },
                _ => new FakeWatch(false, false, false),
                clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
            Assert.AreEqual(1, session.SaveAttempts);
            Assert.AreEqual(expired ? 0 : 1, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_FirstGroupUncertainSave_ChecksReadbackAndRecoversDisplay()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var restored = FakeSnapshot.Create((11u, true, 144));
            var snapshots = new Queue<IDisplaySnapshot>([initial, slower, slower, slower, restored]);
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], failAtAttempt: 1, mutateBeforeFailure: true);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => snapshots.Count > 0 ? snapshots.Dequeue() : restored,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
            Assert.AreEqual(1, session.ReloadAttempts);
            Assert.AreEqual(1, session.SaveAttempts);
            Assert.AreEqual(1, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(600, 1)]
        [DataRow(200, 2)]
        public void NvidiaBackend_ReturnSettleChangesTopology_SuppressesFurtherDriverWrites(int settleMs, int expectedSaves)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var lost = FakeSnapshot.Create();
            IDisplaySnapshot active = initial;
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var clock = new FakeClock(onSleep: ms =>
            {
                if (ms == settleMs)
                    active = lost;
            });
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => active,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            Assert.IsFalse(backend.Apply(VrrMode.On));
            Assert.AreEqual(expectedSaves, session.SaveAttempts);
            Assert.AreEqual(0, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_MissingPreModesetSnapshot_RefusesBeforeSave()
        {
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => null,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            Assert.IsFalse(backend.Apply(VrrMode.On));
            Assert.AreEqual(0, session.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_PostSaveReadbackMismatch_ReturnsFalse()
        {
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], readbackOverride: [0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_KeepRefreshRateRecoversDuringSettle_SkipsApplyAndWatchesToDeadline()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var recovered = FakeSnapshot.Create((11u, true, 144));
            IDisplaySnapshot active = initial;
            bool inKeepRefresh = false;
            var clock = new FakeClock(onSleep: ms =>
            {
                if (ms == 200)
                {
                    inKeepRefresh = true;
                    active = slower;
                }
                else if (inKeepRefresh && ms == 600 && ReferenceEquals(active, slower))
                {
                    active = recovered;
                }
            });
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => active,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsTrue(applied);
            Assert.AreEqual(0, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_KeepRefreshRateTargetLostDuringSettle_FailsClosedWithoutApply()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var lost = FakeSnapshot.Create();
            IDisplaySnapshot active = initial;
            bool inKeepRefresh = false;
            var clock = new FakeClock(onSleep: ms =>
            {
                if (ms == 200)
                {
                    inKeepRefresh = true;
                    active = slower;
                }
                else if (inKeepRefresh && ms == 600 && ReferenceEquals(active, slower))
                {
                    active = lost;
                }
            });
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => active,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsFalse(applied);
            Assert.AreEqual(0, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(1, 0)]
        [DataRow(1, 1)]
        [DataRow(1, 2)]
        [DataRow(2, 0)]
        [DataRow(2, 1)]
        [DataRow(2, 2)]
        public void NvidiaBackend_StagingOutlastsWatch_RequiresFreshRecoveryEvidenceBeforePersistence(int group, int evidence)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var missing = FakeSnapshot.Create();
            IDisplaySnapshot active = initial;
            var clock = new FakeClock();
            var fake = new FakeNvApiState();
            var api = fake.Api;
            var setSetting = api.SetSetting;
            int saves = 0;
            int delayedStages = 0;
            uint delayedId = GsyncPlan.SettingIds[group == 1 ? GsyncPlan.GlobalFeature : GsyncPlan.GlobalMode];
            api.SetSetting = (session, profile, buffer) =>
            {
                int status = setSetting(session, profile, buffer);
                if (BitConverter.ToUInt32(buffer, NvApiNative.SettingIdOffset) == delayedId)
                {
                    delayedStages++;
                    clock.Sleep(2500);
                    active = evidence switch
                    {
                        0 => slower,
                        1 => initial,
                        _ => missing
                    };
                }

                return status;
            };
            api.SaveSettings = _ =>
            {
                saves++;
                return NvApiNative.NvapiOk;
            };
            var backend = new NvidiaVrrBackend(
                (out string error) => NvidiaVrrBackend.OpenDrsSession(() => api, out error),
                () => [true],
                () => active,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            bool applied = backend.Apply(VrrMode.Off);

            Assert.AreEqual(1, delayedStages);
            Assert.AreEqual(0, initial.ApplyCount);
            Assert.AreEqual(evidence == 1, applied);
            Assert.AreEqual(evidence == 1 ? 3 : group, saves);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void NvidiaBackend_ReturnSettleOutlastsWatch_RefusesIntermediateSaveWhenSlower(bool recovered)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var clock = new FakeClock();
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () =>
                {
                    if (clock.TickCount64 == 1600)
                    {
                        clock.Sleep(1900);
                        return recovered ? initial : slower;
                    }

                    return clock.TickCount64 < 3500 || recovered ? initial : slower;
                },
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.AreEqual(0, initial.ApplyCount);
            Assert.AreEqual(recovered, applied);
            Assert.AreEqual(recovered ? 3 : 1, session.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void NvidiaBackend_IntermediateSaveOutlastsWatch_DoesNotRestore(bool recovered)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            IDisplaySnapshot active = initial;
            var clock = new FakeClock();
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], onSave: attempt =>
            {
                if (attempt != 2) return;

                clock.Sleep(2500);
                active = recovered ? initial : slower;
            });
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => initial.ApplyCount > 0 ? initial : active,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.AreEqual(0, initial.ApplyCount);
            Assert.AreEqual(recovered, applied);
            Assert.AreEqual(recovered ? 3 : 2, session.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void NvidiaBackend_ExpiredPersistenceImprovementThenDrop_PreservesBestRefresh(bool drops)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var faster = FakeSnapshot.Create((11u, true, 165));
            IDisplaySnapshot active = initial;
            var clock = new FakeClock();
            var fake = new FakeNvApiState();
            var api = fake.Api;
            var setSetting = api.SetSetting;
            int saves = 0;
            api.SetSetting = (session, profile, buffer) =>
            {
                int status = setSetting(session, profile, buffer);
                if (BitConverter.ToUInt32(buffer, NvApiNative.SettingIdOffset) == GsyncPlan.SettingIds[GsyncPlan.GlobalMode])
                {
                    clock.Sleep(2500);
                    active = faster;
                }

                return status;
            };
            api.SaveSettings = _ =>
            {
                saves++;
                if (saves == 3 && drops)
                    active = initial;

                return NvApiNative.NvapiOk;
            };
            var backend = new NvidiaVrrBackend(
                (out string error) => NvidiaVrrBackend.OpenDrsSession(() => api, out error),
                () => [true],
                () => active,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            bool applied = backend.Apply(VrrMode.Off);

            Assert.AreEqual(!drops, applied);
            Assert.AreEqual(3, saves);
            Assert.AreEqual(0, initial.ApplyCount);
            Assert.AreEqual(0, faster.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_PostRedrawImprovementThenDrop_RestoresBestRefresh()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var faster = FakeSnapshot.Create((11u, true, 165));
            IDisplaySnapshot active = initial;
            var clock = new FakeClock(onSleep: ms =>
            {
                if (ms == 200)
                    active = faster;
            });
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], onSave: attempt =>
            {
                if (attempt == 3)
                    active = initial;
            });
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => faster.ApplyCount > 0 ? faster : active,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            Assert.IsTrue(backend.Apply(VrrMode.On));
            Assert.AreEqual(1, faster.ApplyCount);
            Assert.AreEqual(0, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void NvidiaBackend_PostRedrawSettleOutlastsWatch_RefusesFinalSaveWhenSlower(bool recovered)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            IDisplaySnapshot active = initial;
            var clock = new FakeClock(onSleep: ms =>
            {
                if (ms == 200)
                    active = recovered ? initial : slower;
            });
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], onSave: attempt =>
            {
                if (attempt == 2)
                    clock.Sleep(1750);
            });
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => active,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.AreEqual(0, initial.ApplyCount);
            Assert.AreEqual(recovered, applied);
            Assert.AreEqual(recovered ? 3 : 2, session.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_FinalSaveOutlastsWatchAndTargetDisappears_FailsClosed()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            IDisplaySnapshot active = initial;
            var clock = new FakeClock();
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], onSave: attempt =>
            {
                if (attempt != 3) return;

                clock.Sleep(3000);
                active = FakeSnapshot.Create();
            });
            var backend = new NvidiaVrrBackend((out string error) => { error = null; return session; }, () => [true], () => active, _ => null, clock);

            Assert.IsFalse(backend.Apply(VrrMode.On));
            Assert.AreEqual(3, session.SaveAttempts);
            Assert.AreEqual(0, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void NvidiaBackend_RefreshSettleCrossesDeadline_DoesNotRestore(bool recovers)
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            IDisplaySnapshot active = initial;
            bool finalSave = false;
            var clock = new FakeClock(onSleep: ms =>
            {
                if (finalSave && ms == 600 && recovers)
                    active = initial;
            });
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0], onSave: attempt =>
            {
                if (attempt != 3) return;

                finalSave = true;
                clock.Sleep(1400);
                active = slower;
            });
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => initial.ApplyCount > 0 ? initial : active,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock);

            bool applied = backend.Apply(VrrMode.On);

            Assert.AreEqual(0, initial.ApplyCount);
            Assert.AreEqual(recovers, applied);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_KeepRefreshRateSecondDropBeforeDeadline_RestoresBothDrops()
        {
            var initial = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var restored = FakeSnapshot.Create((11u, true, 144));
            var snapshots = new Queue<IDisplaySnapshot>([initial, initial, initial, initial, initial, slower, slower, restored, slower, slower, restored]);
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => snapshots.Count > 0 ? snapshots.Dequeue() : restored,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock());

            bool applied = backend.Apply(VrrMode.On);

            Assert.IsTrue(applied);
            Assert.AreEqual(2, initial.ApplyCount);
        }

        #endregion

        #region Display snapshots and monitor return

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_UnchangedRateGeometryOrPositionChange_RefusesComparableTopology()
        {
            var baseline = CreateCcdSnapshot([(1u, 11u, 144u, 1u, 2560, 1440, 0, 0), (2u, 22u, 60u, 1u, 1920, 1080, 2560, 0)]);
            var movedSecond = CreateCcdSnapshot([(1u, 11u, 60u, 1u, 2560, 1440, 0, 0), (2u, 22u, 60u, 1u, 1920, 1080, 0, 1440)]);
            var resizedSecond = CreateCcdSnapshot([(1u, 11u, 60u, 1u, 2560, 1440, 0, 0), (2u, 22u, 60u, 1u, 1280, 720, 2560, 0)]);

            Assert.IsFalse(baseline.HasComparableTopology(movedSecond));
            Assert.IsFalse(baseline.HasComparableTopology(resizedSecond));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_SourceLuidChange_RefusesComparableTopology()
        {
            var baseline = CreateCcdSnapshot([(1u, 11u, 144u, 1u, 2560, 1440, 0, 0)]);
            var changedPath = CreateCcdPath(2u, 11u, 144u, 1u, 0, 1);
            var changedSourceLuid = VrrRecoveryBackend.DisplaySnapshot.Create(
                [changedPath],
                [CreateSourceMode(2u, 2560, 1440, 0, 0), CreateTargetMode(1u, 2560, 1440)],
                _ => true,
                _ => @"\\?\DISPLAY#MAN1001#11",
                (_, _) => throw new InvalidOperationException("Unexpected display restore"));

            Assert.IsTrue(baseline.HasComparableTopology(baseline));
            Assert.IsTrue(changedSourceLuid.HasComparableTopology(changedSourceLuid));
            Assert.IsFalse(baseline.HasComparableTopology(changedSourceLuid));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_VirtualModeCloneGroupOrDesktopModeChange_RefusesComparableTopology()
        {
            var modes = new[]
            {
                CreateSourceMode(1u, 2560, 1440, 0, 0),
                CreateTargetMode(1u, 2560, 1440),
                CreateDesktopImageMode(1u, 2560, 1440),
                CreateDesktopImageMode(1u, 2560, 1440)
            };
            var baselinePath = CreateCcdPath(1u, 11u, 144u, 1u, (0u << 16) | 1u, (1u << 16) | 2u);
            baselinePath.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;

            var sameVirtualPath = CreateCcdPath(1u, 11u, 60u, 1u, (0u << 16) | 1u, (1u << 16) | 2u);
            sameVirtualPath.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;

            var changedCloneGroupPath = CreateCcdPath(1u, 11u, 60u, 1u, (0u << 16) | 3u, (1u << 16) | 2u);
            changedCloneGroupPath.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;

            var changedDesktopModePath = CreateCcdPath(1u, 11u, 60u, 1u, (0u << 16) | 1u, (1u << 16) | 3u);
            changedDesktopModePath.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;

            var baseline = VrrRecoveryBackend.DisplaySnapshot.Create([baselinePath], modes, luid => luid.LowPart == 1u, _ => @"\\?\DISPLAY#MAN1001#11");
            var sameVirtual = VrrRecoveryBackend.DisplaySnapshot.Create([sameVirtualPath], modes, luid => luid.LowPart == 1u, _ => @"\\?\DISPLAY#MAN1001#11");
            var changedCloneGroup = VrrRecoveryBackend.DisplaySnapshot.Create(
                [changedCloneGroupPath],
                modes,
                luid => luid.LowPart == 1u,
                _ => @"\\?\DISPLAY#MAN1001#11");
            var changedDesktopMode = VrrRecoveryBackend.DisplaySnapshot.Create(
                [changedDesktopModePath],
                modes,
                luid => luid.LowPart == 1u,
                _ => @"\\?\DISPLAY#MAN1001#11");

            Assert.IsTrue(baseline.HasComparableTopology(sameVirtual));
            Assert.IsFalse(baseline.HasComparableTopology(changedCloneGroup));
            Assert.IsFalse(baseline.HasComparableTopology(changedDesktopMode));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_VirtualModeInvalidOrWrongTypeDesktopMode_RefusesComparableTopology()
        {
            var modes = new[]
            {
                CreateSourceMode(1u, 2560, 1440, 0, 0),
                CreateTargetMode(1u, 2560, 1440),
                CreateDesktopImageMode(1u, 2560, 1440)
            };

            var outOfBoundsPath = CreateCcdPath(1u, 11u, 144u, 1u, (0u << 16) | 1u, (1u << 16) | 99u);
            outOfBoundsPath.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;

            var wrongTypePath = CreateCcdPath(1u, 11u, 144u, 1u, (0u << 16) | 1u, (1u << 16) | 0u);
            wrongTypePath.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;

            var invalidDesktopIdxPath = CreateCcdPath(1u, 11u, 144u, 1u, (0u << 16) | 1u, (1u << 16) | DisplayconfigPathSourceModeIdxInvalid);
            invalidDesktopIdxPath.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;

            var outOfBounds = VrrRecoveryBackend.DisplaySnapshot.Create([outOfBoundsPath], modes, luid => luid.LowPart == 1u, _ => @"\\?\DISPLAY#MAN1001#11");
            var wrongType = VrrRecoveryBackend.DisplaySnapshot.Create([wrongTypePath], modes, luid => luid.LowPart == 1u, _ => @"\\?\DISPLAY#MAN1001#11");
            var invalidDesktopIdx = VrrRecoveryBackend.DisplaySnapshot.Create(
                [invalidDesktopIdxPath],
                modes,
                luid => luid.LowPart == 1u,
                _ => @"\\?\DISPLAY#MAN1001#11");

            Assert.IsFalse(outOfBounds.HasComparableTopology(outOfBounds));
            Assert.IsFalse(wrongType.HasComparableTopology(wrongType));
            Assert.IsTrue(invalidDesktopIdx.HasComparableTopology(invalidDesktopIdx));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_VirtualModeDesktopImageGeometryOrClipChange_RefusesComparableTopology()
        {
            var path = CreateCcdPath(1u, 11u, 144u, 1u, (0u << 16) | 1u, (1u << 16) | 2u);
            path.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;

            var baselineModes = new[]
            {
                CreateSourceMode(1u, 2560, 1440, 0, 0),
                CreateTargetMode(1u, 2560, 1440),
                CreateDesktopImageMode(1u, 2560, 1440)
            };
            var changedSourceSizeModes = new[]
            {
                CreateSourceMode(1u, 2560, 1440, 0, 0),
                CreateTargetMode(1u, 2560, 1440),
                CreateDesktopImageMode(1u, 1920, 1080, regionRight: 2560, regionBottom: 1440, clipRight: 2560, clipBottom: 1440)
            };
            var changedRegionModes = new[]
            {
                CreateSourceMode(1u, 2560, 1440, 0, 0),
                CreateTargetMode(1u, 2560, 1440),
                CreateDesktopImageMode(1u, 2560, 1440, regionRight: 1920, regionBottom: 1080, clipRight: 2560, clipBottom: 1440)
            };
            var changedClipModes = new[]
            {
                CreateSourceMode(1u, 2560, 1440, 0, 0),
                CreateTargetMode(1u, 2560, 1440),
                CreateDesktopImageMode(1u, 2560, 1440, regionRight: 2560, regionBottom: 1440, clipRight: 1920, clipBottom: 1080)
            };

            var baseline = VrrRecoveryBackend.DisplaySnapshot.Create([path], baselineModes, luid => luid.LowPart == 1u, _ => @"\\?\DISPLAY#MAN1001#11");
            var changedSourceSize = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                changedSourceSizeModes,
                luid => luid.LowPart == 1u,
                _ => @"\\?\DISPLAY#MAN1001#11");
            var changedRegion = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                changedRegionModes,
                luid => luid.LowPart == 1u,
                _ => @"\\?\DISPLAY#MAN1001#11");
            var changedClip = VrrRecoveryBackend.DisplaySnapshot.Create([path], changedClipModes, luid => luid.LowPart == 1u, _ => @"\\?\DISPLAY#MAN1001#11");

            Assert.IsFalse(baseline.HasComparableTopology(changedSourceSize));
            Assert.IsFalse(baseline.HasComparableTopology(changedRegion));
            Assert.IsFalse(baseline.HasComparableTopology(changedClip));
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        [TestCategory("Unit")]
        public void DisplaySnapshot_VirtualModeDesktopImageIdentityChange_RefusesComparableTopology(bool changeAdapter)
        {
            var path = CreateCcdPath(1u, 11u, 144u, 1u, (0u << 16) | 1u, (1u << 16) | 2u);
            path.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;
            var source = CreateSourceMode(1u, 2560, 1440, 0, 0);
            var target = CreateTargetMode(1u, 2560, 1440);
            var desktop = CreateDesktopImageMode(1u, 2560, 1440);
            var changed = desktop;
            if (changeAdapter)
                changed.adapterId.LowPart = 2u;
            else
                changed.id = 99u;

            var baseline = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                [source, target, desktop],
                _ => true,
                _ => "monitor",
                (_, _) => throw new InvalidOperationException("Unexpected display restore"));
            var other = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                [source, target, changed],
                _ => true,
                _ => "monitor",
                (_, _) => throw new InvalidOperationException("Unexpected display restore"));

            Assert.IsTrue(baseline.HasComparableTopology(baseline));
            Assert.IsFalse(baseline.HasComparableTopology(other));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(2)]
        [DataRow(3)]
        public void DisplaySnapshot_InvalidDesktopImageGeometry_RefusesRecovery(int invalidField)
        {
            var path = CreateCcdPath(1u, 11u, 144u, 1u, (0u << 16) | 1u, (1u << 16) | 2u);
            path.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;
            var desktop = CreateDesktopImageMode(1u, 2560, 1440);
            var image = desktop.modeInfo.desktopImageInfo;
            switch (invalidField)
            {
                case 0:
                    image.PathSourceSize.x = 0;
                    break;
                case 1:
                    image.PathSourceSize.y = -1;
                    break;
                case 2:
                    image.DesktopImageRegion.right = image.DesktopImageRegion.left;
                    break;
                case 3:
                    image.DesktopImageClip.bottom = image.DesktopImageClip.top - 1;
                    break;
            }
            desktop.modeInfo.desktopImageInfo = image;
            var snapshot = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                [CreateSourceMode(1u, 2560, 1440, 0, 0), CreateTargetMode(1u, 2560, 1440), desktop],
                _ => true,
                _ => "monitor",
                (_, _) => throw new InvalidOperationException("Unexpected display restore"));

            Assert.IsFalse(snapshot.HasComparableTopology(snapshot));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_MissingModeEntry_RefusesComparableTopology()
        {
            var baseline = CreateCcdSnapshot([(1u, 11u, 144u, 1u, 2560, 1440, 0, 0)]);
            var path = CreateCcdPath(1u, 11u, 60u, 1u, 0, DisplayconfigPathModeIdxInvalid);
            var missingTargetMode = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                [CreateSourceMode(1u, 2560, 1440, 0, 0)],
                luid => luid.LowPart == 1u,
                _ => @"\\?\DISPLAY#MAN1001#11");

            Assert.IsFalse(baseline.HasComparableTopology(missingTargetMode));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_ZeroDenominator_RefusesComparableTopology()
        {
            var baseline = CreateCcdSnapshot([(1u, 11u, 144u, 1u, 2560, 1440, 0, 0)]);
            var zeroDenom = CreateCcdSnapshot([(1u, 11u, 60u, 0u, 2560, 1440, 0, 0)]);

            Assert.IsFalse(baseline.HasComparableTopology(zeroDenom));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_DisappearingNvidiaAdapter_PreservesExpectedNvidiaTargetAndFailsPresent()
        {
            var baseline = CreateCcdSnapshot([(1u, 11u, 144u, 1u, 2560, 1440, 0, 0)]);
            var missingTarget = CreateCcdSnapshot([(2u, 22u, 60u, 1u, 1920, 1080, 0, 0)]);

            Assert.IsTrue(baseline.HasNvidiaTarget());
            Assert.IsFalse(baseline.NvidiaTargetsPresent(missingTarget));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_ProductionSnapshotFailedRestoreOrPostRestoreMismatch_ReturnsFalse()
        {
            int applyCount = 0;
            var baselineFailApply = CreateCcdSnapshot([(1u, 11u, 144u, 1u, 2560, 1440, 0, 0)], applyConfig: (_, _) => { applyCount++; return false; });
            var slower = CreateCcdSnapshot([(1u, 11u, 60u, 1u, 2560, 1440, 0, 0)]);
            var backendFail = CreateBackend(
                [0, 4, 0, 0, 0],
                [baselineFailApply, baselineFailApply, baselineFailApply, slower],
                new FakeWatch(true, true, true),
                new FakeClock());

            Assert.IsFalse(backendFail.Apply(VrrMode.On));
            Assert.AreEqual(1, applyCount);

            var baselineMismatch = CreateCcdSnapshot([(1u, 11u, 144u, 1u, 2560, 1440, 0, 0)], applyConfig: (_, _) => true);
            var backendMismatch = CreateBackend(
                [0, 4, 0, 0, 0],
                [baselineMismatch, baselineMismatch, baselineMismatch, slower, slower],
                new FakeWatch(true, true, true),
                new FakeClock());

            Assert.IsFalse(backendMismatch.Apply(VrrMode.On));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_ProductionSnapshotNvidiaRefreshDropOnly_RestoresAndVerifies()
        {
            int applyCount = 0;
            var baseline = CreateCcdSnapshot(
                [(1u, 11u, 144u, 1u, 2560, 1440, 0, 0), (2u, 22u, 60u, 1u, 1920, 1080, 2560, 0)],
                applyConfig: (_, _) => { applyCount++; return true; });
            var slower = CreateCcdSnapshot([(1u, 11u, 60u, 1u, 2560, 1440, 0, 0), (2u, 22u, 60u, 1u, 1920, 1080, 2560, 0)]);
            var verified = CreateCcdSnapshot([(1u, 11u, 144u, 1u, 2560, 1440, 0, 0), (2u, 22u, 60u, 1u, 1920, 1080, 2560, 0)]);
            var backend = CreateBackend(
                [0, 4, 0, 0, 0],
                [baseline, baseline, baseline, slower, verified, verified],
                new FakeWatch(true, true, true),
                new FakeClock());

            Assert.IsTrue(backend.Apply(VrrMode.On));
            Assert.AreEqual(1, applyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_ChangedMonitorIdentityAtSameAddress_RefusesRecovery()
        {
            var path = CreateCcdPath(1u, 11u, 144u, 1u, 0, 1);
            var modes = new[] { CreateSourceMode(1u, 2560, 1440, 0, 0), CreateTargetMode(1u, 2560, 1440) };
            var baseline = VrrRecoveryBackend.DisplaySnapshot.Create([path], modes, _ => true, _ => @"\\?\DISPLAY#MAN1001#11", (_, _) => false);
            var replaced = VrrRecoveryBackend.DisplaySnapshot.Create([path], modes, _ => true, _ => @"\\?\DISPLAY#DEV1002#11", (_, _) => false);
            var unknown = VrrRecoveryBackend.DisplaySnapshot.Create([path], modes, _ => true, _ => null, (_, _) => false);

            Assert.IsFalse(baseline.NvidiaTargetsPresent(replaced));
            Assert.IsFalse(baseline.HasComparableTopology(replaced));
            Assert.IsFalse(baseline.HasComparableTopology(unknown));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_WrongReferencedModeIdentity_RefusesRecovery()
        {
            var path = CreateCcdPath(1u, 11u, 144u, 1u, 0, 1);
            var source = CreateSourceMode(1u, 2560, 1440, 0, 0);
            var target = CreateTargetMode(1u, 2560, 1440);
            target.id = 11u;
            var wrongSource = source;
            wrongSource.id = 22u;
            var wrongTarget = target;
            wrongTarget.adapterId.LowPart = 2u;
            var baseline = VrrRecoveryBackend.DisplaySnapshot.Create([path], [source, target], _ => true, _ => @"\\?\DISPLAY#MAN1001#11", (_, _) => false);
            var changedSource = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                [wrongSource, target],
                _ => true,
                _ => @"\\?\DISPLAY#MAN1001#11",
                (_, _) => false);
            var changedTarget = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                [source, wrongTarget],
                _ => true,
                _ => @"\\?\DISPLAY#MAN1001#11",
                (_, _) => false);

            Assert.IsTrue(baseline.HasComparableTopology(baseline));
            Assert.IsFalse(baseline.HasComparableTopology(changedSource));
            Assert.IsFalse(baseline.HasComparableTopology(changedTarget));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_UnrelatedSignalTimingChange_RefusesRecovery()
        {
            var path = CreateCcdPath(2u, 22u, 60u, 1u, 0, 1);
            var source = CreateSourceMode(2u, 1920, 1080, 0, 0);
            var target = CreateTargetMode(2u, 1920, 1080);
            target.id = 22u;
            target.modeInfo.targetMode.targetVideoSignalInfo.hSyncFreq = new DisplayConfigRational { Numerator = 67500, Denominator = 1 };
            target.modeInfo.targetMode.targetVideoSignalInfo.vSyncFreq = new DisplayConfigRational { Numerator = 60, Denominator = 1 };
            var changed = target;
            changed.modeInfo.targetMode.targetVideoSignalInfo.hSyncFreq.Numerator = 68000;
            var baseline = VrrRecoveryBackend.DisplaySnapshot.Create([path], [source, target], _ => false, _ => @"\\?\DISPLAY#MAN1001#22", (_, _) => false);
            var other = VrrRecoveryBackend.DisplaySnapshot.Create([path], [source, changed], _ => false, _ => @"\\?\DISPLAY#MAN1001#22", (_, _) => false);

            Assert.IsFalse(baseline.HasComparableTopology(other));
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(2)]
        [TestCategory("Unit")]
        public void DisplaySnapshot_InvalidSignalTiming_RefusesRecovery(int invalidField)
        {
            var path = CreateCcdPath(1u, 11u, 144u, 1u, 0, 1);
            var slowerPath = CreateCcdPath(1u, 11u, 60u, 1u, 0, 1);
            var source = CreateSourceMode(1u, 2560, 1440, 0, 0);
            var target = CreateTargetMode(1u, 2560, 1440);
            var invalid = target;
            if (invalidField == 1)
                invalid.modeInfo.targetMode.targetVideoSignalInfo.totalSize.cy = 1439;
            else if (invalidField == 0)
                invalid.modeInfo.targetMode.targetVideoSignalInfo.totalSize.cx = 0;
            else
                invalid.modeInfo.targetMode.targetVideoSignalInfo.pixelRate = 0;

            var baseline = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                [source, target],
                _ => true,
                _ => "monitor",
                (_, _) => throw new InvalidOperationException("Unexpected display restore"));
            var malformed = VrrRecoveryBackend.DisplaySnapshot.Create(
                [slowerPath],
                [source, invalid],
                _ => true,
                _ => "monitor",
                (_, _) => throw new InvalidOperationException("Unexpected display restore"));

            Assert.IsTrue(baseline.HasComparableTopology(baseline));
            Assert.IsFalse(baseline.HasComparableTopology(malformed));
            Assert.IsFalse(malformed.HasComparableTopology(baseline));
            Assert.IsFalse(malformed.HasComparableTopology(malformed));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("pixelFormat", 0u, false)]
        [DataRow("pixelFormat", 6u, false)]
        [DataRow("pixelFormat", uint.MaxValue, false)]
        [DataRow("pixelFormat", 1u, true)]
        [DataRow("pixelFormat", 4u, true)]
        [DataRow("pixelFormat", 5u, true)]
        [DataRow("rotation", 0u, false)]
        [DataRow("rotation", 5u, false)]
        [DataRow("rotation", uint.MaxValue, false)]
        [DataRow("rotation", 1u, true)]
        [DataRow("rotation", 2u, true)]
        [DataRow("rotation", 3u, true)]
        [DataRow("rotation", 4u, true)]
        [DataRow("scaling", 0u, false)]
        [DataRow("scaling", 6u, false)]
        [DataRow("scaling", 128u, true)]
        [DataRow("scaling", uint.MaxValue, false)]
        [DataRow("pathScan", 4u, false)]
        [DataRow("pathScan", 3u, true)]
        [DataRow("signalScan", uint.MaxValue, false)]
        [DataRow("signalScan", 3u, true)]
        [DataRow("videoStandard", 32u, false)]
        [DataRow("videoStandard", 254u, false)]
        [DataRow("videoStandard", 255u, true)]
        [DataRow("videoStandard", 0x10001u, true)]
        [DataRow("videoStandard", 0x3F0001u, true)]
        [DataRow("videoStandard", 0x400001u, false)]
        [DataRow("videoStandard", 0x80000001u, false)]
        [DataRow("output", 7u, false)]
        [DataRow("output", 18u, true)]
        [DataRow("output", 19u, false)]
        [DataRow("output", 0x80000000u, true)]
        [DataRow("output", uint.MaxValue, true)]
        [DataRow("flags", 0u, false)]
        [DataRow("flags", 0x21u, false)]
        [DataRow("sourceStatus", 2u, false)]
        [DataRow("sourceStatus", 1u, true)]
        [DataRow("targetStatus", 0x40u, false)]
        [DataRow("targetStatus", 0x20u, true)]
        public void DisplaySnapshot_PathAndSignalFields_RequireDefinedValues(string field, uint value, bool comparable)
        {
            var path = CreateCcdPath(1u, 11u, 144u, 1u, 0, 1);
            var source = CreateSourceMode(1u, 2560, 1440, 0, 0);
            var target = CreateTargetMode(1u, 2560, 1440);
            switch (field)
            {
                case "pixelFormat": source.modeInfo.sourceMode.pixelFormat = value; break;
                case "rotation": path.targetInfo.rotation = value; break;
                case "scaling": path.targetInfo.scaling = value; break;
                case "pathScan": path.targetInfo.scanLineOrdering = value; break;
                case "signalScan": target.modeInfo.targetMode.targetVideoSignalInfo.scanLineOrdering = value; break;
                case "videoStandard": target.modeInfo.targetMode.targetVideoSignalInfo.videoStandard = value; break;
                case "output": path.targetInfo.outputTechnology = (DisplayConfigVideoOutputTechnology)value; break;
                case "flags": path.flags = value; break;
                case "sourceStatus": path.sourceInfo.statusFlags = value; break;
                case "targetStatus": path.targetInfo.statusFlags = value; break;
            }

            var slowerPath = path;
            slowerPath.targetInfo.refreshRate.Numerator = 60;
            var baseline = VrrRecoveryBackend.DisplaySnapshot.Create(
                [path],
                [source, target],
                _ => true,
                _ => "monitor",
                (_, _) => throw new InvalidOperationException("Unexpected display restore"));
            var slower = VrrRecoveryBackend.DisplaySnapshot.Create(
                [slowerPath],
                [source, target],
                _ => true,
                _ => "monitor",
                (_, _) => throw new InvalidOperationException("Unexpected display restore"));

            Assert.AreEqual(comparable, baseline.HasComparableTopology(baseline));
            Assert.AreEqual(comparable, baseline.HasComparableTopology(slower));
            Assert.AreEqual(comparable, slower.HasComparableTopology(baseline));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplaySnapshot_PathPriorityChange_RefusesRecovery()
        {
            var baseline = CreateCcdSnapshot([(1u, 11u, 144u, 1u, 2560, 1440, 0, 0), (2u, 22u, 60u, 1u, 1920, 1080, 2560, 0)]);
            var reordered = CreateCcdSnapshot([(2u, 22u, 60u, 1u, 1920, 1080, 2560, 0), (1u, 11u, 60u, 1u, 2560, 1440, 0, 0)]);

            Assert.IsFalse(baseline.HasComparableTopology(reordered));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void DisplaySnapshot_QueryAndRestore_MatchVirtualModeAndRefreshFlags(bool virtualRefreshRateAware)
        {
            var expectedQuery = QueryDisplayConfigFlags.OnlyActivePaths | QueryDisplayConfigFlags.VirtualModeAware;
            var expectedApply = SetDisplayConfigFlags.Apply |
                                SetDisplayConfigFlags.UseSuppliedDisplayConfig |
                                SetDisplayConfigFlags.NoOptimization |
                                SetDisplayConfigFlags.VirtualModeAware;
            if (virtualRefreshRateAware)
            {
                expectedQuery |= QueryDisplayConfigFlags.VirtualRefreshRateAware;
                expectedApply |= SetDisplayConfigFlags.VirtualRefreshRateAware;
            }

            var path = CreateCcdPath(1u, 11u, 144u, 1u, 0xFFFFu, 0x1FFFFu);
            path.flags |= (uint)DisplayConfigPathInfoFlags.SupportVirtualMode;
            QueryDisplayConfigFlags sizeFlags = 0;
            QueryDisplayConfigFlags queryFlags = 0;
            SetDisplayConfigFlags applyFlags = 0;
            var snapshot = VrrRecoveryBackend.DisplaySnapshot.QueryCore(
                (QueryDisplayConfigFlags flags, out uint paths, out uint modes) =>
                {
                    sizeFlags = flags;
                    paths = 1;
                    modes = 2;
                    return 0;
                },
                (QueryDisplayConfigFlags flags, ref uint paths, DisplayConfigPathInfo[] pathArray,
                    ref uint modes, DisplayConfigModeInfo[] modeArray, IntPtr topology) =>
                {
                    queryFlags = flags;
                    pathArray[0] = path;
                    modeArray[0] = CreateSourceMode(1u, 1920u, 1080u, 0, 0);
                    modeArray[1] = CreateTargetMode(1u, 1920u, 1080u);
                    return 0;
                },
                (_, _, _, _, flags) =>
                {
                    applyFlags = flags;
                    return 0;
                },
                _ => true,
                _ => "monitor", virtualRefreshRateAware);
            Assert.IsNotNull(snapshot);
            Assert.IsTrue(snapshot.HasComparableTopology(snapshot));
            Assert.IsTrue(snapshot.Apply());
            Assert.AreEqual(expectedQuery, sizeFlags);
            Assert.AreEqual(expectedQuery, queryFlags);
            Assert.AreEqual(expectedApply, applyFlags);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(1, 2, true)]
        [DataRow(3, 3, false)]
        public void DisplaySnapshot_QueryCore_RetriesWhenDisplaysChange(int failures, int expectedQueries, bool succeeds)
        {
            int queries = 0;

            var snapshot = VrrRecoveryBackend.DisplaySnapshot.QueryCore(
                (QueryDisplayConfigFlags flags, out uint paths, out uint modes) =>
                {
                    paths = 1;
                    modes = 2;
                    return 0;
                },
                (QueryDisplayConfigFlags flags, ref uint paths, DisplayConfigPathInfo[] pathArray,
                    ref uint modes, DisplayConfigModeInfo[] modeArray, IntPtr topology) =>
                {
                    if (++queries <= failures)
                    {
                        return ErrorInsufficientBuffer;
                    }

                    pathArray[0] = CreateCcdPath(1u, 11u, 144u, 1u, 0u, 1u);
                    modeArray[0] = CreateSourceMode(1u, 1800u, 900u, 0, 0);
                    modeArray[1] = CreateTargetMode(1u, 1800u, 900u);
                    return 0;
                },
                (_, _, _, _, _) => 0,
                _ => true,
                _ => "monitor",
                false);

            Assert.AreEqual(expectedQueries, queries);
            Assert.AreEqual(succeeds, snapshot != null);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, true, 0, true)]
        [DataRow(false, true, 0, true)]
        [DataRow(true, false, 0, false)]
        [DataRow(true, true, 1, false)]
        [DataRow(true, true, 2, false)]
        public void MonitorReturnWatch_SignalsOnlyItsOwnMonitor(bool removal, bool ownMonitor, int bytesCut, bool signals)
        {
            var snapshot = FakeSnapshot.Create((11u, true, 144));
            GsyncDisplayNative.CmNotifyCallback callback = null;
            IntPtr callbackContext = IntPtr.Zero;
            using var watch = new VrrRecoveryBackend.MonitorReturnWatch(
                snapshot,
                (ref GsyncDisplayNative.CmNotifyFilter filter, IntPtr context, GsyncDisplayNative.CmNotifyCallback notify, out IntPtr notification) =>
                {
                    callback = notify;
                    callbackContext = context;
                    notification = new IntPtr(1);
                    return GsyncDisplayNative.CrSuccess;
                },
                _ => GsyncDisplayNative.CrSuccess);
            string monitor = (ownMonitor ? snapshot.NvidiaMonitorPaths().Single() : "other") + "\0";
            int dataSize = GsyncDisplayNative.EventSymbolicLinkOffset + monitor.Length * sizeof(char);
            IntPtr data = Marshal.AllocHGlobal(dataSize);
            try
            {
                Marshal.Copy(monitor.ToCharArray(), 0, data + GsyncDisplayNative.EventSymbolicLinkOffset, monitor.Length);
                uint action = removal ? GsyncDisplayNative.CmNotifyActionDeviceInterfaceRemoval : GsyncDisplayNative.CmNotifyActionDeviceInterfaceArrival;

                Assert.AreEqual(GsyncDisplayNative.CrSuccess, callback(new IntPtr(1), callbackContext, action, data, (uint)(dataSize - bytesCut)));
                Assert.AreEqual(GsyncDisplayNative.CrSuccess, callback(new IntPtr(1), callbackContext, action, IntPtr.Zero, 0));

                Assert.AreEqual(signals && removal, watch.WaitRemoved(0));
                Assert.AreEqual(signals && !removal, watch.WaitArrived(0));
            }
            finally
            {
                Marshal.FreeHGlobal(data);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MonitorReturnWatch_RegistrationFails_IsNotListening()
        {
            int unregistered = 0;
            using (var watch = new VrrRecoveryBackend.MonitorReturnWatch(
                FakeSnapshot.Create((11u, true, 144)),
                (ref GsyncDisplayNative.CmNotifyFilter filter, IntPtr context, GsyncDisplayNative.CmNotifyCallback notify, out IntPtr notification) =>
                {
                    notification = new IntPtr(1);
                    return 1u;
                },
                _ => { unregistered++; return GsyncDisplayNative.CrSuccess; }))
            {
                Assert.IsFalse(watch.IsListening);
                Assert.IsFalse(watch.WaitRemoved(0));
            }

            Assert.AreEqual(0, unregistered);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MonitorReturnWatch_UnregisterFailure_IgnoresLateCallback()
        {
            var snapshot = FakeSnapshot.Create((11u, true, 144));
            GsyncDisplayNative.CmNotifyCallback callback = null;
            IntPtr callbackContext = IntPtr.Zero;
            var watch = new VrrRecoveryBackend.MonitorReturnWatch(snapshot,
                (ref GsyncDisplayNative.CmNotifyFilter filter, IntPtr context, GsyncDisplayNative.CmNotifyCallback notify, out IntPtr notification) =>
                {
                    callback = notify;
                    callbackContext = context;
                    notification = new IntPtr(1);
                    return GsyncDisplayNative.CrSuccess;
                },
                _ => 1u);
            var monitor = snapshot.NvidiaMonitorPaths().Single() + "\0";
            int dataSize = GsyncDisplayNative.EventSymbolicLinkOffset + monitor.Length * sizeof(char);
            IntPtr data = Marshal.AllocHGlobal(dataSize);
            try
            {
                Marshal.Copy(monitor.ToCharArray(), 0, data + GsyncDisplayNative.EventSymbolicLinkOffset, monitor.Length);
                Assert.IsNotNull(callback);
                Assert.IsNull(callback.Target, "Native registration must not retain an instance-bound callback");
                Assert.AreNotEqual(IntPtr.Zero, callbackContext);
                Assert.AreEqual(
                    GsyncDisplayNative.CrSuccess,
                    callback(new IntPtr(1), callbackContext, GsyncDisplayNative.CmNotifyActionDeviceInterfaceArrival, data, (uint)dataSize));
                Assert.IsTrue(watch.WaitArrived(0));

                watch.Dispose();

                Assert.IsFalse(watch.IsListening);
                Assert.AreEqual(
                    GsyncDisplayNative.CrSuccess,
                    callback(new IntPtr(1), callbackContext, GsyncDisplayNative.CmNotifyActionDeviceInterfaceArrival, data, (uint)dataSize));
            }
            finally
            {
                watch.Dispose();
                Marshal.FreeHGlobal(data);
            }
        }

        #endregion

        #region Per-model G-SYNC

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, false)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(true, true)]
        public void ApplyModelAllows_SecondModeset_VerifiesFirstModelWithoutRetry(bool firstNeedsWrite, bool resetFirst)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var first);
            GsyncPlan.TryCreateModelKey("MAN", "1002", out var second);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var snapshot = FakeSnapshot.Create((11u, true, 144), (22u, true, 144));
            var disabled = new Dictionary<uint, bool> { [11] = firstNeedsWrite, [22] = true };
            var writes = new List<uint>();
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => snapshot,
                _ => new FakeWatch(false, false, false),
                new FakeClock(),
                () =>
                [
                    new NvidiaModelTarget { DisplayId = 11, Model = first, VrrSupported = true, DisableAdaptiveSync = disabled[11] },
                    new NvidiaModelTarget { DisplayId = 22, Model = second, VrrSupported = true, DisableAdaptiveSync = disabled[22] }
                ],
                id => (true, disabled[id]),
                (target, value) =>
                {
                    writes.Add(target.DisplayId);
                    disabled[target.DisplayId] = value;
                    if (target.DisplayId == 22 && resetFirst)
                        disabled[11] = true;
                    return true;
                });

            bool applied = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1002", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.AreEqual(!resetFirst, applied);
            CollectionAssert.AreEqual(firstNeedsWrite ? new[] { 11u, 22u } : new[] { 22u }, writes);
            Assert.AreEqual(2, session.ModelSaveAttempts);
            Assert.AreEqual(0, snapshot.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_SameModelSharingAndConflict_AppliesOnceAndSkipsConflict()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var sharedModel);
            GsyncPlan.TryCreateModelKey("DEV", "1002", out var conflictModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var writeCalls = new List<(uint DisplayId, bool Disable)>();
            var targets = new List<NvidiaModelTarget>
            {
                new() { DisplayId = 11, Model = sharedModel, VrrSupported = true, DisableAdaptiveSync = true },
                new() { DisplayId = 12, Model = sharedModel, VrrSupported = true, DisableAdaptiveSync = true },
                new() { DisplayId = 22, Model = conflictModel, VrrSupported = true, DisableAdaptiveSync = true }
            };

            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144), (12u, true, 144), (22u, true, 144)),
                _ => new FakeWatch(isListening: true, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () => targets,
                id => (true, targets.Single(t => t.DisplayId == id).DisableAdaptiveSync),
                (target, disable) =>
                {
                    writeCalls.Add((target.DisplayId, disable));
                    target.DisableAdaptiveSync = disable;
                    return true;
                });

            bool result = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.DontChange },
                new DisplaySetting { ManufacturerName = "DEV", ProductCodeID = "1002", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "DEV", ProductCodeID = "1002", VrrModelAllow = VrrModelAllow.Disallow }
            ]);

            Assert.IsFalse(result);
            Assert.AreEqual(1, session.ModelSaveAttempts);
            Assert.AreEqual(sharedModel, session.SavedModelChoices[0].Model);
            Assert.IsTrue(session.SavedModelChoices[0].Allow);
            CollectionAssert.AreEqual(new[] { (11u, false), (12u, false) }, writeCalls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_AmbiguousCloneDisplayId_DoesNotCaptureOrWriteEitherModel()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var firstModel);
            GsyncPlan.TryCreateModelKey("DEV", "1002", out var secondModel);
            GsyncPlan.TryCreateModelKey("MAN", "9999", out var independentModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var writes = new List<uint>();
            var targets = new List<NvidiaModelTarget>
            {
                new() { DisplayId = 11, Model = firstModel, VrrSupported = true, DisableAdaptiveSync = true },
                new() { DisplayId = 11, Model = secondModel, VrrSupported = true, DisableAdaptiveSync = true },
                new() { DisplayId = 22, Model = independentModel, VrrSupported = true, DisableAdaptiveSync = true }
            };
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144), (22u, true, 144)),
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () => targets,
                _ => (true, false),
                (target, _) => { writes.Add(target.DisplayId); return true; });

            var captured = backend.CaptureModelAllows();
            Assert.AreEqual(1, captured.Count);
            Assert.AreEqual(VrrModelAllow.Disallow, captured["MAN:9999"]);

            session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            bool result = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "DEV", ProductCodeID = "1002", VrrModelAllow = VrrModelAllow.Disallow },
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "9999", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.IsFalse(result);
            Assert.AreEqual(1, session.ModelSaveAttempts);
            Assert.AreEqual(independentModel, session.SavedModelChoices[0].Model);
            CollectionAssert.AreEqual(new[] { 22u }, writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_UndefinedChoice_SkipsWithoutWritingOrConflicting()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(false, false, false),
                new FakeClock(),
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = false }],
                _ => (true, false),
                (_, _) => throw new InvalidOperationException("Unexpected live write"));
            var invalid = new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = (VrrModelAllow)99 };

            Assert.IsTrue(backend.ApplyModelAllows([invalid]));
            Assert.AreEqual(0, session.ModelSaveAttempts);
            Assert.IsFalse(session.Disposed);
            Assert.IsTrue(backend.ApplyModelAllows([invalid, new DisplaySetting
            {
                ManufacturerName = "MAN",
                ProductCodeID = "1001",
                VrrModelAllow = VrrModelAllow.Allow
            }]));
            Assert.AreEqual(1, session.ModelSaveAttempts);
            Assert.IsTrue(session.SavedModelChoices[0].Allow);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_GsyncOff_SkipsWithoutWriting()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            int writeCalls = 0;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = true }],
                _ => (true, true),
                (_, _) => { writeCalls++; return true; });

            bool result = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.IsTrue(result);
            Assert.AreEqual(0, session.ModelSaveAttempts);
            Assert.AreEqual(0, writeCalls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_MissingOrNonVrrDisplay_SkipsWithoutWriting()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var nonVrrModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            int writeCalls = 0;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () => [new NvidiaModelTarget { DisplayId = 11, Model = nonVrrModel, VrrSupported = false, DisableAdaptiveSync = true }],
                _ => (true, true),
                (_, _) => { writeCalls++; return true; });

            bool result = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "DEV", ProductCodeID = "9999", VrrModelAllow = VrrModelAllow.Disallow }
            ]);

            Assert.IsTrue(result);
            Assert.AreEqual(0, session.ModelSaveAttempts);
            Assert.AreEqual(0, writeCalls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DrsSession_PerModelSave_WritesOnlyOnDifference()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);

            int createProfileCalls = 0;
            int createAppCalls = 0;
            int setSettingCalls = 0;
            int saveCalls = 0;
            bool profileExists = false;
            bool appExists = false;
            var profileSettings = new Dictionary<uint, uint>();

            var api = new NvApiNative.Api
            {
                Initialize = () => NvApiNative.NvapiOk,
                Unload = () => NvApiNative.NvapiOk,
                CreateSession = (out IntPtr s) => { s = new IntPtr(1); return NvApiNative.NvapiOk; },
                DestroySession = _ => NvApiNative.NvapiOk,
                LoadSettings = _ => NvApiNative.NvapiOk,
                SaveSettings = _ => { saveCalls++; return NvApiNative.NvapiOk; },
                GetBaseProfile = (IntPtr _, out IntPtr p) => { p = new IntPtr(2); return NvApiNative.NvapiOk; },
                FindProfileByName = (IntPtr _, byte[] _, out IntPtr p) =>
                {
                    p = profileExists ? new IntPtr(3) : IntPtr.Zero;
                    return profileExists ? NvApiNative.NvapiOk : NvApiNative.NvapiProfileNotFound;
                },
                CreateProfile = (IntPtr _, byte[] _, out IntPtr p) =>
                {
                    createProfileCalls++;
                    profileExists = true;
                    p = new IntPtr(3);
                    return NvApiNative.NvapiOk;
                },
                GetApplicationInfo = (_, _, _, _) => appExists ? NvApiNative.NvapiOk : NvApiNative.NvapiExecutableNotFound,
                CreateApplication = (_, _, _) =>
                {
                    createAppCalls++;
                    appExists = true;
                    return NvApiNative.NvapiOk;
                },
                GetSetting = (_, _, id, buf) =>
                {
                    if (!profileSettings.TryGetValue(id, out uint val))
                    {
                        return NvApiNative.NvapiSettingNotFound;
                    }

                    BitConverter.TryWriteBytes(buf.AsSpan(NvApiNative.SettingLocationOffset), NvApiNative.CurrentProfileLocation);
                    BitConverter.TryWriteBytes(buf.AsSpan(NvApiNative.SettingTypeOffset), NvApiNative.DwordType);
                    BitConverter.TryWriteBytes(buf.AsSpan(NvApiNative.CurrentValueOffset), val);
                    return NvApiNative.NvapiOk;
                },
                SetSetting = (_, _, buf) =>
                {
                    setSettingCalls++;
                    uint id = BitConverter.ToUInt32(buf, NvApiNative.SettingIdOffset);
                    profileSettings[id] = NvApiNative.ReadCurrentValue(buf);
                    return NvApiNative.NvapiOk;
                }
            };

            using var session = NvidiaVrrBackend.OpenDrsSession(() => api, out string openError);
            Assert.IsNotNull(session, openError);

            Assert.IsTrue(session.SaveModelChoice(model, true, null, out string firstError), firstError);
            Assert.AreEqual(1, createProfileCalls);
            Assert.AreEqual(1, createAppCalls);
            Assert.AreEqual(2, setSettingCalls);
            Assert.AreEqual(1, saveCalls);

            // Second call with identical choice must not set or save anything
            Assert.IsTrue(session.SaveModelChoice(model, true, null, out string secondError), secondError);
            Assert.AreEqual(1, createProfileCalls);
            Assert.AreEqual(1, createAppCalls);
            Assert.AreEqual(2, setSettingCalls);
            Assert.AreEqual(1, saveCalls);

            Assert.IsFalse(session.SaveModelChoice(model, false, () => false, out string refusalError));
            StringAssert.Contains(refusalError, "recovery topology or refresh evidence");
            Assert.AreEqual(1, saveCalls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_SafetyCheckRefusal_ReturnsFalseWithoutWriting()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var clock = new FakeClock();
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1], onBeforeModelSave: () => clock.Sleep(3000));
            int writeCalls = 0;
            int queryCount = 0;

            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => queryCount++ == 0 ? FakeSnapshot.Create((11u, true, 144)) : FakeSnapshot.Create((11u, true, 60)),
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                clock,
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = true }],
                _ => (true, true),
                (_, _) => { writeCalls++; return true; });

            bool result = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.IsFalse(result);
            Assert.AreEqual(0, session.ModelSaveAttempts);
            Assert.AreEqual(0, writeCalls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_DriverFailureOrThrow_ReturnsFalseWithoutThrowing()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var throwingSession = new FakeNvidiaSession([2, 0, 1, 2, 1], throwOnSave: new UnauthorizedAccessException("Access denied"));
            var throwingBackend = new NvidiaVrrBackend(
                (out string error) => { error = null; return throwingSession; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = true }],
                _ => (true, true),
                (_, _) => true);

            Assert.IsFalse(throwingBackend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));

            var setFailSession = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var setFailBackend = new NvidiaVrrBackend(
                (out string error) => { error = null; return setFailSession; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = true }],
                _ => (true, true),
                (_, _) => false);

            Assert.IsFalse(setFailBackend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void ApplyModelAllows_PartialLiveWriteFailure_RecoversDisplays(bool throws)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144), (22u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60), (22u, true, 144));
            int writes = 0;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => writes == 0 || before.ApplyCount != 0 ? before : slower,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock(),
                () =>
                [
                    new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = writes == 0 },
                    new NvidiaModelTarget { DisplayId = 22, Model = model, VrrSupported = true, DisableAdaptiveSync = true }
                ],
                _ => (true, false),
                (_, _) =>
                {
                    if (++writes == 1)
                    {
                        return true;
                    }
                    if (throws) throw new InvalidOperationException("Driver failed");
                    return false;
                });

            Assert.IsFalse(backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));
            Assert.AreEqual(2, writes);
            Assert.AreEqual(1, before.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_TopologyChangesDuringWatchRegistration_SkipsLiveWrite()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144));
            var after = FakeSnapshot.Create((22u, true, 144));
            bool registering = false;
            int writes = 0;

            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => registering ? after : before,
                _ =>
                {
                    registering = true;
                    return new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false);
                },
                new FakeClock(),
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = true }],
                _ => (true, false),
                (_, _) => { writes++; return true; });

            bool result = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.IsFalse(result);
            Assert.AreEqual(1, session.ModelSaveAttempts);
            Assert.AreEqual(0, writes);
            Assert.AreEqual(0, before.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(2)]
        public void ApplyModelAllows_RegistrationRemapsDisplayId_UsesCurrentMapping(int scenario)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            GsyncPlan.TryCreateModelKey("DEV", "1002", out var otherModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var snapshot = FakeSnapshot.Create((11u, true, 144));
            bool registered = false;
            var writes = new List<uint>();
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => snapshot,
                _ =>
                {
                    registered = true;
                    return new FakeWatch(false, false, false);
                },
                new FakeClock(),
                () => !registered
                    ? [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = true }]
                    : scenario == 2
                        ? [
                            new NvidiaModelTarget { DisplayId = 22, Model = model, VrrSupported = true, DisableAdaptiveSync = true },
                            new NvidiaModelTarget { DisplayId = 22, Model = otherModel, VrrSupported = true, DisableAdaptiveSync = true }
                          ]
                        : [new NvidiaModelTarget
                        {
                            DisplayId = 22,
                            Model = model,
                            VrrSupported = true,
                            DisableAdaptiveSync = scenario == 0 && !writes.Contains(22u)
                        }],
                id => (id == 22u, false),
                (target, _) => { writes.Add(target.DisplayId); return true; });

            bool applied = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.AreEqual(scenario != 2, applied);
            CollectionAssert.AreEqual(scenario == 0 ? new[] { 22u } : Array.Empty<uint>(), writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_ThrowingReturnWatch_RecoversAndWarns()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            int writes = 0;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => writes == 0 || before.ApplyCount != 0 ? before : slower,
                _ => new FakeWatch(
                    isListening: true,
                    waitRemoved: true,
                    waitArrived: true,
                    onWaitRemoved: () => throw new InvalidOperationException("Watch failed")),
                new FakeClock(),
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = true }],
                _ => (true, false),
                (_, _) => { writes++; return true; });

            Assert.IsFalse(backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));
            Assert.AreEqual(1, writes);
            Assert.AreEqual(1, before.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_HdmiSameRefreshOnReturn_DoesNotRedraw()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var initial = HdmiSnapshot(144);
            bool disabled = true;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return new FakeNvidiaSession([2, 0, 1, 2, 1]); },
                () => [true],
                () => initial,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                new FakeClock(),
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = disabled }],
                _ => (true, disabled),
                (_, wantedDisabled) => { disabled = wantedDisabled; return true; });

            Assert.IsTrue(backend.ApplyModelAllows([new DisplaySetting
            {
                ManufacturerName = "MAN",
                ProductCodeID = "1001",
                VrrModelAllow = VrrModelAllow.Allow
            }]));
            Assert.IsFalse(disabled);
            Assert.AreEqual(0, initial.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_LateRefreshDrop_RestoresPreviousRate()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            bool lateDrop = false;
            var clock = new FakeClock(ms =>
            {
                if (ms == 50)
                    lateDrop = true;
            });
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => lateDrop && before.ApplyCount == 0 ? slower : before,
                _ => new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true),
                clock,
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = true }],
                _ => (true, false),
                (_, _) => true);

            bool result = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.IsTrue(result);
            Assert.AreEqual(1, before.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0, -6, true)]
        [DataRow(0, -1, false)]
        [DataRow(1, -1, false)]
        [DataRow(2, -1, false)]
        public void ApplyModelAllows_SessionOpenFailure_DistinguishesMissingDevice(int stage, int status, bool expected)
        {
            var fake = new FakeNvApiState
            {
                InitializeStatus = stage == 0 ? status : NvApiNative.NvapiOk,
                CreateSessionStatus = stage == 1 ? status : NvApiNative.NvapiOk,
                LoadSettingsStatus = stage == 2 ? status : NvApiNative.NvapiOk
            };
            var backend = new NvidiaVrrBackend(
                (out string error) => NvidiaVrrBackend.OpenDrsSession(() => fake.Api, out error),
                () => throw new InvalidOperationException("Unexpected display query"),
                queryModelTargets: () => throw new InvalidOperationException("Unexpected target query"));

            Assert.AreEqual(expected, backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));
            Assert.AreEqual(stage == 0 ? 0 : 1, fake.UnloadCount);
            Assert.AreEqual(stage == 2 ? 1 : 0, fake.DestroySessionCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_NonNvidiaPc_UnavailableAndNeverFailsApply()
        {
            var backend = new NvidiaVrrBackend((out string error) =>
            {
                error = NvidiaVrrBackend.NvapiUnavailable;
                return null;
            });
            var service = new VrrService([backend]);

            Assert.IsFalse(service.GetCapability().HasNvidia);
            Assert.AreEqual(0, service.CaptureModelAllows().Count);
            Assert.IsTrue(service.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, false)]
        [DataRow(false, true)]
        public void NvidiaBackend_CaptureModelAllows_SameModelDiffers_IsDisallowed(bool firstAllowed, bool secondAllowed)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return new FakeNvidiaSession([2, 0, 1, 2, 1]); },
                () => [true],
                queryModelTargets: () =>
                [
                    new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = !firstAllowed },
                    new NvidiaModelTarget { DisplayId = 22, Model = model, VrrSupported = true, DisableAdaptiveSync = !secondAllowed }
                ]);

            Assert.AreEqual(VrrModelAllow.Disallow, backend.CaptureModelAllows()["MAN:1001"]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_CaptureModelAllows_SkipsModelsWithoutVrr()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var allowedModel);
            GsyncPlan.TryCreateModelKey("DEV", "1002", out var nonVrrModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                queryModelTargets: () =>
                [
                    new NvidiaModelTarget { DisplayId = 11, Model = allowedModel, VrrSupported = true, DisableAdaptiveSync = false },
                    new NvidiaModelTarget { DisplayId = 22, Model = nonVrrModel, VrrSupported = false, DisableAdaptiveSync = true }
                ]);

            var captured = backend.CaptureModelAllows();

            Assert.AreEqual(1, captured.Count);
            Assert.AreEqual(VrrModelAllow.Allow, captured["MAN:1001"]);
            Assert.IsFalse(captured.ContainsKey("DEV:1002"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GsyncPlan_TryCreateModelKey_AcceptsOptionalHexPrefix()
        {
            Assert.IsTrue(GsyncPlan.TryCreateModelKey("MAN", "1001", out var plain));
            Assert.IsTrue(GsyncPlan.TryCreateModelKey("MAN", "0x1001", out var lowerPrefix));
            Assert.IsTrue(GsyncPlan.TryCreateModelKey("MAN", "0X1001", out var upperPrefix));
            Assert.IsTrue(GsyncPlan.TryCreateModelKey("MAN", " 0x1001 ", out var paddedPrefix));

            Assert.AreEqual(plain, lowerPrefix);
            Assert.AreEqual(plain, upperPrefix);
            Assert.AreEqual(plain, paddedPrefix);
            Assert.AreEqual((ushort)0x1001, plain.Product);

            Assert.IsFalse(GsyncPlan.TryCreateModelKey("MAN", "0x", out _));
            Assert.IsFalse(GsyncPlan.TryCreateModelKey("MAN", "", out _));
            Assert.IsFalse(GsyncPlan.TryCreateModelKey("MAN", "0x10000", out _));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_ConflictingOrUnidentifiableOnNonNvidiaOrGsyncOff_SkipsCleanly()
        {
            DisplaySetting[] settings =
            [
                new() { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new() { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Disallow },
                new() { ReadableDeviceName = "DISPLAY1", VrrModelAllow = VrrModelAllow.Allow }
            ];

            var nonNvidia = new NvidiaVrrBackend((out string error) =>
            {
                error = NvidiaVrrBackend.NvapiUnavailable;
                return null;
            });
            Assert.IsTrue(nonNvidia.ApplyModelAllows(settings));

            var noTargetsSession = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var noTargets = new NvidiaVrrBackend((out string error) => { error = null; return noTargetsSession; }, () => [], queryModelTargets: () => []);
            Assert.IsTrue(noTargets.ApplyModelAllows(settings));
            Assert.AreEqual(0, noTargetsSession.ModelSaveAttempts);

            var gsyncOffSession = new FakeNvidiaSession([0, 4, 0, 0, 0]);
            int targetQueries = 0;
            var gsyncOff = new NvidiaVrrBackend(
                (out string error) => { error = null; return gsyncOffSession; },
                () => [true],
                queryModelTargets: () => { targetQueries++; return []; });
            Assert.IsTrue(gsyncOff.ApplyModelAllows(settings));
            Assert.AreEqual(0, targetQueries);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("save", "(-1)")]
        [DataRow("create", "(-1)")]
        [DataRow("application", "already uses application")]
        public void DrsSession_PerModelSave_ReloadsSessionAfterFailureSoChangesDoNotLeak(string failingStep, string expectedError)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var firstModel);
            GsyncPlan.TryCreateModelKey("DEV", "1002", out var secondModel);

            var persistedProfiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var stagedProfiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var profileByHandle = new Dictionary<IntPtr, string>();
            var handleByProfile = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
            var persistedSettings = new Dictionary<(string Profile, uint Id), uint>();
            var stagedSettings = new Dictionary<(string Profile, uint Id), uint>();
            int nextHandle = 10;
            bool firstModelShouldFail = true;
            int loadCalls = 0;

            string ReadUnicode(byte[] buf, int offset)
            {
                int end = offset;
                while (end + 1 < buf.Length && (buf[end] != 0 || buf[end + 1] != 0))
                    end += 2;
                return System.Text.Encoding.Unicode.GetString(buf, offset, end - offset);
            }

            var api = new NvApiNative.Api
            {
                Initialize = () => NvApiNative.NvapiOk,
                Unload = () => NvApiNative.NvapiOk,
                CreateSession = (out IntPtr s) => { s = new IntPtr(1); return NvApiNative.NvapiOk; },
                DestroySession = _ => NvApiNative.NvapiOk,
                LoadSettings = _ =>
                {
                    loadCalls++;
                    stagedProfiles.Clear();
                    foreach (var p in persistedProfiles) stagedProfiles.Add(p);
                    stagedSettings.Clear();
                    foreach (var kvp in persistedSettings) stagedSettings[kvp.Key] = kvp.Value;
                    return NvApiNative.NvapiOk;
                },
                SaveSettings = _ =>
                {
                    if (firstModelShouldFail && failingStep == "save")
                    {
                        return -1;
                    }

                    persistedProfiles.Clear();
                    foreach (var p in stagedProfiles) persistedProfiles.Add(p);
                    persistedSettings.Clear();
                    foreach (var kvp in stagedSettings) persistedSettings[kvp.Key] = kvp.Value;
                    return NvApiNative.NvapiOk;
                },
                GetBaseProfile = (IntPtr _, out IntPtr p) => { p = new IntPtr(2); return NvApiNative.NvapiOk; },
                FindProfileByName = (IntPtr _, byte[] nameBytes, out IntPtr p) =>
                {
                    string name = ReadUnicode(nameBytes, 0);
                    if (stagedProfiles.Contains(name))
                    {
                        p = handleByProfile[name];
                        return NvApiNative.NvapiOk;
                    }
                    p = IntPtr.Zero;
                    return NvApiNative.NvapiProfileNotFound;
                },
                CreateProfile = (IntPtr _, byte[] infoBytes, out IntPtr p) =>
                {
                    string name = ReadUnicode(infoBytes, NvApiNative.ProfileNameOffset);
                    stagedProfiles.Add(name);
                    p = new IntPtr(nextHandle++);
                    profileByHandle[p] = name;
                    handleByProfile[name] = p;
                    if (firstModelShouldFail && failingStep == "create")
                    {
                        return -1;
                    }
                    return NvApiNative.NvapiOk;
                },
                GetApplicationInfo = (_, _, _, _) => NvApiNative.NvapiExecutableNotFound,
                CreateApplication = (_, _, _) => firstModelShouldFail && failingStep == "application"
                    ? NvApiNative.NvapiExecutableAlreadyInUse
                    : NvApiNative.NvapiOk,
                GetSetting = (_, profile, id, buf) =>
                {
                    if (!profileByHandle.TryGetValue(profile, out string name) || !stagedSettings.TryGetValue((name, id), out uint val))
                    {
                        return NvApiNative.NvapiSettingNotFound;
                    }

                    BitConverter.TryWriteBytes(buf.AsSpan(NvApiNative.SettingLocationOffset), NvApiNative.CurrentProfileLocation);
                    BitConverter.TryWriteBytes(buf.AsSpan(NvApiNative.SettingTypeOffset), NvApiNative.DwordType);
                    BitConverter.TryWriteBytes(buf.AsSpan(NvApiNative.CurrentValueOffset), val);
                    return NvApiNative.NvapiOk;
                },
                SetSetting = (_, profile, buf) =>
                {
                    string name = profileByHandle[profile];
                    uint id = BitConverter.ToUInt32(buf, NvApiNative.SettingIdOffset);
                    stagedSettings[(name, id)] = NvApiNative.ReadCurrentValue(buf);
                    return NvApiNative.NvapiOk;
                }
            };

            using var session = NvidiaVrrBackend.OpenDrsSession(() => api, out string openError);
            Assert.IsNotNull(session, openError);
            Assert.AreEqual(1, loadCalls);

            Assert.IsFalse(session.SaveModelChoice(firstModel, true, null, out string failure));
            StringAssert.Contains(failure, expectedError);
            Assert.AreEqual(2, loadCalls);

            firstModelShouldFail = false;
            Assert.IsTrue(session.SaveModelChoice(secondModel, true, null, out string secondError), secondError);

            Assert.IsFalse(persistedProfiles.Contains(GsyncPlan.FormatProfileName(firstModel)));
            Assert.IsTrue(persistedProfiles.Contains(GsyncPlan.FormatProfileName(secondModel)));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DrsSession_PerModelSave_ReloadFailurePreventsFurtherWrites()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var firstModel);
            GsyncPlan.TryCreateModelKey("DEV", "1002", out var secondModel);
            int loads = 0;
            int saves = 0;
            int lookups = 0;
            var api = new NvApiNative.Api
            {
                Initialize = () => NvApiNative.NvapiOk,
                Unload = () => NvApiNative.NvapiOk,
                CreateSession = (out IntPtr s) => { s = new IntPtr(1); return NvApiNative.NvapiOk; },
                DestroySession = _ => NvApiNative.NvapiOk,
                LoadSettings = _ => ++loads == 1 ? NvApiNative.NvapiOk : -1,
                SaveSettings = _ => ++saves == 1 ? -1 : NvApiNative.NvapiOk,
                GetBaseProfile = (IntPtr _, out IntPtr p) => { p = new IntPtr(2); return NvApiNative.NvapiOk; },
                FindProfileByName = (IntPtr _, byte[] _, out IntPtr p) =>
                {
                    lookups++;
                    p = new IntPtr(3);
                    return NvApiNative.NvapiOk;
                },
                CreateProfile = (IntPtr _, byte[] _, out IntPtr p) => { p = IntPtr.Zero; return -1; },
                GetApplicationInfo = (_, _, _, _) => NvApiNative.NvapiOk,
                CreateApplication = (_, _, _) => NvApiNative.NvapiOk,
                GetSetting = (_, _, _, _) => NvApiNative.NvapiSettingNotFound,
                SetSetting = (_, _, _) => NvApiNative.NvapiOk
            };

            using var session = NvidiaVrrBackend.OpenDrsSession(() => api, out string openError);
            Assert.IsNotNull(session, openError);
            Assert.IsFalse(session.SaveModelChoice(firstModel, true, null, out _));
            Assert.AreEqual(2, loads);
            Assert.IsFalse(session.SaveModelChoice(secondModel, true, null, out _));
            Assert.AreEqual(1, lookups);
            Assert.AreEqual(1, saves);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_AfterAdaptiveSyncWrite_RequeriesModelTargets()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var firstModel);
            GsyncPlan.TryCreateModelKey("DEV", "1002", out var secondModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            int queryCount = 0;
            var writtenIds = new List<uint>();
            var verifiedIds = new List<uint>();

            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144), (22u, true, 144)),
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () =>
                {
                    queryCount++;
                    return writtenIds.Count == 0
                        ? [
                            new NvidiaModelTarget { DisplayId = 11, Model = firstModel, VrrSupported = true, DisableAdaptiveSync = true },
                            new NvidiaModelTarget { DisplayId = 22, Model = secondModel, VrrSupported = true, DisableAdaptiveSync = true }
                          ]
                        : [
                            new NvidiaModelTarget { DisplayId = 44, Model = firstModel, VrrSupported = true, DisableAdaptiveSync = false },
                            new NvidiaModelTarget { DisplayId = 33, Model = secondModel, VrrSupported = true, DisableAdaptiveSync = true }
                          ];
                },
                id =>
                {
                    verifiedIds.Add(id);
                    return (id != 11, false);
                },
                (target, _) =>
                {
                    writtenIds.Add(target.DisplayId);
                    return true;
                });

            bool result = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "DEV", ProductCodeID = "1002", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.IsTrue(result);
            Assert.AreEqual(8, queryCount);
            CollectionAssert.AreEqual(new[] { 44u, 33u }, verifiedIds);
            CollectionAssert.AreEqual(new[] { 11u, 33u }, writtenIds);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, false)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(true, true)]
        public void ApplyModelAllows_TopologyChangesDuringOrAfterSave_RefusesUnsafeWrite(bool duringStaging, bool alreadyApplied)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            bool staging = false;
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1], onBeforeModelSave: () => staging = true);
            var before = FakeSnapshot.Create((11u, true, 144), (22u, false, 60));
            var changed = FakeSnapshot.Create((11u, true, 144), (22u, false, 75));
            int writes = 0;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => session.ModelSaveAttempts == 0 && !(duringStaging && staging) ? before : changed,
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () => [new NvidiaModelTarget
                {
                    DisplayId = 11,
                    Model = model,
                    VrrSupported = true,
                    DisableAdaptiveSync = !alreadyApplied || session.ModelSaveAttempts == 0
                }],
                _ => (true, true),
                (_, _) => { writes++; return true; });

            Assert.IsFalse(backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));
            Assert.AreEqual(duringStaging ? 0 : 1, session.ModelSaveAttempts);
            Assert.AreEqual(0, writes);
            Assert.AreEqual(0, before.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, 75, 144, 0)]
        [DataRow(true, 60, 60, 0)]
        [DataRow(false, 75, 144, 1)]
        [DataRow(false, 60, 60, 1)]
        [DataRow(false, 60, 144, 2)]
        public void ApplyModelAllows_FailedSaveDoesNotRebaseRecovery(bool duringStaging, int unrelatedRate, int nvidiaRate, int expectedAttempts)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var firstModel);
            GsyncPlan.TryCreateModelKey("MAN", "1002", out var secondModel);
            bool staging = false;
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1], saveResult: false, onBeforeModelSave: () => staging = true);
            var before = FakeSnapshot.Create((11u, true, 144), (12u, true, 144), (22u, false, 60));
            var changed = FakeSnapshot.Create((11u, true, nvidiaRate), (12u, true, 144), (22u, false, unrelatedRate));
            int writes = 0;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => session.ModelSaveAttempts == 0 && !(duringStaging && staging) ? before : changed,
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () =>
                [
                    new NvidiaModelTarget { DisplayId = 11, Model = firstModel, VrrSupported = true, DisableAdaptiveSync = true },
                    new NvidiaModelTarget { DisplayId = 12, Model = secondModel, VrrSupported = true, DisableAdaptiveSync = true }
                ],
                _ => (true, true),
                (_, _) => { writes++; return true; });

            Assert.IsFalse(backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1002", VrrModelAllow = VrrModelAllow.Allow }
            ]));
            Assert.AreEqual(expectedAttempts, session.ModelSaveAttempts);
            Assert.AreEqual(0, writes);
            Assert.AreEqual(0, before.ApplyCount);
            Assert.AreEqual(0, changed.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(60, false)]
        [DataRow(144, true)]
        [DataRow(165, true)]
        public void ApplyModelAllows_NoLiveWrite_VerifiesRefreshAfterSave(int refresh, bool expected)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144));
            var after = FakeSnapshot.Create((11u, true, refresh));
            int writes = 0;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => session.ModelSaveAttempts == 0 ? before : after,
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () =>
                [
                    new NvidiaModelTarget
                    {
                        DisplayId = 11u,
                        Model = model,
                        VrrSupported = true,
                        DisableAdaptiveSync = session.ModelSaveAttempts == 0
                    }
                ],
                _ => (true, false),
                (_, _) => { writes++; return true; });

            Assert.AreEqual(expected, backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));
            Assert.AreEqual(1, session.ModelSaveAttempts);
            Assert.AreEqual(0, writes);
            Assert.AreEqual(0, before.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void ApplyModelAllows_AfterDrsSave_RemapsTargets(bool alreadyApplied)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var writtenIds = new List<uint>();
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144)),
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () =>
                [
                    new NvidiaModelTarget
                    {
                        DisplayId = session.ModelSaveAttempts == 0 ? 11u : 22u,
                        Model = model,
                        VrrSupported = true,
                        DisableAdaptiveSync = session.ModelSaveAttempts == 0 || (!alreadyApplied && !writtenIds.Contains(22u))
                    }
                ],
                id => (id == 22u, !alreadyApplied && !writtenIds.Contains(22u)),
                (target, _) =>
                {
                    writtenIds.Add(target.DisplayId);
                    return true;
                });

            bool result = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            CollectionAssert.AreEqual(alreadyApplied ? Array.Empty<uint>() : new[] { 22u }, writtenIds);
            Assert.AreEqual(1, session.ModelSaveAttempts);
            Assert.IsTrue(result);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_BetweenSameModelWrites_RemapsTargets()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            GsyncPlan.TryCreateModelKey("DEV", "1002", out var otherModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var writtenIds = new List<uint>();
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => FakeSnapshot.Create((11u, true, 144), (22u, true, 144)),
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                new FakeClock(),
                () => writtenIds.Count == 0
                    ? [
                        new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = true },
                        new NvidiaModelTarget { DisplayId = 22, Model = model, VrrSupported = true, DisableAdaptiveSync = true }
                      ]
                    : [
                        new NvidiaModelTarget { DisplayId = 33, Model = model, VrrSupported = true, DisableAdaptiveSync = false },
                        new NvidiaModelTarget { DisplayId = 44, Model = model, VrrSupported = true, DisableAdaptiveSync = !writtenIds.Contains(44) },
                        new NvidiaModelTarget { DisplayId = 22, Model = otherModel, VrrSupported = true, DisableAdaptiveSync = true }
                      ],
                id => (true, id == 44 && !writtenIds.Contains(44)),
                (target, _) =>
                {
                    writtenIds.Add(target.DisplayId);
                    return true;
                });

            Assert.IsTrue(backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));
            CollectionAssert.AreEqual(new[] { 11u, 44u }, writtenIds);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyModelAllows_BetweenSameModelWrites_PreservesHigherRefresh()
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144), (22u, true, 144));
            var improved = FakeSnapshot.Create((11u, true, 165), (22u, true, 144));
            int writes = 0;
            bool improvedDuringWatch = false;
            var clock = new FakeClock(ms =>
            {
                if (writes == 1 && ms == 50)
                    improvedDuringWatch = true;
            });
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => writes == 1 && improvedDuringWatch || improved.ApplyCount > 0 ? improved : before,
                _ => new FakeWatch(isListening: false, waitRemoved: false, waitArrived: false),
                clock,
                () =>
                [
                    new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = writes == 0 },
                    new NvidiaModelTarget { DisplayId = 22, Model = model, VrrSupported = true, DisableAdaptiveSync = writes < 2 }
                ],
                _ => (true, false),
                (_, _) => { writes++; return true; });

            Assert.IsTrue(backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]));
            Assert.AreEqual(2, writes);
            Assert.IsTrue(improvedDuringWatch);
            Assert.AreEqual(1, improved.ApplyCount);
            Assert.AreEqual(0, before.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(144, 0)]
        [DataRow(165, 1)]
        public void ApplyModelAllows_BeforeLiveWrite_PreservesHigherRefresh(int refresh, int expectedRestores)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144));
            var observed = FakeSnapshot.Create((11u, true, refresh));
            bool watching = false;
            bool written = false;
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => (watching && !written) || observed.ApplyCount > 0 ? observed : before,
                _ =>
                {
                    watching = true;
                    return new FakeWatch(false, false, false);
                },
                new FakeClock(),
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = !written }],
                _ => (true, false),
                (_, _) => written = true);

            bool applied = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.IsTrue(applied);
            Assert.IsTrue(written);
            Assert.AreEqual(expectedRestores, observed.ApplyCount);
            Assert.AreEqual(0, before.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0, 144)]
        [DataRow(0, 165)]
        [DataRow(1, 144)]
        [DataRow(1, 165)]
        [DataRow(2, 144)]
        [DataRow(2, 165)]
        [DataRow(3, 144)]
        [DataRow(3, 165)]
        public void ApplyModelAllows_DuringRecovery_PreservesHigherRefresh(int phase, int refresh)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144));
            var slower = FakeSnapshot.Create((11u, true, 60));
            var observed = FakeSnapshot.Create((11u, true, refresh));
            bool written = false;
            bool watchingRate = false;
            bool observedOnce = false;
            int recoveryQueries = 0;
            var clock = new FakeClock(ms =>
            {
                if (ms == 50)
                    watchingRate = true;
            });
            IDisplaySnapshot Query()
            {
                if (!written)
                {
                    return before;
                }
                if (observed.ApplyCount > 0)
                {
                    return observed;
                }

                if (phase == 3 && ++recoveryQueries == 2)
                    clock.Sleep(1900);

                if (!observedOnce && (phase == 0 || before.ApplyCount > 0 || phase == 3 && recoveryQueries == 3))
                {
                    observedOnce = true;
                    return observed;
                }

                if (before.ApplyCount == 0 && (phase == 1 || phase == 2 && watchingRate))
                {
                    return slower;
                }

                return before;
            }

            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                Query,
                _ => new FakeWatch(false, false, false),
                clock,
                () => [new NvidiaModelTarget { DisplayId = 11, Model = model, VrrSupported = true, DisableAdaptiveSync = !written }],
                _ => (true, false),
                (_, _) => written = true);

            bool applied = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.AreEqual(phase != 3 || refresh == 144, applied);
            Assert.IsTrue(observedOnce);
            Assert.AreEqual(phase is 1 or 2 ? 1 : 0, before.ApplyCount);
            Assert.AreEqual(phase != 3 && refresh == 165 ? 1 : 0, observed.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0, true)]
        [DataRow(0, false)]
        [DataRow(1, true)]
        [DataRow(1, false)]
        [DataRow(2, true)]
        [DataRow(2, false)]
        public void ApplyModelAllows_Confirmation_PreservesRecoveryEvidence(int change, bool confirms)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var firstModel);
            GsyncPlan.TryCreateModelKey("MAN", "1002", out var secondModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144), (22u, true, 144), (33u, false, 60));
            var after = change switch
            {
                1 => FakeSnapshot.Create((11u, true, 60), (22u, true, 144), (33u, false, 60)),
                2 => FakeSnapshot.Create((11u, true, 144), (22u, true, 144), (33u, false, 75)),
                _ => before
            };
            IDisplaySnapshot active = before;
            var written = new HashSet<uint>();
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => active,
                _ => new FakeWatch(false, false, false),
                new FakeClock(),
                () =>
                [
                    new NvidiaModelTarget { DisplayId = 11, Model = firstModel, VrrSupported = true, DisableAdaptiveSync = !written.Contains(11) },
                    new NvidiaModelTarget { DisplayId = 22, Model = secondModel, VrrSupported = true, DisableAdaptiveSync = !written.Contains(22) }
                ],
                id =>
                {
                    if (id == 11)
                    {
                        active = after;
                        return (confirms, false);
                    }

                    return (true, false);
                },
                (target, _) => written.Add(target.DisplayId));

            bool applied = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1002", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.AreEqual(change == 0 && confirms, applied);
            Assert.AreEqual(change == 0 ? 2 : 1, session.ModelSaveAttempts);
            Assert.AreEqual(change == 0, written.Contains(22));
            Assert.AreEqual(0, before.ApplyCount);
            Assert.AreEqual(0, after.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(2)]
        public void ApplyModelAllows_FailedTargetRefresh_PreservesRecoveryEvidence(int change)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var firstModel);
            GsyncPlan.TryCreateModelKey("MAN", "1002", out var secondModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144), (22u, true, 144), (33u, true, 144), (44u, false, 60));
            var after = change switch
            {
                1 => FakeSnapshot.Create((11u, true, 60), (22u, true, 144), (33u, true, 144), (44u, false, 60)),
                2 => FakeSnapshot.Create((11u, true, 144), (22u, true, 144), (33u, true, 144), (44u, false, 75)),
                _ => before
            };
            IDisplaySnapshot active = before;
            int queries = 0;
            var written = new HashSet<uint>();
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => active,
                _ => new FakeWatch(false, false, false),
                new FakeClock(),
                () =>
                {
                    if (++queries == 4)
                    {
                        active = after;
                        return null;
                    }

                    return
                    [
                        new NvidiaModelTarget { DisplayId = 11, Model = firstModel, VrrSupported = true, DisableAdaptiveSync = !written.Contains(11) },
                        new NvidiaModelTarget { DisplayId = 22, Model = firstModel, VrrSupported = true, DisableAdaptiveSync = !written.Contains(22) },
                        new NvidiaModelTarget { DisplayId = 33, Model = secondModel, VrrSupported = true, DisableAdaptiveSync = !written.Contains(33) }
                    ];
                },
                _ => (true, false),
                (target, _) => written.Add(target.DisplayId));

            Assert.IsFalse(backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1002", VrrModelAllow = VrrModelAllow.Allow }
            ]));
            Assert.IsTrue(written.Contains(11));
            Assert.IsFalse(written.Contains(22));
            Assert.AreEqual(change == 0 ? 2 : 1, session.ModelSaveAttempts);
            Assert.AreEqual(change == 0, written.Contains(33));
            Assert.AreEqual(0, before.ApplyCount);
            Assert.AreEqual(0, after.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0, false)]
        [DataRow(1, false)]
        [DataRow(2, false)]
        [DataRow(0, true)]
        [DataRow(1, true)]
        [DataRow(2, true)]
        [DataRow(3, false)]
        [DataRow(3, true)]
        public void ApplyModelAllows_NextModelRefreshPreservesRecoveryEvidence(int change, bool firstNeedsWrite)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var firstModel);
            GsyncPlan.TryCreateModelKey("MAN", "1002", out var secondModel);
            var session = new FakeNvidiaSession([2, 0, 1, 2, 1]);
            var before = FakeSnapshot.Create((11u, true, 144), (22u, true, 144), (33u, false, 60));
            var after = change switch
            {
                1 => FakeSnapshot.Create((11u, true, 60), (22u, true, 144), (33u, false, 60)),
                2 => FakeSnapshot.Create((11u, true, 144), (22u, true, 144), (33u, false, 75)),
                _ => before
            };
            var improved = FakeSnapshot.Create((11u, true, 165), (22u, true, 144), (33u, false, 60));
            IDisplaySnapshot active = before;
            int queries = 0;
            var written = new HashSet<uint>();
            var backend = new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => active,
                _ => new FakeWatch(false, false, false),
                new FakeClock(),
                () =>
                {
                    queries++;
                    if (change == 3 && queries == (firstNeedsWrite ? 4 : 2))
                        active = improved;
                    if (queries == (firstNeedsWrite ? 5 : 3))
                        active = after;

                    return
                    [
                        new NvidiaModelTarget
                        {
                            DisplayId = 11,
                            Model = firstModel,
                            VrrSupported = true,
                            DisableAdaptiveSync = firstNeedsWrite && !written.Contains(11)
                        },
                        new NvidiaModelTarget { DisplayId = 22, Model = secondModel, VrrSupported = true, DisableAdaptiveSync = !written.Contains(22) }
                    ];
                },
                _ => (true, false),
                (target, _) => written.Add(target.DisplayId));

            bool applied = backend.ApplyModelAllows(
            [
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1001", VrrModelAllow = VrrModelAllow.Allow },
                new DisplaySetting { ManufacturerName = "MAN", ProductCodeID = "1002", VrrModelAllow = VrrModelAllow.Allow }
            ]);

            Assert.AreEqual(change == 0, applied);
            Assert.AreEqual(firstNeedsWrite, written.Contains(11));
            Assert.AreEqual(change == 0 ? 2 : 1, session.ModelSaveAttempts);
            Assert.AreEqual(change == 0, written.Contains(22));
            Assert.AreEqual(0, before.ApplyCount);
            Assert.AreEqual(0, after.ApplyCount);
            Assert.AreEqual(0, improved.ApplyCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvApiNative_AdaptiveSyncAndMonitorCapabilitiesHelpers_RoundTripExpectedLayout()
        {
            var caps = NvApiNative.CreateMonitorCapabilitiesGeneric();
            Assert.AreEqual(0x00010044u, BitConverter.ToUInt32(caps, 0));
            Assert.AreEqual((ushort)68, BitConverter.ToUInt16(caps, 4));
            Assert.AreEqual(0x1002u, BitConverter.ToUInt32(caps, 8));
            Assert.IsFalse(NvApiNative.IsMonitorCapabilitiesVrrSupported(caps));

            caps[NvApiNative.MonitorCapabilitiesValidOffset] = 0x1;
            caps[NvApiNative.MonitorCapabilitiesGenericOffset] = 0x1;
            Assert.IsTrue(NvApiNative.IsMonitorCapabilitiesVrrSupported(caps));

            var getBuf = NvApiNative.CreateGetAdaptiveSyncData();
            Assert.AreEqual(0x00010028u, BitConverter.ToUInt32(getBuf, 0));

            var setBuf = NvApiNative.CreateSetAdaptiveSyncData(20000u, disableAdaptiveSync: true, disableFrameSplitting: true);
            Assert.AreEqual(0x00020028u, BitConverter.ToUInt32(setBuf, 0));
            Assert.AreEqual(20000u, NvApiNative.ReadAdaptiveSyncMaxFrameInterval(setBuf));
            Assert.IsTrue(NvApiNative.ReadAdaptiveSyncDisabled(setBuf));
            Assert.IsTrue(NvApiNative.ReadAdaptiveSyncFrameSplittingDisabled(setBuf));
            Assert.AreEqual(20000000ul, BitConverter.ToUInt64(setBuf, NvApiNative.SetAdaptiveSyncMaxFrameIntervalNsOffset));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void DrsSession_PerModelSave_IgnoresInheritedGlobalSettingAndReloadsOnSettingFailure(bool failRead)
        {
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var firstModel);
            GsyncPlan.TryCreateModelKey("DEV", "1002", out var secondModel);

            var persistedProfiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var stagedProfiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var profileByHandle = new Dictionary<IntPtr, string>();
            var handleByProfile = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
            int nextHandle = 10;
            bool failSecondSetting = true;
            int loadCalls = 0;
            int setCalls = 0;

            string ReadUnicode(byte[] buf, int offset)
            {
                int end = offset;
                while (end + 1 < buf.Length && (buf[end] != 0 || buf[end + 1] != 0))
                    end += 2;
                return System.Text.Encoding.Unicode.GetString(buf, offset, end - offset);
            }

            var api = new NvApiNative.Api
            {
                Initialize = () => NvApiNative.NvapiOk,
                Unload = () => NvApiNative.NvapiOk,
                CreateSession = (out IntPtr s) => { s = new IntPtr(1); return NvApiNative.NvapiOk; },
                DestroySession = _ => NvApiNative.NvapiOk,
                LoadSettings = _ =>
                {
                    loadCalls++;
                    stagedProfiles.Clear();
                    foreach (var p in persistedProfiles) stagedProfiles.Add(p);
                    return NvApiNative.NvapiOk;
                },
                SaveSettings = _ =>
                {
                    persistedProfiles.Clear();
                    foreach (var p in stagedProfiles) persistedProfiles.Add(p);
                    return NvApiNative.NvapiOk;
                },
                GetBaseProfile = (IntPtr _, out IntPtr p) => { p = new IntPtr(2); return NvApiNative.NvapiOk; },
                FindProfileByName = (IntPtr _, byte[] nameBytes, out IntPtr p) =>
                {
                    string name = ReadUnicode(nameBytes, 0);
                    if (stagedProfiles.Contains(name))
                    {
                        p = handleByProfile[name];
                        return NvApiNative.NvapiOk;
                    }
                    p = IntPtr.Zero;
                    return NvApiNative.NvapiProfileNotFound;
                },
                CreateProfile = (IntPtr _, byte[] infoBytes, out IntPtr p) =>
                {
                    string name = ReadUnicode(infoBytes, NvApiNative.ProfileNameOffset);
                    stagedProfiles.Add(name);
                    p = new IntPtr(nextHandle++);
                    profileByHandle[p] = name;
                    handleByProfile[name] = p;
                    return NvApiNative.NvapiOk;
                },
                GetApplicationInfo = (_, _, _, _) => NvApiNative.NvapiOk,
                CreateApplication = (_, _, _) => NvApiNative.NvapiOk,
                GetSetting = (_, _, id, buf) =>
                {
                    if (failRead && failSecondSetting && id == GsyncPlan.SettingIds[GsyncPlan.ApplicationMode])
                    {
                        return -1;
                    }

                    // Simulate a value inherited from the global profile (SettingLocation != CurrentProfileLocation)
                    BitConverter.TryWriteBytes(buf.AsSpan(NvApiNative.SettingLocationOffset), 1u);
                    BitConverter.TryWriteBytes(buf.AsSpan(NvApiNative.SettingTypeOffset), NvApiNative.DwordType);
                    BitConverter.TryWriteBytes(buf.AsSpan(NvApiNative.CurrentValueOffset), 1u);
                    return NvApiNative.NvapiOk;
                },
                SetSetting = (_, _, buf) =>
                {
                    setCalls++;
                    uint id = BitConverter.ToUInt32(buf, NvApiNative.SettingIdOffset);
                    if (!failRead && failSecondSetting && id == GsyncPlan.SettingIds[GsyncPlan.ApplicationMode])
                    {
                        return -1;
                    }

                    return NvApiNative.NvapiOk;
                }
            };

            using var session = NvidiaVrrBackend.OpenDrsSession(() => api, out string openError);
            Assert.IsNotNull(session, openError);

            Assert.IsFalse(session.SaveModelChoice(firstModel, true, null, out _));
            Assert.AreEqual(2, loadCalls);

            failSecondSetting = false;
            Assert.IsTrue(session.SaveModelChoice(secondModel, true, null, out string secondError), secondError);
            Assert.AreEqual(failRead ? 3 : 4, setCalls);
            Assert.IsFalse(persistedProfiles.Contains(GsyncPlan.FormatProfileName(firstModel)));
            Assert.IsTrue(persistedProfiles.Contains(GsyncPlan.FormatProfileName(secondModel)));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NvidiaBackend_ModelTargets_ExhaustedCcdRetriesReturnFailure()
        {
            var api = new NvApiNative.Api
            {
                GetDisplayIdByDisplayName = (string name, out uint id) => { id = 0; return 0; },
                GetMonitorCapabilities = (id, data) => 0,
                GetAdaptiveSyncData = (id, data) => 0
            };
            int attempts = 0;
            var targets = NvidiaVrrBackend.QueryModelTargets(
                api,
                (QueryDisplayConfigFlags flags, out uint paths, out uint modes) => { paths = 0; modes = 0; return 0; },
                (flags, ref paths, pathArray, ref modes, modeArray, topology) =>
                {
                    attempts++;
                    return ErrorInsufficientBuffer;
                });
            Assert.AreEqual(3, attempts);
            Assert.IsNull(targets);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, 0, false)]
        [DataRow(false, 0, false)]
        [DataRow(true, 1, false)]
        [DataRow(false, 1, false)]
        [DataRow(true, 2, false)]
        [DataRow(false, 2, false)]
        [DataRow(true, 3, false)]
        [DataRow(false, 3, false)]
        [DataRow(true, 4, false)]
        [DataRow(false, 4, false)]
        [DataRow(true, 5, false)]
        [DataRow(false, 5, false)]
        [DataRow(false, 2, true)]
        [DataRow(false, 3, true)]
        [DataRow(false, 4, true)]
        [DataRow(false, 6, true)]
        [DataRow(false, 7, true)]
        public void NvidiaBackend_ModelTargets_UnreadableMemberRefusesPartialMapping(bool sharedSource, int failure, bool sameModel)
        {
            var first = CreateCcdPath(1u, 11u, 144u, 1u, 0, 1);
            var second = CreateCcdPath(1u, 22u, 144u, 1u, 0, 1);
            if (!sharedSource) second.sourceInfo.id = 1;
            GsyncPlan.TryCreateModelKey("MAN", "1001", out var model);
            int sourceReads = 0;
            int idReads = 0;
            int syncReads = 0;
            int capabilityReads = 0;
            var api = new NvApiNative.Api
            {
                GetDisplayIdByDisplayName = (string name, out uint id) =>
                {
                    id = name == "DISPLAY1" ? 11u : 22u;
                    return ++idReads == 2 && failure == 3 ? -1 : 0;
                },
                GetAdaptiveSyncData = (_, _) => ++syncReads == 2 && failure == 4 ? -1 : 0,
                GetMonitorCapabilities = (_, buffer) =>
                {
                    bool secondRead = ++capabilityReads == 2;
                    if (secondRead && failure == 6)
                    {
                        return -1;
                    }
                    buffer[NvApiNative.MonitorCapabilitiesValidOffset] = secondRead && failure == 7 ? (byte)0 : (byte)1;
                    buffer[NvApiNative.MonitorCapabilitiesGenericOffset] = 1;
                    return 0;
                }
            };
            var targets = NvidiaVrrBackend.QueryModelTargets(
                api,
                (QueryDisplayConfigFlags flags, out uint paths, out uint modes) => { paths = 2; modes = 0; return 0; },
                (flags, ref paths, pathArray, ref modes, modeArray, topology) =>
                {
                    pathArray[0] = first;
                    pathArray[1] = second;
                    return 0;
                },
                adapter => failure == 5 && adapter.LowPart == 2 ? null : true,
                (ref DisplayConfigTargetDeviceName name) =>
                {
                    bool isFirst = name.header.id == 11;
                    name.flags = !isFirst && failure == 0 ? 0u : 4u;
                    name.edidManufactureId = model.Manufacturer;
                    name.edidProductCodeId = isFirst || sameModel ? model.Product : (ushort)0x1002;
                    return !isFirst && failure == 1 ? -1 : 0;
                },
                (ref DisplayConfigSourceDeviceName name) =>
                {
                    name.viewGdiDeviceName = name.header.id == 0 ? "DISPLAY1" : "DISPLAY2";
                    return ++sourceReads == 2 && failure == 2 ? -1 : 0;
                });

            if (sharedSource || sameModel)
            {
                Assert.IsNull(targets);
            }
            else
            {
                Assert.IsNotNull(targets);
                Assert.HasCount(1, targets);
                Assert.AreEqual(model, targets[0].Model);
            }
        }

        #endregion

        #region Display fixtures and driver fakes

        private static VrrRecoveryBackend.DisplaySnapshot CreateCcdSnapshot(
            (uint AdapterLow, uint TargetId, uint RateNum, uint RateDen, uint Width, uint Height, int PosX, int PosY)[] specs,
            Func<DisplayConfigPathInfo[], DisplayConfigModeInfo[], bool> applyConfig = null)
        {
            var paths = new DisplayConfigPathInfo[specs.Length];
            var modes = new DisplayConfigModeInfo[specs.Length * 2];
            for (int i = 0; i < specs.Length; i++)
            {
                var s = specs[i];
                uint srcIdx = (uint)(i * 2);
                uint tgtIdx = (uint)(i * 2 + 1);
                paths[i] = CreateCcdPath(s.AdapterLow, s.TargetId, s.RateNum, s.RateDen, srcIdx, tgtIdx);
                modes[srcIdx] = CreateSourceMode(s.AdapterLow, s.Width, s.Height, s.PosX, s.PosY);
                modes[tgtIdx] = CreateTargetMode(s.AdapterLow, s.Width, s.Height);
            }

            return VrrRecoveryBackend.DisplaySnapshot.Create(
                paths,
                modes,
                luid => luid.LowPart == 1u,
                p => $@"\\?\DISPLAY#MAN1001#{p.targetInfo.id}",
                applyConfig ?? ((_, _) => throw new InvalidOperationException("Unexpected display restore")));
        }

        private static DisplayConfigPathInfo CreateCcdPath(
            uint sourceAdapterLow,
            uint targetId,
            uint rateNum,
            uint rateDen,
            uint sourceModeIdx,
            uint targetModeIdx)
        {
            return new()
            {
                flags = (uint)DisplayConfigPathInfoFlags.Active,
                sourceInfo = new DisplayConfigPathSourceInfo
                {
                    adapterId = new LUID { LowPart = sourceAdapterLow, HighPart = 0 },
                    id = 0,
                    modeInfoIdx = sourceModeIdx
                },
                targetInfo = new DisplayConfigPathTargetInfo
                {
                    adapterId = new LUID { LowPart = targetId == 11u ? 1u : 2u, HighPart = 0 },
                    id = targetId,
                    modeInfoIdx = targetModeIdx,
                    rotation = (uint)DisplayConfigRotation.Identity,
                    scaling = 1,
                    targetAvailable = true,
                    refreshRate = new DisplayConfigRational { Numerator = rateNum, Denominator = rateDen }
                }
            };
        }

        private static DisplayConfigModeInfo CreateSourceMode(uint adapterLow, uint width, uint height, int posX, int posY)
        {
            return new()
            {
                infoType = DisplayConfigModeInfoType.Source,
                adapterId = new LUID { LowPart = adapterLow, HighPart = 0 },
                modeInfo = new DisplayConfigModeInfoUnion
                {
                    sourceMode = new DisplayConfigSourceMode
                    {
                        width = width,
                        height = height,
                        pixelFormat = 1,
                        position = new POINTL { x = posX, y = posY }
                    }
                }
            };
        }

        private static DisplayConfigModeInfo CreateTargetMode(uint adapterLow, uint width, uint height)
        {
            return new()
            {
                infoType = DisplayConfigModeInfoType.Target,
                id = adapterLow == 1u ? 11u : 22u,
                adapterId = new LUID { LowPart = adapterLow, HighPart = 0 },
                modeInfo = new DisplayConfigModeInfoUnion
                {
                    targetMode = new DisplayConfigTargetMode
                    {
                        targetVideoSignalInfo = new DisplayConfigVideoSignalInfo
                        {
                            pixelRate = (ulong)(width + 160) * (height + 45) * 60,
                            activeSize = new DisplayConfig2DRegion { cx = width, cy = height },
                            totalSize = new DisplayConfig2DRegion { cx = width + 160, cy = height + 45 },
                            hSyncFreq = new DisplayConfigRational { Numerator = 67500, Denominator = 1 },
                            vSyncFreq = new DisplayConfigRational { Numerator = 60, Denominator = 1 }
                        }
                    }
                }
            };
        }

        private static DisplayConfigModeInfo CreateDesktopImageMode(
            uint adapterLow,
            int sourceWidth,
            int sourceHeight,
            int regionRight = 0,
            int regionBottom = 0,
            int clipRight = 0,
            int clipBottom = 0)
        {
            return new()
            {
                infoType = DisplayConfigModeInfoType.DesktopImage,
                adapterId = new LUID { LowPart = adapterLow, HighPart = 0 },
                modeInfo = new DisplayConfigModeInfoUnion
                {
                    desktopImageInfo = new DisplayConfigDesktopImageInfo
                    {
                        PathSourceSize = new POINTL { x = sourceWidth, y = sourceHeight },
                        DesktopImageRegion = new RECTL
                        {
                            left = 0,
                            top = 0,
                            right = regionRight > 0 ? regionRight : sourceWidth,
                            bottom = regionBottom > 0 ? regionBottom : sourceHeight
                        },
                        DesktopImageClip = new RECTL
                        {
                            left = 0,
                            top = 0,
                            right = clipRight > 0 ? clipRight : sourceWidth,
                            bottom = clipBottom > 0 ? clipBottom : sourceHeight
                        }
                    }
                }
            };
        }

        private sealed class FakeNvApiState
        {
            private readonly object _gate = new();
            private readonly Dictionary<uint, uint> _settings = new();

            internal int InitializeCount { get; private set; }
            internal int UnloadCount { get; private set; }
            internal int MaxOpen { get; private set; }
            internal int CreateSessionCount { get; private set; }
            internal int DestroySessionCount { get; private set; }
            internal int InitializeStatus { get; set; }
            internal int CreateSessionStatus { get; set; }
            internal int LoadSettingsStatus { get; set; }
            internal int DestroyStatus { get; set; }
            internal Exception ThrowOnGetBaseProfile { get; set; }
            internal Exception ThrowOnLoadSettings { get; set; }

            internal NvApiNative.Api Api { get; }

            internal FakeNvApiState()
            {
                Api = new NvApiNative.Api
                {
                    Initialize = () =>
                    {
                        lock (_gate)
                        {
                            InitializeCount++;
                            MaxOpen = Math.Max(MaxOpen, InitializeCount - UnloadCount);
                        }
                        Thread.Yield();
                        return InitializeStatus;
                    },
                    Unload = () => { lock (_gate) UnloadCount++; return NvApiNative.NvapiOk; },
                    CreateSession = (out IntPtr session) =>
                    {
                        lock (_gate) CreateSessionCount++;
                        session = CreateSessionStatus == NvApiNative.NvapiOk ? new IntPtr(0x100) : IntPtr.Zero;
                        return CreateSessionStatus;
                    },
                    DestroySession = _ => { lock (_gate) DestroySessionCount++; return DestroyStatus; },
                    LoadSettings = _ => ThrowOnLoadSettings != null ? throw ThrowOnLoadSettings : LoadSettingsStatus,
                    SaveSettings = _ => NvApiNative.NvapiOk,
                    GetBaseProfile = (IntPtr _, out IntPtr profile) =>
                    {
                        if (ThrowOnGetBaseProfile != null) throw ThrowOnGetBaseProfile;
                        profile = new IntPtr(0x200);
                        return NvApiNative.NvapiOk;
                    },
                    GetSetting = (_, _, id, buffer) =>
                    {
                        lock (_gate)
                        {
                            if (!_settings.TryGetValue(id, out uint value))
                            {
                                return NvApiNative.NvapiSettingNotFound;
                            }

                            BitConverter.TryWriteBytes(buffer.AsSpan(NvApiNative.SettingTypeOffset), NvApiNative.DwordType);
                            BitConverter.TryWriteBytes(buffer.AsSpan(NvApiNative.CurrentValueOffset), value);
                            return NvApiNative.NvapiOk;
                        }
                    },
                    SetSetting = (_, _, buffer) =>
                    {
                        lock (_gate)
                        {
                            uint id = BitConverter.ToUInt32(buffer, NvApiNative.SettingIdOffset);
                            _settings[id] = NvApiNative.ReadCurrentValue(buffer);
                            return NvApiNative.NvapiOk;
                        }
                    }
                };
            }
        }

        private static FakeSnapshot HdmiSnapshot(int refreshHz, Func<bool> onApply = null) => new((11u, true, refreshHz)) { IsHdmi = true, OnApply = onApply };

        private static NvidiaVrrBackend CreateHdmiBackend(FakeNvidiaSession session, Func<IDisplaySnapshot> query, FakeClock clock)
        {
            var watch = new FakeWatch(isListening: true, waitRemoved: true, waitArrived: true);
            return new NvidiaVrrBackend((out string error) => { error = null; return session; }, () => [true], query, _ => watch, clock);
        }

        private static NvidiaVrrBackend CreateBackend(uint[] initialValues, IDisplaySnapshot[] snapshots, IMonitorReturnWatch watch, IVrrClock clock)
        {
            var queue = new Queue<IDisplaySnapshot>(snapshots);
            IDisplaySnapshot last = snapshots.LastOrDefault(s => s != null);
            var session = new FakeNvidiaSession(initialValues);
            return new NvidiaVrrBackend(
                (out string error) => { error = null; return session; },
                () => [true],
                () => queue.Count > 0 ? queue.Dequeue() : last,
                _ => watch,
                clock);
        }

        private sealed class FakeSnapshot(params (uint TargetId, bool IsNvidia, int RefreshHz)[] targets) : IDisplaySnapshot
        {
            private readonly (uint TargetId, bool IsNvidia, int RefreshHz)[] _targets = targets;

            internal int ApplyCount { get; private set; }
            internal bool IsHdmi { get; init; }
            internal Func<bool> OnApply { get; init; }

            public static FakeSnapshot Create(params (uint TargetId, bool IsNvidia, int RefreshHz)[] targets) => new(targets);

            public bool HasNvidiaTarget() => _targets.Any(t => t.IsNvidia);

            public bool HasNvidiaHdmiTarget() => IsHdmi;

            public IEnumerable<string> NvidiaMonitorPaths() => _targets.Where(t => t.IsNvidia).Select(t => $@"\\?\DISPLAY#MAN1001#{t.TargetId}");

            public bool NvidiaTargetsPresent(IDisplaySnapshot current)
            {
                if (current is not FakeSnapshot other)
                {
                    return false;
                }
                return _targets.Where(t => t.IsNvidia).All(t => other._targets.Any(o => o.TargetId == t.TargetId));
            }

            public bool HasComparableTopology(IDisplaySnapshot other)
            {
                if (other is not FakeSnapshot otherSnapshot || _targets.Length != otherSnapshot._targets.Length)
                {
                    return false;
                }
                foreach (var mine in _targets)
                {
                    var match = otherSnapshot._targets.FirstOrDefault(o => o.TargetId == mine.TargetId);
                    if (match.TargetId == 0)
                    {
                        return false;
                    }
                    if (!mine.IsNvidia && mine.RefreshHz != match.RefreshHz)
                    {
                        return false;
                    }
                }
                return true;
            }

            public bool IsSlowerThan(IDisplaySnapshot other)
            {
                if (other is not FakeSnapshot otherSnapshot)
                {
                    return false;
                }
                return _targets
                    .Where(t => t.IsNvidia)
                    .Any(mine => otherSnapshot._targets.Any(theirs => theirs.TargetId == mine.TargetId && mine.RefreshHz < theirs.RefreshHz));
            }

            public bool Apply()
            {
                ApplyCount++;
                return OnApply?.Invoke() ?? true;
            }
        }

        private sealed class FakeWatch(bool isListening, bool waitRemoved, bool waitArrived, Action onWaitRemoved = null) : IMonitorReturnWatch
        {
            public bool IsListening { get; } = isListening;

            public bool WaitRemoved(int timeoutMs)
            {
                onWaitRemoved?.Invoke();
                return waitRemoved;
            }

            public bool WaitArrived(int timeoutMs) => waitArrived;

            public void Dispose() { }
        }

        private sealed class FakeClock(Action<int> onSleep = null) : IVrrClock
        {
            public long TickCount64 { get; private set; } = 1000;

            public void Sleep(int milliseconds)
            {
                TickCount64 += milliseconds;
                onSleep?.Invoke(milliseconds);
            }
        }

        private sealed class FakeNvidiaSession(
            uint[] initialValues,
            bool saveResult = true,
            Exception throwOnSave = null,
            int failAtAttempt = 0,
            int throwAtAttempt = 0,
            bool reloadResult = true,
            bool mutateBeforeFailure = false,
            uint[] readbackOverride = null,
            Action<int> onSave = null,
            Action onBeforeModelSave = null) : INvidiaDrsSession
        {
            private readonly uint[] _values = [.. initialValues];

            internal int SaveAttempts { get; private set; }
            internal int ModelSaveAttempts { get; private set; }
            internal List<(GsyncPlan.EdidModelKey Model, bool Allow)> SavedModelChoices { get; } = [];
            internal int ReloadAttempts { get; private set; }
            internal bool Disposed { get; private set; }

            public bool Reload(out string error)
            {
                ObjectDisposedException.ThrowIf(Disposed, this);
                ReloadAttempts++;
                error = reloadResult ? null : "Reload failed";
                return reloadResult;
            }

            public bool TryReadValues(out uint[] values, out string error)
            {
                ObjectDisposedException.ThrowIf(Disposed, this);
                values = ReloadAttempts > 0 && readbackOverride != null ? [.. readbackOverride] : [.. _values];
                error = null;
                return true;
            }

            public bool SaveGroup(int[] group, uint[] before, uint[] plan, Func<bool> authorizePersistence)
            {
                ObjectDisposedException.ThrowIf(Disposed, this);
                if (authorizePersistence != null && !authorizePersistence())
                {
                    return false;
                }

                SaveAttempts++;
                onSave?.Invoke(SaveAttempts);
                if (throwOnSave != null) throw throwOnSave;
                if (throwAtAttempt > 0 && SaveAttempts == throwAtAttempt) throw new InvalidOperationException($"Save {SaveAttempts} failed");
                if (!saveResult || (failAtAttempt > 0 && SaveAttempts >= failAtAttempt))
                {
                    if (mutateBeforeFailure)
                    {
                        foreach (int index in group)
                            _values[index] = plan[index];
                    }
                    return false;
                }

                foreach (int index in group)
                    _values[index] = plan[index];
                return true;
            }

            public bool SaveModelChoice(GsyncPlan.EdidModelKey model, bool allow, Func<bool> authorizePersistence, out string error)
            {
                ObjectDisposedException.ThrowIf(Disposed, this);
                onBeforeModelSave?.Invoke();
                if (authorizePersistence != null && !authorizePersistence())
                {
                    error = "Persistence authorization refused";
                    return false;
                }

                ModelSaveAttempts++;
                if (throwOnSave != null) throw throwOnSave;
                if (!saveResult)
                {
                    error = "Save refused";
                    return false;
                }

                SavedModelChoices.Add((model, allow));
                error = null;
                return true;
            }

            public void Dispose() => Disposed = true;
        }

        #endregion
    }
}
