using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Controls;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Audio.Models;
using DisplayProfileManager.UI.Windows;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    [TestCategory("Unit")]
    public class AudioDeviceListTests
    {
        private const string Mic = "Microphone (DEV Microphone)";
        private const string MicHardware = @"USB\VID_1001&PID_1002&MI_00";
        private const string MicContainer = "10010000-0000-0000-0000-000000000001";

        private static AudioDeviceInfo Device(string id, string name, string hardware = "", string container = MicContainer)
        {
            return new()
            {
                Id = id,
                Name = name,
                SystemName = name,
                HardwareId = hardware,
                ContainerId = container,
                IsActive = true,
                Type = DeviceType.Capture
            };
        }

        private static AudioDeviceInfo SavedMic
        {
            get
            {
                return new AudioSetting
                {
                    DefaultCaptureDeviceId = "{mic}",
                    CaptureDeviceName = Mic,
                    CaptureHardwareId = MicHardware,
                    CaptureContainerId = MicContainer
                }.GetSavedDevice(DeviceType.Capture);
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Refresh_SavedDeviceMissingAtOpen_StaysSelectedAndKeepsItsDetails(bool complete)
        {
            RunSta(() =>
            {
                var editor = new Selector();

                editor.Refresh(new([Device("{headset}", "Headset")], complete), SavedMic);

                editor.AssertSelection($"{Mic} (Unavailable)", "{mic}", Mic, MicHardware);
                CollectionAssert.AreEqual(new[] { "{headset}", "{mic}" }, editor.Devices.Select(d => d.Id).ToList());
            });
        }

        [TestMethod]
        public void Refresh_UnplugThenReplug_KeepsTheSelectedDeviceAndItsText()
        {
            RunSta(() =>
            {
                var editor = new Selector();
                AudioDeviceList Both() => new([Device("{headset}", "Headset"), Device("{mic}", Mic, MicHardware)]);

                editor.Refresh(Both(), SavedMic);
                editor.AssertSelection(Mic, "{mic}", Mic, MicHardware);

                editor.Refresh(new([Device("{headset}", "Headset")]));
                editor.AssertSelection($"{Mic} (Unavailable)", "{mic}", Mic, MicHardware);

                editor.Refresh(Both());
                editor.AssertSelection(Mic, "{mic}", Mic, MicHardware);
                Assert.HasCount(2, editor.Devices);
            });
        }

        [TestMethod]
        public void Refresh_ReplugWithNewId_SelectsTheMatchOnlyWhenTheListIsComplete()
        {
            RunSta(() =>
            {
                const string newName = "Microphone (2- DEV Microphone)";
                var editor = new Selector();

                editor.Refresh(new([Device("{new}", newName, MicHardware)], Complete: false), SavedMic);
                editor.AssertSelection($"{Mic} (Unavailable)", "{mic}", Mic, MicHardware);

                editor.Refresh(new([Device("{new}", newName, MicHardware)]));
                editor.AssertSelection(newName, "{new}", newName, MicHardware);
                Assert.HasCount(1, editor.Devices);
            });
        }

        [TestMethod]
        public void Refresh_UnreadableDetails_KeepsKnownOnesButAcceptsChanges()
        {
            RunSta(() =>
            {
                var editor = new Selector();

                editor.Refresh(new([Device("{mic}", null, null, null)], Complete: false), SavedMic);
                editor.AssertSelection(Mic, "{mic}", Mic, MicHardware);

                editor.Refresh(new([Device("{mic}", null, null, null)], Complete: false));
                editor.AssertSelection(Mic, "{mic}", Mic, MicHardware);

                var labeled = Device("{mic}", null, null, null);
                labeled.Name = "Cached label";
                editor.Refresh(new([labeled], Complete: false));
                editor.AssertSelection(Mic, "{mic}", Mic, MicHardware);

                editor.Refresh(new([Device("{mic}", "Renamed", "", "")]));
                editor.AssertSelection("Renamed", "{mic}", "Renamed", "", "");
            });
        }

        [TestMethod]
        public void Refresh_NoSavedName_UsesTheLabel()
        {
            RunSta(() =>
            {
                var editor = new Selector();
                var labeled = Device("{mic}", null, "");
                labeled.Name = "Headphones";

                editor.Refresh(new([labeled], Complete: false), new AudioSetting { DefaultCaptureDeviceId = "{mic}" }.GetSavedDevice(DeviceType.Capture));

                editor.AssertSelection("Headphones", "{mic}", "Headphones", "");
            });
        }

        [TestMethod]
        public void Refresh_SavedIdInAnotherCase_KeepsKnownDetails()
        {
            RunSta(() =>
            {
                var editor = new Selector();

                editor.Refresh(new([Device("{headset}", "Headset"), Device("{MIC}", null, null)], Complete: false), SavedMic);

                editor.AssertSelection(Mic, "{MIC}", Mic, MicHardware);
            });
        }

        [TestMethod]
        public void Refresh_OnlyChangedRowsAreTouched()
        {
            RunSta(() =>
            {
                var editor = new Selector();
                editor.Refresh(new([Device("{a}", "A"), Device("{b}", "B"), Device("{mic}", Mic, MicHardware)]), SavedMic);
                var before = editor.Devices.ToList();
                int changes = 0;
                editor.Devices.CollectionChanged += (_, _) => changes++;

                editor.Refresh(new([Device("{a}", "A"), Device("{b}", "B"), Device("{mic}", Mic, MicHardware)]));
                Assert.AreEqual(0, changes);

                editor.Refresh(new([Device("{b}", "B"), Device("{mic}", Mic, MicHardware), Device("{c}", "C")]));
                CollectionAssert.AreEqual(new[] { "{b}", "{mic}", "{c}" }, editor.Devices.Select(d => d.Id).ToList());
                Assert.AreSame(before[1], editor.Devices[0]);
                Assert.AreSame(before[2], editor.ComboBox.SelectedItem);
            });
        }

        [TestMethod]
        public void DisplayName_NoName_IsUnknownDevice()
        {
            Assert.AreEqual("Unknown Device", Device("{a}", null).ToString());
            Assert.AreEqual("Unknown Device", Device("{a}", "").DisplayName);
        }

        [TestMethod]
        public void Refresh_AnotherDeviceChosen_KeepsTheNewChoice()
        {
            RunSta(() =>
            {
                var editor = new Selector();
                editor.Refresh(new([Device("{headset}", "Headset")]), SavedMic);

                editor.ComboBox.SelectedItem = editor.Devices[0];
                editor.Refresh(new([Device("{headset}", "Headset"), Device("{mic}", Mic, MicHardware)]));

                editor.AssertSelection("Headset", "{headset}", "Headset", "");
            });
        }

        [TestMethod]
        [DataRow("{b}", "B")]
        [DataRow("{gone}", "A")]
        public void Refresh_NothingSaved_SelectsTheWindowsDefaultOrTheFirstDevice(string defaultId, string expected)
        {
            RunSta(() =>
            {
                var editor = new Selector();

                editor.Refresh(new([Device("{a}", "A"), Device("{b}", "B")]), windowsDefault: Device(defaultId, "Default"));

                Assert.AreEqual(expected, editor.ComboBox.SelectedItem.ToString());
            });
        }

        private static void RunSta(Action action)
        {
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            failure?.Throw();
        }

        private sealed class Selector
        {
            public ObservableCollection<AudioDeviceInfo> Devices { get; } = [];
            public ComboBox ComboBox { get; } = new();

            public Selector() => ComboBox.ItemsSource = Devices;

            public void Refresh(AudioDeviceList active, AudioDeviceInfo saved = null, AudioDeviceInfo windowsDefault = null)
            {
                ProfileEditWindow.RefreshDeviceSelector(ComboBox, Devices, active, saved ?? ComboBox.SelectedItem as AudioDeviceInfo, windowsDefault);
            }

            public void AssertSelection(string shownText, string id, string name, string hardwareId, string containerId = MicContainer)
            {
                var selected = (AudioDeviceInfo)ComboBox.SelectedItem;
                Assert.AreSame(selected, ComboBox.SelectionBoxItem);
                Assert.AreEqual(shownText, selected.ToString());

                var settings = new AudioSetting("{speakers}", "Speakers", "{before}", "Before");
                settings.SaveDevice(selected);
                Assert.AreEqual((id, name), (settings.DefaultCaptureDeviceId, settings.CaptureDeviceName));
                Assert.AreEqual((hardwareId, containerId), (settings.CaptureHardwareId, settings.CaptureContainerId));
                Assert.AreEqual(("{speakers}", "Speakers"), (settings.DefaultPlaybackDeviceId, settings.PlaybackDeviceName));
            }
        }
    }
}
