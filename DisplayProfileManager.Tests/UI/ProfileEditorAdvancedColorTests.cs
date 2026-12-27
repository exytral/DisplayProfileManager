using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.UI.Controls;
using DisplayProfileManager.UI.Windows;
using DisplayProfileManager.Wallpapers.Models;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class ProfileEditorAdvancedColorTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(WallpaperMode.Slideshow, true, true, true)]
        [DataRow(WallpaperMode.Picture, true, true, false)]
        [DataRow(WallpaperMode.Solid, false, true, false)]
        [DataRow(WallpaperMode.Spotlight, false, false, false)]
        [DataRow(null, false, false, false)]
        public void WallpaperOptions_MatchTheMode(WallpaperMode? mode, bool fitment, bool color, bool slideshow) => Assert.AreEqual((fitment, color, slideshow), ProfileEditWindow.GetWallpaperOptionApplicability(mode));

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void HdrEditorCycle_RestoresTheWcgChoiceAfterHdr(bool wcgBefore)
        {
            var enter = DisplaySettingControl.ResolveHdrWcgEditorState(true, false, wcgBefore, wcgBefore);
            var exit = DisplaySettingControl.ResolveHdrWcgEditorState(false, true, enter.WcgChecked, enter.RememberedWcg);

            Assert.IsTrue(enter.WcgChecked, "WCG shows as checked while HDR is on.");
            Assert.AreEqual(wcgBefore, enter.RememberedWcg);
            Assert.AreEqual(wcgBefore, exit.WcgChecked);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void HdrSave_RemainsCanonicalHdrWithoutPersistentWcgBit()
        {
            var setting = new DisplaySetting
            {
                IsHdrSupported = true,
                IsWcgSupported = true,
            };

            var (isHdrEnabled, isWcgEnabled) = DisplaySettingControl.ResolveAdvancedColorIntentForSave(
                setting,
                hasLiveObservation: true,
                hdrSupported: true,
                wcgSupported: true,
                requestedHdrEnabled: true,
                requestedWcgEnabled: true);

            Assert.IsTrue(isHdrEnabled);
            Assert.IsFalse(isWcgEnabled);
        }
    }
}
