using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.UI.Presentation;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class StatusPresenterTests
    {
        private const string Start = "Failed to switch to 'Profile A' via CLI";

        private static readonly StatusText[] _missingDisplays =
        [
            new(Start, "DISPLAY1, DISPLAY2, DISPLAY3, DISPLAY4 not connected, nothing changed"),
            new(Start, "DISPLAY1 and 3 more not connected, nothing changed"),
            new(Start, "4 displays not connected, nothing changed"),
        ];

        private static double Length(string text) => text.Length;

        [TestMethod]
        [TestCategory("Unit")]
        public void FitKeepingEnd_TakesLongestThatFits()
        {
            Assert.AreEqual(_missingDisplays[0].Full, StatusPresenter.FitKeepingEnd(_missingDisplays, 500, Length));
            Assert.AreEqual(_missingDisplays[1].Full, StatusPresenter.FitKeepingEnd(_missingDisplays, _missingDisplays[1].Full.Length, Length));
            Assert.AreEqual(_missingDisplays[2].Full, StatusPresenter.FitKeepingEnd(_missingDisplays, _missingDisplays[2].Full.Length, Length));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FitKeepingEnd_NoneFits_CutsTheStartAndKeepsTheOutcome()
        {
            string fitted = StatusPresenter.FitKeepingEnd(_missingDisplays, 60, Length);

            Assert.IsTrue(fitted.Length <= 60, fitted);
            StringAssert.EndsWith(fitted, "… — 4 displays not connected, nothing changed");
            StringAssert.StartsWith(fitted, "Failed");
            StringAssert.Contains(fitted, "…");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FitKeepingEnd_SeparatorInProfileName_KeepsTheRealOutcome()
        {
            var result = new DisplayProfileManager.Profiles.Models.ProfileApplyResult
            {
                StoppedAtDisplays = true,
                DisplayConfigApplied = false,
                DisplaysNotConnected = ["DISPLAY1", "DISPLAY3"]
            };
            var variants = ProfileApplyFormatter.GetApplyFailureStatusVariants(
                "Profile A — Profile B",
                DisplayProfileManager.Profiles.Models.ApplySource.Window,
                result);

            string fitted = StatusPresenter.FitKeepingEnd(variants, 50, Length);

            StringAssert.EndsWith(fitted, "… — 2 displays not connected, nothing changed");
            Assert.IsFalse(fitted.Contains("Profile B", StringComparison.Ordinal), fitted);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FitKeepingEnd_OnlyOutcomeRoom_DropsTheStart()
        {
            string fitted = StatusPresenter.FitKeepingEnd(_missingDisplays, 10, Length);

            Assert.AreEqual("… — 4 displays not connected, nothing changed", fitted);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ShrinkAndGrow_RefitsTextAndTooltip()
        {
            RunSta(() =>
            {
                var (host, block, status) = Build(2000);
                status.Show(_missingDisplays);
                Layout(host);
                Assert.AreEqual(_missingDisplays[0].Full, block.Text);
                Assert.IsNull(block.ToolTip);

                host.Width = 420;
                Layout(host);
                Assert.AreNotEqual(_missingDisplays[0].Full, block.Text);
                StringAssert.EndsWith(block.Text, "nothing changed");
                Assert.AreEqual(_missingDisplays[0].Full, block.ToolTip);

                host.Width = 2000;
                Layout(host);
                Assert.AreEqual(_missingDisplays[0].Full, block.Text);
                Assert.IsNull(block.ToolTip);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void PlainText_TrimsTheEnd_AndTooltipFollowsTheLatestText()
        {
            RunSta(() =>
            {
                var (host, block, status) = Build(200);
                string longText = new string('x', 400);
                status.Show(longText);
                Layout(host);
                Assert.AreEqual(longText, block.Text, "Plain text is left whole; the ellipsis trims it on screen.");
                Assert.AreEqual(longText, block.ToolTip);

                status.Show("Ready");
                Layout(host);
                Assert.AreEqual("Ready", block.Text);
                Assert.IsNull(block.ToolTip);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Inline_ClearsTooltip_AndLaterResizeLeavesItAlone()
        {
            RunSta(() =>
            {
                var (host, block, status) = Build(300);
                status.Show(_missingDisplays);
                Layout(host);
                Assert.IsNotNull(block.ToolTip);

                var link = new Hyperlink(new Run("New update (2.4.1) is available"));
                status.ShowInline(link);
                host.Width = 250;
                Layout(host);

                Assert.AreSame(link, status.CurrentInline);
                Assert.IsNull(block.ToolTip);

                status.Show("Ready");
                Layout(host);
                Assert.AreEqual("Ready", block.Text);
            });
        }

        private static (Border Host, TextBlock Block, StatusPresenter Status) Build(double width)
        {
            var block = new TextBlock { FontSize = 12 };
            var host = new Border { Width = width, Height = 30, Child = block };
            return (host, block, new StatusPresenter(block));
        }

        private static void Layout(FrameworkElement host)
        {
            host.Measure(new Size(host.Width, host.Height));
            host.Arrange(new Rect(0, 0, host.Width, host.Height));
            host.UpdateLayout();
        }

        private static void RunSta(Action action)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
