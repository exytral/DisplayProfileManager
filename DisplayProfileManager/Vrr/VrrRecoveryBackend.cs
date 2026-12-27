using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

using NLog;

using DisplayProfileManager.Common;
using static DisplayProfileManager.Displays.Interop.DisplayConfigNative;
using static DisplayProfileManager.Vrr.GsyncDisplayNative;

namespace DisplayProfileManager.Vrr
{
    internal interface IDisplaySnapshot
    {
        bool HasRecoveryTarget() => HasNvidiaTarget();
        IEnumerable<string> RecoveryMonitorPaths() => NvidiaMonitorPaths();
        bool RecoveryTargetsPresent(IDisplaySnapshot current) => NvidiaTargetsPresent(current);
        bool HasNvidiaTarget();
        bool HasNvidiaHdmiTarget();
        IEnumerable<string> NvidiaMonitorPaths();
        bool NvidiaTargetsPresent(IDisplaySnapshot current);
        bool HasComparableTopology(IDisplaySnapshot other);
        bool IsSlowerThan(IDisplaySnapshot other);
        bool Apply();
    }

    internal interface IMonitorReturnWatch : IDisposable
    {
        bool IsListening { get; }

        bool WaitRemoved(int timeoutMs);
        bool WaitArrived(int timeoutMs);
    }

    internal interface IVrrClock
    {
        long TickCount64 { get; }

        void Sleep(int milliseconds);
    }

    public abstract class VrrRecoveryBackend
    {
        private static readonly Logger _logger = LoggerHelper.GetLogger();

        private const int ModesetWaitMs = 1500;
        private const int RemovalWaitMs = 500;
        private const int ReturnTimeoutMs = 4000;
        private const int ReturnSettleMs = 600;
        private const int RateWatchMs = 2500;
        private protected const int PollWaitMs = 50;

        private protected readonly Func<IDisplaySnapshot> _querySnapshot;
        private protected readonly Func<IDisplaySnapshot, IMonitorReturnWatch> _createWatch;
        private protected readonly IVrrClock _clock;

        private protected VrrRecoveryBackend(Func<IDisplaySnapshot> querySnapshot, Func<IDisplaySnapshot, IMonitorReturnWatch> createWatch, IVrrClock clock)
        {
            _querySnapshot = querySnapshot ?? throw new ArgumentNullException(nameof(querySnapshot));
            _createWatch = createWatch ?? (s => new MonitorReturnWatch(s));
            _clock = clock ?? SystemVrrClock.Instance;
        }

        #region Display Recovery

        private protected bool WaitForReturn(IMonitorReturnWatch watch, ref IDisplaySnapshot expected, ref RecoveryWriteGate recovery, ref long? returnStart)
        {
            if (recovery == null)
            {
                if (!returnStart.HasValue)
                {
                    if (watch != null && watch.IsListening && watch.WaitRemoved(RemovalWaitMs))
                    {
                        returnStart = _clock.TickCount64;
                        watch.WaitArrived(ReturnTimeoutMs);
                    }
                    else
                    {
                        _clock.Sleep(ModesetWaitMs);
                    }
                }

                if (returnStart.HasValue)
                {
                    // A failed query must not restart the wait
                    if (_clock.TickCount64 - returnStart.Value > ReturnTimeoutMs)
                    {
                        return false;
                    }

                    while (!expected.RecoveryTargetsPresent(_querySnapshot()))
                    {
                        if (_clock.TickCount64 - returnStart.Value >= ReturnTimeoutMs)
                        {
                            return false;
                        }

                        _clock.Sleep(PollWaitMs);
                    }

                    if (_clock.TickCount64 - returnStart.Value > ReturnTimeoutMs)
                    {
                        return false;
                    }
                }

                recovery = new RecoveryWriteGate(_clock);
            }
            _clock.Sleep(ReturnSettleMs);
            var settled = _querySnapshot();
            if (!recovery.AuthorizeDrs(ref expected, settled))
            {
                return false;
            }

            return true;
        }

