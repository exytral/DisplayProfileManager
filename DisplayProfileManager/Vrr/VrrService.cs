using System;
using System.Collections.Generic;
using System.Linq;

using NLog;

using DisplayProfileManager.Common;
using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Vrr.Amd;
using DisplayProfileManager.Vrr.Models;
using DisplayProfileManager.Vrr.Nvidia;

namespace DisplayProfileManager.Vrr
{
    public class VrrService : IVrrService
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();

        private readonly IReadOnlyList<IVrrBackend> _backends;

        public VrrService() : this([new NvidiaVrrBackend(), new AmdVrrBackend()]) { }

        internal VrrService(IReadOnlyList<IVrrBackend> backends) => _backends = backends ?? throw new ArgumentNullException(nameof(backends));

        public VrrCapability GetCapability()
        {
            var globalCapable = new List<VrrCapability>();
            foreach (var backend in _backends)
            {
                if (backend.SupportedGlobalModes is not { Count: > 0 } declaredModes) continue;

                var cap = backend.GetCapability();
                if (!cap.IsAvailable) continue;

                var effectiveModes = GetEffectiveModes(cap, declaredModes);

                if (effectiveModes.Length == 0) continue;

                var effectiveCurrentMode = cap.CurrentMode.HasValue && effectiveModes.Contains(cap.CurrentMode.Value) ? cap.CurrentMode : null;

                globalCapable.Add(cap with
                {
                    SupportedGlobalModes = effectiveModes,
                    CurrentMode = effectiveCurrentMode,
                    NvidiaCurrentMode = cap.HasNvidia && cap.NvidiaCurrentMode.HasValue && effectiveModes.Contains(cap.NvidiaCurrentMode.Value)
                        ? cap.NvidiaCurrentMode
                        : null
                });
            }

            if (globalCapable.Count == 0)
            {
                return VrrCapability.Unavailable;
            }

            if (globalCapable.Count == 1)
            {
                var single = globalCapable[0];
                bool singleSupportsFullscreenOnly = single.SupportsFullscreenOnly && single.SupportsGlobalMode(VrrMode.OnFullscreenOnly);
                return single with
                {
                    SupportsFullscreenOnly = singleSupportsFullscreenOnly,
                    SupportedGlobalModes = singleSupportsFullscreenOnly
                        ? single.SupportedGlobalModes
                        : single.SupportedGlobalModes.Where(m => m != VrrMode.OnFullscreenOnly).ToArray()
                };
            }

            VrrMode[] allModes = globalCapable.SelectMany(c => c.SupportedGlobalModes).Distinct().ToArray();
            bool supportsFullscreenOnly = allModes.Contains(VrrMode.OnFullscreenOnly) &&
                                          globalCapable.Any(c => c.SupportsFullscreenOnly && c.SupportsGlobalMode(VrrMode.OnFullscreenOnly));
            if (!supportsFullscreenOnly)
            {
                allModes = allModes.Where(m => m != VrrMode.OnFullscreenOnly).ToArray();
            }
            VrrMode? sharedMode = globalCapable.All(c => c.CurrentMode.HasValue) && globalCapable.Select(c => c.CurrentMode!.Value).Distinct().Count() == 1
                ? globalCapable[0].CurrentMode
                : null;
            string technology = string.Join(" / ", globalCapable.Select(c => c.Technology).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct());
            var nvidia = globalCapable.FirstOrDefault(c => c.HasNvidia);

            return new VrrCapability(true, technology, supportsFullscreenOnly, sharedMode, nvidia != null, nvidia?.NvidiaCurrentMode, allModes);
        }

        private static VrrMode[] GetEffectiveModes(VrrCapability capability, IReadOnlyCollection<VrrMode> declaredModes)
        {
            return (capability.SupportedGlobalModes ?? declaredModes)
                .Where(mode => declaredModes.Contains(mode) &&
                               Enum.IsDefined(typeof(VrrMode), mode) &&
                               (mode != VrrMode.OnFullscreenOnly || capability.SupportsFullscreenOnly))
                .Distinct()
                .ToArray();
        }

        public bool ApplyVrrSettings(VrrSetting settings)
        {
            if (settings?.Enabled != true)
            {
                return true;
            }

            if (!Enum.IsDefined(typeof(VrrMode), settings.Mode))
            {
                _logger.Warn($"Skipping VRR apply -> unsupported VRR mode '{settings.Mode}'");
                return false;
            }

            var supporting = new List<IVrrBackend>();
            foreach (var backend in _backends)
            {
                if (backend.SupportedGlobalModes is not { Count: > 0 } declaredModes || !declaredModes.Contains(settings.Mode)) continue;

                var cap = backend.GetCapability();
                var effectiveModes = GetEffectiveModes(cap, declaredModes);
                if (cap.IsAvailable && effectiveModes.Contains(settings.Mode) && (settings.Mode != VrrMode.OnFullscreenOnly || cap.SupportsFullscreenOnly))
                {
                    supporting.Add(backend);
                }
            }

            if (supporting.Count == 0)
            {
                _logger.Warn("Skipping VRR apply -> no variable refresh rate capable display supports the requested mode");
                return false;
            }

            bool success = true;
            foreach (var backend in supporting)
                success &= backend.Apply(settings.Mode);

            return success;
        }

        public IReadOnlyDictionary<string, VrrModelAllow> CaptureModelAllows()
        {
            var captured = new Dictionary<string, VrrModelAllow>(StringComparer.OrdinalIgnoreCase);
            foreach (var backend in _backends)
            {
                try
                {
                    foreach (var kvp in backend.CaptureModelAllows())
                        captured[kvp.Key] = kvp.Value;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Per-model VRR capture failed");
                }
            }

            return captured;
        }

        public bool ApplyModelAllows(IReadOnlyList<DisplaySetting> displaySettings)
        {
            if (displaySettings == null || !displaySettings.Any(d => d != null && d.VrrModelAllow is VrrModelAllow.Allow or VrrModelAllow.Disallow))
            {
                return true;
            }

            bool success = true;
            foreach (var backend in _backends)
            {
                try
                {
                    success &= backend.ApplyModelAllows(displaySettings);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Per-model VRR apply failed");
                    success = false;
                }
            }

            return success;
        }

        public IReadOnlyDictionary<DisplaySetting, bool?> CaptureFreeSyncStates(IReadOnlyList<DisplaySetting> displaySettings)
        {
            var captured = new Dictionary<DisplaySetting, bool?>();
            foreach (var backend in _backends)
            {
                try
                {
                    foreach (var pair in backend.CaptureFreeSyncStates(displaySettings))
                        captured[pair.Key] = pair.Value;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "FreeSync capture failed");
                }
            }

            return captured;
        }

        public bool ApplyFreeSync(IReadOnlyList<DisplaySetting> displaySettings)
        {
            if (displaySettings == null || !displaySettings.Any(s => s?.IsFreeSyncEnabled.HasValue == true))
            {
                return true;
            }

            bool success = true;
            foreach (var backend in _backends)
            {
                try
                {
                    success &= backend.ApplyFreeSync(displaySettings);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "FreeSync apply failed");
                    success = false;
                }
            }

            return success;
        }
    }
}
