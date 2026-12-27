using System.Collections.Generic;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Vrr.Models;

namespace DisplayProfileManager.Vrr
{
    public interface IVrrService
    {
        VrrCapability GetCapability();
        bool ApplyVrrSettings(VrrSetting settings);
        IReadOnlyDictionary<string, VrrModelAllow> CaptureModelAllows() => new Dictionary<string, VrrModelAllow>();
        bool ApplyModelAllows(IReadOnlyList<DisplaySetting> displaySettings) => true;

        IReadOnlyDictionary<DisplaySetting, bool?> CaptureFreeSyncStates(IReadOnlyList<DisplaySetting> displaySettings) => new Dictionary<DisplaySetting, bool?>();

        bool ApplyFreeSync(IReadOnlyList<DisplaySetting> displaySettings) => true;
    }
}
