using System.Collections.Generic;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.UI.Controls;
using DisplayProfileManager.UI.Windows;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class AdvancedColorEditorCapabilityTests
    {
        private static DisplaySetting Setting(uint targetId, bool? hdrSupported, bool? wcgSupported, bool hdrEnabled = false, bool wcgEnabled = false)
        {
            return new()
            {
                TargetId = targetId,
                LastKnownHdrSupported = hdrSupported,
                LastKnownWcgSupported = wcgSupported,
                IsHdrEnabled = hdrEnabled,
                IsWcgEnabled = wcgEnabled
            };
        }

        private static DisplayConfigInfo Live(uint targetId, bool hdrSupported, bool wcgSupported, bool available = true)
        {
            return new()
            {
                TargetId = targetId,
                RawTargetId = targetId,
                IsAdvancedColorInfoAvailable = available,
                IsHdrSupported = hdrSupported,
                IsWcgSupported = wcgSupported
            };
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ResolveCapabilities_InactiveKnownTarget_UsesLastKnownEvidenceWithoutLiveAuthority()
        {
            var setting = Setting(11, hdrSupported: true, wcgSupported: false);

            var (hasLiveObservation, hdrSupported, wcgSupported) = DisplaySettingControl.ResolveAdvancedColorCapabilitiesForEditor(setting, []);

            Assert.IsFalse(hasLiveObservation);
            Assert.AreEqual(true, hdrSupported);
            Assert.AreEqual(false, wcgSupported);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ResolveCapabilities_InactiveUnknownTarget_RemainsUnknown()
        {
            var (hasLiveObservation, hdrSupported, wcgSupported) = DisplaySettingControl.ResolveAdvancedColorCapabilitiesForEditor(
                Setting(11, hdrSupported: null, wcgSupported: null),
                []);

            Assert.IsFalse(hasLiveObservation);
            Assert.IsNull(hdrSupported);
            Assert.IsNull(wcgSupported);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ReconcileCapabilities_KnownLiveObservation_RefreshesRuntimeAndLastKnownEvidence()
        {
            var setting = Setting(11, hdrSupported: true, wcgSupported: false);

            ProfileEditWindow.ReconcileAdvancedColorCapabilities(setting, Live(11, hdrSupported: false, wcgSupported: true));

            Assert.IsFalse(setting.IsHdrSupported);
            Assert.IsTrue(setting.IsWcgSupported);
            Assert.AreEqual(false, setting.LastKnownHdrSupported);
            Assert.AreEqual(true, setting.LastKnownWcgSupported);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ReconcileCapabilities_UnavailableLiveObservation_PreservesLastKnownEvidence()
        {
            var setting = Setting(11, hdrSupported: true, wcgSupported: false);

            ProfileEditWindow.ReconcileAdvancedColorCapabilities(setting, Live(11, hdrSupported: false, wcgSupported: true, available: false));

            Assert.AreEqual(true, setting.LastKnownHdrSupported);
            Assert.AreEqual(false, setting.LastKnownWcgSupported);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ResolveCapabilities_KnownLiveUnsupported_OverridesSupportedHistory()
        {
            var setting = Setting(11, hdrSupported: true, wcgSupported: true);
            var live = Live(11, hdrSupported: false, wcgSupported: false);

            var (hasLiveObservation, hdrSupported, wcgSupported) = DisplaySettingControl.ResolveAdvancedColorCapabilitiesForEditor(setting, [live]);

            Assert.IsTrue(hasLiveObservation);
            Assert.AreEqual(false, hdrSupported);
            Assert.AreEqual(false, wcgSupported);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, true, true, false, false, false, true, false, true, DisplayName = "Inactive display, known support: the choice is saved")]
        [DataRow(false, true, true, false, false, true, true, true, false, DisplayName = "Inactive display, both chosen: only HDR is saved")]
        [DataRow(false, null, null, true, false, false, false, true, false, DisplayName = "Inactive display, unknown support: the stored choice stays")]
        [DataRow(false, false, true, false, false, false, true, false, true, DisplayName = "Inactive display without HDR: WCG is saved")]
        [DataRow(true, false, false, true, true, true, true, false, false, DisplayName = "Active display without support: both are cleared")]
        [DataRow(true, false, true, false, false, true, true, false, true, DisplayName = "Active display without HDR: only WCG is saved")]
        [DataRow(true, true, false, false, false, false, true, false, false, DisplayName = "Active display without WCG: WCG is not saved")]
        public void ResolveIntent_SavesOnlySupportedChoices(
            bool isActive,
            bool? hdrSupported,
            bool? wcgSupported,
            bool storedHdr,
            bool storedWcg,
            bool requestedHdr,
            bool requestedWcg,
            bool expectedHdr,
            bool expectedWcg)
        {
            var original = Setting(11, hdrSupported, wcgSupported, storedHdr, storedWcg);

            var saved = DisplaySettingControl.ResolveAdvancedColorIntentForSave(original, isActive, hdrSupported, wcgSupported, requestedHdr, requestedWcg);

            Assert.AreEqual((expectedHdr, expectedWcg), saved);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ResolveCapabilities_CloneMembers_RetainIndependentLiveEvidence()
        {
            var first = Setting(11, hdrSupported: false, wcgSupported: false);
            var second = Setting(22, hdrSupported: true, wcgSupported: false);
            var live = new List<DisplayConfigInfo>
            {
                Live(11, hdrSupported: true, wcgSupported: false),
                Live(22, hdrSupported: false, wcgSupported: true)
            };

            var firstResult = DisplaySettingControl.ResolveAdvancedColorCapabilitiesForEditor(first, live);
            var secondResult = DisplaySettingControl.ResolveAdvancedColorCapabilitiesForEditor(second, live);

            Assert.AreEqual(true, firstResult.HdrSupported);
            Assert.AreEqual(false, firstResult.WcgSupported);
            Assert.AreEqual(false, secondResult.HdrSupported);
            Assert.AreEqual(true, secondResult.WcgSupported);
        }
    }
}
