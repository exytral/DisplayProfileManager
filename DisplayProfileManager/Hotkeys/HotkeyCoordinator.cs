using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

using NLog;

using DisplayProfileManager.Common;
using DisplayProfileManager.Hotkeys.Interop;
using DisplayProfileManager.Hotkeys.Models;
using DisplayProfileManager.Profiles;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Models;

namespace DisplayProfileManager.Hotkeys
{
    internal enum QuickSwitchChangeResult
    {
        Saved,
        PolicyDenied,
        Unavailable,
        SaveFailed
    }

    internal sealed class HotkeyCoordinator : IDisposable
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();

        private readonly IGlobalHotkeyRegistrar _registrar;
        private readonly Dispatcher _ownerDispatcher;
        private int _disposeRequested;
        private readonly ProfileService _profiles;
        private readonly ProfileApplyService _apply;
        private readonly SettingsService _settings;
        private readonly Action _showQuickSwitch;
        private readonly Action<string> _quickSwitchWarning;
        private readonly Action<Profile, ProfileApplyResult> _applyCompleted;

        private readonly HotkeySuspensionGate _captureSuspension;
        private readonly QuickSwitchHotkeyRegistration _quickSwitchRegistration;

        private bool _lastAllowLockKeysAsHotkeys;
        private bool _started;
        private bool _quickSwitchChangePending;
        private bool _profileRebuildPending;
        private bool _disposed;
        private bool _quickSwitchDisposed;
        private bool _profileHotkeysUnregistered;
        private bool _registrarDisposed;

        public HotkeyCoordinator(
            IGlobalHotkeyRegistrar registrar,
            ProfileService profiles,
            ProfileApplyService apply,
            SettingsService settings,
            Action showQuickSwitch,
            Action<string> quickSwitchWarning,
            Action<Profile, ProfileApplyResult> applyCompleted = null,
            Dispatcher ownerDispatcher = null)
        {
            _registrar = registrar ?? throw new ArgumentNullException(nameof(registrar));
            _ownerDispatcher = ownerDispatcher
                ?? (registrar as GlobalHotkeyRegistrar)?.OwnerDispatcher ?? System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            if (registrar is GlobalHotkeyRegistrar actualRegistrar && !ReferenceEquals(_ownerDispatcher, actualRegistrar.OwnerDispatcher))
                throw new InvalidOperationException("Hotkey coordinator dispatcher must own registrar HWND");
            _captureSuspension = new HotkeySuspensionGate(_ownerDispatcher);
            _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            _apply = apply ?? throw new ArgumentNullException(nameof(apply));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _showQuickSwitch = showQuickSwitch ?? throw new ArgumentNullException(nameof(showQuickSwitch));
            _quickSwitchWarning = quickSwitchWarning;
            _applyCompleted = applyCompleted;
            _quickSwitchRegistration = new QuickSwitchHotkeyRegistration(_registrar, ShowAcceptedQuickSwitch);
        }

        public void Start()
        {
            if (!RunOnOwner(Start)) return;
            if (_started) return;
            _started = true;

            _profiles.ProfilesLoaded += OnProfilesLoaded;
            _profiles.ProfileAdded += OnProfileChanged;
            _profiles.ProfileUpdated += OnProfileChanged;
            _profiles.ProfileDeleted += OnProfileDeleted;
            _settings.SettingsChanged += OnSettingsChanged;
            _lastAllowLockKeysAsHotkeys = _settings.AreLockKeysAsHotkeysAllowed();
            RegisterAllProfileHotkeys();
        }

