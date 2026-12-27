using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.UI.Controls;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class HotkeyRecorderTests
    {
        private static readonly HotkeyConfig _saved = new(Key.F1, ModifierKeys.Control);

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, "Shortcut set to Ctrl + F1. Focus to record a different shortcut.")]
        [DataRow(false, "Hotkey recorder. Focus to record a shortcut.")]
        public void Focus_SuspendsHotkeysBeforeRecording(bool assigned, string idleHelp)
        {
            Run(assigned ? _saved : new HotkeyConfig(), recorder =>
            {
                Assert.AreEqual(assigned ? "✓" : "", recorder.Icon.Text);
                Assert.AreEqual(idleHelp, recorder.HelpText);
                recorder.Editor.CaptureScopeFactory = () =>
                {
                    Assert.IsFalse(recorder.Editor.IsRecording);
                    return recorder.Suspend();
                };

                recorder.Focus();

                Assert.AreEqual(1, recorder.Suspended);
                Assert.IsTrue(recorder.Editor.IsRecording);
                Assert.AreEqual("Recording shortcut…", recorder.Editor.HotkeyText);
                Assert.AreEqual("Recording shortcut. Press shortcut. Escape cancels.", recorder.HelpText);
                Assert.AreEqual("●", recorder.Icon.Text);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Focus_WhenHotkeysCannotBeSuspended_DoesNotRecord()
        {
            Run(_saved, recorder =>
            {
                recorder.Editor.CaptureScopeFactory = () => throw new InvalidOperationException();
                recorder.Focus();
                Assert.IsFalse(recorder.Editor.IsRecording);
                Assert.AreEqual("⚠", recorder.Icon.Text);
                Assert.AreEqual("Shortcut recording unavailable.", recorder.Editor.RecorderHelpText);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(Key.Escape, true)]
        [DataRow(Key.Tab, false)]
        public void CancelKey_KeepsTheSavedShortcut(Key key, bool handled)
        {
            Run(_saved, recorder =>
            {
                recorder.Focus();
                Assert.AreEqual(handled, recorder.Press(key));
                recorder.AssertIdle(_saved, "✓");

                Assert.IsFalse(recorder.Press(Key.Tab));
                recorder.AssertIdle(_saved, "✓");
                Assert.AreEqual(0, recorder.Changes);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void LostFocus_CancelsRecordingButNotAPendingSave()
        {
            Run(_saved, recorder =>
            {
                recorder.Focus();
                recorder.LoseFocus();
                recorder.AssertIdle(_saved, "✓");

                recorder.Focus();
                recorder.Editor.ProcessCaptureKey(Key.F2, ModifierKeys.Alt);
                recorder.LoseFocus();
                Assert.AreEqual(1, recorder.Suspended);
                Assert.IsTrue(recorder.Editor.IsCommitPending);

                recorder.Editor.AcceptPendingHotkey();
                recorder.AssertIdle(new HotkeyConfig(Key.F2, ModifierKeys.Alt), "✓");
                Assert.AreEqual(1, recorder.Changes);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void HeldModifiers_AreShownUntilAKeyCompletesTheShortcut()
        {
            Run(_saved, recorder =>
            {
                recorder.Focus();
                recorder.Editor.ProcessCaptureKey(Key.LeftCtrl, ModifierKeys.Control | ModifierKeys.Shift);
                Assert.AreEqual("Ctrl + Shift + …", recorder.Editor.HotkeyText);
                recorder.Editor.ProcessCaptureKey(Key.LeftCtrl, ModifierKeys.None);
                Assert.AreEqual("Recording shortcut…", recorder.Editor.HotkeyText);
                Assert.AreEqual(0, recorder.Changes);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RejectedShortcut_RestoresTheSavedOneAndShowsTheConflictUntilTheNextRecording()
        {
            Run(_saved, recorder =>
            {
                recorder.Focus();
                recorder.Editor.ProcessCaptureKey(Key.F2, ModifierKeys.Alt);
                recorder.Editor.RejectPendingHotkey(_saved, "Profile 1");
                recorder.AssertIdle(_saved, "⚠");
                Assert.AreEqual("Shortcut conflict. Profile 1", recorder.Editor.RecorderHelpText);

                recorder.Focus();
                Assert.AreEqual("●", recorder.Icon.Text);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Pulse_RunsOnlyWhileRecordingWithAnimationsAndNormalContrast()
        {
            Run(_saved, recorder =>
            {
                recorder.Set(nameof(HotkeyEditorControl.IsHighContrast), false);
                recorder.Set(nameof(HotkeyEditorControl.AreAnimationsEnabled), true);
                recorder.AssertPulse(false);

                recorder.Focus();
                recorder.AssertPulse(true);

                recorder.Set(nameof(HotkeyEditorControl.AreAnimationsEnabled), false);
                recorder.AssertPulse(false);
                recorder.Set(nameof(HotkeyEditorControl.AreAnimationsEnabled), true);
                recorder.AssertPulse(true);

                recorder.Set(nameof(HotkeyEditorControl.IsHighContrast), true);
                recorder.AssertPulse(false);
                recorder.Set(nameof(HotkeyEditorControl.IsHighContrast), false);

                recorder.Press(Key.Escape);
                recorder.AssertPulse(false);
                Assert.AreEqual(1.0, recorder.Icon.Opacity);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void HighContrast_UsesSystemColorsAndKeepsTheStateIcon()
        {
            Run(_saved, recorder =>
            {
                recorder.Set(nameof(HotkeyEditorControl.IsHighContrast), true);
                recorder.Focus();
                Assert.AreEqual("●", recorder.Icon.Text);
                Assert.AreEqual(SystemColors.WindowTextColor, ((SolidColorBrush)recorder.Icon.Foreground).Color);
                Assert.AreEqual(SystemColors.WindowColor, ((SolidColorBrush)recorder.Frame.Background).Color);
                Assert.AreEqual(SystemColors.HighlightColor, ((SolidColorBrush)recorder.Frame.BorderBrush).Color);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void EveryState_KeepsTheSameSize()
        {
            Run(_saved, recorder =>
            {
                var size = recorder.Frame.RenderSize;
                Assert.IsTrue(size.Width > 0 && size.Height > 0);
                recorder.Focus();
                Assert.AreEqual(size, recorder.Frame.RenderSize);
                recorder.Editor.ProcessCaptureKey(Key.F2, ModifierKeys.Alt);
                recorder.Editor.RejectPendingHotkey(_saved, "Profile 1");
                recorder.Update();
                Assert.AreEqual(size, recorder.Frame.RenderSize);
                recorder.Set(nameof(HotkeyEditorControl.IsHighContrast), true);
                Assert.AreEqual(size, recorder.Frame.RenderSize);
                Assert.AreEqual(new Thickness(1), recorder.Frame.BorderThickness);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(MouseButton.Left)]
        [DataRow(MouseButton.Right)]
        public void ClearButton_PressedButNotClicked_CancelsRecording(MouseButton mouse)
        {
            Run(_saved, recorder =>
            {
                var button = new Button();
                recorder.Editor.AttachClearButton(button);
                recorder.Focus();
                Recorder.Press(button, mouse);
                Assert.AreEqual(mouse == MouseButton.Left, recorder.Editor.IsCommitPending);
                recorder.ReleaseCapture(button);
                recorder.LoseFocus();
                recorder.AssertIdle(_saved, "✓");
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ClearButton_Clicked_KeepsTheSavePendingUntilItIsAccepted()
        {
            Run(_saved, recorder =>
            {
                Assert.AreEqual(Visibility.Collapsed, recorder.Placeholder.Visibility);
                var button = new Button();
                recorder.Editor.AttachClearButton(button);
                recorder.Focus();
                Recorder.Press(button, MouseButton.Left);

                // A button releases the mouse before it raises Click
                Recorder.RaiseLostCapture(button);
                Assert.IsTrue(recorder.Editor.TakeExternalCommit());
                recorder.Update();
                Assert.IsTrue(recorder.Editor.IsCommitPending);
                Assert.AreEqual(1, recorder.Suspended);

                recorder.Editor.AcceptPendingHotkey(new HotkeyConfig());
                recorder.AssertIdle(new HotkeyConfig(), "");
                Assert.AreEqual(Visibility.Visible, recorder.Placeholder.Visibility);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MouseDown_AfterEscape_RecordsAgain()
        {
            Run(_saved, recorder =>
            {
                recorder.Focus();
                recorder.Press(Key.Escape);
                recorder.ClickBox();
                Assert.IsTrue(recorder.Editor.IsRecording);
                Assert.AreEqual(1, recorder.Suspended);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void WindowsSettingChange_UpdatesContrastAndAnimations()
        {
            Run(_saved, recorder =>
            {
                recorder.Set(nameof(HotkeyEditorControl.IsHighContrast), !SystemParameters.HighContrast);
                recorder.Set(nameof(HotkeyEditorControl.AreAnimationsEnabled), !SystemParameters.ClientAreaAnimation);

                Recorder.RaiseWindowsSettingChange(nameof(SystemParameters.HighContrast));
                Assert.AreEqual(SystemParameters.HighContrast, recorder.Editor.IsHighContrast);
                Assert.AreNotEqual(SystemParameters.ClientAreaAnimation, recorder.Editor.AreAnimationsEnabled);

                Recorder.RaiseWindowsSettingChange(nameof(SystemParameters.ClientAreaAnimation));
                Assert.AreEqual(SystemParameters.ClientAreaAnimation, recorder.Editor.AreAnimationsEnabled);
            });
        }

        private static void Run(HotkeyConfig hotkey, Action<Recorder> test)
        {
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using var recorder = new Recorder(hotkey);
                    test(recorder);
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)));
            failure?.Throw();
        }

        private sealed class Recorder : IDisposable
        {
            private readonly HwndSource _source;
            private readonly TextBox _box;

            public Recorder(HotkeyConfig hotkey)
            {
                Editor = new HotkeyEditorControl { HotkeyConfig = hotkey, Width = 300, CaptureScopeFactory = Suspend };
                Editor.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/DisplayProfileManager;component/UI/Themes/Base.xaml") });
                Editor.HotkeyChanged += (_, _) => Changes++;
                _source = new HwndSource(new HwndSourceParameters("Hotkey recorder test", 300, 40) { WindowStyle = 0 }) { RootVisual = Editor };
                Update();
                _box = (TextBox)Editor.FindName("HotkeyTextBox");
                Icon = (TextBlock)_box.Template.FindName("IconText", _box);
                Placeholder = (TextBlock)_box.Template.FindName("PlaceholderText", _box);
                Frame = (Border)_box.Template.FindName("BorderElement", _box);
            }

            public HotkeyEditorControl Editor { get; }
            public TextBlock Icon { get; }
            public TextBlock Placeholder { get; }
            public Border Frame { get; }
            private bool IsPulsing => DependencyPropertyHelper.GetValueSource(Icon, UIElement.OpacityProperty).IsAnimated;
            public int Suspended { get; private set; }
            public int Changes { get; private set; }
            public string HelpText => AutomationProperties.GetHelpText(_box);

            public IDisposable Suspend()
            {
                Suspended++;
                return new Scope(() => Suspended--);
            }

            public void Focus() => Raise(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, null, _box) { RoutedEvent = Keyboard.GotKeyboardFocusEvent });

            public void LoseFocus() => Raise(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, _box, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });

            public bool Press(Key key) => Raise(new KeyEventArgs(Keyboard.PrimaryDevice, _source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

            public static void Press(Button button, MouseButton mouse) => button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, mouse) { RoutedEvent = Mouse.PreviewMouseDownEvent });

            public static void RaiseLostCapture(Button button) => button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.LostMouseCaptureEvent });

            public static void RaiseWindowsSettingChange(string property)
            {
                // Raised through the real event, so the test also covers the subscription
                var field = typeof(SystemParameters).GetField("StaticPropertyChanged", BindingFlags.Static | BindingFlags.NonPublic);
                ((PropertyChangedEventHandler)field.GetValue(null)).Invoke(null, new PropertyChangedEventArgs(property));
            }

            public void ReleaseCapture(Button button)
            {
                RaiseLostCapture(button);
                Update();
            }

            public void ClickBox() => Raise(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });

            public void Set(string property, bool value)
            {
                typeof(HotkeyEditorControl).GetProperty(property).GetSetMethod(nonPublic: true).Invoke(Editor, [value]);
                Update();
            }

            public void AssertIdle(HotkeyConfig expected, string icon)
            {
                Update();
                Assert.AreEqual(0, Suspended);
                Assert.IsFalse(Editor.IsRecording);
                Assert.IsFalse(Editor.IsCommitPending);
                Assert.AreEqual(expected, Editor.HotkeyConfig);
                Assert.AreEqual(expected.Key == Key.None ? "" : expected.ToString(), Editor.HotkeyText);
                Assert.AreEqual(icon, Icon.Text);
            }

            public void AssertPulse(bool expected)
            {
                // An animation starts and stops on the next frame
                var timeout = Stopwatch.StartNew();
                while (IsPulsing != expected && timeout.Elapsed < TimeSpan.FromSeconds(2))
                {
                    Thread.Sleep(5);
                    Update();
                }

                Assert.AreEqual(expected, IsPulsing);
            }

            public void Update()
            {
                Editor.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            }

            public void Dispose() => _source.Dispose();

            private bool Raise(RoutedEventArgs e)
            {
                _box.RaiseEvent(e);
                Update();
                return e.Handled;
            }
        }

        private sealed class Scope(Action release) : IDisposable
        {
            public void Dispose() => release();
        }
    }
}
