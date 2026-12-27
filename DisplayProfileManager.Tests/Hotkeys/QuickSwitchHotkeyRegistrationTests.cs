using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Audio;
using DisplayProfileManager.Displays;
using DisplayProfileManager.Hotkeys;
using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Pointer;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Profiles.Persistence;
using DisplayProfileManager.Scripts;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Models;
using DisplayProfileManager.Settings.Persistence;
using DisplayProfileManager.Vrr;
using DisplayProfileManager.Wallpapers;
using HotkeyKeys = DisplayProfileManager.Hotkeys.Interop.KeyConverter;

namespace DisplayProfileManager.Tests.Hotkeys
{
    [TestClass]
    public class QuickSwitchHotkeyRegistrationTests
    {
        private sealed class FakeRegistrar : IGlobalHotkeyRegistrar
        {
            public int NextId { get; set; } = 100;
            public bool FailNext { get; set; }
            public int FailuresRemaining { get; set; }
            public List<int> Unregistered { get; } = [];
            public List<uint> RegisterAttempts { get; } = [];
            public Dictionary<int, Action> Callbacks { get; } = [];
            public Dictionary<string, int> ProfileIds { get; } = [];
            public Dictionary<int, (uint Key, uint Modifiers)> Chords { get; } = [];
            public HashSet<(uint Key, uint Modifiers)> BlockedChords { get; } = [];
            public bool BlockReleasedRegularChords { get; set; }

            public int RegisterHotkey(uint virtualKey, uint modifiers, Action callback)
            {
                RegisterAttempts.Add(virtualKey);
                if (FailNext || FailuresRemaining > 0 || BlockedChords.Contains((virtualKey, modifiers)))
                {
                    FailNext = false;
                    if (FailuresRemaining > 0)
                        FailuresRemaining--;
                    return -1;
                }

                int id = NextId++;
                Callbacks[id] = callback;
                Chords[id] = (virtualKey, modifiers);
                return id;
            }

            public bool UnregisterHotkey(int hotkeyId)
            {
                Unregistered.Add(hotkeyId);
                Callbacks.Remove(hotkeyId);
                if (Chords.Remove(hotkeyId, out var chord) && BlockReleasedRegularChords && chord.Key == 0x50)
                    BlockedChords.Add(chord);
                return true;
            }

            public bool TryInvoke(int hotkeyId)
            {
                if (!Callbacks.TryGetValue(hotkeyId, out var callback))
                {
                    return false;
                }

                callback();
                return true;
            }

            public int RegisterProfileHotkey(string profileId, HotkeyConfig hotkey, Action callback)
            {
                UnregisterProfileHotkey(profileId);
                int id = RegisterHotkey((uint)HotkeyKeys.ToVirtualKey(hotkey.Key), HotkeyKeys.ConvertModifierKeys(hotkey.ModifierKeys), callback);
                if (id >= 0)
                    ProfileIds.Add(profileId, id);
                return id;
            }

            public bool UnregisterProfileHotkey(string profileId) => !ProfileIds.Remove(profileId, out int id) || UnregisterHotkey(id);

            public void RegisterAllProfileHotkeys(Dictionary<string, HotkeyConfig> profileHotkeys, Func<string, Action> callbackFactory)
            {
                UnregisterAllProfileHotkeys();
                foreach (var pair in profileHotkeys)
                    RegisterProfileHotkey(pair.Key, pair.Value, callbackFactory(pair.Key));
            }

            public void UnregisterAllProfileHotkeys()
            {
                foreach (string id in new List<string>(ProfileIds.Keys))
                    UnregisterProfileHotkey(id);
            }

            public void Dispose() { }
        }

        private sealed class FakeSettingsStore : ISettingsStore
        {
            public string SettingsFilePath => @"C:\Config\Settings.json";
            public string AppDataFolder => @"C:\Config";
            public AppSettings LoadedSettings { get; set; } = new AppSettings();
            public Func<AppSettings, Task> BeforeSaveAsync { get; set; }
            public Func<AppSettings, bool> ShouldSave { get; set; }
            public int SaveAttempts { get; private set; }

            public bool FailLoad { get; set; }

            public Task<AppSettings> LoadAsync() => FailLoad ? Task.FromException<AppSettings>(new InvalidOperationException("Synthetic load failure")) : Task.FromResult(LoadedSettings);

            public async Task<bool> SaveAsync(AppSettings settings)
            {
                SaveAttempts++;
                if (BeforeSaveAsync != null)
                    await BeforeSaveAsync(settings);

                if (ShouldSave?.Invoke(settings) == false)
                {
                    return false;
                }

                LoadedSettings = settings;
                return true;
            }
        }

