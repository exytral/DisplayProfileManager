using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

using NLog;

using DisplayProfileManager.Common;
using DisplayProfileManager.Displays;
using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Vrr.Models;
using DisplayProfileManager.Vrr.Nvidia.Interop;
using static DisplayProfileManager.Displays.Interop.DisplayConfigNative;
using static DisplayProfileManager.Vrr.GsyncDisplayNative;

namespace DisplayProfileManager.Vrr.Nvidia
{
    internal interface INvidiaDrsSession : IDisposable
    {
        bool Reload(out string error);
        bool TryReadValues(out uint[] values, out string error);
        bool SaveGroup(int[] group, uint[] before, uint[] plan, Func<bool> authorizePersistence);
        bool SaveModelChoice(GsyncPlan.EdidModelKey model, bool allow, Func<bool> authorizePersistence, out string error);
    }

    internal sealed class NvidiaModelTarget
    {
        public uint DisplayId { get; init; }
        public GsyncPlan.EdidModelKey Model { get; init; }
        public bool VrrSupported { get; init; }
        public uint MaxFrameInterval { get; init; }
        public bool DisableAdaptiveSync { get; set; }
        public bool DisableFrameSplitting { get; init; }
    }

    internal delegate INvidiaDrsSession OpenNvidiaSessionDelegate(out string error);

    internal delegate List<bool?> QueryNvidiaDisplaysDelegate();

    internal delegate int GetModelTargetNameDelegate(ref DisplayConfigTargetDeviceName name);

    internal delegate int GetModelSourceNameDelegate(ref DisplayConfigSourceDeviceName name);

    public class NvidiaVrrBackend : VrrRecoveryBackend, IVrrBackend
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();
        private static readonly object _applyLock = new();
        private static readonly IReadOnlyCollection<VrrMode> _supportedGlobalModes = [VrrMode.Off, VrrMode.On, VrrMode.OnFullscreenOnly];

        internal const string Technology = "NVIDIA G-SYNC";
        internal const string NvapiUnavailable = "NVAPI is not available";

        private const int StepWaitMs = 200;
        private const int ChoiceTimeoutMs = 2000;

        private readonly OpenNvidiaSessionDelegate _openSession;
        private readonly QueryNvidiaDisplaysDelegate _queryDisplays;
        private readonly Func<List<NvidiaModelTarget>> _queryModelTargets;
        private readonly Func<uint, (bool Ok, bool DisableAdaptiveSync)> _readAdaptiveSync;
        private readonly Func<NvidiaModelTarget, bool, bool> _writeAdaptiveSync;

        public NvidiaVrrBackend() : this(
            DrsSession.Open,
            () => QueryDisplayVrrSupport(NvApiNative.TryGetApi()),
            DisplaySnapshot.Query,
            s => new MonitorReturnWatch(s),
            SystemVrrClock.Instance,
            () => QueryModelTargets(NvApiNative.TryGetApi()),
            id => ReadAdaptiveSyncState(NvApiNative.TryGetApi(), id),
            (target, disable) => WriteAdaptiveSyncState(NvApiNative.TryGetApi(), target, disable))
        { }

        internal NvidiaVrrBackend(
            OpenNvidiaSessionDelegate openSession,
            QueryNvidiaDisplaysDelegate queryDisplays = null,
            Func<IDisplaySnapshot> querySnapshot = null,
            Func<IDisplaySnapshot, IMonitorReturnWatch> createWatch = null,
            IVrrClock clock = null,
            Func<List<NvidiaModelTarget>> queryModelTargets = null,
            Func<uint, (bool Ok, bool DisableAdaptiveSync)> readAdaptiveSync = null,
            Func<NvidiaModelTarget, bool, bool> writeAdaptiveSync = null) : base(querySnapshot ?? DisplaySnapshot.Query, createWatch, clock)
        {
            _openSession = openSession ?? throw new ArgumentNullException(nameof(openSession));
            _queryDisplays = queryDisplays ?? (() => []);
            _queryModelTargets = queryModelTargets ?? (() => []);
            _readAdaptiveSync = readAdaptiveSync ?? (_ => (false, false));
            _writeAdaptiveSync = writeAdaptiveSync ?? ((_, _) => false);
        }

        public IReadOnlyCollection<VrrMode> SupportedGlobalModes => _supportedGlobalModes;

