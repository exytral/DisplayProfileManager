using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Audio;
using DisplayProfileManager.Audio.Models;
using DisplayProfileManager.Displays;
using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Pointer;
using DisplayProfileManager.Pointer.Models;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Scripts;
using DisplayProfileManager.Scripts.Models;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Models;
using DisplayProfileManager.Settings.Persistence;
using DisplayProfileManager.UI.Presentation;
using DisplayProfileManager.Vrr;
using DisplayProfileManager.Vrr.Models;
using DisplayProfileManager.Wallpapers;
using DisplayProfileManager.Wallpapers.Models;

namespace DisplayProfileManager.Tests.Profiles
{
    [TestClass]
    public class ProfileApplyDeviceSettingsTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_MouseSectionDisabled_SkipsMouse()
        {
            var harness = new ApplyHarness();
            var profile = new Profile("Profile")
            {
                MouseSettings = new MouseSetting { Enabled = false, ApplyPointerSpeed = true }
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            CollectionAssert.AreEqual(new[] { "topology", "config" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_MouseEnabled_AppliesAfterDisplayConfiguration()
        {
            var harness = new ApplyHarness();
            var profile = new Profile("Profile") { MouseSettings = new MouseSetting { Enabled = true, ApplyPointerSpeed = true, PointerSpeed = 2 } };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            CollectionAssert.AreEqual(new[] { "topology", "config", "mouse:2" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_MouseFailure_ReportsWarningWithoutFailingApply()
        {
            var harness = new ApplyHarness { MouseResult = false };
            var profile = new Profile("Profile")
            {
                MouseSettings = new MouseSetting { Enabled = true, ApplySwapButtons = true }
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.MouseSuccess);
            Assert.AreEqual("Mouse", ProfileApplyFormatter.GetApplyWarningSummary(result));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_MouseServiceThrows_ReportsNonBlockingMouseFailure()
        {
            var harness = new ApplyHarness { MouseException = new InvalidOperationException("Simulated mouse write failure") };
            var profile = new Profile("Profile")
            {
                MouseSettings = new MouseSetting { Enabled = true, ApplyPointerSpeed = true, PointerSpeed = 2 }
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.MouseSuccess);
            Assert.AreEqual("Mouse", ProfileApplyFormatter.GetApplyWarningSummary(result));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task ApplyProfileAsync_WallpaperAndAudioFail_StillRunsLaterStages(bool wallpaperThrows)
        {
            var harness = new ApplyHarness { WallpaperThrows = wallpaperThrows, WallpaperResult = false };
            harness.AudioOutcome.Success = false;
            harness.AudioOutcome.NotConnected.Add("Microphone");
            var profile = new Profile("Profile")
            {
                WallpaperSettings = new WallpaperSettings { Enabled = true },
                AudioSettings = new AudioSetting { Enabled = true },
                MouseSettings = new MouseSetting { Enabled = true, PointerSpeed = 2 },
                ScriptSettings = new ScriptSettings { Enabled = true, Scripts = [new Script("script.ps1")] }
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            CollectionAssert.AreEqual(new[] { "topology", "config", "wallpaper", "audio", "mouse:2", "script:script.ps1" }, harness.Calls);
            Assert.AreEqual("Wallpaper, Audio", ProfileApplyFormatter.GetApplyWarningSummary(result));
            Assert.AreEqual("Microphone not connected, skipped", ProfileApplyFormatter.GetApplyNoticeSummary(result));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_SectionsDisabled_SkipsThem()
        {
            var harness = new ApplyHarness();
            var profile = new Profile("Profile")
            {
                WallpaperSettings = new WallpaperSettings { Enabled = false },
                AudioSettings = new AudioSetting { Enabled = false },
                ScriptSettings = new ScriptSettings { Enabled = false, Scripts = [new Script("script.ps1")] }
            };

            Assert.IsTrue((await harness.ApplyAsync(profile)).Success);
            CollectionAssert.AreEqual(new[] { "topology", "config" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_MarkerNotSaved_ReportsWarning()
        {
            var result = await new ApplyHarness { SettingsSave = false }.ApplyAsync(new Profile("Profile"));

            Assert.IsTrue(result.Success);
            Assert.AreEqual("Current Profile Marker", ProfileApplyFormatter.GetApplyWarningSummary(result));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_AudioDetailsMissing_FillsOnlyExactIdMatches()
        {
            var harness = new ApplyHarness
            {
                Devices =
                [
                    new AudioDeviceInfo
                    {
                        Id = "{speakers}",
                        SystemName = "Speakers (USB Audio)",
                        HardwareId = @"USB\VID_1001&PID_1002",
                        ContainerId = "unit",
                        Type = DeviceType.Playback
                    },
                    new AudioDeviceInfo
                    {
                        Id = "{microphone}",
                        SystemName = "Microphone (USB Audio)",
                        HardwareId = @"USB\VID_1001&PID_1003",
                        ContainerId = "",
                        Type = DeviceType.Capture
                    }
                ]
            };
            var applied = new Profile("Applied")
            {
                AudioSettings = new AudioSetting("{SPEAKERS}", "Speakers (USB Audio)", "{microphone}", "Microphone (USB Audio)")
            };
            var sameName = new Profile("Same Name") { AudioSettings = new AudioSetting("{old}", "Speakers (USB Audio)", "", "") };
            var complete = new Profile("Complete")
            {
                AudioSettings = new AudioSetting("{speakers}", "Speakers (USB Audio)", "", "") { PlaybackHardwareId = "saved" }
            };
            harness.Profiles.AddRange([applied, sameName, complete]);

            Assert.IsTrue((await harness.ApplyAsync(applied)).Success);

            Assert.AreEqual("{SPEAKERS}", applied.AudioSettings.DefaultPlaybackDeviceId);
            Assert.AreEqual(@"USB\VID_1001&PID_1002", applied.AudioSettings.PlaybackHardwareId);
            Assert.AreEqual("unit", applied.AudioSettings.PlaybackContainerId);
            Assert.AreEqual(@"USB\VID_1001&PID_1003", applied.AudioSettings.CaptureHardwareId);
            Assert.AreEqual(string.Empty, applied.AudioSettings.CaptureContainerId);
            Assert.AreEqual(string.Empty, sameName.AudioSettings.PlaybackHardwareId);
            Assert.AreEqual("saved", complete.AudioSettings.PlaybackHardwareId);
            CollectionAssert.AreEqual(new[] { applied }, harness.Saved);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_AudioContainerUnread_LeavesDetailsForTheNextSwitch()
        {
            var speakers = new AudioDeviceInfo { Id = "{speakers}", HardwareId = "hardware", ContainerId = null, Type = DeviceType.Playback };
            var harness = new ApplyHarness { Devices = [speakers] };
            var profile = new Profile("Profile") { AudioSettings = new AudioSetting("{speakers}", "Speakers", "", "") };
            harness.Profiles.Add(profile);

            Assert.IsTrue((await harness.ApplyAsync(profile)).Success);

            Assert.AreEqual(string.Empty, profile.AudioSettings.PlaybackHardwareId);
            Assert.AreEqual(0, harness.Saved.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_SelfHealingThrows_KeepsTheSwitchSuccessful()
        {
            var harness = new ApplyHarness { Devices = null };
            var profile = new Profile("Profile") { AudioSettings = new AudioSetting("{speakers}", "Speakers", "", "") };
            harness.Profiles.Add(profile);

            Assert.IsTrue((await harness.ApplyAsync(profile)).Success);
        }

        private sealed class ApplyHarness : IDisplayApplyAdapter, IMouseSettingsService, IWallpaperService, IAudioDeviceService, IScriptRunner
        {
            private readonly ProfileApplyService _service;
            private readonly SettingsService _settings;
            private readonly MemorySettingsStore _store = new(new AppSettings());

            internal List<string> Calls { get; } = [];
            internal bool MouseResult { get; set; } = true;
            internal Exception MouseException { get; set; }
            internal bool WallpaperResult { get; init; } = true;
            internal bool WallpaperThrows { get; init; }
            internal AudioApplyOutcome AudioOutcome { get; } = new();
            internal bool SettingsSave { get; init; } = true;
            internal List<AudioDeviceInfo> Devices { get; init; } = [];
            internal List<Profile> Profiles { get; } = [];
            internal List<Profile> Saved { get; } = [];

            internal ApplyHarness()
            {
                _settings = new SettingsService(_store);
                string current = null;
                _service = new ProfileApplyService(
                    new ProfileApplyQueue(),
                    this,
                    this,
                    this,
                    this,
                    new FakeVrrService(),
                    this,
                    _settings,
                    _ => null,
                    () => Profiles,
                    profile =>
                    {
                        Saved.Add(profile);
                        return Task.FromResult(true);
                    },
                    id => current = id,
                    () => current);
            }

            internal async Task<ProfileApplyResult> ApplyAsync(Profile profile)
            {
                Assert.IsTrue(await _settings.LoadSettingsAsync());
                _store.SaveResult = SettingsSave;
                return await _service.ApplyProfileAsync(profile);
            }

            public WallpaperSettings Capture() => new();

            public bool Apply(WallpaperSettings snapshot)
            {
                Calls.Add("wallpaper");
                return WallpaperThrows ? throw new InvalidOperationException("Wallpaper failed") : WallpaperResult;
            }

            public AudioDeviceList GetDevices(DeviceType type) => new([.. Devices.Where(d => d.Type == type)]);

            public AudioDeviceInfo GetDefaultDevice(DeviceType type) => null;

            public AudioApplyOutcome ApplyAudioSettings(AudioSetting settings)
            {
                Calls.Add("audio");
                return AudioOutcome;
            }

            public void ExecuteScript(Script script) => Calls.Add($"script:{script.FileName}");

            public List<DisplayConfigInfo> GetActiveDisplays() => [];

            public List<DisplayConfigInfo> GetDisplayAddresses() => [];

            public Task<bool> ApplyTopologyAsync(List<DisplayConfigInfo> displays)
            {
                Calls.Add("topology");
                return Task.FromResult(true);
            }

            public Task<DisplayConfigService.DisplayConfigApplyResult> ApplyDisplayConfigDetailed(List<DisplayConfigInfo> displays)
            {
                Calls.Add("config");
                return Task.FromResult(new DisplayConfigService.DisplayConfigApplyResult { Success = true });
            }

            public bool ApplyDpi(DisplaySetting setting, DisplayConfigInfo liveDisplay) => true;

            public bool ApplyAdvancedColor(List<DisplayConfigInfo> displays) => true;

            public bool ApplyColorProfiles(List<DisplayConfigInfo> displays) => true;

            public MouseSetting CaptureCurrent() => new();

            public bool ApplyMouseSettings(MouseSetting settings)
            {
                Calls.Add($"mouse:{settings.PointerSpeed}");
                if (MouseException != null) throw MouseException;
                return MouseResult;
            }
        }

        private sealed class FakeVrrService : IVrrService
        {
            public VrrCapability GetCapability() => VrrCapability.Unavailable;

            public bool ApplyVrrSettings(VrrSetting settings) => true;
        }

        private sealed class MemorySettingsStore(AppSettings settings) : ISettingsStore
        {
            private AppSettings _settings = settings;

            public string SettingsFilePath => "Settings.json";
            public string AppDataFolder => ".";
            internal bool SaveResult { get; set; } = true;

            public Task<AppSettings> LoadAsync() => Task.FromResult(_settings);

            public Task<bool> SaveAsync(AppSettings settings)
            {
                if (SaveResult)
                    _settings = settings;

                return Task.FromResult(SaveResult);
            }
        }
    }
}
