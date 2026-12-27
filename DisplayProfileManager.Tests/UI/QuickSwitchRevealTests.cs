using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.UI.Windows;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class QuickSwitchRevealTests
    {
        private static readonly QuickSwitchWindowBounds _target = new(10, 20, 300, 400);

        [TestMethod]
        [TestCategory("Unit")]
        public void Reveal_StartsOnlyOnce()
        {
            var reveal = new QuickSwitchReveal();
            Assert.IsTrue(reveal.TryStart());
            Assert.IsFalse(reveal.TryStart());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ExactPlacement_ReleasesTheWindow()
        {
            var reveal = Parked();
            Assert.IsTrue(reveal.NeedsCatchUp(true));
            Assert.IsNull(reveal.Complete(_target, _ => true, () => _target));
            Assert.IsTrue(reveal.Released);
            Assert.IsFalse(reveal.NeedsCatchUp(true));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, true, true, true, 0, "final-placement-prerequisite")]
        [DataRow(true, false, true, true, 0, "final-placement-prerequisite")]
        [DataRow(true, true, false, true, 0, "final-placement")]
        [DataRow(true, true, true, false, 0, "final-rect-read")]
        [DataRow(true, true, true, true, 1, "final-rect-mismatch")]
        public void FailedPlacement_NeverReleasesTheWindow(bool parked, bool hasTarget, bool placed, bool read, int offset, string expected)
        {
            var reveal = new QuickSwitchReveal { Parked = parked };
            int attempts = 0;
            bool Place(QuickSwitchWindowBounds bounds)
            {
                attempts++;
                return placed;
            }

            Assert.AreEqual(expected, reveal.Complete(hasTarget ? _target : null, Place, () => read ? _target with { X = _target.X + offset } : null));
            Assert.AreEqual(parked && hasTarget ? 1 : 0, attempts);
            Assert.IsFalse(reveal.Released);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Failure_HidesAReleasedWindowAndIsReportedOnce()
        {
            var reveal = Parked();
            reveal.ShowReturned = true;
            reveal.RequestActivation();
            reveal.Complete(_target, _ => true, () => _target);
            Assert.IsTrue(reveal.TryFail());
            Assert.IsFalse(reveal.TryFail());
            Assert.IsFalse(reveal.Released);
            Assert.IsFalse(reveal.NeedsCatchUp(true));
            Assert.IsFalse(reveal.TryTakeActivation(false));
            Assert.AreEqual("final-placement-prerequisite", reveal.Complete(_target, _ => true, () => _target));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Activation_WaitsForShowAndReleaseAndHappensOncePerRequest()
        {
            var reveal = Parked();
            reveal.RequestActivation();
            reveal.ShowReturned = true;
            Assert.IsFalse(reveal.TryTakeActivation(false));

            reveal.ShowReturned = false;
            reveal.Complete(_target, _ => true, () => _target);
            Assert.IsFalse(reveal.TryTakeActivation(false));

            reveal.ShowReturned = true;
            Assert.IsFalse(reveal.TryTakeActivation(true));
            Assert.IsTrue(reveal.TryTakeActivation(false));
            Assert.IsFalse(reveal.TryTakeActivation(false));

            reveal.RequestActivation();
            Assert.IsTrue(reveal.TryTakeActivation(false));
        }

        private static QuickSwitchReveal Parked() => new() { Parked = true };
    }
}
