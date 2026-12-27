using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

using NLog;

using DisplayProfileManager.Audio.Models;
using DisplayProfileManager.Common;
using static DisplayProfileManager.Audio.Interop.CoreAudioNative;

namespace DisplayProfileManager.Audio
{
    public sealed class AudioDeviceService : IAudioDeviceService
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();

        private readonly Func<DeviceType, AudioDeviceList> _getDevices;
        private readonly Func<DeviceType, string, bool> _isDefaultForEveryRole;
        private readonly Func<DeviceType, string, bool> _setDefaultDevice;

        public AudioDeviceService() : this(ReadActiveDevices, IsDefaultForEveryRole, SetDefaultDevice) { }

        internal AudioDeviceService(
            Func<DeviceType, AudioDeviceList> getDevices,
            Func<DeviceType, string, bool> isDefaultForEveryRole,
            Func<DeviceType, string, bool> setDefaultDevice)
        {
            _getDevices = getDevices;
            _isDefaultForEveryRole = isDefaultForEveryRole;
            _setDefaultDevice = setDefaultDevice;
        }

        private static IMMDeviceEnumerator CreateEnumerator() => (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();

        internal static bool TryGetStringProperty(IMMDevice device, PROPERTYKEY propertyKey, string label, out string value) => TryGetProperty(device, propertyKey, label, VtLpwstr, Marshal.PtrToStringUni, out value);

        private static bool TryGetProperty<T>(IMMDevice device, PROPERTYKEY propertyKey, string label, ushort type, Func<IntPtr, T> read, out T value)
        {
            value = default;
            IPropertyStore store = null;
            PROPVARIANT pv = default;
            bool ownsValue = false;

            try
            {
                int hr = device.OpenPropertyStore(StgmRead, out store);
                if (hr < 0 || store == null)
                {
                    _logger.Warn($"Skipping device {label} read -> OpenPropertyStore failed (0x{hr:X8})");
                    return false;
                }

                hr = store.GetValue(ref propertyKey, out pv);
                if (hr < 0)
                {
                    // A failed call does not transfer ownership of the output value
                    pv = default;
                    _logger.Warn($"Skipping device {label} read -> GetValue failed (0x{hr:X8})");
                    return false;
                }

                ownsValue = true;
                if (pv.vt == VtEmpty)
                {
                    return true;
                }

                if (pv.vt != type || pv.pwszVal == IntPtr.Zero)
                {
                    _logger.Warn($"Skipping device {label} read -> unexpected value type {pv.vt}");
                    return false;
                }

                value = read(pv.pwszVal);
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, $"Failed to read device {label} from property store");
                return false;
            }
            finally
            {
                if (ownsValue)
                    PropVariantClear(ref pv);

                if (store != null)
                    Marshal.ReleaseComObject(store);
            }
        }

        internal static AudioDeviceInfo DeviceToInfo(IMMDevice device, DeviceType type, out bool complete, Func<string, string> getBluetoothName = null)
        {
            Marshal.ThrowExceptionForHR(device.GetId(out var id));
            Marshal.ThrowExceptionForHR(device.GetState(out var state));

            TryGetStringProperty(device, PKEY_Device_FriendlyName, "friendly name", out string friendlyName);
            bool nameRead = !string.IsNullOrEmpty(friendlyName) && !friendlyName.Equals("Unknown", StringComparison.OrdinalIgnoreCase);
            if (!nameRead)
                friendlyName = (getBluetoothName ?? AudioDeviceNameResolver.TryGetBluetoothName)(id);
            if (friendlyName != null)
                AudioDeviceNameResolver.CacheDeviceName(id, friendlyName);

            bool hardwareRead = TryGetStringProperty(device, PKEY_AudioEndpoint_ParentInstancePath, "parent instance path", out string instancePath);
            bool containerRead = TryGetProperty(device, PKEY_Device_ContainerId, "container ID", VtClsid, Marshal.PtrToStructure<Guid>, out Guid containerId);
            complete = nameRead && hardwareRead && containerRead;

            return new AudioDeviceInfo
            {
                Id = id,
                Name = friendlyName,
                SystemName = nameRead ? friendlyName : null,
                HardwareId = hardwareRead ? AudioDeviceMatcher.ToHardwareId(instancePath) : null,
                ContainerId = containerRead ? AudioDeviceMatcher.ToContainerId(containerId) : null,
                IsActive = state == DeviceStateActive,
                Type = type
            };
        }

