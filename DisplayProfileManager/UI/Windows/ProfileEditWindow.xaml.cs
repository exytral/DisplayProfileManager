using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

using NLog;

using DisplayProfileManager.Application;
using DisplayProfileManager.Audio;
using DisplayProfileManager.Audio.Models;
using DisplayProfileManager.Common;
using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Hotkeys;
using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Pointer;
using DisplayProfileManager.Pointer.Models;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Scripts.Models;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Models;
using DisplayProfileManager.UI.Controls;
using DisplayProfileManager.UI.Displays;
using DisplayProfileManager.UI.Icons;
using DisplayProfileManager.UI.Interop;
using DisplayProfileManager.UI.Presentation;
using DisplayProfileManager.UI.ViewModels;
using DisplayProfileManager.Vrr;
using DisplayProfileManager.Vrr.Models;
using DisplayProfileManager.Wallpapers.Models;

namespace DisplayProfileManager.UI.Windows
{
    #region ProfileEditWindow

    public partial class ProfileEditWindow : Window
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();

        private readonly ProfileEditorService _profileEditorService;
        private readonly SettingsService _settingsService;
        private readonly Func<IDisposable> _suspendHotkeysForCapture;
        private readonly Profile _profile;
        private readonly HotkeyConfig _originalHotkey;

        private readonly List<DisplaySettingControl> _displayControls;
        private List<DisplaySetting> _loadedDisplaySettings = [];
        private CancellationTokenSource _audioLoadCts;
        private readonly ObservableCollection<AudioDeviceInfo> _playbackDevices;
        private readonly ObservableCollection<AudioDeviceInfo> _captureDevices;
        private readonly ObservableCollection<ScriptListEntry> _scriptList = [];

        private readonly bool _isEditMode;
        private string _pendingIconFilename;
        private bool _suppressAudioSelection;
        private bool _audioDevicesLoaded;
        private bool _audioSettingsDisabled;
        private bool _suppressDeviceSettingEvents;
        private bool _syncingMouseValue;
        private bool _suppressVrrEvents;
        private bool _vrrStoredEnabled;
        private bool _hasNvidiaVrr;
        private IReadOnlyCollection<DisplaySetting> _freeSyncSupported = [];
        private int _vrrCapabilityRefreshId;
        private int _freeSyncCapabilityRefreshId;
        private bool _closed;

        internal ProfileEditWindow(
            ProfileEditorService profileEditorService,
            SettingsService settingsService,
            Func<IDisposable> suspendHotkeysForCapture,
            Profile profileToEdit = null)
        {
            _profileEditorService = profileEditorService ?? throw new ArgumentNullException(nameof(profileEditorService));
            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
            _suspendHotkeysForCapture = suspendHotkeysForCapture ?? throw new ArgumentNullException(nameof(suspendHotkeysForCapture));
            InitializeComponent();
            HotkeyEditor.CaptureScopeFactory = _suspendHotkeysForCapture;
            HotkeyEditor.AttachClearButton(ClearHotkeyButton);

            _displayControls = [];
            _isEditMode = profileToEdit != null;
            _profile = _profileEditorService.CreateWorkingDraft(profileToEdit);
            _originalHotkey = _profile.HotkeyConfig?.Clone();

            _playbackDevices = [];
            _captureDevices = [];

            OutputDeviceComboBox.ItemsSource = _playbackDevices;
            InputDeviceComboBox.ItemsSource = _captureDevices;

            InitializeWindow();

            // Loading the fields runs their change handlers, which write status messages as if the user had made the changes
            StatusTextBlock.Text = string.Empty;

            if (!_isEditMode)
                PrefillNewProfile();

            InitializeDeviceSettings();
            InitializeVrrSettings();
            UpdateScriptControlsState();
            UpdateAudioUiState();
            _settingsService.SettingsChanged += OnSettingsChanged;
            RefreshHotkeyPolicy();
        }

        private void PrefillNewProfile()
        {
            _profile.Name = _profileEditorService.GetUniqueProfileName("New Profile");
            ProfileNameTextBox.Text = _profile.Name;

            _ = PrefillDisplaySettingsAsync();
            _ = LoadAudioDevices();

            try
            {
                _profile.WallpaperSettings = _profileEditorService.CaptureWallpaper();
                _profile.WallpaperSettings.Enabled = false;

                _suppressWallpaperEvents = true;
                EnableWallpaperCheckBox.IsChecked = false;
                _suppressWallpaperEvents = false;

                PopulateWallpaperOptions();
                UpdateWallpaperModeIndicator();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Could not prefill new profile from current desktop");
            }
        }

        private async Task PrefillDisplaySettingsAsync()
        {
            try
            {
                var prefillWatch = Stopwatch.StartNew();
                var currentSettings = await _profileEditorService.CaptureCurrentDisplaySettingsAsync();
                if (currentSettings.Count == 0)
                {
                    _logger.Warn("Prefill found no displays -> leaving editor empty");
                    return;
                }

                if (_closed) return;
                await LoadDisplaySettingsAndRefreshAsync(() => LoadDisplaySettings(currentSettings), RefreshFreeSyncCapabilityAsync);
                prefillWatch.Stop();
                _logger.Info($"Prefilled {TextFormat.Plural(currentSettings.Count, "display")} in {prefillWatch.ElapsedMilliseconds} ms");
            }
            catch (ProfileCaptureService.AdvancedColorCaptureUnavailableException ex)
            {
                StatusTextBlock.Text = "Advanced Color state unavailable - display prefill deferred";
                _logger.Warn(ex.Message);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Could not prefill display settings for a new profile");
            }
        }

        private void InitializeWindow()
        {
            ScriptsItemsControl.ItemsSource = _scriptList;
            HotkeyEditor.DataContext = _settingsService.Settings;
            HotkeyEditor.HotkeyChanged += ProfileHotkeyEditor_HotkeyChanged;

            if (_isEditMode)
            {
                TitleBarTextBlock.Text = "Edit Profile";
                Title = "Edit Profile";
                PopulateFields();
            }
            else
            {
                TitleBarTextBlock.Text = "Create New Profile";
                Title = "Create New Profile";
                _scriptList.Clear();
                _pendingIconFilename = null;
                RefreshIconPreview();
                _ = PopulateIconGridAsync();
                UpdateHotkeyControlsState();
            }
        }

        private string LoadDisplaySettings(List<DisplaySetting> settings)
        {
            DisplaySettingsPanel.Children.Clear();
            _displayControls.Clear();
            _loadedDisplaySettings = [.. settings];

            if (settings.Count == 0)
            {
                return "No displays found";
            }

            var displayConfigs = _profileEditorService.GetLiveDisplays();
            foreach (var setting in settings)
            {
                var live = _profileEditorService.ResolveLiveDisplay(setting, displayConfigs);
                ReconcileAdvancedColorCapabilities(setting, live);
            }

            var displayGroups = DisplayGroupBuilder.GroupDisplaysForUI(settings);
            var cloneGroupCount = displayGroups.Count(g => g.IsCloneGroup);
            var cloneGroupDisplayCount = displayGroups.Where(g => g.IsCloneGroup).Sum(g => g.AllMembers.Count);

            foreach (var group in displayGroups)
            {
                AddDisplaySettingControl(
                    group.RepresentativeSetting,
                    isCloneGroup: group.IsCloneGroup,
                    cloneGroupMembers: group.AllMembers,
                    displayConfigs: displayConfigs);
            }

            if (cloneGroupCount > 0)
            {
                _logger.Info($"Loaded {TextFormat.Plural(settings.Count, "display")} with " +
                             $"{TextFormat.Plural(cloneGroupCount, "clone group")} " +
                             $"({cloneGroupDisplayCount} displays in clone groups)");
                return $"Loaded {TextFormat.Plural(settings.Count, "display")} " +
                       $"({TextFormat.Plural(cloneGroupCount, "clone group")} with " +
                       $"{cloneGroupDisplayCount} displays)";
            }

            _logger.Info($"Loaded {TextFormat.Plural(settings.Count, "display")}");
            return $"Loaded {TextFormat.Plural(settings.Count, "display")}";
        }

        internal static void ReconcileAdvancedColorCapabilities(DisplaySetting setting, DisplayConfigInfo live)
        {
            if (setting == null || live == null || !live.IsAdvancedColorInfoAvailable) return;

            setting.IsHdrSupported = live.IsHdrSupported;
            setting.IsWcgSupported = live.IsWcgSupported;
            setting.LastKnownHdrSupported = live.IsHdrSupported;
            setting.LastKnownWcgSupported = live.IsWcgSupported;
        }

