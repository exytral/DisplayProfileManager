using System.Collections.Generic;
using System.Linq;

using DisplayProfileManager.Vrr.Models;

namespace DisplayProfileManager.Vrr
{
    public sealed record VrrCapability(
        bool IsAvailable,
        string Technology,
        bool SupportsFullscreenOnly,
        VrrMode? CurrentMode,
        bool HasNvidia = false,
        VrrMode? NvidiaCurrentMode = null,
        IReadOnlyCollection<VrrMode> SupportedGlobalModes = null)
    {
        public static VrrCapability Unavailable { get; } = new(false, null, false, null, SupportedGlobalModes: []);

        public bool SupportsGlobalMode(VrrMode mode) => SupportedGlobalModes != null && SupportedGlobalModes.Contains(mode);
    }
}