        public void RegisterAllProfileHotkeys()
        {
            if (!RunOnOwner(RegisterAllProfileHotkeys)) return;
            if (_disposed || _captureSuspension.IsSuspended) return;
            if (_quickSwitchChangePending)
            {
                _profileRebuildPending = true;
                return;
            }

            _quickSwitchRegistration.Disable();

            try
            {
                bool allowLockKeys = _settings.AreLockKeysAsHotkeysAllowed();
                _lastAllowLockKeysAsHotkeys = allowLockKeys;
                var profileHotkeys = FilterRegistrableProfileHotkeys(_profiles.GetAllHotkeys(), allowLockKeys);
                if (profileHotkeys.Count > 0)
                {
                    _registrar.RegisterAllProfileHotkeys(profileHotkeys, profileId => CreateProfileHotkeyCallback(profileId, profileHotkeys[profileId]));
                    _logger.Info($"Registered {profileHotkeys.Count} profile hotkeys");
                }
                else
                {
                    _registrar.UnregisterAllProfileHotkeys();
                    _logger.Info("No enabled profile hotkeys - unregistered all");
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error registering profile hotkeys");
            }

            ReconcileQuickSwitchRegistration();
        }

        public IDisposable SuspendForHotkeyCapture()
        {
            EnsureCaptureOwner();
            return _captureSuspension.Enter(
                () =>
                {
                    _registrar.UnregisterAllProfileHotkeys();
                    _quickSwitchRegistration.Disable();
                    _logger.Info("Suspended global hotkeys for hotkey capture");
                },
                () =>
                {
                    if (_disposed) return;

                    RegisterAllProfileHotkeys();
                    _logger.Info("Resumed global hotkeys after hotkey capture");
                });
        }

        private void EnsureCaptureOwner()
        {
            if (!_ownerDispatcher.CheckAccess() ||
                _ownerDispatcher.HasShutdownStarted ||
                _ownerDispatcher.HasShutdownFinished ||
                Volatile.Read(ref _disposeRequested) != 0 ||
                _disposed)
                throw new InvalidOperationException("Hotkey capture requires a live registrar owner dispatcher");
        }

        private bool RunOnOwner(Action action)
        {
            if (_ownerDispatcher.CheckAccess())
            {
                return Volatile.Read(ref _disposeRequested) == 0;
            }

            QueueOnOwner(action);
            return false;
        }

        private void QueueOnOwner(Action action)
        {
            if (_ownerDispatcher.HasShutdownStarted || _ownerDispatcher.HasShutdownFinished) return;

            try
            {
                _ownerDispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                {
                    if (!_ownerDispatcher.HasShutdownStarted &&
                        !_ownerDispatcher.HasShutdownFinished &&
                        (Volatile.Read(ref _disposeRequested) == 0 || action == Dispose))
                        action();
                }));
            }
            catch (InvalidOperationException)
            {
                _logger.Warn("Hotkey owner dispatcher unavailable");
            }
        }

        private Action CreateProfileHotkeyCallback(string profileId, HotkeyConfig hotkey)
        {
            var registeredChord = hotkey.Clone();
            return () => ApplyProfileViaHotkey(profileId, registeredChord);
        }

        private async void ApplyProfileViaHotkey(string profileId, HotkeyConfig registeredChord)
        {
            try
            {
                var profile = _profiles.GetProfile(profileId);
                if (_disposed || Volatile.Read(ref _disposeRequested) != 0 || _captureSuspension.IsSuspended ||
                    profile?.HotkeyConfig?.IsEnabled != true || !registeredChord.Equals(profile.HotkeyConfig) ||
                    (!_settings.AreLockKeysAsHotkeysAllowed() && KeyConverter.IsLockKey(registeredChord.Key)))
                    return;

                _logger.Info($"Applying profile '{profile.Name}' via hotkey");
                var result = await _apply.ApplyProfileAsync(profile, ApplySource.Hotkey);
                _applyCompleted?.Invoke(profile, result);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, $"Error applying profile {profileId} via hotkey");
            }
        }

        internal static Dictionary<string, HotkeyConfig> FilterRegistrableProfileHotkeys(Dictionary<string, HotkeyConfig> profileHotkeys, bool allowLockKeys)
        {
            var registrable = new Dictionary<string, HotkeyConfig>();
            if (profileHotkeys == null)
            {
                return registrable;
            }

            foreach (var kvp in profileHotkeys)
            {
                if (kvp.Value == null) continue;
                if (!allowLockKeys && KeyConverter.IsLockKey(kvp.Value.Key)) continue;

                registrable[kvp.Key] = kvp.Value;
            }

            return registrable;
        }

        public Task<QuickSwitchChangeResult> SetQuickSwitchHotkeyAsync(HotkeyConfig value)
        {
            var requested = value?.Clone() ?? new HotkeyConfig();
            return ChangeQuickSwitchAsync(s => s.QuickSwitchHotkey = requested, newChord: true);
        }

        public Task<QuickSwitchChangeResult> SetQuickSwitchEnabledAsync(bool value) => ChangeQuickSwitchAsync(s => s.QuickSwitchEnabled = value);

        public Task<QuickSwitchChangeResult> ClearQuickSwitchHotkeyAsync()
        {
            return ChangeQuickSwitchAsync(s =>
            {
                s.QuickSwitchEnabled = false;
                s.QuickSwitchHotkey = new HotkeyConfig();
            });
        }

        private async Task<QuickSwitchChangeResult> ChangeQuickSwitchAsync(Action<AppSettings> mutate, bool newChord = false)
        {
            if (_ownerDispatcher.HasShutdownStarted || _ownerDispatcher.HasShutdownFinished)
            {
                return QuickSwitchChangeResult.SaveFailed;
            }

            try
            {
                return await _ownerDispatcher.InvokeAsync(() => ChangeQuickSwitchOnOwnerAsync(mutate, newChord)).Task.Unwrap();
            }
            catch (OperationCanceledException)
            {
                return QuickSwitchChangeResult.SaveFailed;
            }
            catch (InvalidOperationException ex)
            {
                _logger.Error(ex, "Quick Switch shortcut transaction failed");
                return QuickSwitchChangeResult.SaveFailed;
            }
        }

        private async Task<QuickSwitchChangeResult> ChangeQuickSwitchOnOwnerAsync(Action<AppSettings> mutate, bool newChord)
        {
            var outcome = QuickSwitchChangeResult.SaveFailed;
            HotkeyConfig previousRegistration = null;
            bool begun = false;
            bool accepted = false;
            bool saved = await _settings.PersistMutationAsync(mutate, prepare: proposed =>
            {
                if (_disposed || Volatile.Read(ref _disposeRequested) != 0)
                {
                    return false;
                }

                _quickSwitchChangePending = begun = true;
                var previous = _settings.Settings;
                _quickSwitchRegistration.EnforceLockKeyPolicy(previous.AllowLockKeysAsHotkeys);
                if (!previous.QuickSwitchEnabled || _quickSwitchRegistration.RegisteredHotkey?.Equals(previous.QuickSwitchHotkey) == false)
                    _quickSwitchRegistration.Disable();
                previousRegistration = _quickSwitchRegistration.RegisteredHotkey?.Clone();
                accepted = PrepareQuickSwitchChange(proposed, newChord, out outcome);
                return accepted;
            }, finish: committed =>
            {
                if (!begun) return;

                try
                {
                    if (accepted && !committed)
                        RestoreRegistrationAfterSaveFailure(previousRegistration);
                }
                finally
                {
                    _quickSwitchChangePending = false;
                    if (_profileRebuildPending)
                    {
                        _profileRebuildPending = false;
                        RegisterAllProfileHotkeys();
                    }
                }
            });

            return !saved && accepted ? QuickSwitchChangeResult.SaveFailed : outcome;
        }

        private bool PrepareQuickSwitchChange(AppSettings proposed, bool newChord, out QuickSwitchChangeResult outcome)
        {
            var requested = proposed.QuickSwitchHotkey ?? new HotkeyConfig();
            bool allowLockKeys = proposed.AllowLockKeysAsHotkeys;
            if (newChord && !allowLockKeys && KeyConverter.IsLockKey(requested.Key))
            {
                outcome = QuickSwitchChangeResult.PolicyDenied;
                return false;
            }

            if ((newChord || proposed.QuickSwitchEnabled) && HotkeyConflictPolicy.FindProfileConflict(_profiles.GetProfilesWithHotkeys(), requested) != null)
            {
                outcome = QuickSwitchChangeResult.Unavailable;
                return false;
            }

            bool probe = _captureSuspension.IsSuspended;
            try
            {
                var result = _quickSwitchRegistration.Reconcile(proposed.QuickSwitchEnabled, requested, allowLockKeys);
                if (result != QuickSwitchRegistrationResult.Failed)
                {
                    outcome = QuickSwitchChangeResult.Saved;
                    return true;
                }

                outcome = QuickSwitchChangeResult.Unavailable;
                var previous = _settings.Settings;
                var previousChord = previous.QuickSwitchHotkey;
                if (previous.QuickSwitchEnabled && previousChord?.IsValid() == true)
                {
                    if (!allowLockKeys && KeyConverter.IsLockKey(previousChord.Key))
                    {
                        return false;
                    }

                    if (previousChord.Equals(_quickSwitchRegistration.RegisteredHotkey))
                    {
                        return false;
                    }

                    if (_quickSwitchRegistration.Reconcile(true, previousChord, allowLockKeys) != QuickSwitchRegistrationResult.Failed)
                    {
                        if (previousChord.Equals(requested))
                        {
                            outcome = QuickSwitchChangeResult.Saved;
                            return true;
                        }

                        return false;
                    }
                }

                _quickSwitchRegistration.Disable();
                proposed.QuickSwitchEnabled = false;
                return true;
            }
            finally
            {
                if (probe)
                    _quickSwitchRegistration.Disable();
            }
        }

        private void RestoreRegistrationAfterSaveFailure(HotkeyConfig previousRegistration)
        {
            if (_disposed || Volatile.Read(ref _disposeRequested) != 0 || _captureSuspension.IsSuspended) return;
            if (previousRegistration?.Equals(_quickSwitchRegistration.RegisteredHotkey) == true) return;

            _quickSwitchRegistration.Disable();
            if (previousRegistration != null &&
                _quickSwitchRegistration.Reconcile(true, previousRegistration, _settings.AreLockKeysAsHotkeysAllowed()) == QuickSwitchRegistrationResult.Failed)
                ReportQuickSwitchUnavailable(previousRegistration);
        }

        private void ShowAcceptedQuickSwitch()
        {
            var settings = _settings.Settings;
            if (!_disposed && Volatile.Read(ref _disposeRequested) == 0 && !_captureSuspension.IsSuspended &&
                settings.QuickSwitchEnabled && _quickSwitchRegistration.RegisteredHotkey?.Equals(settings.QuickSwitchHotkey) == true &&
                (settings.AllowLockKeysAsHotkeys || !KeyConverter.IsLockKey(settings.QuickSwitchHotkey.Key)))
                _showQuickSwitch();
        }

        private void ReconcileQuickSwitchRegistration()
        {
            if (!RunOnOwner(ReconcileQuickSwitchRegistration)) return;
            if (_disposed || _captureSuspension.IsSuspended || _quickSwitchChangePending) return;

            var settings = _settings.Settings;
            var requested = settings.QuickSwitchHotkey ?? new HotkeyConfig();
            if (_quickSwitchRegistration.RegisteredHotkey?.Equals(requested) == false)
                _quickSwitchRegistration.Disable();

            var result = _quickSwitchRegistration.Reconcile(settings.QuickSwitchEnabled, requested, settings.AllowLockKeysAsHotkeys);
            if (result == QuickSwitchRegistrationResult.Registered)
                _logger.Info($"Registered Quick Switch hotkey: {requested}");
            else if (result == QuickSwitchRegistrationResult.Disabled)
                _logger.Info("Quick Switch hotkey is disabled");
            else if (result == QuickSwitchRegistrationResult.Failed)
                ReportQuickSwitchUnavailable(requested);
        }

        private void ReportQuickSwitchUnavailable(HotkeyConfig requested)
        {
            _logger.Warn($"Quick Switch hotkey registration failed: {requested}");
            _quickSwitchWarning?.Invoke($"Quick Switch hotkey '{requested}' is unavailable. The saved shortcut remains unchanged.");
        }

        private void OnSettingsChanged(object sender, AppSettings e) => ReconcileSettingsChange();

        private void ReconcileSettingsChange()
        {
            if (!RunOnOwner(ReconcileSettingsChange)) return;

            bool allowLockKeys = _settings.AreLockKeysAsHotkeysAllowed();
            if (allowLockKeys != _lastAllowLockKeysAsHotkeys)
            {
                _lastAllowLockKeysAsHotkeys = allowLockKeys;
                _quickSwitchRegistration.EnforceLockKeyPolicy(allowLockKeys);

                if (!_captureSuspension.IsSuspended)
                {
                    foreach (var pair in _profiles.GetAllHotkeys())
                    {
                        if (!KeyConverter.IsLockKey(pair.Value.Key)) continue;

                        if (allowLockKeys)
                            _registrar.RegisterProfileHotkey(pair.Key, pair.Value, CreateProfileHotkeyCallback(pair.Key, pair.Value));
                        else
                            _registrar.UnregisterProfileHotkey(pair.Key);
                    }
                }
            }

            ReconcileQuickSwitchRegistration();
        }

        private void OnProfilesLoaded(object sender, EventArgs e) => RegisterAllProfileHotkeys();
        private void OnProfileChanged(object sender, Profile profile) => RegisterAllProfileHotkeys();

        private void OnProfileDeleted(object sender, string profileId)
        {
            if (!RunOnOwner(() => OnProfileDeleted(sender, profileId))) return;
            try
            {
                _registrar.UnregisterProfileHotkey(profileId);
                _logger.Info($"Unregistered hotkey for deleted profile: {profileId}");
            }
            catch (Exception ex)
            {
                _logger.Error(ex, $"Error unregistering hotkey for deleted profile {profileId}");
            }

            ReconcileQuickSwitchRegistration();
        }

        public void Dispose()
        {
            if (_disposed) return;
            if (!_ownerDispatcher.CheckAccess())
            {
                if (_ownerDispatcher.HasShutdownStarted || _ownerDispatcher.HasShutdownFinished)
                    throw new InvalidOperationException("Hotkey owner dispatcher shut down before disposal");

                // A queued callback is not proof that the native owner has released its resources
                try
                {
                    var operation = _ownerDispatcher.BeginInvoke(DispatcherPriority.Send, new Action(Dispose));
                    if (!operation.Task.Wait(TimeSpan.FromSeconds(5)))
                    {
                        operation.Abort();
                        throw new TimeoutException("Hotkey owner teardown did not finish within the completion bound");
                    }
                    operation.Task.GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("Hotkey owner teardown did not complete", ex);
                }
                if (!_disposed) throw new InvalidOperationException("Hotkey owner teardown remains incomplete");
                return;
            }

            if (_ownerDispatcher.HasShutdownStarted || _ownerDispatcher.HasShutdownFinished)
                throw new InvalidOperationException("Hotkey owner dispatcher shut down before disposal");

            Interlocked.Exchange(ref _disposeRequested, 1);
            _captureSuspension.Shutdown();

            if (_started)
            {
                _profiles.ProfilesLoaded -= OnProfilesLoaded;
                _profiles.ProfileAdded -= OnProfileChanged;
                _profiles.ProfileUpdated -= OnProfileChanged;
                _profiles.ProfileDeleted -= OnProfileDeleted;
                _settings.SettingsChanged -= OnSettingsChanged;
                _started = false;
            }

            var failures = new List<Exception>();
            if (!_quickSwitchDisposed)
            {
                try { _quickSwitchRegistration.Dispose(); _quickSwitchDisposed = true; }
                catch (Exception ex) { failures.Add(ex); }
            }
            if (!_profileHotkeysUnregistered)
            {
                try { _registrar.UnregisterAllProfileHotkeys(); _profileHotkeysUnregistered = true; }
                catch (Exception ex) { failures.Add(ex); }
            }
            if (!_registrarDisposed && _quickSwitchDisposed && _profileHotkeysUnregistered)
            {
                try { _registrar.Dispose(); _registrarDisposed = true; }
                catch (Exception ex) { failures.Add(ex); }
            }

            _disposed = _quickSwitchDisposed && _profileHotkeysUnregistered && _registrarDisposed;
            if (failures.Count > 0) throw new AggregateException("Hotkey owner teardown incomplete", failures);
        }
    }

    internal sealed class HotkeySuspensionGate
    {
        private int _count;
        private bool _shutdown;
        private readonly Dispatcher _ownerDispatcher;

        internal HotkeySuspensionGate(Dispatcher ownerDispatcher) => _ownerDispatcher = ownerDispatcher ?? throw new ArgumentNullException(nameof(ownerDispatcher));

        internal bool IsSuspended => _count > 0;

        internal IDisposable Enter(Action suspend, Action resume)
        {
            RequireOwner();
            if (_shutdown)
            {
                return SuspensionToken.Empty;
            }

            _count++;
            if (_count == 1)
            {
                try
                {
                    suspend?.Invoke();
                }
                catch
                {
                    _count--;
                    throw;
                }
            }

            return new SuspensionToken(this, resume);
        }

        internal void Shutdown()
        {
            RequireOwner();
            _shutdown = true;
            _count = 0;
        }

        private void Exit(Action resume)
        {
            RequireOwner();
            if (_shutdown || _count == 0) return;

            _count--;
            if (_count == 0)
                resume?.Invoke();
        }

        private void RequireOwner()
        {
            if (!_ownerDispatcher.CheckAccess()) throw new InvalidOperationException("Hotkey suspension requires the registrar owner thread");
        }

        private sealed class SuspensionToken : IDisposable
        {
            internal static readonly IDisposable Empty = new SuspensionToken(null, null);

            private HotkeySuspensionGate _owner;
            private Action _resume;

            internal SuspensionToken(HotkeySuspensionGate owner, Action resume)
            {
                _owner = owner;
                _resume = resume;
            }

            public void Dispose()
            {
                var owner = _owner;
                if (owner == null) return;

                owner.RequireOwner();
                var resume = _resume;
                _owner = null;
                _resume = null;
                owner.Exit(resume);
            }
        }
    }
}
