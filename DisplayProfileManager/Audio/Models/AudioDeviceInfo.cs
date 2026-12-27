namespace DisplayProfileManager.Audio.Models
{
    public enum DeviceType
    {
        Playback,
        Capture
    }

    public class AudioDeviceInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string SystemName { get; set; }
        public string HardwareId { get; set; }
        public string ContainerId { get; set; }
        public bool IsActive { get; set; }
        public bool IsAvailable { get; set; } = true;
        public DeviceType Type { get; set; }

        public string DisplayName => !string.IsNullOrEmpty(SystemName) ? SystemName : !string.IsNullOrEmpty(Name) ? Name : "Unknown Device";

        public override string ToString() => IsAvailable ? DisplayName : $"{DisplayName} (Unavailable)";
    }
}
