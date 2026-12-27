using System.Collections.Generic;
using System.Windows.Input;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Tests.Helpers;
using DisplayProfileManager.UI.Tray;
using DisplayProfileManager.UI.ViewModels;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class ProfileViewModelTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void DisplayCountText_MixedSavedDisplays_UsesEnabledOverTotal()
        {
            var profile = new Profile("Profile");
            profile.DisplaySettings.Add(new DisplaySettingBuilder().WithName("Enabled").Enabled().Build());
            profile.DisplaySettings.Add(new DisplaySettingBuilder().WithName("Disabled").Enabled(false).Build());

            var viewModel = new ProfileViewModel(profile);

            Assert.AreEqual(1, viewModel.EnabledDisplayCount);
            Assert.AreEqual(2, viewModel.TotalDisplayCount);
            Assert.AreEqual("1/2 displays", viewModel.DisplayCountText);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisplayCountText_SingleSavedDisplay_UsesSingularLabel()
        {
            var profile = new Profile("Profile");
            profile.DisplaySettings.Add(new DisplaySettingBuilder().Enabled().Build());

            var viewModel = new ProfileViewModel(profile);

            Assert.AreEqual("1/1 display", viewModel.DisplayCountText);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsHotkeyActive_LockKeyTracksAllowLockKeysSettingAndNotifies()
        {
            var lockProfile = new Profile("Lock")
            {
                HotkeyConfig = new HotkeyConfig(Key.CapsLock, ModifierKeys.None, isEnabled: true)
            };
            var regularProfile = new Profile("Regular")
            {
                HotkeyConfig = new HotkeyConfig(Key.F1, ModifierKeys.Control, isEnabled: true)
            };

            var lockViewModel = new ProfileViewModel(lockProfile);
            var regularViewModel = new ProfileViewModel(regularProfile);
            var changedProperties = new List<string>();
            lockViewModel.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

            Assert.IsFalse(lockViewModel.IsHotkeyActive);
            Assert.IsTrue(regularViewModel.IsHotkeyActive);

            lockViewModel.AllowLockKeysAsHotkeys = true;
            Assert.IsTrue(lockViewModel.IsHotkeyActive);
            CollectionAssert.Contains(changedProperties, nameof(ProfileViewModel.IsHotkeyActive));

            lockViewModel.AllowLockKeysAsHotkeys = false;
            Assert.IsFalse(lockViewModel.IsHotkeyActive);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FormatProfileMenuText_ShowsLockKeyHotkeyUnavailableWhenDisallowed()
        {
            var lockProfile = new Profile("Lock")
            {
                HotkeyConfig = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control, isEnabled: true)
            };
            var regularProfile = new Profile("Regular")
            {
                HotkeyConfig = new HotkeyConfig(Key.F1, ModifierKeys.Control, isEnabled: true)
            };
            var disabledLockProfile = new Profile("DisabledLock")
            {
                HotkeyConfig = new HotkeyConfig(Key.NumLock, ModifierKeys.None, isEnabled: false)
            };

            Assert.AreEqual("Lock (Ctrl + Caps Lock - Unavailable)", TrayIcon.FormatProfileMenuText(lockProfile, allowLockKeys: false));
            Assert.AreEqual("Lock (Ctrl + Caps Lock)", TrayIcon.FormatProfileMenuText(lockProfile, allowLockKeys: true));
            Assert.AreEqual("Regular (Ctrl + F1)", TrayIcon.FormatProfileMenuText(regularProfile, allowLockKeys: false));
            Assert.AreEqual("DisabledLock", TrayIcon.FormatProfileMenuText(disabledLockProfile, allowLockKeys: true));
        }
    }
}
