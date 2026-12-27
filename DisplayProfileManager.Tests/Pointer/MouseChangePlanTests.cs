using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Pointer;
using DisplayProfileManager.Pointer.Models;

namespace DisplayProfileManager.Tests.Pointer
{
    [TestClass]
    public class MouseChangePlanTests
    {
        private static MouseSetting Current()
        {
            return new MouseSetting
            {
                SwapButtons = false,
                DoubleClickTime = 500,
                PointerSpeed = 10,
                EnhancePointerPrecision = true,
                MouseTrails = 0,
                VerticalScrollLines = 3,
                HorizontalScrollChars = 3
            };
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Build_OnlyDifferentCheckedValues_AreIncluded()
        {
            var desired = Current();
            desired.ApplyPointerSpeed = true;
            desired.PointerSpeed = 4;
            desired.ApplyVerticalScroll = true;
            desired.ApplyDoubleClickTime = false;
            desired.DoubleClickTime = 700;

            var changes = MouseChangePlan.Build(desired, CurrentSnapshot());

            CollectionAssert.AreEqual(new[] { MouseChange.PointerSpeed }, changes.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Build_OutOfRangeSettings_ComparesClampedAndNormalizedValues()
        {
            var current = CurrentSnapshot();
            current.PointerSpeed = MouseSetting.MaxPointerSpeed;
            current.DoubleClickTime = MouseSetting.MinDoubleClickTime;

            var desired = Current();
            desired.ApplyPointerSpeed = true;
            desired.PointerSpeed = 99;
            desired.ApplyDoubleClickTime = true;
            desired.DoubleClickTime = 50;
            desired.ApplyMouseTrails = true;
            desired.MouseTrails = 1;

            Assert.AreEqual(0, MouseChangePlan.Build(desired, current).Count);
        }

        private static MouseCurrentSnapshot CurrentSnapshot()
        {
            return new MouseCurrentSnapshot
            {
                SwapButtons = false,
                DoubleClickTime = 500,
                PointerSpeed = 10,
                EnhancePointerPrecision = true,
                MouseTrails = 0,
                VerticalScrollLines = 3,
                HorizontalScrollChars = 3
            };
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Build_EveryDifferentValue_ReturnsEveryChange()
        {
            var desired = new MouseSetting
            {
                ApplySwapButtons = true, SwapButtons = true,
                ApplyDoubleClickTime = true, DoubleClickTime = 300,
                ApplyPointerSpeed = true, PointerSpeed = 4,
                ApplyPointerPrecision = true, EnhancePointerPrecision = false,
                ApplyMouseTrails = true, MouseTrails = 5,
                ApplyVerticalScroll = true, VerticalScrollLines = 6,
                ApplyHorizontalScroll = true, HorizontalScrollChars = 6
            };

            Assert.AreEqual(7, MouseChangePlan.Build(desired, CurrentSnapshot()).Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Build_SnapshotValuesAlreadyMatch_ReturnsNoChanges()
        {
            var desired = Current();
            desired.ApplySwapButtons = desired.ApplyDoubleClickTime = true;
            desired.ApplyPointerSpeed = desired.ApplyPointerPrecision = desired.ApplyMouseTrails = true;
            desired.ApplyVerticalScroll = desired.ApplyHorizontalScroll = true;

            Assert.AreEqual(0, MouseChangePlan.Build(desired, CurrentSnapshot()).Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Build_SnapshotScrollPageScrollAndZero_IncludesChanges()
        {
            const uint wheelPageScroll = 0xFFFFFFFFu;
            var current = CurrentSnapshot();
            current.VerticalScrollLines = wheelPageScroll;
            current.HorizontalScrollChars = 0;

            var desired = Current();
            desired.ApplyVerticalScroll = true;
            desired.VerticalScrollLines = MouseSetting.MaxScrollAmount;
            desired.ApplyHorizontalScroll = true;
            desired.HorizontalScrollChars = MouseSetting.MinScrollAmount;

            var changes = MouseChangePlan.Build(desired, current);

            CollectionAssert.AreEqual(new[] { MouseChange.VerticalScroll, MouseChange.HorizontalScroll }, changes.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Build_SnapshotOutOfRangeValues_IncludesChanges()
        {
            var current = CurrentSnapshot();
            current.PointerSpeed = 0;
            current.DoubleClickTime = 1500;
            current.MouseTrails = MouseSetting.MaxMouseTrails + 1;

            var desired = Current();
            desired.ApplyPointerSpeed = true;
            desired.PointerSpeed = MouseSetting.MinPointerSpeed;
            desired.ApplyDoubleClickTime = true;
            desired.DoubleClickTime = MouseSetting.MaxDoubleClickTime;
            desired.ApplyMouseTrails = true;
            desired.MouseTrails = MouseSetting.MaxMouseTrails;

            var changes = MouseChangePlan.Build(desired, current);

            CollectionAssert.AreEqual(new[] { MouseChange.DoubleClickTime, MouseChange.PointerSpeed, MouseChange.MouseTrails }, changes.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Build_SnapshotMouseTrailsZeroAndOne_AreEquivalentOffWhileNegativeTriggersWrite()
        {
            var offSnapshot = CurrentSnapshot();
            offSnapshot.MouseTrails = 1;

            var negativeSnapshot = CurrentSnapshot();
            negativeSnapshot.MouseTrails = -1;

            var desired = Current();
            desired.ApplyMouseTrails = true;
            desired.MouseTrails = 0;

            Assert.AreEqual(0, MouseChangePlan.Build(desired, offSnapshot).Count);
            CollectionAssert.AreEqual(new[] { MouseChange.MouseTrails }, MouseChangePlan.Build(desired, negativeSnapshot).ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Build_SnapshotNullReads_IncludesEveryCheckedChange()
        {
            var desired = Current();
            desired.ApplySwapButtons = desired.ApplyDoubleClickTime = true;
            desired.ApplyPointerSpeed = desired.ApplyPointerPrecision = desired.ApplyMouseTrails = true;
            desired.ApplyVerticalScroll = desired.ApplyHorizontalScroll = true;

            var changes = MouseChangePlan.Build(desired, new MouseCurrentSnapshot());

            Assert.AreEqual(7, changes.Count);
        }
    }
}
