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
    public class ProfileApplyVrrTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_VrrEnabled_AppliesBetweenTopologyAndLayout()
        {
            var harness = new ApplyHarness();
            var profile = new Profile("Profile") { VrrSettings = new VrrSetting { Enabled = true, Mode = VrrMode.Off } };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            CollectionAssert.AreEqual(new[] { "topology", "vrr:Off", "config" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_VrrDisabled_SkipsVrr()
        {
            var harness = new ApplyHarness();
            var profile = new Profile("Profile") { VrrSettings = new VrrSetting { Enabled = false } };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            CollectionAssert.AreEqual(new[] { "topology", "config" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_VrrFailure_ReportsWarningWithoutFailingApply()
        {
            var harness = new ApplyHarness { VrrResult = false };
            var profile = new Profile("Profile") { VrrSettings = new VrrSetting { Enabled = true } };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.VrrSuccess);
            StringAssert.StartsWith(ProfileApplyFormatter.GetApplyWarningSummary(result), "Variable Refresh Rate");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_VrrThrows_ReportsWarningWithoutStoppingApply()
        {
            var harness = new ApplyHarness { VrrException = new System.UnauthorizedAccessException("Access denied") };
            var profile = new Profile("Profile") { VrrSettings = new VrrSetting { Enabled = true, Mode = VrrMode.On } };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.VrrSuccess);
            StringAssert.StartsWith(ProfileApplyFormatter.GetApplyWarningSummary(result), "Variable Refresh Rate");
            CollectionAssert.AreEqual(new[] { "topology", "vrr:On", "config" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_AmbiguousDisplayAddressResolution_RefusesTopologyVrrConfigAndDpi()
        {
            var harness = new ApplyHarness
            {
                LiveDisplays =
                [
                    new DisplayConfigInfo
                    {
                        AdapterId = new AdapterLuid { LowPart = 1, HighPart = 0 },
                        TargetId = 33,
                        RawTargetId = 33,
                        SourceId = 0,
                        DeviceName = @"\\.\DISPLAY1",
                        ManufacturerName = "MAN",
                        ProductCodeID = "1001",
                        IsEnabled = true
                    },
                    new DisplayConfigInfo
                    {
                        AdapterId = new AdapterLuid { LowPart = 2, HighPart = 0 },
                        TargetId = 44,
                        RawTargetId = 44,
                        SourceId = 1,
                        DeviceName = @"\\.\DISPLAY2",
                        ManufacturerName = "MAN",
                        ProductCodeID = "1001",
                        IsEnabled = true
                    }
                ]
            };
            var profile = new Profile("Profile")
            {
                DisplaySettings =
                [
                    new DisplaySetting
                    {
                        TargetId = 999,
                        DeviceName = @"\\.\DISPLAY1",
                        ReadableDeviceName = "Monitor",
                        ManufacturerName = "MAN",
                        ProductCodeID = "1001",
                        IsEnabled = true
                    }
                ],
                VrrSettings = new VrrSetting { Enabled = true, Mode = VrrMode.On }
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsFalse(result.Success);
            Assert.HasCount(0, harness.Calls);
            Assert.IsFalse(harness.TopologyTargets.Contains(999u));
            Assert.IsFalse(harness.ConfigTargets.Contains(999u));
            Assert.IsFalse(harness.Calls.Contains("dpi"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ApplyProfileAsync_VrrChangesDisplayAddresses_RefreshesLayoutAndDpiEvenOnFailure(bool success)
        {
            var harness = new ApplyHarness
            {
                VrrResult = success,
                LiveDisplays =
                [
                    CreateLiveDisplay(adapterLow: 1, targetId: 11)
                ],
                OnVrrApplied = h =>
                {
                    h.LiveDisplays = [CreateLiveDisplay(adapterLow: 2, targetId: 22)];
                }
            };
            var profile = new Profile("Profile")
            {
                DisplaySettings =
                [
                    new DisplaySetting
                    {
                        TargetId = 11,
                        DeviceName = @"\\.\DISPLAY1",
                        ReadableDeviceName = "Monitor",
                        ManufacturerName = "MAN",
                        ProductCodeID = "1001",
                        IsEnabled = true
                    }
                ],
                VrrSettings = new VrrSetting { Enabled = true, Mode = VrrMode.On }
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.AreEqual(success, result.VrrSuccess);
            Assert.AreEqual(11u, harness.TopologyTargets[0]);
            Assert.AreEqual(22u, harness.ConfigTargets[0]);
            Assert.AreEqual(22u, harness.DpiTargets[0]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_PerModelVrrAllow_AppliesAfterTopologyAndGlobalVrr()
        {
            var harness = new ApplyHarness { LiveDisplays = [CreateLiveDisplay(adapterLow: 1, targetId: 11)] };
            var profile = new Profile("Profile")
            {
                DisplaySettings =
                [
                    new DisplaySetting
                    {
                        TargetId = 11,
                        DeviceName = @"\\.\DISPLAY1",
                        ReadableDeviceName = "DISPLAY1",
                        ManufacturerName = "MAN",
                        ProductCodeID = "1001",
                        IsEnabled = true,
                        VrrModelAllow = VrrModelAllow.Allow
                    }
                ],
                VrrSettings = new VrrSetting { Enabled = true, Mode = VrrMode.On }
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(result.VrrSuccess);
            CollectionAssert.AreEqual(new[] { "topology", "vrr:On", "vrrModel", "config", "dpi" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_UndefinedModelChoice_SkipsModelVrr()
        {
            var harness = new ApplyHarness { ModelVrrResult = false, LiveDisplays = [CreateLiveDisplay(adapterLow: 1, targetId: 11)] };
            var profile = new Profile("Profile")
            {
                DisplaySettings =
                [
                    new DisplaySetting
                    {
                        TargetId = 11,
                        DeviceName = @"\\.\DISPLAY1",
                        ReadableDeviceName = "DISPLAY1",
                        ManufacturerName = "MAN",
                        ProductCodeID = "1001",
                        IsEnabled = true,
                        VrrModelAllow = (VrrModelAllow)99
                    }
                ]
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(result.VrrSuccess);
            CollectionAssert.AreEqual(new[] { "topology", "config", "dpi" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_PerModelVrrFailure_ReportsNonBlockingWarningAndCompletesApply()
        {
            var harness = new ApplyHarness
            {
                ModelVrrResult = false,
                LiveDisplays = [CreateLiveDisplay(adapterLow: 1, targetId: 11)]
            };
            var profile = new Profile("Profile")
            {
                DisplaySettings =
                [
                    new DisplaySetting
                    {
                        TargetId = 11,
                        DeviceName = @"\\.\DISPLAY1",
                        ReadableDeviceName = "DISPLAY1",
                        ManufacturerName = "MAN",
                        ProductCodeID = "1001",
                        IsEnabled = true,
                        VrrModelAllow = VrrModelAllow.Disallow
                    }
                ]
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.VrrSuccess);
            StringAssert.StartsWith(ProfileApplyFormatter.GetApplyWarningSummary(result), "Variable Refresh Rate");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_PerModelVrrThrows_ReportsNonBlockingWarningWithoutStoppingApply()
        {
            var harness = new ApplyHarness
            {
                ModelVrrException = new System.InvalidOperationException("Driver error"),
                LiveDisplays = [CreateLiveDisplay(adapterLow: 1, targetId: 11)]
            };
            var profile = new Profile("Profile")
            {
                DisplaySettings =
                [
                    new DisplaySetting
                    {
                        TargetId = 11,
                        DeviceName = @"\\.\DISPLAY1",
                        ReadableDeviceName = "DISPLAY1",
                        ManufacturerName = "MAN",
                        ProductCodeID = "1001",
                        IsEnabled = true,
                        VrrModelAllow = VrrModelAllow.Allow
                    }
                ]
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.VrrSuccess);
            CollectionAssert.AreEqual(new[] { "topology", "vrrModel", "config", "dpi" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_AllVrrStages_RefreshesRoutesAfterFreeSync()
        {
            var harness = new ApplyHarness { LiveDisplays = [CreateLiveDisplay(1, 11)] };
            harness.OnFreeSyncApplied = h => h.LiveDisplays = [CreateLiveDisplay(2, 22)];
            var profile = CreateVrrProfile();

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(result.VrrSuccess);
            Assert.AreEqual(11u, harness.TopologyTargets.Single());
            Assert.AreEqual(22u, harness.ConfigTargets.Single());
            Assert.AreEqual(22u, harness.DpiTargets.Single());
            CollectionAssert.AreEqual(new[] { "topology", "vrr:On", "vrrModel", "freeSync", "config", "dpi" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task ApplyProfileAsync_FreeSyncFailure_StillAppliesLayoutAndDpi(bool throws)
        {
            var harness = new ApplyHarness { FreeSyncResult = false, FreeSyncThrows = throws, LiveDisplays = [CreateLiveDisplay(1, 11)] };
            var profile = new Profile("Profile")
            {
                DisplaySettings = [new DisplaySetting { TargetId = 11, ManufacturerName = "MAN", ProductCodeID = "1001", IsFreeSyncEnabled = true }]
            };

            var result = await harness.ApplyAsync(profile);

            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.VrrSuccess);
            StringAssert.StartsWith(ProfileApplyFormatter.GetApplyWarningSummary(result), "Variable Refresh Rate");
            CollectionAssert.AreEqual(new[] { "topology", "freeSync", "config", "dpi" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_TopologyFails_SkipsAllVrrStagesAndLayout()
        {
            var harness = new ApplyHarness { TopologyResult = false, LiveDisplays = [CreateLiveDisplay(1, 11)] };
            var profile = CreateVrrProfile();

            var result = await harness.ApplyAsync(profile);

            Assert.IsFalse(result.Success);
            CollectionAssert.AreEqual(new[] { "topology" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task ApplyProfileAsync_UnresolvedAfterFreeSync_RefusesLayoutAndDpi(bool ambiguous)
        {
            var harness = new ApplyHarness
            {
                LiveDisplays = [CreateLiveDisplay(1, 11)],
                OnFreeSyncApplied = h => h.LiveDisplays = ambiguous ? [CreateLiveDisplay(2, 22), CreateLiveDisplay(3, 33)] : []
            };

            var result = await harness.ApplyAsync(CreateVrrProfile());

            Assert.IsFalse(result.Success);
            CollectionAssert.AreEqual(new[] { "topology", "vrr:On", "vrrModel", "freeSync" }, harness.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_OnlyUnrelatedDisplayRemainsAfterFreeSync_RefusesLayoutAndDpi()
        {
            var other = CreateLiveDisplay(2, 22);
            other.ManufacturerName = "DEV";
            other.ProductCodeID = "1002";
            var harness = new ApplyHarness
            {
                LiveDisplays = [CreateLiveDisplay(1, 11)],
                OnFreeSyncApplied = h => h.LiveDisplays = [other]
            };

            var result = await harness.ApplyAsync(CreateVrrProfile());

            Assert.IsFalse(result.Success);
            CollectionAssert.AreEqual(new[] { "topology", "vrr:On", "vrrModel", "freeSync" }, harness.Calls);
        }

        private static Profile CreateVrrProfile()
        {
            return new Profile("Profile")
            {
                VrrSettings = new VrrSetting { Enabled = true, Mode = VrrMode.On },
                DisplaySettings =
                [
                    new DisplaySetting
                    {
                        TargetId = 11,
                        ManufacturerName = "MAN",
                        ProductCodeID = "1001",
                        VrrModelAllow = VrrModelAllow.Allow,
                        IsFreeSyncEnabled = false
                    }
                ]
            };
        }

        private static DisplayConfigInfo CreateLiveDisplay(uint adapterLow, uint targetId)
        {
            return new()
            {
                AdapterId = new AdapterLuid { LowPart = adapterLow, HighPart = 0 },
                TargetId = targetId,
                RawTargetId = targetId,
                SourceId = 0,
                DeviceName = @"\\.\DISPLAY1",
                ManufacturerName = "MAN",
                ProductCodeID = "1001",
                IsEnabled = true
            };
        }

        internal sealed class ApplyHarness : IDisplayApplyAdapter, IVrrService
        {
            private readonly ProfileApplyService _service;
            private readonly SettingsService _settings = new(new MemorySettingsStore(new AppSettings { RollbackAfterApplyFailure = false }));

            internal List<string> Calls { get; } = [];
            internal List<DisplayConfigInfo> LiveDisplays { get; set; } = [];
            internal List<uint> TopologyTargets { get; } = [];
            internal List<uint> ConfigTargets { get; } = [];
            internal List<uint> DpiTargets { get; } = [];
            internal System.Action<ApplyHarness> OnVrrApplied { get; set; }
            internal System.Action<ApplyHarness> OnFreeSyncApplied { get; set; }
            internal bool TopologyResult { get; set; } = true;
            internal bool VrrResult { get; set; } = true;
            internal bool ModelVrrResult { get; set; } = true;
            internal bool FreeSyncResult { get; set; } = true;
            internal bool FreeSyncThrows { get; init; }
            internal System.Exception VrrException { get; set; }
            internal System.Exception ModelVrrException { get; set; }

            internal ApplyHarness(IVrrService vrrService = null)
            {
                string current = null;
                _service = new ProfileApplyService(
                    new ProfileApplyQueue(),
                    this,
                    new FakeWallpaperService(),
                    new FakeAudioDeviceService(),
                    new FakeMouseSettingsService(),
                    vrrService ?? this,
                    new FakeScriptRunner(),
                    _settings,
                    _ => null,
                    () => [],
                    _ => Task.FromResult(true),
                    id => current = id,
                    () => current);
            }

            internal async Task<ProfileApplyResult> ApplyAsync(Profile profile)
            {
                // Count only the requested apply, not the snapshot rollback
                Assert.IsTrue(await _settings.LoadSettingsAsync());
                return await _service.ApplyProfileAsync(profile);
            }

            public List<DisplayConfigInfo> GetActiveDisplays() => LiveDisplays;

            public List<DisplayConfigInfo> GetDisplayAddresses() => LiveDisplays;

            public Task<bool> ApplyTopologyAsync(List<DisplayConfigInfo> displays)
            {
                Calls.Add("topology");
                foreach (var d in displays)
                    TopologyTargets.Add(d.TargetId);
                return Task.FromResult(TopologyResult);
            }

            public Task<DisplayConfigService.DisplayConfigApplyResult> ApplyDisplayConfigDetailed(List<DisplayConfigInfo> displays)
            {
                Calls.Add("config");
                foreach (var d in displays)
                    ConfigTargets.Add(d.TargetId);
                return Task.FromResult(new DisplayConfigService.DisplayConfigApplyResult { Success = true });
            }

            public bool ApplyDpi(DisplaySetting setting, DisplayConfigInfo liveDisplay)
            {
                Calls.Add("dpi");
                DpiTargets.Add(liveDisplay.TargetId);
                return true;
            }

            public bool ApplyAdvancedColor(List<DisplayConfigInfo> displays) => true;

            public bool ApplyColorProfiles(List<DisplayConfigInfo> displays) => true;

            public VrrCapability GetCapability() => new(true, "VRR", true, VrrMode.On);

            public bool ApplyVrrSettings(VrrSetting settings)
            {
                Calls.Add($"vrr:{settings.Mode}");
                OnVrrApplied?.Invoke(this);
                if (VrrException != null) throw VrrException;
                return VrrResult;
            }

            public bool ApplyModelAllows(IReadOnlyList<DisplaySetting> displaySettings)
            {
                Calls.Add("vrrModel");
                if (ModelVrrException != null) throw ModelVrrException;
                return ModelVrrResult;
            }

            public bool ApplyFreeSync(IReadOnlyList<DisplaySetting> displaySettings)
            {
                Calls.Add("freeSync");
                OnFreeSyncApplied?.Invoke(this);
                if (FreeSyncThrows) throw new System.InvalidOperationException("Driver error");
                return FreeSyncResult;
            }
        }

        private sealed class FakeWallpaperService : IWallpaperService
        {
            public WallpaperSettings Capture() => new();

            public bool Apply(WallpaperSettings snapshot) => true;
        }

        private sealed class FakeAudioDeviceService : IAudioDeviceService
        {
            public AudioDeviceList GetDevices(DeviceType type) => new([]);

            public AudioDeviceInfo GetDefaultDevice(DeviceType type) => null;

            public AudioApplyOutcome ApplyAudioSettings(AudioSetting settings) => new();
        }

        private sealed class FakeMouseSettingsService : IMouseSettingsService
        {
            public MouseSetting CaptureCurrent() => new();

            public bool ApplyMouseSettings(MouseSetting settings) => true;
        }

        private sealed class FakeScriptRunner : IScriptRunner
        {
            public void ExecuteScript(Script script) { }
        }

        private sealed class MemorySettingsStore(AppSettings settings) : ISettingsStore
        {
            private AppSettings _settings = settings;

            public string SettingsFilePath => "Settings.json";
            public string AppDataFolder => ".";

            public Task<AppSettings> LoadAsync() => Task.FromResult(_settings);

            public Task<bool> SaveAsync(AppSettings settings)
            {
                _settings = settings;
                return Task.FromResult(true);
            }
        }
    }
}
