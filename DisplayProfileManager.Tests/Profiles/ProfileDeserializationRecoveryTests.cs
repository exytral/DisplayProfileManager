using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Profiles.Persistence;

namespace DisplayProfileManager.Tests.Profiles
{
    [TestClass]
    public class ProfileDeserializationRecoveryTests
    {
        private static Profile Deserialize(string json) => ProfileSerializer.DeserializeProfile(json);

        // Small, independent sections self-heal to their default

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedWallpaperSettings_FallsBackToDefaultAndProfileStillLoads()
        {
            var json = @"{
                ""name"": ""Profile"",
                ""wallpaperSettings"": ""not-an-object""
            }";

            var profile = Deserialize(json);

            Assert.IsNotNull(profile);
            Assert.IsNull(profile.WallpaperSettings);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedAudioSettings_FallsBackToDefaultAndProfileStillLoads()
        {
            var json = @"{
                ""name"": ""Profile"",
                ""audioSettings"": ""not-an-object""
            }";

            var profile = Deserialize(json);

            Assert.IsNotNull(profile);
            Assert.IsNotNull(profile.AudioSettings);
            Assert.IsFalse(profile.AudioSettings.HasPlaybackDevice());
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(6, "", "audioSettings")]
        [DataRow(7, "", "audioSettings")]
        [DataRow(7, @", ""playbackHardwareId"": null, ""captureHardwareId"": null", "audioSettings")]
        [DataRow(7, @", ""playbackHardwareId"": { ""a"": 1 }, ""CaptureHardwareId"": [ 2 ]", "audioSettings")]
        [DataRow(6, @", ""playbackHardwareId"": 5, ""captureHardwareId"": true", "audioSettings")]
        [DataRow(7, @", ""playbackHardwareId"": { ""a"": 1 }, ""captureHardwareId"": [ 2 ]", "AudioSettings")]
        [DataRow(7, @", ""playbackContainerId"": 5, ""captureContainerId"": [ 2 ]", "audioSettings")]
        public void DeserializeProfile_HardwareIdsMissingOrInvalid_KeepsTheSavedDevices(int schema, string hardwareIds, string section)
        {
            var json = $@"{{
                ""schemaVersion"": {schema},
                ""name"": ""Profile"",
                ""{section}"": {{
                    ""enabled"": true, ""applyPlaybackDevice"": true,
                    ""defaultPlaybackDeviceId"": ""{{speakers}}"", ""playbackDeviceName"": ""Speakers"",
                    ""defaultCaptureDeviceId"": ""{{mic}}"", ""captureDeviceName"": ""Microphone""{hardwareIds}
                }}
            }}";

            var audio = Deserialize(json).AudioSettings;

            Assert.IsTrue(audio.Enabled);
            Assert.IsTrue(audio.ApplyPlaybackDevice);
            Assert.AreEqual(("{speakers}", "Speakers", ""), (audio.DefaultPlaybackDeviceId, audio.PlaybackDeviceName, audio.PlaybackHardwareId));
            Assert.AreEqual(("{mic}", "Microphone", ""), (audio.DefaultCaptureDeviceId, audio.CaptureDeviceName, audio.CaptureHardwareId));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_TwoAudioSections_InvalidHardwareIdsDoNotBlockLoading()
        {
            var json = @"{
                ""schemaVersion"": 7,
                ""name"": ""Profile"",
                ""audioSettings"": { ""defaultPlaybackDeviceId"": ""{speakers}"", ""playbackHardwareId"": 5 },
                ""AudioSettings"": { ""defaultPlaybackDeviceId"": ""{speakers}"", ""captureHardwareId"": [ 2 ] }
            }";

            Assert.AreEqual("{speakers}", Deserialize(json).AudioSettings.DefaultPlaybackDeviceId);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void HardwareIds_SaveLoadAndCopies_Survive()
        {
            var profile = new Profile { Name = "Profile", SchemaVersion = ProfileSerializer.CurrentSchemaVersion };
            profile.AudioSettings.PlaybackHardwareId = @"USB\VID_1111&PID_2222";
            profile.AudioSettings.CaptureHardwareId = @"USB\VID_1001&PID_1002&MI_00";
            profile.AudioSettings.PlaybackContainerId = "10010000-0000-0000-0000-000000000001";
            profile.AudioSettings.CaptureContainerId = "10010000-0000-0000-0000-000000000002";

            var loaded = Deserialize(ProfileSerializer.SerializeProfile(profile));
            var duplicate = new ProfileDraftFactory().DuplicateProfile(loaded, [loaded]);

            foreach (var audio in new[] { loaded.AudioSettings, duplicate.AudioSettings, ProfileDraftFactory.CreateWorkingCopy(loaded).AudioSettings })
            {
                Assert.AreEqual(@"USB\VID_1111&PID_2222", audio.PlaybackHardwareId);
                Assert.AreEqual(@"USB\VID_1001&PID_1002&MI_00", audio.CaptureHardwareId);
                Assert.AreEqual("10010000-0000-0000-0000-000000000001", audio.PlaybackContainerId);
                Assert.AreEqual("10010000-0000-0000-0000-000000000002", audio.CaptureContainerId);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedHotkeyConfig_FallsBackToDefaultAndProfileStillLoads()
        {
            var json = @"{
                ""name"": ""Profile"",
                ""hotkeyConfig"": ""not-an-object""
            }";

            var profile = Deserialize(json);

            Assert.IsNotNull(profile);
            Assert.IsNotNull(profile.HotkeyConfig);
        }

        // Descriptive metadata self-heals to its default

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedDescription_FallsBackToDefaultAndProfileStillLoads()
        {
            var json = @"{
                ""name"": ""Profile"",
                ""description"": [ 1, 2, 3 ]
            }";

            var profile = Deserialize(json);

            Assert.IsNotNull(profile);
            Assert.AreEqual(string.Empty, profile.Description);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedCreatedDate_FallsBackToDefaultAndProfileStillLoads()
        {
            var json = @"{
                ""name"": ""Test Profile"",
                ""createdDate"": ""not-a-date""
            }";

            var profile = Deserialize(json);

            Assert.IsNotNull(profile);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedNameOnly_ProfileDeserializesButIsBlankName()
        {
            // Actual rejection happens downstream via ProfileService's IsNullOrWhiteSpace(Name) check
            var json = @"{
                ""name"": [ 1, 2, 3 ],
                ""description"": ""Kept intact""
            }";

            var profile = Deserialize(json);

            Assert.IsNotNull(profile);
            Assert.AreEqual(string.Empty, profile.Name);
            Assert.AreEqual("Kept intact", profile.Description);
        }

        // Critical members fail the whole profile

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedDisplaySettings_StillThrows()
        {
            var json = @"{
                ""name"": ""Profile"",
                ""displaySettings"": ""not-an-array""
            }";

            Assert.Throws<JsonException>(() => Deserialize(json));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedDisplaySettingsItem_StillThrows()
        {
            var json = @"{
                ""name"": ""Profile"",
                ""displaySettings"": [ ""not-an-object"" ]
            }";

            Assert.Throws<JsonException>(() => Deserialize(json));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedId_StillThrows()
        {
            var json = @"{
                ""id"": [ 1, 2, 3 ],
                ""name"": ""Profile""
            }";

            Assert.Throws<JsonException>(() => Deserialize(json));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_MalformedSchemaVersion_FallsBackToDefaultAndEntersMigration()
        {
            var json = @"{
                ""name"": ""Profile"",
                ""schemaVersion"": [ 1, 2, 3 ]
            }";

            var profile = Deserialize(json);

            Assert.IsNotNull(profile);
            Assert.AreEqual(
                0,
                profile.SchemaVersion,
                "A malformed schemaVersion must recover to the Profile.SchemaVersion initializer (0) so migration still runs.");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DeserializeProfile_CriticalFieldMalformedAlongsideRecoverableSections_StillThrows()
        {
            var json = @"{
                ""id"": [ 1, 2, 3 ],
                ""name"": ""Profile"",
                ""audioSettings"": ""not-an-object"",
                ""scripts"": [ ""script.ps1"" ]
            }";

            Assert.Throws<JsonException>(() => Deserialize(json));
        }
    }
}
