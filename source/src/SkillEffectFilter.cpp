#include "SkillEffectFilter.h"

#include <atomic>
#include <shared_mutex>
#include <unordered_map>

namespace {

std::atomic<std::int32_t> g_enabled{0};
std::atomic<std::uint64_t> g_suppressKinds{0};
std::atomic<std::uint32_t> g_suppressOwners{0};
std::atomic<std::uint32_t> g_preserveFlags{
    SEF_FLAG_CRITICAL_TELEGRAPH | SEF_FLAG_GAMEPLAY_ESSENTIAL
};

std::shared_mutex g_overrideMutex;
std::unordered_map<std::uint64_t, std::int32_t> g_overrides;

std::atomic<std::uint64_t> g_evaluated{0};
std::atomic<std::uint64_t> g_allowed{0};
std::atomic<std::uint64_t> g_suppressed{0};
std::atomic<std::uint64_t> g_preservedByFlag{0};
std::atomic<std::uint64_t> g_overrideHits{0};
std::atomic<std::uint64_t> g_invalidContexts{0};

constexpr std::uint64_t kSkillVisualKinds =
    SEF_KIND_SKILL_CAST |
    SEF_KIND_PROJECTILE |
    SEF_KIND_IMPACT |
    SEF_KIND_GROUND |
    SEF_KIND_AURA |
    SEF_KIND_BUFF |
    SEF_KIND_SUMMON |
    SEF_KIND_COSMETIC |
    SEF_KIND_MELEE |
    SEF_KIND_AOE |
    SEF_KIND_TRIGGERED;

constexpr std::uint64_t kLocalCombatV5Kinds =
    SEF_KIND_PROJECTILE |
    SEF_KIND_IMPACT |
    SEF_KIND_MELEE |
    SEF_KIND_AOE |
    SEF_KIND_TRIGGERED;

constexpr std::uint32_t kAllCombatOwners =
    SEF_OWNER_SELF |
    SEF_OWNER_ALLY |
    SEF_OWNER_ENEMY |
    SEF_OWNER_NEUTRAL;

bool IsValidContext(const SefEffectContext* context) {
    return context != nullptr &&
           context->struct_size >= sizeof(SefEffectContext) &&
           context->abi_version == SEF_ABI_VERSION;
}

void CountAllowed() {
    g_allowed.fetch_add(1, std::memory_order_relaxed);
}

void CountSuppressed() {
    g_suppressed.fetch_add(1, std::memory_order_relaxed);
}

} // namespace

