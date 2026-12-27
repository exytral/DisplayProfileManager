using System.Threading;
using System.Windows.Controls;
using DisplayProfileManager.UI.Windows;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class MouseSliderTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(14.0, 14)]
        [DataRow(14.4, 14)]
        [DataRow(14.5, 15)]
        [DataRow(504.6, 505)]
        public void SliderInt_RoundsToTheShownValue(double value, int expected)
        {
            int actual = 0;
            var thread = new Thread(() =>
            {
                var slider = new Slider { Minimum = 1, Maximum = 900, Value = value };
                actual = ProfileEditWindow.SliderInt(slider);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.AreEqual(expected, actual);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("500", 500)]
        [DataRow("3", 200)]
        [DataRow("999", 900)]
        [DataRow("", 450)]
        [DataRow("0", 200)]
        [DataRow("1000", 900)]
        [DataRow("0000500", 500)]
        [DataRow("99999999999999", 900)]
        [DataRow("\u0663\u0663\u0663", 450)]
        [DataRow("5a", 450)]
        public void CommittedMouseNumber_ClampsTypedValueOrKeepsCurrent(string text, int expected) => Assert.AreEqual(expected, ProfileEditWindow.CommittedMouseNumber(text, 200, 900, 450));

        [TestMethod]
        [TestCategory("Unit")]
        public void CommittedMouseNumber_ClampsEntryLongerThanTheMaximumToTheMaximum() => Assert.AreEqual(20, ProfileEditWindow.CommittedMouseNumber("100", 1, 20, 10));

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("15", 15)]
        [DataRow("015", 15)]
        [DataRow("+15", null)]
        [DataRow("-5", null)]
        [DataRow(" 15", null)]
        [DataRow("\u0661\u0665", null)]
        [DataRow("25", null)]
        [DataRow("0", null)]
        [DataRow("", null)]
        [DataRow("99999999999", null)]
        public void LiveMouseNumber_MovesTheSliderOnlyForInRangeAsciiDigits(string text, int? expected) => Assert.AreEqual(expected, ProfileEditWindow.LiveMouseNumber(text, 1, 20));

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("123", true)]
        [DataRow("", true)]
        [DataRow("\u0663", false)]
        [DataRow("\uFF15", false)]
        [DataRow("-1", false)]
        public void IsDigitText_AcceptsAsciiDigitsOnly(string text, bool expected) => Assert.AreEqual(expected, ProfileEditWindow.IsDigitText(text));
    }
}
