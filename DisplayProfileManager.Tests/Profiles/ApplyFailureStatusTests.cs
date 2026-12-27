using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.UI.Presentation;

namespace DisplayProfileManager.Tests.Profiles
{
    [TestClass]
    public class ApplyFailureStatusTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void CliFailureWithRollback_NamesSourceCauseAndRollback()
        {
            var result = new ProfileApplyResult { DisplayConfigApplied = false, StoppedAtDisplays = true, RollbackSummary = "rolled back to 'Profile B'" };

            Assert.AreEqual(
                "Failed to switch to 'Profile A' via CLI — display layout failed — rolled back to 'Profile B'",
                ProfileApplyFormatter.GetApplyFailureStatus("Profile A", ApplySource.CommandLine, result));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void WindowFailureWithMissingDisplay_SaysNothingChanged()
        {
            var result = new ProfileApplyResult { DisplayConfigApplied = false, StoppedAtDisplays = true, DisplaysNotConnected = ["DISPLAY1"] };

            Assert.AreEqual(
                "Failed to switch to 'Profile A' — DISPLAY1 not connected, nothing changed",
                ProfileApplyFormatter.GetApplyFailureStatus("Profile A", ApplySource.Window, result));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FourMissingDisplays_ShortenOnlyTheDisplayList()
        {
            var result = new ProfileApplyResult
            {
                DisplayConfigApplied = false,
                StoppedAtDisplays = true,
                DisplaysNotConnected = ["DISPLAY1", "DISPLAY2", "DISPLAY3", "DISPLAY4"]
            };

            var variants = ProfileApplyFormatter.GetApplyFailureStatusVariants("Profile A", ApplySource.CommandLine, result);

            CollectionAssert.AreEqual(new[]
            {
                "Failed to switch to 'Profile A' via CLI — DISPLAY1, DISPLAY2, DISPLAY3, DISPLAY4 not connected, nothing changed",
                "Failed to switch to 'Profile A' via CLI — DISPLAY1 and 3 more not connected, nothing changed",
                "Failed to switch to 'Profile A' via CLI — 4 displays not connected, nothing changed",
            }, variants.Select(v => v.Full).ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void OneMissingDisplay_FallsBackToCount()
        {
            var result = new ProfileApplyResult { DisplayConfigApplied = false, StoppedAtDisplays = true, DisplaysNotConnected = ["DISPLAY1"] };

            var variants = ProfileApplyFormatter.GetApplyFailureStatusVariants("Profile A", ApplySource.Window, result);

            Assert.AreEqual(2, variants.Count);
            Assert.AreEqual("Failed to switch to 'Profile A' — 1 display not connected, nothing changed", variants[1].Full);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ErrorDialog_StoppedAtDisplays_SaysRestSkippedAndRollback()
        {
            var result = new ProfileApplyResult { StoppedAtDisplays = true, RollbackSummary = "rolled back to 'Profile B'" };

            string message = ProfileApplyFormatter.GetApplyResultErrorMessage("Profile A", result);

            StringAssert.Contains(message, "the rest of the profile was skipped");
            StringAssert.Contains(message, "After the failure: rolled back to 'Profile B'.");
            Assert.IsFalse(message.Contains("Wallpaper"), "Skipped stages must not be reported as applied.");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ErrorDialog_NotConnected_SaysNothingChanged()
        {
            var result = new ProfileApplyResult { StoppedAtDisplays = true, DisplaysNotConnected = ["DISPLAY1"] };

            Assert.AreEqual(
                "Failed to switch to 'Profile A'.\n\nNot connected: DISPLAY1.\nNothing was changed.",
                ProfileApplyFormatter.GetApplyResultErrorMessage("Profile A", result));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ErrorDialog_LaterStageFailure_KeepsPerSettingList()
        {
            var result = new ProfileApplyResult { DisplayConfigApplied = true, WallpaperSuccess = false };

            StringAssert.Contains(ProfileApplyFormatter.GetApplyResultErrorMessage("Profile A", result), "Wallpaper: False");
        }
    }
}
