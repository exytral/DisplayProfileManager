using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DisplayProfileManager.Application
{
    public static class AboutInfoProvider
    {
        public static string GetVersion()
        {
            var assembly = Assembly.GetExecutingAssembly();

            var fileVersion = FileVersionInfo.GetVersionInfo(assembly.Location).FileVersion;
            if (!string.IsNullOrEmpty(fileVersion))
            {
                return fileVersion;
            }

            return assembly.GetName().Version?.ToString() ?? "Error";
        }

        public static string GetInformationalVersion()
        {
            var assembly = Assembly.GetExecutingAssembly();
            var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

            if (string.IsNullOrEmpty(informationalVersion))
                informationalVersion = FileVersionInfo.GetVersionInfo(assembly.Location).ProductVersion;

            return informationalVersion ?? GetVersion();
        }

        public static string GetSettingsPath() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DisplayProfileManager", "Settings.json");

        public static class Libraries
        {
            public const string NewtonsoftName = "Newtonsoft.Json";
            public static readonly string NewtonsoftVersion = GetAssemblyVersion(NewtonsoftName);
            public const string NewtonsoftLicense = "MIT";
            public const string NewtonsoftUrl = "https://www.newtonsoft.com/json";
            public const string NewtonsoftDesc = "JSON serialization";

            public const string NLogName = "NLog";
            public static readonly string NLogVersion = GetAssemblyVersion(NLogName);
            public const string NLogLicense = "BSD-3-Clause";
            public const string NLogUrl = "https://nlog-project.org/";
            public const string NLogDesc = "Logging framework";

            public const string SystemManagementName = "System.Management";
            public static readonly string SystemManagementVersion = GetAssemblyVersion(SystemManagementName);
            public const string SystemManagementLicense = "MIT";
            public const string SystemManagementUrl = "https://github.com/dotnet/runtime";
            public const string SystemManagementDesc = "Windows system management";

            public const string AdlxName = "AMD ADLX SDK";
            public const string AdlxLicense = "MIT";
            public const string AdlxUrl = "https://github.com/GPUOpen-LibrariesAndSDKs/ADLX";
            public const string AdlxDesc = "FreeSync support on x64 and x86";

            public const string NvapiName = "NVIDIA NVAPI";
            public const string NvapiLicense = "MIT";
            public const string NvapiUrl = "https://github.com/NVIDIA/nvapi";
            public const string NvapiDesc = "NVIDIA driver API structure layouts and function IDs";

            public const string GsyncStatusTrayToggleName = "GsyncStatusTrayToggle";
            public const string GsyncStatusTrayToggleLicense = "MIT";
            public const string GsyncStatusTrayToggleUrl = "https://github.com/Fr0stX76/GsyncStatusTrayToggle";
            public const string GsyncStatusTrayToggleDesc = "by Frost: G-SYNC setting IDs and the save and modeset sequence";

            // Same order as THIRD-PARTY-LICENSES.md
            internal static readonly (string Name, string Version, string License, string Url, string Description)[] All =
            [
                (NewtonsoftName, NewtonsoftVersion, NewtonsoftLicense, NewtonsoftUrl, NewtonsoftDesc),
                (NLogName, NLogVersion, NLogLicense, NLogUrl, NLogDesc),
                (SystemManagementName, SystemManagementVersion, SystemManagementLicense, SystemManagementUrl, SystemManagementDesc),
                (AdlxName, string.Empty, AdlxLicense, AdlxUrl, AdlxDesc),
                (NvapiName, string.Empty, NvapiLicense, NvapiUrl, NvapiDesc),
                (GsyncStatusTrayToggleName, string.Empty, GsyncStatusTrayToggleLicense, GsyncStatusTrayToggleUrl, GsyncStatusTrayToggleDesc),
            ];

            private static string GetAssemblyVersion(string assemblyName)
            {
                try
                {
                    var asm = AppDomain.CurrentDomain
                        .GetAssemblies()
                        .FirstOrDefault(a => string.Equals(a.GetName().Name, assemblyName, StringComparison.Ordinal))
                        ?? Assembly.Load(new AssemblyName(assemblyName));

                    var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                    if (!string.IsNullOrEmpty(info))
                    {
                        return info.Split('+')[0];
                    }

                    return asm.GetName().Version?.ToString(3) ?? string.Empty;
                }
                catch
                {
                    return string.Empty;
                }
            }

            internal static string FormatLibraryDetails(string version, string license, string description)
            {
                var versionText = string.IsNullOrWhiteSpace(version) ? string.Empty : $" v{version.Trim()}";
                return $"{versionText} ({license}) - {description}";
            }
        }

        public static class Contributors
        {
            // This Project
            public const string ExytralName = "@exytral";
            public const string ExytralUrl = "https://github.com/exytral";
            internal static readonly (string Label, string Url)[] ExytralLinks = [("This Project", "https://github.com/exytral/DisplayProfileManager")];
            public const string ExytralDesc = "Display engine, audio, and CLI rewrite; wallpaper, scripts, and UI refresh";
            public const string ExytralSubText = "(community requests: custom profile icons by @ffgtthr)";

            public const string VivittelName = "@vivittel";
            public const string VivittelUrl = "https://github.com/vivittel";
            internal static readonly (string Label, string Url)[] VivittelLinks = [("PR #1", "https://github.com/vivittel/DisplayProfileManager")];
            public const string VivittelDesc = "Initial Windows 11 24H2 HDR/WCG detection and HDR verification foundation";
            public const string JasonMurrayName = "@jason-murray";
            public const string JasonMurrayUrl = "https://github.com/jason-murray";
            internal static readonly (string Label, string Url)[] JasonMurrayLinks = [("PR #17", "https://github.com/exytral/DisplayProfileManager/pull/17")];
            public const string JasonMurrayDesc = "Improved display topology compatibility through virtual-mode capability-aware submission";

            public const string DatbirdName = "@datbird";
            public const string DatbirdUrl = "https://github.com/datbird";

            internal static readonly (string Label, string Url)[] DatbirdLinks =
            [
                ("PR #20", "https://github.com/exytral/DisplayProfileManager/pull/20"),
                ("PR #21", "https://github.com/exytral/DisplayProfileManager/pull/21")
            ];

            public const string DatbirdDesc = "Initial per-profile mouse settings, NVIDIA G-SYNC support, and audio device matching improvements";

            // Original Project
            public const string Zac15987Name = "@zac15987";
            public const string Zac15987Url = "https://github.com/zac15987";
            internal static readonly (string Label, string Url)[] Zac15987Links = [("Original Project", "https://github.com/zac15987/DisplayProfileManager")];
            public const string Zac15987Desc = "Display profiles, system tray, auto-start, global hotkeys, initial audio switching support";
            public const string Zac15987SubText = "(community requests: audio switching by @Catriks; hotkeys by @anodynos; monitor disable/enable by @xtrilla)";

            public const string JarandalName = "@jarandal";
            public const string JarandalUrl = "https://github.com/jarandal";
            internal static readonly (string Label, string Url)[] JarandalLinks = [("PR #8", "https://github.com/zac15987/DisplayProfileManager/pull/8")];
            public const string JarandalDesc = "Initial HDR and screen rotation support";

            public const string JonathanasdfName = "@jonathanasdf";
            public const string JonathanasdfUrl = "https://github.com/jonathanasdf";
            internal static readonly (string Label, string Url)[] JonathanasdfLinks = [("PR #14", "https://github.com/zac15987/DisplayProfileManager/pull/14")];
            public const string JonathanasdfDesc = "Initial clone display support";

            public const string RvahilarioName = "@rvahilario";
            public const string RvahilarioUrl = "https://github.com/rvahilario";
            internal static readonly (string Label, string Url)[] RvahilarioLinks = [("PR #23", "https://github.com/zac15987/DisplayProfileManager/pull/23")];
            public const string RvahilarioDesc = "Partial clone fixes, clone UI, and test infrastructure";

            internal static readonly (
                string Name,
                string Url,
                (string Label, string Url)[] Links,
                string Description,
                string SubText,
                bool IsBaseAuthor)[] All =
            [
                (ExytralName, ExytralUrl, ExytralLinks, ExytralDesc, ExytralSubText, true),
                (VivittelName, VivittelUrl, VivittelLinks, VivittelDesc, null, false),
                (JasonMurrayName, JasonMurrayUrl, JasonMurrayLinks, JasonMurrayDesc, null, false),
                (DatbirdName, DatbirdUrl, DatbirdLinks, DatbirdDesc, null, false),
                (Zac15987Name, Zac15987Url, Zac15987Links, Zac15987Desc, Zac15987SubText, true),
                (JarandalName, JarandalUrl, JarandalLinks, JarandalDesc, null, false),
                (JonathanasdfName, JonathanasdfUrl, JonathanasdfLinks, JonathanasdfDesc, null, false),
                (RvahilarioName, RvahilarioUrl, RvahilarioLinks, RvahilarioDesc, null, false),
            ];

            // Community Requesters
            public const string CatriksUrl = "https://github.com/Catriks";
            public const string AlienmarioUrl = "https://github.com/Alienmario";
            public const string AnodynosUrl = "https://github.com/anodynos";
            public const string XtrillaUrl = "https://github.com/xtrilla";
            public const string FfgtthrUrl = "https://github.com/ffgtthr";
        }
    }
}
