using System.Collections.Generic;

namespace DisplayProfileManager.Audio.Models
{
    public class AudioApplyOutcome
    {
        public bool Success { get; set; } = true;
        public List<string> NotConnected { get; } = [];
    }
}
