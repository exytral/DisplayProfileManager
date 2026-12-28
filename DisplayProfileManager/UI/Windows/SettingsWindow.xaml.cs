using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;

using NLog;

using DisplayProfileManager.Application;
using DisplayProfileManager.Common;
using DisplayProfileManager.Hotkeys;
using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Integration;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Models;
using DpmKeyConverter = DisplayProfileManager.Hotkeys.Interop.KeyConverter;

namespace DisplayProfileManager.UI.Windows
{
    public partial class SettingsWindow : Window
    {
        private const string ReleasesPageUrl = "https://github.com/exytral/DisplayProfileManager/releases";
        private static readonly Logger _logger = LoggerHelper.GetLogger();
        private readonly SettingsService _settingsService;
        private readonly SettingsCoordinator _settingsCoordinator;
        private readonly IThemeService _themeService;
        private readonly ProfileService _profileService;
        private readonly Func<IDisposable> _suspendHotkeysForCapture;
        private readonly Func<HotkeyCoordinator> _getHotkeyCoordinator;
        private readonly AboutUpdateCheckCoordinator _aboutUpdateCheckCoordinator;
        private UpdateCheckResult _latestAvailableUpdate;
        private bool _hasManualUpdateResult;
        private bool _isClosed;
        private Task _startupChoiceSave = Task.CompletedTask;
        private bool _isLoadingSettings;
        private readonly DeferredCloseGate _quickSwitchSave = new();

        internal SettingsWindow(
            SettingsService settingsService,
            SettingsCoordinator settingsCoordinator,
            IThemeService themeService,
            ProfileService profileService,
            Func<IDisposable> suspendHotkeysForCapture,
            Func<HotkeyCoordinator> getHotkeyCoordinator)
        {
            InitializeComponent();
            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
            _settingsCoordinator = settingsCoordinator ?? throw new ArgumentNullException(nameof(settingsCoordinator));
            _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
            _profileService = profileService ?? throw new ArgumentNullException(nameof(profileService));
            _suspendHotkeysForCapture = suspendHotkeysForCapture ?? throw new ArgumentNullException(nameof(suspendHotkeysForCapture));
            _getHotkeyCoordinator = getHotkeyCoordinator ?? throw new ArgumentNullException(nameof(getHotkeyCoordinator));
            _aboutUpdateCheckCoordinator = new AboutUpdateCheckCoordinator(() =>
                System.Windows.Application.Current is App app
                    ? app.CheckForUpdatesAndNotifyAsync(notify: false, force: true, bypassStartupOptOut: true)
                    : Task.FromResult<UpdateCheckResult>(null));
            QuickSwitchHotkeyEditor.CaptureScopeFactory = _suspendHotkeysForCapture;
            QuickSwitchHotkeyEditor.AttachClearButton(QuickSwitchClearButton);
            _themeService.ThemeChanged += OnThemeChanged;
            _settingsService.SettingsChanged += OnSettingsChanged;
            Closed += OnSettingsWindowClosed;
            Closing += OnSettingsWindowClosing;

            InitializeStates();
        }

        private void InitializeStates()
        {
            var settings = _settingsService.Settings;
            if (settings == null) return;

            var wasLoading = _isLoadingSettings;
            _isLoadingSettings = true;
            try
            {
                CheckForUpdatesCheckBox.IsChecked = settings.CheckForUpdates;
                UpdateDisplayRecoveryControls(settings);
                StartInSystemTrayCheckBox.IsChecked = settings.StartInSystemTray;
                DesktopContextMenuCheckBox.IsChecked = settings.DesktopContextMenuEnabled;
                ManageStartMenuProfileShortcutsCheckBox.IsChecked = settings.ManageStartMenuProfileShortcuts;
                ShowNotificationsCheckBox.IsChecked = settings.ShowNotifications;
                RememberCloseChoiceCheckBox.IsChecked = settings.RememberCloseChoice;
                ApplyStartupProfileCheckBox.IsChecked = settings.ApplyStartupProfile;
                UpdateQuickSwitchControls(settings);

                if (settings.CloseToTray) CloseToTrayRadio.IsChecked = true;
                else ExitApplicationRadio.IsChecked = true;

                if (settings.AutoStartMode == AutoStartMode.Registry) RegistryModeRadio.IsChecked = true;
                else TaskSchedulerModeRadio.IsChecked = true;

                UpdateStartupOpacity(settings.StartWithWindows);

                PopulateStartupProfiles();
                SelectComboBoxItemByTag(StartupProfileComboBox, settings.StartupProfileId);
                ApplyStartupProfileCheckBox.IsEnabled = !string.IsNullOrEmpty(settings.StartupProfileId);
                RefreshHotkeyList();
                BuildVersionLink();
                SettingsPathTextBlock.Text = AboutInfoProvider.GetSettingsPath();
                LoadLibraries();
                LoadContributors();
                UpdateComboBoxOpacity();
            }
            finally
            {
                _isLoadingSettings = wasLoading;
            }
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _isLoadingSettings = true;

            try
            {
                TitleBarLayout.UpdateMargin(this, TitleBarGrid, TitleBarRowDefinition);

                // Match owner window size and position at open time
                if (Owner != null)
                {
                    var origin = Owner.PointToScreen(new Point(0, 0));
                    var source = PresentationSource.FromVisual(Owner);
                    var scale = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;

                    Width = Owner.ActualWidth;
                    Height = Owner.ActualHeight;
                    Left = (origin.X / scale) + (Owner.ActualWidth - Width) / 2;
                    Top = (origin.Y / scale) + (Owner.ActualHeight - Height) / 2;
                }

                var settings = _settingsService.Settings;

                _themeService.RefreshThemes();
                PopulateThemeComboBox();
                SelectSavedTheme();
                SelectComboBoxItemByTag(LanguageComboBox, settings.Language);

                var liveAutoStart = _settingsCoordinator.IsAutoStartEnabled();
                StartWithWindowsCheckBox.IsChecked = liveAutoStart;
                if (liveAutoStart != settings.StartWithWindows)
                {
                    _logger.Info($"Auto-start setting was {settings.StartWithWindows} but system reports {liveAutoStart} -> trusting system");
                    await _settingsService.SetStartWithWindowsStateOnlyAsync(liveAutoStart);
                }
                UpdateStartupOpacity(liveAutoStart);

                await RefreshStartupProfilesAsync(settings.StartupProfileId);
                UpdateDeleteThemeButtonState();

                DesktopContextMenuCheckBox.IsChecked = _settingsService.IsDesktopContextMenuEnabled();

                await AppendUpdateAvailableAsync();
                LoadLibraries();
                LoadContributors();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _isLoadingSettings = false;
            }
        }

