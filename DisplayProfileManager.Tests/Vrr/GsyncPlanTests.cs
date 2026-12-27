using System;
using System.Collections.Generic;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Vrr.Models;
using DisplayProfileManager.Vrr.Nvidia;

namespace DisplayProfileManager.Tests.Vrr
{
    [TestClass]
    public class GsyncPlanTests
    {
        private static readonly uint[] _offValues = [0, 4, 0, 0, 0];
        private static readonly uint[] _onValues = [1, 0, 1, 1, 1];

        [TestMethod]
        [TestCategory("Unit")]
        public void Decode_KnownValues_ReturnModes()
        {
            Assert.AreEqual(VrrMode.Off, GsyncPlan.Decode(0));
            Assert.AreEqual(VrrMode.OnFullscreenOnly, GsyncPlan.Decode(1));
            Assert.AreEqual(VrrMode.On, GsyncPlan.Decode(2));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Decode_UnknownValue_ReturnsNull() => Assert.IsNull(GsyncPlan.Decode(9));

        [TestMethod]
        [TestCategory("Unit")]
        public void IsOn_UndefinedMode_ReturnsFalse()
        {
            Assert.IsFalse(GsyncPlan.IsOn((VrrMode)99));
            Assert.IsFalse(GsyncPlan.IsOn((VrrMode)(-1)));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MakeTarget_OffFromOn_ClearsFeatureAndSetsOverride() => CollectionAssert.AreEqual(_offValues, GsyncPlan.MakeTarget(VrrMode.Off, _onValues));

        [TestMethod]
        [TestCategory("Unit")]
        public void MakeTarget_FullscreenOnlyFromOff_EnablesEverySetting() => CollectionAssert.AreEqual(_onValues, GsyncPlan.MakeTarget(VrrMode.OnFullscreenOnly, _offValues));

        [TestMethod]
        [TestCategory("Unit")]
        public void MakeTarget_OnFromFullscreenOnly_KeepsPerFeatureValues()
        {
            uint[] current = [1, 2, 0, 1, 0];

            CollectionAssert.AreEqual(new uint[] { 2, 2, 0, 2, 0 }, GsyncPlan.MakeTarget(VrrMode.On, current));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MakeTarget_OnFromUnknownMode_UsesFullPlan()
        {
            uint[] current = [9, 2, 0, 1, 0];

            CollectionAssert.AreEqual(_onValues, GsyncPlan.MakeTarget(VrrMode.OnFullscreenOnly, current));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MakeTarget_SameMode_MatchesCurrentValues()
        {
            Assert.IsTrue(GsyncPlan.SameValues(_onValues, GsyncPlan.MakeTarget(VrrMode.OnFullscreenOnly, _onValues)));
            Assert.IsTrue(GsyncPlan.SameValues(_offValues, GsyncPlan.MakeTarget(VrrMode.Off, _offValues)));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsOnOffChange_ModePairs_DetectsOnlyOnOffTransitions()
        {
            uint[] windowed = [2, 0, 1, 2, 1];

            Assert.IsTrue(GsyncPlan.IsOnOffChange(_offValues, _onValues));
            Assert.IsTrue(GsyncPlan.IsOnOffChange(windowed, _offValues));
            Assert.IsFalse(GsyncPlan.IsOnOffChange(_onValues, windowed));
            Assert.IsFalse(GsyncPlan.IsOnOffChange(_offValues, _offValues));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MakeTarget_UndefinedMode_ThrowsArgumentOutOfRangeException() => Assert.Throws<ArgumentOutOfRangeException>(() => GsyncPlan.MakeTarget((VrrMode)99, _offValues));

        [TestMethod]
        [TestCategory("Unit")]
        public void IsOnOffChange_UnknownCurrentMode_ReturnsTrueConservatively()
        {
            uint[] unknown = [9, 0, 1, 1, 0];

            Assert.IsTrue(GsyncPlan.IsOnOffChange(unknown, _onValues));
            Assert.IsTrue(GsyncPlan.IsOnOffChange(unknown, _offValues));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SaveGroups_GlobalPlan_CoverEverySettingOnce()
        {
            var seen = new bool[GsyncPlan.SettingCount];
            foreach (var group in GsyncPlan.SaveGroups)
            {
                foreach (int index in group)
                {
                    Assert.IsFalse(seen[index], $"Setting {index} appears twice");
                    seen[index] = true;
                }
            }

            CollectionAssert.DoesNotContain(seen, false);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void HasCapableDisplay_AnyCapableDisplay_ReturnsTrue() => Assert.IsTrue(GsyncPlan.HasCapableDisplay(new List<bool?> { false, true }));

        [TestMethod]
        [TestCategory("Unit")]
        public void HasCapableDisplay_EveryAnswerNo_ReturnsFalse() => Assert.IsFalse(GsyncPlan.HasCapableDisplay(new List<bool?> { false, false }));

        [TestMethod]
        [TestCategory("Unit")]
        public void HasCapableDisplay_NoAnswerFromDriver_FallsBackToCapable()
        {
            Assert.IsTrue(GsyncPlan.HasCapableDisplay(new List<bool?>()));
            Assert.IsTrue(GsyncPlan.HasCapableDisplay(new List<bool?> { null }));
            Assert.IsTrue(GsyncPlan.HasCapableDisplay(new List<bool?> { false, null }));
        }
    }
}
