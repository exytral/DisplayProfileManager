using System;

using DisplayProfileManager.Hotkeys.Interop;
using DisplayProfileManager.Hotkeys.Models;

namespace DisplayProfileManager.Hotkeys
{
    internal enum QuickSwitchRegistrationResult
    {
        Disabled,
        Unchanged,
        Registered,
        Failed
    }

    internal sealed class QuickSwitchHotkeyRegistration : IDisposable
    {
        private readonly IGlobalHotkeyRegistrar _registrar;
        private readonly Action _callback;
        private int _hotkeyId = -1;

        internal bool IsRegistered => _hotkeyId >= 0;
        internal HotkeyConfig RegisteredHotkey { get; private set; }

        internal QuickSwitchHotkeyRegistration(IGlobalHotkeyRegistrar registrar, Action callback)
        {
            _registrar = registrar ?? throw new ArgumentNullException(nameof(registrar));
            _callback = callback ?? throw new ArgumentNullException(nameof(callback));
        }

        internal QuickSwitchRegistrationResult Reconcile(bool enabled, HotkeyConfig requested, bool allowLockKeys = false)
        {
            EnforceLockKeyPolicy(allowLockKeys);
            if (!enabled)
            {
                Disable();
                return QuickSwitchRegistrationResult.Disabled;
            }

            if (requested?.IsValid() != true)
            {
                return QuickSwitchRegistrationResult.Failed;
            }

            if (!allowLockKeys && KeyConverter.IsLockKey(requested.Key))
            {
                Disable();
                return QuickSwitchRegistrationResult.Disabled;
            }

            if (IsRegistered && RegisteredHotkey?.Equals(requested) == true)
            {
                return QuickSwitchRegistrationResult.Unchanged;
            }

            int virtualKey = KeyConverter.ToVirtualKey(requested.Key);
            uint modifiers = KeyConverter.ConvertModifierKeys(requested.ModifierKeys);
            int replacementId = -1;
            if (virtualKey != 0)
            {
                replacementId = _registrar.RegisterHotkey((uint)virtualKey, modifiers, () =>
                {
                    if (replacementId >= 0 && _hotkeyId == replacementId)
                        _callback();
                });
            }
            if (replacementId < 0)
            {
                return QuickSwitchRegistrationResult.Failed;
            }

            int previousId = _hotkeyId;
            _hotkeyId = replacementId;
            RegisteredHotkey = requested.Clone();

            if (previousId >= 0)
                _registrar.UnregisterHotkey(previousId);

            return QuickSwitchRegistrationResult.Registered;
        }

        internal void EnforceLockKeyPolicy(bool allowLockKeys)
        {
            if (!allowLockKeys && RegisteredHotkey != null && KeyConverter.IsLockKey(RegisteredHotkey.Key))
                Disable();
        }

        internal void Disable()
        {
            if (_hotkeyId >= 0)
                _registrar.UnregisterHotkey(_hotkeyId);

            _hotkeyId = -1;
            RegisteredHotkey = null;
        }

        public void Dispose() => Disable();
    }
}