        private void PopulateFields()
        {
            ProfileNameTextBox.Text = _profile.Name;
            ProfileDescriptionTextBox.Text = _profile.Description;
            DefaultProfileCheckBox.IsChecked = _profileEditorService.GetDefaultProfile()?.Id == _profile.Id;
            _pendingIconFilename = _profile.Icon;
            RefreshIconPreview();
            _ = PopulateIconGridAsync();

            LoadDisplaySettings(_profile.DisplaySettings);

            if (_profile.HotkeyConfig != null)
            {
                HotkeyEditor.HotkeyConfig = _profile.HotkeyConfig.Clone();
                EnableHotkeyCheckBox.IsChecked = _profile.HotkeyConfig.IsEnabled;
            }
            else
            {
                HotkeyEditor.HotkeyConfig = new HotkeyConfig();
                EnableHotkeyCheckBox.IsChecked = false;
            }

            CheckForHotkeyConflicts();

            _suppressAudioSelection = true;
            try
            {
                EnableAudioCheckBox.IsChecked = _profile.AudioSettings?.Enabled == true;
                if (_profile.AudioSettings != null)
                {
                    ApplyOutputDeviceCheckBox.IsChecked = _profile.AudioSettings.ApplyPlaybackDevice;
                    ApplyInputDeviceCheckBox.IsChecked = _profile.AudioSettings.ApplyCaptureDevice;
                }
            }
            finally
            {
                _suppressAudioSelection = false;
            }

            _ = LoadAudioDevices();

            EnableWallpaperCheckBox.IsChecked = _profile.WallpaperSettings?.Enabled == true;
            PopulateWallpaperOptions();
            UpdateWallpaperModeIndicator();

            EnableScriptsCheckBox.IsChecked = _profile.ScriptSettings?.Enabled == true;
            UpdateClearIconButtonState();

            _scriptList.Clear();
            if (_profile.ScriptSettings?.Scripts != null)
            {
                string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string scriptsFolder = System.IO.Path.Combine(appDataPath, "DisplayProfileManager", "Scripts");

                foreach (var script in _profile.ScriptSettings.Scripts)
                {
                    string fullPath = System.IO.Path.IsPathRooted(script.FileName) ? script.FileName : System.IO.Path.Combine(scriptsFolder, script.FileName);
                    bool fileExists = System.IO.File.Exists(fullPath);
                    _scriptList.Add(new ScriptListEntry
                    {
                        FilePath = fullPath,
                        FileName = fileExists ? System.IO.Path.GetFileName(fullPath) : $"{System.IO.Path.GetFileName(fullPath)} (Not Found)",
                        Arguments = script.Arguments ?? string.Empty,
                        IsEnabled = script.IsEnabled,
                        IsDeleted = false
                    });
                }
            }

            ScriptsItemsControl.ItemsSource = _scriptList;
            UpdateScriptsVisibility();
            UpdateScriptControlsState();
            UpdateHotkeyControlsState();
        }

        internal static async Task LoadDisplaySettingsAndRefreshAsync(Action load, Func<Task> refresh)
        {
            load();
            await refresh();
        }

        private async void LoadDisplaysButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                StatusTextBlock.Text = "Loading current display settings...";
                LoadDisplaysButton.IsEnabled = false;

