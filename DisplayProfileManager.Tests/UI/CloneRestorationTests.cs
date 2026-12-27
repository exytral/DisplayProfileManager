using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Tests.Helpers;
using DisplayProfileManager.UI.Controls;
using DisplayProfileManager.UI.Displays;
using DisplayProfileManager.UI.Windows;
using DisplayProfileManager.Vrr.Models;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class CloneRestorationTests
    {
        // With saved pre-clone state

        [TestMethod]
        [TestCategory("Unit")]
        public void RestoreAttachedMemberState_WithSavedState_RestoresPosition()
        {
            var source = new DisplaySettingBuilder().WithPosition(0, 0).WithResolution(1920, 1080).Build();
            var member = new DisplaySettingBuilder()
                .WithSavedPreCloneState(
                    2560,
                    0,
                    isPrimary: false,
                    width: 2560,
                    height: 1440,
                    frequency: 144,
                    rotation: 1,
                    dpiScaling: 125,
                    hdrEnabled: false,
                    wcgEnabled: false,
                    colorProfile: null)
                .Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.AreEqual(2560, member.DisplayPositionX);
            Assert.AreEqual(0, member.DisplayPositionY);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RestoreAttachedMemberState_WithSavedState_RestoresResolutionFrequencyRotationDpi()
        {
            var source = new DisplaySettingBuilder().Build();
            var member = new DisplaySettingBuilder()
                .WithSavedPreCloneState(
                    0,
                    0,
                    isPrimary: false,
                    width: 2560,
                    height: 1440,
                    frequency: 144,
                    rotation: 2,
                    dpiScaling: 125,
                    hdrEnabled: false,
                    wcgEnabled: false,
                    colorProfile: null)
                .Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.AreEqual(2560, member.Width);
            Assert.AreEqual(1440, member.Height);
            Assert.AreEqual(144, member.Frequency);
            Assert.AreEqual(2, member.Rotation);
            Assert.AreEqual(125u, member.DpiScaling);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RestoreAttachedMemberState_WithSavedState_RestoresColorProfileAndAdvancedColor()
        {
            var source = new DisplaySettingBuilder().Build();
            var member = new DisplaySettingBuilder()
                .WithSavedPreCloneState(
                    0,
                    0,
                    isPrimary: false,
                    width: 1920,
                    height: 1080,
                    frequency: 60,
                    rotation: 1,
                    dpiScaling: 100,
                    hdrEnabled: true,
                    wcgEnabled: true,
                    colorProfile: "sRGB.icm")
                .Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.AreEqual("sRGB.icm", member.ColorProfile);
            Assert.IsTrue(member.IsHdrEnabled);
            Assert.IsTrue(member.IsWcgEnabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public void RestoreAttachedMemberState_RestoresTheSavedPrimaryState(bool savedPrimary)
        {
            var source = new DisplaySettingBuilder().Build();
            var member = new DisplaySettingBuilder()
                .Primary(!savedPrimary)
                .WithSavedPreCloneState(
                    0,
                    0,
                    isPrimary: savedPrimary,
                    width: 1920,
                    height: 1080,
                    frequency: 60,
                    rotation: 1,
                    dpiScaling: 100,
                    hdrEnabled: false,
                    wcgEnabled: false,
                    colorProfile: null)
                .Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.AreEqual(savedPrimary, member.IsPrimary);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RestoreAttachedMemberState_Always_ClearsOriginalFields()
        {
            var source = new DisplaySettingBuilder().Build();
            var member = new DisplaySettingBuilder()
                .WithSavedPreCloneState(
                    2560,
                    0,
                    isPrimary: true,
                    width: 2560,
                    height: 1440,
                    frequency: 144,
                    rotation: 1,
                    dpiScaling: 125,
                    hdrEnabled: true,
                    wcgEnabled: true,
                    colorProfile: "sRGB.icm")
                .Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.IsTrue(member.OriginalSettings);
            Assert.IsNull(member.OriginalPositionX);
            Assert.IsNull(member.OriginalPositionY);
            Assert.IsNull(member.OriginalIsPrimary);
            Assert.IsNull(member.OriginalWidth);
            Assert.IsNull(member.OriginalHeight);
            Assert.IsNull(member.OriginalFrequency);
            Assert.IsNull(member.OriginalRotation);
            Assert.IsNull(member.OriginalDpiScaling);
            Assert.IsNull(member.OriginalIsHdrEnabled);
            Assert.IsNull(member.OriginalIsWcgEnabled);
            Assert.IsNull(member.OriginalColorProfile);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void BreakClone_RebuildThenEdit_ProjectsFreshDisplaySelectionsForSave()
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var source = new DisplaySettingBuilder().WithResolution(1920, 1080).Build();
                    var attached = new DisplaySettingBuilder()
                        .WithSavedPreCloneState(
                            1920,
                            0,
                            isPrimary: false,
                            width: 2560,
                            height: 1440,
                            frequency: 144,
                            rotation: 1,
                            dpiScaling: 125,
                            hdrEnabled: false,
                            wcgEnabled: false,
                            colorProfile: null)
                        .Build();
                    DisplaySettingControl.RestoreAttachedMemberState(attached, source);
                    Assert.IsTrue(attached.OriginalSettings);
                    Assert.IsTrue(string.IsNullOrEmpty(attached.CloneGroupId));

                    // The first call stands in for the editor rebuild
                    var firstControl = SyntheticControl(attached, "1920x1080", "60Hz", "100%");
                    var rebuild = firstControl.GetDisplaySettings();
                    Assert.AreEqual(1, rebuild.Count);
                    Assert.AreEqual(2560, rebuild[0].Width);
                    Assert.AreEqual(1440, rebuild[0].Height);
                    Assert.AreEqual(144, rebuild[0].Frequency);
                    Assert.AreEqual(125u, rebuild[0].DpiScaling);
                    Assert.IsFalse(rebuild[0].OriginalSettings, "restore override must be consumed by rebuild");

                    // Later selections must be saved, not the restored snapshot
                    var editedControl = SyntheticControl(rebuild[0], "3840x2160", "120Hz", "150%");
                    var saved = editedControl.GetDisplaySettings();
                    Assert.AreEqual(3840, saved[0].Width);
                    Assert.AreEqual(2160, saved[0].Height);
                    Assert.AreEqual(120, saved[0].Frequency);
                    Assert.AreEqual(150u, saved[0].DpiScaling);
                    Assert.IsFalse(saved[0].OriginalSettings);
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) throw failure;
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CloneGroupSave_PreservesIndividualModelChoices()
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var source = new DisplaySettingBuilder().WithResolution(1920, 1080).Build();
                    source.VrrModelAllow = VrrModelAllow.Allow;
                    var attached = new DisplaySettingBuilder().WithResolution(1920, 1080).Build();
                    attached.VrrModelAllow = VrrModelAllow.Disallow;
                    var control = SyntheticControl(source, "1920x1080", "60Hz", "100%");
                    control.CloneGroupMembers = [source, attached];
                    SetField(control, "_vrrModelEditable", true);
                    var choice = new ProfileChoiceCheckBox { IsChecked = true };
                    SetField(control, "_vrrModelAllowCheckBox", choice);

                    var saved = control.GetDisplaySettings();
                    Assert.AreEqual(VrrModelAllow.Allow, saved[0].VrrModelAllow);
                    Assert.AreEqual(VrrModelAllow.Disallow, saved[1].VrrModelAllow);
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) throw failure;
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ModelAllowAvailability_NonNvidiaClone_ExplainsBothRestrictions()
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var source = new DisplaySettingBuilder().Build();
                    var attached = new DisplaySettingBuilder().Build();
                    var control = SyntheticControl(source, "1920x1080", "60Hz", "100%");
                    control.CloneGroupMembers = [source, attached];
                    var choice = new ProfileChoiceCheckBox { IsChecked = true };
                    SetField(control, "_vrrModelAllowCheckBox", choice);

                    control.SetVrrModelAvailability(false);

                    Assert.IsFalse(choice.IsEnabled);
                    Assert.AreEqual(DisplayProfileManager.UI.UiOpacity.Blocked, choice.Opacity);
                    Assert.AreEqual(System.Windows.Visibility.Collapsed, choice.Visibility);
                    StringAssert.Contains((string)choice.ToolTip, "No NVIDIA G-SYNC display was found");
                    StringAssert.Contains((string)choice.ToolTip, "Separate cloned displays");
                    StringAssert.Contains((string)choice.ToolTip, "Identical monitors share this choice");
                    StringAssert.Contains((string)choice.ToolTip, "while global G-SYNC is on");

                    control.SetVrrModelAvailability(true);

                    Assert.IsFalse(choice.IsEnabled);
                    Assert.AreEqual(DisplayProfileManager.UI.UiOpacity.Blocked, choice.Opacity);

                    control.CloneGroupMembers = [source];
                    control.SetVrrModelAvailability(true);

                    Assert.IsTrue(choice.IsEnabled);
                    StringAssert.Contains((string)choice.ToolTip, "Identical monitors share this choice");
                    StringAssert.Contains((string)choice.ToolTip, "while global G-SYNC is on");
                    Assert.AreEqual(System.Windows.Visibility.Visible, choice.Visibility);
                    Assert.AreEqual(1.0, choice.Opacity);

                    choice.IsChecked = null;
                    control.SetVrrModelAvailability(true);
                    Assert.IsTrue(choice.IsEnabled);
                    Assert.AreEqual(DisplayProfileManager.UI.UiOpacity.Inactive, choice.Opacity);

                    choice.IsChecked = true;
                    SetField(control, "_enabledCheckBox", new CheckBox { IsChecked = false });
                    control.SetVrrModelAvailability(true);

                    Assert.IsTrue(choice.IsEnabled);
                    Assert.AreEqual(DisplayProfileManager.UI.UiOpacity.Inactive, choice.Opacity);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ModelAllowWithoutNvidia_SavedChoice_CanBeKeptOrCleared()
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var setting = new DisplaySettingBuilder().WithResolution(1920, 1080).Build();
                    setting.VrrModelAllow = VrrModelAllow.Disallow;
                    var control = SyntheticControl(setting, "1920x1080", "60Hz", "100%");
                    control.CloneGroupMembers = [setting];
                    var choice = new ProfileChoiceCheckBox { IsChecked = false };
                    SetField(control, "_vrrModelAllowCheckBox", choice);

                    control.SetVrrModelAvailability(false);

                    Assert.IsTrue(choice.IsEnabled);
                    Assert.AreEqual(System.Windows.Visibility.Visible, choice.Visibility);
                    Assert.AreEqual(VrrModelAllow.Disallow, control.GetDisplaySettings()[0].VrrModelAllow);

                    choice.IsChecked = null;
                    Assert.AreEqual(VrrModelAllow.DontChange, control.GetDisplaySettings()[0].VrrModelAllow);
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FreeSyncChoice_DimsWhenUnavailableDisabledOrUnchanged()
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var setting = new DisplaySettingBuilder().Build();
                    setting.IsFreeSyncEnabled = true;
                    var control = SyntheticControl(setting, "1920x1080", "60Hz", "100%");
                    var enabled = new CheckBox { IsChecked = true };
                    var choice = new ProfileChoiceCheckBox { IsChecked = true };
                    SetField(control, "_enabledCheckBox", enabled);
                    SetField(control, "_freeSyncAvailable", new HashSet<DisplaySetting>());
                    SetField(control, "_freeSyncCheckBoxes", new Dictionary<DisplaySetting, ProfileChoiceCheckBox> { [setting] = choice });

                    control.SetFreeSyncAvailability([]);
                    Assert.IsTrue(choice.IsEnabled);
                    Assert.AreEqual(DisplayProfileManager.UI.UiOpacity.Inactive, choice.Opacity);
                    StringAssert.Contains(choice.Help, "not available");

                    control.SetFreeSyncAvailability([setting]);
                    Assert.AreEqual(1.0, choice.Opacity);
                    Assert.IsFalse(choice.Help.Contains("not available", StringComparison.Ordinal));

                    choice.IsChecked = null;
                    control.SetFreeSyncAvailability([setting]);
                    Assert.AreEqual(DisplayProfileManager.UI.UiOpacity.Inactive, choice.Opacity);

                    choice.IsChecked = false;
                    enabled.IsChecked = false;
                    control.SetFreeSyncAvailability([setting]);
                    Assert.AreEqual(DisplayProfileManager.UI.UiOpacity.Inactive, choice.Opacity);
                    StringAssert.Contains(choice.Help, "Enable this display");

                    var attached = new DisplaySettingBuilder().Build();
                    attached.IsFreeSyncEnabled = true;
                    attached.ReadableDeviceName = "Other";
                    control.CloneGroupMembers = [setting, attached];
                    SetField(control, "_freeSyncCheckBoxes", new Dictionary<DisplaySetting, ProfileChoiceCheckBox>());
                    var create = typeof(DisplaySettingControl).GetMethod("CreateFreeSyncCheckBox", BindingFlags.Instance | BindingFlags.NonPublic);
                    var first = (ProfileChoiceCheckBox)create.Invoke(control, [setting]);
                    var second = (ProfileChoiceCheckBox)create.Invoke(control, [attached]);
                    enabled.IsChecked = true;
                    control.SetFreeSyncAvailability([setting]);
                    Assert.AreEqual(1.0, first.Opacity);
                    Assert.AreEqual(DisplayProfileManager.UI.UiOpacity.Inactive, second.Opacity);
                    StringAssert.Contains(second.Help, "not available");

                    first.IsChecked = null;
                    Assert.AreEqual(DisplayProfileManager.UI.UiOpacity.Inactive, first.Opacity);

                    first.IsChecked = false;
                    control.SetFreeSyncAvailability([setting, attached]);
                    SetField(control, "_primaryCheckBox", new CheckBox());
                    var toggled = (System.Windows.RoutedEventHandler)Delegate.CreateDelegate(
                        typeof(System.Windows.RoutedEventHandler),
                        control,
                        "EnabledCheckBox_CheckedChanged");
                    enabled.Checked += toggled;
                    enabled.Unchecked += toggled;
                    foreach (bool isEnabled in new[] { false, true })
                    {
                        enabled.IsChecked = isEnabled;
                        foreach (var member in new[] { first, second })
                        {
                            Assert.AreEqual(isEnabled ? 1.0 : DisplayProfileManager.UI.UiOpacity.Inactive, member.Opacity);
                            Assert.AreEqual(!isEnabled, member.Help.Contains("Enable this display", StringComparison.Ordinal));
                        }

                        var saved = control.GetDisplaySettings();
                        Assert.AreEqual(false, saved[0].IsFreeSyncEnabled);
                        Assert.AreEqual(true, saved[1].IsFreeSyncEnabled);
                    }
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CloneMenuRow_IsAFocusableButtonThatShowsFocus()
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var style = DisplaySettingControl.BuildMenuRowStyle();
                    var row = new Button { Style = style };
                    Assert.IsTrue(row.Focusable);
                    Assert.IsTrue(row.IsTabStop);
                    Assert.AreEqual(System.Windows.HorizontalAlignment.Left, row.HorizontalContentAlignment);
                    Assert.IsTrue(style.Triggers
                        .Cast<System.Windows.TriggerBase>()
                        .OfType<System.Windows.Trigger>()
                        .Any(trigger => trigger.Property == System.Windows.UIElement.IsKeyboardFocusedProperty));
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CloneMenu_ChoosesOrCancelsAndRebuildKeepsFocus()
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var target = SyntheticControl(new DisplaySettingBuilder().Build(), "1920x1080", "60Hz", "100%");
                    SetField(target, "_setting", target.CloneGroupMembers[0]);
                    var calls = new List<string>();
                    var menu = DisplaySettingControl.BuildCloneMenu(
                        [target],
                        chosen => calls.Add(chosen == target ? "choose" : "wrong"),
                        () => calls.Add("close"),
                        () => calls.Add("focus"));
                    var rows = (Panel)menu.Child;
                    Assert.AreEqual(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetDirectionalNavigation(rows));

                    rows.Children[0].RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    CollectionAssert.AreEqual(new[] { "close", "choose" }, calls);

                    calls.Clear();
                    using (var source = new HwndSource(new HwndSourceParameters("Synthetic window") { WindowStyle = 0 }))
                    {
                        var escape = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                        menu.RaiseEvent(escape);
                        Assert.IsTrue(escape.Handled);
                    }

                    CollectionAssert.AreEqual(new[] { "close", "focus" }, calls);

                    // The panel is not in a window, so this checks logical focus
                    var panel = new StackPanel();
                    FocusManager.SetIsFocusScope(panel, true);
                    var before = SyntheticControl(new DisplaySettingBuilder().Build(), "1920x1080", "60Hz", "100%");
                    var after = SyntheticControl(new DisplaySettingBuilder().Build(), "1920x1080", "60Hz", "100%");
                    var initialize = typeof(UserControl).GetConstructor(Type.EmptyTypes);
                    initialize.Invoke(before, null);
                    initialize.Invoke(after, null);
                    var button = new Button();
                    SetField(after, "_cloneActionButton", button);
                    after.Content = button;
                    panel.Children.Add(before);
                    before.OnCloneGroupChanged = source =>
                    {
                        Assert.AreSame(before.CloneGroupMembers[0], source);
                        panel.Children.Clear();
                        panel.Children.Add(after);
                        return after;
                    };
                    var restore = typeof(DisplaySettingControl).GetMethod("RebuildAndRestoreFocus", BindingFlags.Instance | BindingFlags.NonPublic);
                    restore.Invoke(before, null);
                    Assert.AreSame(button, FocusManager.GetFocusedElement(panel));

                    var fallback = new CheckBox();
                    SetField(after, "_enabledCheckBox", fallback);
                    button.Focusable = false;
                    FocusManager.SetFocusedElement(panel, null);
                    after.Content = null;
                    after.Content = new StackPanel { Children = { button, fallback } };
                    Assert.IsTrue(button.IsEnabled);
                    restore.Invoke(before, null);
                    Assert.AreSame(fallback, FocusManager.GetFocusedElement(panel));
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, "Unrelated,Attached,Source", "DISPLAY1")]
        [DataRow(false, "Unrelated,Attached,Source", "DISPLAY1")]
        [DataRow(true, "Source,Attached,Unrelated", "DISPLAY2")]
        [DataRow(false, "Source,Attached,Unrelated", "DISPLAY2")]
        [DataRow(true, "Source,Unrelated,Attached", "DISPLAY2")]
        [DataRow(false, "Source,Unrelated,Attached", "DISPLAY2")]
        [DataRow(true, "Attached,Unrelated,Source", "DISPLAY1")]
        [DataRow(false, "Attached,Unrelated,Source", "DISPLAY1")]
        public void CloneChange_DisplaysSharingAnIdentity_KeepsOrderAndFocusesTheSource(bool create, string order, string attachedDeviceName)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    // The unrelated display shares the source's device name and target ID
                    var unrelated = new DisplaySettingBuilder().Build();
                    var source = new DisplaySettingBuilder().Build();
                    var attached = new DisplaySettingBuilder().Build();
                    unrelated.DeviceName = source.DeviceName = "DISPLAY1";
                    attached.DeviceName = attachedDeviceName;
                    unrelated.ReadableDeviceName = "Unrelated";
                    source.ReadableDeviceName = "Source";
                    attached.ReadableDeviceName = "Attached";
                    if (!create)
                    {
                        source.CloneGroupId = attached.CloneGroupId = "clone-old";
                        source.IsCloneSource = true;
                    }

                    var panel = new StackPanel();
                    FocusManager.SetIsFocusScope(panel, true);
                    var controls = new List<DisplaySettingControl>();
                    var names = order.Split(',').ToList();
                    List<DisplaySetting> settings = [source, attached, unrelated];
                    settings = [.. settings.OrderBy(setting => names.IndexOf(setting.ReadableDeviceName))];
                    List<string> groupedNames = order switch
                    {
                        "Source,Unrelated,Attached" => ["Source", "Attached", "Unrelated"],
                        "Attached,Unrelated,Source" => ["Attached", "Source", "Unrelated"],
                        _ => names
                    };
                    DisplaySetting handedOver = null;
                    DisplaySettingControl found = null;

                    void Load(List<DisplaySetting> updated)
                    {
                        // Stands in for the real load, which needs live displays
                        settings = updated;
                        panel.Children.Clear();
                        controls.Clear();
                        foreach (var group in DisplayGroupBuilder.GroupDisplaysForUI(settings))
                        {
                            var control = SyntheticControl(group.RepresentativeSetting, "1920x1080", "60Hz", "100%");
                            typeof(UserControl).GetConstructor(Type.EmptyTypes).Invoke(control, null);
                            control.CloneGroupMembers = group.AllMembers;
                            var button = new Button();
                            SetField(control, "_setting", group.RepresentativeSetting);
                            SetField(control, "_primaryCheckBox", new CheckBox());
                            SetField(control, "_cloneActionButton", button);
                            control.Content = button;
                            control.OnCloneGroupChanged = member =>
                            {
                                handedOver = member;
                                found = ProfileEditWindow.RebuildDisplayControls(settings, controls, member, Load);
                                return found;
                            };
                            controls.Add(control);
                            panel.Children.Add(control);
                        }
                    }

                    List<string> ShownNames() => [.. controls.SelectMany(control => control.CloneGroupMembers).Select(member => member.ReadableDeviceName)];

                    Load(settings);
                    var sourceControl = controls.Single(control => control.CloneGroupMembers.Contains(source));
                    var attachedControl = controls.Single(control => control.CloneGroupMembers.Contains(attached));
                    string action = create ? "CreateCloneGroup" : "BreakCloneGroup";
                    typeof(DisplaySettingControl)
                        .GetMethod(action, BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(sourceControl, create ? [attachedControl] : null);

                    Assert.AreSame(source, handedOver);
                    CollectionAssert.AreEqual(names, settings.Select(setting => setting.ReadableDeviceName).ToList());
                    CollectionAssert.AreEqual(create ? groupedNames : names, ShownNames());
                    Assert.AreEqual(create ? 2 : 3, controls.Count);
                    Assert.AreEqual(create ? 2 : 1, found.CloneGroupMembers.Count);
                    Assert.IsTrue(found.CloneGroupMembers.Any(member => member.ReadableDeviceName == "Source"));
                    Assert.AreSame(found.Content, FocusManager.GetFocusedElement(panel));

                    List<DisplaySetting> saved = [.. ProfileEditWindow.GetUpdatesInLoadedOrder(settings, controls).Select(pair => pair.Updated)];
                    CollectionAssert.AreEqual(names, saved.Select(setting => setting.ReadableDeviceName).ToList());
                    Load(saved);
                    CollectionAssert.AreEqual(create ? groupedNames : names, ShownNames());
                    if (create)
                    {
                        typeof(DisplaySettingControl)
                            .GetMethod("BreakCloneGroup", BindingFlags.Instance | BindingFlags.NonPublic)
                            .Invoke(controls.Single(control => control.CloneGroupMembers.Count == 2), null);
                        CollectionAssert.AreEqual(names, ShownNames());
                    }

                    var previous = controls[0];
                    var first = ProfileEditWindow.RebuildDisplayControls(settings, controls, new DisplaySetting(), Load);
                    Assert.AreNotSame(previous, first);
                    Assert.AreSame(controls[0], first);
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ChoiceNames_IdenticalMonitors_AreDistinct()
        {
            var first = new DisplaySettingBuilder().Build();
            var second = new DisplaySettingBuilder().Build();
            first.ReadableDeviceName = second.ReadableDeviceName = "Monitor";
            first.DeviceName = @"\\.\DISPLAY1";
            second.DeviceName = @"\\.\DISPLAY2";
            first.TargetId = 11;
            second.TargetId = 22;

            Assert.AreEqual("G-SYNC (Monitor, display 1, target 11)", DisplaySettingControl.AccessibleChoiceName("G-SYNC", [first], false));
            Assert.AreEqual("G-SYNC (Monitor, display 2, target 22)", DisplaySettingControl.AccessibleChoiceName("G-SYNC", [second], false));

            second.DeviceName = first.DeviceName;
            first.IsCloneSource = true;
            Assert.AreEqual("FreeSync (Monitor, Source, display 1, target 11)", DisplaySettingControl.AccessibleChoiceName("FreeSync", [first], true));
            Assert.AreEqual("FreeSync (Monitor, Clone, display 1, target 22)", DisplaySettingControl.AccessibleChoiceName("FreeSync", [second], true));

            second.VrrModelAllow = VrrModelAllow.Disallow;
            Assert.AreEqual("Monitor (Source) Skip; Monitor (Clone) Disallow", DisplaySettingControl.FormatVrrModelChoices([first, second]));

            var third = new DisplaySettingBuilder().Build();
            third.ReadableDeviceName = "Monitor";
            third.DeviceName = first.DeviceName;
            third.TargetId = 33;
            third.VrrModelAllow = VrrModelAllow.Allow;
            Assert.AreEqual(
                "Monitor (Source) Skip; Monitor, target 22 (Clone) Disallow; Monitor, target 33 (Clone) Allow",
                DisplaySettingControl.FormatVrrModelChoices([first, second, third]));

            third.DeviceName = @"\\.\DISPLAY3";
            Assert.AreEqual("Monitor, display 3", DisplaySettingControl.MemberDisplayName(third, [first, second, third]));

            third.DeviceName = second.DeviceName;
            third.TargetId = second.TargetId;
            Assert.AreEqual("Monitor, no. 2", DisplaySettingControl.MemberDisplayName(third, [first, second, third]));
            Assert.AreEqual(
                "FreeSync (Monitor, Clone, display 1, target 22, no. 1)",
                DisplaySettingControl.AccessibleChoiceName("FreeSync", [second], true, [first, second, third]));
            Assert.AreEqual(
                "FreeSync (Monitor, Clone, display 1, target 22, no. 2)",
                DisplaySettingControl.AccessibleChoiceName("FreeSync", [third], true, [first, second, third]));

            Assert.AreEqual("Display 1 · Monitor, target 11", DisplaySettingControl.CloneTargetLabel(first, [first, second]));
            Assert.AreEqual("Display 1 · Monitor, no. 2", DisplaySettingControl.CloneTargetLabel(third, [second, third]));
            Assert.AreEqual("Display 1 · Monitor", DisplaySettingControl.CloneTargetLabel(first, [first]));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ProfileChoice_Clicks_CycleFromUnchangedToOnThenOff()
        {
            Assert.IsTrue(ProfileChoiceCheckBox.NextChoice(null));
            Assert.IsFalse(ProfileChoiceCheckBox.NextChoice(true));
            Assert.IsNull(ProfileChoiceCheckBox.NextChoice(false));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ShouldShowVrrModel_WithoutNvidia_KeepsSavedChoicesVisible()
        {
            var unset = new DisplaySetting();
            var saved = new DisplaySetting { VrrModelAllow = VrrModelAllow.Disallow };

            Assert.IsFalse(DisplaySettingControl.ShouldShowVrrModel(false, [unset]));
            Assert.IsTrue(DisplaySettingControl.ShouldShowVrrModel(false, [unset, saved]));
            Assert.IsTrue(DisplaySettingControl.ShouldShowVrrModel(true, [unset]));
        }

        private static DisplaySettingControl SyntheticControl(DisplaySetting member, string resolution, string rate, string dpi)
        {
            var control = (DisplaySettingControl)RuntimeHelpers.GetUninitializedObject(typeof(DisplaySettingControl));
            control.CloneGroupMembers = [member];
            SetField(control, "_resolutionComboBox", Combo(resolution));
            SetField(control, "_refreshRateComboBox", Combo(rate));
            SetField(control, "_dpiComboBox", Combo(dpi));
            SetField(control, "_rotationComboBox", new ComboBox { SelectedIndex = -1 });
            SetField(control, "_colorProfileComboBox", new ComboBox());
            SetField(control, "_enabledCheckBox", new CheckBox { IsChecked = true });
            SetField(control, "_hdrCheckBox", new CheckBox { IsChecked = false });
            return control;
        }

        private static ComboBox Combo(string value)
        {
            var control = new ComboBox();
            control.Items.Add(value);
            control.SelectedIndex = 0;
            return control;
        }

        private static void SetField(DisplaySettingControl control, string name, object value) => typeof(DisplaySettingControl).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(control, value);

        // Without saved pre-clone state (independent layout derived)

        [TestMethod]
        [TestCategory("Unit")]
        public void RestoreAttachedMemberState_NoSavedState_FallsBackToNativeResolutionAndPositionRightOfSource()
        {
            var source = new DisplaySettingBuilder().WithPosition(0, 0).WithResolution(1920, 1080).Build();
            var member = new DisplaySettingBuilder().WithNativeResolution(2560, 1440).Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.AreEqual(2560, member.Width);
            Assert.AreEqual(1440, member.Height);
            Assert.AreEqual(1920, member.DisplayPositionX);
            Assert.AreEqual(0, member.DisplayPositionY);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RestoreAttachedMemberState_NoSavedState_PicksFirstAvailableRefreshRateForResolution()
        {
            var source = new DisplaySettingBuilder().Build();
            var member = new DisplaySettingBuilder()
                .WithResolution(1920, 1080)
                .WithAvailableRefreshRates(new Dictionary<string, List<int>>
                {
                    ["1920x1080"] = [144, 120, 60]
                })
                .Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.AreEqual(144, member.Frequency);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RestoreAttachedMemberState_NoSavedState_PicksFirstAvailableDpiScaling()
        {
            var source = new DisplaySettingBuilder().Build();
            var member = new DisplaySettingBuilder().WithAvailableDpiScaling([150, 125, 100]).Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.AreEqual(150u, member.DpiScaling);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RestoreAttachedMemberState_NoSavedState_NoNativeResolution_KeepsCurrentResolution()
        {
            var source = new DisplaySettingBuilder().Build();
            var member = new DisplaySettingBuilder().WithResolution(1920, 1080).Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.AreEqual(1920, member.Width);
            Assert.AreEqual(1080, member.Height);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RestoreAttachedMemberState_NoSavedState_NoAvailableDpiScaling_KeepsCurrentDpi()
        {
            var source = new DisplaySettingBuilder().Build();
            var member = new DisplaySettingBuilder().WithDpi(100).Build();

            DisplaySettingControl.RestoreAttachedMemberState(member, source);

            Assert.AreEqual(100u, member.DpiScaling);
        }
    }
}
