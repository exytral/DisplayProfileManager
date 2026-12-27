using System.Collections.Generic;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Audio;
using DisplayProfileManager.Audio.Models;

namespace DisplayProfileManager.Tests.Audio
{
    [TestClass]
    public class AudioDeviceServiceTests
    {
        private static AudioSetting Settings() => new("{out}", "Speakers", "{in}", "Microphone") { ApplyPlaybackDevice = true, ApplyCaptureDevice = true };

        private static List<AudioDeviceInfo> Connected(DeviceType type) => type == DeviceType.Playback ? [new() { Id = "{out}", SystemName = "Speakers" }] : [new() { Id = "{in-new}", SystemName = "Microphone" }];

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyAudioSettings_ChangedId_SetsTheDeviceFoundByName()
        {
            var set = new List<string>();
            var service = new AudioDeviceService(type => new AudioDeviceList(Connected(type), true), (_, _) => false, (_, id) => { set.Add(id); return true; });

            var outcome = service.ApplyAudioSettings(Settings());

            Assert.IsTrue(outcome.Success);
            Assert.IsEmpty(outcome.NotConnected);
            CollectionAssert.AreEqual(new[] { "{out}", "{in-new}" }, set);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyAudioSettings_PlaybackAlreadyDefault_SetsOnlyTheRecordingDevice()
        {
            var set = new List<string>();
            var service = new AudioDeviceService(
                type => new AudioDeviceList(Connected(type), true),
                (type, _) => type == DeviceType.Playback,
                (_, id) => { set.Add(id); return true; });

            Assert.IsTrue(service.ApplyAudioSettings(Settings()).Success);
            CollectionAssert.AreEqual(new[] { "{in-new}" }, set);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public void ApplyAudioSettings_DeviceMissing_FailsOnlyWhenTheListIsIncomplete(bool complete)
        {
            var listed = new List<DeviceType>();
            var set = new List<string>();
            var service = new AudioDeviceService(
                type => { listed.Add(type); return new AudioDeviceList([], complete); },
                (_, _) => false,
                (_, id) => { set.Add(id); return true; });

            var outcome = service.ApplyAudioSettings(Settings());

            Assert.AreEqual(complete, outcome.Success);
            CollectionAssert.AreEqual(complete ? new[] { "Speakers", "Microphone" } : [], outcome.NotConnected);
            CollectionAssert.AreEqual(new[] { DeviceType.Playback, DeviceType.Capture }, listed);
            Assert.IsEmpty(set);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(false, false)]
        public void ApplyAudioSettings_LeavesUncheckedDevicesAlone(bool playback, bool capture)
        {
            var listed = new List<DeviceType>();
            var set = new List<DeviceType>();
            var service = new AudioDeviceService(
                type => { listed.Add(type); return new AudioDeviceList(Connected(type), true); },
                (_, _) => false,
                (type, _) => { set.Add(type); return true; });
            var settings = Settings();
            settings.ApplyPlaybackDevice = playback;
            settings.ApplyCaptureDevice = capture;
            var expected = new List<DeviceType>();
            if (playback) expected.Add(DeviceType.Playback);
            if (capture) expected.Add(DeviceType.Capture);

            Assert.IsTrue(service.ApplyAudioSettings(settings).Success);
            Assert.IsTrue(service.ApplyAudioSettings(null).Success);

            CollectionAssert.AreEqual(expected, listed);
            CollectionAssert.AreEqual(expected, set);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyAudioSettings_IncompleteList_SetsOnlyTheDeviceWithTheSavedId()
        {
            var set = new List<string>();
            var service = new AudioDeviceService(
                type => new AudioDeviceList(Connected(type), false),
                (_, _) => false,
                (_, id) => { set.Add(id); return true; });

            Assert.IsFalse(service.ApplyAudioSettings(Settings()).Success);
            CollectionAssert.AreEqual(new[] { "{out}" }, set);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyAudioSettings_WindowsRefusesTheChange_Fails()
        {
            var service = new AudioDeviceService(type => new AudioDeviceList(Connected(type), true), (_, _) => false, (_, _) => false);

            Assert.IsFalse(service.ApplyAudioSettings(Settings()).Success);
        }
    }
}