                var currentSettings = await _profileEditorService.CaptureCurrentDisplaySettingsAsync();
                if (_closed) return;
                await RefreshVrrCapabilityAsync();
                if (_closed) return;
                await LoadDisplaySettingsAndRefreshAsync(() => StatusTextBlock.Text = LoadDisplaySettings(currentSettings), RefreshFreeSyncCapabilityAsync);
                if (_closed) return;
                _logger.Info($"Load: {currentSettings.Count} physical displays loaded, " + $"{_displayControls.Count} controls created");
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = "Error loading displays";
                MessageBox.Show($"Error loading current display settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                LoadDisplaysButton.IsEnabled = true;
            }
        }

        private void AddDisplaySettingControl(
            DisplaySetting setting,
            bool isCloneGroup = false,
            List<DisplaySetting> cloneGroupMembers = null,
            List<DisplayConfigInfo> displayConfigs = null)
        {
            if (DisplaySettingsPanel.Children.Count == 1 && DisplaySettingsPanel.Children[0] is TextBlock)
                DisplaySettingsPanel.Children.Clear();

            var control = new DisplaySettingControl(_profileEditorService, setting, isCloneGroup, cloneGroupMembers, displayConfigs)
            {
                OnCloneGroupChanged = RebuildDisplayControls
            };
            control.SetVrrModelAvailability(_hasNvidiaVrr);
            control.SetFreeSyncAvailability(_freeSyncSupported);
            _displayControls.Add(control);
            DisplaySettingsPanel.Children.Add(control);
        }

        private DisplaySettingControl RebuildDisplayControls(DisplaySetting source)
        {
            return RebuildDisplayControls(_loadedDisplaySettings, _displayControls, source, settings =>
            {
                _profile.DisplaySettings.Clear();
                _profile.DisplaySettings.AddRange(settings);
                LoadDisplaySettings(_profile.DisplaySettings);
            });
        }

        internal static List<(DisplaySetting Original, DisplaySetting Updated)> GetUpdatesInLoadedOrder(
            List<DisplaySetting> loaded,
            List<DisplaySettingControl> controls)
        {
            // Two displays can share a device name and target ID
            return [.. controls
                .SelectMany(control => control.CloneGroupMembers.Zip(control.GetDisplaySettings()))
                .OrderBy(pair => loaded.FindIndex(setting => ReferenceEquals(setting, pair.First)))];
        }

        internal static DisplaySettingControl RebuildDisplayControls(
            List<DisplaySetting> loaded,
            List<DisplaySettingControl> controls,
            DisplaySetting source,
            Action<List<DisplaySetting>> load)
        {
            var updates = GetUpdatesInLoadedOrder(loaded, controls);
            load(updates.Select(pair => pair.Updated).ToList());

            var updatedSource = updates.FirstOrDefault(pair => ReferenceEquals(pair.Original, source)).Updated;
            return controls.FirstOrDefault(control => control.CloneGroupMembers.Any(member => ReferenceEquals(member, updatedSource)))
                ?? controls.FirstOrDefault();
        }

        private async void IdentifyDisplaysButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                StatusTextBlock.Text = "Identifying monitors...";
                IdentifyDisplaysButton.IsEnabled = false;

                List<DisplaySetting> displaySettings = [];

                // Prefer current control state; fall back to live query if no controls loaded
                if (_displayControls.Count > 0)
                {
                    displaySettings = _profile.DisplaySettings;

                    if (displaySettings.Count == 0)
                    {
                        foreach (var control in _displayControls)
                        {
                            var settings = control.GetDisplaySettings();
                            foreach (var setting in settings)
                                displaySettings.Add(setting);
                        }
                    }
                }
                else
                    displaySettings = await _profileEditorService.CaptureCurrentDisplaySettingsAsync();

                var identifyWindows = new List<MonitorIdentifyWindow>();

                int index = 1;
                foreach (var setting in displaySettings)
                {
                    if (setting.IsEnabled)
                    {
                        if (_profileEditorService.IsMonitorConnected(setting.DeviceName))
                        {
                            if (_profileEditorService.TryGetMonitorBounds(setting.DeviceName, out var bounds))
                            {
                                var identifyWindow = new MonitorIdentifyWindow(index, bounds.Left, bounds.Top);
                                identifyWindows.Add(identifyWindow);
                            }
                        }
                    }
                    index++;
                }

                foreach (var window in identifyWindows)
                {
                    window.Show();
                    _logger.Debug(
                        "Showing identify window for monitor {Index} at position Left:{Left}, Top:{Top}",
                        window.MonitorIndex,
                        window.Left,
                        window.Top);
                }

                StatusTextBlock.Text = $"Showing identifiers on {TextFormat.Plural(identifyWindows.Count, "monitor")}";
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = "Error identifying displays";
                MessageBox.Show($"Error identifying displays: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IdentifyDisplaysButton.IsEnabled = true;
            }
        }

        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!ValidateInput()) return;
                if (!CanSaveHotkey(HotkeyEditor.HotkeyConfig, _originalHotkey, _settingsService.AreLockKeysAsHotkeysAllowed()))
                {
                    StatusTextBlock.Text = $"Shortcut {HotkeyEditor.HotkeyConfig} is unavailable while \"Allow lock keys as hotkeys\" is off";
                    RefreshHotkeyPolicy();
                    return;
                }

                SaveButton.IsEnabled = false;
                StatusTextBlock.Text = "Saving profile...";

                // Info
                _profile.Name = ProfileNameTextBox.Text.Trim();
                _profile.Description = ProfileDescriptionTextBox.Text.Trim();
                _profile.Icon = _pendingIconFilename;

                // Hotkey
                _profile.HotkeyConfig = HotkeyEditor.HotkeyConfig?.Clone() ?? new HotkeyConfig();
                bool hotkeyAssigned = _profile.HotkeyConfig.Key != Key.None;
                _profile.HotkeyConfig.IsEnabled = (EnableHotkeyCheckBox.IsChecked ?? false) && hotkeyAssigned;

                bool wasDefault = _profileEditorService.GetDefaultProfile()?.Id == _profile.Id;
                bool shouldBeDefault = DefaultProfileCheckBox.IsChecked == true;

                // Displays
                var displayUpdates = GetUpdatesInLoadedOrder(_loadedDisplaySettings, _displayControls);
                _profile.DisplaySettings.Clear();
                _profile.DisplaySettings.AddRange(displayUpdates.Select(pair => pair.Updated));
                _profile.VrrSettings ??= new VrrSetting();
                VrrMode? selectedVrrMode = GetSelectedVrrMode();
                _profile.VrrSettings.Enabled = selectedVrrMode.HasValue;
                if (selectedVrrMode.HasValue)
                    _profile.VrrSettings.Mode = selectedVrrMode.Value;

                // Wallpaper
                bool wallpaperEnabled = EnableWallpaperCheckBox.IsChecked ?? false;
                if (wallpaperEnabled)
                {
                    try
                    {
                        _profile.WallpaperSettings ??= _profileEditorService.CaptureWallpaper();

                        ApplyWallpaperOptionsToSnapshot();
                        _profile.WallpaperSettings.Enabled = true;
                    }
                    catch (Exception ex)
                    {
                        _logger.Error(ex, "Error capturing wallpaper");
                        StatusTextBlock.Text = "Error capturing wallpaper — profile saved without it";
                        _profile.WallpaperSettings = null;
                    }
                }
                else
                    _profile.WallpaperSettings?.Enabled = false;

                UpdateWallpaperModeIndicator();

                // Audio
                _profile.AudioSettings ??= new AudioSetting();
                _profile.AudioSettings.ApplyPlaybackDevice = ApplyOutputDeviceCheckBox.IsChecked ?? false;
                _profile.AudioSettings.ApplyCaptureDevice = ApplyInputDeviceCheckBox.IsChecked ?? false;
                _profile.AudioSettings.Enabled = (EnableAudioCheckBox.IsChecked ?? false) &&
                                                 (_profile.AudioSettings.ApplyPlaybackDevice || _profile.AudioSettings.ApplyCaptureDevice);

                if (OutputDeviceComboBox.SelectedItem is AudioDeviceInfo selectedOutput)
                    _profile.AudioSettings.SaveDevice(selectedOutput);
                if (InputDeviceComboBox.SelectedItem is AudioDeviceInfo selectedInput)
                    _profile.AudioSettings.SaveDevice(selectedInput);

                // Mouse
                _profile.MouseSettings = ReadMouseSettingsFromUi();

                // Scripts
                string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string scriptsFolder = System.IO.Path.Combine(appDataPath, "DisplayProfileManager", "Scripts");

                if (!System.IO.Directory.Exists(scriptsFolder))
                    System.IO.Directory.CreateDirectory(scriptsFolder);

                _profile.ScriptSettings ??= new ScriptSettings();

                _profile.ScriptSettings.Scripts = [.. _scriptList
                    .Where(s => !s.IsDeleted && !string.IsNullOrWhiteSpace(s.FilePath))
                    .Select(s => new Script
                    {
                        FileName = System.IO.Path.GetFileName(s.FilePath),
                        Arguments = s.Arguments?.Trim() ?? string.Empty,
                        IsEnabled = s.IsEnabled
                    })];

                _profile.ScriptSettings.Enabled = (EnableScriptsCheckBox.IsChecked ?? false) && _profile.ScriptSettings.Scripts.Any(s => s.IsEnabled);

                bool success = await _profileEditorService.SaveAsync(_profile, !_isEditMode);
                if (success)
                {
                    bool defaultUpdated = true;
                    if (shouldBeDefault && !wasDefault)
                        defaultUpdated = await _profileEditorService.SetDefaultAsync(_profile.Id);
                    else if (!shouldBeDefault && wasDefault)
                        defaultUpdated = await _profileEditorService.SetDefaultAsync(null);

                    if (!defaultUpdated)
                    {
                        StatusTextBlock.Text = "Profile saved, but failed to update default profile";
                        MessageBox.Show(
                            "The profile was saved, but the default profile setting could not be updated.",
                            "Profile Saved",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }

                    DialogResult = true;
                    Close();
                }
                else
                {
                    StatusTextBlock.Text = "Failed to save profile";
                    MessageBox.Show("Failed to save profile. Please try again.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = "Error saving profile";
                MessageBox.Show($"Error saving profile: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SaveButton.IsEnabled = true;
            }
        }

        private bool ValidateInput()
        {
            if (string.IsNullOrWhiteSpace(ProfileNameTextBox.Text))
            {
                MessageBox.Show("Please enter a profile name.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                ProfileNameTextBox.Focus();
                return false;
            }

            // Reject duplicate names (case-insensitive, excluding current profile in edit mode)
            var trimmedName = ProfileNameTextBox.Text.Trim();
            if (!_isEditMode || !trimmedName.Equals(_profile.Name, StringComparison.OrdinalIgnoreCase))
            {
                if (_profileEditorService.HasProfile(trimmedName))
                {
                    MessageBox.Show(
                        "A profile with this name already exists. Please choose a different name.",
                        "Validation Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    ProfileNameTextBox.Focus();
                    return false;
                }
            }

            CheckForHotkeyConflicts();
            if (HotkeyEditor.HasConflict)
            {
                MessageBox.Show(
                    "This hotkey is already configured for another action. Choose a different key combination.",
                    "Validation Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                HotkeyEditor.Focus();
                return false;
            }

            if (_displayControls.Count == 0)
            {
                MessageBox.Show("Please add at least one display setting.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            foreach (var control in _displayControls)
            {
                if (!control.ValidateInput())
                {
                    return false;
                }
            }

            if (ApplyOutputDeviceCheckBox.IsChecked == true && OutputDeviceComboBox.SelectedItem == null)
            {
                MessageBox.Show("Please select an audio output device.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                ApplyOutputDeviceCheckBox.Focus();
                return false;
            }

            if (ApplyInputDeviceCheckBox.IsChecked == true && InputDeviceComboBox.SelectedItem == null)
            {
                MessageBox.Show("Please select an audio input device.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                ApplyInputDeviceCheckBox.Focus();
                return false;
            }

            return true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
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
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        protected override void OnStateChanged(EventArgs e)
        {
            TitleBarLayout.UpdateMargin(this, TitleBarGrid, TitleBarRowDefinition);
            base.OnStateChanged(e);
        }

        private void RefreshIconPreview(bool refresh = false)
        {
            UpdateClearIconButtonState();
            if (string.IsNullOrWhiteSpace(_pendingIconFilename))
            {
                IconPreviewImage.Source = null;
                IconFilenameTextBlock.Text = "No icon";
                if (refresh)
                    StatusTextBlock.Text = "Icon cleared";
            }
            else
            {
                IconPreviewImage.Source = ProfileIconProvider.LoadImageSource(_pendingIconFilename);
                IconFilenameTextBlock.Text = _pendingIconFilename;
                if (refresh)
                    StatusTextBlock.Text = $"Icon set to '{_pendingIconFilename}'";
            }
        }

        private async Task PopulateIconGridAsync()
        {
            var icons = await Task.Run(() => _profileEditorService.GetAvailableIcons());

            BuiltinIconsPanel.Children.Clear();

            BuiltinIconsPanel.HorizontalAlignment = HorizontalAlignment.Left;

            foreach (string filename in icons)
            {
                var src = await Task.Run(() => ProfileIconProvider.LoadImageSource(filename, 32));
                if (src == null) continue;

                src.Freeze();

                var btn = new ToggleButton
                {
                    Width = 42,
                    Height = 42,
                    Margin = new Thickness(3),
                    Tag = filename,
                    IsChecked = filename == _pendingIconFilename,
                    ToolTip = filename,
                    Cursor = Cursors.Hand,
                    Style = (Style)FindResource("IconTileStyle")
                };
                var imgAsync = new Image
                {
                    Source = src,
                    Width = 32,
                    Height = 32,
                    IsHitTestVisible = false,
                    SnapsToDevicePixels = true
                };
                RenderOptions.SetBitmapScalingMode(imgAsync, BitmapScalingMode.HighQuality);
                btn.Content = imgAsync;
                btn.Checked += IconButton_Checked;
                BuiltinIconsPanel.Children.Add(btn);
            }

            NoBuiltinIconsTextBlock.Visibility = BuiltinIconsPanel.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SyncIconSelection()
        {
            foreach (var child in BuiltinIconsPanel.Children)
                if (child is ToggleButton btn)
                    btn.IsChecked = (btn.Tag as string) == _pendingIconFilename;
        }

        private void IconButton_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is ToggleButton btn)
            {
                _pendingIconFilename = btn.Tag as string;
                RefreshIconPreview(true);
                SyncIconSelection();
            }
        }

        private async void ImportIconButton_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import Profile Icon",
                Filter = "Icon (*.ico)|*.ico",
                Multiselect = false
            };

            if (dlg.ShowDialog() != true) return;

            ImportIconButton.IsEnabled = false;
            StatusTextBlock.Text = "Importing icon...";
            try
            {
                _pendingIconFilename = await _profileEditorService.ImportIconAsync(dlg.FileName);
                await PopulateIconGridAsync();
                RefreshIconPreview(true);
                SyncIconSelection();
            }
            catch (InvalidOperationException ex)
            {
                StatusTextBlock.Text = "Import failed";
                MessageBox.Show(ex.Message, "Import Failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = "Import failed";
                MessageBox.Show($"Error importing icon:\n{ex.Message}", "Import Failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                ImportIconButton.IsEnabled = true;
            }
        }

        private void UpdateClearIconButtonState() => ClearIconButton.IsEnabled = !string.IsNullOrWhiteSpace(_pendingIconFilename);

        private void ClearIconButton_Click(object sender, RoutedEventArgs e)
        {
            _pendingIconFilename = null;
            RefreshIconPreview(true);
            SyncIconSelection();
        }

        internal static void RefreshDeviceSelector(
            ComboBox selector,
            ObservableCollection<AudioDeviceInfo> devices,
            AudioDeviceList active,
            AudioDeviceInfo remembered,
            AudioDeviceInfo windowsDefault)
        {
            var match = remembered == null ? null : AudioDeviceMatcher.Resolve(remembered, active).Device;
            var entries = active.Devices.Select(device =>
            {
                // A failed read must not erase known details
                var known = remembered != null && SameId(remembered, device.Id) ? remembered : devices.FirstOrDefault(d => SameId(d, device.Id));
                string knownName = string.IsNullOrEmpty(known?.SystemName) ? device.Name : known.SystemName;
                return CreateDeviceEntry(
                    device,
                    device.SystemName ?? knownName,
                    device.HardwareId ?? known?.HardwareId,
                    device.ContainerId ?? known?.ContainerId,
                    true);
            }).ToList();

            if (remembered != null && match == null)
                entries.Add(CreateDeviceEntry(remembered, remembered.SystemName, remembered.HardwareId, remembered.ContainerId, false));

            string selectedId = remembered == null ? windowsDefault?.Id : match?.Id ?? remembered.Id;

            for (int i = 0; i < entries.Count; i++)
            {
                var existing = devices.Skip(i).FirstOrDefault(d => SameId(d, entries[i].Id));
                if (existing == null)
                {
                    devices.Insert(i, entries[i]);
                    continue;
                }

                int current = devices.IndexOf(existing);
                if (current != i)
                    devices.Move(current, i);
                if (existing.SystemName != entries[i].SystemName ||
                    existing.HardwareId != entries[i].HardwareId ||
                    existing.ContainerId != entries[i].ContainerId ||
                    existing.IsAvailable != entries[i].IsAvailable)
                    devices[i] = entries[i];
            }

            while (devices.Count > entries.Count)
                devices.RemoveAt(devices.Count - 1);

            selector.SelectedItem = devices.FirstOrDefault(d => SameId(d, selectedId)) ?? devices.FirstOrDefault();
        }

        private static bool SameId(AudioDeviceInfo device, string id) => string.Equals(device.Id, id, StringComparison.OrdinalIgnoreCase);

        private static AudioDeviceInfo CreateDeviceEntry(AudioDeviceInfo device, string name, string hardwareId, string containerId, bool isAvailable)
        {
            return new()
            {
                Id = device.Id,
                Name = name,
                SystemName = name,
                HardwareId = hardwareId,
                ContainerId = containerId,
                IsActive = isAvailable,
                IsAvailable = isAvailable,
                Type = device.Type
            };
        }

        private async Task LoadAudioDevices()
        {
            _audioLoadCts?.Cancel();
            _audioLoadCts = new CancellationTokenSource();
            var token = _audioLoadCts.Token;

            try
            {
                var (playback, capture, defaultPlayback, defaultCapture) = await Task.Run(() => (
                    _profileEditorService.GetAudioDevices(DeviceType.Playback),
                    _profileEditorService.GetAudioDevices(DeviceType.Capture),
                    _profileEditorService.GetDefaultAudioDevice(DeviceType.Playback),
                    _profileEditorService.GetDefaultAudioDevice(DeviceType.Capture)), token);
                token.ThrowIfCancellationRequested();

                // No awaits from here on, so a newer choice or load cannot be overwritten
                bool useSaved = _isEditMode && !_audioDevicesLoaded;
                var rememberedPlayback = useSaved
                    ? _profile.AudioSettings?.GetSavedDevice(DeviceType.Playback)
                    : OutputDeviceComboBox.SelectedItem as AudioDeviceInfo;
                var rememberedCapture = useSaved
                    ? _profile.AudioSettings?.GetSavedDevice(DeviceType.Capture)
                    : InputDeviceComboBox.SelectedItem as AudioDeviceInfo;

                _suppressAudioSelection = true;
                try
                {
                    RefreshDeviceSelector(OutputDeviceComboBox, _playbackDevices, playback, rememberedPlayback, defaultPlayback);
                    RefreshDeviceSelector(InputDeviceComboBox, _captureDevices, capture, rememberedCapture, defaultCapture);
                    _audioDevicesLoaded = true;
                }
                finally
                {
                    _suppressAudioSelection = false;
                }
            }
            catch (OperationCanceledException)
            {
                _logger.Debug("Audio device load canceled");
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error loading audio devices");
                StatusTextBlock.Text = "Failed to load audio devices";
            }

            UpdateAudioUiState();
        }

        private async void AudioDeviceComboBox_DropDownOpened(object sender, EventArgs e)
        {
            try
            {
                await LoadAudioDevices();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error refreshing audio devices");
                StatusTextBlock.Text = "Error refreshing audio devices";
            }
        }

        private void LoadWallpaperButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _profile.WallpaperSettings = _profileEditorService.CaptureWallpaper();
                _profile.WallpaperSettings.Enabled = true;
                EnableWallpaperCheckBox.IsChecked = true;
                PopulateWallpaperOptions();
                UpdateWallpaperModeIndicator();
                StatusTextBlock.Text = $"Current wallpaper captured ({WallpaperModeFormatter.Display(_profile.WallpaperSettings.Mode)})";
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error capturing wallpaper");
                StatusTextBlock.Text = "Error capturing wallpaper";
            }
        }

        private static readonly uint[] _slideshowIntervals = [60, 600, 1800, 3600, 21600, 86400];

        private bool _suppressWallpaperEvents;
        private List<uint> _intervalOptions = [];

        private void PopulateWallpaperOptions()
        {
            _suppressWallpaperEvents = true;
            try
            {
                var snapshot = _profile.WallpaperSettings;

                var argb = snapshot?.SolidColorArgb ?? 0;

                var backgroundBrush = new SolidColorBrush(Color.FromRgb((byte)argb, (byte)(argb >> 8), (byte)(argb >> 16)));
                backgroundBrush.Freeze();

                WallpaperColorSwatch.Background = backgroundBrush;

                WallpaperFitmentComboBox.ItemsSource = WallpaperModeFormatter.AllPositions
                    .Select(p => new FitmentOption(char.ToUpper(p[0]) + p[1..], backgroundBrush))
                    .ToList();

                var intervals = _slideshowIntervals.ToList();
                var captured = snapshot?.SlideshowConfig?.IntervalSeconds ?? 1800;
                if (!intervals.Contains(captured)) intervals.Add(captured);
                intervals.Sort();
                _intervalOptions = intervals;
                WallpaperIntervalComboBox.ItemsSource = intervals.Select(DescribeInterval).ToList();

                var position = WallpaperModeFormatter.NormalizePosition(snapshot?.Position);
                WallpaperFitmentComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(WallpaperModeFormatter.AllPositions, position));

                WallpaperIntervalComboBox.SelectedIndex = intervals.IndexOf(captured);

                WallpaperShuffleCheckBox.IsChecked = snapshot?.SlideshowConfig?.Shuffle ?? false;
            }
            finally
            {
                _suppressWallpaperEvents = false;
            }

            UpdateWallpaperPreview();
            UpdateWallpaperOptionsEnabled();
        }

        private void UpdateWallpaperPreview()
        {
            WallpaperPreviewImage.Source = null;
            WallpaperPreviewSolid.Visibility = Visibility.Collapsed;
            WallpaperPreviewEmptyText.Visibility = Visibility.Visible;

            var snapshot = _profile.WallpaperSettings;

            if (snapshot != null && snapshot.Mode == WallpaperMode.Solid)
            {
                var argb = snapshot.SolidColorArgb;
                WallpaperPreviewSolid.Background = new SolidColorBrush(Color.FromRgb((byte)argb, (byte)(argb >> 8), (byte)(argb >> 16)));
                WallpaperPreviewSolid.Visibility = Visibility.Visible;
                WallpaperPreviewEmptyText.Visibility = Visibility.Collapsed;
                return;
            }

            var path = WallpaperPreviewProvider.GetSnapshotPreviewPath(snapshot);
            if (path == null) return;

            try
            {
                // Load bitmap into memory so WPF does not retain source file
                var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                using (var stream = System.IO.File.OpenRead(path))
                {
                    bitmap.BeginInit();
                    bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bitmap.DecodePixelWidth = 192;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                }
                bitmap.Freeze();

                WallpaperPreviewImage.Source = bitmap;
                WallpaperPreviewEmptyText.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Wallpaper preview could not be decoded");
            }
        }

        private static string DescribeInterval(uint seconds)
        {
            if (seconds < 60)
            {
                return TextFormat.Plural(seconds, "second");
            }
            if (seconds < 3600)
            {
                return TextFormat.Plural(seconds / 60, "minute");
            }
            if (seconds < 86400)
            {
                return TextFormat.Plural(seconds / 3600, "hour");
            }
            return "1 day";
        }

        private static void SetSectionState(UIElement panel, UIElement control, bool applicable, bool active)
        {
            control.IsEnabled = applicable;
            panel.Opacity = !applicable ? UiOpacity.Blocked : (active ? 1.0 : UiOpacity.Inactive);
        }

        private static bool IsLetterboxFitment(string fit) => string.Equals(fit, "fit", StringComparison.OrdinalIgnoreCase) || string.Equals(fit, "center", StringComparison.OrdinalIgnoreCase);

        private sealed class FitmentOption(string name, Brush background)
        {
            public string Name { get; } = name;
            public Brush Background { get; } = background;
            public Visibility ShowSwatch { get; } = IsLetterboxFitment(name) ? Visibility.Visible : Visibility.Collapsed;

            public override string ToString() => Name;
        }

        internal static (bool HasFitment, bool HasColor, bool HasSlideshow) GetWallpaperOptionApplicability(WallpaperMode? mode)
        {
            bool hasSlideshow = mode == WallpaperMode.Slideshow;
            return (HasFitment: mode == WallpaperMode.Picture ||
                                hasSlideshow, HasColor: mode == WallpaperMode.Solid ||
                                                        mode == WallpaperMode.Picture ||
                                                        hasSlideshow, HasSlideshow: hasSlideshow);
        }

        private void UpdateWallpaperOptionsEnabled()
        {
            bool enabled = EnableWallpaperCheckBox.IsChecked == true;
            var (hasFitment, hasColor, hasSlideshow) = GetWallpaperOptionApplicability(_profile.WallpaperSettings?.Mode);

            SetSectionState(WallpaperFitmentPanel, WallpaperFitmentComboBox, hasFitment, enabled);
            SetSectionState(WallpaperIntervalPanel, WallpaperIntervalComboBox, hasSlideshow, enabled);
            SetSectionState(WallpaperShufflePanel, WallpaperShuffleCheckBox, hasSlideshow, enabled);
            SetSectionState(WallpaperSourcePanel, WallpaperSourceButton, hasSlideshow, enabled);
            SetSectionState(WallpaperColorPanel, WallpaperColorButton, hasColor, enabled);
        }

        private void ApplyWallpaperOptionsToSnapshot()
        {
            var snapshot = _profile.WallpaperSettings;
            if (snapshot == null) return;

            int fitment = WallpaperFitmentComboBox.SelectedIndex;
            if (fitment >= 0 && fitment < WallpaperModeFormatter.AllPositions.Length)
                snapshot.Position = WallpaperModeFormatter.AllPositions[fitment];

            if (snapshot.Mode != WallpaperMode.Slideshow) return;

            int interval = WallpaperIntervalComboBox.SelectedIndex;
            var config = EnsureSlideshowConfig();
            if (interval >= 0 && interval < _intervalOptions.Count)
                config.IntervalSeconds = _intervalOptions[interval];

            config.Shuffle = WallpaperShuffleCheckBox.IsChecked == true;
        }

        private void EnableWallpaperCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressWallpaperEvents) return;

            if (EnableWallpaperCheckBox.IsChecked == true && _profile.WallpaperSettings == null)
            {
                try
                {
                    _profile.WallpaperSettings = _profileEditorService.CaptureWallpaper();
                    PopulateWallpaperOptions();
                    UpdateWallpaperModeIndicator();
                    StatusTextBlock.Text = $"Current wallpaper captured ({WallpaperModeFormatter.Display(_profile.WallpaperSettings.Mode)})";
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Wallpaper capture on enable failed");
                }
            }

            UpdateWallpaperOptionsEnabled();
        }

        private void WallpaperColorButton_Click(object sender, RoutedEventArgs e)
        {
            var snapshot = _profile.WallpaperSettings;
            if (snapshot == null) return;

            var argb = snapshot.SolidColorArgb;
            uint initialColor = (uint)((byte)argb | ((byte)(argb >> 8) << 8) | ((byte)(argb >> 16) << 16));
            if (!NativeColorDialog.TryChooseColor(new WindowInteropHelper(this).Handle, initialColor, out uint selectedColor)) return;

            snapshot.SolidColorArgb = selectedColor;
            _logger.Debug($"Background color set to COLORREF 0x{snapshot.SolidColorArgb:X6}");
            PopulateWallpaperOptions();
            UpdateWallpaperPreview();
            StatusTextBlock.Text = "Background color set";
        }

        private void WallpaperSourceButton_Click(object sender, RoutedEventArgs e)
        {
            var snapshot = _profile.WallpaperSettings;
            if (snapshot?.SlideshowConfig == null) return;

            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Choose slideshow folder",
                InitialDirectory = snapshot.SlideshowConfig.SourcePaths.FirstOrDefault() ?? string.Empty
            };

            if (dialog.ShowDialog(this) != true) return;

            snapshot.SlideshowConfig.SourcePaths = [dialog.FolderName];
            UpdateWallpaperPreview();
            StatusTextBlock.Text = $"Slideshow source set to {dialog.FolderName}";
        }

        private void WallpaperFitmentComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressWallpaperEvents || _profile.WallpaperSettings == null) return;

            int i = WallpaperFitmentComboBox.SelectedIndex;
            if (i < 0 || i >= WallpaperModeFormatter.AllPositions.Length) return;

            _profile.WallpaperSettings.Position = WallpaperModeFormatter.AllPositions[i];
        }

        private void WallpaperIntervalComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressWallpaperEvents || _profile.WallpaperSettings == null) return;

            int i = WallpaperIntervalComboBox.SelectedIndex;
            if (i < 0 || i >= _intervalOptions.Count) return;

            EnsureSlideshowConfig().IntervalSeconds = _intervalOptions[i];
        }

        private void WallpaperShuffleCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressWallpaperEvents || _profile.WallpaperSettings == null) return;

            EnsureSlideshowConfig().Shuffle = WallpaperShuffleCheckBox.IsChecked == true;
        }

        private SlideshowConfig EnsureSlideshowConfig()
        {
            if (_profile.WallpaperSettings.SlideshowConfig == null)
                _profile.WallpaperSettings.SlideshowConfig = new SlideshowConfig();

            return _profile.WallpaperSettings.SlideshowConfig;
        }

        private void UpdateWallpaperModeIndicator()
        {
            var mode = _profile.WallpaperSettings?.Mode;
            WallpaperModeTextBlock.Text = mode == null || mode == WallpaperMode.Unknown ? "Wallpaper" : WallpaperModeFormatter.Display(mode.Value);
        }

        private void OutputDeviceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressAudioSelection) return;

            if (OutputDeviceComboBox.SelectedItem is AudioDeviceInfo device)
                if (!string.IsNullOrEmpty(device.Id))
                    StatusTextBlock.Text = $"Output device: {device.DisplayName}";
        }

        private void InputDeviceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressAudioSelection) return;

            if (InputDeviceComboBox.SelectedItem is AudioDeviceInfo device)
                if (!string.IsNullOrEmpty(device.Id))
                    StatusTextBlock.Text = $"Input device: {device.DisplayName}";
        }

        private void ApplyOutputDeviceCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressAudioSelection) return;

            StatusTextBlock.Text = "Output device enabled";
            EnableAudioSectionForFirstDevice();
        }

        private void ApplyOutputDeviceCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            StatusTextBlock.Text = "Output device disabled";
            UpdateAudioUiState();
        }

        private void ApplyInputDeviceCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressAudioSelection) return;

            StatusTextBlock.Text = "Input device enabled";
            EnableAudioSectionForFirstDevice();
        }

        private void ApplyInputDeviceCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            StatusTextBlock.Text = "Input device disabled";
            UpdateAudioUiState();
        }

        private void EnableAudioSectionForFirstDevice()
        {
            bool onlyOne = (ApplyOutputDeviceCheckBox.IsChecked == true) ^ (ApplyInputDeviceCheckBox.IsChecked == true);
            if (onlyOne && !_audioSettingsDisabled)
                EnableAudioCheckBox.IsChecked = true;

            UpdateAudioUiState();
        }

        private void EnableAudioCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (!_suppressAudioSelection)
                _audioSettingsDisabled = EnableAudioCheckBox.IsChecked == false;

            UpdateAudioUiState();
        }

        private void UpdateAudioUiState()
        {
            bool noDevices = _audioDevicesLoaded && !_playbackDevices.Any() && !_captureDevices.Any();
            bool sectionOn = EnableAudioCheckBox.IsChecked == true;
            bool outputOn = ApplyOutputDeviceCheckBox.IsChecked == true;
            bool inputOn = ApplyInputDeviceCheckBox.IsChecked == true;
            bool outputUnavailable = OutputDeviceComboBox.SelectedItem is AudioDeviceInfo { IsAvailable: false };
            bool inputUnavailable = InputDeviceComboBox.SelectedItem is AudioDeviceInfo { IsAvailable: false };

            EnableAudioCheckBox.IsEnabled = !noDevices;

            EnableAudioCheckBox.Opacity = noDevices || !(outputOn || inputOn) ? UiOpacity.Blocked : (sectionOn ? 1.0 : UiOpacity.Inactive);

            ApplyOutputDeviceCheckBox.Opacity = noDevices ? UiOpacity.Blocked : (sectionOn ? 1.0 : UiOpacity.Inactive);
            ApplyInputDeviceCheckBox.Opacity = noDevices ? UiOpacity.Blocked : (sectionOn ? 1.0 : UiOpacity.Inactive);

            OutputDeviceComboBox.Opacity = outputUnavailable || noDevices || !outputOn ? UiOpacity.Blocked : (sectionOn ? 1.0 : UiOpacity.Inactive);
            InputDeviceComboBox.Opacity = inputUnavailable || noDevices || !inputOn ? UiOpacity.Blocked : (sectionOn ? 1.0 : UiOpacity.Inactive);
        }

        private void InitializeDeviceSettings()
        {
            if (!_isEditMode)
            {
                try
                {
                    _profile.MouseSettings = _profileEditorService.CaptureCurrentMouseSettings();
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Could not read current mouse settings");
                    _profile.MouseSettings = new MouseSetting();
                }
            }

            _profile.MouseSettings ??= new MouseSetting();

            _suppressDeviceSettingEvents = true;
            try
            {
                LoadMouseSettingsIntoUi(_profile.MouseSettings);
                EnableMouseCheckBox.IsChecked = _profile.MouseSettings.Enabled;
            }
            finally
            {
                _suppressDeviceSettingEvents = false;
            }

            UpdateMouseUiState();
        }

        private void LoadMouseSettingsIntoUi(MouseSetting settings)
        {
            ApplySwapButtonsCheckBox.IsChecked = settings.ApplySwapButtons;
            SelectSegment(PrimaryButtonSelector, settings.SwapButtons.ToString());
            ApplyDoubleClickTimeCheckBox.IsChecked = settings.ApplyDoubleClickTime;
            DoubleClickTimeSlider.Value = MouseSetting.ClampDoubleClickTime(settings.DoubleClickTime);
            ApplyPointerSpeedCheckBox.IsChecked = settings.ApplyPointerSpeed;
            PointerSpeedSlider.Value = settings.ClampedPointerSpeed();
            ApplyPointerPrecisionCheckBox.IsChecked = settings.ApplyPointerPrecision;
            SelectSegment(PointerPrecisionSelector, settings.EnhancePointerPrecision.ToString());
            ApplyMouseTrailsCheckBox.IsChecked = settings.ApplyMouseTrails;
            SelectMouseTrails(MouseSetting.NormalizeMouseTrails(settings.MouseTrails));
            ApplyVerticalScrollCheckBox.IsChecked = settings.ApplyVerticalScroll;
            VerticalScrollSlider.Value = settings.ClampedVerticalScroll();
            ApplyHorizontalScrollCheckBox.IsChecked = settings.ApplyHorizontalScroll;
            HorizontalScrollSlider.Value = settings.ClampedHorizontalScroll();

            foreach (var (slider, box, _) in MouseValueControls())
                ShowSliderValue(slider, box);
        }

        private void SelectMouseTrails(int length)
        {
            var segments = ((Panel)MouseTrailsSelector.Child).Children;
            foreach (var extra in Segments(MouseTrailsSelector).Where(segment => segment.Name == "ExtraMouseTrailsSegment").ToList())
                segments.Remove(extra);

            string tag = length.ToString();
            if (!Segments(MouseTrailsSelector).Any(segment => segment.Tag as string == tag))
            {
                var first = Segments(MouseTrailsSelector).First();
                var extra = new RadioButton
                {
                    Name = "ExtraMouseTrailsSegment",
                    Content = tag,
                    Tag = tag,
                    GroupName = first.GroupName,
                    Padding = first.Padding,
                    Style = first.Style
                };
                AutomationProperties.SetName(extra, $"Mouse Trails: {tag}");
                extra.Checked += MouseOptionSegment_Checked;
                segments.Add(extra);
            }

            SelectSegment(MouseTrailsSelector, tag);
        }

        private MouseSetting ReadMouseSettingsFromUi()
        {
            var settings = _profile.MouseSettings?.Clone() ?? new MouseSetting();

            foreach (var (slider, box, _) in MouseValueControls())
                CommitMouseNumber(slider, box);

            settings.ApplySwapButtons = ApplySwapButtonsCheckBox.IsChecked == true;
            if (GetSelectedSegment(PrimaryButtonSelector) is string swap)
                settings.SwapButtons = bool.Parse(swap);

            settings.ApplyDoubleClickTime = ApplyDoubleClickTimeCheckBox.IsChecked == true;
            settings.DoubleClickTime = SliderInt(DoubleClickTimeSlider);

            settings.ApplyPointerSpeed = ApplyPointerSpeedCheckBox.IsChecked == true;
            settings.PointerSpeed = SliderInt(PointerSpeedSlider);

            settings.ApplyPointerPrecision = ApplyPointerPrecisionCheckBox.IsChecked == true;
            if (GetSelectedSegment(PointerPrecisionSelector) is string precision)
                settings.EnhancePointerPrecision = bool.Parse(precision);

            settings.ApplyMouseTrails = ApplyMouseTrailsCheckBox.IsChecked == true;
            if (GetSelectedSegment(MouseTrailsSelector) is string trails)
                settings.MouseTrails = int.Parse(trails);

            settings.ApplyVerticalScroll = ApplyVerticalScrollCheckBox.IsChecked == true;
            settings.VerticalScrollLines = SliderInt(VerticalScrollSlider);

            settings.ApplyHorizontalScroll = ApplyHorizontalScrollCheckBox.IsChecked == true;
            settings.HorizontalScrollChars = SliderInt(HorizontalScrollSlider);

            settings.Enabled = EnableMouseCheckBox.IsChecked == true && settings.AppliesAny();
            return settings;
        }

        private static IEnumerable<RadioButton> Segments(Border selector) => ((Panel)selector.Child).Children.OfType<RadioButton>();

        internal static string GetSelectedSegment(Border selector) => Segments(selector).FirstOrDefault(segment => segment.IsChecked == true)?.Tag as string;

        internal static void SelectSegment(Border selector, string tag)
        {
            foreach (var segment in Segments(selector))
                segment.IsChecked = string.Equals(segment.Tag as string, tag, StringComparison.OrdinalIgnoreCase);
        }

        private void EnableMouseCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (!_suppressDeviceSettingEvents)
                StatusTextBlock.Text = EnableMouseCheckBox.IsChecked == true ? "Mouse settings enabled" : "Mouse settings disabled";

            UpdateMouseUiState();
        }

        private void MouseOptionCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (!_suppressDeviceSettingEvents && sender is CheckBox { IsChecked: true } && EnableMouseCheckBox.IsChecked != true)
                EnableMouseCheckBox.IsChecked = true;

            UpdateMouseUiState();
        }

        private void MouseOptionSegment_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressDeviceSettingEvents) return;

            if (PointerPrecisionSelector.IsAncestorOf((DependencyObject)sender))
                ApplyPointerPrecisionCheckBox.IsChecked = true;
            else if (PrimaryButtonSelector.IsAncestorOf((DependencyObject)sender))
                ApplySwapButtonsCheckBox.IsChecked = true;
            else
                ApplyMouseTrailsCheckBox.IsChecked = true;
        }

        internal static int SliderInt(Slider slider) => (int)Math.Round(slider.Value, MidpointRounding.AwayFromZero);

        private (Slider Slider, TextBox Box, CheckBox Apply)[] MouseValueControls()
        {
            return
            [
                (PointerSpeedSlider, PointerSpeedTextBox, ApplyPointerSpeedCheckBox),
                (VerticalScrollSlider, VerticalScrollTextBox, ApplyVerticalScrollCheckBox),
                (HorizontalScrollSlider, HorizontalScrollTextBox, ApplyHorizontalScrollCheckBox),
                (DoubleClickTimeSlider, DoubleClickTimeTextBox, ApplyDoubleClickTimeCheckBox),
            ];
        }

        private void ShowSliderValue(Slider slider, TextBox box)
        {
            _syncingMouseValue = true;
            try
            {
                box.Text = SliderInt(slider).ToString();
            }
            finally
            {
                _syncingMouseValue = false;
            }
        }

        private void CommitMouseNumber(Slider slider, TextBox box)
        {
            slider.Value = CommittedMouseNumber(box.Text, (int)slider.Minimum, (int)slider.Maximum, SliderInt(slider));
            ShowSliderValue(slider, box);
        }

        internal static int CommittedMouseNumber(string text, int min, int max, int current)
        {
            if (string.IsNullOrEmpty(text) || !IsDigitText(text))
            {
                return current;
            }

            string digits = text.TrimStart('0');
            if (digits.Length > 9)
            {
                return max;
            }
            return Math.Clamp(digits.Length == 0 ? 0 : int.Parse(digits, CultureInfo.InvariantCulture), min, max);
        }

        internal static int? LiveMouseNumber(string text, int min, int max)
        {
            if (string.IsNullOrEmpty(text) || !IsDigitText(text) || text.TrimStart('0').Length > 9)
            {
                return null;
            }

            int typed = CommittedMouseNumber(text, int.MinValue, int.MaxValue, -1);
            return typed >= min && typed <= max ? typed : null;
        }

        internal static bool IsDigitText(string text) => text.All(char.IsAsciiDigit);

        private void MouseSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsInitialized) return;

            foreach (var (slider, box, apply) in MouseValueControls())
            {
                if (slider != sender) continue;
                if (!_syncingMouseValue) ShowSliderValue(slider, box);
                if (!_suppressDeviceSettingEvents) apply.IsChecked = true;
            }
        }

        private void MouseNumberTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingMouseValue || !IsInitialized) return;

            foreach (var (slider, box, apply) in MouseValueControls())
            {
                if (box != sender) continue;
                if (!_suppressDeviceSettingEvents) apply.IsChecked = true;
                if (LiveMouseNumber(box.Text, (int)slider.Minimum, (int)slider.Maximum) is not int typed) continue;

                _syncingMouseValue = true;
                try
                {
                    slider.Value = typed;
                }
                finally
                {
                    _syncingMouseValue = false;
                }
            }
        }

        private void MouseNumberTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => CommitMouseNumberFor(sender);

        private void MouseNumberTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            CommitMouseNumberFor(sender);
            ((TextBox)sender).SelectAll();
            e.Handled = true;
        }

        private void CommitMouseNumberFor(object sender)
        {
            foreach (var (slider, box, _) in MouseValueControls())
            {
                if (box == sender) CommitMouseNumber(slider, box);
            }
        }

        private void NumberTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e) => e.Handled = !IsDigitText(e.Text);

        private void NumberTextBox_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text || !IsDigitText(text)) e.CancelCommand();
        }

        internal static (MouseSetting Updated, string StatusMessage) MergeCapturedMouseSettings(MouseSetting stored, MouseCaptureResult captured)
        {
            var loaded = stored?.Clone() ?? new MouseSetting();
            if (captured == null)
            {
                return (loaded, "Failed to load current mouse settings");
            }

            if (captured.SwapButtons.HasValue)
                loaded.SwapButtons = captured.SwapButtons.Value;
            if (captured.DoubleClickTime.HasValue)
                loaded.DoubleClickTime = captured.DoubleClickTime.Value;
            if (captured.PointerSpeed.HasValue)
                loaded.PointerSpeed = captured.PointerSpeed.Value;
            if (captured.EnhancePointerPrecision.HasValue)
                loaded.EnhancePointerPrecision = captured.EnhancePointerPrecision.Value;
            if (captured.MouseTrails.HasValue)
                loaded.MouseTrails = captured.MouseTrails.Value;
            if (captured.VerticalScrollLines.HasValue)
                loaded.VerticalScrollLines = captured.VerticalScrollLines.Value;
            if (captured.HorizontalScrollChars.HasValue)
                loaded.HorizontalScrollChars = captured.HorizontalScrollChars.Value;

            string status = captured.IsComplete
                ? "Loaded current mouse settings"
                : $"Loaded mouse settings (kept existing for unavailable or unsupported: {string.Join(", ", captured.UnavailableOrUnsupportedFields)})";
            return (loaded, status);
        }

        private void LoadMouseButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var captured = _profileEditorService.CaptureCurrentMouseSettingsDetailed();
                var (loaded, statusMessage) = MergeCapturedMouseSettings(ReadMouseSettingsFromUi(), captured);

                _suppressDeviceSettingEvents = true;
                LoadMouseSettingsIntoUi(loaded);
                _suppressDeviceSettingEvents = false;

                StatusTextBlock.Text = statusMessage;
            }
            catch (Exception ex)
            {
                _suppressDeviceSettingEvents = false;
                _logger.Error(ex, "Error loading current mouse settings");
                StatusTextBlock.Text = "Failed to load current mouse settings";
            }

            UpdateMouseUiState();
        }

        private void UpdateMouseUiState()
        {
            bool sectionOn = EnableMouseCheckBox.IsChecked == true;
            bool anyOn = ApplySwapButtonsCheckBox.IsChecked == true || ApplyDoubleClickTimeCheckBox.IsChecked == true ||
                         ApplyPointerSpeedCheckBox.IsChecked == true || ApplyPointerPrecisionCheckBox.IsChecked == true ||
                         ApplyMouseTrailsCheckBox.IsChecked == true ||
                         ApplyVerticalScrollCheckBox.IsChecked == true || ApplyHorizontalScrollCheckBox.IsChecked == true;

            EnableMouseCheckBox.Opacity = !anyOn ? UiOpacity.Blocked : (sectionOn ? 1.0 : UiOpacity.Inactive);

            foreach (var (check, control) in new (CheckBox, FrameworkElement)[]
            {
                (ApplySwapButtonsCheckBox, PrimaryButtonSelector),
                (ApplyDoubleClickTimeCheckBox, DoubleClickTimePanel),
                (ApplyPointerSpeedCheckBox, PointerSpeedPanel),
                (ApplyPointerPrecisionCheckBox, PointerPrecisionSelector),
                (ApplyMouseTrailsCheckBox, MouseTrailsSelector),
                (ApplyVerticalScrollCheckBox, VerticalScrollPanel),
                (ApplyHorizontalScrollCheckBox, HorizontalScrollPanel)
            })
            {
                check.Opacity = sectionOn ? 1.0 : UiOpacity.Inactive;
                control.Opacity = check.IsChecked != true ? UiOpacity.Blocked : (sectionOn ? 1.0 : UiOpacity.Inactive);
            }
        }

        private void InitializeVrrSettings()
        {
            _profile.VrrSettings ??= new VrrSetting();
            _vrrStoredEnabled = _profile.VrrSettings.Enabled;

            _suppressVrrEvents = true;
            try
            {
                SelectVrrMode(_profile.VrrSettings.Enabled ? _profile.VrrSettings.Mode : null);
            }
            finally
            {
                _suppressVrrEvents = false;
            }

            NvidiaGsyncPanel.Visibility = _vrrStoredEnabled ? Visibility.Visible : Visibility.Collapsed;
            _ = RefreshVrrCapabilityAsync();
            _ = RefreshFreeSyncCapabilityAsync();
        }

        internal static string FormatVrrStatusNote(VrrCapability capability, bool modelAvailable)
        {
            if (modelAvailable && !capability.HasNvidia)
            {
                return $"{VrrSetting.NvidiaScopeNote} Global G-SYNC mode is unavailable, but per-model G-SYNC is available.";
            }

            return VrrSetting.FormatNvidiaScopeNote(capability);
        }

        private async Task RefreshVrrCapabilityAsync()
        {
            int refreshId = ++_vrrCapabilityRefreshId;
            SetVrrModeHelp(VrrSetting.NvidiaScopeNote);
            var capability = VrrCapability.Unavailable;
            try
            {
                capability = await Task.Run(_profileEditorService.GetVrrCapability);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Variable refresh rate capability check failed");
            }

            if (_closed || refreshId != _vrrCapabilityRefreshId) return;

            bool modelAvailable = capability.HasNvidia;
            if (!modelAvailable)
            {
                try
                {
                    modelAvailable = await Task.Run(() => _profileEditorService.IsVrrModelAvailable(capability));
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Per-model variable refresh rate capability check failed");
                }
            }

            if (_closed || refreshId != _vrrCapabilityRefreshId) return;

            _hasNvidiaVrr = modelAvailable;
            foreach (var control in _displayControls)
                control.SetVrrModelAvailability(_hasNvidiaVrr);

            bool showGlobal = capability.HasNvidia || _vrrStoredEnabled || GetSelectedVrrMode().HasValue;
            NvidiaGsyncPanel.Visibility = showGlobal ? Visibility.Visible : Visibility.Collapsed;
            SetVrrModeHelp(FormatVrrStatusNote(capability, modelAvailable));
        }

        private async Task RefreshFreeSyncCapabilityAsync()
        {
            if (_closed) return;
            int refreshId = ++_freeSyncCapabilityRefreshId;
            var members = _displayControls.SelectMany(c => c.CloneGroupMembers).ToArray();
            IReadOnlyCollection<DisplaySetting> freeSyncSupported = [];
            try
            {
                freeSyncSupported = await Task.Run(() => _profileEditorService.GetFreeSyncStates(members).Keys.ToArray());
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "FreeSync capability probe failed");
            }

            if (_closed || refreshId != _freeSyncCapabilityRefreshId) return;

            _freeSyncSupported = freeSyncSupported;
            foreach (var control in _displayControls)
                control.SetFreeSyncAvailability(_freeSyncSupported);
        }

        private void SelectVrrMode(VrrMode? mode)
        {
            bool previous = _suppressVrrEvents;
            _suppressVrrEvents = true;
            SelectSegment(VrrModeSelector, mode.HasValue ? mode.Value.ToString() : "DontChange");
            _suppressVrrEvents = previous;
        }

        private void SetVrrModeHelp(string note)
        {
            VrrModeSelector.ToolTip = note;
            foreach (var segment in Segments(VrrModeSelector))
                segment.ToolTip = segment.Tag as string == "DontChange" ? $"Leaves the current mode alone. {note}" : note;
        }

        private VrrMode? GetSelectedVrrMode() => Enum.TryParse(GetSelectedSegment(VrrModeSelector), out VrrMode mode) ? mode : null;

        private void VrrModeSegment_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressVrrEvents) return;

            VrrMode? selected = GetSelectedVrrMode();
            StatusTextBlock.Text = selected.HasValue ? $"Global G-SYNC: {VrrSetting.GetModeLabel(selected.Value)}" : "Global G-SYNC: Skip";
        }

        private async void AddScriptButton_Click(object sender, RoutedEventArgs e)
        {
            string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string profileManagerPath = System.IO.Path.Combine(appDataPath, "DisplayProfileManager");
            string scriptsPath = System.IO.Path.Combine(profileManagerPath, "Scripts");

            if (!System.IO.Directory.Exists(scriptsPath))
            {
                try
                {
                    System.IO.Directory.CreateDirectory(scriptsPath);
                }
                catch
                {
                    scriptsPath = profileManagerPath;
                }
            }

            var openFileDialog = new Microsoft.Win32.OpenFileDialog
            {
                InitialDirectory = scriptsPath,
                Filter = "Scripts (*.exe;*.ps1;*.bat;*.cmd;*.vbs;*.js;*.py;*.ahk)|*.exe;*.ps1;*.bat;*.cmd;*.vbs;*.js;*.py;*.ahk|All files (*.*)|*.*",
                Title = "Import Script",
                DereferenceLinks = false,
                Multiselect = true
            };

            if (openFileDialog.ShowDialog() != true) return;

            int existingCount = _scriptList.Count;
            var batch = await _profileEditorService.ImportScriptsAsync(openFileDialog.FileNames);
            string firstImportedFileName = null;

            foreach (var result in batch.Results)
            {
                if (!result.Success) continue;

                firstImportedFileName ??= result.ImportedFileName;
                string fullPath = System.IO.Path.Combine(scriptsPath, result.ImportedFileName);
                _scriptList.Add(new ScriptListEntry
                {
                    FilePath = fullPath,
                    FileName = System.IO.Path.GetFileName(fullPath),
                    Arguments = string.Empty,
                    IsEnabled = true,
                    IsDeleted = false
                });
            }

            if (existingCount == 0 && batch.ImportedCount > 0)
                EnableScriptsCheckBox.IsChecked = true;

            UpdateScriptsVisibility();
            UpdateScriptControlsState();

            if (batch.FailedCount == 0)
            {
                StatusTextBlock.Text = batch.ImportedCount == 1
                    ? $"'{firstImportedFileName}' added"
                    : $"{TextFormat.Plural(batch.ImportedCount, "script")} added";
                return;
            }

            var failedNames = batch.Results.Where(result => !result.Success).Select(result => $"- {System.IO.Path.GetFileName(result.SourcePath)}");
            string failedList = string.Join(Environment.NewLine, failedNames);

            StatusTextBlock.Text = batch.ImportedCount == 0
                ? $"Failed to import {TextFormat.Plural(batch.FailedCount, "script")}"
                : $"{TextFormat.Plural(batch.ImportedCount, "script")} added; {TextFormat.Plural(batch.FailedCount, "script")} failed";

            string message = batch.ImportedCount == 0
                ? $"No scripts were imported.{Environment.NewLine}{Environment.NewLine}Failed:{Environment.NewLine}{failedList}"
                : $"{TextFormat.Plural(batch.ImportedCount, "script")} imported successfully.{Environment.NewLine}{Environment.NewLine}Failed:{Environment.NewLine}{failedList}";
            MessageBox.Show(message, "Script import", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void RemoveScriptButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is ScriptListEntry entry)
            {
                entry.IsDeleted = !entry.IsDeleted;
                ScriptsItemsControl.Items.Refresh();
                UpdateScriptControlsState();
                StatusTextBlock.Text = entry.IsDeleted ? $"{entry.FileName} removed" : $"{entry.FileName} restored";
            }
        }

        private void ClearAllScriptsButton_Click(object sender, RoutedEventArgs e)
        {
            bool anyActive = _scriptList.Any(s => !s.IsDeleted);
            bool anyEnabled = _scriptList.Any(s => !s.IsDeleted && s.IsEnabled);
            bool scriptsOn = EnableScriptsCheckBox.IsChecked == true;

            if (!anyActive) return;

            foreach (var entry in _scriptList)
                entry.IsDeleted = true;

            ScriptsItemsControl.Items.Refresh();
            UpdateScriptControlsState();
            StatusTextBlock.Text = $"{TextFormat.Plural(_scriptList.Count, "script")} marked for deletion";
        }

        private void ScriptEnabledCheckBox_Changed(object sender, RoutedEventArgs e) => UpdateScriptControlsState();

        private void EnableScriptsCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            UpdateScriptControlsState();
            StatusTextBlock.Text = "Scripts enabled";
        }

        private void EnableScriptsCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            UpdateScriptControlsState();
            StatusTextBlock.Text = "Scripts disabled";
        }

        private void UpdateScriptsVisibility() => NoScriptsTextBlock.Visibility = _scriptList.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        private void UpdateScriptControlsState()
        {
            bool anyActive = _scriptList.Any(s => !s.IsDeleted);
            bool anyEnabled = _scriptList.Any(s => !s.IsDeleted && s.IsEnabled);
            bool scriptsOn = EnableScriptsCheckBox.IsChecked == true;

            ScriptsItemsControl.Opacity = scriptsOn ? 1.0 : UiOpacity.Inactive;

            EnableScriptsCheckBox.IsEnabled = anyEnabled;
            EnableScriptsCheckBox.Opacity = !anyEnabled ? UiOpacity.Blocked : (scriptsOn ? 1.0 : UiOpacity.Inactive);

            ClearAllScriptsButton.IsEnabled = anyActive;
            ClearAllScriptsButton.Opacity = anyActive ? 1.0 : UiOpacity.Blocked;
        }

        internal static (bool EnableChecked, bool EnableInteractive, double EnableOpacity, bool ClearEnabled) ResolveHotkeyPresentation(
            bool hasKey,
            bool enableChecked)
        {
            return (EnableChecked: hasKey && enableChecked, EnableInteractive: hasKey, EnableOpacity: hasKey ? 1.0 : UiOpacity.Inactive, ClearEnabled: hasKey);
        }

        private void UpdateHotkeyControlsState()
        {
            bool hasKey = HotkeyEditor?.HasHotkey == true;
            var (enableChecked, enableInteractive, enableOpacity, clearEnabled) = ResolveHotkeyPresentation(hasKey, EnableHotkeyCheckBox.IsChecked == true);

            EnableHotkeyCheckBox.IsChecked = enableChecked;
            EnableHotkeyCheckBox.IsHitTestVisible = enableInteractive;
            EnableHotkeyCheckBox.Opacity = enableOpacity;
            ClearHotkeyButton.IsEnabled = clearEnabled;

            CheckForHotkeyConflicts();
        }

        private void OnSettingsChanged(object sender, AppSettings settings)
        {
            if (Dispatcher.CheckAccess())
                RefreshHotkeyPolicy();
            else
                Dispatcher.BeginInvoke(new Action(RefreshHotkeyPolicy));
        }

        private void RefreshHotkeyPolicy()
        {
            if (_closed) return;

            HotkeyEditor.DataContext = _settingsService.Settings;
            CheckForHotkeyConflicts();
        }

        private void CheckForHotkeyConflicts()
        {
            if (HotkeyEditor?.HotkeyConfig == null || HotkeyEditor.HotkeyConfig.Key == Key.None)
            {
                ConflictWarning.Visibility = Visibility.Collapsed;
                HotkeyEditor.ConflictingProfile = null;
                return;
            }

            var quickSwitchHotkey = _settingsService.GetQuickSwitchHotkey();
            if (HasQuickSwitchHotkeyConflict(HotkeyEditor.HotkeyConfig, quickSwitchHotkey))
            {
                ConflictWarning.Text = "⚠ Already assigned to Quick Switch";
                ConflictWarning.Visibility = Visibility.Visible;
                HotkeyEditor.ConflictingProfile = "Quick Switch";
                return;
            }

            var conflictingProfile = FindConflictingProfile(HotkeyEditor.HotkeyConfig);
            if (conflictingProfile != null)
            {
                var enabledState = conflictingProfile.HotkeyConfig.IsEnabled ? "" : " (disabled)";
                ConflictWarning.Text = $"⚠ Already assigned to '{conflictingProfile.Name}'{enabledState}";
                ConflictWarning.Visibility = Visibility.Visible;
                HotkeyEditor.ConflictingProfile = conflictingProfile.Name;
            }
            else if (SettingsWindow.IsHotkeyUnavailable(HotkeyEditor.HotkeyConfig, _settingsService.AreLockKeysAsHotkeysAllowed()))
            {
                ConflictWarning.Text = "⚠ Unavailable while \"Allow lock keys as hotkeys\" is off";
                ConflictWarning.Visibility = Visibility.Visible;
                HotkeyEditor.ConflictingProfile = null;
            }
            else
            {
                ConflictWarning.Visibility = Visibility.Collapsed;
                HotkeyEditor.ConflictingProfile = null;
            }
        }

        internal static bool CanSaveHotkey(HotkeyConfig candidate, HotkeyConfig original, bool allowLockKeys) => !SettingsWindow.IsHotkeyUnavailable(candidate, allowLockKeys) || HotkeyConflictPolicy.UsesSameChord(candidate, original);

        internal static bool HasQuickSwitchHotkeyConflict(HotkeyConfig profileHotkey, HotkeyConfig quickSwitchHotkey) => HotkeyConflictPolicy.UsesSameChord(profileHotkey, quickSwitchHotkey);

        private Profile FindConflictingProfile(HotkeyConfig hotkey) => _profileEditorService.FindHotkeyConflict(_profile, hotkey);

        private void ProfileHotkeyEditor_HotkeyChanged(object sender, HotkeyConfig candidate)
        {
            var accepted = HotkeyEditor.HotkeyConfig?.Clone() ?? new HotkeyConfig();
            if (SettingsWindow.IsHotkeyUnavailable(candidate, _settingsService.AreLockKeysAsHotkeysAllowed()))
            {
                HotkeyEditor.RejectPendingHotkey(accepted);
                RefreshHotkeyPolicy();
                return;
            }

            var quickSwitchHotkey = _settingsService.GetQuickSwitchHotkey();
            if (HasQuickSwitchHotkeyConflict(candidate, quickSwitchHotkey))
            {
                ConflictWarning.Text = "⚠ Already assigned to Quick Switch";
                ConflictWarning.Visibility = Visibility.Visible;
                HotkeyEditor.RejectPendingHotkey(accepted, "Quick Switch");
                return;
            }

            var conflictingProfile = FindConflictingProfile(candidate);
            if (conflictingProfile != null)
            {
                var enabledState = conflictingProfile.HotkeyConfig.IsEnabled ? "" : " (disabled)";
                ConflictWarning.Text = $"⚠ Already assigned to '{conflictingProfile.Name}'{enabledState}";
                ConflictWarning.Visibility = Visibility.Visible;
                HotkeyEditor.RejectPendingHotkey(accepted, conflictingProfile.Name);
                return;
            }

            ConflictWarning.Visibility = Visibility.Collapsed;
            HotkeyEditor.ConflictingProfile = null;
            HotkeyEditor.AcceptPendingHotkey(candidate);
            EnableHotkeyCheckBox.IsChecked = true;
            UpdateHotkeyControlsState();
        }

        private void EnableHotkeyCheckBox_Checked(object sender, RoutedEventArgs e) => StatusTextBlock.Text = "Global hotkey enabled";

        private void EnableHotkeyCheckBox_Unchecked(object sender, RoutedEventArgs e) => StatusTextBlock.Text = "Global hotkey disabled";

        private void ClearHotkeyButton_Click(object sender, RoutedEventArgs e)
        {
            bool capturePending = HotkeyEditor.TakeExternalCommit();
            var empty = new HotkeyConfig();
            HotkeyEditor.HotkeyConfig = empty;
            if (capturePending)
                HotkeyEditor.AcceptPendingHotkey(empty);

            EnableHotkeyCheckBox.IsChecked = false;
            UpdateHotkeyControlsState();
        }

        protected override void OnClosed(EventArgs e)
        {
            _closed = true;
            _settingsService.SettingsChanged -= OnSettingsChanged;
            _audioLoadCts?.Cancel();
            HotkeyEditor.CancelCapture();
            base.OnClosed(e);
        }
    }

    #endregion
}