        private static bool CanRecover(IDisplaySnapshot best, IDisplaySnapshot current)
        {
            return current != null && current.HasRecoveryTarget() && best.RecoveryTargetsPresent(current) &&
                   best.HasComparableTopology(current) &&
                   !(best.IsSlowerThan(current) && current.IsSlowerThan(best));
        }

        private protected sealed class RecoveryWriteGate(IVrrClock clock)
        {
            private readonly long _untilTick = clock.TickCount64 + RateWatchMs;

            internal bool IsExpired => clock.TickCount64 >= _untilTick;

            internal bool AuthorizeDrs(ref IDisplaySnapshot best, IDisplaySnapshot current, bool allowSlower = true) => TryKeepBestSnapshot(ref best, current, allowSlower && !IsExpired);

            internal bool AuthorizePersistence(ref IDisplaySnapshot best, Func<IDisplaySnapshot> query) => !IsExpired || AuthorizeDrs(ref best, query());

            internal bool TryRestore(IDisplaySnapshot best, IDisplaySnapshot current) => CanRecover(best, current) && !IsExpired && best.Apply();
        }

        private protected bool RedrawDisplays(ref IDisplaySnapshot best, RecoveryWriteGate recovery, bool resetHdmi = false)
        {
            var current = _querySnapshot();
            if (!TryKeepBestSnapshot(ref best, current, allowSlower: true))
            {
                return false;
            }

            if (!current.IsSlowerThan(best))
            {
                if (resetHdmi && current.HasNvidiaHdmiTarget())
                {
                    if (recovery.TryRestore(best, current))
                        _logger.Info("Displays redrawn to reset the HDMI link");
                    else
                        _logger.Warn("Displays could not be redrawn to reset the HDMI link; the screen may blink later");
                }

                return true;
            }

            if (!recovery.TryRestore(best, current))
            {
                return false;
            }

            return TryKeepBestSnapshot(ref best, _querySnapshot());
        }

