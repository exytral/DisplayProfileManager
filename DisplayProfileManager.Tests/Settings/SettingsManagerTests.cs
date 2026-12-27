using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Models;
using DisplayProfileManager.Settings.Persistence;

namespace DisplayProfileManager.Tests.Settings
{
    [TestClass]
    public class SettingsManagerTests
    {
        private sealed class FakeSettingsStore : ISettingsStore
        {
            public string SettingsFilePath => @"C:\Config\Settings.json";
            public string AppDataFolder => @"C:\Config";
            public AppSettings LoadedSettings { get; set; } = new AppSettings();
            public bool SaveResult { get; set; } = true;
            public List<string> SavedCurrentProfileIds { get; } = [];
            public TaskCompletionSource<bool> FirstSaveEntered { get; set; }
            public TaskCompletionSource<bool> ReleaseFirstSave { get; set; }

            public bool FailLoad { get; set; }

            public Task<AppSettings> LoadAsync() => FailLoad ? Task.FromException<AppSettings>(new IOException("Synthetic load failure")) : Task.FromResult(LoadedSettings);

            public async Task<bool> SaveAsync(AppSettings settings)
            {
                SavedCurrentProfileIds.Add(settings.CurrentProfileId);
                if (SavedCurrentProfileIds.Count == 1 && FirstSaveEntered != null && ReleaseFirstSave != null)
                {
                    FirstSaveEntered.TrySetResult(true);
                    await ReleaseFirstSave.Task;
                }
                return SaveResult;
            }
        }

        private static SettingsService CreateLoadedService(FakeSettingsStore store)
        {
            var service = new SettingsService(store);
            Assert.IsTrue(service.LoadSettingsAsync().GetAwaiter().GetResult());
            return service;
        }

        private static AppSettings DeserializeSettingsTolerant(string json) => SettingsStore.DeserializeSettingsTolerant(json);

