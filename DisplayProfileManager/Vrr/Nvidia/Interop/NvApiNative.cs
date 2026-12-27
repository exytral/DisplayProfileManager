using System;
using System.Runtime.InteropServices;
using System.Text;

namespace DisplayProfileManager.Vrr.Nvidia.Interop
{
    internal static class NvApiNative
    {
        #region Function Pointers

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr QueryInterfaceDelegate(uint id);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int InitializeDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int UnloadDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int CreateSessionDelegate(out IntPtr session);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int SessionDelegate(IntPtr session);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int GetBaseProfileDelegate(IntPtr session, out IntPtr profile);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int GetSettingDelegate(IntPtr session, IntPtr profile, uint settingId, [In, Out] byte[] setting);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int SetSettingDelegate(IntPtr session, IntPtr profile, [In] byte[] setting);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int FindProfileByNameDelegate(IntPtr session, [In] byte[] profileName, out IntPtr profile);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int CreateProfileDelegate(IntPtr session, [In] byte[] profileInfo, out IntPtr profile);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int GetApplicationInfoDelegate(IntPtr session, IntPtr profile, [In] byte[] appName, [In, Out] byte[] application);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int CreateApplicationDelegate(IntPtr session, IntPtr profile, [In] byte[] application);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int EnumPhysicalGpusDelegate([Out] IntPtr[] handles, out uint count);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int GetConnectedDisplayIdsDelegate(IntPtr gpu, [In, Out] byte[] displayIds, ref uint count, uint flags);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int GetVrrInfoDelegate(uint displayId, [In, Out] byte[] info);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int GetDisplayIdByDisplayNameDelegate([MarshalAs(UnmanagedType.LPStr)] string displayName, out uint displayId);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int GetMonitorCapabilitiesDelegate(uint displayId, [In, Out] byte[] capabilities);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int GetAdaptiveSyncDataDelegate(uint displayId, [In, Out] byte[] data);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int SetAdaptiveSyncDataDelegate(uint displayId, [In] byte[] data);

        #endregion

        #region Constants

        internal const int NvapiOk = 0;
        internal const int NvapiNvidiaDeviceNotFound = -6;
        internal const int NvapiSettingNotFound = -160;
        internal const int NvapiProfileNotFound = -163;
        internal const int NvapiExecutableNotFound = -166;
        internal const int NvapiExecutableAlreadyInUse = -167;

        private const uint InitializeId = 0x0150E828;
        private const uint UnloadId = 0xD22BDD7E;
        private const uint CreateSessionId = 0x0694D52E;
        private const uint DestroySessionId = 0xDAD9CFF8;
        private const uint LoadSettingsId = 0x375DBD6B;
        private const uint SaveSettingsId = 0xFCBC7E14;
        private const uint GetBaseProfileId = 0xDA8466A0;
        private const uint GetSettingId = 0x73BF8338;
        private const uint SetSettingId = 0x577DD202;
        private const uint FindProfileByNameId = 0x7E4A9A0B;
        private const uint CreateProfileId = 0xCC176068;
        private const uint GetApplicationInfoId = 0xED1F8C69;
        private const uint CreateApplicationId = 0x4347A9DE;
        private const uint EnumPhysicalGpusId = 0xE5AC921F;
        private const uint GetConnectedDisplayIdsId = 0x0078DBA2;
        private const uint GetVrrInfoId = 0xDF8FDA57;
        private const uint GetDisplayIdByDisplayNameId = 0xAE457190;
        private const uint GetMonitorCapabilitiesId = 0x3B05C7E1;
        private const uint GetAdaptiveSyncDataId = 0xB73D1EE9;
        private const uint SetAdaptiveSyncDataId = 0x3EEBBA1D;

        internal const int UnicodeStringChars = 2048;
        internal const int UnicodeStringBytes = UnicodeStringChars * 2;

        // NVDRS_SETTING_V1: version, settingName[2048 wchar], id, type, location, two flags, then two 4100-byte value unions
        internal const int SettingSize = 12320;
        internal const uint SettingVersion = SettingSize | (1u << 16);
        internal const int SettingIdOffset = 4100;
        internal const int SettingTypeOffset = 4104;
        internal const int SettingLocationOffset = 4108;
        internal const int CurrentValueOffset = 8220;
        internal const uint DwordType = 0;
        internal const uint CurrentProfileLocation = 0;

        // NVDRS_PROFILE_V1: version, profileName[2048 wchar], gpuSupport, isPredefined, numOfApps, numOfSettings
        internal const int ProfileSize = 4116;
        internal const uint ProfileVersion = ProfileSize | (1u << 16);
        internal const int ProfileNameOffset = 4;

