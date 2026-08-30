#pragma once

#include <cstddef>
#include <cstdint>

#if defined(_WIN32)
  #if defined(SKILL_EFFECT_FILTER_EXPORTS)
    #define SEF_API __declspec(dllexport)
  #else
    #define SEF_API __declspec(dllimport)
  #endif
#else
  #define SEF_API
#endif

#ifdef __cplusplus
extern "C" {
#endif

static constexpr std::uint32_t SEF_ABI_VERSION = 1;

typedef enum SefEffectKind : std::uint64_t {
    SEF_KIND_NONE          = 0,
    SEF_KIND_SKILL_CAST    = 1ull << 0,
    SEF_KIND_PROJECTILE    = 1ull << 1,
    SEF_KIND_IMPACT        = 1ull << 2,
    SEF_KIND_GROUND        = 1ull << 3,
    SEF_KIND_AURA          = 1ull << 4,
    SEF_KIND_BUFF          = 1ull << 5,
    SEF_KIND_SUMMON        = 1ull << 6,
    SEF_KIND_COSMETIC      = 1ull << 7,
    SEF_KIND_ENVIRONMENTAL = 1ull << 8,
    SEF_KIND_UI            = 1ull << 9,
    SEF_KIND_MELEE         = 1ull << 10,
    SEF_KIND_AOE           = 1ull << 11,
    SEF_KIND_TRIGGERED     = 1ull << 12,
    SEF_KIND_UNKNOWN       = 1ull << 63
} SefEffectKind;

typedef enum SefOwnerKind : std::uint32_t {
    SEF_OWNER_NONE        = 0,
    SEF_OWNER_SELF        = 1u << 0,
    SEF_OWNER_ALLY        = 1u << 1,
    SEF_OWNER_ENEMY       = 1u << 2,
    SEF_OWNER_NEUTRAL     = 1u << 3,
    SEF_OWNER_ENVIRONMENT = 1u << 4,
    SEF_OWNER_UNKNOWN     = 1u << 31
} SefOwnerKind;

typedef enum SefEffectFlags : std::uint32_t {
    SEF_FLAG_NONE               = 0,
    SEF_FLAG_CRITICAL_TELEGRAPH = 1u << 0,
    SEF_FLAG_GAMEPLAY_ESSENTIAL = 1u << 1,
    SEF_FLAG_PERSISTENT         = 1u << 2,
    SEF_FLAG_LOCAL_PLAYER       = 1u << 3
} SefEffectFlags;

typedef enum SefOverrideDecision : std::int32_t {
    SEF_OVERRIDE_DEFAULT  = 0,
    SEF_OVERRIDE_ALLOW    = 1,
    SEF_OVERRIDE_SUPPRESS = 2
} SefOverrideDecision;

typedef enum SefPreset : std::int32_t {
    SEF_PRESET_PASS_THROUGH               = 0,
    SEF_PRESET_HIDE_NONCRITICAL_SKILL_VFX = 1,
    SEF_PRESET_HIDE_ALL_SKILL_VFX         = 2,
    SEF_PRESET_PERFORMANCE                = 3,
    SEF_PRESET_HIDE_LOCAL_COMBAT_VFX      = 4
} SefPreset;

typedef struct SefEffectContext {
    std::uint32_t struct_size;
    std::uint32_t abi_version;
    std::uint64_t effect_id;
    std::uint64_t kind_mask;
    std::uint32_t owner_mask;
    std::uint32_t flags;
} SefEffectContext;

typedef struct SefStats {
    std::uint32_t struct_size;
    std::uint32_t abi_version;
    std::uint64_t evaluated;
    std::uint64_t allowed;
    std::uint64_t suppressed;
    std::uint64_t preserved_by_flag;
    std::uint64_t override_hits;
    std::uint64_t invalid_contexts;
} SefStats;

SEF_API std::uint32_t Sef_GetAbiVersion(void);
SEF_API void Sef_Reset(void);
SEF_API void Sef_SetEnabled(std::int32_t enabled);
SEF_API std::int32_t Sef_GetEnabled(void);
SEF_API void Sef_SetSuppressKindMask(std::uint64_t mask);
SEF_API std::uint64_t Sef_GetSuppressKindMask(void);
SEF_API void Sef_SetSuppressOwnerMask(std::uint32_t mask);
SEF_API std::uint32_t Sef_GetSuppressOwnerMask(void);
SEF_API void Sef_SetPreserveFlagMask(std::uint32_t mask);
SEF_API std::uint32_t Sef_GetPreserveFlagMask(void);
SEF_API void Sef_ApplyPreset(std::int32_t preset);
SEF_API void Sef_SetEffectOverride(std::uint64_t effect_id, std::int32_t decision);
SEF_API void Sef_ClearOverrides(void);
SEF_API std::int32_t Sef_ShouldRender(const SefEffectContext* context);
SEF_API void Sef_GetStats(SefStats* out_stats);
SEF_API void Sef_ResetStats(void);

#ifdef __cplusplus
}
#endif
