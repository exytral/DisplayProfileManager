using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Profiles.Persistence;
using DisplayProfileManager.Vrr.Models;

namespace DisplayProfileManager.Tests.Profiles
{
    [TestClass]
    public class ProfileVrrSerializationTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_WithoutVrrSettings_LoadsDisabledDefaults()
        {
            var profile = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\"}");

            Assert.IsNotNull(profile.VrrSettings);
            Assert.IsFalse(profile.VrrSettings.Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SerializeProfile_VrrSettings_RoundTrip()
        {
            var source = new Profile("Profile") { VrrSettings = new VrrSetting { Enabled = true, Mode = VrrMode.OnFullscreenOnly } };

            string json = ProfileSerializer.SerializeProfile(source);
            var loaded = ProfileSerializer.DeserializeProfile(json);

            Assert.AreEqual("OnFullscreenOnly", JObject.Parse(json)["vrrSettings"]["mode"].Value<string>());
            Assert.IsTrue(loaded.VrrSettings.Enabled);
            Assert.AreEqual(VrrMode.OnFullscreenOnly, loaded.VrrSettings.Mode);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("{\"name\":\"Profile\",\"vrrSettings\":\"bad\"}")]
        [DataRow("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":true,\"mode\":\"BogusMode\"}}")]
        public void DeserializeProfile_MalformedVrrSettingsOrMode_RecoversDefaults(string json)
        {
            var profile = ProfileSerializer.DeserializeProfile(json);

            Assert.IsNotNull(profile.VrrSettings);
            Assert.IsFalse(profile.VrrSettings.Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CreateWorkingCopy_VrrSettings_IsIndependentCopy()
        {
            var source = new Profile("Profile") { VrrSettings = new VrrSetting { Enabled = true, Mode = VrrMode.Off } };

            var copy = ProfileDraftFactory.CreateWorkingCopy(source);
            copy.VrrSettings.Mode = VrrMode.On;

            Assert.AreEqual(VrrMode.Off, source.VrrSettings.Mode);
            Assert.IsTrue(copy.VrrSettings.Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_NullVrrSettings_RecoversDisabledNonNullDefaults()
        {
            var profile = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":null}");

            Assert.IsNotNull(profile);
            Assert.IsNotNull(profile.VrrSettings);
            Assert.IsFalse(profile.VrrSettings.Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_NonBooleanVrrEnabled_RecoversDisabledDefaults()
        {
            var stringEnabled = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":\"true\",\"mode\":\"On\"}}");
            var numericEnabled = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":1,\"mode\":\"On\"}}");

            Assert.IsNotNull(stringEnabled?.VrrSettings);
            Assert.IsFalse(stringEnabled.VrrSettings.Enabled);
            Assert.IsNotNull(numericEnabled?.VrrSettings);
            Assert.IsFalse(numericEnabled.VrrSettings.Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("1")]
        [DataRow("999")]
        [DataRow("null")]
        public void DeserializeProfile_NonStringVrrMode_RecoversDisabledDefaults(string mode)
        {
            var profile = ProfileSerializer.DeserializeProfile($$$"""{"name":"Profile","vrrSettings":{"enabled":true,"mode":{{{mode}}}}}""");

            Assert.IsNotNull(profile.VrrSettings);
            Assert.IsFalse(profile.VrrSettings.Enabled);
            Assert.AreEqual(VrrMode.On, profile.VrrSettings.Mode);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_VrrEnabledWithoutMode_RecoversDisabledDefaults()
        {
            var profile = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":true}}");

            Assert.IsNotNull(profile?.VrrSettings);
            Assert.IsFalse(profile.VrrSettings.Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_QuotedNumericVrrMode_RecoversDisabledDefaults()
        {
            var zeroMode = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":true,\"mode\":\"0\"}}");
            var oneMode = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":true,\"mode\":\"1\"}}");

            Assert.IsNotNull(zeroMode?.VrrSettings);
            Assert.IsFalse(zeroMode.VrrSettings.Enabled);
            Assert.IsNotNull(oneMode?.VrrSettings);
            Assert.IsFalse(oneMode.VrrSettings.Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_VrrCaseAliases_ValidatesMalformedAndLoadsValid()
        {
            var missingMode = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"VrrSettings\":{\"Enabled\":true}}");
            var numericMode = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"VrrSettings\":{\"Enabled\":true,\"Mode\":1}}");
            var validAlias = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"VrrSettings\":{\"Enabled\":true,\"Mode\":\"OnFullscreenOnly\"}}");

            Assert.IsNotNull(missingMode?.VrrSettings);
            Assert.IsFalse(missingMode.VrrSettings.Enabled);
            Assert.IsNotNull(numericMode?.VrrSettings);
            Assert.IsFalse(numericMode.VrrSettings.Enabled);
            Assert.IsNotNull(validAlias?.VrrSettings);
            Assert.IsTrue(validAlias.VrrSettings.Enabled);
            Assert.AreEqual(VrrMode.OnFullscreenOnly, validAlias.VrrSettings.Mode);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_DuplicateVrrCaseAliases_RecoversDisabledDefaults()
        {
            var duplicateRoot = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":false,\"mode\":\"Off\"},\"VrrSettings\":{\"enabled\":true,\"mode\":\"On\"}}");
            var duplicateEnabled = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":false,\"Enabled\":true,\"mode\":\"On\"}}");
            var duplicateMode = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":true,\"mode\":\"Off\",\"Mode\":\"On\"}}");

            Assert.IsNotNull(duplicateRoot?.VrrSettings);
            Assert.IsFalse(duplicateRoot.VrrSettings.Enabled);
            Assert.IsNotNull(duplicateEnabled?.VrrSettings);
            Assert.IsFalse(duplicateEnabled.VrrSettings.Enabled);
            Assert.IsNotNull(duplicateMode?.VrrSettings);
            Assert.IsFalse(duplicateMode.VrrSettings.Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_ExactDuplicateVrrKeys_RecoversDisabledDefaults()
        {
            var rootDisabledFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":false},\"vrrSettings\":{\"enabled\":true,\"mode\":\"On\"}}");
            var rootEnabledFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":true,\"mode\":\"On\"},\"vrrSettings\":{\"enabled\":false}}");
            var enabledFalseFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":false,\"enabled\":true,\"mode\":\"On\"}}");
            var enabledTrueFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":true,\"enabled\":false,\"mode\":\"On\"}}");
            var modeOffFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":true,\"mode\":\"Off\",\"mode\":\"On\"}}");
            var modeOnFirst = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"enabled\":true,\"mode\":\"On\",\"mode\":\"Off\"}}");

            Assert.IsFalse(rootDisabledFirst?.VrrSettings?.Enabled ?? true);
            Assert.IsFalse(rootEnabledFirst?.VrrSettings?.Enabled ?? true);
            Assert.IsFalse(enabledFalseFirst?.VrrSettings?.Enabled ?? true);
            Assert.IsFalse(enabledTrueFirst?.VrrSettings?.Enabled ?? true);
            Assert.IsFalse(modeOffFirst?.VrrSettings?.Enabled ?? true);
            Assert.IsFalse(modeOnFirst?.VrrSettings?.Enabled ?? true);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_CommentBeforeVrrSettings_StillDetectsDuplicatesAndIgnoresNestedKeys()
        {
            var duplicateWithComment = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":/*c*/{\"enabled\":false,\"enabled\":true,\"mode\":\"On\"}}");
            var nestedWithComment = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"vrrSettings\":{\"extra\":/*c*/{\"mode\":\"Off\"},\"enabled\":true,\"mode\":\"On\"}}");

            Assert.IsFalse(duplicateWithComment?.VrrSettings?.Enabled ?? true);
            Assert.IsNotNull(nestedWithComment?.VrrSettings);
            Assert.IsTrue(nestedWithComment.VrrSettings.Enabled);
            Assert.AreEqual(VrrMode.On, nestedWithComment.VrrSettings.Mode);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_DisplayFreeSyncField_PreservesValidValueAndDropsInvalidOnSave()
        {
            const string json = "{\"name\":\"Profile\",\"schemaVersion\":6,\"displaySettings\":[{\"readableDeviceName\":\"DISPLAY1\",\"width\":2560,\"height\":1440,\"frequency\":144,\"isHdrEnabled\":true,\"isFreeSyncEnabled\":true},{\"readableDeviceName\":\"DISPLAY2\",\"width\":1920,\"height\":1080,\"frequency\":60,\"isFreeSyncEnabled\":\"invalid\"}]}";

            var profile = ProfileSerializer.DeserializeProfile(json);
            string savedJson = ProfileSerializer.SerializeProfile(profile);
            var savedDisplays = (JArray)JObject.Parse(savedJson)["displaySettings"];

            Assert.IsNotNull(profile);
            Assert.AreEqual(6, profile.SchemaVersion);
            Assert.AreEqual(2, profile.DisplaySettings.Count);
            Assert.AreEqual("DISPLAY1", profile.DisplaySettings[0].ReadableDeviceName);
            Assert.AreEqual(2560, profile.DisplaySettings[0].Width);
            Assert.AreEqual(1440, profile.DisplaySettings[0].Height);
            Assert.AreEqual(144, profile.DisplaySettings[0].Frequency);
            Assert.IsTrue(profile.DisplaySettings[0].IsHdrEnabled);
            Assert.AreEqual("DISPLAY2", profile.DisplaySettings[1].ReadableDeviceName);
            Assert.AreEqual(1920, profile.DisplaySettings[1].Width);
            Assert.AreEqual(true, profile.DisplaySettings[0].IsFreeSyncEnabled);
            Assert.AreEqual(true, savedDisplays[0]["isFreeSyncEnabled"].Value<bool>());
            Assert.IsNull(profile.DisplaySettings[1].IsFreeSyncEnabled);
            Assert.IsNull(savedDisplays[1]["isFreeSyncEnabled"]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SerializeProfile_DisplayVrrModelAllow_RoundTripAndDefaultOmission()
        {
            var source = new Profile("Profile")
            {
                DisplaySettings =
                [
                    new DisplaySetting { ReadableDeviceName = "DISPLAY1", VrrModelAllow = VrrModelAllow.Allow },
                    new DisplaySetting { ReadableDeviceName = "DISPLAY2", VrrModelAllow = VrrModelAllow.Disallow },
                    new DisplaySetting { ReadableDeviceName = "DISPLAY3", VrrModelAllow = VrrModelAllow.DontChange }
                ]
            };

            string json = ProfileSerializer.SerializeProfile(source);
            var loaded = ProfileSerializer.DeserializeProfile(json);
            var savedDisplays = (JArray)JObject.Parse(json)["displaySettings"];

            Assert.AreEqual("Allow", savedDisplays[0]["vrrModelAllow"].Value<string>());
            Assert.AreEqual("Disallow", savedDisplays[1]["vrrModelAllow"].Value<string>());
            Assert.IsNull(savedDisplays[2]["vrrModelAllow"]);
            Assert.AreEqual(VrrModelAllow.Allow, loaded.DisplaySettings[0].VrrModelAllow);
            Assert.AreEqual(VrrModelAllow.Disallow, loaded.DisplaySettings[1].VrrModelAllow);
            Assert.AreEqual(VrrModelAllow.DontChange, loaded.DisplaySettings[2].VrrModelAllow);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedDisplayVrrModelAllow_RecoversToDontChangeWithoutDroppingDisplay()
        {
            const string json = "{\"name\":\"Profile\",\"schemaVersion\":6,\"displaySettings\":[{\"readableDeviceName\":\"DISPLAY1\",\"width\":2560,\"vrrModelAllow\":\"Bogus\"},{\"readableDeviceName\":\"DISPLAY2\",\"width\":1920,\"vrrModelAllow\":1},{\"readableDeviceName\":\"DISPLAY3\",\"width\":1280,\"vrrModelAllow\":null},{\"readableDeviceName\":\"DISPLAY4\",\"width\":1024,\"vrrModelAllow\":\"Allow\",\"VrrModelAllow\":\"Disallow\"}]}";

            var profile = ProfileSerializer.DeserializeProfile(json);

            Assert.IsNotNull(profile);
            Assert.AreEqual(4, profile.DisplaySettings.Count);
            Assert.AreEqual(VrrModelAllow.DontChange, profile.DisplaySettings[0].VrrModelAllow);
            Assert.AreEqual(VrrModelAllow.DontChange, profile.DisplaySettings[1].VrrModelAllow);
            Assert.AreEqual(VrrModelAllow.DontChange, profile.DisplaySettings[2].VrrModelAllow);
            Assert.AreEqual(VrrModelAllow.DontChange, profile.DisplaySettings[3].VrrModelAllow);
            Assert.AreEqual(2560, profile.DisplaySettings[0].Width);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_DisplayModelAllowAliasesAndExactDuplicates_RecoversOnlyMalformedChoices()
        {
            const string json = "{\"name\":\"Profile\",\"schemaVersion\":6,\"DisplaySettings\":[{\"vrrModelAllow\":1},{\"vrrModelAllow\":\"Allow\",\"vrrModelAllow\":\"Disallow\"},{\"VrrModelAllow\":\"Allow\"}]}";

            var profile = ProfileSerializer.DeserializeProfile(json);

            Assert.AreEqual(3, profile.DisplaySettings.Count);
            Assert.AreEqual(VrrModelAllow.DontChange, profile.DisplaySettings[0].VrrModelAllow);
            Assert.AreEqual(VrrModelAllow.DontChange, profile.DisplaySettings[1].VrrModelAllow);
            Assert.AreEqual(VrrModelAllow.Allow, profile.DisplaySettings[2].VrrModelAllow);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CreateWorkingCopyAndDuplicate_DisplayVrrModelAllow_PreservesAndIsolates()
        {
            var source = new Profile("Profile")
            {
                DisplaySettings = [new DisplaySetting { ReadableDeviceName = "DISPLAY1", VrrModelAllow = VrrModelAllow.Disallow }]
            };

            var workingCopy = ProfileDraftFactory.CreateWorkingCopy(source);
            workingCopy.DisplaySettings[0].VrrModelAllow = VrrModelAllow.Allow;
            var duplicate = new ProfileDraftFactory().DuplicateProfile(source, [source]);

            Assert.AreEqual(VrrModelAllow.Disallow, source.DisplaySettings[0].VrrModelAllow);
            Assert.AreEqual(VrrModelAllow.Allow, workingCopy.DisplaySettings[0].VrrModelAllow);
            Assert.AreEqual(VrrModelAllow.Disallow, duplicate.DisplaySettings[0].VrrModelAllow);
        }
    }
}
