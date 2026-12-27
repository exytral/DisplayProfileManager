using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using NLog;

using DisplayProfileManager.Common;
using DisplayProfileManager.Displays;
using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Vrr.Models;

namespace DisplayProfileManager.Vrr.Amd
{
    internal sealed class AmdVrrBackend : VrrRecoveryBackend, IVrrBackend
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();
        private static readonly object _gate = new();

        private readonly IAmdVrrModule _module;
        private readonly Func<IReadOnlyList<AmdDisplayIdentity>> _liveIdentities;

        internal AmdVrrBackend() : this(new AmdVrrModule(), ReadLiveIdentities, () => DisplaySnapshot.QueryForVendor("ven_1002"), null, null) { }

        internal AmdVrrBackend(
            IAmdVrrModule module,
            Func<IReadOnlyList<AmdDisplayIdentity>> liveIdentities,
            Func<IDisplaySnapshot> snapshot,
            Func<IDisplaySnapshot, IMonitorReturnWatch> watch,
            IVrrClock clock) : base(snapshot, watch, clock)
        {
            _module = module;
            _liveIdentities = liveIdentities;
        }

        public IReadOnlyCollection<VrrMode> SupportedGlobalModes => [];

        public VrrCapability GetCapability() => VrrCapability.Unavailable;

        public bool Apply(VrrMode mode) => true;

        private static IReadOnlyList<AmdDisplayIdentity> ReadLiveIdentities()
        {
            var active = DisplayConfigService.GetDisplayConfigs(out int status).Where(d => d.IsEnabled).ToArray();
            if (status != 0)
            {
                return null;
            }

            var identities = active.Select(AmdDisplayIdentityReader.Read).ToArray();
            // An unreadable identity cannot prove uniqueness
            return identities.Any(i => !i.HasValue) ? null : identities.Select(i => i.Value).ToArray();
        }

        private static bool MatchesSetting(DisplaySetting setting, AmdDisplayIdentity identity)
        {
            return setting != null && setting.IsEnabled &&
                   string.Equals(setting.ManufacturerName, identity.Manufacturer, StringComparison.OrdinalIgnoreCase) &&
                   uint.TryParse(
                       setting.ProductCodeID,
                       NumberStyles.HexNumber,
                       CultureInfo.InvariantCulture,
                       out uint product) && product == identity.Product &&
                   string.Equals(setting.ReadableDeviceName, identity.Name, StringComparison.OrdinalIgnoreCase) &&
                   (!setting.EdidSerialNumber.HasValue || setting.EdidSerialNumber.Value == identity.Serial);
        }

        private static AmdDisplayState? Match(
            DisplaySetting setting,
            IReadOnlyList<AmdDisplayIdentity> live,
            IReadOnlyList<AmdDisplayState> rows,
            out bool ambiguous)
        {
            var candidates = live.Where(i => MatchesSetting(setting, i)).ToArray();
            ambiguous = candidates.Length > 1;
            if (candidates.Length != 1)
            {
                return null;
            }

            var matches = rows.Where(r => r.Identity.Matches(candidates[0])).ToArray();
            ambiguous = matches.Length > 1;
            return matches.Length == 1 ? matches[0] : null;
        }

        public IReadOnlyDictionary<DisplaySetting, bool?> CaptureFreeSyncStates(IReadOnlyList<DisplaySetting> settings)
        {
            var captured = new Dictionary<DisplaySetting, bool?>();
            lock (_gate)
            {
                if (_module.List(out var rows) != AmdModuleStatus.Success || rows.Any(r => !r.IsValid))
                {
                    return captured;
                }

                var live = _liveIdentities();
                if (live == null || live.Any(i => !i.IsValid))
                {
                    return captured;
                }

                foreach (var setting in settings)
                {
                    var row = Match(setting, live, rows, out _);
                    if (row is { Supported: 1 } state)
                        captured[setting] = state.Enabled == -1 ? null : state.Enabled == 1;
                }
            }
            return captured;
        }