        public AudioDeviceList GetDevices(DeviceType type) => _getDevices(type);

        private static AudioDeviceList ReadActiveDevices(DeviceType type)
        {
            var devices = new List<AudioDeviceInfo>();
            bool complete = true;
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection collection = null;

            try
            {
                enumerator = CreateEnumerator();
                Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(GetDataFlow(type), DeviceStateActive, out collection));
                Marshal.ThrowExceptionForHR(collection.GetCount(out var count));

                for (uint i = 0; i < count; i++)
                {
                    IMMDevice device = null;

                    try
                    {
                        Marshal.ThrowExceptionForHR(collection.Item(i, out device));
                        devices.Add(DeviceToInfo(device, type, out bool deviceComplete));
                        complete &= deviceComplete;
                    }
                    catch (Exception ex)
                    {
                        complete = false;
                        _logger.Error(ex, $"Error processing {GetLabel(type)} device");
                    }
                    finally
                    {
                        if (device != null)
                            Marshal.ReleaseComObject(device);
                    }
                }
            }
            catch (Exception ex)
            {
                complete = false;
                _logger.Error(ex, $"Listing {GetLabel(type)} devices failed");
            }
            finally
            {
                if (collection != null)
                    Marshal.ReleaseComObject(collection);

                if (enumerator != null)
                    Marshal.ReleaseComObject(enumerator);
            }