        private static SettingsService CreateLoadedSettings(HotkeyConfig hotkey, bool enabled)
        {
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings
                {
                    QuickSwitchEnabled = enabled,
                    QuickSwitchHotkey = hotkey.Clone()
                }
            };
            var settings = new SettingsService(store);
            Assert.IsTrue(settings.LoadSettingsAsync().GetAwaiter().GetResult());
            return settings;
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_Enabled_RegistersHotkey()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });
            var hotkey = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);

            var result = registration.Reconcile(true, hotkey);

            Assert.AreEqual(QuickSwitchRegistrationResult.Registered, result);
            Assert.IsTrue(registration.IsRegistered);
            Assert.AreEqual(hotkey, registration.RegisteredHotkey);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_Disabled_UnregistersActiveHotkey()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });
            registration.Reconcile(true, new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt));

            var result = registration.Reconcile(false, null);

            Assert.AreEqual(QuickSwitchRegistrationResult.Disabled, result);
            Assert.IsFalse(registration.IsRegistered);
            CollectionAssert.AreEqual(new[] { 100 }, registrar.Unregistered.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_ClearedAndDisabled_UnregistersWithoutStaleRegistration()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });
            registration.Reconcile(true, new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt));

            var result = registration.Reconcile(false, new HotkeyConfig());

            Assert.AreEqual(QuickSwitchRegistrationResult.Disabled, result);
            Assert.IsFalse(registration.IsRegistered);
            Assert.IsNull(registration.RegisteredHotkey);
            CollectionAssert.AreEqual(new[] { 100 }, registrar.Unregistered.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_ClearAssignWhileDisabledThenEnable_RegistersReplacement()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });
            var original = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);
            var replacement = new HotkeyConfig(Key.O, ModifierKeys.Control | ModifierKeys.Shift);

            Assert.AreEqual(QuickSwitchRegistrationResult.Registered, registration.Reconcile(true, original));
            Assert.AreEqual(QuickSwitchRegistrationResult.Disabled, registration.Reconcile(false, new HotkeyConfig()));
            Assert.IsFalse(registration.IsRegistered);
            CollectionAssert.AreEqual(new[] { 100 }, registrar.Unregistered.ToArray());

            Assert.AreEqual(QuickSwitchRegistrationResult.Disabled, registration.Reconcile(false, replacement));
            Assert.IsFalse(registration.IsRegistered);
            Assert.AreEqual(101, registrar.NextId);

            Assert.AreEqual(QuickSwitchRegistrationResult.Registered, registration.Reconcile(true, replacement));
            Assert.IsTrue(registration.IsRegistered);
            Assert.AreEqual(replacement, registration.RegisteredHotkey);
            Assert.AreEqual(102, registrar.NextId);
            CollectionAssert.AreEqual(new[] { 100 }, registrar.Unregistered.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_ChangedHotkey_ReplacesRegistrationWithoutStaleCallback()
        {
            var registrar = new FakeRegistrar();
            int shown = 0;
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => shown++);
            registration.Reconcile(true, new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt));
            var staleCallback = registrar.Callbacks[100];

            var result = registration.Reconcile(true, new HotkeyConfig(Key.O, ModifierKeys.Control | ModifierKeys.Alt));

            Assert.AreEqual(QuickSwitchRegistrationResult.Registered, result);
            Assert.AreEqual(Key.O, registration.RegisteredHotkey.Key);
            CollectionAssert.AreEqual(new[] { 100 }, registrar.Unregistered.ToArray());
            staleCallback();
            Assert.AreEqual(0, shown);
            Assert.IsTrue(registrar.TryInvoke(101));
            Assert.AreEqual(1, shown);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_EnabledInvalidReplacement_PreservesPreviousRegistration()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });
            var original = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);
            registration.Reconcile(true, original);

            var result = registration.Reconcile(true, new HotkeyConfig());

            Assert.AreEqual(QuickSwitchRegistrationResult.Failed, result);
            Assert.IsTrue(registration.IsRegistered);
            Assert.AreEqual(original, registration.RegisteredHotkey);
            Assert.AreEqual(0, registrar.Unregistered.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_StartupEnabledInvalidHotkey_FailsWithoutCreatingRegistration()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });

            var result = registration.Reconcile(true, new HotkeyConfig());

            Assert.AreEqual(QuickSwitchRegistrationResult.Failed, result);
            Assert.IsFalse(registration.IsRegistered);
            Assert.AreEqual(100, registrar.NextId);
            Assert.AreEqual(0, registrar.Unregistered.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_LockKeyWhenDisallowed_SkipsRegistrationWithoutFailure()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });
            var hotkey = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);

            var result = registration.Reconcile(true, hotkey, allowLockKeys: false);

            Assert.AreEqual(QuickSwitchRegistrationResult.Disabled, result);
            Assert.IsFalse(registration.IsRegistered);
            Assert.AreEqual(0, registrar.RegisterAttempts.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_LockKeyWhenAllowed_RegistersAndTurningOffUnregisters()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });
            var hotkey = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);

            var enabledResult = registration.Reconcile(true, hotkey, allowLockKeys: true);
            Assert.AreEqual(QuickSwitchRegistrationResult.Registered, enabledResult);
            Assert.IsTrue(registration.IsRegistered);
            CollectionAssert.AreEqual(new[] { 0x14u }, registrar.RegisterAttempts.ToArray());

            var disabledResult = registration.Reconcile(true, hotkey, allowLockKeys: false);
            Assert.AreEqual(QuickSwitchRegistrationResult.Disabled, disabledResult);
            Assert.IsFalse(registration.IsRegistered);
            CollectionAssert.AreEqual(new[] { 100 }, registrar.Unregistered.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_LockKeyDisallowedAndReplacementFails_DoesNotPreserveForbiddenRegistration()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });
            var original = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            Assert.AreEqual(QuickSwitchRegistrationResult.Registered, registration.Reconcile(true, original, allowLockKeys: true));
            registrar.FailNext = true;

            var result = registration.Reconcile(true, new HotkeyConfig(Key.F1, ModifierKeys.Control), allowLockKeys: false);

            Assert.AreEqual(QuickSwitchRegistrationResult.Failed, result);
            Assert.IsFalse(registration.IsRegistered);
            Assert.AreEqual(0, registrar.Chords.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FilterRegistrableProfileHotkeys_LockKeysSkippedWhenDisallowed_KeptWhenAllowed()
        {
            var stored = new Dictionary<string, HotkeyConfig>
            {
                ["regular"] = new(Key.F1, ModifierKeys.Control, true),
                ["caps"] = new(Key.CapsLock, ModifierKeys.None, true),
                ["num"] = new(Key.NumLock, ModifierKeys.Control | ModifierKeys.Shift, true),
                ["scroll"] = new(Key.Scroll, ModifierKeys.Alt, true)
            };

            var whenDisallowed = HotkeyCoordinator.FilterRegistrableProfileHotkeys(stored, allowLockKeys: false);
            Assert.AreEqual(1, whenDisallowed.Count);
            Assert.IsTrue(whenDisallowed.ContainsKey("regular"));
            Assert.AreEqual(4, stored.Count);

            var whenAllowed = HotkeyCoordinator.FilterRegistrableProfileHotkeys(stored, allowLockKeys: true);
            Assert.AreEqual(4, whenAllowed.Count);
            Assert.IsTrue(whenAllowed.ContainsKey("caps"));
            Assert.IsTrue(whenAllowed.ContainsKey("num"));
            Assert.IsTrue(whenAllowed.ContainsKey("scroll"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Reconcile_ReplacementConflict_PreservesPreviousRegistration()
        {
            var registrar = new FakeRegistrar();
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => { });
            registration.Reconcile(true, new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt));
            registrar.FailNext = true;

            var result = registration.Reconcile(true, new HotkeyConfig(Key.O, ModifierKeys.Control | ModifierKeys.Alt));

            Assert.AreEqual(QuickSwitchRegistrationResult.Failed, result);
            Assert.IsTrue(registration.IsRegistered);
            Assert.AreEqual(Key.P, registration.RegisteredHotkey.Key);
            Assert.AreEqual(0, registrar.Unregistered.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeferredProfileCallback_UnregisteredBeforeDispatch_IsIgnored()
        {
            var registrar = new FakeRegistrar();
            int invoked = 0;
            int id = registrar.RegisterProfileHotkey("profile", new HotkeyConfig(Key.NumLock, ModifierKeys.Control), () => invoked++);
            var deferred = DisplayProfileManager.Hotkeys.Interop.GlobalHotkeyRegistrar.CreateDeferredCallback(registrar.Callbacks, id, registrar.Callbacks[id]);

            registrar.UnregisterProfileHotkey("profile");
            int replacementId = registrar.RegisterProfileHotkey("profile", new HotkeyConfig(Key.NumLock, ModifierKeys.Control), () => invoked++);
            deferred();
            Assert.AreEqual(0, invoked);
            DisplayProfileManager.Hotkeys.Interop.GlobalHotkeyRegistrar.CreateDeferredCallback(
                registrar.Callbacks,
                replacementId,
                registrar.Callbacks[replacementId])();
            Assert.AreEqual(1, invoked);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Disable_RegisteredChord_RemovesCallbackBeforeRecorderReuse()
        {
            var registrar = new FakeRegistrar();
            int invoked = 0;
            using var registration = new QuickSwitchHotkeyRegistration(registrar, () => invoked++);
            registration.Reconcile(true, new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt));

            Assert.IsTrue(registrar.TryInvoke(100));
            Assert.AreEqual(1, invoked);

            registration.Disable();

            Assert.IsFalse(registrar.TryInvoke(100));
            Assert.AreEqual(1, invoked);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SuspensionGate_NestedScopes_ResumeOnlyAfterFinalDispose()
        {
            var gate = new HotkeySuspensionGate(Dispatcher.CurrentDispatcher);
            int suspended = 0;
            int resumed = 0;

            using var first = gate.Enter(() => suspended++, () => resumed++);
            var second = gate.Enter(() => suspended++, () => resumed++);

            Assert.IsTrue(gate.IsSuspended);
            Assert.AreEqual(1, suspended);
            first.Dispose();
            Assert.IsTrue(gate.IsSuspended);
            Assert.AreEqual(0, resumed);

            second.Dispose();

            Assert.IsFalse(gate.IsSuspended);
            Assert.AreEqual(1, resumed);
            second.Dispose();
            Assert.AreEqual(1, resumed);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SuspensionGate_ShutdownDuringSuspension_DoesNotResume()
        {
            var gate = new HotkeySuspensionGate(Dispatcher.CurrentDispatcher);
            int resumed = 0;
            var scope = gate.Enter(() => { }, () => resumed++);

            gate.Shutdown();
            scope.Dispose();

            Assert.IsFalse(gate.IsSuspended);
            Assert.AreEqual(0, resumed);
            using var afterShutdown = gate.Enter(() => Assert.Fail("shutdown gate must not suspend again"), () => resumed++);
            Assert.AreEqual(0, resumed);
        }

        private sealed class TransactionFixture : IDisposable
        {
            private readonly Thread _owner;

            internal FakeRegistrar Registrar { get; } = new();
            internal FakeSettingsStore Store { get; }
            internal SettingsService Settings { get; }
            internal ProfileService Profiles { get; }
            internal Dispatcher Dispatcher { get; private set; }
            internal HotkeyCoordinator Coordinator { get; private set; }
            internal List<string> Warnings { get; } = [];
            internal int ShowCount { get; private set; }

            internal TransactionFixture(HotkeyConfig chord, bool enabled = true, bool allowLockKeys = true, bool blocked = false)
            {
                Store = new FakeSettingsStore
                {
                    LoadedSettings = new AppSettings
                    {
                        QuickSwitchEnabled = enabled,
                        QuickSwitchHotkey = chord.Clone(),
                        AllowLockKeysAsHotkeys = allowLockKeys
                    }
                };
                Settings = new SettingsService(Store);
                Assert.IsTrue(Settings.LoadSettingsAsync().GetAwaiter().GetResult());
                if (blocked)
                    Registrar.BlockedChords.Add(((uint)HotkeyKeys.ToVirtualKey(chord.Key), HotkeyKeys.ConvertModifierKeys(chord.ModifierKeys)));

                Profiles = new ProfileService(
                    new InMemoryProfileStore(),
                    new ProfileMigrationService(Settings),
                    new ProfileDraftFactory(),
                    new ProfileCaptureService(),
                    Settings,
                    () => [],
                    () => []);
                var apply = (ProfileApplyService)RuntimeHelpers.GetUninitializedObject(typeof(ProfileApplyService));
                using var ready = new ManualResetEventSlim();
                Exception failure = null;
                _owner = new Thread(() =>
                {
                    try
                    {
                        Dispatcher = Dispatcher.CurrentDispatcher;
                        Coordinator = new HotkeyCoordinator(Registrar, Profiles, apply, Settings, () => ShowCount++, Warnings.Add, ownerDispatcher: Dispatcher);
                        Coordinator.Start();
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                    finally
                    {
                        ready.Set();
                    }

                    if (failure == null)
                        Dispatcher.Run();
                });
                _owner.SetApartmentState(ApartmentState.STA);
                _owner.Start();
                Assert.IsTrue(ready.Wait(5000));
                if (failure != null)
                    ExceptionDispatchInfo.Capture(failure).Throw();
            }

            internal IDisposable Suspend() => Dispatcher.Invoke(Coordinator.SuspendForHotkeyCapture);

            internal void Resume(IDisposable scope) => Dispatcher.Invoke(scope.Dispose);

            internal void Drain() => Dispatcher.Invoke(() => { }, DispatcherPriority.Background);

            internal void AssertState(HotkeyConfig chord, bool enabled, bool active)
            {
                Dispatcher.Invoke(() =>
                {
                    Assert.AreEqual(chord, Settings.GetQuickSwitchHotkey());
                    Assert.AreEqual(chord, Store.LoadedSettings.QuickSwitchHotkey);
                    Assert.AreEqual(enabled, Settings.IsQuickSwitchEnabled());
                    Assert.AreEqual(enabled, Store.LoadedSettings.QuickSwitchEnabled);
                    Assert.AreEqual(active ? 1 : 0, Registrar.Chords.Count);
                    if (active)
                    {
                        var expected = ((uint)HotkeyKeys.ToVirtualKey(chord.Key), HotkeyKeys.ConvertModifierKeys(chord.ModifierKeys));
                        Assert.IsTrue(Registrar.Chords.ContainsValue(expected));
                    }
                }, DispatcherPriority.Background);
            }

            public void Dispose()
            {
                Coordinator.Dispose();
                Dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
                Assert.IsTrue(_owner.Join(5000));
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_ChordOwnedByProfile_IsUnavailableUntilProfileIsDeleted()
        {
            var previous = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);
            var owned = new HotkeyConfig(Key.O, ModifierKeys.Control | ModifierKeys.Alt, true);
            using var fixture = new TransactionFixture(previous);
            var profile = ProfileDraftFactory.CreateNewProfile("Profile");
            profile.HotkeyConfig = owned;
            Assert.IsTrue(await fixture.Profiles.AddProfileAsync(profile));
            fixture.Drain();

            Assert.AreEqual(QuickSwitchChangeResult.Unavailable, await fixture.Coordinator.SetQuickSwitchHotkeyAsync(owned).WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.AreEqual(previous, fixture.Settings.GetQuickSwitchHotkey());
            Assert.HasCount(1, fixture.Registrar.ProfileIds);

            Assert.IsTrue(await fixture.Profiles.DeleteProfileAsync(profile.Id));
            fixture.Drain();
            Assert.IsEmpty(fixture.Registrar.ProfileIds);

            Assert.AreEqual(QuickSwitchChangeResult.Saved, await fixture.Coordinator.SetQuickSwitchHotkeyAsync(owned).WaitAsync(TimeSpan.FromSeconds(5)));
            fixture.AssertState(owned, true, true);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_ReplacementFailure_PreservesWorkingShortcutWithoutWrite()
        {
            var previous = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);
            var requested = new HotkeyConfig(Key.O, ModifierKeys.Control | ModifierKeys.Shift);
            using var fixture = new TransactionFixture(previous);
            var capture = fixture.Suspend();
            fixture.Dispatcher.Invoke(() => fixture.Registrar.FailNext = true);

            Assert.AreEqual(
                QuickSwitchChangeResult.Unavailable,
                await fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested).WaitAsync(TimeSpan.FromSeconds(5)));
            fixture.AssertState(previous, true, false);
            Assert.AreEqual(0, fixture.Store.SaveAttempts);
            fixture.Resume(capture);

            fixture.AssertState(previous, true, true);
            CollectionAssert.AreEqual(new uint[] { 0x50, 0x4f, 0x50, 0x50 }, fixture.Registrar.RegisterAttempts.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_DeferredCallbackFromReplacedShortcut_IsIgnored()
        {
            var previous = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            var requested = new HotkeyConfig(Key.F2, ModifierKeys.Control);
            using var fixture = new TransactionFixture(previous);
            var deferred = fixture.Dispatcher.Invoke(() => fixture.Registrar.Callbacks[fixture.Registrar.NextId - 1]);

            Assert.AreEqual(QuickSwitchChangeResult.Saved, await fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested).WaitAsync(TimeSpan.FromSeconds(5)));
            fixture.Dispatcher.Invoke(() =>
            {
                deferred();
                Assert.AreEqual(0, fixture.ShowCount);
                Assert.IsTrue(fixture.Registrar.TryInvoke(fixture.Registrar.NextId - 1));
                Assert.AreEqual(1, fixture.ShowCount);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("OptOut", Key.CapsLock)]
        [DataRow("Disable", Key.CapsLock)]
        [DataRow("Clear", Key.CapsLock)]
        [DataRow("Disable", Key.F1)]
        [DataRow("Clear", Key.F1)]
        [DataRow("Replace", Key.F1)]
        [DataRow("Replace", Key.CapsLock)]
        public void Transaction_CommittedIntentBeforeOwnerReconciliation_IgnoresObsoleteCallback(string change, Key key)
        {
            var chord = new HotkeyConfig(key, ModifierKeys.Control);
            var replacement = new HotkeyConfig(Key.F2, ModifierKeys.Control);
            using var fixture = new TransactionFixture(chord);
            fixture.Dispatcher.Invoke(() =>
            {
                int id = fixture.Registrar.NextId - 1;
                Assert.IsTrue(fixture.Registrar.TryInvoke(id));
                Assert.AreEqual(1, fixture.ShowCount);

                Assert.IsTrue(Task.Run(() => change switch
                {
                    "OptOut" => fixture.Settings.SetAllowLockKeysAsHotkeysAsync(false),
                    "Disable" => fixture.Settings.SetQuickSwitchEnabledAsync(false),
                    "Clear" => fixture.Settings.ClearQuickSwitchHotkeyAsync(),
                    "Replace" => fixture.Settings.SetQuickSwitchHotkeyAsync(replacement),
                    _ => throw new ArgumentOutOfRangeException(nameof(change))
                }).GetAwaiter().GetResult());

                Assert.IsTrue(fixture.Registrar.TryInvoke(id));
                Assert.AreEqual(1, fixture.ShowCount);
            });

            bool enabled = change is "OptOut" or "Replace";
            fixture.AssertState(change == "Clear" ? new HotkeyConfig() : change == "Replace" ? replacement : chord, enabled, change == "Replace");
            Assert.AreEqual(1, fixture.Store.SaveAttempts);
            if (change == "Replace")
            {
                fixture.Dispatcher.Invoke(() =>
                {
                    Assert.IsTrue(fixture.Registrar.TryInvoke(fixture.Registrar.NextId - 1));
                    Assert.AreEqual(2, fixture.ShowCount);
                });
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Transaction_DeferredCallbackFromBeforeCapture_IsIgnoredAfterResume()
        {
            using var fixture = new TransactionFixture(new HotkeyConfig(Key.CapsLock, ModifierKeys.Control));
            var deferred = fixture.Dispatcher.Invoke(() => fixture.Registrar.Callbacks[fixture.Registrar.NextId - 1]);
            var capture = fixture.Suspend();
            fixture.Resume(capture);

            fixture.Dispatcher.Invoke(() =>
            {
                deferred();
                Assert.AreEqual(0, fixture.ShowCount);
                Assert.IsTrue(fixture.Registrar.TryInvoke(fixture.Registrar.NextId - 1));
                Assert.AreEqual(1, fixture.ShowCount);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_BeforeSave_RegistersAndSuppressesUncommittedCallback()
        {
            var previous = new HotkeyConfig(Key.F1, ModifierKeys.Control);
            var requested = new HotkeyConfig(Key.F2, ModifierKeys.Control);
            using var fixture = new TransactionFixture(previous);
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Store.BeforeSaveAsync = async _ =>
            {
                entered.TrySetResult(true);
                await release.Task;
            };
            try
            {
                var change = fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                fixture.Dispatcher.Invoke(() =>
                {
                    Assert.AreEqual(previous, fixture.Settings.GetQuickSwitchHotkey());
                    Assert.AreEqual(previous, fixture.Store.LoadedSettings.QuickSwitchHotkey);
                    Assert.AreEqual(1, fixture.Registrar.Chords.Count);
                    Assert.AreEqual((0x71u, 2u), fixture.Registrar.Chords[fixture.Registrar.NextId - 1]);
                    Assert.IsTrue(fixture.Registrar.TryInvoke(fixture.Registrar.NextId - 1));
                    Assert.AreEqual(0, fixture.ShowCount);
                });
                release.SetResult(true);
                Assert.AreEqual(QuickSwitchChangeResult.Saved, await change.WaitAsync(TimeSpan.FromSeconds(5)));
                fixture.AssertState(requested, true, true);
                Assert.AreEqual(1, fixture.Store.SaveAttempts);
                fixture.Dispatcher.Invoke(() =>
                {
                    Assert.IsTrue(fixture.Registrar.TryInvoke(fixture.Registrar.NextId - 1));
                    Assert.AreEqual(1, fixture.ShowCount);
                });
            }
            finally
            {
                release.TrySetResult(true);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Transaction_SaveFailure_CompensatesOnlyLiveRegistration(bool priorUnavailable)
        {
            var previous = new HotkeyConfig(Key.F1, ModifierKeys.Control);
            var requested = new HotkeyConfig(Key.F2, ModifierKeys.Control);
            using var fixture = new TransactionFixture(previous);
            fixture.Store.BeforeSaveAsync = _ =>
            {
                if (priorUnavailable)
                    fixture.Registrar.BlockedChords.Add((0x70u, 2u));
                return Task.CompletedTask;
            };
            fixture.Store.ShouldSave = _ => false;

            Assert.AreEqual(
                QuickSwitchChangeResult.SaveFailed,
                await fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested).WaitAsync(TimeSpan.FromSeconds(5)));

            fixture.AssertState(previous, true, !priorUnavailable);
            Assert.AreEqual(1, fixture.Store.SaveAttempts);
            Assert.AreEqual(priorUnavailable, fixture.Warnings.Exists(w => w.Contains("unavailable", StringComparison.Ordinal)));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_QueuedLockChordAfterOptOut_RejectsWithoutWrite()
        {
            var previous = new HotkeyConfig(Key.F1, ModifierKeys.Control);
            var requested = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            using var fixture = new TransactionFixture(previous);
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Store.BeforeSaveAsync = async _ =>
            {
                entered.TrySetResult(true);
                await release.Task;
            };
            try
            {
                var disable = fixture.Dispatcher.Invoke(() => fixture.Settings.SetAllowLockKeysAsHotkeysAsync(false));
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                var change = fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested);
                fixture.Drain();
                release.SetResult(true);
                Assert.IsTrue(await disable.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.AreEqual(QuickSwitchChangeResult.PolicyDenied, await change.WaitAsync(TimeSpan.FromSeconds(5)));
                fixture.AssertState(previous, true, true);
                Assert.AreEqual(1, fixture.Store.SaveAttempts);
            }
            finally
            {
                release.TrySetResult(true);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_ReloadPolicy_ReconcilesWithoutWritingSettings()
        {
            var chord = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            using var fixture = new TransactionFixture(chord);
            fixture.AssertState(chord, true, true);

            fixture.Store.LoadedSettings = new AppSettings
            {
                QuickSwitchEnabled = true,
                QuickSwitchHotkey = chord.Clone(),
                AllowLockKeysAsHotkeys = false
            };
            Assert.IsTrue(await fixture.Settings.LoadSettingsAsync());
            fixture.AssertState(chord, true, false);

            fixture.Dispatcher.Invoke(() => fixture.Registrar.BlockedChords.Add((0x14u, 2u)));
            fixture.Store.LoadedSettings = new AppSettings
            {
                QuickSwitchEnabled = true,
                QuickSwitchHotkey = chord.Clone(),
                AllowLockKeysAsHotkeys = true
            };
            Assert.IsTrue(await fixture.Settings.LoadSettingsAsync());
            fixture.AssertState(chord, true, false);
            Assert.IsTrue(fixture.Warnings.Exists(w => w.Contains("unavailable", StringComparison.Ordinal)));

            fixture.Dispatcher.Invoke(() => fixture.Registrar.BlockedChords.Clear());
            fixture.Dispatcher.Invoke(fixture.Coordinator.RegisterAllProfileHotkeys);
            fixture.AssertState(chord, true, true);
            Assert.AreEqual(0, fixture.Store.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_FailedReload_ReconcilesDefaultsAndRecoversSavedIntent()
        {
            var chord = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            using var fixture = new TransactionFixture(chord);
            fixture.AssertState(chord, true, true);

            fixture.Store.FailLoad = true;
            Assert.IsFalse(await fixture.Settings.LoadSettingsAsync());
            Assert.IsFalse(fixture.Settings.AreLockKeysAsHotkeysAllowed());
            Assert.IsFalse(fixture.Settings.IsQuickSwitchEnabled());
            Assert.AreEqual(chord, fixture.Store.LoadedSettings.QuickSwitchHotkey);
            fixture.Dispatcher.Invoke(() => Assert.AreEqual(0, fixture.Registrar.Chords.Count), DispatcherPriority.Background);

            fixture.Store.FailLoad = false;
            Assert.IsTrue(await fixture.Settings.LoadSettingsAsync());
            fixture.AssertState(chord, true, true);
            Assert.AreEqual(0, fixture.Store.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_ResumeConflictAfterAcceptedCapture_KeepsSavedIntent()
        {
            var previous = new HotkeyConfig(Key.F1, ModifierKeys.Control);
            var requested = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            using var fixture = new TransactionFixture(previous);
            var capture = fixture.Suspend();

            Assert.AreEqual(QuickSwitchChangeResult.Saved, await fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested).WaitAsync(TimeSpan.FromSeconds(5)));
            fixture.AssertState(requested, true, false);
            fixture.Dispatcher.Invoke(() => fixture.Registrar.BlockedChords.Add((0x14u, 2u)));
            fixture.Resume(capture);

            fixture.AssertState(requested, true, false);
            Assert.AreEqual(1, fixture.Store.SaveAttempts);
            Assert.IsTrue(fixture.Warnings.Exists(w => w.Contains("unavailable", StringComparison.Ordinal)));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Transaction_NewEditQueuedDuringFailedPersistence_PreservesNewerIntent(bool clear)
        {
            var previous = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            var requested = new HotkeyConfig(Key.F1, ModifierKeys.Control);
            var replacement = new HotkeyConfig(Key.F2, ModifierKeys.Control);
            using var fixture = new TransactionFixture(previous);
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Store.BeforeSaveAsync = async proposed =>
            {
                if (proposed.QuickSwitchHotkey.Equals(requested))
                {
                    entered.TrySetResult(true);
                    await release.Task;
                }
            };
            fixture.Store.ShouldSave = proposed => !proposed.QuickSwitchHotkey.Equals(requested);

            try
            {
                var first = fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                var second = clear ? fixture.Coordinator.ClearQuickSwitchHotkeyAsync() : fixture.Coordinator.SetQuickSwitchHotkeyAsync(replacement);
                fixture.Drain();
                release.SetResult(true);
                Assert.AreEqual(QuickSwitchChangeResult.SaveFailed, await first.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.AreEqual(QuickSwitchChangeResult.Saved, await second.WaitAsync(TimeSpan.FromSeconds(5)));

                fixture.AssertState(clear ? new HotkeyConfig() : replacement, !clear, !clear);
                Assert.AreEqual(2, fixture.Store.SaveAttempts);
            }
            finally
            {
                release.TrySetResult(true);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public async Task PassiveReconciliation_OptOutAfterUnavailableLockChord_PreservesSavedIntent(bool hasFallback)
        {
            var requested = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            var previous = hasFallback ? new HotkeyConfig(Key.F1, ModifierKeys.Control) : requested;
            using var fixture = new TransactionFixture(previous, blocked: !hasFallback);
            fixture.Dispatcher.Invoke(() => fixture.Registrar.BlockedChords.Add((0x14u, 2u)));

            Assert.IsTrue(await fixture.Settings.SetQuickSwitchHotkeyAsync(requested));
            Assert.IsTrue(await fixture.Settings.SetAllowLockKeysAsHotkeysAsync(false));

            fixture.AssertState(requested, true, false);
            Assert.AreEqual(2, fixture.Store.SaveAttempts);
            Assert.IsFalse(fixture.Settings.AreLockKeysAsHotkeysAllowed());
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public void PassiveReconciliation_OptOutAndInQueued_PreservesSavedIntent(bool hasFallback)
        {
            var requested = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            var previous = hasFallback ? new HotkeyConfig(Key.F1, ModifierKeys.Control) : requested;
            using var fixture = new TransactionFixture(previous, blocked: !hasFallback);
            fixture.Dispatcher.Invoke(() =>
            {
                fixture.Registrar.BlockedChords.Add((0x14u, 2u));
                Task.Run(async () =>
                {
                    Assert.IsTrue(await fixture.Settings.SetQuickSwitchHotkeyAsync(requested));
                    Assert.IsTrue(await fixture.Settings.SetAllowLockKeysAsHotkeysAsync(false));
                    Assert.IsTrue(await fixture.Settings.SetAllowLockKeysAsHotkeysAsync(true));
                }).GetAwaiter().GetResult();
            });

            fixture.AssertState(requested, true, false);
            Assert.AreEqual(3, fixture.Store.SaveAttempts);
            Assert.IsTrue(fixture.Settings.AreLockKeysAsHotkeysAllowed());
            Assert.IsTrue(fixture.Warnings.Exists(w => w.Contains("unavailable", StringComparison.Ordinal)));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public async Task Transaction_SameChordRecapturedAfterPassiveFailure_RetriesWithoutStaleWrite(bool hasFallback)
        {
            var requested = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            var previous = hasFallback ? new HotkeyConfig(Key.F1, ModifierKeys.Control) : requested;
            using var fixture = new TransactionFixture(previous, blocked: !hasFallback);
            fixture.Dispatcher.Invoke(() => fixture.Registrar.BlockedChords.Add((0x14u, 2u)));
            Assert.IsTrue(await fixture.Settings.SetQuickSwitchHotkeyAsync(requested));
            Assert.IsTrue(await fixture.Settings.SetThemeAsync("Dark"));
            fixture.AssertState(requested, true, false);
            Assert.AreEqual(2, fixture.Store.SaveAttempts);

            fixture.Dispatcher.Invoke(() => fixture.Registrar.BlockedChords.Clear());
            Assert.AreEqual(QuickSwitchChangeResult.Saved, await fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested).WaitAsync(TimeSpan.FromSeconds(5)));

            fixture.AssertState(requested, true, true);
            Assert.AreEqual(3, fixture.Store.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_SameChordRecapturedAndFallbackRegisters_KeepsEnabledIntent()
        {
            var chord = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            using var fixture = new TransactionFixture(chord);
            var capture = fixture.Suspend();
            fixture.Dispatcher.Invoke(() => fixture.Registrar.FailNext = true);

            Assert.AreEqual(QuickSwitchChangeResult.Saved, await fixture.Coordinator.SetQuickSwitchHotkeyAsync(chord).WaitAsync(TimeSpan.FromSeconds(5)));
            fixture.AssertState(chord, true, false);
            fixture.Resume(capture);

            fixture.AssertState(chord, true, true);
            Assert.AreEqual(1, fixture.Store.SaveAttempts);
            Assert.AreEqual(0, fixture.Warnings.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Transaction_ExplicitDisableOrClear_DoesNotResurrectPriorShortcut(bool clear)
        {
            var previous = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);
            using var fixture = new TransactionFixture(previous);
            var capture = fixture.Suspend();

            var result = await (clear
                ? fixture.Coordinator.ClearQuickSwitchHotkeyAsync()
                : fixture.Coordinator.SetQuickSwitchEnabledAsync(false)).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(QuickSwitchChangeResult.Saved, result);
            fixture.Resume(capture);

            fixture.AssertState(clear ? new HotkeyConfig() : previous, false, false);
            Assert.AreEqual(1, fixture.Store.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_InvalidEmptyReplacement_PreservesPreviousShortcut()
        {
            var previous = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);
            using var fixture = new TransactionFixture(previous);
            var capture = fixture.Suspend();

            Assert.AreEqual(
                QuickSwitchChangeResult.Unavailable,
                await fixture.Coordinator.SetQuickSwitchHotkeyAsync(new HotkeyConfig()).WaitAsync(TimeSpan.FromSeconds(5)));
            fixture.Resume(capture);

            fixture.AssertState(previous, true, true);
            Assert.AreEqual(0, fixture.Store.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_ReplacementAndPreviousUnavailable_DisablesInSingleWrite()
        {
            var previous = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);
            var requested = new HotkeyConfig(Key.O, ModifierKeys.Control | ModifierKeys.Shift);
            using var fixture = new TransactionFixture(previous);
            var capture = fixture.Suspend();
            fixture.Dispatcher.Invoke(() => fixture.Registrar.FailuresRemaining = 2);

            Assert.AreEqual(
                QuickSwitchChangeResult.Unavailable,
                await fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested).WaitAsync(TimeSpan.FromSeconds(5)));
            fixture.Resume(capture);

            fixture.AssertState(requested, false, false);
            Assert.AreEqual(1, fixture.Store.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Transaction_NestedCapture_ResumesOnlyOnFinalRelease()
        {
            var previous = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);
            var requested = new HotkeyConfig(Key.O, ModifierKeys.Control | ModifierKeys.Shift);
            using var fixture = new TransactionFixture(previous);
            var outer = fixture.Suspend();
            var nested = fixture.Suspend();
            fixture.Dispatcher.Invoke(() => fixture.Registrar.FailNext = true);

            Assert.AreEqual(
                QuickSwitchChangeResult.Unavailable,
                await fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested).WaitAsync(TimeSpan.FromSeconds(5)));
            fixture.Resume(nested);
            fixture.AssertState(previous, true, false);
            fixture.Resume(outer);

            fixture.AssertState(previous, true, true);
            Assert.AreEqual(0, fixture.Store.SaveAttempts);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SuspensionGate_OffOwnerEnter_RejectsBeforeNativeEffects()
        {
            Exception failure = null;
            int suspends = 0;
            var ready = new ManualResetEventSlim();
            HotkeySuspensionGate gate = null;
            var owner = new Thread(() =>
            {
                gate = new HotkeySuspensionGate(Dispatcher.CurrentDispatcher);
                ready.Set();
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(ready.Wait(5000));
            owner.Join();
            try { gate.Enter(() => suspends++, () => { }); }
            catch (Exception ex) { failure = ex; }
            Assert.IsInstanceOfType<InvalidOperationException>(failure);
            Assert.AreEqual(0, suspends);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SuspensionGate_ForeignTokenDispose_RejectsAndPreservesOwnerResume()
        {
            Exception failure = null;
            int resumed = 0;
            var owner = new Thread(() =>
            {
                var gate = new HotkeySuspensionGate(Dispatcher.CurrentDispatcher);
                var token = gate.Enter(() => { }, () => resumed++);
                var foreign = new Thread(() =>
                {
                    try { token.Dispose(); }
                    catch (Exception ex) { failure = ex; }
                });
                foreign.Start();
                foreign.Join();
                Assert.IsInstanceOfType<InvalidOperationException>(failure);
                Assert.IsTrue(gate.IsSuspended);
                token.Dispose();
                token.Dispose();
                Assert.IsFalse(gate.IsSuspended);
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(owner.Join(5000));
            Assert.AreEqual(1, resumed);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SuspensionGate_OffOwnerShutdown_RejectsWithoutChangingSuspension()
        {
            Exception failure = null;
            var owner = new Thread(() =>
            {
                var gate = new HotkeySuspensionGate(Dispatcher.CurrentDispatcher);
                var token = gate.Enter(() => { }, () => { });
                var foreign = new Thread(() =>
                {
                    try { gate.Shutdown(); }
                    catch (Exception ex) { failure = ex; }
                });
                foreign.Start();
                foreign.Join();
                Assert.IsInstanceOfType<InvalidOperationException>(failure);
                Assert.IsTrue(gate.IsSuspended);
                token.Dispose();
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(owner.Join(5000));
        }

        private static void RunOnFreshOwner(Action action)
        {
            Exception failure = null;
            var owner = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(owner.Join(5000));
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private sealed class InMemoryProfileStore : IProfileStore
        {
            public string AppDataFolder => @"C:\Config";

            public string[] EnumerateProfileFiles() => [];

            public Task<string> ReadProfileTextAsync(string path) => Task.FromResult(string.Empty);

            public Task<bool> WriteProfileTextAsync(string profileId, string json) => Task.FromResult(true);

            public Task<bool> DeleteProfileAsync(string profileId) => Task.FromResult(true);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Coordinator_QueuedProfileCallbackAfterOptOut_IgnoresLockKey()
        {
            RunOnFreshOwner(() =>
            {
                var registrar = new FakeRegistrar();
                var settings = CreateLoadedSettings(new HotkeyConfig(), enabled: false);
                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(true).GetAwaiter().GetResult());
                var profiles = new ProfileService(
                    new InMemoryProfileStore(),
                    new ProfileMigrationService(settings),
                    new ProfileDraftFactory(),
                    new ProfileCaptureService(),
                    settings,
                    () => [],
                    () => []);
                var ordinary = new Profile("Ordinary") { HotkeyConfig = new HotkeyConfig(Key.F1, ModifierKeys.Control) };
                var locked = new Profile("Locked") { HotkeyConfig = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control) };
                profiles.AddProfile(ordinary);
                profiles.AddProfile(locked);
                int applyAttempts = 0;
                var apply = new ProfileApplyService(
                    new ProfileApplyQueue(),
                    new DisplayApplyAdapter(),
                    new WallpaperService(),
                    new AudioDeviceService(),
                    new MouseSettingsService(),
                    new VrrService(),
                    (ScriptRunner)RuntimeHelpers.GetUninitializedObject(typeof(ScriptRunner)),
                    settings,
                    profiles.GetProfile,
                    profiles.GetAllProfiles,
                    _ => Task.FromResult(true),
                    _ => { },
                    () =>
                    {
                        applyAttempts++;
                        throw new InvalidOperationException("Stop before any hardware access");
                    });
                using var coordinator = new HotkeyCoordinator(
                    registrar,
                    profiles,
                    apply,
                    settings,
                    () => { },
                    null,
                    ownerDispatcher: Dispatcher.CurrentDispatcher);
                coordinator.Start();
                int lockId = registrar.ProfileIds[locked.Id];
                int ordinaryId = registrar.ProfileIds[ordinary.Id];

                Assert.IsTrue(Task.Run(() => settings.SetAllowLockKeysAsHotkeysAsync(false)).GetAwaiter().GetResult());
                Assert.IsTrue(registrar.TryInvoke(lockId));
                Assert.AreEqual(0, applyAttempts);
                Assert.IsTrue(registrar.TryInvoke(ordinaryId));
                Assert.AreEqual(1, applyAttempts);

                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.IsFalse(registrar.ProfileIds.ContainsKey(locked.Id));
                Assert.AreEqual(ordinaryId, registrar.ProfileIds[ordinary.Id]);
                Assert.IsTrue(profiles.GetProfile(locked.Id).HotkeyConfig.IsEnabled);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(Key.CapsLock, ModifierKeys.Control, false)]
        [DataRow(Key.NumLock, ModifierKeys.Control, true)]
        [DataRow(Key.CapsLock, ModifierKeys.Alt, true)]
        public void Coordinator_ProfileChangeBeforeOwnerReconciliation_IgnoresOldCallback(Key key, ModifierKeys modifiers, bool enabled)
        {
            RunOnFreshOwner(() =>
            {
                var registrar = new FakeRegistrar();
                var settings = CreateLoadedSettings(new HotkeyConfig(), enabled: false);
                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(true).GetAwaiter().GetResult());
                var profiles = new ProfileService(
                    new InMemoryProfileStore(),
                    new ProfileMigrationService(settings),
                    new ProfileDraftFactory(),
                    new ProfileCaptureService(),
                    settings,
                    () => [],
                    () => []);
                var profile = new Profile("Profile") { HotkeyConfig = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control) };
                Assert.IsTrue(profiles.AddProfileAsync(profile, _ => Task.FromResult(true)).GetAwaiter().GetResult());
                int applyAttempts = 0;
                var apply = new ProfileApplyService(
                    new ProfileApplyQueue(),
                    new DisplayApplyAdapter(),
                    new WallpaperService(),
                    new AudioDeviceService(),
                    new MouseSettingsService(),
                    new VrrService(),
                    (ScriptRunner)RuntimeHelpers.GetUninitializedObject(typeof(ScriptRunner)),
                    settings,
                    profiles.GetProfile,
                    profiles.GetAllProfiles,
                    _ => Task.FromResult(true),
                    _ => { },
                    () =>
                    {
                        applyAttempts++;
                        throw new InvalidOperationException("Stop before hardware access");
                    });
                using var coordinator = new HotkeyCoordinator(
                    registrar,
                    profiles,
                    apply,
                    settings,
                    () => { },
                    null,
                    ownerDispatcher: Dispatcher.CurrentDispatcher);
                coordinator.Start();
                int oldId = registrar.ProfileIds[profile.Id];
                Assert.IsTrue(registrar.TryInvoke(oldId));
                Assert.AreEqual(1, applyAttempts);
                var changed = ProfileDraftFactory.CreateWorkingCopy(profile);
                changed.HotkeyConfig = new HotkeyConfig(key, modifiers, enabled);

                Assert.IsTrue(Task.Run(() => profiles.UpdateProfileAsync(changed, _ => Task.FromResult(true))).GetAwaiter().GetResult());
                Assert.IsTrue(registrar.TryInvoke(oldId));
                Assert.AreEqual(1, applyAttempts);

                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.AreEqual(enabled, registrar.ProfileIds.ContainsKey(profile.Id));
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Coordinator_PolicyToggle_PreservesOrdinaryRegistrations()
        {
            RunOnFreshOwner(() =>
            {
                var registrar = new FakeRegistrar { BlockReleasedRegularChords = true };
                var settings = CreateLoadedSettings(new HotkeyConfig(Key.F1, ModifierKeys.Control), enabled: true);
                var profiles = new ProfileService(
                    new InMemoryProfileStore(),
                    new ProfileMigrationService(settings),
                    new ProfileDraftFactory(),
                    new ProfileCaptureService(),
                    settings,
                    () => [],
                    () => []);
                var ordinary = new Profile("Profile A") { HotkeyConfig = new HotkeyConfig(Key.P, ModifierKeys.Control) };
                var locked = new Profile("Profile B") { HotkeyConfig = new HotkeyConfig(Key.NumLock, ModifierKeys.Alt) };
                var disabled = new Profile("Profile C") { HotkeyConfig = new HotkeyConfig(Key.Scroll, ModifierKeys.None, false) };
                foreach (var profile in new[] { ordinary, locked, disabled })
                {
                    Assert.IsTrue(profiles.AddProfileAsync(profile, _ => Task.FromResult(true)).GetAwaiter().GetResult());
                }

                var apply = (ProfileApplyService)RuntimeHelpers.GetUninitializedObject(typeof(ProfileApplyService));
                using var coordinator = new HotkeyCoordinator(
                    registrar,
                    profiles,
                    apply,
                    settings,
                    () => { },
                    null,
                    ownerDispatcher: Dispatcher.CurrentDispatcher);
                coordinator.Start();
                int ordinaryId = registrar.ProfileIds[ordinary.Id];
                int quickSwitchId = registrar.NextId - 1;
                foreach (bool allowed in new[] { false, true, false, true })
                {
                    Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(allowed).GetAwaiter().GetResult());
                    Assert.AreEqual(ordinaryId, registrar.ProfileIds[ordinary.Id]);
                    Assert.AreEqual((0x50u, 2u), registrar.Chords[ordinaryId]);
                    Assert.AreEqual((0x70u, 2u), registrar.Chords[quickSwitchId]);
                    Assert.AreEqual(allowed, registrar.ProfileIds.ContainsKey(locked.Id));
                    if (allowed)
                    {
                        Assert.AreEqual((0x90u, 1u), registrar.Chords[registrar.ProfileIds[locked.Id]]);
                    }
                    Assert.IsFalse(registrar.ProfileIds.ContainsKey(disabled.Id));
                    Assert.AreEqual(allowed ? 3 : 2, registrar.Chords.Count);
                    Assert.IsTrue(profiles.GetProfile(locked.Id).HotkeyConfig.IsEnabled);
                    Assert.AreEqual(Key.NumLock, profiles.GetProfile(locked.Id).HotkeyConfig.Key);
                    Assert.IsFalse(profiles.GetProfile(disabled.Id).HotkeyConfig.IsEnabled);
                    Assert.IsTrue(settings.IsQuickSwitchEnabled());
                    Assert.AreEqual(Key.F1, settings.GetQuickSwitchHotkey().Key);
                }
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, false)]
        [DataRow(true, true)]
        [DataRow(true, false)]
        public void Coordinator_PolicyResumeConflict_PreservesQuickSwitchIntent(bool offOwner, bool drainBeforeResume)
        {
            RunOnFreshOwner(() =>
            {
                var registrar = new FakeRegistrar();
                var settings = CreateLoadedSettings(new HotkeyConfig(Key.CapsLock, ModifierKeys.Control), enabled: true);
                var profiles = new ProfileService(
                    new InMemoryProfileStore(),
                    new ProfileMigrationService(settings),
                    new ProfileDraftFactory(),
                    new ProfileCaptureService(),
                    settings,
                    () => [],
                    () => []);
                var apply = (ProfileApplyService)RuntimeHelpers.GetUninitializedObject(typeof(ProfileApplyService));
                var warnings = new List<string>();
                using var coordinator = new HotkeyCoordinator(
                    registrar,
                    profiles,
                    apply,
                    settings,
                    () => { },
                    warnings.Add,
                    ownerDispatcher: Dispatcher.CurrentDispatcher);
                coordinator.Start();
                Assert.AreEqual(0, registrar.Chords.Count);
                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(true).GetAwaiter().GetResult());
                Assert.AreEqual((0x14u, 2u), registrar.Chords[registrar.NextId - 1]);

                using (coordinator.SuspendForHotkeyCapture())
                {
                    void TogglePolicy()
                    {
                        Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(false).GetAwaiter().GetResult());
                        Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(true).GetAwaiter().GetResult());
                    }

                    if (offOwner)
                    {
                        Task.Run(TogglePolicy).GetAwaiter().GetResult();
                        if (drainBeforeResume)
                            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    }
                    else
                    {
                        TogglePolicy();
                    }

                    registrar.BlockedChords.Add((0x14u, 2u));
                    Assert.AreEqual(0, registrar.Chords.Count);
                }

                Assert.AreEqual(0, registrar.Chords.Count);
                Assert.IsTrue(settings.IsQuickSwitchEnabled());
                Assert.AreEqual(new HotkeyConfig(Key.CapsLock, ModifierKeys.Control), settings.GetQuickSwitchHotkey());
                Assert.IsTrue(warnings.Exists(w => w.Contains("unavailable", StringComparison.Ordinal)));
                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(false).GetAwaiter().GetResult());
                registrar.BlockedChords.Clear();
                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(true).GetAwaiter().GetResult());
                Assert.AreEqual((0x14u, 2u), registrar.Chords[registrar.NextId - 1]);
                Assert.IsTrue(settings.IsQuickSwitchEnabled());
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void Coordinator_PolicyResumeConflict_DoesNotLeavePreviousChordActive(bool capture)
        {
            RunOnFreshOwner(() =>
            {
                var registrar = new FakeRegistrar();
                var settings = CreateLoadedSettings(new HotkeyConfig(Key.F1, ModifierKeys.Control), enabled: true);
                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(true).GetAwaiter().GetResult());
                var profiles = new ProfileService(
                    new InMemoryProfileStore(),
                    new ProfileMigrationService(settings),
                    new ProfileDraftFactory(),
                    new ProfileCaptureService(),
                    settings,
                    () => [],
                    () => []);
                var apply = (ProfileApplyService)RuntimeHelpers.GetUninitializedObject(typeof(ProfileApplyService));
                var warnings = new List<string>();
                using var coordinator = new HotkeyCoordinator(
                    registrar,
                    profiles,
                    apply,
                    settings,
                    () => { },
                    warnings.Add,
                    ownerDispatcher: Dispatcher.CurrentDispatcher);
                coordinator.Start();
                Assert.AreEqual((0x70u, 2u), registrar.Chords[registrar.NextId - 1]);
                var requested = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
                registrar.BlockedChords.Add((0x14u, 2u));

                using (capture ? coordinator.SuspendForHotkeyCapture() : null)
                {
                    Task.Run(async () =>
                    {
                        Assert.IsTrue(await settings.SetQuickSwitchHotkeyAsync(requested));
                        Assert.IsTrue(await settings.SetAllowLockKeysAsHotkeysAsync(false));
                        Assert.IsTrue(await settings.SetAllowLockKeysAsHotkeysAsync(true));
                    }).GetAwaiter().GetResult();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                }

                Assert.IsTrue(settings.IsQuickSwitchEnabled());
                Assert.AreEqual(requested, settings.GetQuickSwitchHotkey());
                Assert.AreEqual(0, registrar.Chords.Count);
                Assert.IsTrue(warnings.Exists(w => w.Contains("unavailable", StringComparison.Ordinal)));
                registrar.BlockedChords.Clear();
                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(false).GetAwaiter().GetResult());
                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(true).GetAwaiter().GetResult());
                Assert.AreEqual(1, registrar.Chords.Count);
                Assert.AreEqual((0x14u, 2u), registrar.Chords[registrar.NextId - 1]);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, false, null)]
        [DataRow(true, false, null)]
        [DataRow(false, true, null)]
        [DataRow(false, false, Key.None)]
        [DataRow(false, false, Key.F2)]
        public async Task Coordinator_ChangesDuringFailedPersistence_ReconcileLatestIntent(
            bool reenableDuringRollback,
            bool captureDuringRollback,
            Key? newerKey)
        {
            var original = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            var requested = new HotkeyConfig(Key.F1, ModifierKeys.Control);
            using var fixture = new TransactionFixture(original);
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Store.BeforeSaveAsync = async proposed =>
            {
                if (proposed.QuickSwitchHotkey.Equals(requested))
                {
                    entered.TrySetResult(true);
                    await release.Task;
                }
            };
            fixture.Store.ShouldSave = proposed => !proposed.QuickSwitchHotkey.Equals(requested);
            try
            {
                var capture = fixture.Suspend();
                var first = fixture.Coordinator.SetQuickSwitchHotkeyAsync(requested);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                fixture.Resume(capture);

                if (newerKey.HasValue)
                {
                    var newer = newerKey == Key.None
                        ? fixture.Coordinator.ClearQuickSwitchHotkeyAsync()
                        : fixture.Coordinator.SetQuickSwitchHotkeyAsync(new HotkeyConfig(newerKey.Value, ModifierKeys.Control));
                    fixture.Drain();
                    release.SetResult(true);
                    Assert.AreEqual(QuickSwitchChangeResult.SaveFailed, await first.WaitAsync(TimeSpan.FromSeconds(5)));
                    Assert.AreEqual(QuickSwitchChangeResult.Saved, await newer.WaitAsync(TimeSpan.FromSeconds(5)));
                    fixture.AssertState(
                        newerKey == Key.None ? new HotkeyConfig() : new HotkeyConfig(newerKey.Value, ModifierKeys.Control),
                        newerKey != Key.None,
                        newerKey != Key.None);
                    Assert.AreEqual(2, fixture.Store.SaveAttempts);
                    return;
                }

                if (captureDuringRollback)
                {
                    var nested = fixture.Suspend();
                    fixture.AssertState(original, true, false);
                    fixture.Resume(nested);
                    release.SetResult(true);
                    Assert.AreEqual(QuickSwitchChangeResult.SaveFailed, await first.WaitAsync(TimeSpan.FromSeconds(5)));
                    fixture.AssertState(original, true, true);
                    Assert.AreEqual(1, fixture.Store.SaveAttempts);
                    return;
                }

                int? activeWhenDisabled = null;
                fixture.Settings.SettingsChanged += (_, proposed) =>
                {
                    if (!proposed.AllowLockKeysAsHotkeys && activeWhenDisabled == null)
                        activeWhenDisabled = fixture.Registrar.Chords.Count;
                };
                var disable = fixture.Dispatcher.Invoke(() => fixture.Settings.SetAllowLockKeysAsHotkeysAsync(false));
                var reenable = reenableDuringRollback ? fixture.Dispatcher.Invoke(() => fixture.Settings.SetAllowLockKeysAsHotkeysAsync(true)) : null;
                release.SetResult(true);
                Assert.AreEqual(QuickSwitchChangeResult.SaveFailed, await first.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.IsTrue(await disable.WaitAsync(TimeSpan.FromSeconds(5)));
                if (reenable != null)
                {
                    Assert.IsTrue(await reenable.WaitAsync(TimeSpan.FromSeconds(5)));
                }

                fixture.AssertState(original, true, reenableDuringRollback);
                Assert.AreEqual(0, activeWhenDisabled);
                Assert.AreEqual(reenableDuringRollback, fixture.Settings.AreLockKeysAsHotkeysAllowed());
                Assert.IsTrue(await fixture.Settings.SetAllowLockKeysAsHotkeysAsync(true));
                fixture.AssertState(original, true, true);
            }
            finally
            {
                release.TrySetResult(true);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Coordinator_ToggleAllowLockKeysAsHotkeys_ReconcilesQuickSwitchHotkey()
        {
            var registrar = new FakeRegistrar();
            var settings = CreateLoadedSettings(new HotkeyConfig(Key.CapsLock, ModifierKeys.None), enabled: true);
            var profiles = new ProfileService(
                new InMemoryProfileStore(),
                new ProfileMigrationService(settings),
                new ProfileDraftFactory(),
                new ProfileCaptureService(),
                settings,
                () => [],
                () => []);
            var apply = (ProfileApplyService)RuntimeHelpers.GetUninitializedObject(typeof(ProfileApplyService));

            var ready = new ManualResetEventSlim();
            Dispatcher dispatcher = null;
            HotkeyCoordinator coordinator = null;
            var owner = new Thread(() =>
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                coordinator = new HotkeyCoordinator(registrar, profiles, apply, settings, () => { }, null, ownerDispatcher: dispatcher);
                coordinator.Start();
                ready.Set();
                Dispatcher.Run();
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(ready.Wait(5000));

            try
            {
                Assert.AreEqual(0, registrar.RegisterAttempts.Count);

                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(true).GetAwaiter().GetResult());
                dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                CollectionAssert.AreEqual(new[] { 0x14u }, registrar.RegisterAttempts.ToArray());
                Assert.AreEqual(0, registrar.Unregistered.Count);

                Assert.IsTrue(settings.SetAllowLockKeysAsHotkeysAsync(false).GetAwaiter().GetResult());
                dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                CollectionAssert.AreEqual(new[] { 100 }, registrar.Unregistered.ToArray());
            }
            finally
            {
                coordinator?.Dispose();
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
                Assert.IsTrue(owner.Join(5000));
            }
        }
    }
}
