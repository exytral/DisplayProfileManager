using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace DisplayProfileManager.Vrr.Models
{
    public enum VrrMode
    {
        Off,
        On,
        OnFullscreenOnly
    }

    public enum VrrModelAllow
    {
        DontChange,
        Allow,
        Disallow
    }

    public class VrrSetting
    {
        internal const string NvidiaScopeNote = "NVIDIA G-SYNC is global and stays until another profile changes it.";

        [JsonProperty("enabled")]
        public bool Enabled { get; set; } = false;
        [JsonProperty("mode")]
        [JsonConverter(typeof(StringEnumConverter))]
        public VrrMode Mode { get; set; } = VrrMode.On;

        public override string ToString() => GetModeLabel(Mode);

        public static string GetModeLabel(VrrMode mode)
        {
            return mode switch
            {
                VrrMode.Off => "Off",
                VrrMode.On => "Fullscreen + Windowed",
                VrrMode.OnFullscreenOnly => "Fullscreen",
                _ => mode.ToString()
            };
        }

        public static string GetModelAllowLabel(VrrModelAllow allow)
        {
            return allow switch
            {
                VrrModelAllow.DontChange => "Skip",
                VrrModelAllow.Allow => "Allow",
                VrrModelAllow.Disallow => "Disallow",
                _ => allow.ToString()
            };
        }

        internal static string FormatNvidiaScopeNote(VrrCapability capability)
        {
            if (capability == null || !capability.HasNvidia)
            {
                return $"{NvidiaScopeNote} No NVIDIA G-SYNC capable display was found on this PC.";
            }

            VrrMode? current = capability.NvidiaCurrentMode;
            string currentText = current.HasValue ? $"Current: {GetModeLabel(current.Value)}." : "Current: unknown.";
            return $"{NvidiaScopeNote} {currentText}";
        }
    }
}
