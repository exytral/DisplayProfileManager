using System.Collections.Generic;

namespace DisplayProfileManager.Audio.Models
{
    public sealed record AudioDeviceList(List<AudioDeviceInfo> Devices, bool Complete = true);
}
