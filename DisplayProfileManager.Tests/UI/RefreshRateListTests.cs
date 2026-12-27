using System.Collections.Generic;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.UI.Controls;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class RefreshRateListTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(new[] { 144, 60 }, 60, "144Hz ★|60Hz", 1)]
        [DataRow(new[] { 144, 60 }, 144, "144Hz ★|60Hz", 0)]
        [DataRow(new[] { 144, 60 }, 75, "75Hz|144Hz ★|60Hz", 0)]
        [DataRow(new int[0], 60, "60Hz", 0)]
        public void BuildRefreshRateItems_AlwaysSelectsTheSavedRate(int[] rates, int current, string expected, int expectedIndex)
        {
            List<string> items = DisplaySettingControl.BuildRefreshRateItems([.. rates], current, out int selected);

            Assert.AreEqual(expected, string.Join("|", items));
            Assert.AreEqual(expectedIndex, selected);
        }
    }
}
