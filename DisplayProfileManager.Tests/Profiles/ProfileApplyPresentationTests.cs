using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.UI.Presentation;

namespace DisplayProfileManager.Tests.Profiles
{
    [TestClass]
    public class ProfileApplyPresentationTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void GetApplyWarningSummary_AllSecondaryFailures_UsesApplyOrder()
        {
            var result = new ProfileApplyResult
            {
                AdvancedColorSuccess = false,
                ColorProfileSuccess = false,
                DpiChanged = false,
                AudioSuccess = false,
                VrrSuccess = false,
                WallpaperSuccess = false,
                MouseSuccess = false,
                CurrentProfilePersisted = false
            };

            Assert.AreEqual(
                "Variable Refresh Rate, Advanced Color, Color Profile, DPI, Wallpaper, Audio, Mouse, Current Profile Marker",
                ProfileApplyFormatter.GetApplyWarningSummary(result));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetApplyWarningSummary_SuccessfulSecondaryStages_ReturnsEmpty()
        {
            var result = new ProfileApplyResult
            {
                AdvancedColorSuccess = true,
                ColorProfileSuccess = true,
                DpiChanged = true,
                AudioSuccess = true
            };

            Assert.AreEqual(string.Empty, ProfileApplyFormatter.GetApplyWarningSummary(result));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void AppendApplySummaries_WarningsAndNotices_AppendsBothInOrder()
        {
            const string message = "Applied in 1.2 seconds";

            Assert.AreEqual(message, ProfileApplyFormatter.AppendApplySummaries(message, string.Empty, null));
            Assert.AreEqual(
                $"{message} — Advanced Color, Audio failed to apply",
                ProfileApplyFormatter.AppendApplySummaries(message, "Advanced Color, Audio", string.Empty));
            Assert.AreEqual(
                $"{message} — DPI failed to apply — Microphone not connected, skipped",
                ProfileApplyFormatter.AppendApplySummaries(message, "DPI", "Microphone not connected, skipped"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetApplySourceLabel_FirstPartyExternalSources_AreDistinct()
        {
            Assert.AreEqual("Applied from desktop context menu", ProfileApplyFormatter.GetApplySourceLabel(ApplySource.DesktopContextMenu));
            Assert.AreEqual("Applied from Start menu", ProfileApplyFormatter.GetApplySourceLabel(ApplySource.StartMenuShortcut));
            Assert.AreEqual("Applied via CLI", ProfileApplyFormatter.GetApplySourceLabel(ApplySource.CommandLine));
            Assert.AreEqual("Applied by Quick Switch", ProfileApplyFormatter.GetApplySourceLabel(ApplySource.QuickSwitch));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetApplyWarningSummary_CurrentProfilePersistenceFailure_ReportsSecondaryWarning()
        {
            var result = new ProfileApplyResult
            {
                DpiChanged = true,
                AudioSuccess = true,
                CurrentProfilePersisted = false
            };

            Assert.AreEqual("Current Profile Marker", ProfileApplyFormatter.GetApplyWarningSummary(result));
        }
    }
}
