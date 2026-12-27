using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Displays.Policy;
using DisplayProfileManager.Tests.Helpers;

namespace DisplayProfileManager.Tests.Displays
{
    [TestClass]
    public class EmptyPortResolverTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("MAN", "1001")]
        [DataRow("", "")]
        public void EmptySavedPort_IsAbsent(string manufacturer, string product)
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid(manufacturer, product).Build();

            var resolved = DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [EmptyPort(11)], out var status);

            Assert.IsNull(resolved);
            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Absent, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void EmptySavedPort_MonitorMovedToAnotherPort_FollowsEdid()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "1001").Build();
            var moved = Port(22, "MAN", "1001", @"\\?\DISPLAY#MAN1001#7&1#UID22", available: true);

            var resolved = DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [EmptyPort(11), moved], out var status);

            Assert.AreSame(moved, resolved);
            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Resolved, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void EmptySavedPort_TwoIdenticalMonitorsElsewhere_IsAmbiguous()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "1001").Build();
            var first = Port(22, "MAN", "1001", @"\\?\DISPLAY#MAN1001#7&1#UID22", available: true);
            var second = Port(33, "MAN", "1001", @"\\?\DISPLAY#MAN1001#7&1#UID33", available: true);

            var resolved = DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [EmptyPort(11), first, second], out var status);

            Assert.IsNull(resolved);
            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Ambiguous, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void EmptySavedPort_AnotherPortUnreadable_IsAmbiguousNotAbsent()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "1001").Build();
            var unreadable = Port(22, "", "", "", available: true);
            unreadable.MonitorQuerySucceeded = false;

            DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [EmptyPort(11), unreadable], out var status);

            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Ambiguous, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MissingSavedTarget_AnotherPortUnreadable_IsAmbiguousNotAbsent()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "1001").Build();
            var unreadable = Port(22, "", "", "", available: true);
            unreadable.MonitorQuerySucceeded = false;

            DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [unreadable], out var status);

            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Ambiguous, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void EmptySavedPort_AnotherPortReadButNoEdid_IsAmbiguousNotAbsent()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "1001").Build();
            var noIdentity = Port(22, "", "0000", "", available: true);

            DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [EmptyPort(11), noIdentity], out var status);

            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Ambiguous, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SettingWithoutEdid_EmptySavedPort_UnreadablePortElsewhere_StaysAbsent()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("", "").Build();
            var unreadable = Port(22, "", "", "", available: true);
            unreadable.MonitorQuerySucceeded = false;

            DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [EmptyPort(11), unreadable], out var status);

            Assert.AreEqual(
                DisplayAddressResolver.CurrentAddressResolutionStatus.Absent,
                status,
                "Without EDID the monitor cannot be recognized elsewhere, so the empty saved port decides.");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void EmptySavedPort_SleepingMonitorWithPathOnlyElsewhere_IsAmbiguousNotAbsent()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "1001").Build();
            var sleeping = Port(22, "", "0000", @"\\?\DISPLAY#MAN1001#7&1#UID22", available: false);

            DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [EmptyPort(11), sleeping], out var status);

            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Ambiguous, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void EmptySavedPort_OtherPortsAllEmpty_IsAbsent()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "1001").Build();

            DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [EmptyPort(22), EmptyPort(11), EmptyPort(33)], out var status);

            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Absent, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SavedProductZero_EmptyPortWithSameLeftoverIds_IsAbsent()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "0000").Build();

            var resolved = DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [Port(11, "MAN", "0000", "", available: false)], out var status);

            Assert.IsNull(resolved);
            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Absent, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SavedProductZero_EmptyPortWithLeftoverIds_FollowsLiveMatchElsewhere()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "0000").Build();
            var live = Port(22, "MAN", "0000", @"\\?\DISPLAY#MAN0000#7&1#UID22", available: true);

            var resolved = DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(
                setting,
                [Port(11, "MAN", "0000", "", available: false), live],
                out var status);

            Assert.AreSame(live, resolved);
            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Resolved, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SavedPortWithAnotherMonitor_KeepsLocationFallback()
        {
            var setting = new DisplaySettingBuilder().WithTargetId(11).WithEdid("MAN", "1001").Build();
            var swapped = Port(11, "DEV", "1002", @"\\?\DISPLAY#DEV1002#1", available: true);

            var resolved = DisplayAddressResolver.ResolveCurrentApplyAddressDetailed(setting, [swapped], out var status);

            Assert.AreSame(swapped, resolved);
            Assert.AreEqual(DisplayAddressResolver.CurrentAddressResolutionStatus.Resolved, status);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FailedMonitorQuery_IsNotTreatedAsEmpty()
        {
            var unknown = EmptyPort(11);
            unknown.MonitorQuerySucceeded = false;

            Assert.IsFalse(DisplayAddressResolver.IsConfirmedEmpty(unknown));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SleepingMonitor_KeepsDevicePathOrEdid_IsNotEmpty()
        {
            Assert.IsFalse(DisplayAddressResolver.IsConfirmedEmpty(Port(11, "", "0000", @"\\?\DISPLAY#MAN1001#7&1#UID11", available: false)));
            Assert.IsFalse(DisplayAddressResolver.IsConfirmedEmpty(Port(11, "MAN", "1001", "", available: false)));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void TargetReportedAvailable_IsNotEmpty() => Assert.IsFalse(DisplayAddressResolver.IsConfirmedEmpty(Port(11, "", "0000", "", available: true)));

        private static DisplayConfigInfo EmptyPort(uint targetId) => Port(targetId, "", "0000", "", available: false);

        private static DisplayConfigInfo Port(uint targetId, string manufacturer, string product, string devicePath, bool available)
        {
            var port = new DisplayConfigInfoBuilder().WithTargetId(targetId).WithRawTargetId(targetId).WithEdid(manufacturer, product).Build();
            port.MonitorDevicePath = devicePath;
            port.MonitorQuerySucceeded = true;
            port.TargetAvailable = available;
            return port;
        }
    }
}
