using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace DisplayProfileManager.Vrr.Amd
{
    internal enum AmdModuleStatus
    {
        Success = 0,
        Unavailable = 1,
        Failed = 2,
        Ambiguous = 3
    }

    internal readonly record struct AmdDisplayIdentity(string Manufacturer, uint Product, uint Serial, string Name)
    {
        internal bool IsValid => Manufacturer is { Length: 3 } && Manufacturer.All(c => c is >= 'A' and <= 'Z') && Product <= ushort.MaxValue && !string.IsNullOrWhiteSpace(Name) && Name.Length < 128 && !Name.Any(char.IsControl);

        internal bool Matches(AmdDisplayIdentity other)
        {
            return Product == other.Product && Serial == other.Serial &&
                   string.Equals(Manufacturer, other.Manufacturer, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal readonly record struct AmdDisplayState(AmdDisplayIdentity Identity, int Supported, int Enabled)
    {
        internal bool IsValid => Identity.IsValid && Supported is >= -1 and <= 1 && Enabled is >= -1 and <= 1 && (Supported == 1 || Enabled == -1);
    }

    internal interface IAmdVrrModule
    {
        AmdModuleStatus List(out IReadOnlyList<AmdDisplayState> displays);
        AmdModuleStatus Set(AmdDisplayIdentity identity, bool enabled);
    }

    internal interface IAmdNativeLibrary
    {
        bool TryLoad(out IntPtr handle);
        T GetExport<T>(IntPtr handle, string name) where T : Delegate;
        void Free(IntPtr handle);
    }

    internal sealed class AmdNativeLibrary : IAmdNativeLibrary
    {
        public bool TryLoad(out IntPtr handle) => NativeLibrary.TryLoad(Path.Combine(AppContext.BaseDirectory, "AmdVrr.dll"), out handle);

        public T GetExport<T>(IntPtr handle, string name) where T : Delegate => NativeLibrary.TryGetExport(handle, name, out var address) ? Marshal.GetDelegateForFunctionPointer<T>(address) : null;

        public void Free(IntPtr handle) => NativeLibrary.Free(handle);
    }

    internal sealed class AmdVrrModule(IAmdNativeLibrary library) : IAmdVrrModule
    {
        internal AmdVrrModule() : this(new AmdNativeLibrary()) { }

        private const uint AbiVersion = 1;
        private const int MaxDisplays = 64;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct NativeIdentity
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 4)]
            public string Manufacturer;
            public uint Product;
            public uint Serial;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Name;

            public readonly AmdDisplayIdentity ToIdentity() => new(Manufacturer, Product, Serial, Name);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct NativeState
        {
            public NativeIdentity Identity;
            public int Supported;
            public int Enabled;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int VersionExport(out uint version);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int ListExport([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] NativeState[] rows, uint capacity, out uint count);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int SetExport(in NativeIdentity identity, int enabled);

        private static AmdModuleStatus DecodeStatus(int status) => status is >= 0 and <= 3 ? (AmdModuleStatus)status : AmdModuleStatus.Failed;

        private AmdModuleStatus Invoke(Func<ListExport, SetExport, AmdModuleStatus> action)
        {
            IntPtr handle = IntPtr.Zero;
            try
            {
                if (!library.TryLoad(out handle))
                {
                    return AmdModuleStatus.Unavailable;
                }

                var version = library.GetExport<VersionExport>(handle, "AmdVrr_AbiVersion");
                if (version == null || version(out uint actual) != 0 || actual != AbiVersion)
                {
                    return AmdModuleStatus.Unavailable;
                }

                var list = library.GetExport<ListExport>(handle, "AmdVrr_List");
                var set = library.GetExport<SetExport>(handle, "AmdVrr_Set");
                return list == null || set == null ? AmdModuleStatus.Unavailable : action(list, set);
            }
            catch (Exception ex) when (ex is BadImageFormatException or DllNotFoundException or EntryPointNotFoundException)
            {
                return AmdModuleStatus.Unavailable;
            }
            catch (Exception)
            {
                return AmdModuleStatus.Failed;
            }
            finally
            {
                if (handle != IntPtr.Zero)
                    library.Free(handle);
            }
        }

        public AmdModuleStatus List(out IReadOnlyList<AmdDisplayState> displays)
        {
            IReadOnlyList<AmdDisplayState> captured = [];
            var status = Invoke((list, _) =>
            {
                var rows = new NativeState[MaxDisplays];
                var result = DecodeStatus(list(rows, MaxDisplays, out uint count));
                if (result != AmdModuleStatus.Success)
                {
                    return result;
                }
                if (count > MaxDisplays)
                {
                    return AmdModuleStatus.Failed;
                }

                var values = rows.Take((int)count).Select(row => new AmdDisplayState(row.Identity.ToIdentity(), row.Supported, row.Enabled)).ToArray();
                if (values.Any(row => !row.IsValid))
                {
                    return AmdModuleStatus.Failed;
                }

                captured = values;
                return AmdModuleStatus.Success;
            });
            displays = captured;
            return status;
        }

        public AmdModuleStatus Set(AmdDisplayIdentity identity, bool enabled)
        {
            if (!identity.IsValid)
            {
                return AmdModuleStatus.Failed;
            }

            return Invoke((_, set) =>
            {
                var native = new NativeIdentity
                {
                    Manufacturer = identity.Manufacturer,
                    Product = identity.Product,
                    Serial = identity.Serial,
                    Name = identity.Name
                };
                return DecodeStatus(set(in native, enabled ? 1 : 0));
            });
        }
    }
}
