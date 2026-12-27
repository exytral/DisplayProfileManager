#pragma once
#include <stdint.h>
#include <wchar.h>

#ifdef __cplusplus
extern "C"
{
#endif
#define DPM_EXPORT __declspec(dllexport)

typedef struct
{
    wchar_t manufacturer[4];
    uint32_t product;
    uint32_t serial;
    wchar_t name[128];
} DpmDisplayIdentity;

typedef struct
{
    DpmDisplayIdentity identity;
    int32_t supported;
    int32_t enabled;
} DpmDisplayState;

DPM_EXPORT int32_t __cdecl AmdVrr_AbiVersion(uint32_t* version);
DPM_EXPORT int32_t __cdecl AmdVrr_List(DpmDisplayState* rows, uint32_t capacity, uint32_t* count);
DPM_EXPORT int32_t __cdecl AmdVrr_Set(const DpmDisplayIdentity* identity, int32_t enabled);
#ifdef __cplusplus
}
#endif