        [TestMethod]
        [TestCategory("Unit")]
        public void AppSettings_CheckForUpdates_DefaultsEnabled() => Assert.IsTrue(new AppSettings().CheckForUpdates);

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeSettingsTolerant_MissingCheckForUpdates_DefaultsEnabled() => Assert.IsTrue(DeserializeSettingsTolerant(@"{ ""theme"": ""Dark"" }").CheckForUpdates);

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeSettingsTolerant_ExplicitCheckForUpdatesTrue_RemainsEnabled() => Assert.IsTrue(DeserializeSettingsTolerant(@"{ ""checkForUpdates"": true }").CheckForUpdates);

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeSettingsTolerant_ExplicitCheckForUpdatesFalse_RemainsDisabled() => Assert.IsFalse(DeserializeSettingsTolerant(@"{ ""checkForUpdates"": false }").CheckForUpdates);

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeSettingsTolerant_MalformedBooleanMember_FallsBackToDefaultAndPreservesSiblingMember()
        {
            var settings = DeserializeSettingsTolerant(@"{ ""theme"": ""Dark"", ""checkForUpdates"": ""not-a-bool"" }");
            Assert.IsNotNull(settings);
            Assert.AreEqual("Dark", settings.Theme);
            Assert.IsTrue(settings.CheckForUpdates);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeSettingsTolerant_DifferentMalformedMember_StillLoadsRemainingSettings()
        {
            var settings = DeserializeSettingsTolerant(@"{ ""startWithWindows"": ""not-a-bool"", ""language"": ""fr-FR"" }");
            Assert.IsNotNull(settings);
            Assert.AreEqual("fr-FR", settings.Language);
            Assert.IsFalse(settings.StartWithWindows);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeSettingsTolerant_RemovedAbortOnApplyFailure_IsIgnored()
        {
            var settings = DeserializeSettingsTolerant(@"{ ""abortOnApplyFailure"": false, ""rollbackAfterApplyFailure"": false }");

            Assert.IsFalse(settings.RollbackAfterApplyFailure);
            Assert.IsFalse(JsonConvert.SerializeObject(settings).Contains("abortOnApplyFailure"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeSettingsTolerant_MalformedMember_StillReturnsNonNullAppSettings() => Assert.IsNotNull(DeserializeSettingsTolerant(@"{ ""autoStartMode"": [ 1, 2, 3 ] }"));

        [TestMethod]
        [TestCategory("Unit")]
        public void FindLegacySettingsPath_ModernCasingOnly_DoesNotSelectModernFile() => Assert.IsNull(SettingsStore.FindLegacySettingsPath([@"C:\Config\Settings.json"]));

        [TestMethod]
        [TestCategory("Unit")]
        public void FindLegacySettingsPath_ExactLegacyCasing_SelectsLegacyFile()
        {
            const string legacyPath = @"C:\Config\settings.json";
            Assert.AreEqual(legacyPath, SettingsStore.FindLegacySettingsPath([@"C:\Config\Settings.json", legacyPath]));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SaveSettingsAsync_WhenSettingsNotLoaded_RefusesToSave()
        {
            var service = new SettingsService(new FakeSettingsStore());
            Assert.IsFalse(service.SaveSettingsAsync().GetAwaiter().GetResult());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task SetDefaultProfileIdAsync_SaveFails_RestoresPreviousInMemoryValue()
        {
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings { DefaultProfileId = "previous-profile" },
                SaveResult = false
            };
            var service = CreateLoadedService(store);

            bool result = await service.SetDefaultProfileIdAsync("new-profile");

            Assert.IsFalse(result);
            Assert.AreEqual("previous-profile", service.Settings.DefaultProfileId);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task SetDefaultProfileIdAsync_SaveSucceeds_KeepsNewInMemoryValue()
        {
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings { DefaultProfileId = "previous-profile" }
            };
            var service = CreateLoadedService(store);

            bool result = await service.SetDefaultProfileIdAsync("new-profile");

            Assert.IsTrue(result);
            Assert.AreEqual("new-profile", service.Settings.DefaultProfileId);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task SetCurrentProfileIdAsync_SaveFails_RestoresPreviousInMemoryValue()
        {
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings { CurrentProfileId = "previous-profile" },
                SaveResult = false
            };
            var service = CreateLoadedService(store);

            bool result = await service.SetCurrentProfileIdAsync("new-profile");

            Assert.IsFalse(result);
            Assert.AreEqual("previous-profile", service.Settings.CurrentProfileId);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task SetCurrentProfileIdAsync_SaveSucceeds_KeepsNewInMemoryValue()
        {
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings { CurrentProfileId = "previous-profile" }
            };
            var service = CreateLoadedService(store);

            bool result = await service.SetCurrentProfileIdAsync("new-profile");

            Assert.IsTrue(result);
            Assert.AreEqual("new-profile", service.Settings.CurrentProfileId);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task PersistMutation_SaveFails_DoesNotPublishUncommittedState()
        {
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings { Theme = "System" },
                SaveResult = false
            };
            var service = CreateLoadedService(store);
            int events = 0;
            service.SettingsChanged += (_, __) => events++;

            bool result = await service.SetThemeAsync("Dark");

            Assert.IsFalse(result);
            Assert.AreEqual("System", service.Settings.Theme);
            Assert.AreEqual(0, events);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task PersistMutation_ThrowingSubscriber_PersistsAndReportsSuccess()
        {
            string folder = Path.Combine(Path.GetTempPath(), "DPM-Settings-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new SettingsStore(folder);
                var service = new SettingsService(store);
                Assert.IsTrue(await service.LoadSettingsAsync());
                bool laterSubscriberCalled = false;
                service.SettingsChanged += (_, __) => throw new InvalidOperationException("Synthetic subscriber failure");
                service.SettingsChanged += (_, __) => laterSubscriberCalled = true;

                bool result = await Task.Run(() => service.SetCurrentProfileIdAsync("persisted-profile"));
                AppSettings persisted = await new SettingsStore(folder).LoadAsync();

                Assert.IsTrue(result);
                Assert.AreEqual("persisted-profile", service.Settings.CurrentProfileId);
                Assert.AreEqual(service.Settings.CurrentProfileId, persisted.CurrentProfileId);
                Assert.IsTrue(laterSubscriberCalled);
            }
            finally
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task SettingsWrite_QueuedBehindFailedReload_RefusesToSave(bool saveSnapshot)
        {
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var store = new FakeSettingsStore
            {
                FirstSaveEntered = entered,
                ReleaseFirstSave = release
            };
            var service = CreateLoadedService(store);

            var first = service.SetCurrentProfileIdAsync("first");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            store.FailLoad = true;
            var reload = service.LoadSettingsAsync();
            var queued = saveSnapshot ? service.SaveSettingsAsync() : service.SetCurrentProfileIdAsync("second");
            release.TrySetResult(true);

            Assert.IsTrue(await first.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.IsFalse(await reload.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.IsFalse(await queued.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.IsFalse(service.SettingsLoaded);
            CollectionAssert.AreEqual(new[] { "first" }, store.SavedCurrentProfileIds.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task PersistMutation_ConcurrentCalls_AreSerializedInOrder()
        {
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings { CurrentProfileId = "initial" },
                FirstSaveEntered = entered,
                ReleaseFirstSave = release
            };
            var service = CreateLoadedService(store);

            var first = service.SetCurrentProfileIdAsync("first");
            await entered.Task;
            var second = service.SetCurrentProfileIdAsync("second");
            release.TrySetResult(true);
            await Task.WhenAll(first, second);

            CollectionAssert.AreEqual(new[] { "first", "second" }, store.SavedCurrentProfileIds.ToArray());
            Assert.AreEqual("second", service.Settings.CurrentProfileId);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void AppSettings_QuickSwitchDefaults_AreSafe()
        {
            var settings = new AppSettings();

            Assert.IsFalse(settings.QuickSwitchEnabled);
            Assert.IsFalse(settings.QuickSwitchUseAcrylic);
            Assert.AreEqual(Key.P, settings.QuickSwitchHotkey.Key);
            Assert.AreEqual(ModifierKeys.Control | ModifierKeys.Alt, settings.QuickSwitchHotkey.ModifierKeys);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ClearQuickSwitchHotkey_DisablesAndClearsInOnePersistedState()
        {
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings
                {
                    QuickSwitchEnabled = true,
                    QuickSwitchHotkey = new HotkeyConfig(Key.O, ModifierKeys.Control | ModifierKeys.Alt)
                }
            };
            var service = CreateLoadedService(store);

            Assert.IsTrue(await service.ClearQuickSwitchHotkeyAsync());

            Assert.IsFalse(service.Settings.QuickSwitchEnabled);
            Assert.AreEqual(Key.None, service.Settings.QuickSwitchHotkey.Key);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task QuickSwitchHotkey_AfterClear_CanBeAssignedWhileRemainingDisabled()
        {
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings
                {
                    QuickSwitchEnabled = true,
                    QuickSwitchHotkey = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt)
                }
            };
            var service = CreateLoadedService(store);
            var replacement = new HotkeyConfig(Key.O, ModifierKeys.Control | ModifierKeys.Shift);

            Assert.IsTrue(await service.ClearQuickSwitchHotkeyAsync());
            Assert.IsTrue(await service.SetQuickSwitchHotkeyAsync(replacement));

            Assert.IsFalse(service.Settings.QuickSwitchEnabled);
            Assert.AreEqual(replacement, service.Settings.QuickSwitchHotkey);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task QuickSwitchHotkey_QueuedBehindDisablingLockKeys_RejectsNewChord()
        {
            var original = new HotkeyConfig(Key.F1, ModifierKeys.Control);
            var store = new FakeSettingsStore
            {
                LoadedSettings = new AppSettings
                {
                    AllowLockKeysAsHotkeys = true,
                    QuickSwitchEnabled = true,
                    QuickSwitchHotkey = original
                },
                FirstSaveEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously),
                ReleaseFirstSave = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously)
            };
            var service = CreateLoadedService(store);

            var disable = service.SetAllowLockKeysAsHotkeysAsync(false);
            await store.FirstSaveEntered.Task;
            Assert.IsTrue(service.AreLockKeysAsHotkeysAllowed());
            var capture = service.SetQuickSwitchHotkeyAsync(new HotkeyConfig(Key.CapsLock, ModifierKeys.Control));
            store.ReleaseFirstSave.SetResult(true);

            Assert.IsTrue(await disable);
            Assert.IsFalse(await capture);
            Assert.IsFalse(service.AreLockKeysAsHotkeysAllowed());
            Assert.IsTrue(service.IsQuickSwitchEnabled());
            Assert.AreEqual(original, service.GetQuickSwitchHotkey());
            Assert.AreEqual(1, store.SavedCurrentProfileIds.Count);

            var lockChord = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
            Assert.IsTrue(await service.SetAllowLockKeysAsHotkeysAsync(true));
            Assert.IsTrue(await service.SetQuickSwitchHotkeyAsync(lockChord));
            Assert.IsTrue(await service.SetAllowLockKeysAsHotkeysAsync(false));
            Assert.AreEqual(lockChord, service.GetQuickSwitchHotkey());
            Assert.IsTrue(service.IsQuickSwitchEnabled());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task QuickSwitchAcrylicCompatibility_UnrelatedMutation_PreservesSerializedTrue()
        {
            AppSettings loaded = DeserializeSettingsTolerant(@"{ ""theme"": ""System"", ""quickSwitchAcrylic"": true }");
            var store = new FakeSettingsStore { LoadedSettings = loaded };
            var service = CreateLoadedService(store);

            Assert.IsTrue(await service.SetThemeAsync("Dark"));

            string json = JsonConvert.SerializeObject(service.Settings);
            StringAssert.Contains(json, "\"quickSwitchAcrylic\":true");
            Assert.IsTrue(service.Settings.QuickSwitchUseAcrylic);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task LegacyDebugBlock_UnrelatedMutation_DropsBlockAndPreservesKnownSiblings()
        {
            AppSettings loaded = DeserializeSettingsTolerant(@"{ ""theme"": ""Dark"", ""quickSwitchAcrylic"": true, ""debugFlags"": { ""forceApplyFailure"": 2, ""centerIconGrid"": true } }");
            var store = new FakeSettingsStore { LoadedSettings = loaded };
            var service = CreateLoadedService(store);

            Assert.AreEqual("Dark", service.Settings.Theme);
            Assert.IsTrue(service.Settings.QuickSwitchUseAcrylic);
            Assert.IsTrue(await service.SetThemeAsync("Light"));

            string json = JsonConvert.SerializeObject(service.Settings);
            Assert.IsFalse(json.Contains("\"debugFlags\"", StringComparison.Ordinal));
            StringAssert.Contains(json, "\"quickSwitchAcrylic\":true");
            Assert.AreEqual("Light", service.Settings.Theme);
            Assert.IsTrue(service.Settings.QuickSwitchUseAcrylic);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchMonitorTargeting_DefaultsToActiveMouseSource()
        {
            var settings = new AppSettings();

            Assert.IsTrue(settings.QuickSwitchUseActiveMonitor);
            Assert.AreEqual(QuickSwitchActiveMonitorSource.MousePosition, settings.QuickSwitchActiveMonitorSource);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchMonitorTargeting_MissingKeys_PreservesDefaultsAndSibling()
        {
            var settings = DeserializeSettingsTolerant(@"{ ""theme"": ""Dark"" }");

            Assert.IsTrue(settings.QuickSwitchUseActiveMonitor);
            Assert.AreEqual(QuickSwitchActiveMonitorSource.MousePosition, settings.QuickSwitchActiveMonitorSource);
            Assert.AreEqual("Dark", settings.Theme);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchMonitorTargeting_InactiveWindowFocus_RoundTrips()
        {
            var settings = DeserializeSettingsTolerant(@"{ ""quickSwitchUseActiveMonitor"": false, ""quickSwitchActiveMonitorSource"": ""WindowFocus"" }");

            string json = JsonConvert.SerializeObject(settings);

            Assert.IsFalse(settings.QuickSwitchUseActiveMonitor);
            Assert.AreEqual(QuickSwitchActiveMonitorSource.WindowFocus, settings.QuickSwitchActiveMonitorSource);
            StringAssert.Contains(json, "\"quickSwitchActiveMonitorSource\":\"WindowFocus\"");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task QuickSwitchMonitorTargeting_ToggleActive_PreservesRetainedSource()
        {
            var service = CreateLoadedService(new FakeSettingsStore
            {
                LoadedSettings = new AppSettings
                {
                    QuickSwitchUseActiveMonitor = false,
                    QuickSwitchActiveMonitorSource = QuickSwitchActiveMonitorSource.WindowFocus
                }
            });

            Assert.IsTrue(await service.SetQuickSwitchUseActiveMonitorAsync(true));
            Assert.AreEqual(QuickSwitchActiveMonitorSource.WindowFocus, service.GetQuickSwitchActiveMonitorSource());

            Assert.IsTrue(await service.SetQuickSwitchUseActiveMonitorAsync(false));
            Assert.AreEqual(QuickSwitchActiveMonitorSource.WindowFocus, service.GetQuickSwitchActiveMonitorSource());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchMonitorTargeting_MalformedMembers_FallBackAndPreserveSibling()
        {
            var malformedBool = DeserializeSettingsTolerant(@"{ ""theme"": ""Dark"", ""quickSwitchUseActiveMonitor"": ""bad"" }");
            var malformedSource = DeserializeSettingsTolerant(@"{ ""theme"": ""Dark"", ""quickSwitchActiveMonitorSource"": { ""bad"": true } }");

            Assert.IsTrue(malformedBool.QuickSwitchUseActiveMonitor);
            Assert.AreEqual("Dark", malformedBool.Theme);
            Assert.AreEqual(QuickSwitchActiveMonitorSource.MousePosition, malformedSource.QuickSwitchActiveMonitorSource);
            Assert.AreEqual("Dark", malformedSource.Theme);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task QuickSwitchMonitorTargeting_UndefinedSource_NormalizesInModelAndService()
        {
            var settings = new AppSettings
            {
                QuickSwitchActiveMonitorSource = (QuickSwitchActiveMonitorSource)99
            };
            Assert.AreEqual(QuickSwitchActiveMonitorSource.MousePosition, settings.QuickSwitchActiveMonitorSource);

            var service = CreateLoadedService(new FakeSettingsStore());
            Assert.IsTrue(await service.SetQuickSwitchActiveMonitorSourceAsync((QuickSwitchActiveMonitorSource)99));
            Assert.AreEqual(QuickSwitchActiveMonitorSource.MousePosition, service.GetQuickSwitchActiveMonitorSource());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void AppSettings_StartMenuProfileShortcutDefault_IsOff() => Assert.IsFalse(new AppSettings().ManageStartMenuProfileShortcuts);

        [TestMethod]
        [TestCategory("Unit")]
        public async Task StartMenuProfileShortcutSetting_SaveSucceeds_PersistsState()
        {
            var service = CreateLoadedService(new FakeSettingsStore());

            Assert.IsTrue(await service.SetManageStartMenuProfileShortcutsAsync(true));

            Assert.IsTrue(service.Settings.ManageStartMenuProfileShortcuts);
            Assert.IsTrue(service.ShouldManageStartMenuProfileShortcuts());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void AppSettings_AllowLockKeysAsHotkeys_DefaultsDisabled() => Assert.IsFalse(new AppSettings().AllowLockKeysAsHotkeys);

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeSettingsTolerant_MissingAllowLockKeysAsHotkeys_DefaultsDisabled() => Assert.IsFalse(DeserializeSettingsTolerant(@"{ ""theme"": ""Dark"" }").AllowLockKeysAsHotkeys);

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeSettingsTolerant_ExplicitAllowLockKeysAsHotkeysTrue_RemainsEnabled() => Assert.IsTrue(DeserializeSettingsTolerant(@"{ ""allowLockKeysAsHotkeys"": true }").AllowLockKeysAsHotkeys);

        [TestMethod]
        [TestCategory("Unit")]
        public async Task AllowLockKeysAsHotkeysSetting_SaveSucceeds_RoundTripsPersistedValue()
        {
            string folder = Path.Combine(Path.GetTempPath(), "DPM-Settings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var store = new SettingsStore(folder);
                File.WriteAllText(store.SettingsFilePath, @"{ ""theme"": ""Dark"" }");
                var service = new SettingsService(store);
                Assert.IsTrue(await service.LoadSettingsAsync());
                Assert.IsFalse(service.AreLockKeysAsHotkeysAllowed());

                foreach (bool allow in new[] { true, false })
                {
                    Assert.IsTrue(await service.SetAllowLockKeysAsHotkeysAsync(allow));
                    Assert.AreEqual(allow, DeserializeSettingsTolerant(File.ReadAllText(store.SettingsFilePath)).AllowLockKeysAsHotkeys);
                    var reloaded = new SettingsService(new SettingsStore(folder));
                    Assert.IsTrue(await reloaded.LoadSettingsAsync());
                    Assert.AreEqual(allow, reloaded.AreLockKeysAsHotkeysAllowed());
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, true, true)]
        [DataRow(false, true, false)]
        [DataRow(true, false, false)]
        public async Task PersistMutationAsync_ReportsOutcomeToFinish(bool prepared, bool saves, bool expected)
        {
            var store = new FakeStore { SaveResult = saves };
            var service = new SettingsService(store);
            Assert.IsTrue(await service.LoadSettingsAsync());
            bool? finished = null;

            Assert.AreEqual(
                expected,
                await service.PersistMutationAsync(s => s.CloseToTray = !s.CloseToTray, prepare: _ => prepared, finish: ok => finished = ok));
            Assert.AreEqual(expected, finished);
            Assert.AreEqual(prepared ? 1 : 0, store.Saves);
            Assert.AreEqual(expected, service.Settings.CloseToTray != new AppSettings().CloseToTray);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task PersistMutationAsync_ChangeRefused_SkipsPrepareAndFinish()
        {
            var store = new FakeStore();
            var service = new SettingsService(store);
            Assert.IsTrue(await service.LoadSettingsAsync());
            int calls = 0;

            Assert.IsFalse(await service.PersistMutationAsync(_ => calls++, _ => false, _ => ++calls > 0, _ => calls++));
            Assert.AreEqual(0, calls);
            Assert.AreEqual(0, store.Saves);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task LoadSettingsAsync_NotifiesOnlyOnReload(bool reloadFails)
        {
            var store = new FakeStore();
            var service = new SettingsService(store);
            int changes = 0;
            service.SettingsChanged += (_, _) => changes++;

            Assert.IsTrue(await service.LoadSettingsAsync());
            Assert.AreEqual(0, changes);

            store.LoadFails = reloadFails;
            Assert.AreEqual(!reloadFails, await service.LoadSettingsAsync());
            Assert.AreEqual(1, changes);
        }

        private sealed class FakeStore : ISettingsStore
        {
            public string SettingsFilePath => "Settings.json";
            public string AppDataFolder => ".";
            internal bool SaveResult { get; init; } = true;
            internal bool LoadFails { get; set; }
            internal int Saves { get; private set; }

            public Task<AppSettings> LoadAsync() => LoadFails ? throw new IOException("Read failed") : Task.FromResult(new AppSettings());

            public Task<bool> SaveAsync(AppSettings settings)
            {
                Saves++;
                return Task.FromResult(SaveResult);
            }
        }
    }
}