        private protected bool KeepRefreshRate(ref IDisplaySnapshot best, RecoveryWriteGate recovery)
        {
            if (recovery.IsExpired)
            {
                return TryKeepBestSnapshot(ref best, _querySnapshot());
            }

            while (!recovery.IsExpired)
            {
                _clock.Sleep(PollWaitMs);
                var now = _querySnapshot();
                if (!TryKeepBestSnapshot(ref best, now, allowSlower: true))
                {
                    return false;
                }

                if (now.IsSlowerThan(best))
                {
                    if (recovery.IsExpired)
                    {
                        return false;
                    }

                    _clock.Sleep(ReturnSettleMs);

                    var settled = _querySnapshot();
                    if (!TryKeepBestSnapshot(ref best, settled, allowSlower: true))
                    {
                        return false;
                    }

                    if (!settled.IsSlowerThan(best))
                    {
                        continue;
                    }

                    if (!recovery.TryRestore(best, settled))
                    {
                        return false;
                    }

                    if (!TryKeepBestSnapshot(ref best, _querySnapshot()))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private protected static bool TryKeepBestSnapshot(ref IDisplaySnapshot best, IDisplaySnapshot current, bool allowSlower = false)
        {
            if (!CanRecover(best, current) || (!allowSlower && current.IsSlowerThan(best)))
            {
                return false;
            }

            if (best.IsSlowerThan(current))
                best = current;

            return true;
        }

        private protected sealed class SystemVrrClock : IVrrClock
        {
            internal static readonly SystemVrrClock Instance = new();

            public long TickCount64 => Environment.TickCount64;

            public void Sleep(int milliseconds) => Thread.Sleep(milliseconds);
        }

        #endregion

        #region Display Snapshot

        internal sealed class DisplaySnapshot : IDisplaySnapshot
        {
            // DISPLAYCONFIG_VIDEO_SIGNAL_INFO packs a 16-bit standard, a 6-bit refresh divider, and 10 reserved bits
            private const uint VideoStandardMask = 0x0000FFFFu;
            private const uint VideoStandardReservedMask = 0xFFC00000u;

            private readonly DisplayConfigPathInfo[] _paths;
            private readonly DisplayConfigModeInfo[] _modes;
            private readonly bool?[] _isVendor;
            private readonly string[] _monitorPaths;
            private readonly Func<DisplayConfigPathInfo[], DisplayConfigModeInfo[], bool> _applyConfig;

            private DisplaySnapshot(
                DisplayConfigPathInfo[] paths,
                DisplayConfigModeInfo[] modes,
                bool?[] isVendor,
                string[] monitorPaths,
                Func<DisplayConfigPathInfo[], DisplayConfigModeInfo[], bool> applyConfig)
            {
                _paths = paths;
                _modes = modes;
                _isVendor = isVendor;
                _monitorPaths = monitorPaths;
                _applyConfig = applyConfig;
            }

            internal static DisplaySnapshot Create(
                DisplayConfigPathInfo[] paths,
                DisplayConfigModeInfo[] modes,
                Func<LUID, bool?> isNvidiaAdapter = null,
                Func<DisplayConfigPathInfo, string> getMonitorPath = null,
                Func<DisplayConfigPathInfo[], DisplayConfigModeInfo[], bool> applyConfig = null)
            {
                ArgumentNullException.ThrowIfNull(paths);
                ArgumentNullException.ThrowIfNull(modes);

                var isNvidiaCheck = isNvidiaAdapter ?? IsNvidiaAdapter;
                var monitorLookup = getMonitorPath ?? GetMonitorPath;
                var isVendor = new bool?[paths.Length];
                var monitorPaths = new string[paths.Length];

                for (int i = 0; i < paths.Length; i++)
                {
                    isVendor[i] = isNvidiaCheck(paths[i].targetInfo.adapterId);
                    monitorPaths[i] = monitorLookup(paths[i]);
                }

                return new DisplaySnapshot(paths, modes, isVendor, monitorPaths, applyConfig ?? ((p, m) => ApplyDisplayConfig(p, m, SetDisplayConfig)));
            }

            internal delegate int SetDisplayConfigDelegate(
                uint pathCount,
                DisplayConfigPathInfo[] paths,
                uint modeCount,
                DisplayConfigModeInfo[] modes,
                SetDisplayConfigFlags flags);

            public static IDisplaySnapshot Query() => QueryCore(GetDisplayConfigBufferSizes, QueryDisplayConfig, SetDisplayConfig, IsNvidiaAdapter, GetMonitorPath, OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000));

            internal static IDisplaySnapshot QueryCore(
                GetDisplayConfigBufferSizesDelegate getSizes,
                QueryDisplayConfigDelegate query,
                SetDisplayConfigDelegate apply,
                Func<LUID, bool?> isNvidiaAdapter,
                Func<DisplayConfigPathInfo, string> getMonitorPath,
                bool virtualRefreshRateAware)
            {
                var queryFlags = QueryDisplayConfigFlags.OnlyActivePaths | QueryDisplayConfigFlags.VirtualModeAware;
                if (virtualRefreshRateAware)
                    queryFlags |= QueryDisplayConfigFlags.VirtualRefreshRateAware;

                for (int attempt = 0; attempt < 3; attempt++)
                {
                    if (getSizes(queryFlags, out uint pathCount, out uint modeCount) != ErrorSuccess)
                    {
                        return null;
                    }

                    var paths = new DisplayConfigPathInfo[pathCount];
                    var modes = new DisplayConfigModeInfo[modeCount];
                    int rc = query(queryFlags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                    if (rc == ErrorInsufficientBuffer) continue;
                    if (rc != ErrorSuccess)
                    {
                        return null;
                    }

                    return Create(
                        paths[..(int)pathCount],
                        modes[..(int)modeCount],
                        isNvidiaAdapter,
                        getMonitorPath,
                        (p, m) => ApplyDisplayConfig(p, m, apply, virtualRefreshRateAware));
                }

                return null;
            }

            public bool Apply() => _paths.Length > 0 && _applyConfig(_paths, _modes);

            private static bool ApplyDisplayConfig(
                DisplayConfigPathInfo[] paths,
                DisplayConfigModeInfo[] modes,
                SetDisplayConfigDelegate apply,
                bool virtualRefreshRateAware = false)
            {
                var flags = SetDisplayConfigFlags.Apply |
                            SetDisplayConfigFlags.UseSuppliedDisplayConfig |
                            SetDisplayConfigFlags.NoOptimization |
                            SetDisplayConfigFlags.VirtualModeAware;
                if (virtualRefreshRateAware)
                    flags |= SetDisplayConfigFlags.VirtualRefreshRateAware;

                return apply((uint)paths.Length, paths, (uint)modes.Length, modes, flags) == ErrorSuccess;
            }

            public bool HasNvidiaTarget() => _isVendor.Any(v => v == true);

            public bool HasNvidiaHdmiTarget() => _paths.Where((p, i) => _isVendor[i] == true && p.targetInfo.outputTechnology == DisplayConfigVideoOutputTechnology.Hdmi).Any();

            public IEnumerable<string> NvidiaMonitorPaths() => _monitorPaths.Where((p, i) => _isVendor[i] == true && !string.IsNullOrEmpty(p));

            public bool NvidiaTargetsPresent(IDisplaySnapshot current)
            {
                if (current is not DisplaySnapshot now)
                {
                    return false;
                }

                for (int i = 0; i < _paths.Length; i++)
                {
                    if (_isVendor[i] != true) continue;
                    int matchIndex = now.FindTargetIndex(_paths[i]);
                    if (matchIndex < 0 || now._isVendor[matchIndex] != true || !SameMonitorPath(_monitorPaths[i], now._monitorPaths[matchIndex]))
                    {
                        return false;
                    }
                }

                return true;
            }

            public bool HasComparableTopology(IDisplaySnapshot other) => other is DisplaySnapshot otherSnapshot && HasComparableTopologyCore(otherSnapshot);

            public bool IsSlowerThan(IDisplaySnapshot other)
            {
                if (other is not DisplaySnapshot otherSnapshot)
                {
                    return false;
                }

                for (int i = 0; i < _paths.Length; i++)
                {
                    if (_isVendor[i] != true) continue;

                    int matchIndex = otherSnapshot.FindTargetIndex(_paths[i]);
                    if (matchIndex < 0) continue;

                    var a = _paths[i].targetInfo.refreshRate;
                    var b = otherSnapshot._paths[matchIndex].targetInfo.refreshRate;
                    if (a.Denominator != 0 && b.Denominator != 0 && (ulong)a.Numerator * b.Denominator < (ulong)b.Numerator * a.Denominator)
                    {
                        return true;
                    }
                }

                return false;
            }

            private bool HasComparableTopologyCore(DisplaySnapshot other)
            {
                if (_paths.Length == 0 || _paths.Length != other._paths.Length)
                {
                    return false;
                }

                var matchedOther = new bool[other._paths.Length];
                for (int i = 0; i < _paths.Length; i++)
                {
                    var mine = _paths[i];
                    int matchIndex = other.FindTargetIndex(mine);
                    // The path array order also controls CCD path priority
                    if (matchIndex != i || matchedOther[matchIndex])
                    {
                        return false;
                    }

                    matchedOther[matchIndex] = true;
                    var match = other._paths[matchIndex];
                    if (!_isVendor[i].HasValue ||
                        _isVendor[i] != other._isVendor[matchIndex] ||
                        !SameMonitorPath(_monitorPaths[i], other._monitorPaths[matchIndex]))
                    {
                        return false;
                    }

                    if (mine.sourceInfo.adapterId.LowPart != match.sourceInfo.adapterId.LowPart ||
                        mine.sourceInfo.adapterId.HighPart != match.sourceInfo.adapterId.HighPart ||
                        mine.sourceInfo.id != match.sourceInfo.id ||
                        (mine.flags & (uint)DisplayConfigPathInfoFlags.Active) == 0 ||
                        (mine.flags & ~(uint)DisplayConfigPathInfoFlags.ValidFlags) != 0 ||
                        mine.flags != match.flags ||
                        !Enum.IsDefined(mine.targetInfo.outputTechnology) ||
                        mine.targetInfo.outputTechnology != match.targetInfo.outputTechnology ||
                        mine.targetInfo.rotation is < (uint)DisplayConfigRotation.Identity or > (uint)DisplayConfigRotation.Rotate270 ||
                        mine.targetInfo.rotation != match.targetInfo.rotation ||
                        mine.targetInfo.scaling is not (>= 1 and <= 5 or 128) ||
                        mine.targetInfo.scaling != match.targetInfo.scaling ||
                        mine.targetInfo.scanLineOrdering > 3 ||
                        mine.targetInfo.scanLineOrdering != match.targetInfo.scanLineOrdering ||
                        !mine.targetInfo.targetAvailable || !match.targetInfo.targetAvailable ||
                        (mine.sourceInfo.statusFlags & ~0x1u) != 0 ||
                        (mine.targetInfo.statusFlags & ~0x3Fu) != 0 ||
                        mine.sourceInfo.statusFlags != match.sourceInfo.statusFlags ||
                        mine.targetInfo.statusFlags != match.targetInfo.statusFlags)
                    {
                        return false;
                    }

                    if ((mine.flags & (uint)DisplayConfigPathInfoFlags.SupportVirtualMode) != 0)
                    {
                        uint myDesktopIdx = mine.targetInfo.modeInfoIdx & 0xFFFFu;
                        uint matchDesktopIdx = match.targetInfo.modeInfoIdx & 0xFFFFu;
                        if ((mine.sourceInfo.modeInfoIdx & 0xFFFFu) != (match.sourceInfo.modeInfoIdx & 0xFFFFu) || myDesktopIdx != matchDesktopIdx)
                        {
                            return false;
                        }

                        if (myDesktopIdx != DisplayconfigPathSourceModeIdxInvalid &&
                            (!TryGetDesktopImageMode(myDesktopIdx, out var myDesktop) ||
                             !other.TryGetDesktopImageMode(matchDesktopIdx, out var matchDesktop) ||
                             myDesktop.id != matchDesktop.id ||
                             !SameAdapter(myDesktop.adapterId, matchDesktop.adapterId) ||
                             !SameDesktopImage(myDesktop.modeInfo.desktopImageInfo, matchDesktop.modeInfo.desktopImageInfo)))
                        {
                            return false;
                        }
                    }

                    if (!ValidRate(mine.targetInfo.refreshRate) || !ValidRate(match.targetInfo.refreshRate))
                    {
                        return false;
                    }

                    bool sameRate = SameRefreshRate(mine.targetInfo.refreshRate, match.targetInfo.refreshRate);
                    if (_isVendor[i] != true && !sameRate)
                    {
                        return false;
                    }

                    if (!TryGetSourceMode(mine, out var mySource) || !other.TryGetSourceMode(match, out var matchSource))
                    {
                        return false;
                    }

                    if (mySource.width == 0 || mySource.height == 0 ||
                        mySource.pixelFormat is < 1 or > 5 ||
                        mySource.width != matchSource.width ||
                        mySource.height != matchSource.height ||
                        mySource.pixelFormat != matchSource.pixelFormat ||
                        mySource.position.x != matchSource.position.x ||
                        mySource.position.y != matchSource.position.y)
                    {
                        return false;
                    }

                    if (!TryGetTargetMode(mine, out var myTarget) || !other.TryGetTargetMode(match, out var matchTarget))
                    {
                        return false;
                    }

                    var mySignal = myTarget.targetVideoSignalInfo;
                    var matchSignal = matchTarget.targetVideoSignalInfo;
                    if (!ValidRate(mySignal.hSyncFreq) || !ValidRate(matchSignal.hSyncFreq) ||
                        !ValidRate(mySignal.vSyncFreq) || !ValidRate(matchSignal.vSyncFreq) ||
                        mySignal.activeSize.cx == 0 || mySignal.activeSize.cy == 0 ||
                        mySignal.pixelRate == 0 || matchSignal.pixelRate == 0 ||
                        mySignal.totalSize.cx < mySignal.activeSize.cx ||
                        mySignal.totalSize.cy < mySignal.activeSize.cy ||
                        matchSignal.totalSize.cx < matchSignal.activeSize.cx ||
                        matchSignal.totalSize.cy < matchSignal.activeSize.cy ||
                        mySignal.activeSize.cx != matchSignal.activeSize.cx ||
                        mySignal.activeSize.cy != matchSignal.activeSize.cy ||
                        !ValidVideoStandard(mySignal.videoStandard) || !ValidVideoStandard(matchSignal.videoStandard) ||
                        mySignal.scanLineOrdering > 3 ||
                        mySignal.scanLineOrdering != matchSignal.scanLineOrdering)
                    {
                        return false;
                    }

                    if (_isVendor[i] != true || sameRate)
                    {
                        if (mySignal.totalSize.cx != matchSignal.totalSize.cx ||
                            mySignal.totalSize.cy != matchSignal.totalSize.cy ||
                            mySignal.videoStandard != matchSignal.videoStandard ||
                            mySignal.pixelRate != matchSignal.pixelRate ||
                            !SameRefreshRate(mySignal.hSyncFreq, matchSignal.hSyncFreq) ||
                            !SameRefreshRate(mySignal.vSyncFreq, matchSignal.vSyncFreq))
                        {
                            return false;
                        }
                    }
                }

                return true;
            }

            private int FindTargetIndex(DisplayConfigPathInfo target)
            {
                for (int i = 0; i < _paths.Length; i++)
                {
                    if (SameTarget(target, _paths[i]))
                    {
                        return i;
                    }
                }

                return -1;
            }

            private bool TryGetSourceMode(DisplayConfigPathInfo path, out DisplayConfigSourceMode sourceMode)
            {
                sourceMode = default;
                bool virtualMode = (path.flags & (uint)DisplayConfigPathInfoFlags.SupportVirtualMode) != 0;
                uint idx = virtualMode ? (path.sourceInfo.modeInfoIdx >> 16) & 0xFFFFu : path.sourceInfo.modeInfoIdx;
                uint invalidIdx = virtualMode ? DisplayconfigPathSourceModeIdxInvalid : DisplayconfigPathModeIdxInvalid;
                if (idx == invalidIdx || idx >= (uint)_modes.Length)
                {
                    return false;
                }

                var entry = _modes[idx];
                if (entry.infoType != DisplayConfigModeInfoType.Source ||
                    entry.id != path.sourceInfo.id ||
                    !SameAdapter(entry.adapterId, path.sourceInfo.adapterId))
                {
                    return false;
                }

                sourceMode = entry.modeInfo.sourceMode;
                return true;
            }

            private bool TryGetTargetMode(DisplayConfigPathInfo path, out DisplayConfigTargetMode targetMode)
            {
                targetMode = default;
                bool virtualMode = (path.flags & (uint)DisplayConfigPathInfoFlags.SupportVirtualMode) != 0;
                uint idx = virtualMode ? (path.targetInfo.modeInfoIdx >> 16) & 0xFFFFu : path.targetInfo.modeInfoIdx;
                uint invalidIdx = virtualMode ? DisplayconfigPathSourceModeIdxInvalid : DisplayconfigPathModeIdxInvalid;
                if (idx == invalidIdx || idx >= (uint)_modes.Length)
                {
                    return false;
                }

                var entry = _modes[idx];
                if (entry.infoType != DisplayConfigModeInfoType.Target ||
                    entry.id != path.targetInfo.id ||
                    !SameAdapter(entry.adapterId, path.targetInfo.adapterId))
                {
                    return false;
                }

                targetMode = entry.modeInfo.targetMode;
                return true;
            }

            private bool TryGetDesktopImageMode(uint idx, out DisplayConfigModeInfo desktopImage)
            {
                desktopImage = default;
                if (idx == DisplayconfigPathSourceModeIdxInvalid || idx >= (uint)_modes.Length)
                {
                    return false;
                }

                var entry = _modes[idx];
                if (entry.infoType != DisplayConfigModeInfoType.DesktopImage)
                {
                    return false;
                }

                var image = entry.modeInfo.desktopImageInfo;
                if (image.PathSourceSize.x <= 0 || image.PathSourceSize.y <= 0 ||
                    image.DesktopImageRegion.right <= image.DesktopImageRegion.left ||
                    image.DesktopImageRegion.bottom <= image.DesktopImageRegion.top ||
                    image.DesktopImageClip.right < image.DesktopImageClip.left ||
                    image.DesktopImageClip.bottom < image.DesktopImageClip.top)
                {
                    return false;
                }

                desktopImage = entry;
                return true;
            }

            private static bool SameDesktopImage(DisplayConfigDesktopImageInfo a, DisplayConfigDesktopImageInfo b)
            {
                return a.PathSourceSize.x == b.PathSourceSize.x &&
                       a.PathSourceSize.y == b.PathSourceSize.y &&
                       SameRect(a.DesktopImageRegion, b.DesktopImageRegion) &&
                       SameRect(a.DesktopImageClip, b.DesktopImageClip);
            }

            private static bool SameRect(RECTL a, RECTL b) => a.left == b.left && a.top == b.top && a.right == b.right && a.bottom == b.bottom;

            private static bool SameMonitorPath(string a, string b) => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

            private static bool SameAdapter(LUID a, LUID b) => a.LowPart == b.LowPart && a.HighPart == b.HighPart;

            private static bool ValidVideoStandard(uint packed) => (packed & VideoStandardReservedMask) == 0 && (packed & VideoStandardMask) is <= 31 or 255;

            private static bool ValidRate(DisplayConfigRational rate) => rate.Numerator != 0 && rate.Denominator != 0;

            private static bool SameRefreshRate(DisplayConfigRational a, DisplayConfigRational b) => a.Denominator != 0 && b.Denominator != 0 && (ulong)a.Numerator * b.Denominator == (ulong)b.Numerator * a.Denominator;

            private static bool SameTarget(DisplayConfigPathInfo a, DisplayConfigPathInfo b)
            {
                return a.targetInfo.id == b.targetInfo.id &&
                       a.targetInfo.adapterId.LowPart == b.targetInfo.adapterId.LowPart &&
                       a.targetInfo.adapterId.HighPart == b.targetInfo.adapterId.HighPart;
            }

            internal static bool? IsNvidiaAdapter(LUID adapterId) => IsVendorAdapter(adapterId, "ven_10de");

            internal static IDisplaySnapshot QueryForVendor(string vendor)
            {
                return QueryCore(
                    GetDisplayConfigBufferSizes,
                    QueryDisplayConfig,
                    SetDisplayConfig,
                    id => IsVendorAdapter(id, vendor),
                    GetMonitorPath,
                    OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000));
            }

            private static bool? IsVendorAdapter(LUID adapterId, string vendor)
            {
                var adapter = new DisplayConfigAdapterName();
                adapter.header.type = DisplayConfigDeviceInfoType.GetAdapterName;
                adapter.header.size = (uint)Marshal.SizeOf<DisplayConfigAdapterName>();
                adapter.header.adapterId = adapterId;
                if (DisplayConfigGetDeviceInfo(ref adapter) != ErrorSuccess || string.IsNullOrWhiteSpace(adapter.adapterDevicePath))
                {
                    return null;
                }

                return adapter.adapterDevicePath.Contains(vendor, StringComparison.OrdinalIgnoreCase);
            }

            private static string GetMonitorPath(DisplayConfigPathInfo path)
            {
                var target = new DisplayConfigTargetDeviceName();
                target.header.type = DisplayConfigDeviceInfoType.GetTargetName;
                target.header.size = (uint)Marshal.SizeOf<DisplayConfigTargetDeviceName>();
                target.header.adapterId = path.targetInfo.adapterId;
                target.header.id = path.targetInfo.id;
                return DisplayConfigGetDeviceInfo(ref target) == ErrorSuccess ? target.monitorDevicePath : null;
            }
        }

        #endregion

        #region Monitor Return Watch

        internal sealed class MonitorReturnWatch : IMonitorReturnWatch
        {
            private static readonly object _watchLock = new();
            private static readonly Dictionary<IntPtr, MonitorReturnWatch> _activeWatches = [];
            private static readonly CmNotifyCallback _callback = OnNotify;
            private static long _nextContext;

            private readonly HashSet<string> _monitors;
            private readonly ManualResetEventSlim _removed = new();
            private readonly ManualResetEventSlim _arrived = new();
            private readonly Func<IntPtr, uint> _unregister;
            private readonly IntPtr _context;
            private IntPtr _notification;
            private bool _disposed;

            public bool IsListening => _notification != IntPtr.Zero;

            internal delegate uint RegisterDelegate(ref CmNotifyFilter filter, IntPtr context, CmNotifyCallback callback, out IntPtr notification);

            public MonitorReturnWatch(IDisplaySnapshot snapshot) : this(snapshot, CM_Register_Notification, CM_Unregister_Notification) { }

            internal MonitorReturnWatch(IDisplaySnapshot snapshot, RegisterDelegate register, Func<IntPtr, uint> unregister)
            {
                _unregister = unregister;
                _monitors = new HashSet<string>(snapshot.RecoveryMonitorPaths(), StringComparer.OrdinalIgnoreCase);
                if (_monitors.Count == 0) return;

                lock (_watchLock)
                {
                    _context = new IntPtr(checked(++_nextContext));
                    _activeWatches.Add(_context, this);
                }

                var filter = new CmNotifyFilter
                {
                    cbSize = (uint)Marshal.SizeOf<CmNotifyFilter>(),
                    filterType = CmNotifyFilterTypeDeviceInterface,
                    classGuid = MonitorInterface
                };
                bool registered = false;
                try
                {
                    registered = register(ref filter, _context, _callback, out _notification) == CrSuccess && _notification != IntPtr.Zero;
                }
                finally
                {
                    if (!registered)
                    {
                        lock (_watchLock)
                            _activeWatches.Remove(_context);

                        _notification = IntPtr.Zero;
                    }
                }
            }

            public bool WaitRemoved(int timeoutMs) => _notification != IntPtr.Zero && _removed.Wait(timeoutMs);

            public bool WaitArrived(int timeoutMs) => _arrived.Wait(timeoutMs);

            private static uint OnNotify(IntPtr notification, IntPtr context, uint action, IntPtr eventData, uint eventDataSize)
            {
                lock (_watchLock)
                {
                    if (!_activeWatches.TryGetValue(context, out var watch) ||
                        eventData == IntPtr.Zero ||
                        eventDataSize <= EventSymbolicLinkOffset ||
                        (action != CmNotifyActionDeviceInterfaceRemoval && action != CmNotifyActionDeviceInterfaceArrival))
                    {
                        return CrSuccess;
                    }

                    uint bytes = eventDataSize - EventSymbolicLinkOffset;
                    if (bytes % sizeof(char) != 0)
                    {
                        return CrSuccess;
                    }

                    string link = Marshal.PtrToStringUni(eventData + EventSymbolicLinkOffset, (int)(bytes / sizeof(char)));
                    int end = link.IndexOf('\0');
                    if (end < 0 || !watch._monitors.Contains(link[..end]))
                    {
                        return CrSuccess;
                    }

                    if (action == CmNotifyActionDeviceInterfaceRemoval)
                        watch._removed.Set();
                    else
                        watch._arrived.Set();
                }

                return CrSuccess;
            }

            public void Dispose()
            {
                lock (_watchLock)
                {
                    if (_disposed) return;
                    _disposed = true;
                    // A failed unregister must not leave a callback targeting disposed events
                    _activeWatches.Remove(_context);
                }

                try
                {
                    if (_notification != IntPtr.Zero)
                    {
                        uint status = _unregister(_notification);
                        if (status != CrSuccess)
                            _logger.Warn($"Monitor notification unregister failed ({status})");
                    }
                }
                finally
                {
                    _notification = IntPtr.Zero;
                    _removed.Dispose();
                    _arrived.Dispose();
                }
            }
        }

        #endregion
    }
}