        public VrrCapability GetCapability()
        {
            lock (_applyLock)
            {
                try
                {
                    using var session = _openSession(out _);
                    if (session == null)
                    {
                        return VrrCapability.Unavailable;
                    }

                    // An older driver may not answer the per-display query
                    if (!GsyncPlan.HasCapableDisplay(_queryDisplays()))
                    {
                        return VrrCapability.Unavailable;
                    }

                    VrrMode? current = session.TryReadValues(out uint[] values, out _) ? GsyncPlan.Decode(values[GsyncPlan.ApplicationMode]) : null;
                    return new VrrCapability(
                        true,
                        Technology,
                        true,
                        current,
                        HasNvidia: true,
                        NvidiaCurrentMode: current,
                        SupportedGlobalModes: _supportedGlobalModes);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "NVIDIA VRR capability check failed");
                    return VrrCapability.Unavailable;
                }
            }
        }

        public bool Apply(VrrMode mode)
        {
            if (!Enum.IsDefined(typeof(VrrMode), mode))
            {
                _logger.Warn($"Skipping G-SYNC apply -> unsupported VRR mode '{mode}'");
                return false;
            }

            lock (_applyLock)
            {
                try
                {
                    return ApplyCore(mode);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "G-SYNC apply failed");
                    return false;
                }
            }
        }

        public IReadOnlyDictionary<string, VrrModelAllow> CaptureModelAllows()
        {
            var captured = new Dictionary<string, VrrModelAllow>(StringComparer.OrdinalIgnoreCase);
            lock (_applyLock)
            {
                try
                {
                    using var session = _openSession(out _);
                    if (session == null)
                    {
                        return captured;
                    }

                    var targets = _queryModelTargets();
                    if (targets == null || targets.Count == 0)
                    {
                        return captured;
                    }

                    var ambiguousModels = GetAmbiguousModels(targets);
                    var byModel = new Dictionary<GsyncPlan.EdidModelKey, bool>();
                    foreach (var target in targets)
                    {
                        if (!target.VrrSupported || ambiguousModels.Contains(target.Model)) continue;

                        bool allowed = !target.DisableAdaptiveSync;
                        byModel[target.Model] = byModel.TryGetValue(target.Model, out bool existing) ? existing && allowed : allowed;
                    }

                    foreach (var kvp in byModel)
                    {
                        string manufacturer = DisplayConfigService.DecodeEdidManufacturer(kvp.Key.Manufacturer);
                        if (string.IsNullOrEmpty(manufacturer)) continue;

                        captured[$"{manufacturer}:{kvp.Key.Product:X4}"] = kvp.Value ? VrrModelAllow.Allow : VrrModelAllow.Disallow;
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Per-model G-SYNC capture failed");
                }
            }

            return captured;
        }

        public bool ApplyModelAllows(IReadOnlyList<DisplaySetting> displaySettings)
        {
            if (displaySettings == null || !displaySettings.Any(s => s != null && s.VrrModelAllow is VrrModelAllow.Allow or VrrModelAllow.Disallow))
            {
                return true;
            }

            lock (_applyLock)
            {
                try
                {
                    return ApplyModelAllowsCore(displaySettings);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Per-model G-SYNC apply failed");
                    return false;
                }
            }
        }

        private bool ApplyModelAllowsCore(IReadOnlyList<DisplaySetting> displaySettings)
        {
            using var session = _openSession(out string openError);
            if (session == null)
            {
                if (openError == NvapiUnavailable)
                {
                    _logger.Info($"Skipping per-model G-SYNC apply -> {openError}");
                    return true;
                }

                _logger.Warn($"Per-model G-SYNC session could not be opened: {openError}");
                return false;
            }

            if (!session.TryReadValues(out uint[] before, out string readError))
            {
                _logger.Warn($"Per-model G-SYNC state could not be read: {readError}");
                return false;
            }

            var globalMode = GsyncPlan.Decode(before[GsyncPlan.ApplicationMode]);
            if (!globalMode.HasValue || !GsyncPlan.IsOn(globalMode.Value))
            {
                _logger.Info("Skipping per-model G-SYNC apply -> G-SYNC is off");
                return true;
            }

            var targets = _queryModelTargets();
            if (targets == null)
            {
                _logger.Warn("Per-model G-SYNC apply could not query active displays");
                return false;
            }

            if (!targets.Any(t => t.VrrSupported))
            {
                _logger.Info("Skipping per-model G-SYNC apply -> no active G-SYNC capable model was found");
                return true;
            }

            GsyncPlan.ReconcileModelChoices(displaySettings, out var choices, out var conflicts, out var unidentifiable);

            bool success = true;
            foreach (var conflict in conflicts)
            {
                _logger.Warn($"Skipping per-model G-SYNC apply for {conflict} -> profile specifies conflicting choices");
                success = false;
            }

            foreach (var label in unidentifiable)
            {
                _logger.Warn($"Skipping per-model G-SYNC apply for '{label}' -> display EDID model is missing");
                success = false;
            }

            if (choices.Count == 0)
            {
                return success;
            }

            var initialCounts = targets.Where(t => t.VrrSupported).GroupBy(t => t.Model).ToDictionary(g => g.Key, g => g.Count());
            var expected = new List<(GsyncPlan.EdidModelKey Model, int Count, bool Disabled)>();
            IDisplaySnapshot previous = null;
            for (int i = 0; i < choices.Count; i++)
            {
                if (i > 0)
                {
                    targets = _queryModelTargets();
                    if (targets == null)
                    {
                        _logger.Warn("Per-model G-SYNC could not refresh display targets");
                        return false;
                    }
                }

                var (model, allow) = choices[i];
                if (GetAmbiguousModels(targets).Contains(model))
                {
                    _logger.Warn($"Skipping per-model G-SYNC apply for {model} -> cloned displays share an ambiguous NVIDIA display ID");
                    success = false;
                    continue;
                }

                if (!initialCounts.TryGetValue(model, out int count)) continue;

                var matching = targets.Where(t => t.Model == model && t.VrrSupported).ToList();
                if (matching.Count != count)
                {
                    _logger.Warn($"Per-model G-SYNC target count changed for {model}");
                    return false;
                }

                expected.Add((model, count, !allow));
                var currentBeforeSave = _querySnapshot();
                if (previous != null && !TryKeepBestSnapshot(ref previous, currentBeforeSave))
                {
                    _logger.Warn($"Skipping per-model G-SYNC apply for {model} -> recovery topology or refresh rate changed since the preceding model");
                    return false;
                }

                if (currentBeforeSave == null || !currentBeforeSave.HasNvidiaTarget() || !currentBeforeSave.HasComparableTopology(currentBeforeSave))
                {
                    _logger.Warn($"Skipping per-model G-SYNC apply for {model} -> no valid recovery snapshot");
                    success = false;
                    continue;
                }

                previous ??= currentBeforeSave;
                var recovery = new RecoveryWriteGate(_clock);
                bool AuthorizeModelSave()
                {
                    var current = _querySnapshot();
                    return recovery.AuthorizeDrs(ref previous, current, allowSlower: false);
                }

                if (!session.SaveModelChoice(model, allow, AuthorizeModelSave, out string saveError))
                {
                    var currentAfterFailure = _querySnapshot();
                    if (!TryKeepBestSnapshot(ref previous, currentAfterFailure))
                    {
                        _logger.Warn($"Per-model G-SYNC save failed for {model}: {saveError}; stopping model choices because recovery topology or refresh rate changed");
                        return false;
                    }

                    _logger.Warn($"Per-model G-SYNC save failed for {model}: {saveError}");
                    success = false;
                    continue;
                }

                // NVIDIA display IDs can change when displays reconnect
                targets = _queryModelTargets();
                var afterSave = targets?.Where(t => t.Model == model && t.VrrSupported).ToList();
                if (afterSave == null || afterSave.Count != matching.Count || GetAmbiguousModels(targets).Contains(model))
                {
                    _logger.Warn($"Per-model G-SYNC apply could not resolve current display IDs after saving {model}");
                    return false;
                }

                bool wantedDisabled = !allow;
                var toApply = afterSave.Where(t => t.DisableAdaptiveSync != wantedDisabled).ToList();
                if (toApply.Count == 0)
                {
                    var current = _querySnapshot();
                    if (!TryKeepBestSnapshot(ref previous, current))
                    {
                        _logger.Warn($"Per-model G-SYNC could not verify recovery topology or refresh rate after saving {model}");
                        return false;
                    }

                    continue;
                }

                bool modelFailed = false;
                for (int writes = 0; writes < matching.Count && toApply.Count > 0; writes++)
                {
                    using var watch = _createWatch(previous);
                    var liveTargets = _queryModelTargets();
                    var liveMatching = liveTargets?.Where(t => t.Model == model && t.VrrSupported).ToList();
                    if (liveMatching == null || liveMatching.Count != matching.Count || GetAmbiguousModels(liveTargets).Contains(model))
                    {
                        _logger.Warn($"Skipping per-model G-SYNC live apply for {model} -> current display IDs could not be resolved");
                        return false;
                    }

                    var current = _querySnapshot();
                    if (!TryKeepBestSnapshot(ref previous, current, allowSlower: true))
                    {
                        _logger.Warn($"Skipping per-model G-SYNC live apply for {model} -> recovery topology changed");
                        return false;
                    }

                    var target = liveMatching.FirstOrDefault(t => t.DisableAdaptiveSync != wantedDisabled);
                    if (target == null)
                    {
                        if (current.IsSlowerThan(previous))
                        {
                            _logger.Warn($"Per-model G-SYNC could not verify recovery refresh rate for {model}");
                            return false;
                        }

                        break;
                    }

                    try
                    {
                        if (!_writeAdaptiveSync(target, wantedDisabled))
                        {
                            _logger.Warn($"Per-model G-SYNC apply failed for {model} on display {target.DisplayId}");
                            modelFailed = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, $"Per-model G-SYNC apply failed for {model} on display {target.DisplayId}");
                        modelFailed = true;
                    }

                    // A failed call may still have changed the display
                    RecoveryWriteGate liveRecovery = null;
                    long? returnStart = null;
                    bool returned;
                    try
                    {
                        returned = WaitForReturn(watch, ref previous, ref liveRecovery, ref returnStart);
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, $"Per-model G-SYNC display return wait failed for {model}");
                        modelFailed = true;
                        returned = WaitForReturn(null, ref previous, ref liveRecovery, ref returnStart);
                    }

                    if (!returned || !RedrawDisplays(ref previous, liveRecovery) || !KeepRefreshRate(ref previous, liveRecovery))
                    {
                        if (!modelFailed)
                            _logger.Warn($"Per-model G-SYNC display for {model} did not return at its previous refresh rate");

                        return false;
                    }

                    if (modelFailed)
                    {
                        success = false;
                        break;
                    }

                    if (writes + 1 == matching.Count) break;

                    var currentTargets = _queryModelTargets();
                    var currentMatching = currentTargets?.Where(t => t.Model == model && t.VrrSupported).ToList();
                    if (currentMatching == null || currentMatching.Count != matching.Count || GetAmbiguousModels(currentTargets).Contains(model))
                    {
                        var currentAfterRefresh = _querySnapshot();
                        if (!TryKeepBestSnapshot(ref previous, currentAfterRefresh))
                        {
                            _logger.Warn($"Per-model G-SYNC apply could not resolve current display IDs for {model}; stopping model choices because recovery topology or refresh rate changed");
                            return false;
                        }

                        _logger.Warn($"Per-model G-SYNC apply could not resolve current display IDs for {model}");
                        modelFailed = true;
                        success = false;
                        break;
                    }

                    toApply = currentMatching.Where(t => t.DisableAdaptiveSync != wantedDisabled).ToList();
                }

                if (!modelFailed)
                {
                    long verifyUntil = _clock.TickCount64 + ChoiceTimeoutMs;
                    bool confirmed = false;
                    while (true)
                    {
                        var currentTargets = _queryModelTargets();
                        var currentMatching = currentTargets?.Where(t => t.Model == model && t.VrrSupported).ToList();
                        if (currentMatching != null && currentMatching.Count == matching.Count &&
                            !GetAmbiguousModels(currentTargets).Contains(model) &&
                            currentMatching.All(t =>
                            {
                                var read = _readAdaptiveSync(t.DisplayId);
                                return read.Ok && read.DisableAdaptiveSync == wantedDisabled;
                            }))
                        {
                            targets = currentTargets;
                            confirmed = true;
                            break;
                        }

                        if (_clock.TickCount64 >= verifyUntil) break;

                        _clock.Sleep(PollWaitMs);
                    }

                    var current = _querySnapshot();
                    if (!TryKeepBestSnapshot(ref previous, current))
                    {
                        _logger.Warn($"Per-model G-SYNC could not verify recovery topology or refresh rate during confirmation of {model}");
                        return false;
                    }

                    if (!confirmed)
                    {
                        _logger.Warn($"Per-model G-SYNC choice for {model} was saved, but the display did not confirm it");
                        success = false;
                    }
                    else
                    {
                        _logger.Info($"Per-model G-SYNC for {model} set to {(allow ? "Allow" : "Disallow")}");
                    }
                }
            }

            // A later modeset can undo an earlier model's choice
            if (success && expected.Count > 1)
            {
                var ambiguous = GetAmbiguousModels(targets);
                foreach (var (model, count, disabled) in expected.SkipLast(1))
                {
                    var current = targets.Where(t => t.Model == model && t.VrrSupported).ToList();
                    if (ambiguous.Contains(model) || current.Count != count || current.Any(t => t.DisableAdaptiveSync != disabled))
                    {
                        _logger.Warn($"Could not confirm the earlier G-SYNC choice for {model}");
                        return false;
                    }
                }
            }

            return success;
        }

        internal static List<NvidiaModelTarget> QueryModelTargets(
            NvApiNative.Api api,
            GetDisplayConfigBufferSizesDelegate getSizes = null,
            QueryDisplayConfigDelegate query = null,
            Func<LUID, bool?> isNvidiaAdapter = null,
            GetModelTargetNameDelegate getTargetName = null,
            GetModelSourceNameDelegate getSourceName = null)
        {
            var targets = new List<NvidiaModelTarget>();
            if (api?.GetDisplayIdByDisplayName == null || api.GetAdaptiveSyncData == null || api.GetMonitorCapabilities == null)
            {
                return targets;
            }

            int result = DisplayConfigService.QueryDisplayConfigWithRetry(
                QueryDisplayConfigFlags.OnlyActivePaths,
                out _,
                out var paths,
                out _,
                out _,
                getSizes ?? GetDisplayConfigBufferSizes,
                query ?? QueryDisplayConfig);
            if (result != ErrorSuccess)
            {
                return null;
            }

            var sharedSources = paths
                .GroupBy(p => (p.sourceInfo.adapterId, p.sourceInfo.id))
                .Where(group => group.Skip(1).Any())
                .Select(group => group.Key)
                .ToHashSet();

            var incompleteModels = new HashSet<GsyncPlan.EdidModelKey>();

            foreach (var path in paths)
            {
                // A missing clone member would make a shared display ID look unique
                bool sharedSource = sharedSources.Contains((path.sourceInfo.adapterId, path.sourceInfo.id));
                bool? nvidia = (isNvidiaAdapter ?? DisplaySnapshot.IsNvidiaAdapter)(path.targetInfo.adapterId);
                if (!nvidia.HasValue && sharedSource)
                {
                    return null;
                }

                if (nvidia != true) continue;

                var targetName = new DisplayConfigTargetDeviceName();
                targetName.header.type = DisplayConfigDeviceInfoType.GetTargetName;
                targetName.header.size = (uint)Marshal.SizeOf<DisplayConfigTargetDeviceName>();
                targetName.header.adapterId = path.targetInfo.adapterId;
                targetName.header.id = path.targetInfo.id;
                if ((getTargetName ?? DisplayConfigGetDeviceInfo)(ref targetName) != ErrorSuccess || (targetName.flags & 0x4u) == 0)
                {
                    if (sharedSource)
                    {
                        return null;
                    }

                    continue;
                }

                var model = new GsyncPlan.EdidModelKey(targetName.edidManufactureId, targetName.edidProductCodeId);

                var sourceName = new DisplayConfigSourceDeviceName();
                sourceName.header.type = DisplayConfigDeviceInfoType.GetSourceName;
                sourceName.header.size = (uint)Marshal.SizeOf<DisplayConfigSourceDeviceName>();
                sourceName.header.adapterId = path.sourceInfo.adapterId;
                sourceName.header.id = path.sourceInfo.id;
                if ((getSourceName ?? DisplayConfigGetDeviceInfo)(ref sourceName) != ErrorSuccess || string.IsNullOrEmpty(sourceName.viewGdiDeviceName))
                {
                    if (sharedSource)
                    {
                        return null;
                    }

                    incompleteModels.Add(model);
                    continue;
                }

                if (api.GetDisplayIdByDisplayName(sourceName.viewGdiDeviceName, out uint displayId) != NvApiNative.NvapiOk)
                {
                    if (sharedSource)
                    {
                        return null;
                    }

                    incompleteModels.Add(model);
                    continue;
                }

                // Cloned displays share one display ID
                if (targets.Any(t => t.DisplayId == displayId && t.Model == model)) continue;

                var syncBuf = NvApiNative.CreateGetAdaptiveSyncData();
                if (api.GetAdaptiveSyncData(displayId, syncBuf) != NvApiNative.NvapiOk)
                {
                    if (sharedSource)
                    {
                        return null;
                    }

                    incompleteModels.Add(model);
                    continue;
                }

                var capsBuf = NvApiNative.CreateMonitorCapabilitiesGeneric();
                bool capabilitiesKnown = api.GetMonitorCapabilities(displayId, capsBuf) == NvApiNative.NvapiOk &&
                                         (capsBuf[NvApiNative.MonitorCapabilitiesValidOffset] & 1) != 0;
                if (!capabilitiesKnown) incompleteModels.Add(model);
                bool vrrSupported = capabilitiesKnown && NvApiNative.IsMonitorCapabilitiesVrrSupported(capsBuf);

                targets.Add(new NvidiaModelTarget
                {
                    DisplayId = displayId,
                    Model = model,
                    VrrSupported = vrrSupported,
                    MaxFrameInterval = NvApiNative.ReadAdaptiveSyncMaxFrameInterval(syncBuf),
                    DisableAdaptiveSync = NvApiNative.ReadAdaptiveSyncDisabled(syncBuf),
                    DisableFrameSplitting = NvApiNative.ReadAdaptiveSyncFrameSplittingDisabled(syncBuf)
                });
            }

            if (targets.Any(t => t.VrrSupported && incompleteModels.Contains(t.Model)))
            {
                return null;
            }

            return targets;
        }

        private static HashSet<GsyncPlan.EdidModelKey> GetAmbiguousModels(IEnumerable<NvidiaModelTarget> targets)
        {
            return targets.GroupBy(t => t.DisplayId)
                .Where(group => group.Select(t => t.Model).Distinct().Skip(1).Any())
                .SelectMany(group => group.Select(t => t.Model))
                .ToHashSet();
        }

        private static (bool Ok, bool DisableAdaptiveSync) ReadAdaptiveSyncState(NvApiNative.Api api, uint displayId)
        {
            if (api?.GetAdaptiveSyncData == null)
            {
                return (false, false);
            }

            var buf = NvApiNative.CreateGetAdaptiveSyncData();
            return api.GetAdaptiveSyncData(displayId, buf) == NvApiNative.NvapiOk ? (true, NvApiNative.ReadAdaptiveSyncDisabled(buf)) : (false, false);
        }

        private static bool WriteAdaptiveSyncState(NvApiNative.Api api, NvidiaModelTarget target, bool disableAdaptiveSync)
        {
            if (api?.SetAdaptiveSyncData == null)
            {
                return false;
            }

            var buf = NvApiNative.CreateSetAdaptiveSyncData(target.MaxFrameInterval, disableAdaptiveSync, target.DisableFrameSplitting);
            return api.SetAdaptiveSyncData(target.DisplayId, buf) == NvApiNative.NvapiOk;
        }

        internal static List<bool?> QueryDisplayVrrSupport(NvApiNative.Api api)
        {
            // Unknown is not the same as unsupported
            var results = new List<bool?>();
            if (api?.EnumPhysicalGpus == null || api.GetConnectedDisplayIds == null || api.GetVrrInfo == null)
            {
                return results;
            }

            var gpus = new IntPtr[NvApiNative.MaxPhysicalGpus];
            if (api.EnumPhysicalGpus(gpus, out uint gpuCount) != NvApiNative.NvapiOk || gpuCount > gpus.Length)
            {
                return results;
            }

            for (int g = 0; g < gpuCount; g++)
            {
                uint count = 0;
                if (api.GetConnectedDisplayIds(gpus[g], null, ref count, 0) != NvApiNative.NvapiOk || count > NvApiNative.MaxDisplays)
                {
                    results.Add(null);
                    continue;
                }

                if (count == 0) continue;

                var ids = NvApiNative.CreateDisplayIds(count);
                if (api.GetConnectedDisplayIds(gpus[g], ids, ref count, 0) != NvApiNative.NvapiOk || count > ids.Length / NvApiNative.DisplayIdsEntrySize)
                {
                    results.Add(null);
                    continue;
                }

                for (int i = 0; i < count; i++)
                {
                    var info = NvApiNative.CreateVrrInfo();
                    results.Add(api.GetVrrInfo(NvApiNative.ReadDisplayId(ids, i), info) == NvApiNative.NvapiOk ? NvApiNative.IsVrrPossible(info) : null);
                }
            }

            return results;
        }

        private bool ApplyCore(VrrMode target)
        {
            using var session = _openSession(out string openError);
            if (session == null)
            {
                _logger.Warn($"Skipping G-SYNC apply -> {openError}");
                return false;
            }

            if (!session.TryReadValues(out uint[] before, out string readError))
            {
                _logger.Error($"G-SYNC state could not be read: {readError}");
                return false;
            }

            uint[] plan = GsyncPlan.MakeTarget(target, before);
            if (GsyncPlan.SameValues(before, plan))
            {
                _logger.Debug($"G-SYNC already {VrrSetting.GetModeLabel(target)}");
                return true;
            }

            bool onOffChange = GsyncPlan.IsOnOffChange(before, plan);
            IDisplaySnapshot previous = onOffChange ? _querySnapshot() : null;
            if (onOffChange && (previous == null || !previous.HasNvidiaTarget() || !previous.HasComparableTopology(previous)))
            {
                _logger.Warn("Skipping G-SYNC modeset -> no valid recovery snapshot");
                return false;
            }

            using var watch = onOffChange ? _createWatch(previous) : null;

            bool savedAny = false;
            bool uncertainWrite = false;
            bool saveFailed = false;
            bool returned = false;
            RecoveryWriteGate recovery = null;
            long? returnStart = null;
            bool redrawn = true;

            bool TrySaveGroup(int[] group, string label)
            {
                bool groupChanged = HasGroupChanges(group, before, plan);
                try
                {
                    Func<bool> authorize = recovery == null ? null : () => recovery.AuthorizePersistence(ref previous, _querySnapshot);
                    if (authorize != null && !authorize())
                    {
                        saveFailed = true;
                        return false;
                    }

                    if (session.SaveGroup(group, before, plan, authorize))
                    {
                        savedAny |= groupChanged;
                        return true;
                    }

                    saveFailed = true;
                    if (groupChanged)
                        uncertainWrite = true;
                    return false;
                }
                catch (Exception ex)
                {
                    saveFailed = true;
                    if (groupChanged)
                        uncertainWrite = true;
                    _logger.Warn(ex, $"G-SYNC save {label} threw");
                    return false;
                }
            }

            try
            {
                if (!TrySaveGroup(GsyncPlan.SaveGroups[0], "group 0") && !uncertainWrite)
                {
                    return false;
                }

                if (onOffChange && previous != null)
                {
                    try
                    {
                        returned = WaitForReturn(watch, ref previous, ref recovery, ref returnStart);
                    }
                    catch (Exception ex)
                    {
                        saveFailed = true;
                        _logger.Warn(ex, "G-SYNC display return wait threw");
                        try
                        {
                            returned = WaitForReturn(null, ref previous, ref recovery, ref returnStart);
                        }
                        catch (Exception fallbackError)
                        {
                            returned = false;
                            _logger.Warn(fallbackError, "G-SYNC fallback display return wait threw");
                        }
                    }
                }

                if (!saveFailed && (!onOffChange || returned))
                {
                    TrySaveGroup(GsyncPlan.SaveGroups[1], "group 1");
                }

                if (onOffChange && previous != null)
                {
                    if (!returned)
                    {
                        redrawn = false;
                    }
                    else
                    {
                        try
                        {
                            redrawn = RedrawDisplays(ref previous, recovery, resetHdmi: true);
                            _clock.Sleep(StepWaitMs);
                            if (redrawn && !saveFailed)
                            {
                                var settled = _querySnapshot();
                                redrawn = recovery.AuthorizeDrs(ref previous, settled);
                            }
                        }
                        catch (Exception ex)
                        {
                            redrawn = false;
                            _logger.Warn(ex, "G-SYNC display redraw threw");
                        }
                    }
                }

                if (!saveFailed && redrawn)
                {
                    TrySaveGroup(GsyncPlan.SaveGroups[2], "group 2");
                }

                if (redrawn && onOffChange && returned && previous != null)
                {
                    try
                    {
                        redrawn &= KeepRefreshRate(ref previous, recovery);
                    }
                    catch (Exception ex)
                    {
                        redrawn = false;
                        _logger.Warn(ex, "G-SYNC refresh watch threw");
                    }
                }

                if (saveFailed || !redrawn)
                {
                    if (!redrawn)
                        _logger.Warn("G-SYNC displays could not be restored to their previous mode");

                    return false;
                }

                if (!session.Reload(out string reloadError) || !session.TryReadValues(out uint[] after, out reloadError))
                {
                    _logger.Warn($"G-SYNC saved but could not be verified: {reloadError}");
                    return false;
                }

                if (!GsyncPlan.SameValues(after, plan))
                {
                    _logger.Warn("G-SYNC saved but the driver reports different values; another program may have changed them");
                    return false;
                }

                _logger.Info($"G-SYNC set to {VrrSetting.GetModeLabel(target)}");
                return true;
            }
            finally
            {
                if ((saveFailed || !redrawn) && (savedAny || uncertainWrite))
                {
                    ReportPartialOrUncertainSave(session, target, before, plan);
                }
            }
        }

        private static void ReportPartialOrUncertainSave(INvidiaDrsSession session, VrrMode target, uint[] before, uint[] plan)
        {
            try
            {
                if (session.Reload(out _) && session.TryReadValues(out uint[] actual, out _))
                {
                    if (GsyncPlan.SameValues(actual, plan))
                        _logger.Warn($"G-SYNC apply stopped while setting {VrrSetting.GetModeLabel(target)}; driver state matches requested values");
                    else if (!GsyncPlan.SameValues(actual, before))
                        _logger.Warn($"G-SYNC partially changed while setting {VrrSetting.GetModeLabel(target)}; driver settings may be inconsistent");
                    else
                        _logger.Warn($"G-SYNC apply stopped while setting {VrrSetting.GetModeLabel(target)}; driver state matches prior values");

                    return;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, $"G-SYNC readback after failed save threw while setting {VrrSetting.GetModeLabel(target)}");
                return;
            }

            _logger.Warn($"G-SYNC apply stopped while setting {VrrSetting.GetModeLabel(target)}; driver state is uncertain");
        }

        private static bool HasGroupChanges(int[] group, uint[] before, uint[] plan) => group.Any(i => before[i] != plan[i]);

        internal static INvidiaDrsSession OpenDrsSession(Func<NvApiNative.Api> getApi, out string error) => DrsSession.Open(getApi, out error);

        #region DRS Session

        private sealed class DrsSession : INvidiaDrsSession
        {
            private const uint CplHiddenProfileSettingId = 0x106D5CFFu;

            private readonly NvApiNative.Api _api;
            private IntPtr _session;
            private IntPtr _profile;
            private bool _disposed;
            private bool _modelSaveBlocked;

            private DrsSession(NvApiNative.Api api, IntPtr session)
            {
                _api = api;
                _session = session;
            }

            public static DrsSession Open(out string error) => Open(NvApiNative.TryGetApi, out error);

            public static DrsSession Open(Func<NvApiNative.Api> getApi, out string error)
            {
                var api = getApi();
                if (api == null)
                {
                    error = NvapiUnavailable;
                    return null;
                }

                bool initialized = false;
                DrsSession session = null;
                bool ownershipTransferred = false;
                try
                {
                    int status = api.Initialize();
                    if (status != NvApiNative.NvapiOk)
                    {
                        error = status == NvApiNative.NvapiNvidiaDeviceNotFound ? NvapiUnavailable : $"NVAPI initialization failed ({status})";
                        return null;
                    }

                    initialized = true;
                    status = api.CreateSession(out IntPtr handle);
                    if (status != NvApiNative.NvapiOk)
                    {
                        error = $"NVIDIA settings session could not be created ({status})";
                        return null;
                    }

                    session = new DrsSession(api, handle);
                    if (!session.Reload(out error))
                    {
                        return null;
                    }

                    ownershipTransferred = true;
                    return session;
                }
                finally
                {
                    if (!ownershipTransferred)
                    {
                        if (session != null)
                        {
                            session.Dispose();
                        }
                        else if (initialized)
                        {
                            int unloadStatus = api.Unload();
                            if (unloadStatus != NvApiNative.NvapiOk)
                                _logger.Warn($"NVAPI unload failed ({unloadStatus})");
                        }
                    }
                }
            }

            public bool Reload(out string error)
            {
                int status = _api.LoadSettings(_session);
                if (status != NvApiNative.NvapiOk)
                {
                    error = $"NVIDIA settings could not be loaded ({status})";
                    return false;
                }

                status = _api.GetBaseProfile(_session, out _profile);
                if (status != NvApiNative.NvapiOk)
                {
                    error = $"NVIDIA global profile could not be opened ({status})";
                    return false;
                }

                error = null;
                return true;
            }

            public bool TryReadValues(out uint[] values, out string error)
            {
                values = new uint[GsyncPlan.SettingCount];
                for (int i = 0; i < GsyncPlan.SettingCount; i++)
                {
                    var setting = NvApiNative.CreateSetting();
                    int status = _api.GetSetting(_session, _profile, GsyncPlan.SettingIds[i], setting);
                    if (status == NvApiNative.NvapiSettingNotFound)
                    {
                        values[i] = GsyncPlan.SettingDefaults[i];
                        continue;
                    }

                    if (status != NvApiNative.NvapiOk || NvApiNative.ReadSettingType(setting) != NvApiNative.DwordType)
                    {
                        error = $"setting 0x{GsyncPlan.SettingIds[i]:X8} could not be read ({status})";
                        return false;
                    }

                    values[i] = NvApiNative.ReadCurrentValue(setting);
                }

                error = null;
                return true;
            }

            public bool SaveGroup(int[] group, uint[] before, uint[] plan, Func<bool> authorizePersistence)
            {
                bool changed = false;
                foreach (int i in group)
                {
                    if (before[i] == plan[i]) continue;

                    int status = _api.SetSetting(_session, _profile, NvApiNative.CreateDwordSetting(GsyncPlan.SettingIds[i], plan[i]));
                    if (status != NvApiNative.NvapiOk)
                    {
                        _logger.Error($"NVIDIA rejected G-SYNC setting 0x{GsyncPlan.SettingIds[i]:X8} ({status})");
                        return false;
                    }

                    changed = true;
                }

                if (!changed)
                {
                    return true;
                }

                if (PersistSettings(authorizePersistence, out string error, out bool refused))
                {
                    return true;
                }

                if (refused)
                    _logger.Warn(error);
                else
                    _logger.Error(error);

                return false;
            }

            public bool SaveModelChoice(GsyncPlan.EdidModelKey model, bool allow, Func<bool> authorizePersistence, out string error)
            {
                if (_modelSaveBlocked)
                {
                    error = "NVIDIA settings session could not be reloaded after a failed model save";
                    return false;
                }

                if (_api.FindProfileByName == null || _api.CreateProfile == null || _api.GetApplicationInfo == null || _api.CreateApplication == null)
                {
                    error = "NVAPI profile management APIs are unavailable";
                    return false;
                }

                string profileName = GsyncPlan.FormatProfileName(model);
                byte[] profileNameBytes = NvApiNative.CreateUnicodeString(profileName);
                bool changed = false;

                bool FailAndDiscard(string failureMessage, out string errorOut)
                {
                    if (changed && !Reload(out string reloadError))
                    {
                        _modelSaveBlocked = true;
                        failureMessage += $"; settings reload failed: {reloadError}";
                    }

                    errorOut = failureMessage;
                    return false;
                }

                int status = _api.FindProfileByName(_session, profileNameBytes, out IntPtr modelProfile);
                if (status == NvApiNative.NvapiProfileNotFound)
                {
                    status = _api.CreateProfile(_session, NvApiNative.CreateProfileInfo(profileName), out modelProfile);
                    changed = true;
                }

                if (status != NvApiNative.NvapiOk)
                {
                    return FailAndDiscard($"NVIDIA rejected display model profile {profileName} ({status})", out error);
                }

                string appName = GsyncPlan.FormatApplicationName(model);
                byte[] appNameBytes = NvApiNative.CreateUnicodeString(appName);
                byte[] existingApp = NvApiNative.CreateApplication();
                status = _api.GetApplicationInfo(_session, modelProfile, appNameBytes, existingApp);
                if (status == NvApiNative.NvapiExecutableNotFound)
                {
                    changed = true;
                    status = _api.CreateApplication(_session, modelProfile, NvApiNative.CreateApplication(appName, profileName));
                }

                if (status == NvApiNative.NvapiExecutableAlreadyInUse)
                {
                    return FailAndDiscard($"Another NVIDIA profile already uses application {appName}", out error);
                }

                if (status != NvApiNative.NvapiOk)
                {
                    return FailAndDiscard($"NVIDIA rejected display model application {appName} ({status})", out error);
                }

                (uint Id, uint Value)[] wantedSettings =
                [
                    (CplHiddenProfileSettingId, 1u),
                    (GsyncPlan.SettingIds[GsyncPlan.ApplicationMode], allow ? 1u : 0u)
                ];

                foreach (var (id, value) in wantedSettings)
                {
                    var setting = NvApiNative.CreateSetting();
                    status = _api.GetSetting(_session, modelProfile, id, setting);
                    if (status != NvApiNative.NvapiSettingNotFound &&
                        (status != NvApiNative.NvapiOk || NvApiNative.ReadSettingType(setting) != NvApiNative.DwordType))
                    {
                        return FailAndDiscard($"NVIDIA could not read display model DWORD setting 0x{id:X8} ({status})", out error);
                    }

                    // An inherited value is not this model's own setting
                    if (status == NvApiNative.NvapiOk &&
                        NvApiNative.ReadSettingLocation(setting) == NvApiNative.CurrentProfileLocation &&
                        NvApiNative.ReadCurrentValue(setting) == value) continue;

                    changed = true;
                    status = _api.SetSetting(_session, modelProfile, NvApiNative.CreateDwordSetting(id, value));
                    if (status != NvApiNative.NvapiOk)
                    {
                        return FailAndDiscard($"NVIDIA rejected display model setting 0x{id:X8} ({status})", out error);
                    }
                }

                if (!changed)
                {
                    error = null;
                    return true;
                }

                if (!PersistSettings(authorizePersistence, out string persistError, out _))
                {
                    return FailAndDiscard(persistError, out error);
                }

                error = null;
                return true;
            }

            private bool PersistSettings(Func<bool> authorizePersistence, out string error, out bool refused)
            {
                refused = authorizePersistence != null && !authorizePersistence();
                if (refused)
                {
                    error = "NVIDIA settings persistence refused -> recovery topology or refresh evidence is no longer valid";
                    return false;
                }

                int saveStatus = _api.SaveSettings(_session);
                if (saveStatus != NvApiNative.NvapiOk)
                {
                    error = $"NVIDIA settings could not be saved ({saveStatus})";
                    return false;
                }

                error = null;
                return true;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;

                try
                {
                    if (_session != IntPtr.Zero)
                    {
                        int status = _api.DestroySession(_session);
                        if (status != NvApiNative.NvapiOk)
                            _logger.Warn($"NVIDIA settings session could not be destroyed ({status})");

                        _session = IntPtr.Zero;
                    }
                }
                finally
                {
                    int unloadStatus = _api.Unload();
                    if (unloadStatus != NvApiNative.NvapiOk)
                        _logger.Warn($"NVAPI unload failed ({unloadStatus})");
                }
            }
        }

        #endregion
    }
}