extern "C" {

std::uint32_t Sef_GetAbiVersion(void) {
    return SEF_ABI_VERSION;
}

void Sef_ResetStats(void) {
    g_evaluated.store(0, std::memory_order_relaxed);
    g_allowed.store(0, std::memory_order_relaxed);
    g_suppressed.store(0, std::memory_order_relaxed);
    g_preservedByFlag.store(0, std::memory_order_relaxed);
    g_overrideHits.store(0, std::memory_order_relaxed);
    g_invalidContexts.store(0, std::memory_order_relaxed);
}

void Sef_Reset(void) {
    g_enabled.store(0, std::memory_order_release);
    g_suppressKinds.store(0, std::memory_order_release);
    g_suppressOwners.store(0, std::memory_order_release);
    g_preserveFlags.store(
        SEF_FLAG_CRITICAL_TELEGRAPH | SEF_FLAG_GAMEPLAY_ESSENTIAL,
        std::memory_order_release);
    Sef_ClearOverrides();
    Sef_ResetStats();
}

void Sef_SetEnabled(std::int32_t enabled) {
    g_enabled.store(enabled != 0 ? 1 : 0, std::memory_order_release);
}

std::int32_t Sef_GetEnabled(void) {
    return g_enabled.load(std::memory_order_acquire);
}

void Sef_SetSuppressKindMask(std::uint64_t mask) {
    g_suppressKinds.store(mask, std::memory_order_release);
}

std::uint64_t Sef_GetSuppressKindMask(void) {
    return g_suppressKinds.load(std::memory_order_acquire);
}

void Sef_SetSuppressOwnerMask(std::uint32_t mask) {
    g_suppressOwners.store(mask, std::memory_order_release);
}

std::uint32_t Sef_GetSuppressOwnerMask(void) {
    return g_suppressOwners.load(std::memory_order_acquire);
}

void Sef_SetPreserveFlagMask(std::uint32_t mask) {
    g_preserveFlags.store(mask, std::memory_order_release);
}

std::uint32_t Sef_GetPreserveFlagMask(void) {
    return g_preserveFlags.load(std::memory_order_acquire);
}

void Sef_ApplyPreset(std::int32_t preset) {
    switch (preset) {
        case SEF_PRESET_HIDE_NONCRITICAL_SKILL_VFX:
            g_suppressKinds.store(kSkillVisualKinds, std::memory_order_release);
            g_suppressOwners.store(kAllCombatOwners, std::memory_order_release);
            g_preserveFlags.store(
                SEF_FLAG_CRITICAL_TELEGRAPH | SEF_FLAG_GAMEPLAY_ESSENTIAL,
                std::memory_order_release);
            g_enabled.store(1, std::memory_order_release);
            break;

        case SEF_PRESET_HIDE_ALL_SKILL_VFX:
            g_suppressKinds.store(kSkillVisualKinds, std::memory_order_release);
            g_suppressOwners.store(kAllCombatOwners, std::memory_order_release);
            g_preserveFlags.store(0, std::memory_order_release);
            g_enabled.store(1, std::memory_order_release);
            break;

        case SEF_PRESET_HIDE_LOCAL_COMBAT_VFX:
            g_suppressKinds.store(kLocalCombatV5Kinds, std::memory_order_release);
            g_suppressOwners.store(SEF_OWNER_SELF, std::memory_order_release);
            // This preset is intentionally owner-scoped rather than flag-scoped:
            // selected LocalPlayer combat VFX are suppressed, while enemy/environment
            // and unknown-owner visuals remain visible by owner mismatch.
            g_preserveFlags.store(0, std::memory_order_release);
            g_enabled.store(1, std::memory_order_release);
            break;

        case SEF_PRESET_PERFORMANCE:
            g_suppressKinds.store(
                kSkillVisualKinds | SEF_KIND_ENVIRONMENTAL,
                std::memory_order_release);
            g_suppressOwners.store(
                kAllCombatOwners | SEF_OWNER_ENVIRONMENT,
                std::memory_order_release);
            g_preserveFlags.store(
                SEF_FLAG_CRITICAL_TELEGRAPH | SEF_FLAG_GAMEPLAY_ESSENTIAL,
                std::memory_order_release);
            g_enabled.store(1, std::memory_order_release);
            break;

        case SEF_PRESET_PASS_THROUGH:
        default:
            g_enabled.store(0, std::memory_order_release);
            g_suppressKinds.store(0, std::memory_order_release);
            g_suppressOwners.store(0, std::memory_order_release);
            g_preserveFlags.store(
                SEF_FLAG_CRITICAL_TELEGRAPH | SEF_FLAG_GAMEPLAY_ESSENTIAL,
                std::memory_order_release);
            break;
    }
}

void Sef_SetEffectOverride(std::uint64_t effect_id, std::int32_t decision) {
    if (effect_id == 0) {
        return;
    }

    std::unique_lock lock(g_overrideMutex);
    if (decision == SEF_OVERRIDE_DEFAULT) {
        g_overrides.erase(effect_id);
        return;
    }

    if (decision == SEF_OVERRIDE_ALLOW || decision == SEF_OVERRIDE_SUPPRESS) {
        g_overrides[effect_id] = decision;
    }
}

void Sef_ClearOverrides(void) {
    std::unique_lock lock(g_overrideMutex);
    g_overrides.clear();
}

std::int32_t Sef_ShouldRender(const SefEffectContext* context) {
    g_evaluated.fetch_add(1, std::memory_order_relaxed);

    if (!IsValidContext(context)) {
        g_invalidContexts.fetch_add(1, std::memory_order_relaxed);
        CountAllowed();
        return 1;
    }

    if (g_enabled.load(std::memory_order_acquire) == 0) {
        CountAllowed();
        return 1;
    }

    const auto preserveFlags = g_preserveFlags.load(std::memory_order_acquire);
    if ((context->flags & preserveFlags) != 0) {
        g_preservedByFlag.fetch_add(1, std::memory_order_relaxed);
        CountAllowed();
        return 1;
    }

    if (context->effect_id != 0) {
        std::shared_lock lock(g_overrideMutex);
        const auto it = g_overrides.find(context->effect_id);
        if (it != g_overrides.end()) {
            g_overrideHits.fetch_add(1, std::memory_order_relaxed);
            if (it->second == SEF_OVERRIDE_ALLOW) {
                CountAllowed();
                return 1;
            }
            if (it->second == SEF_OVERRIDE_SUPPRESS) {
                CountSuppressed();
                return 0;
            }
        }
    }

    const auto suppressKinds = g_suppressKinds.load(std::memory_order_acquire);
    const auto suppressOwners = g_suppressOwners.load(std::memory_order_acquire);

    const bool kindMatches = (context->kind_mask & suppressKinds) != 0;
    const bool ownerMatches = suppressOwners == 0 ||
                              (context->owner_mask & suppressOwners) != 0;

    if (kindMatches && ownerMatches) {
        CountSuppressed();
        return 0;
    }

    CountAllowed();
    return 1;
}

void Sef_GetStats(SefStats* out_stats) {
    if (out_stats == nullptr || out_stats->struct_size < sizeof(SefStats)) {
        return;
    }

    out_stats->abi_version = SEF_ABI_VERSION;
    out_stats->evaluated = g_evaluated.load(std::memory_order_relaxed);
    out_stats->allowed = g_allowed.load(std::memory_order_relaxed);
    out_stats->suppressed = g_suppressed.load(std::memory_order_relaxed);
    out_stats->preserved_by_flag = g_preservedByFlag.load(std::memory_order_relaxed);
    out_stats->override_hits = g_overrideHits.load(std::memory_order_relaxed);
    out_stats->invalid_contexts = g_invalidContexts.load(std::memory_order_relaxed);
}

} // extern "C"