        // NVDRS_APPLICATION_V4: version, isPredefined, appName, userFriendlyName, launcher, fileInFolder, flags, commandLine
        internal const int ApplicationSize = 20492;
        internal const uint ApplicationVersion = ApplicationSize | (4u << 16);
        internal const int AppNameOffset = 8;
        internal const int UserFriendlyNameOffset = 4104;

        internal const int MaxPhysicalGpus = 64;
        internal const int MaxDisplays = 128;

        // NV_GPU_DISPLAYIDS version 3: version, connector type, display id, one flag word
        internal const int DisplayIdsEntrySize = 16;
        internal const uint DisplayIdsVersion = DisplayIdsEntrySize | (3u << 16);
        internal const int DisplayIdOffset = 8;

        // NV_GET_VRR_INFO_V1: version, one bitfield word (bit 1 = bIsVRRPossible), four reserved words
        internal const int VrrInfoSize = 24;
        internal const uint VrrInfoVersion = VrrInfoSize | (1u << 16);
        internal const int VrrFlagsOffset = 4;
        internal const uint VrrPossibleBit = 1u << 1;

        // NV_MONITOR_CAPABILITIES_V1: version, size, infoType, connectorType, bIsValidInfo (1 byte), 49-byte union, 2-byte pad
        internal const int MonitorCapabilitiesSize = 68;
        internal const uint MonitorCapabilitiesVersion = MonitorCapabilitiesSize | (1u << 16);
        internal const int MonitorCapabilitiesSizeOffset = 4;
        internal const int MonitorCapabilitiesInfoTypeOffset = 8;
        internal const uint MonitorCapabilitiesTypeGeneric = 0x1002;
        internal const int MonitorCapabilitiesValidOffset = 16;
        internal const int MonitorCapabilitiesGenericOffset = 17;

        // NV_GET_ADAPTIVE_SYNC_DATA / NV_SET_ADAPTIVE_SYNC_DATA: version, maxFrameInterval, flags, reserved1/flipCount, qword, reservedEx[4]
        internal const int AdaptiveSyncDataSize = 40;
        internal const uint GetAdaptiveSyncDataVersion = AdaptiveSyncDataSize | (1u << 16);
        internal const uint SetAdaptiveSyncDataVersion = AdaptiveSyncDataSize | (2u << 16);
        internal const int AdaptiveSyncMaxFrameIntervalOffset = 4;
        internal const int AdaptiveSyncFlagsOffset = 8;
        internal const int SetAdaptiveSyncMaxFrameIntervalNsOffset = 16;

        #endregion

        internal sealed class Api
        {
            public IntPtr ModuleHandle;
            public InitializeDelegate Initialize;
            public UnloadDelegate Unload;
            public CreateSessionDelegate CreateSession;
            public SessionDelegate DestroySession;
            public SessionDelegate LoadSettings;
            public SessionDelegate SaveSettings;
            public GetBaseProfileDelegate GetBaseProfile;
            public GetSettingDelegate GetSetting;
            public SetSettingDelegate SetSetting;
            public FindProfileByNameDelegate FindProfileByName;
            public CreateProfileDelegate CreateProfile;
            public GetApplicationInfoDelegate GetApplicationInfo;
            public CreateApplicationDelegate CreateApplication;
            public EnumPhysicalGpusDelegate EnumPhysicalGpus;
            public GetConnectedDisplayIdsDelegate GetConnectedDisplayIds;
            public GetVrrInfoDelegate GetVrrInfo;
            public GetDisplayIdByDisplayNameDelegate GetDisplayIdByDisplayName;
            public GetMonitorCapabilitiesDelegate GetMonitorCapabilities;
            public GetAdaptiveSyncDataDelegate GetAdaptiveSyncData;
            public SetAdaptiveSyncDataDelegate SetAdaptiveSyncData;
        }

        private static readonly Lazy<Api> _api = new(Load);

        internal static Api TryGetApi() => _api.Value;

        private static Api Load()
        {
            return TryLoadFromLibrary(
                library => NativeLibrary.TryLoad(library, typeof(NvApiNative).Assembly, DllImportSearchPath.System32, out IntPtr handle) ? handle : IntPtr.Zero,
                (handle, name) => NativeLibrary.TryGetExport(handle, name, out IntPtr address) ? address : IntPtr.Zero,
                NativeLibrary.Free,
                address =>
                {
                    var query = Marshal.GetDelegateForFunctionPointer<QueryInterfaceDelegate>(address);
                    return id => query(id);
                });
        }

