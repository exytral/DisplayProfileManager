using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Application;
using DisplayProfileManager.Audio;
using DisplayProfileManager.Audio.Models;
using DisplayProfileManager.Displays;
using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Pointer;
using DisplayProfileManager.Pointer.Models;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Profiles.Persistence;
using DisplayProfileManager.Scripts;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Models;
using DisplayProfileManager.Settings.Persistence;
using DisplayProfileManager.Vrr;
using DisplayProfileManager.Vrr.Models;
using DisplayProfileManager.Wallpapers;
using DisplayProfileManager.Wallpapers.Models;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class ProfileEditorServiceTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void ProfileConstructor_DoesNotOwnCurrentSchema()
        {
            var profile = new Profile("Persisted");

            Assert.AreEqual(0, profile.SchemaVersion);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CreateNewProfile_AssignsCurrentSchema()
        {
            var profile = ProfileDraftFactory.CreateNewProfile("New");

            Assert.AreEqual(ProfileSerializer.CurrentSchemaVersion, profile.SchemaVersion);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CreateWorkingDraft_NewProfile_IsCurrentSchemaAndPersistable()
        {
            using var harness = new EditorHarness();

            var draft = harness.Editor.CreateWorkingDraft(null);
            bool saved = await harness.Profiles.SaveProfileAsync(draft);

            Assert.AreEqual(ProfileSerializer.CurrentSchemaVersion, draft.SchemaVersion);
            Assert.IsTrue(saved);
            Assert.AreEqual(draft.Id, harness.ProfileStore.LastWrittenProfile.Id);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DefaultProfileFactoryPath_AssignsCurrentSchema()
        {
            var profile = ProfileDraftFactory.CreateDefaultProfile();

            Assert.AreEqual(ProfileSerializer.CurrentSchemaVersion, profile.SchemaVersion);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DuplicateProfile_AssignsCurrentSchema()
        {
            var source = new Profile
            {
                Name = "Source",
                SchemaVersion = 1
            };
            var duplicate = new ProfileDraftFactory().DuplicateProfile(source, [source]);

            Assert.AreEqual(ProfileSerializer.CurrentSchemaVersion, duplicate.SchemaVersion);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void AudioOperations_DelegateToAudioService()
        {
            using var harness = new EditorHarness();

            Assert.AreSame(harness.Audio.Devices, harness.Editor.GetAudioDevices(DeviceType.Capture));
            Assert.AreSame(harness.Audio.Devices.Devices[0], harness.Editor.GetDefaultAudioDevice(DeviceType.Playback));
            CollectionAssert.AreEqual(new[] { DeviceType.Capture }, harness.Audio.ListCalls);
            CollectionAssert.AreEqual(new[] { DeviceType.Playback }, harness.Audio.DefaultCalls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ModelVrrAvailability_UsesReadableModelWhenGlobalProbeIsUnavailable()
        {
            using var harness = new EditorHarness();
            harness.Vrr.ModelAllows["MAN:1001"] = VrrModelAllow.Allow;

            var globalCapability = harness.Editor.GetVrrCapability();

            Assert.IsFalse(globalCapability.HasNvidia);
            Assert.IsTrue(harness.Editor.IsVrrModelAvailable(globalCapability));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ModelVrrAvailability_NoGlobalOrModelEvidence_IsUnavailable()
        {
            using var harness = new EditorHarness();

            Assert.IsFalse(harness.Editor.IsVrrModelAvailable(harness.Editor.GetVrrCapability()));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FreeSyncAvailability_DisabledProfileDisplay_ProbesConnectedIdentityWithoutChangingIntent()
        {
            using var harness = new EditorHarness();
            var stored = new DisplaySetting
            {
                IsEnabled = false,
                ManufacturerName = "MAN",
                ProductCodeID = "1001",
                ReadableDeviceName = "Monitor",
                EdidSerialNumber = 42
            };

            var states = harness.Editor.GetFreeSyncStates([stored]);

            Assert.IsTrue(states.ContainsKey(stored));
            Assert.IsNull(states[stored]);
            Assert.IsFalse(stored.IsEnabled);
            Assert.IsNull(stored.IsFreeSyncEnabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CaptureWallpaper_DelegatesToWallpaperService()
        {
            using var harness = new EditorHarness();

            var snapshot = harness.Editor.CaptureWallpaper();

            Assert.AreSame(harness.Wallpaper.Snapshot, snapshot);
            Assert.AreEqual(1, harness.Wallpaper.CaptureCalls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ResolveLiveDisplay_DelegatesThroughDisplayEditorService()
        {
            using var harness = new EditorHarness();
            var stored = new DisplaySetting
            {
                TargetId = 11,
                ManufacturerName = "MAN",
                ProductCodeID = "1001"
            };
            var live = new List<DisplayConfigInfo>
            {
                new() {
                    TargetId = 22,
                    ManufacturerName = "DEV",
                    ProductCodeID = "1002",
                    DeviceName = @"\\.\DISPLAY2"
                },
                new() {
                    TargetId = 33,
                    ManufacturerName = "MAN",
                    ProductCodeID = "1001",
                    DeviceName = @"\\.\DISPLAY3"
                }
            };

            var resolved = harness.Editor.ResolveLiveDisplay(stored, live);

            Assert.IsNotNull(resolved);
            Assert.AreEqual(33u, resolved.TargetId);
            Assert.AreEqual(@"\\.\DISPLAY3", resolved.DeviceName);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task FindHotkeyConflict_IgnoresOwnProfileAndDisabledDrafts()
        {
            using var harness = new EditorHarness();
            var hotkey = new HotkeyConfig(Key.F5, ModifierKeys.Control, true);
            var owner = ProfileDraftFactory.CreateNewProfile("Profile 1");
            owner.HotkeyConfig = hotkey;
            Assert.IsTrue(await harness.Editor.SaveAsync(owner, isNew: true));
            var other = ProfileDraftFactory.CreateNewProfile("Profile 2");
            other.HotkeyConfig = hotkey.Clone();

            Assert.AreEqual(owner.Id, harness.Editor.FindHotkeyConflict(other)?.Id);
            Assert.IsNull(harness.Editor.FindHotkeyConflict(harness.Editor.CreateWorkingDraft(owner)));

            other.HotkeyConfig.IsEnabled = false;
            Assert.IsNull(harness.Editor.FindHotkeyConflict(other));
            Assert.AreEqual(owner.Id, harness.Editor.FindHotkeyConflict(other, hotkey)?.Id);
            Assert.IsNull(harness.Editor.FindHotkeyConflict(null));
            Assert.IsNull(harness.Editor.FindHotkeyConflict(null, hotkey));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task SaveAsync_EditedDraft_IsRefusedWhenDisplaysChangedMeanwhile(bool changed)
        {
            using var harness = new EditorHarness();
            var profile = ProfileDraftFactory.CreateNewProfile("Profile");
            profile.DisplaySettings.Add(new DisplaySetting { TargetId = 11, ManufacturerName = "MAN", ProductCodeID = "1001", Width = 1800, Height = 900 });
            Assert.IsTrue(await harness.Editor.SaveAsync(profile, isNew: true));

            var draft = harness.Editor.CreateWorkingDraft(harness.Profiles.GetProfile(profile.Id));
            draft.Name = "Edited";
            draft.DisplaySettings[0].Width = 1600;
            if (changed)
                harness.Profiles.GetProfile(profile.Id).DisplaySettings[0].Width = 1200;

            Assert.AreEqual(!changed, await harness.Editor.SaveAsync(draft, isNew: false));
            Assert.AreEqual(changed ? "Profile" : "Edited", harness.Profiles.GetProfile(profile.Id).Name);
        }

        private sealed class EditorHarness : IDisposable
        {
            private readonly string _tempFolder;

            public FakeProfileStore ProfileStore { get; }
            public ProfileService Profiles { get; }
            public FakeAudioDeviceService Audio { get; }
            public FakeWallpaperService Wallpaper { get; }
            public FakeVrrService Vrr { get; } = new();
            public ProfileEditorService Editor { get; }

            public EditorHarness()
            {
                _tempFolder = Path.Combine(Path.GetTempPath(), "DPM-ProfileEditorServiceTests", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(_tempFolder);

                var settings = new SettingsService(new FakeSettingsStore(_tempFolder));
                ProfileStore = new FakeProfileStore(_tempFolder);
                Profiles = new ProfileService(
                    ProfileStore,
                    new ProfileMigrationService(settings),
                    new ProfileDraftFactory(),
                    new ProfileCaptureService(),
                    settings,
                    () => [],
                    () => []);

                Audio = new FakeAudioDeviceService();
                Wallpaper = new FakeWallpaperService();
                Editor = new ProfileEditorService(
                    Profiles,
                    new DisplayEditorService(),
                    new ScriptLibrary(_tempFolder),
                    Audio,
                    new FakeMouseSettingsService(),
                    Vrr,
                    Wallpaper);
            }

            public void Dispose()
            {
                if (Directory.Exists(_tempFolder))
                    Directory.Delete(_tempFolder, true);
            }
        }

        private sealed class FakeProfileStore(string appDataFolder) : IProfileStore
        {
            public string AppDataFolder { get; } = appDataFolder;
            public Profile LastWrittenProfile { get; private set; }

            public string[] EnumerateProfileFiles() => [];
            public Task<string> ReadProfileTextAsync(string path) => Task.FromResult<string>(null);

            public Task<bool> WriteProfileTextAsync(string profileId, string json)
            {
                LastWrittenProfile = ProfileSerializer.DeserializeProfile(json);
                return Task.FromResult(true);
            }

            public Task<bool> DeleteProfileAsync(string profileId) => Task.FromResult(true);
        }

        private sealed class FakeSettingsStore(string appDataFolder) : ISettingsStore
        {
            public string SettingsFilePath { get; } = Path.Combine(appDataFolder, "Settings.json");
            public string AppDataFolder { get; } = appDataFolder;

            public Task<AppSettings> LoadAsync() => Task.FromResult(new AppSettings());
            public Task<bool> SaveAsync(AppSettings settings) => Task.FromResult(true);
        }

        private sealed class FakeMouseSettingsService : IMouseSettingsService
        {
            public MouseSetting CaptureCurrent() => new();

            public bool ApplyMouseSettings(MouseSetting settings) => true;
        }

        private sealed class FakeVrrService : IVrrService
        {
            public Dictionary<string, VrrModelAllow> ModelAllows { get; } = [];

            public IReadOnlyDictionary<string, VrrModelAllow> CaptureModelAllows() => ModelAllows;

            public IReadOnlyDictionary<DisplaySetting, bool?> CaptureFreeSyncStates(IReadOnlyList<DisplaySetting> displays)
            {
                var captured = new Dictionary<DisplaySetting, bool?>();
                foreach (var display in displays)
                {
                    if (display.IsEnabled &&
                        display.ManufacturerName == "MAN" &&
                        display.ProductCodeID == "1001" &&
                        display.ReadableDeviceName == "Monitor" &&
                        display.EdidSerialNumber == 42)
                        captured[display] = null;
                }
                return captured;
            }

            public VrrCapability GetCapability() => VrrCapability.Unavailable;

            public bool ApplyVrrSettings(VrrSetting settings) => true;
        }

        private sealed class FakeAudioDeviceService : IAudioDeviceService
        {
            public AudioDeviceList Devices { get; } = new([new AudioDeviceInfo { Id = "capture", Name = "Microphone", Type = DeviceType.Capture }]);
            public List<DeviceType> ListCalls { get; } = [];
            public List<DeviceType> DefaultCalls { get; } = [];

            public AudioDeviceList GetDevices(DeviceType type)
            {
                ListCalls.Add(type);
                return Devices;
            }

            public AudioDeviceInfo GetDefaultDevice(DeviceType type)
            {
                DefaultCalls.Add(type);
                return Devices.Devices[0];
            }

            public AudioApplyOutcome ApplyAudioSettings(AudioSetting settings) => new();
        }

        private sealed class FakeWallpaperService : IWallpaperService
        {
            public WallpaperSettings Snapshot { get; } = new WallpaperSettings();
            public int CaptureCalls { get; private set; }

            public WallpaperSettings Capture()
            {
                CaptureCalls++;
                return Snapshot;
            }

            public bool Apply(WallpaperSettings snapshot) => true;
        }
    }
}
