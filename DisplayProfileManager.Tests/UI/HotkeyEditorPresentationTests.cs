using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Xml.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Settings.Models;
using DisplayProfileManager.UI;
using DisplayProfileManager.UI.Controls;
using DisplayProfileManager.UI.Windows;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class HotkeyEditorPresentationTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void HasAssignedHotkey_NullConfig_ReturnsFalse() => Assert.IsFalse(HotkeyEditorControl.HasAssignedHotkey(null));

        [TestMethod]
        [TestCategory("Unit")]
        public void HasAssignedHotkey_UnassignedConfig_ReturnsFalse() => Assert.IsFalse(HotkeyEditorControl.HasAssignedHotkey(new HotkeyConfig()));

        [TestMethod]
        [TestCategory("Unit")]
        public void HasAssignedHotkey_AssignedConfig_ReturnsTrue()
        {
            var config = new HotkeyConfig
            {
                Key = Key.A
            };

            Assert.IsTrue(HotkeyEditorControl.HasAssignedHotkey(config));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void HasAssignedHotkey_ClearedConfig_ReturnsFalse()
        {
            var config = new HotkeyConfig
            {
                Key = Key.None,
                IsEnabled = true
            };

            Assert.IsFalse(HotkeyEditorControl.HasAssignedHotkey(config));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Presentation_Unassigned_DisablesActions()
        {
            var state = ProfileEditWindow.ResolveHotkeyPresentation(false, true);

            Assert.IsFalse(state.EnableChecked);
            Assert.IsFalse(state.EnableInteractive);
            Assert.AreEqual(UiOpacity.Blocked, state.EnableOpacity);
            Assert.IsFalse(state.ClearEnabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Presentation_AssignedEnabled_KeepsActionsAvailable()
        {
            var state = ProfileEditWindow.ResolveHotkeyPresentation(true, true);

            Assert.IsTrue(state.EnableChecked);
            Assert.IsTrue(state.EnableInteractive);
            Assert.AreEqual(1.0, state.EnableOpacity);
            Assert.IsTrue(state.ClearEnabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchConflict_ProfileOwnsConfiguredChord_IsRejected()
        {
            var profile = new Profile("Profile")
            {
                HotkeyConfig = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt) { IsEnabled = false }
            };
            var requested = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);

            var conflict = SettingsWindow.FindQuickSwitchHotkeyConflict([profile], requested);

            Assert.AreSame(profile, conflict);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ProfileConflict_QuickSwitchOwnsConfiguredChord_IsRejected()
        {
            var profileHotkey = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt);
            var quickSwitchHotkey = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt) { IsEnabled = false };

            Assert.IsTrue(ProfileEditWindow.HasQuickSwitchHotkeyConflict(profileHotkey, quickSwitchHotkey));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ConfiguredHotkeys_QuickSwitchAssigned_IsIncluded()
        {
            var hotkey = new HotkeyConfig(Key.P, ModifierKeys.Control | ModifierKeys.Alt) { IsEnabled = false };

            Assert.IsTrue(SettingsWindow.ShouldShowConfiguredQuickSwitch(hotkey));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ConfiguredHotkeys_QuickSwitchCleared_IsRemoved() => Assert.IsFalse(SettingsWindow.ShouldShowConfiguredQuickSwitch(new HotkeyConfig()));

        [TestMethod]
        [TestCategory("Unit")]
        public void CaptureCandidate_LockKeysWhenDisallowed_AreRejected()
        {
            foreach (var key in new[] { Key.CapsLock, Key.NumLock, Key.Scroll })
            {
                Assert.IsFalse(HotkeyEditorControl.TryCreateCaptureCandidate(key, ModifierKeys.None, allowLockKeys: false, out _));
                Assert.IsFalse(HotkeyEditorControl.TryCreateCaptureCandidate(key, ModifierKeys.Control, allowLockKeys: false, out _));
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CaptureCandidate_LockKeysWhenAllowed_AreAcceptedWithAndWithoutModifiers()
        {
            foreach (var key in new[] { Key.CapsLock, Key.NumLock, Key.Scroll })
            {
                Assert.IsTrue(HotkeyEditorControl.TryCreateCaptureCandidate(key, ModifierKeys.None, allowLockKeys: true, out var bare));
                Assert.AreEqual(key, bare.Key);
                Assert.AreEqual(ModifierKeys.None, bare.ModifierKeys);

                Assert.IsTrue(HotkeyEditorControl.TryCreateCaptureCandidate(
                    key,
                    ModifierKeys.Control | ModifierKeys.Shift,
                    allowLockKeys: true,
                    out var modified));
                Assert.AreEqual(key, modified.Key);
                Assert.AreEqual(ModifierKeys.Control | ModifierKeys.Shift, modified.ModifierKeys);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CaptureCandidate_RealModifiersWhenLockKeysAllowed_StayRejected()
        {
            foreach (var key in new[]
            {
                Key.LeftShift, Key.RightShift,
                Key.LeftCtrl, Key.RightCtrl,
                Key.LeftAlt, Key.RightAlt,
                Key.LWin, Key.RWin,
                Key.System
            })
            {
                Assert.IsFalse(HotkeyEditorControl.TryCreateCaptureCandidate(key, ModifierKeys.None, allowLockKeys: true, out _));
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ProfileSavePolicy_RejectsNewLockChordButPreservesOriginal()
        {
            var original = new HotkeyConfig { Key = Key.CapsLock, ModifierKeys = ModifierKeys.Control, IsEnabled = true };
            var different = new HotkeyConfig { Key = Key.NumLock, IsEnabled = true };
            Assert.IsFalse(ProfileEditWindow.CanSaveHotkey(different, original, false));
            Assert.IsFalse(ProfileEditWindow.CanSaveHotkey(original, null, false));
            Assert.IsTrue(ProfileEditWindow.CanSaveHotkey(original.Clone(), original, false));
            Assert.IsTrue(ProfileEditWindow.CanSaveHotkey(different, original, true));
            Assert.IsTrue(ProfileEditWindow.CanSaveHotkey(new HotkeyConfig { Key = Key.F1 }, original, false));
        }

        private sealed class CaptureScope : IDisposable
        {
            public void Dispose() { }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void WindowRecorderBindings_UseCommittedPolicyForSyntheticCapture()
        {
            Exception failure = null;
            var owner = new Thread(() =>
            {
                try
                {
                    foreach (string name in new[] { "SettingsWindow", "ProfileEditWindow" })
                    {
                        var document = XDocument.Load(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", name + ".xaml")));
                        var markup = new XElement(document.Descendants().Single(e => e.Name.LocalName == "HotkeyEditorControl"));
                        XNamespace controls = "clr-namespace:DisplayProfileManager.UI.Controls;assembly=DisplayProfileManager";
                        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
                        markup.Name = controls + "HotkeyEditorControl";
                        markup.SetAttributeValue(XNamespace.Xmlns + "controls", controls.NamespaceName);
                        markup.SetAttributeValue("xmlns", "http://schemas.microsoft.com/winfx/2006/xaml/presentation");
                        markup.Attribute(xaml + "Name")?.Remove();
                        markup.Attribute("HotkeyChanged")?.Remove();
                        var editor = (HotkeyEditorControl)XamlReader.Parse(markup.ToString());
                        editor.CaptureScopeFactory = () => new CaptureScope();
                        HotkeyConfig captured = null;
                        editor.HotkeyChanged += (_, candidate) =>
                        {
                            captured = candidate;
                            editor.AcceptPendingHotkey(candidate);
                        };

                        foreach (bool allowed in new[] { false, true, false, true })
                        {
                            editor.DataContext = new AppSettings { AllowLockKeysAsHotkeys = allowed };
                            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                            Assert.AreEqual(allowed, editor.AllowLockKeys, name);
                            foreach (var key in new[] { Key.CapsLock, Key.NumLock, Key.Scroll, Key.LeftCtrl, Key.F1 })
                            {
                                captured = null;
                                Assert.IsTrue((bool)typeof(HotkeyEditorControl)
                                    .GetMethod("TryArm", BindingFlags.Instance | BindingFlags.NonPublic)
                                    .Invoke(editor, null));
                                editor.ProcessCaptureKey(key, ModifierKeys.Control | ModifierKeys.Shift);
                                bool expected = key == Key.F1 || (allowed && key != Key.LeftCtrl);
                                Assert.AreEqual(expected, captured != null, name + ": " + key);
                                if (expected)
                                {
                                    Assert.AreEqual(key, captured.Key);
                                    Assert.AreEqual(ModifierKeys.Control | ModifierKeys.Shift, captured.ModifierKeys);
                                }
                                editor.CancelCapture();
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(owner.Join(5000));
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CancelCapture_CommittedChordChangesDuringRecording_PreservesLatestChord()
        {
            Exception failure = null;
            var owner = new Thread(() =>
            {
                try
                {
                    var original = new HotkeyConfig(Key.F1, ModifierKeys.Control);
                    var restored = new HotkeyConfig(Key.CapsLock, ModifierKeys.Control);
                    var editor = new HotkeyEditorControl
                    {
                        HotkeyConfig = original,
                        CaptureScopeFactory = () => new CaptureScope()
                    };
                    Assert.IsTrue((bool)typeof(HotkeyEditorControl).GetMethod("TryArm", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(editor, null));

                    // A queued shortcut transaction can publish a new committed chord during capture
                    editor.HotkeyConfig = restored;
                    editor.CancelCapture();

                    Assert.AreEqual(restored, editor.HotkeyConfig);
                    Assert.AreEqual("Ctrl + Caps Lock", editor.HotkeyText);
                    Assert.IsTrue(editor.IsUnavailable);
                    Assert.IsFalse(editor.IsRecording);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.Start();
            Assert.IsTrue(owner.Join(5000));
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ConfiguredHotkeys_LockKeyWhenDisallowed_ShowsUnavailableAndKeepsBinding()
        {
            var hotkey = new HotkeyConfig(Key.CapsLock, ModifierKeys.None, true);

            Assert.IsTrue(SettingsWindow.ShouldShowConfiguredQuickSwitch(hotkey));
            Assert.IsTrue(SettingsWindow.IsHotkeyUnavailable(hotkey, allowLockKeys: false));
            Assert.IsFalse(SettingsWindow.IsHotkeyUnavailable(hotkey, allowLockKeys: true));
            Assert.AreEqual("(Unavailable)", SettingsWindow.FormatConfiguredHotkeyStatus(true, unavailable: true));
            Assert.AreEqual("(Enabled)", SettingsWindow.FormatConfiguredHotkeyStatus(true, unavailable: false));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ProfileEditor_UsesCaptureScopedDraftAcceptanceWithoutWindowLifetimeSuppression()
        {
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "ProfileEditWindow.xaml.cs")));

            StringAssert.Contains(code, "HotkeyEditor.CaptureScopeFactory = _suspendHotkeysForCapture;");
            StringAssert.Contains(code, "ProfileHotkeyEditor_HotkeyChanged");
            StringAssert.Contains(code, "HasQuickSwitchHotkeyConflict(candidate, quickSwitchHotkey)");
            StringAssert.Contains(code, "HotkeyEditor.AcceptPendingHotkey(candidate);");
            Assert.IsFalse(code.Contains("DisableProfileHotkeys", StringComparison.Ordinal));
            Assert.IsFalse(code.Contains("EnableProfileHotkeys", StringComparison.Ordinal));
        }

        private static string FindRepositoryFile(string relativePath)
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var directory = new DirectoryInfo(start);
                while (directory != null)
                {
                    string candidate = Path.Combine(directory.FullName, relativePath);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                    directory = directory.Parent;
                }
            }

            throw new FileNotFoundException($"Could not find repository file '{relativePath}'.");
        }
    }
}