        internal static Api TryLoadFromLibrary(
            Func<string, IntPtr> loadLibrary,
            Func<IntPtr, string, IntPtr> getExport,
            Action<IntPtr> freeLibrary,
            Func<IntPtr, Func<uint, IntPtr>> bindQueryInterface = null)
        {
            string library = Environment.Is64BitProcess ? "nvapi64.dll" : "nvapi.dll";
            IntPtr handle = loadLibrary(library);
            if (handle == IntPtr.Zero)
            {
                return null;
            }

            bool ownershipTransferred = false;
            try
            {
                IntPtr queryAddress = getExport(handle, "nvapi_QueryInterface");
                if (queryAddress == IntPtr.Zero)
                {
                    return null;
                }

                var query = bindQueryInterface != null
                    ? bindQueryInterface(queryAddress)
                    : id => Marshal.GetDelegateForFunctionPointer<QueryInterfaceDelegate>(queryAddress)(id);
                T Resolve<T>(uint id) where T : Delegate
                {
                    IntPtr address = query(id);
                    return address == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(address);
                }

                var api = new Api
                {
                    ModuleHandle = handle,
                    Initialize = Resolve<InitializeDelegate>(InitializeId),
                    Unload = Resolve<UnloadDelegate>(UnloadId),
                    CreateSession = Resolve<CreateSessionDelegate>(CreateSessionId),
                    DestroySession = Resolve<SessionDelegate>(DestroySessionId),
                    LoadSettings = Resolve<SessionDelegate>(LoadSettingsId),
                    SaveSettings = Resolve<SessionDelegate>(SaveSettingsId),
                    GetBaseProfile = Resolve<GetBaseProfileDelegate>(GetBaseProfileId),
                    GetSetting = Resolve<GetSettingDelegate>(GetSettingId),
                    SetSetting = Resolve<SetSettingDelegate>(SetSettingId),
                    FindProfileByName = Resolve<FindProfileByNameDelegate>(FindProfileByNameId),
                    CreateProfile = Resolve<CreateProfileDelegate>(CreateProfileId),
                    GetApplicationInfo = Resolve<GetApplicationInfoDelegate>(GetApplicationInfoId),
                    CreateApplication = Resolve<CreateApplicationDelegate>(CreateApplicationId),
                    EnumPhysicalGpus = Resolve<EnumPhysicalGpusDelegate>(EnumPhysicalGpusId),
                    GetConnectedDisplayIds = Resolve<GetConnectedDisplayIdsDelegate>(GetConnectedDisplayIdsId),
                    GetVrrInfo = Resolve<GetVrrInfoDelegate>(GetVrrInfoId),
                    GetDisplayIdByDisplayName = Resolve<GetDisplayIdByDisplayNameDelegate>(GetDisplayIdByDisplayNameId),
                    GetMonitorCapabilities = Resolve<GetMonitorCapabilitiesDelegate>(GetMonitorCapabilitiesId),
                    GetAdaptiveSyncData = Resolve<GetAdaptiveSyncDataDelegate>(GetAdaptiveSyncDataId),
                    SetAdaptiveSyncData = Resolve<SetAdaptiveSyncDataDelegate>(SetAdaptiveSyncDataId)
                };

                bool complete = api.Initialize != null && api.Unload != null && api.CreateSession != null && api.DestroySession != null &&
                                api.LoadSettings != null && api.SaveSettings != null && api.GetBaseProfile != null &&
                                api.GetSetting != null && api.SetSetting != null;
                if (!complete)
                {
                    return null;
                }

                ownershipTransferred = true;
                return api;
            }
            finally
            {
                if (!ownershipTransferred)
                {
                    freeLibrary(handle);
                }
            }
        }

        internal static byte[] CreateSetting(uint settingId = 0)
        {
            var buffer = new byte[SettingSize];
            BitConverter.TryWriteBytes(buffer.AsSpan(0), SettingVersion);
            BitConverter.TryWriteBytes(buffer.AsSpan(SettingIdOffset), settingId);
            return buffer;
        }

        internal static byte[] CreateDisplayIds(uint count)
        {
            var buffer = new byte[DisplayIdsEntrySize * count];
            for (int i = 0; i < count; i++)
                BitConverter.TryWriteBytes(buffer.AsSpan(i * DisplayIdsEntrySize), DisplayIdsVersion);
            return buffer;
        }

        internal static uint ReadDisplayId(byte[] displayIds, int index) => BitConverter.ToUInt32(displayIds, index * DisplayIdsEntrySize + DisplayIdOffset);

        internal static byte[] CreateVrrInfo()
        {
            var buffer = new byte[VrrInfoSize];
            BitConverter.TryWriteBytes(buffer.AsSpan(0), VrrInfoVersion);
            return buffer;
        }

        internal static bool IsVrrPossible(byte[] info) => (BitConverter.ToUInt32(info, VrrFlagsOffset) & VrrPossibleBit) != 0;

