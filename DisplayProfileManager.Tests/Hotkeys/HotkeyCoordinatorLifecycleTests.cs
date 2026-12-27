using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Threading;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Hotkeys;
using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Settings;

namespace DisplayProfileManager.Tests.Hotkeys
{
    [TestClass]
    public class HotkeyCoordinatorLifecycleTests
    {
        private sealed class FakeRegistrar : IGlobalHotkeyRegistrar
        {
            public int UnregisterCalls;
            public int DisposeCalls;
            public int NativeThreadViolations;
            public int OwnerThread;

            private void Record()
            {
                if (Environment.CurrentManagedThreadId != OwnerThread)
                    Interlocked.Increment(ref NativeThreadViolations);
            }

            public int RegisterHotkey(uint virtualKey, uint modifiers, Action callback) => 1;
            public bool UnregisterHotkey(int id) { Record(); return true; }
            public int RegisterProfileHotkey(string id, HotkeyConfig config, Action callback) => 1;
            public bool UnregisterProfileHotkey(string id) { Record(); return true; }
            public void RegisterAllProfileHotkeys(Dictionary<string, HotkeyConfig> hotkeys, Func<string, Action> callbackFactory) => Record();

            public void UnregisterAllProfileHotkeys()
            {
                Record();
                Interlocked.Increment(ref UnregisterCalls);
            }

            public void Dispose()
            {
                Record();
                Interlocked.Increment(ref DisposeCalls);
            }
        }

        private static HotkeyCoordinator Make(Dispatcher owner, FakeRegistrar fake)
        {
            return new HotkeyCoordinator(
                fake,
                (ProfileService)RuntimeHelpers.GetUninitializedObject(typeof(ProfileService)),
                (ProfileApplyService)RuntimeHelpers.GetUninitializedObject(typeof(ProfileApplyService)),
                (SettingsService)RuntimeHelpers.GetUninitializedObject(typeof(SettingsService)),
                () => { },
                null,
                ownerDispatcher: owner);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Capture_OffOwnerRejectsBeforeAnyRegistrarMutation()
        {
            HotkeyCoordinator coordinator = null;
            FakeRegistrar fake = null;
            var owner = new Thread(() =>
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                fake = new FakeRegistrar { OwnerThread = Environment.CurrentManagedThreadId };
                coordinator = Make(dispatcher, fake);
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(owner.Join(5000));

            Assert.ThrowsExactly<InvalidOperationException>(() => coordinator.SuspendForHotkeyCapture());
            Assert.AreEqual(0, fake.UnregisterCalls);
            Assert.AreEqual(0, fake.NativeThreadViolations);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Dispose_LiveForeignThreadQueuesOneOwnerTeardown()
        {
            Dispatcher dispatcher = null;
            HotkeyCoordinator coordinator = null;
            FakeRegistrar fake = null;
            var started = new ManualResetEventSlim();
            var owner = new Thread(() =>
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                fake = new FakeRegistrar { OwnerThread = Environment.CurrentManagedThreadId };
                coordinator = Make(dispatcher, fake);
                started.Set();
                Dispatcher.Run();
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(started.Wait(5000));
            try
            {
                coordinator.Dispose();
                coordinator.Dispose();
                dispatcher.Invoke(() => { }, DispatcherPriority.Background);

                Assert.AreEqual(1, fake.DisposeCalls);
                Assert.AreEqual(1, fake.UnregisterCalls);
                Assert.AreEqual(0, fake.NativeThreadViolations);
            }
            finally
            {
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
                Assert.IsTrue(owner.Join(5000));
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Dispose_ForeignAfterShutdownReportsIncompleteAndNeverCallsNative()
        {
            Dispatcher dispatcher = null;
            HotkeyCoordinator coordinator = null;
            FakeRegistrar fake = null;
            var owner = new Thread(() =>
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                fake = new FakeRegistrar { OwnerThread = Environment.CurrentManagedThreadId };
                coordinator = Make(dispatcher, fake);
                dispatcher.InvokeShutdown();
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(owner.Join(5000));

            Assert.ThrowsExactly<InvalidOperationException>(() => coordinator.Dispose());
            Assert.AreEqual(0, fake.DisposeCalls);
            Assert.AreEqual(0, fake.UnregisterCalls);
            Assert.AreEqual(0, fake.NativeThreadViolations);
        }
    }
}
