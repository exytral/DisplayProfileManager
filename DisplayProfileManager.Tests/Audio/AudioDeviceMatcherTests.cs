using System;
using System.Collections.Generic;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Audio;
using DisplayProfileManager.Audio.Models;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.UI.Presentation;

namespace DisplayProfileManager.Tests.Audio
{
    [TestClass]
    public class AudioDeviceMatcherTests
    {
        private const string Mic = "Microphone (DEV Microphone)";
        private const string MicHardware = @"USB\VID_1001&PID_1002&MI_00";

        private const string Container = "10010000-0000-0000-0000-000000000001";
        private const string OtherContainer = "10010000-0000-0000-0000-000000000002";

        private static AudioDeviceInfo Device(string id, string name, string hardware = "", string container = "") => new() { Id = id, Name = name, SystemName = name, HardwareId = hardware, ContainerId = container };

        [TestMethod]
        [TestCategory("Unit")]
        public void Resolve_SavedIdPresent_MatchesById()
        {
            var active = new List<AudioDeviceInfo> { Device("{new}", Mic, MicHardware), Device("{old}", Mic, MicHardware) };

            var (device, kind) = AudioDeviceMatcher.Resolve(Device("{OLD}", Mic, MicHardware), new AudioDeviceList(active));

            Assert.AreEqual("{old}", device.Id);
            Assert.AreEqual(AudioMatchKind.Id, kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Resolve_IdChanged_MatchesByHardware()
        {
            var active = new List<AudioDeviceInfo>
            {
                Device("{new}", "Microphone (2- DEV Microphone)", MicHardware),
                Device("{other}", Mic, @"USB\VID_1111&PID_2222")
            };

            var (device, kind) = AudioDeviceMatcher.Resolve(Device("{old}", Mic, MicHardware), new AudioDeviceList(active));

            Assert.AreEqual("{new}", device.Id);
            Assert.AreEqual(AudioMatchKind.Hardware, kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(Container, true)]
        [DataRow(OtherContainer, false)]
        [DataRow("", false)]
        public void Resolve_MonitorNumberChanged_MatchesOnlyTheSameUnit(string container, bool matches)
        {
            const string chip = @"HDAUDIO\FUNC_01&VEN_1001&DEV_1002";
            var active = new List<AudioDeviceInfo> { Device("{new}", "5 - DISPLAY1 (DEV High Definition Audio)", chip, container) };

            var (_, kind) = AudioDeviceMatcher.Resolve(
                Device("{old}", "3 - DISPLAY1 (DEV High Definition Audio)", chip, Container),
                new AudioDeviceList(active));

            Assert.AreEqual(matches ? AudioMatchKind.Container : AudioMatchKind.None, kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Resolve_SharedHardware_NameBreaksTie()
        {
            const string hub = @"USB\VID_1001&PID_1002&MI_00";
            var active = new List<AudioDeviceInfo> { Device("{line}", "Line In (USB Audio)", hub), Device("{mic}", "Microphone (USB Audio)", hub) };

            var (device, kind) = AudioDeviceMatcher.Resolve(Device("{old}", "Microphone (USB Audio)", hub), new AudioDeviceList(active));

            Assert.AreEqual("{mic}", device.Id);
            Assert.AreEqual(AudioMatchKind.Hardware, kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Resolve_OnlyAnotherMonitorOnTheSameChip_DoesNotMatch()
        {
            const string chip = @"HDAUDIO\FUNC_01&VEN_1001&DEV_1002";
            var active = new List<AudioDeviceInfo> { Device("{display}", "DISPLAY1 (DEV High Definition Audio)", chip) };

            var (device, kind) = AudioDeviceMatcher.Resolve(Device("{old}", "DISPLAY2 (DEV High Definition Audio)", chip), new AudioDeviceList(active));

            Assert.IsNull(device);
            Assert.AreEqual(AudioMatchKind.None, kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Resolve_TwoIdenticalUnits_DoesNotGuess()
        {
            var active = new List<AudioDeviceInfo> { Device("{a}", Mic, MicHardware), Device("{b}", "Microphone (2- DEV Microphone)", MicHardware) };

            Assert.AreEqual(AudioMatchKind.None, AudioDeviceMatcher.Resolve(Device("{old}", Mic, MicHardware), new AudioDeviceList(active)).Kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Resolve_IncompleteList_AcceptsOnlyTheSavedId()
        {
            var active = new AudioDeviceList([Device("{new}", Mic, MicHardware)], Complete: false);

            Assert.AreEqual(AudioMatchKind.None, AudioDeviceMatcher.Resolve(Device("{old}", Mic, MicHardware), active).Kind);
            Assert.AreEqual(AudioMatchKind.Id, AudioDeviceMatcher.Resolve(Device("{new}", Mic, MicHardware), active).Kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Resolve_NoHardwareIdSaved_MatchesByName()
        {
            var active = new List<AudioDeviceInfo> { Device("{new}", Mic, MicHardware), Device("{other}", "Headset Microphone") };

            var (device, kind) = AudioDeviceMatcher.Resolve(Device("{old}", Mic, string.Empty), new AudioDeviceList(active));

            Assert.AreEqual("{new}", device.Id);
            Assert.AreEqual(AudioMatchKind.Name, kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("", Container, nameof(AudioMatchKind.Container))]
        [DataRow("", OtherContainer, nameof(AudioMatchKind.None))]
        [DataRow("", "", nameof(AudioMatchKind.None))]
        [DataRow(MicHardware, OtherContainer, nameof(AudioMatchKind.Hardware))]
        [DataRow(@"USB\VID_1001&PID_1003&MI_00", OtherContainer, nameof(AudioMatchKind.None))]
        public void Resolve_SameNameWithSavedContainer_NeedsTheSameUnitOrHardware(string savedHardware, string connected, string expected)
        {
            var active = new List<AudioDeviceInfo> { Device("{new}", Mic, MicHardware, connected) };

            var (device, kind) = AudioDeviceMatcher.Resolve(Device("{old}", Mic, savedHardware, Container), new AudioDeviceList(active));

            Assert.AreEqual(expected, kind.ToString());
            Assert.AreEqual(kind == AudioMatchKind.None ? null : "{new}", device?.Id);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(MicHardware)]
        [DataRow(@"USB\VID_1111&PID_2222")]
        [DataRow("")]
        public void Resolve_SameContainer_PicksTheSameUnit(string hardware)
        {
            var active = new List<AudioDeviceInfo>
            {
                Device("{twin}", Mic, MicHardware, OtherContainer),
                Device("{new}", "Microphone (2- DEV Microphone)", hardware, Container)
            };

            var (device, kind) = AudioDeviceMatcher.Resolve(Device("{old}", Mic, MicHardware, Container), new AudioDeviceList(active));

            Assert.AreEqual("{new}", device.Id);
            Assert.AreEqual(AudioMatchKind.Container, kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("00000000-0000-0000-0000-000000000000", "")]
        [DataRow("00000000-0000-0000-FFFF-FFFFFFFFFFFF", "")]
        [DataRow(Container, Container)]
        public void ToContainerId_SharedContainers_AreLeftOut(string container, string expected) => Assert.AreEqual(expected, AudioDeviceMatcher.ToContainerId(new Guid(container)));

        [TestMethod]
        [TestCategory("Unit")]
        public void Resolve_TwoDevicesWithSameName_DoesNotGuess()
        {
            var active = new List<AudioDeviceInfo> { Device("{a}", Mic), Device("{b}", Mic) };

            var (device, kind) = AudioDeviceMatcher.Resolve(Device("{old}", Mic, string.Empty), new AudioDeviceList(active));

            Assert.IsNull(device);
            Assert.AreEqual(AudioMatchKind.None, kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Resolve_DeviceUnplugged_ReturnsNone()
        {
            var active = new List<AudioDeviceInfo> { Device("{other}", "Headset Microphone", @"USB\VID_1111&PID_2222") };

            Assert.AreEqual(AudioMatchKind.None, AudioDeviceMatcher.Resolve(Device("{old}", Mic, MicHardware), new AudioDeviceList(active)).Kind);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(@"{1}.USB\VID_1001&PID_1002&MI_00\9&1A2B3C4D&0&0000", @"USB\VID_1001&PID_1002&MI_00")]
        [DataRow(@"HDAUDIO\FUNC_01&VEN_1001&DEV_1002\5&1C2A3F&0&0001", @"HDAUDIO\FUNC_01&VEN_1001&DEV_1002")]
        [DataRow("", "")]
        [DataRow("NoSeparator", "")]
        public void ToHardwareId_DropsPortSpecificInstance(string path, string expected) => Assert.AreEqual(expected, AudioDeviceMatcher.ToHardwareId(path));

        [TestMethod]
        [TestCategory("Unit")]
        public void NoticeSummary_NotConnectedDevices_ReadsAsSkipped()
        {
            var result = new ProfileApplyResult { AudioSuccess = true, DpiChanged = true, AudioNotConnected = [Mic] };

            Assert.AreEqual("", ProfileApplyFormatter.GetApplyWarningSummary(result));
            Assert.AreEqual($"{Mic} not connected, skipped", ProfileApplyFormatter.GetApplyNoticeSummary(result));
        }
    }
}