        private void SelectComboBoxItemByTag(ComboBox comboBox, string tag)
        {
            foreach (ComboBoxItem item in comboBox.Items)
            {
                if (item.Tag?.ToString() == tag)
                {
                    comboBox.SelectedItem = item;
                    break;
                }
            }
        }

        private void OnSettingsWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_quickSwitchSave.TryDeferClose())
            {
                e.Cancel = true;
                return;
            }

            QuickSwitchHotkeyEditor.CancelCapture();
        }

        private void OnSettingsWindowClosed(object sender, EventArgs e)
        {
            _isClosed = true;
            QuickSwitchHotkeyEditor.CancelCapture();
            _themeService.ThemeChanged -= OnThemeChanged;
            _settingsService.SettingsChanged -= OnSettingsChanged;
        }

        private void FinishQuickSwitchMutation()
        {
            if (_quickSwitchSave.FinishAndTakeClose())
                Dispatcher.BeginInvoke(new Action(Close));
        }

        private void OnSettingsChanged(object sender, AppSettings settings)
        {
            void Refresh()
            {
                UpdateDisplayRecoveryControls(_settingsService.Settings);
                UpdateQuickSwitchControls(_settingsService.Settings);
                RefreshHotkeyList();
            }

            if (Dispatcher.CheckAccess())
                Refresh();
            else
                Dispatcher.BeginInvoke(new Action(Refresh));
        }

        private void UpdateQuickSwitchControls(AppSettings settings)
        {
            if (settings == null) return;

            bool wasLoading = _isLoadingSettings;
            _isLoadingSettings = true;
            try
            {
                AllowLockKeysAsHotkeysCheckBox.IsChecked = settings.AllowLockKeysAsHotkeys;
                QuickSwitchEnabledCheckBox.IsChecked = settings.QuickSwitchEnabled;
                QuickSwitchUseActiveMonitorCheckBox.IsChecked = settings.QuickSwitchUseActiveMonitor;
                QuickSwitchMousePositionRadio.IsChecked = settings.QuickSwitchActiveMonitorSource == QuickSwitchActiveMonitorSource.MousePosition;
                QuickSwitchWindowFocusRadio.IsChecked = settings.QuickSwitchActiveMonitorSource == QuickSwitchActiveMonitorSource.WindowFocus;
                QuickSwitchHotkeyEditor.DataContext = settings;
                QuickSwitchHotkeyEditor.HotkeyConfig = settings.QuickSwitchHotkey?.Clone() ?? new HotkeyConfig();
                QuickSwitchHotkeyEditor.ConflictingProfile = null;
                if (IsHotkeyUnavailable(settings.QuickSwitchHotkey, settings.AllowLockKeysAsHotkeys))
                {
                    QuickSwitchConflictWarning.Text = "⚠ Unavailable while \"Allow lock keys as hotkeys\" is off";
                    QuickSwitchConflictWarning.Visibility = Visibility.Visible;
                }
                else
                {
                    QuickSwitchConflictWarning.Visibility = Visibility.Collapsed;
                }

                bool hasHotkey = settings.QuickSwitchHotkey?.Key != Key.None;
                var (section, source, clear) = ResolveQuickSwitchOpacity(settings.QuickSwitchEnabled, settings.QuickSwitchUseActiveMonitor, hasHotkey);
                QuickSwitchHotkeyLabel.Opacity = section;
                QuickSwitchHotkeyEditor.Opacity = section;
                QuickSwitchUseActiveMonitorCheckBox.Opacity = section;
                QuickSwitchActiveMonitorSourcePanel.Opacity = source;
                QuickSwitchClearButton.IsEnabled = hasHotkey;
                QuickSwitchClearButton.Opacity = clear;
            }
            finally
            {
                _isLoadingSettings = wasLoading;
            }
        }

        internal static (double Section, double Source, double Clear) ResolveQuickSwitchOpacity(bool enabled, bool useActiveMonitor, bool hasHotkey)
        {
            double section = enabled ? 1.0 : UiOpacity.Inactive;
            return (section, useActiveMonitor ? section : UiOpacity.Inactive, hasHotkey ? section : UiOpacity.Blocked);
        }

        private async void AllowLockKeysAsHotkeysCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            await _settingsService.SetAllowLockKeysAsHotkeysAsync(AllowLockKeysAsHotkeysCheckBox.IsChecked == true);
            UpdateQuickSwitchControls(_settingsService.Settings);
            RefreshHotkeyList();
        }

        private async void QuickSwitchEnabledCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            var coordinator = _getHotkeyCoordinator();
            var result = coordinator == null
                ? QuickSwitchChangeResult.SaveFailed
                : await coordinator.SetQuickSwitchEnabledAsync(QuickSwitchEnabledCheckBox.IsChecked == true);
            UpdateQuickSwitchControls(_settingsService.Settings);
            if (result != QuickSwitchChangeResult.Saved)
                ShowQuickSwitchChangeFailure(result);
        }

        private async void QuickSwitchUseActiveMonitorCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            await _settingsService.SetQuickSwitchUseActiveMonitorAsync(QuickSwitchUseActiveMonitorCheckBox.IsChecked == true);
            UpdateQuickSwitchControls(_settingsService.Settings);
        }

        private async void QuickSwitchActiveMonitorSourceRadio_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings || sender is not RadioButton radio || radio.IsChecked != true) return;

            QuickSwitchActiveMonitorSource source = ReferenceEquals(radio, QuickSwitchWindowFocusRadio)
                ? QuickSwitchActiveMonitorSource.WindowFocus
                : QuickSwitchActiveMonitorSource.MousePosition;

            await _settingsService.SetQuickSwitchActiveMonitorSourceAsync(source);
            UpdateQuickSwitchControls(_settingsService.Settings);
        }

        private async void QuickSwitchHotkeyEditor_HotkeyChanged(object sender, HotkeyConfig e)
        {
            if (_isLoadingSettings || !_quickSwitchSave.TryBegin())
            {
                QuickSwitchHotkeyEditor.RejectPendingHotkey(_settingsService.GetQuickSwitchHotkey());
                return;
            }

            try
            {
                if (IsHotkeyUnavailable(e, _settingsService.AreLockKeysAsHotkeysAllowed()))
                {
                    QuickSwitchHotkeyEditor.RejectPendingHotkey(_settingsService.GetQuickSwitchHotkey());
                    UpdateQuickSwitchControls(_settingsService.Settings);
                    return;
                }

                var conflictingProfile = FindQuickSwitchHotkeyConflict(_profileService.GetProfilesWithHotkeys(), e);
                if (conflictingProfile != null)
                {
                    QuickSwitchConflictWarning.Text = $"⚠ Already assigned to '{conflictingProfile.Name}'";
                    QuickSwitchConflictWarning.Visibility = Visibility.Visible;
                    QuickSwitchHotkeyEditor.RejectPendingHotkey(_settingsService.GetQuickSwitchHotkey(), conflictingProfile.Name);
                    return;
                }

                QuickSwitchConflictWarning.Visibility = Visibility.Collapsed;
                QuickSwitchHotkeyEditor.ConflictingProfile = null;

                var result = await (_getHotkeyCoordinator()?.SetQuickSwitchHotkeyAsync(e) ?? Task.FromResult(QuickSwitchChangeResult.SaveFailed));
                if (result == QuickSwitchChangeResult.Saved)
                {
                    QuickSwitchHotkeyEditor.AcceptPendingHotkey(_settingsService.GetQuickSwitchHotkey());
                    RefreshHotkeyList();
                }
                else if (result == QuickSwitchChangeResult.PolicyDenied)
                {
                    QuickSwitchHotkeyEditor.RejectPendingHotkey(_settingsService.GetQuickSwitchHotkey());
                    UpdateQuickSwitchControls(_settingsService.Settings);
                    QuickSwitchConflictWarning.Text = $"⚠ Shortcut {e} was not saved because \"Allow lock keys as hotkeys\" is off";
                    QuickSwitchConflictWarning.Visibility = Visibility.Visible;
                }
                else
                {
                    QuickSwitchHotkeyEditor.RejectPendingHotkey(
                        _settingsService.GetQuickSwitchHotkey(),
                        result == QuickSwitchChangeResult.Unavailable ? "Shortcut unavailable" : "Save failed");
                    UpdateQuickSwitchControls(_settingsService.Settings);
                    ShowQuickSwitchChangeFailure(result);
                }
            }
            finally
            {
                FinishQuickSwitchMutation();
            }
        }

        private async void QuickSwitchClearButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings || !_quickSwitchSave.TryBegin()) return;

            bool capturePending = QuickSwitchHotkeyEditor.TakeExternalCommit();
            try
            {
                var result = await (_getHotkeyCoordinator()?.ClearQuickSwitchHotkeyAsync() ?? Task.FromResult(QuickSwitchChangeResult.SaveFailed));
                if (result == QuickSwitchChangeResult.Saved)
                {
                    if (capturePending)
                        QuickSwitchHotkeyEditor.AcceptPendingHotkey(new HotkeyConfig());
                    UpdateQuickSwitchControls(_settingsService.Settings);
                }
                else
                {
                    if (capturePending)
                        QuickSwitchHotkeyEditor.RejectPendingHotkey(_settingsService.GetQuickSwitchHotkey(), "Save failed");
                    UpdateQuickSwitchControls(_settingsService.Settings);
                    ShowQuickSwitchChangeFailure(result);
                }
            }
            finally
            {
                FinishQuickSwitchMutation();
            }
        }

        private void ShowQuickSwitchChangeFailure(QuickSwitchChangeResult result)
        {
            QuickSwitchConflictWarning.Text = result == QuickSwitchChangeResult.Unavailable ? "⚠ Shortcut unavailable" : "⚠ Could not save shortcut";
            QuickSwitchConflictWarning.Visibility = Visibility.Visible;
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            var wasLoading = _isLoadingSettings;
            _isLoadingSettings = true;
            try
            {
                PopulateThemeComboBox();
                SelectSavedTheme();

                RefreshHotkeyList();
                if (_latestAvailableUpdate != null && _latestAvailableUpdate.UpdateAvailable)
                    SetVersionAvailableLink(_latestAvailableUpdate);
                else
                    BuildVersionLink();
                LoadLibraries();
                LoadContributors();
            }
            finally
            {
                _isLoadingSettings = wasLoading;
            }
        }

        private void SelectSavedTheme()
        {
            string savedTheme = _settingsService.Settings.Theme;
            ThemeComboBox.SelectedItem = ThemeComboBox.Items
                .Cast<string>()
                .FirstOrDefault(t => string.Equals(t, savedTheme, StringComparison.OrdinalIgnoreCase))
                ?? "System";
        }

        private void PopulateThemeComboBox()
        {
            var selected = ThemeComboBox.SelectedItem as string;
            ThemeComboBox.ItemsSource = new[] { "System" }.Concat(_themeService.AvailableThemes);

            if (selected != null && ThemeComboBox.Items.Contains(selected))
                ThemeComboBox.SelectedItem = selected;

            UpdateDeleteThemeButtonState();
        }

        private void ThemeComboBox_DropDownOpened(object sender, EventArgs e)
        {
            var selected = ThemeComboBox.SelectedItem as string;

            _themeService.RefreshThemes();
            PopulateThemeComboBox();

            if (selected != null && ThemeComboBox.Items.Contains(selected))
                ThemeComboBox.SelectedItem = selected;
        }

        private async void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateDeleteThemeButtonState();
            if (_isLoadingSettings) return;

            if (ThemeComboBox.SelectedItem is string theme)
            {
                await _settingsService.SetThemeAsync(theme);
                _themeService.ApplyTheme(theme);
                _themeService.UpdateThemeSubscription(theme);
            }
        }

        private async void ImportThemeButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Theme files (*.xaml)|*.xaml",
                Title = "Import theme"
            };

            if (dialog.ShowDialog() != true) return;

            var imported = await _themeService.ImportThemeAsync(dialog.FileName);
            if (imported == null)
            {
                MessageBox.Show(
                    "That file could not be imported as a theme. It must be a ResourceDictionary containing the required brush keys.",
                    "Import failed",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            PopulateThemeComboBox();
            UpdateDeleteThemeButtonState();
        }

        private async void DeleteThemeButton_Click(object sender, RoutedEventArgs e)
        {
            var theme = ThemeComboBox.SelectedItem as string;
            if (!_themeService.IsUserTheme(theme)) return;

            if (MessageBox.Show(
                $"Delete the theme '{theme}'? The file is removed from the Themes folder.",
                "Delete theme",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            if (await _themeService.DeleteThemeAsync(theme))
            {
                PopulateThemeComboBox();

                SelectSavedTheme();
                UpdateDeleteThemeButtonState();
            }
        }

        private void UpdateDeleteThemeButtonState() => DeleteThemeButton.IsEnabled = _themeService.IsUserTheme(ThemeComboBox.SelectedItem as string);

        private async void CheckForUpdatesCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            var isChecked = CheckForUpdatesCheckBox.IsChecked ?? false;
            await _settingsService.SetCheckForUpdatesAsync(isChecked);

            if (isChecked)
                await AppendUpdateAvailableAsync(force: true, notify: true);
            else
            {
                if (!_hasManualUpdateResult)
                {
                    _latestAvailableUpdate = null;
                    BuildVersionLink();
                }
                if (Owner is MainWindow main)
                    main.ClearUpdateNotice();
            }
        }

        private async void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings) return;

            if (LanguageComboBox.SelectedItem is ComboBoxItem selectedItem)
                await _settingsService.UpdateSettingAsync("Language", selectedItem.Tag.ToString());
        }

        private void UpdateStartupOpacity(bool startWithWindows)
        {
            double opacity = startWithWindows ? 1.0 : UiOpacity.Inactive;
            StartInSystemTrayCheckBox.Opacity = opacity;
            AutoStartModeLabel.Opacity = opacity;
            AutoStartModePanel.Opacity = opacity;
        }

        private static bool ConfirmStartupSetup(AutoStartMode mode)
        {
            if (mode != AutoStartMode.TaskScheduler || SettingsCoordinator.IsRunningAsAdmin())
            {
                return true;
            }

            return MessageBox.Show(
                "Windows will prompt for elevation to create the scheduled task.\n\nContinue?",
                "Quick Launch setup",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        private async void StartWithWindowsCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            try
            {
                var isChecked = StartWithWindowsCheckBox.IsChecked ?? false;
                await Task.WhenAny(_startupChoiceSave);
                if (isChecked && !ConfirmStartupSetup(_settingsService.Settings.AutoStartMode))
                {
                    _isLoadingSettings = true;
                    StartWithWindowsCheckBox.IsChecked = false;
                    _isLoadingSettings = false;
                    return;
                }

                var result = await _settingsCoordinator.SetStartWithWindowsAsync(isChecked);
                bool effectiveState = _settingsService.Settings.StartWithWindows;
                if (result != AutoStartOperationResult.Success)
                {
                    var wasLoading = _isLoadingSettings;
                    _isLoadingSettings = true;
                    try
                    {
                        StartWithWindowsCheckBox.IsChecked = effectiveState;
                    }
                    finally
                    {
                        _isLoadingSettings = wasLoading;
                    }

                    if (result == AutoStartOperationResult.Canceled)
                    {
                        MessageBox.Show(
                            "Administrator approval was canceled. The requested auto-start change was not completed.",
                            "Auto-start",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                    else
                    {
                        MessageBox.Show(
                            $"Failed to {(isChecked ? "enable" : "disable")} auto-start. " +
                            (isChecked ? "Administrator privileges may be required for setup." : "Please check the logs for more details."),
                            "Error",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                    }
                }

                UpdateStartupOpacity(effectiveState);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error updating startup setting: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);

                var wasLoading = _isLoadingSettings;
                _isLoadingSettings = true;
                try
                {
                    StartWithWindowsCheckBox.IsChecked = _settingsService.Settings.StartWithWindows;
                }
                finally
                {
                    _isLoadingSettings = wasLoading;
                }
            }
        }

        private async void StartInSystemTrayCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            try
            {
                var isChecked = StartInSystemTrayCheckBox.IsChecked ?? false;
                if (_settingsService.Settings.StartWithWindows && !ConfirmStartupSetup(_settingsService.Settings.AutoStartMode))
                {
                    _isLoadingSettings = true;
                    StartInSystemTrayCheckBox.IsChecked = _settingsService.Settings.StartInSystemTray;
                    _isLoadingSettings = false;
                    return;
                }

                var save = _settingsCoordinator.SetStartInSystemTrayAsync(isChecked);
                _startupChoiceSave = save;
                var result = await save;

                if (result != AutoStartOperationResult.Success)
                {
                    var wasLoading = _isLoadingSettings;
                    _isLoadingSettings = true;
                    try
                    {
                        StartInSystemTrayCheckBox.IsChecked = _settingsService.Settings.StartInSystemTray;
                    }
                    finally
                    {
                        _isLoadingSettings = wasLoading;
                    }

                    if (result == AutoStartOperationResult.Canceled)
                    {
                        MessageBox.Show(
                            "Administrator approval was canceled. The requested tray-at-start change was not completed.",
                            "Auto-start",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                    else
                    {
                        MessageBox.Show(
                            $"Failed to {(isChecked ? "enable" : "disable")} start in system tray. " + "Please check the logs for more details.",
                            "Error",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error updating system tray startup setting: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);

                var wasLoading = _isLoadingSettings;
                _isLoadingSettings = true;
                try
                {
                    StartInSystemTrayCheckBox.IsChecked = _settingsService.Settings.StartInSystemTray;
                }
                finally
                {
                    _isLoadingSettings = wasLoading;
                }
            }
        }

        private async void AutoStartModeRadio_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            var previousMode = _settingsService.Settings.AutoStartMode;
            try
            {
                AutoStartMode selectedMode = RegistryModeRadio.IsChecked == true ? AutoStartMode.Registry : AutoStartMode.TaskScheduler;

                if (_settingsService.Settings.StartWithWindows && !ConfirmStartupSetup(selectedMode))
                {
                    _isLoadingSettings = true;
                    RegistryModeRadio.IsChecked = previousMode == AutoStartMode.Registry;
                    TaskSchedulerModeRadio.IsChecked = previousMode == AutoStartMode.TaskScheduler;
                    _isLoadingSettings = false;
                    return;
                }

                var save = _settingsCoordinator.SetAutoStartModeAsync(selectedMode);
                _startupChoiceSave = save;
                var operationResult = await save;
                if (operationResult != AutoStartOperationResult.Success)
                {
                    if (operationResult == AutoStartOperationResult.Canceled)
                    {
                        MessageBox.Show(
                            "Administrator approval was canceled. Auto-start mode was not changed.",
                            "Auto-start",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                    else
                    {
                        MessageBox.Show(
                            $"Failed to switch to {selectedMode} mode. " +
                            (selectedMode == AutoStartMode.TaskScheduler
                                ? "Administrator privileges may be required for setup."
                                : "Please check the logs for more details."),
                            "Error",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                    }

                    _isLoadingSettings = true;
                    RegistryModeRadio.IsChecked = previousMode == AutoStartMode.Registry;
                    TaskSchedulerModeRadio.IsChecked = previousMode == AutoStartMode.TaskScheduler;
                    _isLoadingSettings = false;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error changing auto-start mode: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);

                _isLoadingSettings = true;
                RegistryModeRadio.IsChecked = previousMode == AutoStartMode.Registry;
                TaskSchedulerModeRadio.IsChecked = previousMode == AutoStartMode.TaskScheduler;
                _isLoadingSettings = false;
            }
        }

        private void UpdateComboBoxOpacity() => StartupProfileComboBox.Opacity = (ApplyStartupProfileCheckBox.IsChecked == true) ? 1.0 : UiOpacity.Inactive;

        private async void StartupProfileComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings) return;

            if (StartupProfileComboBox.SelectedItem is ComboBoxItem selectedItem)
            {
                var profileId = selectedItem.Tag?.ToString() ?? "";
                var applyOnStartup = ApplyStartupProfileCheckBox.IsChecked ?? false;
                await _settingsService.SetStartupProfileAsync(profileId, applyOnStartup);

                ApplyStartupProfileCheckBox.IsEnabled = !string.IsNullOrEmpty(profileId);
                if (string.IsNullOrEmpty(profileId))
                    ApplyStartupProfileCheckBox.IsChecked = false;

                UpdateComboBoxOpacity();
            }
        }

        private async void ApplyStartupProfileCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            var profileId = (StartupProfileComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            var applyOnStartup = ApplyStartupProfileCheckBox.IsChecked ?? false;
            await _settingsService.SetStartupProfileAsync(profileId, applyOnStartup);

            UpdateComboBoxOpacity();
        }

        private void BuildVersionLink()
        {
            var versionLink = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(AboutInfoProvider.GetInformationalVersion()))
            {
                NavigateUri = new Uri(ReleasesPageUrl)
            };
            versionLink.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "LinkBrush");
            versionLink.RequestNavigate += Hyperlink_RequestNavigate;

            VersionTextBlock.Inlines.Clear();
            VersionTextBlock.Inlines.Add(versionLink);
        }

        private void PopulateStartupProfiles()
        {
            StartupProfileComboBox.Items.Clear();
            StartupProfileComboBox.Items.Add(new ComboBoxItem { Content = "None", Tag = "" });

            foreach (var profile in _profileService.GetAllProfiles())
            {
                StartupProfileComboBox.Items.Add(new ComboBoxItem
                {
                    Content = profile.Name,
                    Tag = profile.Id
                });
            }
        }

        private async Task RefreshStartupProfilesAsync(string selectedProfileId = null)
        {
            try
            {
                await _profileService.LoadProfilesAsync();

                PopulateStartupProfiles();
                SelectComboBoxItemByTag(StartupProfileComboBox, selectedProfileId ?? string.Empty);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error loading startup profiles");
            }
        }

        private async void CloseActionRadio_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            var closeToTray = CloseToTrayRadio.IsChecked ?? false;
            await _settingsService.SetCloseToTrayAsync(closeToTray);
        }

        private async void RememberCloseChoiceCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            var isChecked = RememberCloseChoiceCheckBox.IsChecked ?? false;
            await _settingsService.SetRememberCloseChoiceAsync(isChecked);
        }

        private async void ShowNotificationsCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            var isChecked = ShowNotificationsCheckBox.IsChecked ?? false;
            await _settingsService.SetNotificationsAsync(isChecked);
        }

        private async void RollbackAfterApplyFailureCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            await _settingsService.SetRollbackAfterApplyFailureAsync(RollbackAfterApplyFailureCheckBox.IsChecked ?? false);
            UpdateDisplayRecoveryControls(_settingsService.Settings);
        }

        private async void RollbackTargetRadio_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            await _settingsService.SetRollbackToPreviousProfileAsync(RollbackToPreviousProfileRadio.IsChecked == true);
            UpdateDisplayRecoveryControls(_settingsService.Settings);
        }

        private void UpdateDisplayRecoveryControls(AppSettings settings)
        {
            if (settings == null) return;

            bool wasLoading = _isLoadingSettings;
            _isLoadingSettings = true;
            try
            {
                RollbackAfterApplyFailureCheckBox.IsChecked = settings.RollbackAfterApplyFailure;
                RollbackToPreviousProfileRadio.IsChecked = settings.RollbackToPreviousProfile;
                RollbackToSnapshotRadio.IsChecked = !settings.RollbackToPreviousProfile;
                RollbackTargetPanel.Opacity = settings.RollbackAfterApplyFailure ? 1.0 : UiOpacity.Inactive;
            }
            finally
            {
                _isLoadingSettings = wasLoading;
            }
        }

        private static bool ShellExtensionDllExists(out string path)
        {
            path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ShellExt.dll");
            return File.Exists(path);
        }

        private async void DesktopContextMenuCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            bool enabled = DesktopContextMenuCheckBox.IsChecked == true;

            if (enabled && !ShellExtensionDllExists(out string dllPath))
            {
                _logger.Warn($"Desktop context menu not enabled — ShellExt.dll missing from {dllPath}");
                MessageBox.Show(
                    $"ShellExt.dll was not found next to the application.\n\nExpected at:\n{dllPath}\n\nThe desktop context menu cannot be enabled without it. Reinstalling restores the file.",
                    "Desktop context menu unavailable",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                _isLoadingSettings = true;
                DesktopContextMenuCheckBox.IsChecked = false;
                _isLoadingSettings = false;
                return;
            }

            bool applied = await _settingsCoordinator.SetDesktopContextMenuAsync(enabled);
            if (applied) return;

            _logger.Warn($"Desktop context menu could not be {(enabled ? "enabled" : "disabled")}");
            _isLoadingSettings = true;
            DesktopContextMenuCheckBox.IsChecked = _settingsService.Settings.DesktopContextMenuEnabled;
            _isLoadingSettings = false;

            MessageBox.Show(
                enabled
                    ? "The desktop context menu could not be registered. Error recorded in logs."
                    : "The desktop context menu could not be unregistered. Error recorded in logs.",
                "Desktop context menu",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private async void ManageStartMenuProfileShortcutsCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            bool enabled = ManageStartMenuProfileShortcutsCheckBox.IsChecked == true;
            bool applied = await _settingsCoordinator.SetManageStartMenuProfileShortcutsAsync(enabled);
            if (applied) return;

            _logger.Warn($"Start Menu profile shortcuts could not be {(enabled ? "enabled" : "disabled")}");
            bool wasLoading = _isLoadingSettings;
            _isLoadingSettings = true;
            try
            {
                ManageStartMenuProfileShortcutsCheckBox.IsChecked = _settingsService.Settings.ManageStartMenuProfileShortcuts;
            }
            finally
            {
                _isLoadingSettings = wasLoading;
            }

            MessageBox.Show(
                enabled
                    ? "Profile shortcuts could not be created in the Start Menu. Error recorded in logs."
                    : "Managed profile shortcuts could not be removed from the Start Menu. Error recorded in logs.",
                "Start Menu profile shortcuts",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private void RefreshHotkeyList()
        {
            try
            {
                HotkeyListPanel.Children.Clear();

                var profilesWithHotkeys = _profileService.GetProfilesWithHotkeys();
                var quickSwitchHotkey = _settingsService.GetQuickSwitchHotkey();
                bool allowLockKeys = _settingsService.AreLockKeysAsHotkeysAllowed();
                bool hasQuickSwitchHotkey = ShouldShowConfiguredQuickSwitch(quickSwitchHotkey);

                if (profilesWithHotkeys.Count == 0 && !hasQuickSwitchHotkey)
                {
                    var noHotkeysText = new TextBlock
                    {
                        Text = "No hotkeys configured",
                        Style = (Style)FindResource("PrimaryTextBlockStyle"),
                        FontSize = 12,
                        Foreground = (Brush)FindResource("TertiaryTextBrush"),
                        FontStyle = FontStyles.Italic
                    };
                    HotkeyListPanel.Children.Add(noHotkeysText);
                }
                else
                {
                    if (hasQuickSwitchHotkey)
                    {
                        AddConfiguredHotkeyItem(
                            "Quick Switch",
                            quickSwitchHotkey,
                            _settingsService.IsQuickSwitchEnabled(),
                            IsHotkeyUnavailable(quickSwitchHotkey, allowLockKeys));
                    }

                    foreach (var profile in profilesWithHotkeys)
                    {
                        AddConfiguredHotkeyItem(
                            profile.Name,
                            profile.HotkeyConfig,
                            profile.HotkeyConfig.IsEnabled,
                            IsHotkeyUnavailable(profile.HotkeyConfig, allowLockKeys));
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error refreshing hotkey list");
            }
        }

        internal static Profile FindQuickSwitchHotkeyConflict(System.Collections.Generic.IEnumerable<Profile> profiles, HotkeyConfig requested) => HotkeyConflictPolicy.FindProfileConflict(profiles, requested);

        internal static bool ShouldShowConfiguredQuickSwitch(HotkeyConfig hotkey) => HotkeyConflictPolicy.IsAssigned(hotkey);

        internal static bool IsHotkeyUnavailable(HotkeyConfig hotkey, bool allowLockKeys) => hotkey != null && hotkey.Key != Key.None && !allowLockKeys && DpmKeyConverter.IsLockKey(hotkey.Key);

        internal static string FormatConfiguredHotkeyStatus(bool enabled, bool unavailable)
        {
            if (unavailable)
            {
                return "(Unavailable)";
            }

            return enabled ? "(Enabled)" : "(Disabled)";
        }

        private void AddConfiguredHotkeyItem(string name, HotkeyConfig hotkey, bool enabled, bool unavailable)
        {
            var hotkeyItem = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 2, 0, 2)
            };

            hotkeyItem.Children.Add(new TextBlock
            {
                Text = $"{name}:",
                Style = (Style)FindResource("PrimaryTextBlockStyle"),
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            hotkeyItem.Children.Add(new TextBlock
            {
                Text = hotkey.ToString(),
                Style = (Style)FindResource("PrimaryTextBlockStyle"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = enabled && !unavailable ? (Brush)FindResource("PrimaryTextBrush") : (Brush)FindResource("TertiaryTextBrush"),
                Margin = new Thickness(8, 0, 0, 0)
            });

            hotkeyItem.Children.Add(new TextBlock
            {
                Text = FormatConfiguredHotkeyStatus(enabled, unavailable),
                Style = (Style)FindResource("PrimaryTextBlockStyle"),
                FontSize = 11,
                FontStyle = enabled && !unavailable ? FontStyles.Normal : FontStyles.Italic,
                Foreground = enabled && !unavailable ? (Brush)FindResource("SuccessButtonBackgroundBrush") : (Brush)FindResource("TertiaryTextBrush"),
                Margin = new Thickness(8, 0, 0, 0)
            });

            HotkeyListPanel.Children.Add(hotkeyItem);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        protected override void OnStateChanged(EventArgs e)
        {
            TitleBarLayout.UpdateMargin(this, TitleBarGrid, TitleBarRowDefinition);
            base.OnStateChanged(e);
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
                e.Handled = true;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error opening URL: {Url}", e.Uri.AbsoluteUri);
                MessageBox.Show($"Could not open link: {e.Uri.AbsoluteUri}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void CheckForUpdatesNowButton_Click(object sender, RoutedEventArgs e)
        {
            var outcome = await _aboutUpdateCheckCoordinator.CheckNowAsync(SetCheckForUpdatesBusyState);
            if (outcome == null) return;
            if (_isClosed || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;

            ApplyAboutUpdateCheckOutcome(outcome);
        }

        private void SetCheckForUpdatesBusyState(bool busy)
        {
            if (_isClosed || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;

            CheckForUpdatesNowButton.IsEnabled = !busy;
            CheckForUpdatesNowButton.Opacity = busy ? UiOpacity.Inactive : 1.0;
        }

        private static Uri ParseReleaseUri(string releaseUrl) => Uri.TryCreate(releaseUrl, UriKind.Absolute, out var parsedUri) ? parsedUri : new Uri(ReleasesPageUrl);

        private void ApplyAboutUpdateCheckOutcome(AboutUpdateCheckOutcome outcome)
        {
            _hasManualUpdateResult = true;
            UpdateCheckStatusTextBlock.Inlines.Clear();

            if (outcome.Kind == AboutUpdateCheckOutcomeKind.UpdateInCooldown)
            {
                _latestAvailableUpdate = null;
                BuildVersionLink();
                AddReleaseLink(outcome.Message, ParseReleaseUri(outcome.ReleaseUrl));
                return;
            }

            if (outcome.Kind == AboutUpdateCheckOutcomeKind.UpdateAvailable)
            {
                var releaseUri = ParseReleaseUri(outcome.ReleaseUrl);
                _latestAvailableUpdate = new UpdateCheckResult
                {
                    UpdateAvailable = true,
                    LatestVersion = outcome.LatestVersion,
                    ReleaseUrl = outcome.ReleaseUrl
                };

                AddReleaseLink(outcome.Message, releaseUri);
                SetVersionAvailableLink(outcome.LatestVersion, releaseUri);
                return;
            }

            _latestAvailableUpdate = null;
            BuildVersionLink();
            UpdateCheckStatusTextBlock.Inlines.Add(new System.Windows.Documents.Run(outcome.Message));
            UpdateCheckStatusTextBlock.Visibility = Visibility.Visible;
        }

        private void AddReleaseLink(string message, Uri releaseUri)
        {
            UpdateCheckStatusTextBlock.Inlines.Add(new System.Windows.Documents.Run(message + " "));
            var releaseLink = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("View release"))
            {
                NavigateUri = releaseUri
            };
            releaseLink.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "LinkBrush");
            releaseLink.RequestNavigate += Hyperlink_RequestNavigate;
            UpdateCheckStatusTextBlock.Inlines.Add(releaseLink);
            UpdateCheckStatusTextBlock.Visibility = Visibility.Visible;
        }

        private void SetVersionAvailableLink(UpdateCheckResult result) => SetVersionAvailableLink(result.LatestVersion, ParseReleaseUri(result.ReleaseUrl));

        private void SetVersionAvailableLink(string latestVersion, Uri releaseUri)
        {
            var link = new System.Windows.Documents.Hyperlink(
                new System.Windows.Documents.Run($"({latestVersion} available)"))
            {
                NavigateUri = releaseUri
            };
            link.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "LinkBrush");
            link.RequestNavigate += Hyperlink_RequestNavigate;

            VersionTextBlock.Inlines.Clear();
            VersionTextBlock.Inlines.Add(new System.Windows.Documents.Run(AboutInfoProvider.GetInformationalVersion() + " "));
            VersionTextBlock.Inlines.Add(link);
        }

        private async Task AppendUpdateAvailableAsync(bool force = false, bool notify = false)
        {
            var result = System.Windows.Application.Current is not App app ? null : await app.CheckForUpdatesAndNotifyAsync(notify: notify, force: force);
            if (result == null) return;
            if (_isClosed || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;

            Dispatcher.Invoke(() =>
            {
                if (_isClosed || !_settingsService.ShouldCheckForUpdates()) return;
                ApplyAutomaticUpdateResult(result);
            });
        }

        private void ApplyAutomaticUpdateResult(UpdateCheckResult result)
        {
            if (_hasManualUpdateResult) return;

            _latestAvailableUpdate = result.UpdateAvailable ? result : null;
            if (result.UpdateAvailable)
                SetVersionAvailableLink(result);
            else
                BuildVersionLink();
        }

        private void LoadLibraries()
        {
            try
            {
                LibrariesPanel.Children.Clear();

                foreach (var library in AboutInfoProvider.Libraries.All)
                {
                    var libraryPanel = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };

                    var libraryLink = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(library.Name))
                    {
                        NavigateUri = new Uri(library.Url),
                        Foreground = (Brush)FindResource("LinkBrush")
                    };
                    libraryLink.RequestNavigate += Hyperlink_RequestNavigate;

                    libraryPanel.Children.Add(new TextBlock(libraryLink)
                    {
                        Style = (Style)FindResource("PrimaryTextBlockStyle"),
                        FontSize = 12,
                        Foreground = (Brush)FindResource("TertiaryTextBrush")
                    });

                    libraryPanel.Children.Add(new TextBlock
                    {
                        Text = AboutInfoProvider.Libraries.FormatLibraryDetails(library.Version, library.License, library.Description),
                        Style = (Style)FindResource("PrimaryTextBlockStyle"),
                        FontSize = 12,
                        Foreground = (Brush)FindResource("TertiaryTextBrush"),
                        TextWrapping = TextWrapping.Wrap
                    });

                    LibrariesPanel.Children.Add(libraryPanel);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error loading libraries");
            }
        }

        private void LoadContributors()
        {
            try
            {
                ContributorsPanel.Children.Clear();

                foreach (var contributor in AboutInfoProvider.Contributors.All)
                {
                    double leftIndent = contributor.IsBaseAuthor ? 0 : 8;
                    var entryPanel = new StackPanel { Margin = new Thickness(leftIndent, 2, 0, 2) };

                    var linePanel = new WrapPanel { Orientation = Orientation.Horizontal };

                    if (!contributor.IsBaseAuthor)
                    {
                        linePanel.Children.Add(new TextBlock
                        {
                            Text = "•",
                            Style = (Style)FindResource("PrimaryTextBlockStyle"),
                            FontSize = 12,
                            Foreground = (Brush)FindResource("TertiaryTextBrush"),
                            Margin = new Thickness(0, 0, 6, 0)
                        });
                    }

                    var nameLink = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(contributor.Name))
                    {
                        NavigateUri = new Uri(contributor.Url),
                        Foreground = (Brush)FindResource("LinkBrush")
                    };
                    nameLink.RequestNavigate += Hyperlink_RequestNavigate;

                    linePanel.Children.Add(new TextBlock(nameLink)
                    {
                        Style = (Style)FindResource("PrimaryTextBlockStyle"),
                        FontSize = 12,
                        Foreground = (Brush)FindResource("TertiaryTextBrush")
                    });

                    if (contributor.Links.Length > 0)
                    {
                        var refBlock = new TextBlock
                        {
                            Style = (Style)FindResource("PrimaryTextBlockStyle"),
                            FontSize = 12,
                            Foreground = (Brush)FindResource("TertiaryTextBrush")
                        };
                        refBlock.Inlines.Add(new System.Windows.Documents.Run(" ("));
                        for (int i = 0; i < contributor.Links.Length; i++)
                        {
                            if (i > 0)
                                refBlock.Inlines.Add(new System.Windows.Documents.Run(", "));

                            var reference = contributor.Links[i];
                            var refLink = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(reference.Label))
                            {
                                NavigateUri = new Uri(reference.Url),
                                Foreground = (Brush)FindResource("LinkBrush")
                            };
                            refLink.RequestNavigate += Hyperlink_RequestNavigate;
                            refBlock.Inlines.Add(refLink);
                        }
                        refBlock.Inlines.Add(new System.Windows.Documents.Run(")"));
                        linePanel.Children.Add(refBlock);
                    }

                    linePanel.Children.Add(new TextBlock
                    {
                        Text = " — " + contributor.Description,
                        Style = (Style)FindResource("PrimaryTextBlockStyle"),
                        FontSize = 12,
                        Foreground = (Brush)FindResource("TertiaryTextBrush"),
                        TextWrapping = TextWrapping.Wrap
                    });

                    entryPanel.Children.Add(linePanel);

                    if (!string.IsNullOrEmpty(contributor.SubText))
                    {
                        entryPanel.Children.Add(new TextBlock
                        {
                            Text = contributor.SubText,
                            Style = (Style)FindResource("PrimaryTextBlockStyle"),
                            FontSize = 11,
                            Foreground = (Brush)FindResource("TertiaryTextBrush"),
                            FontStyle = FontStyles.Italic,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 1, 0, 0)
                        });
                    }

                    ContributorsPanel.Children.Add(entryPanel);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error loading contributors");
            }
        }
    }
}
