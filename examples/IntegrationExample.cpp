#include "SkillEffectFilter.h"

#include <cstdint>
#include <iostream>

static bool GameShouldSpawnEffect(
    std::uint64_t stableEffectId,
    std::uint64_t kind,
    std::uint32_t owner,
    std::uint32_t flags) {
    SefEffectContext ctx{};
    ctx.struct_size = sizeof(ctx);
    ctx.abi_version = SEF_ABI_VERSION;
    ctx.effect_id = stableEffectId;
    ctx.kind_mask = kind;
    ctx.owner_mask = owner;
    ctx.flags = flags;

    return Sef_ShouldRender(&ctx) != 0;
}

int main() {
    Sef_Reset();

    // Recommended default: hide non-critical skill visuals but preserve
    // important gameplay telegraphs.
    Sef_ApplyPreset(SEF_PRESET_HIDE_NONCRITICAL_SKILL_VFX);

    const bool allyImpact = GameShouldSpawnEffect(
        0xA100,
        SEF_KIND_IMPACT,
        SEF_OWNER_ALLY,
        SEF_FLAG_NONE);

    const bool enemyTelegraph = GameShouldSpawnEffect(
        0xB200,
        SEF_KIND_GROUND,
        SEF_OWNER_ENEMY,
        SEF_FLAG_CRITICAL_TELEGRAPH);

    std::cout << "ally impact render = " << allyImpact << '\n';
    std::cout << "enemy telegraph render = " << enemyTelegraph << '\n';
    return 0;
}