        internal static byte[] CreateDwordSetting(uint settingId, uint value)
        {
            var buffer = CreateSetting(settingId);
            BitConverter.TryWriteBytes(buffer.AsSpan(SettingTypeOffset), DwordType);
            BitConverter.TryWriteBytes(buffer.AsSpan(CurrentValueOffset), value);
            return buffer;
        }

        internal static uint ReadSettingType(byte[] setting) => BitConverter.ToUInt32(setting, SettingTypeOffset);

        internal static uint ReadSettingLocation(byte[] setting) => BitConverter.ToUInt32(setting, SettingLocationOffset);

        internal static uint ReadCurrentValue(byte[] setting) => BitConverter.ToUInt32(setting, CurrentValueOffset);

        internal static byte[] CreateUnicodeString(string text)
        {
            var buffer = new byte[UnicodeStringBytes];
            WriteUnicodeString(buffer, 0, text);
            return buffer;
        }

        internal static void WriteUnicodeString(byte[] buffer, int offset, string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            int charCount = Math.Min(text.Length, UnicodeStringChars - 1);
            Encoding.Unicode.GetBytes(text.AsSpan(0, charCount), buffer.AsSpan(offset, charCount * 2));
        }

        internal static byte[] CreateProfileInfo(string profileName)
        {
            var buffer = new byte[ProfileSize];
            BitConverter.TryWriteBytes(buffer.AsSpan(0), ProfileVersion);
            WriteUnicodeString(buffer, ProfileNameOffset, profileName);
            return buffer;
        }

        internal static byte[] CreateApplication(string appName = null, string userFriendlyName = null)
        {
            var buffer = new byte[ApplicationSize];
            BitConverter.TryWriteBytes(buffer.AsSpan(0), ApplicationVersion);
            WriteUnicodeString(buffer, AppNameOffset, appName);
            WriteUnicodeString(buffer, UserFriendlyNameOffset, userFriendlyName);
            return buffer;
        }

        internal static byte[] CreateMonitorCapabilitiesGeneric()
        {
            var buffer = new byte[MonitorCapabilitiesSize];
            BitConverter.TryWriteBytes(buffer.AsSpan(0), MonitorCapabilitiesVersion);
            BitConverter.TryWriteBytes(buffer.AsSpan(MonitorCapabilitiesSizeOffset), (ushort)MonitorCapabilitiesSize);
            BitConverter.TryWriteBytes(buffer.AsSpan(MonitorCapabilitiesInfoTypeOffset), MonitorCapabilitiesTypeGeneric);
            return buffer;
        }

        internal static bool IsMonitorCapabilitiesVrrSupported(byte[] capabilities) => (capabilities[MonitorCapabilitiesValidOffset] & 0x1) != 0 && (capabilities[MonitorCapabilitiesGenericOffset] & 0x1) != 0;

        internal static byte[] CreateGetAdaptiveSyncData()
        {
            var buffer = new byte[AdaptiveSyncDataSize];
            BitConverter.TryWriteBytes(buffer.AsSpan(0), GetAdaptiveSyncDataVersion);
            return buffer;
        }

        internal static uint ReadAdaptiveSyncMaxFrameInterval(byte[] data) => BitConverter.ToUInt32(data, AdaptiveSyncMaxFrameIntervalOffset);

        internal static bool ReadAdaptiveSyncDisabled(byte[] data) => (BitConverter.ToUInt32(data, AdaptiveSyncFlagsOffset) & 0x1u) != 0;

        internal static bool ReadAdaptiveSyncFrameSplittingDisabled(byte[] data) => (BitConverter.ToUInt32(data, AdaptiveSyncFlagsOffset) & 0x2u) != 0;

        internal static byte[] CreateSetAdaptiveSyncData(uint maxFrameInterval, bool disableAdaptiveSync, bool disableFrameSplitting)
        {
            var buffer = new byte[AdaptiveSyncDataSize];
            BitConverter.TryWriteBytes(buffer.AsSpan(0), SetAdaptiveSyncDataVersion);
            BitConverter.TryWriteBytes(buffer.AsSpan(AdaptiveSyncMaxFrameIntervalOffset), maxFrameInterval);
            uint flags = (disableAdaptiveSync ? 1u : 0u) | (disableFrameSplitting ? 2u : 0u);
            BitConverter.TryWriteBytes(buffer.AsSpan(AdaptiveSyncFlagsOffset), flags);
            BitConverter.TryWriteBytes(buffer.AsSpan(SetAdaptiveSyncMaxFrameIntervalNsOffset), (ulong)maxFrameInterval * 1000u);
            return buffer;
        }
    }
}
