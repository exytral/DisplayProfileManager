#include "../DisplayProfileManager.ShellExt/JsonReader.h"
#include "../DisplayProfileManager.ShellExt/ShellCommand.h"
#include <filesystem>
#include <fstream>
#include <iostream>
#include <windows.h>
#include <shellapi.h>
#include <string>

namespace
{
    int failures = 0;

    void Check(bool condition, const char* name)
    {
        if (!condition)
        {
            std::cerr << "FAIL: " << name << '\n';
            ++failures;
        }
    }

    bool Parse(std::wstring_view json, ProfileEntry& entry) { return ParseProfileJsonForTest(json, entry); }

    std::wstring Nested(size_t arrays)
    {
        return L"{\"id\":\"1\",\"name\":\"nested\",\"value\":" + std::wstring(arrays, L'[') + std::wstring(arrays, L']') + L"}";
    }

    void Write(const std::filesystem::path& path, std::string_view text) { std::ofstream(path, std::ios::binary) << text; }

    void CheckFiles()
    {
        const auto folder = std::filesystem::temp_directory_path() / (L"DPM-ShellExt-" + std::to_wstring(GetCurrentProcessId()));
        std::filesystem::create_directories(folder);
        Write(folder / L"00000000-0000-4000-8000-000000000001.dpm", R"({"id":"00000000-0000-4000-8000-000000000001","name":"Profile 10"})");
        Write(folder / L"00000000-0000-4000-8000-00000000000a.dpm", "\xEF\xBB\xBF" R"({"id":"00000000-0000-4000-8000-00000000000A","name":"Profile 2"})");
        Write(folder / L"00000000-0000-4000-8000-000000000003.dpm", R"({"id":"00000000-0000-4000-8000-000000000001","name":"Copy"})");
        Write(folder / L"00000000-0000-4000-8000-000000000004.dpm", "{");
        Write(folder / L"00000000-0000-4000-8000-000000000005.dpm", "");
        Write(folder / L"Settings.json", "\xEF\xBB\xBF" R"({"currentProfileId":"current"})");

        const auto profiles = ReadProfiles(folder.wstring());
        Check(profiles.size() == 2, "only valid profile files are read");
        if (profiles.size() == 2)
        {
            Check(profiles[0].name == L"Profile 2" && profiles[1].name == L"Profile 10", "profiles are in natural order");
            Check(profiles[0].id == L"00000000-0000-4000-8000-00000000000a", "uppercase id is normalized");
        }
        Check(ReadCurrentProfileId((folder / L"Settings.json").wstring()) == L"current", "settings file with a byte order mark");
        Check(ReadCurrentProfileId((folder / L"Missing.json").wstring()).empty(), "missing settings file");
        Check(ReadProfiles((folder / L"Missing").wstring()).empty(), "missing profile folder");

        std::filesystem::remove_all(folder);
    }
}

