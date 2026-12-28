using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Tests.Helpers;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.UI;
using DisplayProfileManager.UI.Icons;
using DisplayProfileManager.UI.Windows;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class QuickSwitchPresentationPolicyTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchProfileRows_UseIndependentLayoutAndCustomIconSources()
        {
            string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml")));

            StringAssert.Contains(xaml, "Source=\"{Binding LayoutIcon}\"");
            StringAssert.Contains(xaml, "x:Name=\"ProfileNameRegion\"");
            StringAssert.Contains(xaml, "MaxWidth=\"{Binding ActualWidth, ElementName=ProfileNameRegion}\"");
            StringAssert.Contains(xaml, "HorizontalAlignment=\"Left\"");
            StringAssert.Contains(xaml, "TextTrimming=\"CharacterEllipsis\"");
            StringAssert.Contains(xaml, "Source=\"{Binding CustomIcon}\"");
            StringAssert.Contains(xaml, "Trigger Property=\"Source\" Value=\"{x:Null}\"");

            int name = xaml.IndexOf("Text=\"{Binding Name}\"", StringComparison.Ordinal);
            int customIcon = xaml.IndexOf("Source=\"{Binding CustomIcon}\"", name, StringComparison.Ordinal);
            Assert.IsTrue(name >= 0);
            Assert.IsTrue(customIcon > name);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SavedLayoutThumbnail_CloneGroup_RendersOneFilledFootprint()
        {
            var source = new DisplaySettingBuilder()
                .WithDeviceName("DISPLAY1")
                .WithName("Source")
                .WithPosition(0, 0)
                .WithResolution(1920, 1080)
                .Enabled()
                .WithCloneGroup("g")
                .AsCloneSource()
                .Build();
            var clone = new DisplaySettingBuilder()
                .WithDeviceName("DISPLAY2")
                .WithName("Clone")
                .WithPosition(0, 0)
                .WithResolution(1920, 1080)
                .Enabled()
                .WithCloneGroup("g")
                .Build();

            var image = (DrawingImage)SavedLayoutThumbnailRenderer.Create([source, clone], 22);
            var drawing = (DrawingGroup)image.Drawing;

            Assert.AreEqual(1, drawing.Children.Count);
            Assert.IsTrue(drawing.Children[0] is GeometryDrawing);
            var footprint = (GeometryDrawing)drawing.Children[0];
            Assert.IsNotNull(footprint.Brush);
            Assert.IsNull(footprint.Pen);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DetailsSmallIcon_IsCustomOnlyAndMainUsesDedicatedGeneratedLayout()
        {
            string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "MainWindow.xaml")));
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "MainWindow.xaml.cs")));

            StringAssert.Contains(xaml, "ConverterParameter=32");
            StringAssert.Contains(xaml, "SavedLayoutThumbnailConverter");
            StringAssert.Contains(xaml, "Binding Profile.Icon, Converter={StaticResource ProfileIconConverter}, ConverterParameter=16");
            StringAssert.Contains(code, "ProfileIconProvider.LoadImageSource(profile.Icon, 18)");
            Assert.IsFalse(code.Contains("LoadProfileImageSource", StringComparison.Ordinal));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchItem_ThemeChange_RedrawsOnlyTheLayoutImage()
        {
            var display = new DisplaySettingBuilder().WithDeviceName("DISPLAY1").WithResolution(1920, 1080).Enabled().Build();
            var item = new QuickSwitchItem(new Profile { Name = "Profile 1", DisplaySettings = [display] });
            var before = item.LayoutIcon;
            var changed = new List<string>();
            item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            item.RefreshLayoutIcon();

            Assert.IsNotNull(before);
            Assert.IsNull(item.CustomIcon);
            Assert.AreNotSame(before, item.LayoutIcon);
            CollectionAssert.AreEqual(new[] { nameof(QuickSwitchItem.LayoutIcon) }, changed);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchRefresh_NaturallySortsBeforeSelectionPolicy()
        {
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml.cs")));

            int sort = code.IndexOf(".OrderBy(profile => profile.Name, NaturalStringComparer.Instance)", StringComparison.Ordinal);
            int selection = code.IndexOf("QuickSwitchSelectionPolicy.GetInitialIndex(", StringComparison.Ordinal);

            Assert.IsTrue(sort >= 0);
            Assert.IsTrue(selection > sort);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitch_InitialContentRendered_DoesNotRebuildProfilesAfterReveal()
        {
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml.cs")));

            int renderedStart = code.IndexOf("protected override void OnContentRendered(EventArgs e)", StringComparison.Ordinal);
            int renderedEnd = code.IndexOf("protected override void OnDpiChanged", renderedStart, StringComparison.Ordinal);
            string rendered = code[renderedStart..renderedEnd];

            StringAssert.Contains(rendered, "base.OnContentRendered(e);");
            Assert.IsFalse(rendered.Contains("RefreshProfiles()", StringComparison.Ordinal));
            Assert.IsFalse(rendered.Contains("RevealPositionedSurface", StringComparison.Ordinal));
            Assert.IsFalse(rendered.Contains("TryFlushComposition", StringComparison.Ordinal));

            int refreshStart = code.IndexOf("internal void RefreshAndActivate()", StringComparison.Ordinal);
            int refreshEnd = code.IndexOf("event EventHandler IQuickSwitchOverlay.Closed", refreshStart, StringComparison.Ordinal);
            string refresh = code[refreshStart..refreshEnd];

            StringAssert.Contains(refresh, "RefreshProfiles()");
            StringAssert.Contains(code, "_profiles.ProfilesLoaded += _profileRefresh.OnProfilesLoaded;");
            StringAssert.Contains(code, "_profiles.ProfileAdded += _profileRefresh.OnProfileAdded;");
            StringAssert.Contains(code, "_profiles.ProfileUpdated += _profileRefresh.OnProfileUpdated;");
            StringAssert.Contains(code, "_profiles.ProfileDeleted += _profileRefresh.OnProfileDeleted;");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MainWindow_UsesCompactMinimumAndBalancedDetailsGeometry()
        {
            string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "MainWindow.xaml")));

            StringAssert.Contains(xaml, "MinWidth=\"700\"");
            StringAssert.Contains(xaml, "<ColumnDefinition Width=\"*\"/>");
            StringAssert.Contains(xaml, "<ColumnDefinition Width=\"16\"/>");
            StringAssert.Contains(xaml, "<ColumnDefinition Width=\"326\"/>");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitch_StaticFinalReveal_UsesOpacityAndPreShowParkingOnlyBeforeLoaded()
        {
            string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml")));
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml.cs")));

            StringAssert.Contains(xaml, "Opacity=\"0\"");

            int start = code.IndexOf("protected override void OnSourceInitialized", StringComparison.Ordinal);
            int end = code.IndexOf("protected override void OnContentRendered", start, StringComparison.Ordinal);
            string source = code[start..end];

            StringAssert.Contains(source, "QuickSwitchWindowPlacement.TryParkOffscreen");
            StringAssert.Contains(source, "Opacity = 0.0;");
            StringAssert.Contains(source, "Loaded += OnInitialLoaded;");
            Assert.IsFalse(source.Contains("TrySetApplicationCloak(", StringComparison.Ordinal));
            Assert.IsFalse(source.Contains("TryGetCloakFlags(", StringComparison.Ordinal));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitch_FirstShow_IsNonActivatingButExplicitPostShowActivationRemains()
        {
            string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml")));
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml.cs")));

            StringAssert.Contains(xaml, "ShowActivated=\"False\"");

            int refreshStart = code.IndexOf("internal void RefreshAndActivate()", StringComparison.Ordinal);
            int refreshEnd = code.IndexOf("event EventHandler IQuickSwitchOverlay.Closed", refreshStart, StringComparison.Ordinal);
            string refresh = code[refreshStart..refreshEnd];

            int dismissedGuard = refresh.IndexOf("if (_interaction.IsDismissed)", StringComparison.Ordinal);
            int show = refresh.IndexOf("Show();", StringComparison.Ordinal);
            int activationGate = refresh.LastIndexOf("TryActivateAfterReveal();", StringComparison.Ordinal);

            Assert.IsTrue(dismissedGuard >= 0);
            Assert.IsTrue(show > dismissedGuard);
            Assert.IsTrue(activationGate > show);

            int helperStart = code.IndexOf("private void TryActivateAfterReveal", StringComparison.Ordinal);
            int helperEnd = code.IndexOf("private void FailClosedStaging", helperStart, StringComparison.Ordinal);
            string helper = code[helperStart..helperEnd];

            int activate = helper.IndexOf("Activate();", StringComparison.Ordinal);
            int focus = helper.IndexOf("Focus();", StringComparison.Ordinal);
            int listFocus = helper.IndexOf("ProfileList.Focus();", StringComparison.Ordinal);

            Assert.IsTrue(activate >= 0);
            Assert.IsTrue(focus > activate);
            Assert.IsTrue(listFocus > focus);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitch_DeactivatedDismissal_UsesBackgroundPhysicalCloseOnly()
        {
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml.cs")));

            int start = code.IndexOf("private void Window_Deactivated", StringComparison.Ordinal);
            int end = code.IndexOf("private void RefreshProfilesOnDispatcher", start, StringComparison.Ordinal);
            string deactivated = code[start..end];

            StringAssert.Contains(deactivated, "_interaction.Dismiss(ScheduleDeactivationClose);");
            StringAssert.Contains(deactivated, "private void ScheduleDeactivationClose()");
            StringAssert.Contains(deactivated, "Dispatcher.BeginInvoke(");
            StringAssert.Contains(deactivated, "DispatcherPriority.Background");
            StringAssert.Contains(deactivated, "if (!IsLoaded || !IsVisible)");
            StringAssert.Contains(deactivated, "Close();");
            Assert.IsFalse(deactivated.Contains("_interaction.Dismiss();", StringComparison.Ordinal));
            Assert.IsFalse(deactivated.Contains("DispatcherPriority.Normal", StringComparison.Ordinal));
            Assert.IsFalse(deactivated.Contains("DispatcherPriority.Send", StringComparison.Ordinal));
            Assert.IsFalse(deactivated.Contains("DispatcherPriority.Loaded", StringComparison.Ordinal));
            Assert.IsFalse(deactivated.Contains("Timer", StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(deactivated.Contains("_desktopAcrylic", StringComparison.Ordinal));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitch_TranslucentThemeColor_BecomesOpaque() => Assert.AreEqual(Color.FromArgb(255, 10, 20, 30), QuickSwitchOverlayWindow.GetOpaqueFallbackColor(Color.FromArgb(56, 10, 20, 30)));

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitch_ThemeAndPreferenceRefresh_ReapplyOpaqueSurface()
        {
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml.cs")));

            int themeStart = code.IndexOf("private void OnThemeChanged", StringComparison.Ordinal);
            int themeEnd = code.IndexOf("private void RefreshGeneratedLayoutImages", themeStart, StringComparison.Ordinal);
            string theme = code[themeStart..themeEnd];
            StringAssert.Contains(theme, "RefreshGeneratedLayoutImages();");
            StringAssert.Contains(theme, "ApplyOpaqueBrushes();");

            int preferenceStart = code.IndexOf("private void OnUserPreferenceChanged", StringComparison.Ordinal);
            int preferenceEnd = code.IndexOf("private void RefreshOuterEdgePolicy", preferenceStart, StringComparison.Ordinal);
            string preference = code[preferenceStart..preferenceEnd];
            StringAssert.Contains(preference, "PositionOnWorkArea();");
            StringAssert.Contains(preference, "RefreshOuterEdgePolicy(");
            StringAssert.Contains(preference, "ApplyOpaqueBrushes();");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitch_ProfileListRemainsBoundedAndVerticallyScrollable()
        {
            string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml")));

            StringAssert.Contains(xaml, "MaxHeight=\"600\"");
            StringAssert.Contains(xaml, "x:Name=\"ProfileList\"");
            StringAssert.Contains(xaml, "MaxHeight=\"486\"");
            StringAssert.Contains(xaml, "ScrollViewer.VerticalScrollBarVisibility=\"Auto\"");
            StringAssert.Contains(xaml, "Style=\"{StaticResource OverlayScrollViewerStyle}\"");
            StringAssert.Contains(xaml, "presentation:SmoothScrollBehavior.IsEnabled=\"True\"");
            StringAssert.Contains(xaml, "Padding=\"0,0,12,0\"");
            StringAssert.Contains(xaml, "Margin=\"0,0,-12,0\"");
            StringAssert.Contains(xaml, "VerticalScrollBarVisibility=\"Auto\"");
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, true, true, 1.0, 1.0, 1.0)]
        [DataRow(true, false, true, 1.0, UiOpacity.Inactive, 1.0)]
        [DataRow(false, true, true, UiOpacity.Inactive, UiOpacity.Inactive, UiOpacity.Inactive)]
        [DataRow(false, false, true, UiOpacity.Inactive, UiOpacity.Inactive, UiOpacity.Inactive)]
        [DataRow(true, true, false, 1.0, 1.0, UiOpacity.Blocked)]
        [DataRow(false, false, false, UiOpacity.Inactive, UiOpacity.Inactive, UiOpacity.Blocked)]
        public void ResolveQuickSwitchOpacity_EachSwitch_DimsOnceAndBlocksOnlyAnEmptyHotkey(
            bool enabled,
            bool useActiveMonitor,
            bool hasHotkey,
            double section,
            double source,
            double clear)
        {
            Assert.AreEqual((section, source, clear), SettingsWindow.ResolveQuickSwitchOpacity(enabled, useActiveMonitor, hasHotkey));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchMonitorTargeting_SettingsUiAndHandlers_PreserveRetainedSource()
        {
            string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "SettingsWindow.xaml")));
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "SettingsWindow.xaml.cs")));

            StringAssert.Contains(xaml, "Content=\"Use active monitor\"");
            StringAssert.Contains(xaml, "Content=\"Mouse position\"");
            StringAssert.Contains(xaml, "Content=\"Window focus\"");
            StringAssert.Contains(xaml, "x:Name=\"QuickSwitchActiveMonitorSourcePanel\"");
            StringAssert.Contains(xaml, "Margin=\"20,0,0,8\"");

            StringAssert.Contains(code, "settings.QuickSwitchActiveMonitorSource == QuickSwitchActiveMonitorSource.MousePosition");
            StringAssert.Contains(code, "settings.QuickSwitchActiveMonitorSource == QuickSwitchActiveMonitorSource.WindowFocus");
            StringAssert.Contains(code, "SetQuickSwitchUseActiveMonitorAsync(");
            StringAssert.Contains(code, "SetQuickSwitchActiveMonitorSourceAsync(source)");
            Assert.IsFalse(code.Contains("_settingsService.Settings.QuickSwitchUseActiveMonitor =", StringComparison.Ordinal));
            Assert.IsFalse(code.Contains("_settingsService.Settings.QuickSwitchActiveMonitorSource =", StringComparison.Ordinal));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchMonitorTargeting_FirstShowCapturesSettingsAndOpenInstanceStaysStable()
        {
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml.cs")));

            int refreshStart = code.IndexOf("internal void RefreshAndActivate()", StringComparison.Ordinal);
            int refreshEnd = code.IndexOf("event EventHandler IQuickSwitchOverlay.Closed", refreshStart, StringComparison.Ordinal);
            string refresh = code[refreshStart..refreshEnd];
            StringAssert.Contains(refresh, "if (!IsVisible)");
            StringAssert.Contains(refresh, "QuickSwitchWindowPlacement.CaptureTarget(");
            StringAssert.Contains(refresh, "_settings.ShouldQuickSwitchUseActiveMonitor()");
            StringAssert.Contains(refresh, "_settings.GetQuickSwitchActiveMonitorSource()");

            int settingsStart = code.IndexOf("private void OnSettingsChanged", StringComparison.Ordinal);
            int settingsEnd = code.IndexOf("private void OnUserPreferenceChanged", settingsStart, StringComparison.Ordinal);
            string settingsChanged = code[settingsStart..settingsEnd];
            Assert.IsFalse(settingsChanged.Contains("CaptureTarget", StringComparison.Ordinal));
            Assert.IsFalse(settingsChanged.Contains("PositionOnWorkArea", StringComparison.Ordinal));

            int preferenceStart = code.IndexOf("private void OnUserPreferenceChanged", StringComparison.Ordinal);
            int preferenceEnd = code.IndexOf("private void RefreshOuterEdgePolicy", preferenceStart, StringComparison.Ordinal);
            string preference = code[preferenceStart..preferenceEnd];
            StringAssert.Contains(preference, "CaptureForWindow(this)");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitchMonitorTargeting_ProvidersAndSharedCapture_ArePinned()
        {
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchWindowPlacement.cs")));

            StringAssert.Contains(code, "MonitorFromPoint(origin, MonitorDefaultToPrimary)");
            StringAssert.Contains(code, "GetCursorPos(out var point)");
            StringAssert.Contains(code, "MonitorFromPoint(point, MonitorDefaultToNearest)");
            StringAssert.Contains(code, "GetForegroundWindow()");
            StringAssert.Contains(code, "MonitorFromWindow(hwnd, MonitorDefaultToNearest)");
            StringAssert.Contains(code, "return Capture(");
            StringAssert.Contains(code, "uint dpi = GetEffectiveDpi(monitor)");
            StringAssert.Contains(code, "ProbeSelectedMonitorShellTaskbar(monitor, monitorRect)");
            StringAssert.Contains(code, "FindWindow(\"Shell_TrayWnd\", null)");
            StringAssert.Contains(code, "FindWindowEx(IntPtr.Zero, previous, \"Shell_SecondaryTrayWnd\", null)");
            Assert.IsFalse(code.Contains("AbmGetTaskbarPos", StringComparison.OrdinalIgnoreCase));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void QuickSwitch_LoadedSubscription_FollowsOpaqueFrameInitialization()
        {
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "UI", "Windows", "QuickSwitchOverlayWindow.xaml.cs")));

            int sourceStart = code.IndexOf("protected override void OnSourceInitialized", StringComparison.Ordinal);
            int sourceEnd = code.IndexOf("protected override void OnContentRendered", sourceStart, StringComparison.Ordinal);
            string source = code[sourceStart..sourceEnd];

            int frame = source.IndexOf("TryPrepareQuickSwitchNativeFrame(hwnd)", StringComparison.Ordinal);
            int opaque = source.IndexOf("ApplyOpaqueBrushes();", StringComparison.Ordinal);
            int loaded = source.IndexOf("Loaded += OnInitialLoaded;", StringComparison.Ordinal);

            Assert.IsTrue(frame >= 0);
            Assert.IsTrue(opaque > frame);
            Assert.IsTrue(loaded > opaque);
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

            throw new FileNotFoundException($"Repository file not found: {relativePath}");
        }
    }
}