        public bool ApplyFreeSync(IReadOnlyList<DisplaySetting> settings)
        {
            lock (_gate)
            {
                if (!settings.Any(s => s?.IsEnabled == true && s.IsFreeSyncEnabled.HasValue))
                {
                    return true;
                }

                var status = _module.List(out var rows);
                if (status == AmdModuleStatus.Unavailable)
                {
                    return true;
                }
                if (status != AmdModuleStatus.Success || rows.Any(r => !r.IsValid))
                {
                    return false;
                }

                if (rows.Count == 0 || rows.All(r => r.Supported == 0))
                {
                    return true;
                }

                var live = _liveIdentities();
                if (live == null || live.Any(i => !i.IsValid))
                {
                    return false;
                }

                bool success = true;
                IDisplaySnapshot best = null;
                var matched = new List<(DisplaySetting Setting, AmdDisplayIdentity Identity, bool Wanted)>();
                foreach (var setting in settings.Where(s => s?.IsEnabled == true && s.IsFreeSyncEnabled.HasValue))
                {
                    var row = Match(setting, live, rows, out bool ambiguous);
                    if (ambiguous)
                    {
                        success = false;
                        continue;
                    }

                    if (row is not { } state || state.Supported == 0) continue;

                    if (state.Supported != 1)
                    {
                        success = false;
                        continue;
                    }

                    if (settings.Count(s => MatchesSetting(s, state.Identity)) != 1 || matched.Any(i => i.Identity.Matches(state.Identity)))
                    {
                        success = false;
                        continue;
                    }

                    bool wanted = setting.IsFreeSyncEnabled.Value;
                    matched.Add((setting, state.Identity, wanted));
                }

                // Keep the original target because a modeset can change a pending row
                foreach (var (setting, identity, wanted) in matched)
                {
                    var pending = Match(setting, live, rows, out bool ambiguous);
                    if (ambiguous || pending is not { Supported: 1 } state || !state.Identity.Matches(identity) || state.Enabled == -1)
                    {
                        success = false;
                        continue;
                    }

                    if ((state.Enabled == 1) == wanted) continue;

                    var before = _querySnapshot();
                    if (before == null || !before.HasRecoveryTarget() || !before.HasComparableTopology(before))
                    {
                        return false;
                    }

                    best ??= before;
                    if (!TryKeepBestSnapshot(ref best, before))
                    {
                        return false;
                    }

                    using var watch = _createWatch(best);
                    if (!TryKeepBestSnapshot(ref best, _querySnapshot()))
                    {
                        return false;
                    }

                    // Displays can change before the watch starts
                    if (_module.List(out rows) != AmdModuleStatus.Success || rows.Any(r => !r.IsValid))
                    {
                        return false;
                    }

                    live = _liveIdentities();
                    if (live == null || live.Any(i => !i.IsValid))
                    {
                        return false;
                    }

                    var refreshed = Match(setting, live, rows, out ambiguous);
                    if (ambiguous || refreshed is not { Supported: 1 } current || !current.Identity.Matches(state.Identity) || current.Enabled == -1)
                    {
                        return false;
                    }

                    if (!TryKeepBestSnapshot(ref best, _querySnapshot()))
                    {
                        return false;
                    }

                    if ((current.Enabled == 1) == wanted) continue;

                    AmdModuleStatus setStatus;
                    try
                    {
                        setStatus = _module.Set(current.Identity, wanted);
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "FreeSync write failed");
                        setStatus = AmdModuleStatus.Failed;
                    }

                    RecoveryWriteGate recovery = null;
                    long? returnStart = null;
                    bool returned;
                    try
                    {
                        returned = WaitForReturn(watch, ref best, ref recovery, ref returnStart);
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "FreeSync display return wait failed");
                        success = false;
                        returned = WaitForReturn(null, ref best, ref recovery, ref returnStart);
                    }

                    if (!returned || !RedrawDisplays(ref best, recovery) || !KeepRefreshRate(ref best, recovery))
                    {
                        return false;
                    }

                    if (setStatus != AmdModuleStatus.Success)
                        success = false;

                    if (_module.List(out rows) != AmdModuleStatus.Success || rows.Any(r => !r.IsValid))
                    {
                        return false;
                    }

                    live = _liveIdentities();
                    if (live == null || live.Any(i => !i.IsValid))
                    {
                        return false;
                    }

                    var verified = Match(setting, live, rows, out ambiguous);
                    if (ambiguous ||
                        verified is not { Supported: 1 } observed ||
                        observed.Enabled != (wanted ? 1 : 0) ||
                        !observed.Identity.Matches(current.Identity))
                        success = false;
                    else
                        _logger.Info($"FreeSync for {current.Identity.Name} set to {(wanted ? "On" : "Off")}");

                    if (!TryKeepBestSnapshot(ref best, _querySnapshot()))
                    {
                        return false;
                    }
                }

                // A later modeset can undo an earlier display's state
                foreach (var (setting, identity, wanted) in matched)
                {
                    var verified = Match(setting, live, rows, out bool ambiguous);
                    if (ambiguous || verified is not { Supported: 1 } observed || observed.Enabled != (wanted ? 1 : 0) || !observed.Identity.Matches(identity))
                        success = false;
                }

                if (!success)
                    _logger.Warn("FreeSync apply skipped ambiguous or unreadable displays or could not verify a change");

                return success;
            }
        }
    }
}
