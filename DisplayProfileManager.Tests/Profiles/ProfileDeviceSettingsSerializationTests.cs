using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

using DisplayProfileManager.Pointer.Models;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Profiles.Persistence;

namespace DisplayProfileManager.Tests.Profiles
{
    [TestClass]
    public class ProfileDeviceSettingsSerializationTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("{\"name\":\"Profile\"}")]
        [DataRow("{\"name\":\"Profile\",\"mouseSettings\":null}")]
        [DataRow("{\"name\":\"Profile\",\"mouseSettings\":\"invalid\"}")]
        [DataRow("{\"name\":\"Profile\",\"mouseSettings\":[1]}")]
        public void DeserializeProfile_MissingOrInvalidMouseSettings_LoadsDisabledDefaults(string json)
        {
            var profile = ProfileSerializer.DeserializeProfile(json);

            AssertDisabledMouseDefaults(profile.MouseSettings);
        }

        private static void AssertDisabledMouseDefaults(MouseSetting mouse)
        {
            Assert.IsNotNull(mouse);
            Assert.IsFalse(mouse.Enabled);
            Assert.IsFalse(mouse.ApplySwapButtons);
            Assert.IsFalse(mouse.ApplyDoubleClickTime);
            Assert.IsFalse(mouse.ApplyPointerSpeed);
            Assert.IsFalse(mouse.ApplyPointerPrecision);
            Assert.IsFalse(mouse.ApplyMouseTrails);
            Assert.IsFalse(mouse.ApplyVerticalScroll);
            Assert.IsFalse(mouse.ApplyHorizontalScroll);
            Assert.IsFalse(mouse.AppliesAny());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SerializeProfile_DeviceSettings_RoundTrip()
        {
            var source = new Profile("Profile")
            {
                MouseSettings = new MouseSetting
                {
                    Enabled = true,
                    ApplySwapButtons = true,
                    SwapButtons = true,
                    ApplyDoubleClickTime = true,
                    DoubleClickTime = 350,
                    ApplyPointerSpeed = true,
                    PointerSpeed = 2,
                    ApplyPointerPrecision = true,
                    EnhancePointerPrecision = false,
                    ApplyMouseTrails = true,
                    MouseTrails = 5,
                    ApplyVerticalScroll = true,
                    VerticalScrollLines = 1
                }
            };

            string json = ProfileSerializer.SerializeProfile(source);
            var loaded = ProfileSerializer.DeserializeProfile(json);

            Assert.AreEqual(2, loaded.MouseSettings.PointerSpeed);
            Assert.IsFalse(loaded.MouseSettings.EnhancePointerPrecision);
            Assert.AreEqual(1, loaded.MouseSettings.VerticalScrollLines);
            Assert.IsFalse(loaded.MouseSettings.ApplyHorizontalScroll);
            Assert.IsTrue(loaded.MouseSettings.SwapButtons);
            Assert.IsTrue(loaded.MouseSettings.ApplyDoubleClickTime);
            Assert.AreEqual(350, loaded.MouseSettings.DoubleClickTime);
            Assert.IsTrue(loaded.MouseSettings.ApplyMouseTrails);
            Assert.AreEqual(5, loaded.MouseSettings.MouseTrails);

            var mouseJson = JObject.Parse(json)["mouseSettings"];
            Assert.AreEqual(350, (int)mouseJson["doubleClickTime"]);
            Assert.AreEqual(5, (int)mouseJson["mouseTrails"]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SerializeProfile_MouseSettings_AreSavedByButtonsPointerAndWheel()
        {
            string json = ProfileSerializer.SerializeProfile(new Profile("Profile") { MouseSettings = new MouseSetting() });

            CollectionAssert.AreEqual(
                new[]
                {
                    "enabled",
                    "applySwapButtons", "swapButtons",
                    "applyDoubleClickTime", "doubleClickTime",
                    "applyPointerSpeed", "pointerSpeed",
                    "applyPointerPrecision", "enhancePointerPrecision",
                    "applyMouseTrails", "mouseTrails",
                    "applyVerticalScroll", "verticalScrollLines",
                    "applyHorizontalScroll", "horizontalScrollChars"
                },
                ((JObject)JObject.Parse(json)["mouseSettings"]).Properties().Select(p => p.Name).ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MouseSetting_NewSettings_DefaultToUncheckedAndCount()
        {
            var defaults = new MouseSetting();
            Assert.IsFalse(defaults.AppliesAny());
            Assert.AreEqual(500, defaults.DoubleClickTime);
            Assert.AreEqual(0, defaults.MouseTrails);

            Assert.IsTrue(new MouseSetting { ApplyDoubleClickTime = true }.AppliesAny());
            Assert.IsTrue(new MouseSetting { ApplyMouseTrails = true }.AppliesAny());

            var clone = new MouseSetting { ApplyMouseTrails = true, MouseTrails = 4, DoubleClickTime = 700 }.Clone();
            Assert.AreEqual(4, clone.MouseTrails);
            Assert.AreEqual(700, clone.DoubleClickTime);

            var text = new MouseSetting { ApplyDoubleClickTime = true, DoubleClickTime = 700, ApplyMouseTrails = true, MouseTrails = 0 }.ToString();
            StringAssert.Contains(text, "Double-Click Speed: 700 ms");
            StringAssert.Contains(text, "Mouse Trails: Off");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MouseSettingSummary_FollowsEditorOrder()
        {
            var settings = new MouseSetting
            {
                ApplySwapButtons = true,
                SwapButtons = false,
                ApplyDoubleClickTime = true,
                DoubleClickTime = 500,
                ApplyPointerSpeed = true,
                PointerSpeed = 8,
                ApplyPointerPrecision = true,
                EnhancePointerPrecision = false,
                ApplyMouseTrails = true,
                MouseTrails = 0,
                ApplyVerticalScroll = true,
                VerticalScrollLines = 5,
                ApplyHorizontalScroll = true,
                HorizontalScrollChars = 3
            };

            Assert.AreEqual(
                "Pointer Speed: 8, Vertical Scroll: 5 lines, Horizontal Scroll: 3 characters, Double-Click Speed: 500 ms, Pointer Precision: Off, Primary Button: Left, Mouse Trails: Off",
                settings.ToString());
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0, 0)]
        [DataRow(1, 0)]
        [DataRow(-3, 0)]
        [DataRow(2, 2)]
        [DataRow(7, 7)]
        [DataRow(16, 16)]
        [DataRow(40, 16)]
        public void NormalizeMouseTrails_BoundaryValues_MapsOffAndClamps(int input, int expected) => Assert.AreEqual(expected, MouseSetting.NormalizeMouseTrails(input));

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0, 200)]
        [DataRow(200, 200)]
        [DataRow(500, 500)]
        [DataRow(900, 900)]
        [DataRow(5000, 900)]
        public void ClampDoubleClickTime_BoundaryValues_KeepsControlPanelRange(int input, int expected) => Assert.AreEqual(expected, MouseSetting.ClampDoubleClickTime(input));

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_CoercibleInvalidMouseFieldTypes_RecoversDisabledDefaults()
        {
            var stringEnabled = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":\"true\",\"applyPointerSpeed\":true,\"pointerSpeed\":10}}");
            var stringSpeed = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":\"10\"}}");
            var floatSpeed = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":10.5}}");
            var numericBool = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerPrecision\":true,\"enhancePointerPrecision\":1}}");

            AssertDisabledMouseDefaults(stringEnabled?.MouseSettings);
            AssertDisabledMouseDefaults(stringSpeed?.MouseSettings);
            AssertDisabledMouseDefaults(floatSpeed?.MouseSettings);
            AssertDisabledMouseDefaults(numericBool?.MouseSettings);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MouseApplyFlagMissingValue_RecoversDisabledDefaults()
        {
            var missingSwap = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applySwapButtons\":true}}");
            var missingDoubleClick = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyDoubleClickTime\":true}}");
            var missingSpeed = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true}}");
            var missingPrecision = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerPrecision\":true}}");
            var missingTrails = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyMouseTrails\":true}}");
            var missingVertical = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyVerticalScroll\":true}}");
            var missingHorizontal = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyHorizontalScroll\":true}}");

            AssertDisabledMouseDefaults(missingSwap?.MouseSettings);
            AssertDisabledMouseDefaults(missingDoubleClick?.MouseSettings);
            AssertDisabledMouseDefaults(missingSpeed?.MouseSettings);
            AssertDisabledMouseDefaults(missingPrecision?.MouseSettings);
            AssertDisabledMouseDefaults(missingTrails?.MouseSettings);
            AssertDisabledMouseDefaults(missingVertical?.MouseSettings);
            AssertDisabledMouseDefaults(missingHorizontal?.MouseSettings);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MouseOutOfRangeValues_RecoversDisabledDefaults()
        {
            var highSpeed = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":999}}");
            var zeroSpeed = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":0}}");
            var zeroScroll = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyVerticalScroll\":true,\"verticalScrollLines\":0}}");
            var highHorizontal = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyHorizontalScroll\":true,\"horizontalScrollChars\":101}}");
            var lowDoubleClick = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyDoubleClickTime\":true,\"doubleClickTime\":199}}");
            var highTrails = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyMouseTrails\":true,\"mouseTrails\":17}}");
            var negativeTrails = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyMouseTrails\":true,\"mouseTrails\":-1}}");

            AssertDisabledMouseDefaults(highSpeed?.MouseSettings);
            AssertDisabledMouseDefaults(zeroSpeed?.MouseSettings);
            AssertDisabledMouseDefaults(zeroScroll?.MouseSettings);
            AssertDisabledMouseDefaults(highHorizontal?.MouseSettings);
            AssertDisabledMouseDefaults(lowDoubleClick?.MouseSettings);
            AssertDisabledMouseDefaults(highTrails?.MouseSettings);
            AssertDisabledMouseDefaults(negativeTrails?.MouseSettings);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MouseOversizedIntegerValues_RecoversDisabledDefaults()
        {
            var oversizedPositive = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":99999999999999999999999999999}}");
            var oversizedNegative = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyDoubleClickTime\":true,\"doubleClickTime\":-99999999999999999999999999999}}");

            AssertDisabledMouseDefaults(oversizedPositive?.MouseSettings);
            AssertDisabledMouseDefaults(oversizedNegative?.MouseSettings);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MouseNullFieldValues_RecoversDisabledDefaults()
        {
            var nullSpeed = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":null}}");
            var nullEnabled = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":null}}");

            AssertDisabledMouseDefaults(nullSpeed?.MouseSettings);
            AssertDisabledMouseDefaults(nullEnabled?.MouseSettings);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MouseLegacyTrailOne_NormalizesToOff()
        {
            var profile = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyMouseTrails\":true,\"mouseTrails\":1}}");

            Assert.IsNotNull(profile?.MouseSettings);
            Assert.IsTrue(profile.MouseSettings.Enabled);
            Assert.IsTrue(profile.MouseSettings.ApplyMouseTrails);
            Assert.AreEqual(0, profile.MouseSettings.MouseTrails);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MouseCaseAliasesAndDuplicates_ValidatesAndRejectsAmbiguous()
        {
            var invalidAlias = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"MouseSettings\":{\"Enabled\":true,\"ApplyPointerSpeed\":true,\"PointerSpeed\":999}}");
            var validAlias = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"MouseSettings\":{\"Enabled\":true,\"ApplyPointerSpeed\":true,\"PointerSpeed\":12}}");
            var duplicateRoot = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":false},\"MouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":12}}");
            var duplicateField = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":10,\"PointerSpeed\":12}}");

            AssertDisabledMouseDefaults(invalidAlias?.MouseSettings);
            Assert.IsNotNull(validAlias?.MouseSettings);
            Assert.IsTrue(validAlias.MouseSettings.Enabled);
            Assert.IsTrue(validAlias.MouseSettings.ApplyPointerSpeed);
            Assert.AreEqual(12, validAlias.MouseSettings.PointerSpeed);
            AssertDisabledMouseDefaults(duplicateRoot?.MouseSettings);
            AssertDisabledMouseDefaults(duplicateField?.MouseSettings);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_ExactDuplicateMouseKeys_RecoversDisabledDefaults()
        {
            var rootDisabledFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":false},\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":15}}");
            var rootEnabledFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":15},\"mouseSettings\":{\"enabled\":false}}");
            var enabledFalseFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":false,\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":15}}");
            var enabledTrueFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"enabled\":false,\"applyPointerSpeed\":true,\"pointerSpeed\":15}}");
            var applyFalseFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":false,\"applyPointerSpeed\":true,\"pointerSpeed\":15}}");
            var applyTrueFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"applyPointerSpeed\":false,\"pointerSpeed\":15}}");
            var valueInvalidFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":999,\"pointerSpeed\":15}}");
            var valueValidFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":15,\"pointerSpeed\":999}}");

            AssertDisabledMouseDefaults(rootDisabledFirst?.MouseSettings);
            AssertDisabledMouseDefaults(rootEnabledFirst?.MouseSettings);
            AssertDisabledMouseDefaults(enabledFalseFirst?.MouseSettings);
            AssertDisabledMouseDefaults(enabledTrueFirst?.MouseSettings);
            AssertDisabledMouseDefaults(applyFalseFirst?.MouseSettings);
            AssertDisabledMouseDefaults(applyTrueFirst?.MouseSettings);
            AssertDisabledMouseDefaults(valueInvalidFirst?.MouseSettings);
            AssertDisabledMouseDefaults(valueValidFirst?.MouseSettings);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_CommentBeforeMouseSettings_StillDetectsDuplicatesAndIgnoresNestedKeys()
        {
            var duplicateWithComment = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":/*c*/{\"enabled\":false,\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":15}}");
            var nestedWithComment = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"mouseSettings\":{\"extra\":/*c*/{\"pointerSpeed\":1},\"enabled\":true,\"applyPointerSpeed\":true,\"pointerSpeed\":12}}");

            AssertDisabledMouseDefaults(duplicateWithComment?.MouseSettings);
            Assert.IsNotNull(nestedWithComment?.MouseSettings);
            Assert.IsTrue(nestedWithComment.MouseSettings.Enabled);
            Assert.IsTrue(nestedWithComment.MouseSettings.ApplyPointerSpeed);
            Assert.AreEqual(12, nestedWithComment.MouseSettings.PointerSpeed);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CreateWorkingCopy_DeviceSettings_AreIndependentCopies()
        {
            var source = new Profile("Profile")
            {
                MouseSettings = new MouseSetting { Enabled = true, ApplyPointerSpeed = true, PointerSpeed = 1 }
            };

            var copy = ProfileDraftFactory.CreateWorkingCopy(source);
            copy.MouseSettings.PointerSpeed = 2;

            Assert.AreEqual(1, source.MouseSettings.PointerSpeed);
            Assert.IsTrue(copy.MouseSettings.ApplyPointerSpeed);
        }
    }
}
