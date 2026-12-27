using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.UI.Controls;
using DisplayProfileManager.UI.Windows;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class AdvancedColorEditorCaptureTests
    {
        private static (bool IsHdrEnabled, bool IsWcgEnabled) Save(
            DisplaySetting setting,
            DisplayConfigInfo live,
            bool requestedHdrEnabled,
            bool requestedWcgEnabled)
        {
            var (hasLiveObservation, hdrSupported, wcgSupported) = DisplaySettingControl.ResolveAdvancedColorCapabilitiesForEditor(setting, [live]);
            return DisplaySettingControl.ResolveAdvancedColorIntentForSave(
                setting,
                hasLiveObservation,
                hdrSupported,
                wcgSupported,
                requestedHdrEnabled,
                requestedWcgEnabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ExistingHdrProfile_UnavailableReconcileAndSavePreservesHdrIntent()
        {
            var setting = new DisplaySetting
            {
                TargetId = 11,
                IsHdrSupported = true,
                IsWcgSupported = true,
                IsHdrEnabled = true,
                IsWcgEnabled = false,
            };
            var live = new DisplayConfigInfo
            {
                TargetId = 11,
                RawTargetId = 11,
                IsAdvancedColorInfoAvailable = false,
            };

            ProfileEditWindow.ReconcileAdvancedColorCapabilities(setting, live);
            var (isHdrEnabled, isWcgEnabled) = Save(setting, live, requestedHdrEnabled: false, requestedWcgEnabled: false);

            Assert.IsTrue(setting.IsHdrSupported);
            Assert.IsTrue(setting.IsWcgSupported);
            Assert.IsTrue(isHdrEnabled);
            Assert.IsFalse(isWcgEnabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ExistingWcgProfile_UnavailableReconcileAndSavePreservesWcgIntent()
        {
            var setting = new DisplaySetting
            {
                TargetId = 11,
                IsHdrSupported = true,
                IsWcgSupported = true,
                IsHdrEnabled = false,
                IsWcgEnabled = true,
            };
            var live = new DisplayConfigInfo
            {
                TargetId = 11,
                RawTargetId = 11,
                IsAdvancedColorInfoAvailable = false,
            };

            ProfileEditWindow.ReconcileAdvancedColorCapabilities(setting, live);
            var (isHdrEnabled, isWcgEnabled) = Save(setting, live, requestedHdrEnabled: false, requestedWcgEnabled: false);

            Assert.IsTrue(setting.IsHdrSupported);
            Assert.IsTrue(setting.IsWcgSupported);
            Assert.IsFalse(isHdrEnabled);
            Assert.IsTrue(isWcgEnabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void LaterAvailableLiveRow_ResumesIndependentCapabilityReconciliation()
        {
            var setting = new DisplaySetting
            {
                TargetId = 11,
                IsHdrSupported = true,
                IsWcgSupported = false,
                IsHdrEnabled = true,
            };

            ProfileEditWindow.ReconcileAdvancedColorCapabilities(setting, new DisplayConfigInfo { IsAdvancedColorInfoAvailable = false });

            var live = new DisplayConfigInfo
            {
                TargetId = 11,
                RawTargetId = 11,
                IsAdvancedColorInfoAvailable = true,
                IsHdrSupported = false,
                IsWcgSupported = true,
            };
            ProfileEditWindow.ReconcileAdvancedColorCapabilities(setting, live);

            Assert.IsFalse(setting.IsHdrSupported);
            Assert.IsTrue(setting.IsWcgSupported);

            var (isHdrEnabled, isWcgEnabled) = Save(setting, live, requestedHdrEnabled: false, requestedWcgEnabled: true);
            Assert.IsFalse(isHdrEnabled);
            Assert.IsTrue(isWcgEnabled);
        }
    }
}
