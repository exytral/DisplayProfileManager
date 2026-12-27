using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Application;
using DisplayProfileManager.Audio;
using DisplayProfileManager.Audio.Models;
using DisplayProfileManager.Displays;
using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Pointer;
using DisplayProfileManager.Pointer.Models;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Persistence;
using DisplayProfileManager.Scripts;
using DisplayProfileManager.Scripts.Models;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Persistence;
using DisplayProfileManager.Vrr;
using DisplayProfileManager.Vrr.Models;
using DisplayProfileManager.Wallpapers;
using DisplayProfileManager.Wallpapers.Models;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class ApplicationCommandRouterTests
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("DPM-Router-").FullName;
        private readonly FakeSystem _system = new();
        private SettingsService _settings;
        private ProfileService _profiles;
        private ApplicationCommandRouter _router;

        [TestInitialize]
        public async Task Initialize()
        {
            _settings = new SettingsService(new SettingsStore(_folder));
            Assert.IsTrue(await _settings.LoadSettingsAsync());
            _profiles = new ProfileService(
                new ProfileStore(_folder),
                new ProfileMigrationService(_settings),
                new ProfileDraftFactory(),
                new ProfileCaptureService(),
                _settings,
                () => [],
                () => []);
            var apply = new ProfileApplyService(
                new ProfileApplyQueue(),
                _system,
                _system,
                _system,
                _system,
                _system,
                _system,
                _settings,
                _profiles.GetProfile,
                () => [],
                _ => Task.FromResult(true),
                _profiles.SetCurrentProfileId,
                () => _profiles.CurrentProfileId);
            _router = new ApplicationCommandRouter(_profiles, apply, _settings, _system);
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_folder, recursive: true);

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Exit_RequestsExit()
        {
            int exits = 0;

            Assert.IsTrue(await _router.HandleIpcMessageAsync("CMD:EXIT", () => exits++));
            Assert.AreEqual(1, exits);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Refresh_ReloadsProfilesAndTheme()
        {
            var profile = ProfileDraftFactory.CreateNewProfile("Profile");
            Assert.IsTrue(await new ProfileStore(_folder).WriteProfileTextAsync(profile.Id, ProfileSerializer.SerializeProfile(profile)));

            Assert.IsTrue(await _router.HandleIpcMessageAsync("CMD:REFRESH", null));

            Assert.IsNotNull(_profiles.GetProfile(profile.Id));
            CollectionAssert.AreEqual(new[] { "refresh", $"apply:{_settings.Settings.Theme}" }, _system.ThemeCalls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("THEME:Known", true, true)]
        [DataRow("THEME:Unknown", false, false)]
        [DataRow("THEME:", true, false)]
        public async Task Theme_SavesOnlyKnownThemes(string message, bool expected, bool saved)
        {
            string previous = _settings.Settings.Theme;

            Assert.AreEqual(expected, await _router.HandleIpcMessageAsync(message, null));
            Assert.AreEqual(saved ? "Known" : previous, _settings.Settings.Theme);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("PROFILE:Profile", true)]
        [DataRow("PROFILE:", true)]
        [DataRow("PROFILE-SOURCE:StartMenuShortcut:Profile", true)]
        [DataRow("PROFILE:Missing", false)]
        [DataRow("Other", false)]
        public async Task Profile_AppliesNamedOrCurrentProfile(string message, bool expected)
        {
            var profile = ProfileDraftFactory.CreateNewProfile("Profile");
            Assert.IsTrue(await _profiles.AddProfileAsync(profile));
            Assert.IsTrue(await _settings.SetCurrentProfileIdAsync(profile.Id));

            Assert.AreEqual(expected, await _router.HandleIpcMessageAsync(message, null));
            Assert.AreEqual(expected ? 1 : 0, _system.Applies);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task Profile_ApplyFails_ReportsFailure()
        {
            var profile = ProfileDraftFactory.CreateNewProfile("Profile");
            Assert.IsTrue(await _profiles.AddProfileAsync(profile));
            _system.Succeeds = false;
            var failed = new List<string>();
            _router.ProfileApplyFailed += (p, _) => failed.Add(p.Id);

            Assert.IsFalse(await _router.HandleIpcMessageAsync("PROFILE:Profile", null));
            CollectionAssert.AreEqual(new[] { profile.Id }, failed);
        }

        private sealed class FakeSystem :
            IDisplayApplyAdapter,
            IWallpaperService,
            IAudioDeviceService,
            IMouseSettingsService,
            IVrrService,
            IScriptRunner,
            IThemeService
        {
            internal bool Succeeds { get; set; } = true;
            internal int Applies { get; private set; }
            internal List<string> ThemeCalls { get; } = [];

            public event EventHandler ThemeChanged { add { } remove { } }

            public IEnumerable<string> AvailableThemes => ["Known"];

            public List<DisplayConfigInfo> GetActiveDisplays() => [];

            public List<DisplayConfigInfo> GetDisplayAddresses() => [];

            public Task<bool> ApplyTopologyAsync(List<DisplayConfigInfo> displays) => Task.FromResult(true);

            public Task<DisplayConfigService.DisplayConfigApplyResult> ApplyDisplayConfigDetailed(List<DisplayConfigInfo> displays)
            {
                Applies++;
                return Task.FromResult(new DisplayConfigService.DisplayConfigApplyResult { Success = Succeeds });
            }

            public bool ApplyDpi(DisplaySetting setting, DisplayConfigInfo liveDisplay) => true;

            public bool ApplyAdvancedColor(List<DisplayConfigInfo> displays) => true;

            public bool ApplyColorProfiles(List<DisplayConfigInfo> displays) => true;

            public WallpaperSettings Capture() => new();

            public bool Apply(WallpaperSettings snapshot) => true;

            public AudioDeviceList GetDevices(DeviceType type) => new([]);

            public AudioDeviceInfo GetDefaultDevice(DeviceType type) => null;

            public AudioApplyOutcome ApplyAudioSettings(AudioSetting settings) => new();

            public MouseSetting CaptureCurrent() => new();

            public bool ApplyMouseSettings(MouseSetting settings) => true;

            public VrrCapability GetCapability() => VrrCapability.Unavailable;

            public bool ApplyVrrSettings(VrrSetting settings) => true;

            public void ExecuteScript(Script script) { }

            public void InitializeTheme() { }

            public void ApplyTheme(string theme) => ThemeCalls.Add($"apply:{theme}");

            public Task<string> ImportThemeAsync(string sourcePath) => Task.FromResult<string>(null);

            public Task<bool> DeleteThemeAsync(string theme) => Task.FromResult(false);

            public void RefreshThemes() => ThemeCalls.Add("refresh");

            public void RefreshSystemThemes() { }

            public bool CanSaveTheme(string theme) => ThemeExists(theme);
            public bool ThemeExists(string theme) => theme == "Known";

            public bool IsSystemUsingDarkTheme() => true;

            public bool IsUserTheme(string theme) => false;

            public void UpdateThemeSubscription(string theme) { }

            public void Cleanup() { }
        }
    }
}
