#include "AmdVrr.h"

#include <array>
#include <cstring>
#include <cwchar>
#include <mutex>

#include "ADLXHelper.h"
#include "IDisplaySettings.h"
#include "IDisplays.h"
#include <Windows.h>

static_assert(sizeof(DpmDisplayIdentity) == 272 && sizeof(DpmDisplayState) == 280);

using namespace adlx;

namespace
{
    constexpr int32_t Ok = 0, Unavailable = 1, Failed = 2, Ambiguous = 3;
    std::mutex gate;

    // The SDK macro can evaluate its argument more than once
    bool Succeeded(ADLX_RESULT result)
    {
        return ADLX_SUCCEEDED(result);
    }

    int HexDigit(char c)
    {
        if (c >= '0' && c <= '9')
        {
            return c - '0';
        }

        if (c >= 'a' && c <= 'f')
        {
            return c - 'a' + 10;
        }

        if (c >= 'A' && c <= 'F')
        {
            return c - 'A' + 10;
        }

        return -1;
    }

    bool ReadIdentity(IADLXDisplay* display, DpmDisplayIdentity& result)
    {
        const char* edid = nullptr;
        const char* name = nullptr;
        if (!display || !Succeeded(display->EDID(&edid)) || !edid ||
            !Succeeded(display->Name(&name)) || !name)
        {
            return false;
        }

        std::array<unsigned char, 128> bytes{};
        for (size_t i = 0; i < bytes.size(); ++i)
        {
            if (!edid[2 * i])
            {
                return false;
            }

            int high = HexDigit(edid[2 * i]);
            if (high < 0 || !edid[2 * i + 1])
            {
                return false;
            }

            int low = HexDigit(edid[2 * i + 1]);
            if (low < 0)
            {
                return false;
            }

            bytes[i] = static_cast<unsigned char>((high << 4) | low);
        }

        constexpr unsigned char header[] = {0, 255, 255, 255, 255, 255, 255, 0};
        if (memcmp(bytes.data(), header, sizeof(header)) != 0)
        {
            return false;
        }

        unsigned sum = 0;
        for (auto b : bytes)
            sum += b;
        if (sum % 256 != 0)
        {
            return false;
        }

        unsigned m = (static_cast<unsigned>(bytes[8]) << 8) | bytes[9];
        for (unsigned i = 0; i < 3; ++i)
        {
            unsigned letter = (m >> (10 - 5 * i)) & 31;
            if (letter < 1 || letter > 26)
            {
                return false;
            }

            result.manufacturer[i] = static_cast<wchar_t>(L'A' + letter - 1);
        }

        result.product = bytes[10] | (static_cast<uint32_t>(bytes[11]) << 8);
        for (unsigned i = 0; i < 4; ++i)
            result.serial |= static_cast<uint32_t>(bytes[12 + i]) << (8 * i);
        return MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, name, -1, result.name, 128) > 1;
    }

    bool IsSameIdentity(const DpmDisplayIdentity& a, const DpmDisplayIdentity& b)
    {
        return a.product == b.product && a.serial == b.serial &&
               _wcsnicmp(a.manufacturer, b.manufacturer, 4) == 0 &&
               _wcsnicmp(a.name, b.name, 128) == 0;
    }

    void ReadState(IADLXDisplayServices* services, IADLXDisplay* display, DpmDisplayState& row)
    {
        row.supported = row.enabled = -1;
        IADLXDisplayFreeSyncPtr fs;
        if (!Succeeded(services->GetFreeSync(display, &fs)) || !fs) return;
        adlx_bool supported = false, enabled = false;
        if (!Succeeded(fs->IsSupported(&supported))) return;
        row.supported = supported ? 1 : 0;
        if (supported && Succeeded(fs->IsEnabled(&enabled))) row.enabled = enabled ? 1 : 0;
    }

    int32_t OpenDisplays(ADLXHelper& helper, IADLXDisplayServicesPtr& services, IADLXDisplayListPtr& list)
    {
        if (!Succeeded(helper.Initialize()) || !helper.GetSystemServices())
        {
            return Unavailable;
        }

        if (!Succeeded(helper.GetSystemServices()->GetDisplaysServices(&services)) || !services ||
            !Succeeded(services->GetDisplays(&list)) || !list)
        {
            return Failed;
        }

        return Ok;
    }
}

int32_t __cdecl AmdVrr_AbiVersion(uint32_t* version)
{
    if (!version)
    {
        return Failed;
    }

    *version = 1;
    return Ok;
}

int32_t __cdecl AmdVrr_List(DpmDisplayState* rows, uint32_t capacity, uint32_t* count)
{
    if (!count)
    {
        return Failed;
    }

    *count = 0;
    if (!rows)
    {
        return Failed;
    }

    try
    {
        std::lock_guard<std::mutex> lock(gate);
        ADLXHelper helper;
        IADLXDisplayServicesPtr services;
        IADLXDisplayListPtr list;
        int32_t rc = OpenDisplays(helper, services, list);
        if (rc != Ok)
        {
            return rc;
        }

        const auto size = list->Size();
        if (size > capacity)
        {
            return Failed;
        }

        for (adlx_uint i = 0; i < size; ++i)
        {
            IADLXDisplayPtr display;
            DpmDisplayState row{};
            if (!Succeeded(list->At(i, &display)) || !ReadIdentity(display, row.identity))
            {
                return Failed;
            }

            ReadState(services, display, row);
            rows[i] = row;
        }

        if (list->Size() != size)
        {
            return Failed;
        }

        *count = size;
        return Ok;
    }
    catch (...)
    {
        return Failed;
    }
}

int32_t __cdecl AmdVrr_Set(const DpmDisplayIdentity* wanted, int32_t enabled)
{
    if (!wanted || (enabled != 0 && enabled != 1) ||
        wanted->manufacturer[3] != 0 || !wanted->name[0] || !std::wmemchr(wanted->name, L'\0', 128))
    {
        return Failed;
    }

    try
    {
        std::lock_guard<std::mutex> lock(gate);
        ADLXHelper helper;
        IADLXDisplayServicesPtr services;
        IADLXDisplayListPtr list;
        int32_t rc = OpenDisplays(helper, services, list);
        if (rc != Ok)
        {
            return rc;
        }

        IADLXDisplayPtr match;
        const auto size = list->Size();
        for (adlx_uint i = 0; i < size; ++i)
        {
            IADLXDisplayPtr display;
            DpmDisplayIdentity observed{};
            if (!Succeeded(list->At(i, &display)) || !ReadIdentity(display, observed))
            {
                return Failed;
            }

            if (!IsSameIdentity(*wanted, observed)) continue;
            if (match)
            {
                return Ambiguous;
            }

            match = display;
        }

        if (!match || list->Size() != size)
        {
            return Failed;
        }

        IADLXDisplayFreeSyncPtr fs;
        adlx_bool supported = false, current = false;
        if (!Succeeded(services->GetFreeSync(match, &fs)) || !fs ||
            !Succeeded(fs->IsSupported(&supported)) || !supported ||
            !Succeeded(fs->IsEnabled(&current)))
        {
            return Failed;
        }

        if (current == (enabled != 0))
        {
            return Ok;
        }

        return Succeeded(fs->SetEnabled(enabled != 0)) ? Ok : Failed;
    }
    catch (...)
    {
        return Failed;
    }
}
