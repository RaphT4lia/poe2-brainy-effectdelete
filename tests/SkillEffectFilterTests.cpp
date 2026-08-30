#include "SkillEffectFilter.h"

#include <cstdint>
#include <iostream>

namespace {

int g_failures = 0;

void Expect(bool condition, const char* message) {
    if (!condition) {
        ++g_failures;
        std::cerr << "FAIL: " << message << '\n';
    }
}

SefEffectContext MakeContext(
    std::uint64_t id,
    std::uint64_t kind,
    std::uint32_t owner,
    std::uint32_t flags = 0) {
    SefEffectContext ctx{};
    ctx.struct_size = sizeof(ctx);
    ctx.abi_version = SEF_ABI_VERSION;
    ctx.effect_id = id;
    ctx.kind_mask = kind;
    ctx.owner_mask = owner;
    ctx.flags = flags;
    return ctx;
}

void TestPassThroughByDefault() {
    Sef_Reset();
    const auto ctx = MakeContext(1, SEF_KIND_SKILL_CAST, SEF_OWNER_SELF);
    Expect(Sef_ShouldRender(&ctx) == 1, "default must be pass-through");
}

void TestHideNonCriticalPreset() {
    Sef_Reset();
    Sef_ApplyPreset(SEF_PRESET_HIDE_NONCRITICAL_SKILL_VFX);

    const auto ordinary = MakeContext(2, SEF_KIND_IMPACT, SEF_OWNER_ALLY);
    const auto critical = MakeContext(
        3,
        SEF_KIND_GROUND,
        SEF_OWNER_ENEMY,
        SEF_FLAG_CRITICAL_TELEGRAPH);

    Expect(Sef_ShouldRender(&ordinary) == 0, "ordinary skill VFX should suppress");
    Expect(Sef_ShouldRender(&critical) == 1, "critical telegraph must stay visible");
}

void TestHideAllSkillPreset() {
    Sef_Reset();
    Sef_ApplyPreset(SEF_PRESET_HIDE_ALL_SKILL_VFX);

    const auto critical = MakeContext(
        4,
        SEF_KIND_PROJECTILE,
        SEF_OWNER_ENEMY,
        SEF_FLAG_CRITICAL_TELEGRAPH);

    Expect(Sef_ShouldRender(&critical) == 0, "hide-all preset should suppress critical VFX too");
}

void TestOwnerFilter() {
    Sef_Reset();
    Sef_SetSuppressKindMask(SEF_KIND_SKILL_CAST | SEF_KIND_IMPACT);
    Sef_SetSuppressOwnerMask(SEF_OWNER_ALLY);
    Sef_SetEnabled(1);

    const auto ally = MakeContext(5, SEF_KIND_SKILL_CAST, SEF_OWNER_ALLY);
    const auto enemy = MakeContext(6, SEF_KIND_SKILL_CAST, SEF_OWNER_ENEMY);

    Expect(Sef_ShouldRender(&ally) == 0, "ally effect should be filtered");
    Expect(Sef_ShouldRender(&enemy) == 1, "enemy effect should remain visible");
}

void TestLocalCombatV5Preset() {
    Sef_Reset();
    Sef_ApplyPreset(SEF_PRESET_HIDE_LOCAL_COMBAT_VFX);

    const auto selfProjectile = MakeContext(2001, SEF_KIND_PROJECTILE, SEF_OWNER_SELF);
    const auto selfExplosion = MakeContext(2002, SEF_KIND_IMPACT | SEF_KIND_AOE, SEF_OWNER_SELF);
    const auto selfMelee = MakeContext(2003, SEF_KIND_MELEE, SEF_OWNER_SELF);
    const auto selfTriggered = MakeContext(2004, SEF_KIND_TRIGGERED, SEF_OWNER_SELF);
    const auto selfAura = MakeContext(2005, SEF_KIND_AURA, SEF_OWNER_SELF);
    const auto selfBuff = MakeContext(2006, SEF_KIND_BUFF, SEF_OWNER_SELF);
    const auto enemyAoe = MakeContext(2007, SEF_KIND_AOE, SEF_OWNER_ENEMY, SEF_FLAG_CRITICAL_TELEGRAPH);
    const auto enemyProjectile = MakeContext(2008, SEF_KIND_PROJECTILE, SEF_OWNER_ENEMY);
    const auto environmentGround = MakeContext(2009, SEF_KIND_GROUND, SEF_OWNER_ENVIRONMENT, SEF_FLAG_GAMEPLAY_ESSENTIAL);
    const auto unknownOwnerAoe = MakeContext(2010, SEF_KIND_AOE, SEF_OWNER_UNKNOWN);

    Expect(Sef_ShouldRender(&selfProjectile) == 0, "V5 self projectile should suppress");
    Expect(Sef_ShouldRender(&selfExplosion) == 0, "V5 self AOE/explosion should suppress");
    Expect(Sef_ShouldRender(&selfMelee) == 0, "V5 self melee should suppress");
    Expect(Sef_ShouldRender(&selfTriggered) == 0, "V5 self triggered effect should suppress");
    Expect(Sef_ShouldRender(&selfAura) == 1, "V5 self aura should remain visible");
    Expect(Sef_ShouldRender(&selfBuff) == 1, "V5 self buff should remain visible");
    Expect(Sef_ShouldRender(&enemyAoe) == 1, "V5 enemy AOE telegraph should remain visible");
    Expect(Sef_ShouldRender(&enemyProjectile) == 1, "V5 enemy projectile should remain visible");
    Expect(Sef_ShouldRender(&environmentGround) == 1, "V5 environment ground hazard should remain visible");
    Expect(Sef_ShouldRender(&unknownOwnerAoe) == 1, "V5 unknown-owner AOE should fail open");

    SefStats stats{};
    stats.struct_size = sizeof(stats);
    Sef_GetStats(&stats);
    Expect(stats.evaluated == 10, "V5 stats evaluated mismatch");
    Expect(stats.suppressed == 4, "V5 must suppress exactly four selected self families");
    Expect(stats.allowed == 6, "V5 must preserve non-selected/non-self visuals");
}

void TestOverrides() {
    Sef_Reset();
    Sef_ApplyPreset(SEF_PRESET_HIDE_ALL_SKILL_VFX);

    const auto allowed = MakeContext(1001, SEF_KIND_SKILL_CAST, SEF_OWNER_SELF);
    const auto forced = MakeContext(1002, SEF_KIND_ENVIRONMENTAL, SEF_OWNER_ENVIRONMENT);

    Sef_SetEffectOverride(1001, SEF_OVERRIDE_ALLOW);
    Sef_SetEffectOverride(1002, SEF_OVERRIDE_SUPPRESS);

    Expect(Sef_ShouldRender(&allowed) == 1, "allow override should win");
    Expect(Sef_ShouldRender(&forced) == 0, "suppress override should win");
}

void TestInvalidContextFailsOpen() {
    Sef_Reset();
    Sef_ApplyPreset(SEF_PRESET_HIDE_ALL_SKILL_VFX);

    Expect(Sef_ShouldRender(nullptr) == 1, "invalid context must fail open");
}

void TestStats() {
    Sef_Reset();
    Sef_ApplyPreset(SEF_PRESET_HIDE_NONCRITICAL_SKILL_VFX);

    const auto hidden = MakeContext(7, SEF_KIND_AURA, SEF_OWNER_SELF);
    const auto kept = MakeContext(
        8,
        SEF_KIND_GROUND,
        SEF_OWNER_ENEMY,
        SEF_FLAG_GAMEPLAY_ESSENTIAL);

    (void)Sef_ShouldRender(&hidden);
    (void)Sef_ShouldRender(&kept);
    (void)Sef_ShouldRender(nullptr);

    SefStats stats{};
    stats.struct_size = sizeof(stats);
    Sef_GetStats(&stats);

    Expect(stats.abi_version == SEF_ABI_VERSION, "stats ABI version mismatch");
    Expect(stats.evaluated == 3, "stats evaluated mismatch");
    Expect(stats.suppressed == 1, "stats suppressed mismatch");
    Expect(stats.allowed == 2, "stats allowed mismatch");
    Expect(stats.preserved_by_flag == 1, "stats preserve mismatch");
    Expect(stats.invalid_contexts == 1, "stats invalid mismatch");
}

} // namespace

int main() {
    TestPassThroughByDefault();
    TestHideNonCriticalPreset();
    TestHideAllSkillPreset();
    TestOwnerFilter();
    TestLocalCombatV5Preset();
    TestOverrides();
    TestInvalidContextFailsOpen();
    TestStats();

    if (g_failures != 0) {
        std::cerr << g_failures << " test(s) failed.\n";
        return 1;
    }

    std::cout << "SkillEffectFilterTests PASS\n";
    return 0;
}
