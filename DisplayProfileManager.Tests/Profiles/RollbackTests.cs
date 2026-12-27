using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Audio;
using DisplayProfileManager.Displays;
using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Pointer;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Profiles.Persistence;
using DisplayProfileManager.Scripts;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Persistence;
using DisplayProfileManager.Tests.Helpers;
using DisplayProfileManager.Vrr;
using DisplayProfileManager.Wallpapers;

namespace DisplayProfileManager.Tests.Profiles
{
    [TestClass]
    public class RollbackTests
    {
        private const uint Display1 = 11;
        private const uint Display2 = 22;
        private const uint Unplugged = 33;

        [TestMethod]
        [TestCategory("Unit")]
        public async Task FailedApply_RollsBackToPreviousProfileOnce()
        {
            var adapter = new SwitchingAdapter();

            var (result, finalActive, currentProfileName) = await RunAsync(adapter);

            Assert.IsFalse(result.Success);
            CollectionAssert.AreEquivalent(new[] { Display1 }, finalActive);
            Assert.AreEqual(1, adapter.RollbackTopologyCalls);
            Assert.AreEqual("rolled back to 'Profile B'", result.RollbackSummary);
            Assert.AreEqual("Profile B", currentProfileName);
            Assert.AreEqual(0, adapter.AppliedEvents, "The rollback apply must not look like a successful apply.");
            Assert.AreEqual(1, adapter.FailedEvents);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task SnapshotRollback_RestoresDisplaysAndClearsActiveProfile()
        {
            var adapter = new SwitchingAdapter();

            var (result, finalActive, currentProfileName) = await RunAsync(adapter, toPreviousProfile: false);

            CollectionAssert.AreEquivalent(new[] { Display1 }, finalActive);
            Assert.AreEqual(1, adapter.RollbackTopologyCalls);
            Assert.AreEqual("previous display layout restored", result.RollbackSummary);
            Assert.IsNull(currentProfileName);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task PreviousProfileDeleted_RestoresSnapshot()
        {
            var adapter = new SwitchingAdapter();

            var (result, finalActive, currentProfileName) = await RunAsync(adapter, previousDeleted: true);

            CollectionAssert.AreEquivalent(new[] { Display1 }, finalActive);
            Assert.AreEqual("previous display layout restored", result.RollbackSummary);
            Assert.IsNull(currentProfileName);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public async Task SnapshotRollbackFails_ReportsFailureAndKeepsActiveProfile(bool atTopology)
        {
            var adapter = new SwitchingAdapter(rollbackLayoutFails: !atTopology, rollbackTopologyFails: atTopology);

            var (result, _, currentProfileName) = await RunAsync(adapter, toPreviousProfile: false);

            Assert.AreEqual(1, adapter.RollbackTopologyCalls);
            Assert.AreEqual("rollback failed", result.RollbackSummary);
            Assert.AreEqual("Profile B", currentProfileName);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task UnpluggedDisplay_ChangesNothingAndSkipsRollback()
        {
            var adapter = new SwitchingAdapter();

            var (result, finalActive, _) = await RunAsync(adapter, unplugged: true);

            Assert.IsFalse(result.Success);
            Assert.IsTrue(result.StoppedAtDisplays);
            Assert.AreEqual(0, adapter.TopologyCalls);
            Assert.AreEqual(0, adapter.RollbackTopologyCalls);
            Assert.AreEqual(string.Empty, result.RollbackSummary);
            CollectionAssert.AreEquivalent(new[] { Display1 }, finalActive);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task RollbackDisplayStageFails_StopsBeforeLaterStagesAndReportsFailure()
        {
            var adapter = new SwitchingAdapter(rollbackLayoutFails: true);

            var (result, _, currentProfileName) = await RunAsync(adapter);

            Assert.AreEqual(1, adapter.RollbackTopologyCalls);
            Assert.AreEqual(0, adapter.DpiCalls);
            Assert.AreEqual("rollback to 'Profile B' failed", result.RollbackSummary);
            Assert.AreEqual("Profile B", currentProfileName);
        }

        private static async Task<(ProfileApplyResult Result, uint[] FinalActive, string CurrentProfileName)> RunAsync(
            SwitchingAdapter adapter,
            bool toPreviousProfile = true,
            bool unplugged = false,
            bool previousDeleted = false)
        {
            string appDataFolder = Path.Combine(Path.GetTempPath(), "DpmRollback-" + Guid.NewGuid().ToString("N"));
            var settings = new SettingsService(new SettingsStore(appDataFolder));

            try
            {
                Assert.IsTrue(await settings.LoadSettingsAsync());
                Assert.IsTrue(await settings.SetRollbackAfterApplyFailureAsync(true));
                Assert.IsTrue(await settings.SetRollbackToPreviousProfileAsync(toPreviousProfile));
                var profiles = new ProfileService(
                    new ProfileStore(appDataFolder),
                    new ProfileMigrationService(settings),
                    new ProfileDraftFactory(),
                    new ProfileCaptureService(),
                    settings,
                    () => [],
                    () => []);
                var previous = ProfileWith("Profile B", Setting(Display1, enabled: true), Setting(Display2, enabled: false));
                var failing = unplugged
                    ? ProfileWith("Profile A", Setting(Display1, enabled: false), Setting(Display2, enabled: true), Setting(Unplugged, enabled: true))
                    : ProfileWith("Profile A", Setting(Display1, enabled: false), Setting(Display2, enabled: true));
                previous.SchemaVersion = ProfileSerializer.CurrentSchemaVersion;
                failing.SchemaVersion = ProfileSerializer.CurrentSchemaVersion;
                Assert.IsTrue(await profiles.AddProfileAsync(previous));
                Assert.IsTrue(await profiles.AddProfileAsync(failing));
                profiles.SetCurrentProfileId(previous.Id);
                Assert.IsTrue(await settings.SetCurrentProfileIdAsync(previous.Id));
                if (previousDeleted)
                {
                    Assert.IsTrue(await profiles.DeleteProfileAsync(previous.Id));
                }

                var apply = new ProfileApplyService(
                    new ProfileApplyQueue(),
                    adapter,
                    new WallpaperService(),
                    new AudioDeviceService(),
                    new MouseSettingsService(),
                    new VrrService(),
                    new ScriptRunner(new ScriptLibrary(appDataFolder)),
                    settings,
                    profiles.GetProfile,
                    profiles.GetAllProfiles,
                    profiles.SaveProfileAsync,
                    profiles.SetCurrentProfileId,
                    () => profiles.CurrentProfileId);
                profiles.AttachApplyService(apply);
                profiles.ProfileApplied += (_, _) => adapter.AppliedEvents++;
                profiles.ProfileApplyFailed += (_, e) => { adapter.FailedEvents++; Assert.AreEqual("Profile A", e.Profile.Name); };

                var result = await apply.ApplyProfileAsync(failing);
                var saved = await new SettingsStore(appDataFolder).LoadAsync();
                Assert.AreEqual(profiles.CurrentProfileId ?? string.Empty, saved.CurrentProfileId ?? string.Empty);
                return (result, adapter.Active.OrderBy(t => t).ToArray(), profiles.GetProfile(profiles.CurrentProfileId)?.Name);
            }
            finally
            {
                if (Directory.Exists(appDataFolder))
                    Directory.Delete(appDataFolder, true);
            }
        }

        private static Profile ProfileWith(string name, params DisplaySetting[] settings)
        {
            var profile = new Profile(name);
            profile.DisplaySettings.AddRange(settings);
            return profile;
        }

        private static DisplaySetting Setting(uint targetId, bool enabled)
        {
            var setting = new DisplaySettingBuilder().WithTargetId(targetId).WithEdid("MAN", targetId.ToString("X4")).Build();
            setting.AdapterLuid = new AdapterLuid { LowPart = 1, HighPart = 0 };
            setting.IsEnabled = enabled;
            return setting;
        }

        private static DisplayConfigInfo Display(uint targetId, bool active)
        {
            var display = new DisplayConfigInfoBuilder()
                .WithDeviceName($"DISPLAY{targetId}")
                .WithEdid("MAN", targetId.ToString("X4"))
                .WithTargetId(targetId)
                .WithRawTargetId(targetId)
                .Build();
            display.AdapterId = new AdapterLuid { LowPart = 1, HighPart = 0 };
            display.IsEnabled = active;
            return display;
        }

        private sealed class SwitchingAdapter(bool rollbackLayoutFails = false, bool rollbackTopologyFails = false) : IDisplayApplyAdapter
        {
            private readonly bool _rollbackLayoutFails = rollbackLayoutFails;

            internal HashSet<uint> Active { get; } = [Display1];
            internal int RollbackTopologyCalls { get; private set; }
            internal int AppliedEvents { get; set; }
            internal int FailedEvents { get; set; }
            internal int DpiCalls { get; private set; }

            public List<DisplayConfigInfo> GetActiveDisplays() => [.. Active.Select(t => Display(t, active: true))];

            public List<DisplayConfigInfo> GetDisplayAddresses() => [Display(Display1, Active.Contains(Display1)), Display(Display2, Active.Contains(Display2))];

            internal int TopologyCalls { get; private set; }

            public Task<bool> ApplyTopologyAsync(List<DisplayConfigInfo> displays)
            {
                TopologyCalls++;
                var wanted = displays.Where(d => d.IsEnabled).Select(d => d.TargetId & 0xFFFF).ToHashSet();
                if (wanted.Contains(Display2))
                {
                    Active.Clear();
                    Active.Add(Display2);
                    return Task.FromResult(false);
                }

                RollbackTopologyCalls++;
                if (rollbackTopologyFails)
                {
                    return Task.FromResult(false);
                }

                Active.Clear();
                Active.UnionWith(wanted);
                return Task.FromResult(true);
            }

            public Task<DisplayConfigService.DisplayConfigApplyResult> ApplyDisplayConfigDetailed(List<DisplayConfigInfo> displays)
            {
                return Task.FromResult(new DisplayConfigService.DisplayConfigApplyResult
                {
                    Success = !_rollbackLayoutFails,
                    AdvancedColorSuccess = true,
                    ColorProfileSuccess = true
                });
            }

            public bool ApplyDpi(DisplaySetting setting, DisplayConfigInfo liveDisplay)
            {
                DpiCalls++;
                return true;
            }

            public bool ApplyAdvancedColor(List<DisplayConfigInfo> displays) => true;

            public bool ApplyColorProfiles(List<DisplayConfigInfo> displays) => true;
        }
    }
}