int wmain()
{
    ProfileEntry entry;

    Check(BuildProfileArguments(L"profile-id", false) == L"--headless \"profile-id\" --source DesktopContextMenu", "normal shell command arguments");
    Check(BuildProfileArguments(L"profile-id", true) == L"--dev --headless \"profile-id\" --source DesktopContextMenu", "developer shell command arguments");

    const std::wstring canonical = L"00000000-0000-4000-8000-000000000001";
    Check(Parse(LR"({"id":"00000000-0000-4000-8000-000000000001","name":"Desk"})", entry) &&
          ValidateProfileIdentityForTest(L"00000000-0000-4000-8000-000000000001.dpm", entry) &&
          entry.id == canonical, "canonical GUID filename and JSON accepted");
    Check(Parse(LR"({"id":"00000000-0000-4000-8000-000000000001","name":"Desk"})", entry) &&
          !ValidateProfileIdentityForTest(L"Desk Setup.dpm", entry), "friendly filename rejected");
    Check(Parse(LR"({"id":"00000000-0000-4000-8000-000000000001","name":"Desk"})", entry) &&
          !ValidateProfileIdentityForTest(L"00000000-0000-4000-8000-000000000002.dpm", entry), "mismatched filename rejected");
    Check(Parse(LR"({"id":"bad\\\" --unshell","name":"Bad"})", entry) &&
          !ValidateProfileIdentityForTest(L"00000000-0000-4000-8000-000000000001.dpm", entry), "argument injection rejected as identity");
    Check(Parse(LR"({"id":"00000000-0000-4000-8000-000000000001","name":"Desk"})", entry) &&
          ValidateProfileIdentityForTest(L"00000000-0000-4000-8000-000000000001.DPM", entry), "case-insensitive Windows dpm extension");
    for (auto input : { std::wstring(L"abc\\\" --unshell"), std::wstring(L"trail\\\\"),
                        std::wstring(L"Unicode \u03A9 \u4E2D"), std::wstring(L"\""), canonical })
    {
        for (bool dev : { false, true })
        {
            std::wstring line = L"dummy.exe " + BuildProfileArguments(input, dev);
            int count = 0;
            LPWSTR* argv = CommandLineToArgvW(line.c_str(), &count);
            Check(argv != nullptr && count == (dev ? 6 : 5) &&
                  std::wstring(argv[dev ? 3 : 2]) == input &&
                  std::wstring(argv[dev ? 4 : 3]) == L"--source" &&
                  std::wstring(argv[dev ? 5 : 4]) == L"DesktopContextMenu",
                  "Windows command-line argv grouping/roundtrip");
            if (argv) LocalFree(argv);
        }
    }

    Check(Parse(LR"({"id":"1","name":"ASCII","icon":"icon.ico"})", entry) && entry.name == L"ASCII", "ASCII profile");
    Check(Parse(LR"({"id":"1","name":"q\" b\\ s\/ \b\f\n\r\t","icon":null})", entry) && entry.name == L"q\" b\\ s/ \b\f\n\r\t", "JSON escapes");
    Check(Parse(LR"({"id":"1","name":"\u03A9","icon":null})", entry) && entry.name == L"\u03A9", "BMP unicode escape");
    Check(Parse(LR"({"id":"1","name":"\uD83D\uDE00","icon":null})", entry) && entry.name.size() == 2 && entry.name[0] == 0xD83D && entry.name[1] == 0xDE00, "surrogate pair");
    Check(Parse(LR"({"meta":{"name":"decoy"},"id":"1","name":"root","unknown":[1,true,false,null,{"x":2}],"icon":null})", entry) && entry.name == L"root", "root key scope and arbitrary skip");

    Check(!Parse(L"{\"id\":\"1\",\"name\":\"truncated", entry), "truncated string rejected");
    Check(!Parse(LR"({"id":"1","name":"bad\x","icon":null})", entry), "invalid escape rejected");
    Check(!Parse(LR"({"id":"1","name":"\u12","icon":null})", entry), "short unicode escape rejected");
    Check(!Parse(LR"({"id":"1","name":"\uD83Dx","icon":null})", entry), "invalid surrogate pairing rejected");
    Check(!Parse(LR"([{"id":"1","name":"array"}])", entry), "non-object root rejected");
    Check(!Parse(std::wstring(L"{\"id\":\"1\",\"name\":\"bad") + wchar_t(1) + L"\",\"icon\":null}", entry), "raw C0 rejected");
    Check(!Parse(LR"({"id":"1","id":"2","name":"duplicate","icon":null})", entry), "duplicate id rejected");
    Check(!Parse(LR"({"id":"1","name":"duplicate","name":"again","icon":null})", entry), "duplicate name rejected");
    Check(!Parse(LR"({"id":"1","name":"duplicate","icon":null,"icon":"x"})", entry), "duplicate icon rejected");

    Check(!Parse(LR"({"id":"","name":"empty id"})", entry), "empty id rejected");
    Check(!Parse(LR"({"id":"1","name":""})", entry), "empty name rejected");
    Check(!Parse(LR"({"id":"1"})", entry), "missing name rejected");
    Check(!Parse(LR"({"name":"no id"})", entry), "missing id rejected");
    Check(Parse(Nested(MaxJsonDepth - 1), entry), "deepest allowed nesting accepted");
    Check(!Parse(Nested(MaxJsonDepth + 1), entry), "deeper nesting rejected");
    CheckFiles();

    std::wstring decoded;
    Check(!DecodeUtf8ForTest(std::string("\xC3\x28", 2), decoded), "malformed UTF-8 rejected");

    Check(ProfileBudgetAllowsForTest(MaxJsonFileBytes, 0, 0), "per-file boundary accepted");
    Check(!ProfileBudgetAllowsForTest(0, 0, 0), "empty file is not parse work");
    Check(!ProfileBudgetAllowsForTest(MaxJsonFileBytes + 1, 0, 0), "per-file overflow rejected");
    Check(ProfileBudgetAllowsForTest(1, MaxProfileAggregateBytes - 1, 0), "aggregate boundary accepted");
    Check(!ProfileBudgetAllowsForTest(2, MaxProfileAggregateBytes - 1, 0), "aggregate overflow rejected");
    Check(ProfileBudgetAllowsForTest(1, 0, MaxProfileFiles - 1), "file-count boundary accepted");
    Check(!ProfileBudgetAllowsForTest(1, 0, MaxProfileFiles), "file-count overflow rejected");

    std::wstring current;
    Check(ParseCurrentProfileIdJsonForTest(LR"({"nested":{"currentProfileId":"decoy"},"currentProfileId":"root"})", current) && current == L"root", "settings root key scope");
    Check(!ParseCurrentProfileIdJsonForTest(LR"({"currentProfileId":"one","currentProfileId":"two"})", current), "duplicate settings key rejected");

    if (failures == 0)
        std::cout << "JsonReader tests passed\n";
    return failures == 0 ? 0 : 1;
}
