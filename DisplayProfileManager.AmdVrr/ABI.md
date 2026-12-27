# AmdVrr ABI 1

Windows x64 and x86 C ABI, cdecl, 32-bit integers, and fixed caller-owned UTF-16 buffers. No vendor interface crosses this boundary. The structures in AmdVrr.h use native four-byte alignment (identity 272 bytes, state 280 bytes). The manufacturer is three uppercase EDID letters and a terminator. Product and serial are unsigned EDID values. The name is nonempty and NUL-terminated. State flags are -1 (unknown), 0 (false), or 1 (true).

Every export returns 0 on success, 1 when the driver is unavailable, 2 on failure, or 3 when a set matches multiple displays. List returns a complete enumeration or failure; count is zero on failure. Buffers must remain valid throughout the call. Set re-enumerates and changes only one supported display, matched by manufacturer, product, serial, and name, and only when its readable state differs. Upper and lower case do not matter in the manufacturer and name. No native objects are retained across calls. The caller owns topology and refresh-rate recovery.

Building `AmdVrr.vcxproj` (x64 or Win32) runs Fetch-Sdk.ps1, which downloads the pinned SDK and verifies its SHA-256. The SDK is not committed. The build writes AmdVrr.dll beside the managed application. Never distribute the driver's runtime.
