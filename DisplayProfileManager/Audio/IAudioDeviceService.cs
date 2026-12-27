using DisplayProfileManager.Audio.Models;

namespace DisplayProfileManager.Audio
{
    public interface IAudioDeviceService
    {
        AudioDeviceList GetDevices(DeviceType type);
        AudioDeviceInfo GetDefaultDevice(DeviceType type);
        AudioApplyOutcome ApplyAudioSettings(AudioSetting settings);
    }
}
