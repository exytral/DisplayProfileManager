using System.Collections.Generic;

using Newtonsoft.Json;

namespace DisplayProfileManager.Audio.Models
{
    public class AudioSetting
    {
        [JsonProperty("enabled")]
        public bool Enabled { get; set; } = false;
        [JsonProperty("defaultPlaybackDeviceId")]
        public string DefaultPlaybackDeviceId { get; set; } = string.Empty;
        [JsonProperty("defaultCaptureDeviceId")]
        public string DefaultCaptureDeviceId { get; set; } = string.Empty;
        [JsonProperty("playbackDeviceName")]
        public string PlaybackDeviceName { get; set; } = string.Empty;
        [JsonProperty("captureDeviceName")]
        public string CaptureDeviceName { get; set; } = string.Empty;
        [JsonProperty("playbackHardwareId")]
        public string PlaybackHardwareId { get; set; } = string.Empty;
        [JsonProperty("captureHardwareId")]
        public string CaptureHardwareId { get; set; } = string.Empty;
        [JsonProperty("playbackContainerId")]
        public string PlaybackContainerId { get; set; } = string.Empty;
        [JsonProperty("captureContainerId")]
        public string CaptureContainerId { get; set; } = string.Empty;
        [JsonProperty("applyPlaybackDevice")]
        public bool ApplyPlaybackDevice { get; set; } = false;
        [JsonProperty("applyCaptureDevice")]
        public bool ApplyCaptureDevice { get; set; } = false;

        public AudioSetting() { }

        public AudioSetting(string playbackId, string playbackName, string captureId, string captureName)
        {
            DefaultPlaybackDeviceId = playbackId;
            PlaybackDeviceName = playbackName;
            DefaultCaptureDeviceId = captureId;
            CaptureDeviceName = captureName;
        }

        public bool HasPlaybackDevice() => !string.IsNullOrEmpty(DefaultPlaybackDeviceId);

        public bool HasCaptureDevice() => !string.IsNullOrEmpty(DefaultCaptureDeviceId);

        public AudioDeviceInfo GetSavedDevice(DeviceType type)
        {
            var (id, name, hardwareId, containerId) = type == DeviceType.Playback
                ? (DefaultPlaybackDeviceId, PlaybackDeviceName, PlaybackHardwareId, PlaybackContainerId)
                : (DefaultCaptureDeviceId, CaptureDeviceName, CaptureHardwareId, CaptureContainerId);
            return string.IsNullOrEmpty(id)
                ? null
                : new AudioDeviceInfo
                {
                    Id = id,
                    Name = name,
                    SystemName = name,
                    HardwareId = hardwareId,
                    ContainerId = containerId,
                    IsAvailable = false,
                    Type = type
                };
        }

        public void SaveDevice(AudioDeviceInfo device)
        {
            if (device.Type == DeviceType.Playback)
            {
                DefaultPlaybackDeviceId = device.Id;
                PlaybackDeviceName = device.SystemName;
                PlaybackHardwareId = device.HardwareId ?? string.Empty;
                PlaybackContainerId = device.ContainerId ?? string.Empty;
            }
            else
            {
                DefaultCaptureDeviceId = device.Id;
                CaptureDeviceName = device.SystemName;
                CaptureHardwareId = device.HardwareId ?? string.Empty;
                CaptureContainerId = device.ContainerId ?? string.Empty;
            }
        }

        public bool FillMissingDetails(AudioDeviceInfo device)
        {
            bool detailsRead = !string.IsNullOrEmpty(device.HardwareId) && device.ContainerId != null;
            if (!detailsRead || GetSavedDevice(device.Type) is not { } saved || !string.IsNullOrEmpty(saved.HardwareId))
            {
                return false;
            }

            if (device.Type == DeviceType.Playback)
            {
                PlaybackHardwareId = device.HardwareId;
                PlaybackContainerId = device.ContainerId;
            }
            else
            {
                CaptureHardwareId = device.HardwareId;
                CaptureContainerId = device.ContainerId;
            }

            return true;
        }

        public override string ToString()
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(PlaybackDeviceName))
                parts.Add($"Output: {PlaybackDeviceName}");
            if (!string.IsNullOrEmpty(CaptureDeviceName))
                parts.Add($"Input: {CaptureDeviceName}");

            return parts.Count > 0 ? string.Join(", ", parts) : "No audio devices configured";
        }
    }
}
