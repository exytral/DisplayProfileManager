using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Pointer.Models;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.UI.Presentation;
using DisplayProfileManager.UI.Windows;
using DisplayProfileManager.Vrr.Models;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    [TestCategory("Unit")]
    public class SegmentedButtonTests
    {
        [TestMethod]
        public void SelectSegment_SelectsOnlyTheMatchingTag()
        {
            RunSta(() =>
            {
                var selector = CreateSelector();
                Assert.IsNull(ProfileEditWindow.GetSelectedSegment(selector));

                ProfileEditWindow.SelectSegment(selector, "true");
                Assert.AreEqual("True", ProfileEditWindow.GetSelectedSegment(selector));

                ProfileEditWindow.SelectSegment(selector, "False");
                Assert.AreEqual("False", ProfileEditWindow.GetSelectedSegment(selector));
                Assert.AreEqual(1, ((Panel)selector.Child).Children.OfType<RadioButton>().Count(segment => segment.IsChecked == true));

                ProfileEditWindow.SelectSegment(selector, "missing");
                Assert.IsNull(ProfileEditWindow.GetSelectedSegment(selector));
            });
        }

        [TestMethod]
        [DataRow("Light")]
        [DataRow("Dark")]
        [DataRow("Black")]
        public void SegmentStyle_UsesThemeColorsForTheSelectedSegment(string theme)
        {
            RunSta(() =>
            {
                var selector = CreateSelector();
                selector.Resources.MergedDictionaries.Add(LoadTheme(theme));
                selector.Resources.MergedDictionaries.Add(LoadTheme("Base"));
                selector.Style = (Style)selector.FindResource("SegmentedButtonStyle");
                foreach (var segment in ((Panel)selector.Child).Children.OfType<RadioButton>())
                    segment.Style = (Style)selector.FindResource("SegmentStyle");

                ProfileEditWindow.SelectSegment(selector, "True");
                selector.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                selector.Arrange(new Rect(selector.DesiredSize));
                selector.UpdateLayout();

                var segments = ((Panel)selector.Child).Children.OfType<RadioButton>().ToArray();
                Assert.AreSame(selector.FindResource("ComboBoxBackgroundBrush"), selector.Background);
                Assert.AreSame(selector.FindResource("ButtonForegroundBrush"), segments[0].Foreground);
                Assert.AreSame(selector.FindResource("PrimaryTextBrush"), segments[1].Foreground);
                Assert.AreSame(selector.FindResource("ButtonBackgroundBrush"), SegmentBackground(segments[0]));
                Assert.AreNotSame(selector.FindResource("ButtonBackgroundBrush"), SegmentBackground(segments[1]));
            });
        }

        [TestMethod]
        public void SegmentStyle_DisabledAndFocusedStatesStayDistinct()
        {
            RunSta(() =>
            {
                var selector = CreateSelector();
                selector.Resources.MergedDictionaries.Add(LoadTheme("Dark"));
                selector.Resources.MergedDictionaries.Add(LoadTheme("Base"));
                selector.Resources["ButtonBackgroundBrush"] = new SolidColorBrush(Colors.Orange);
                selector.Resources["ButtonForegroundBrush"] = new SolidColorBrush(Colors.Navy);
                foreach (var segment in ((Panel)selector.Child).Children.OfType<RadioButton>())
                    segment.Style = (Style)selector.FindResource("SegmentStyle");

                ProfileEditWindow.SelectSegment(selector, "True");
                selector.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var selected = ((Panel)selector.Child).Children.OfType<RadioButton>().First();
                Assert.AreSame(selector.Resources["ButtonBackgroundBrush"], SegmentBackground(selected));
                Assert.AreSame(selector.Resources["ButtonForegroundBrush"], selected.Foreground);

                selector.IsEnabled = false;
                Assert.AreSame(selector.FindResource("ComboBoxHoverBackgroundBrush"), SegmentBackground(selected));
                Assert.AreSame(selector.FindResource("TertiaryTextBrush"), selected.Foreground);

                var focus = selected.Template.Triggers
                    .OfType<MultiTrigger>()
                    .Single(trigger => trigger.Conditions.Any(condition => condition.Property == UIElement.IsKeyboardFocusedProperty));
                Assert.IsTrue(focus.Setters
                    .OfType<Setter>()
                    .Any(setter => setter.Property == Border.BorderBrushProperty && setter.TargetName == "SegmentBorder"));
            });
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void SegmentSlide_MovesTheSelectionOnlyWhenAnimationsAreOn(bool animationsOn)
        {
            RunSta(() =>
            {
                SelectionMotion.ClientAreaAnimationOverrideForTests = animationsOn;
                try
                {
                    var selector = CreateSelector();
                    selector.Resources.MergedDictionaries.Add(LoadTheme("Dark"));
                    selector.Resources.MergedDictionaries.Add(LoadTheme("Base"));
                    var segments = ((Panel)selector.Child).Children.OfType<RadioButton>().ToArray();
                    foreach (var segment in segments)
                        segment.Style = (Style)selector.FindResource("SegmentStyle");

                    SegmentSlideBehavior.SetIsEnabled(selector, true);
                    segments[0].IsChecked = true;
                    selector.Measure(new Size(200, 32));
                    selector.Arrange(new Rect(0, 0, 200, 32));
                    Assert.IsNull(Slide(segments[0]));

                    segments[1].IsChecked = true;
                    var slide = Slide(segments[1]);
                    Assert.AreEqual(animationsOn, slide != null);
                    if (animationsOn)
                    {
                        Assert.IsTrue(slide.HasAnimatedProperties);
                        Assert.AreEqual(0.0, slide.GetAnimationBaseValue(TranslateTransform.XProperty));
                    }

                    segments[1].IsChecked = false;
                    selector.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    segments[0].IsChecked = true;
                    Assert.IsNull(Slide(segments[0]));

                    SegmentSlideBehavior.SetIsEnabled(selector, false);
                    segments[1].IsChecked = true;
                    Assert.AreSame(slide, Slide(segments[1]));
                }
                finally
                {
                    SelectionMotion.ClientAreaAnimationOverrideForTests = null;
                }
            });
        }

        [TestMethod]
        [DataRow(true, 1.0, "ButtonBackgroundBrush", "ButtonForegroundBrush")]
        [DataRow(false, 0.0, "ButtonBackgroundBrush", "ButtonForegroundBrush")]
        [DataRow(null, 1.0, null, "PrimaryTextBrush")]
        public void CheckBoxStyle_ShowsEachState(bool? state, double opacity, string fill, string stroke)
        {
            RunSta(() =>
            {
                var checkBox = new CheckBox { IsThreeState = true, IsChecked = state };
                var host = new Grid { Children = { checkBox } };
                host.Resources.MergedDictionaries.Add(LoadTheme("Dark"));
                host.Resources.MergedDictionaries.Add(LoadTheme("Base"));
                host.Measure(new Size(100, 100));
                host.Arrange(new Rect(0, 0, 100, 100));

                var checkFill = (Border)checkBox.Template.FindName("CheckFill", checkBox);
                Assert.AreEqual(opacity, checkFill.Opacity);
                Assert.AreSame(fill == null ? Brushes.Transparent : host.FindResource(fill), checkFill.Background);
                Assert.AreSame(host.FindResource(stroke), ((System.Windows.Shapes.Path)checkFill.Child).Stroke);
            });
        }

        [TestMethod]
        [DataRow(true, false, true, true, true)]
        [DataRow(false, false, true, true, true)]
        [DataRow(true, true, true, true, true)]
        [DataRow(null, true, true, true, true)]
        [DataRow(false, true, true, true, false)]
        [DataRow(true, false, false, true, false)]
        [DataRow(true, false, true, false, false)]
        public void CheckBoxFade_RunsOnlyForVisibleChanges(bool? state, bool threeState, bool animationsOn, bool loaded, bool fades)
        {
            RunSta(() =>
            {
                SelectionMotion.ClientAreaAnimationOverrideForTests = animationsOn;
                try
                {
                    var checkBox = new CheckBox { IsThreeState = threeState, IsChecked = state };
                    var host = new Grid { Children = { checkBox } };
                    host.Resources.MergedDictionaries.Add(LoadTheme("Dark"));
                    host.Resources.MergedDictionaries.Add(LoadTheme("Base"));
                    using var source = loaded
                        ? new HwndSource(new HwndSourceParameters("Fade") { WindowStyle = 0, Width = 100, Height = 100 }) { RootVisual = host }
                        : null;
                    host.Measure(new Size(100, 100));
                    host.Arrange(new Rect(0, 0, 100, 100));
                    host.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    Assert.AreEqual(loaded, checkBox.IsLoaded);

                    SelectionMotion.FadeChange(checkBox);
                    Assert.AreEqual(fades, ((UIElement)checkBox.Template.FindName("CheckFill", checkBox)).HasAnimatedProperties);
                }
                finally
                {
                    SelectionMotion.ClientAreaAnimationOverrideForTests = null;
                }
            });
        }

        [TestMethod]
        public void EditorSegments_UseKnownTagsAndHandlers()
        {
            XNamespace ui = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            var document = XDocument.Load(FindFile(Path.Combine("UI", "Windows", "ProfileEditWindow.xaml")));
            foreach (var (name, tags, handler) in new[]
            {
                ("VrrModeSelector", "DontChange,Off,OnFullscreenOnly,On", "VrrModeSegment_Checked"),
                ("PointerPrecisionSelector", "True,False", "MouseOptionSegment_Checked"),
                ("PrimaryButtonSelector", "False,True", "MouseOptionSegment_Checked"),
                ("MouseTrailsSelector", "0,2,3,4,5,6,7", "MouseOptionSegment_Checked")
            })
            {
                var segments = document
                    .Descendants(ui + "Border")
                    .Single(border => (string)border.Attribute("Name") == name)
                    .Descendants(ui + "RadioButton")
                    .ToList();
                Assert.AreEqual(tags, string.Join(",", segments.Select(segment => (string)segment.Attribute("Tag"))));
                Assert.IsTrue(segments.All(segment => (string)segment.Attribute("Checked") == handler));
                Assert.AreEqual(1, segments.Select(segment => (string)segment.Attribute("GroupName")).Distinct().Count());
            }
        }

        [TestMethod]
        public void EditorSegments_LoadWithoutApplyingAndSaveUserChanges()
        {
            RunSta(() =>
            {
                var window = (ProfileEditWindow)RuntimeHelpers.GetUninitializedObject(typeof(ProfileEditWindow));
                foreach (var field in typeof(ProfileEditWindow).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
                {
                    if (typeof(FrameworkElement).IsAssignableFrom(field.FieldType) &&
                        field.FieldType.Assembly == typeof(Border).Assembly &&
                        !field.FieldType.IsAbstract)
                        field.SetValue(window, Activator.CreateInstance(field.FieldType));
                }

                SetField(window, "_profile", new Profile("Profile"));
                var precision = CreateSelector();
                var button = CreateSelector();
                SetField(window, "PointerPrecisionSelector", precision);
                SetField(window, "PrimaryButtonSelector", button);
                var trails = CreateSelector();
                foreach (string tag in new[] { "0", "2" })
                    ((Panel)trails.Child).Children.Add(new RadioButton { Tag = tag });
                SetField(window, "MouseTrailsSelector", trails);

                var changed = (RoutedEventHandler)Delegate.CreateDelegate(typeof(RoutedEventHandler), window, "MouseOptionSegment_Checked");
                foreach (var segment in new[] { precision, button, trails }.SelectMany(selector => ((Panel)selector.Child).Children.OfType<RadioButton>()))
                    segment.Checked += changed;

                var applyChanged = (RoutedEventHandler)Delegate.CreateDelegate(typeof(RoutedEventHandler), window, "MouseOptionCheckBox_Changed");
                foreach (string name in new[] { "ApplyPointerPrecisionCheckBox", "ApplySwapButtonsCheckBox", "ApplyMouseTrailsCheckBox" })
                    ((CheckBox)Field(name).GetValue(window)).Checked += applyChanged;

                SetField(window, "_suppressDeviceSettingEvents", true);
                Invoke(window, "LoadMouseSettingsIntoUi", new MouseSetting { EnhancePointerPrecision = false, SwapButtons = true, MouseTrails = 12 });
                SetField(window, "_suppressDeviceSettingEvents", false);

                var saved = (MouseSetting)Invoke(window, "ReadMouseSettingsFromUi");
                Assert.IsFalse(saved.Enabled);
                Assert.IsFalse(saved.ApplyPointerPrecision);
                Assert.IsFalse(saved.EnhancePointerPrecision);
                Assert.IsFalse(saved.ApplySwapButtons);
                Assert.IsTrue(saved.SwapButtons);
                Assert.IsFalse(saved.ApplyMouseTrails);
                Assert.AreEqual(12, saved.MouseTrails);

                ProfileEditWindow.SelectSegment(precision, "True");
                saved = (MouseSetting)Invoke(window, "ReadMouseSettingsFromUi");
                Assert.IsTrue(saved.Enabled);
                Assert.IsTrue(saved.ApplyPointerPrecision);
                Assert.IsTrue(saved.EnhancePointerPrecision);
                Assert.IsFalse(saved.ApplySwapButtons);

                ProfileEditWindow.SelectSegment(button, "False");
                saved = (MouseSetting)Invoke(window, "ReadMouseSettingsFromUi");
                Assert.IsTrue(saved.ApplySwapButtons);
                Assert.IsFalse(saved.SwapButtons);
                Assert.IsFalse(saved.ApplyMouseTrails);

                ProfileEditWindow.SelectSegment(trails, "2");
                saved = (MouseSetting)Invoke(window, "ReadMouseSettingsFromUi");
                Assert.IsTrue(saved.ApplyMouseTrails);
                Assert.AreEqual(2, saved.MouseTrails);

                Invoke(window, "LoadMouseSettingsIntoUi", new MouseSetting { MouseTrails = 2 });
                Assert.HasCount(4, ((Panel)trails.Child).Children.OfType<RadioButton>().ToList());
            });
        }

        [TestMethod]
        public void GlobalGSyncSegments_LoadSilentlyAndReportUserChanges()
        {
            RunSta(() =>
            {
                var window = (ProfileEditWindow)RuntimeHelpers.GetUninitializedObject(typeof(ProfileEditWindow));
                var status = new TextBlock { Text = "Ready" };
                var panel = new UniformGrid { Rows = 1 };
                var changed = (RoutedEventHandler)Delegate.CreateDelegate(typeof(RoutedEventHandler), window, "VrrModeSegment_Checked");
                foreach (string tag in new[] { "DontChange", "Off", "OnFullscreenOnly", "On" })
                {
                    var segment = new RadioButton { Tag = tag };
                    segment.Checked += changed;
                    panel.Children.Add(segment);
                }

                var selector = new Border { Child = panel };
                SetField(window, "VrrModeSelector", selector);
                SetField(window, "StatusTextBlock", status);

                foreach (var mode in new VrrMode?[] { VrrMode.Off, VrrMode.OnFullscreenOnly, VrrMode.On, null })
                {
                    Invoke(window, "SelectVrrMode", mode);
                    Assert.AreEqual(mode, (VrrMode?)Invoke(window, "GetSelectedVrrMode"));
                    Assert.AreEqual("Ready", status.Text);
                }

                foreach (var (tag, mode, label) in new (string, VrrMode?, string)[]
                {
                    ("Off", VrrMode.Off, "Off"),
                    ("OnFullscreenOnly", VrrMode.OnFullscreenOnly, "Fullscreen"),
                    ("On", VrrMode.On, "Fullscreen + Windowed"),
                    ("DontChange", null, "Skip")
                })
                {
                    ProfileEditWindow.SelectSegment(selector, tag);
                    Assert.AreEqual(mode, (VrrMode?)Invoke(window, "GetSelectedVrrMode"));
                    Assert.AreEqual($"Global G-SYNC: {label}", status.Text);
                }
            });
        }

        private static FieldInfo Field(string name) => typeof(ProfileEditWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

        private static void SetField(ProfileEditWindow window, string name, object value) => Field(name).SetValue(window, value);

        private static object Invoke(ProfileEditWindow window, string name, params object[] arguments) => typeof(ProfileEditWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, arguments);

        private static Brush SegmentBackground(RadioButton segment) => ((Border)segment.Template.FindName("Selection", segment)).Background;

        private static TranslateTransform Slide(RadioButton segment)
        {
            var selection = (Border)segment.Template.FindName("Selection", segment);
            return (selection.RenderTransform as TransformGroup)?.Children.OfType<TranslateTransform>().Single();
        }

        private static Border CreateSelector()
        {
            var panel = new UniformGrid { Rows = 1 };
            panel.Children.Add(new RadioButton { Content = "On", Tag = "True" });
            panel.Children.Add(new RadioButton { Content = "Off", Tag = "False" });
            return new Border { Child = panel };
        }

        private static ResourceDictionary LoadTheme(string name) => (ResourceDictionary)XamlReader.Parse(File.ReadAllText(FindFile(Path.Combine("UI", "Themes", name + ".xaml"))));

        private static string FindFile(string relativePath)
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            {
                string path = Path.Combine(directory.FullName, "DisplayProfileManager", relativePath);
                if (File.Exists(path))
                {
                    return path;
                }
            }

            throw new FileNotFoundException(relativePath);
        }

        private static void RunSta(Action action)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