            return new AudioDeviceList(devices, complete);
        }

        private static EDataFlow GetDataFlow(DeviceType type) => type == DeviceType.Playback ? EDataFlow.Render : EDataFlow.Capture;

        private static string GetLabel(DeviceType type) => type == DeviceType.Playback ? "playback" : "capture";

        private static bool IsDefaultForEveryRole(DeviceType type, string deviceId)
        {
            IMMDeviceEnumerator enumerator = null;

            try
            {
                enumerator = CreateEnumerator();
                return IsDefaultForEveryRole(enumerator, type, deviceId);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, $"Default {GetLabel(type)} device could not be read; setting it again");
                return false;
            }
            finally
            {
                if (enumerator != null)
                    Marshal.ReleaseComObject(enumerator);
            }
        }

        internal static bool IsDefaultForEveryRole(IMMDeviceEnumerator enumerator, DeviceType type, string deviceId)
        {
            foreach (var role in Enum.GetValues<ERole>())
            {
                IMMDevice device = null;

                try
                {
                    if (enumerator.GetDefaultAudioEndpoint(GetDataFlow(type), role, out device) < 0 ||
                        device == null ||
                        device.GetId(out string id) < 0 ||
                        !string.Equals(id, deviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                finally
                {
                    if (device != null)
                        Marshal.ReleaseComObject(device);
                }
            }

            return true;
        }

        public AudioDeviceInfo GetDefaultDevice(DeviceType type)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;

            try
            {
                enumerator = CreateEnumerator();

                if (enumerator.GetDefaultAudioEndpoint(GetDataFlow(type), ERole.Console, out device) < 0 || device == null)
                {
                    return null;
                }

                return DeviceToInfo(device, type, out _);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, $"Reading the default {GetLabel(type)} device failed");
                return null;
            }
            finally
            {
                if (device != null)
                    Marshal.ReleaseComObject(device);

                if (enumerator != null)
                    Marshal.ReleaseComObject(enumerator);
            }
        }

        private static bool SetDefaultEndpoint(string deviceId)
        {
            IPolicyConfig policyConfig = null;

            try
            {
                policyConfig = (IPolicyConfig)new PolicyConfigClientComObject();

                var hr1 = policyConfig.SetDefaultEndpoint(deviceId, ERole.Console);
                var hr2 = policyConfig.SetDefaultEndpoint(deviceId, ERole.Multimedia);
                var hr3 = policyConfig.SetDefaultEndpoint(deviceId, ERole.Communications);

                if (hr1 != 0 || hr2 != 0 || hr3 != 0)
                {
                    _logger.Warn($"SetDefaultEndpoint partial failure — HRESULT console={hr1:X} multimedia={hr2:X} comms={hr3:X}");

                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, $"SetDefaultEndpoint failed for {deviceId}");
                return false;
            }
            finally
            {
                if (policyConfig != null)
                    Marshal.ReleaseComObject(policyConfig);
            }
        }

        private static bool SetDefaultDevice(DeviceType type, string deviceId)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;

            try
            {
                enumerator = CreateEnumerator();

                if (enumerator.GetDevice(deviceId, out device) < 0 || device == null)
                {
                    _logger.Warn($"Default {GetLabel(type)} device not found: {deviceId}");
                    return false;
                }

                if (!SetDefaultEndpoint(deviceId))
                {
                    return false;
                }

                _logger.Info($"Set default {GetLabel(type)} device: {AudioDeviceNameResolver.GetCachedName(deviceId) ?? deviceId}");
                return true;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, $"Setting the default {GetLabel(type)} device failed: {deviceId}");
                return false;
            }
            finally
            {
                if (device != null)
                    Marshal.ReleaseComObject(device);

                if (enumerator != null)
                    Marshal.ReleaseComObject(enumerator);
            }
        }

        public AudioApplyOutcome ApplyAudioSettings(AudioSetting audioSettings)
        {
            var outcome = new AudioApplyOutcome();
            if (audioSettings == null)
            {
                _logger.Debug("No audio settings to apply");
                return outcome;
            }

            try
            {
                if (audioSettings.ApplyPlaybackDevice && audioSettings.GetSavedDevice(DeviceType.Playback) is { } playback)
                    ApplyDevice(playback, outcome);

                if (audioSettings.ApplyCaptureDevice && audioSettings.GetSavedDevice(DeviceType.Capture) is { } capture)
                    ApplyDevice(capture, outcome);

                if (!outcome.Success)
                    _logger.Warn("Some audio settings failed to apply");

                return outcome;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error applying audio settings");
                outcome.Success = false;
                return outcome;
            }
        }

        private void ApplyDevice(AudioDeviceInfo saved, AudioApplyOutcome outcome)
        {
            string label = GetLabel(saved.Type);
            var active = _getDevices(saved.Type);
            var (device, kind) = AudioDeviceMatcher.Resolve(saved, active);

            if (device == null && !active.Complete)
            {
                _logger.Warn($"Failed to set {label} device -> connected devices could not be read: {saved.SystemName}");
                outcome.Success = false;
                return;
            }

            if (device == null)
            {
                _logger.Info($"Skipping {label} device -> not connected: {saved.SystemName} ({saved.Id})");
                outcome.NotConnected.Add(string.IsNullOrEmpty(saved.SystemName) ? $"{label} device" : saved.SystemName);
                return;
            }

            if (kind != AudioMatchKind.Id)
                _logger.Info($"Matched {label} device '{device.SystemName}' by {kind.ToString().ToLowerInvariant()} -> saved ID {saved.Id} is now {device.Id}");

            if (_isDefaultForEveryRole(saved.Type, device.Id))
            {
                _logger.Debug($"Skipping {label} device -> already default: {device.SystemName}");
                return;
            }

            if (!_setDefaultDevice(saved.Type, device.Id))
            {
                _logger.Warn($"Failed to set {label} device: {saved.SystemName}");
                outcome.Success = false;
            }
        }
    }
}
