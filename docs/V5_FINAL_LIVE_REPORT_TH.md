# V5 Final Live Acceptance Report — Skill Effect Filter

## Gate

**V5_LOCAL_COMBAT_LIVE_PASS**

Scope ถูกล็อกไว้เฉพาะ visual ของ LocalPlayer 4 family:

- Triggered Effect
- AOE / Explosion
- Melee
- Projectile

ระบบไม่ตั้งใจปิด Aura / Buff / Support / Minion / Totem / Environment / enemy hazard / unknown-owner visual และไม่เปลี่ยน gameplay logic, damage, collision, movement หรือ server/network state

## Technical Live Evidence

Live probe: `pulse-generic-vfx-v5`

Final round:

```text
exit_code=0
version=V5
projectiles=76
projectileWrites=1075
effects=46
effectAnimatedWrites=46
rendererWrites=1367
uniqueProjectileAos=1
uniqueEffectAos=4
ownerAcceptedProjectiles=76
ownerAcceptedEffects=46
ownerUnknownFamilies=1
categorySkips=4
selectedFamilies=[AOE/Explosion:36,Melee:19,Projectile:76,TriggeredEffect:27]
```

Representative resources observed live:

- Projectile: `Metadata/Projectiles/Twister` -> `Metadata/Effects/Spells/spear_tornadoes/mini_tornado.ao`
- Melee + AOE: `Metadata/Effects/Spells/spear_whirlingslash/whirlingSlash_AoE.ao`
- Triggered: `Metadata/Effects/Spells/ascendancy_classes/wildspeaker/VividStag.ao`
- Triggered impact: `Metadata/Effects/Spells/ascendancy_classes/wildspeaker/VividStag_Impact.ao`
- Triggered collide: `Metadata/Effects/Spells/ascendancy_classes/wildspeaker/VividStag_Collide.ao`

Ownership gate used exact validated LocalPlayer owner linkage before suppression. Unknown-owner visual remained visible.

Projectile strategy remained `particle-unregister-only` so projectile gameplay/movement was not stopped.

## Safety Evidence

The following live effects were intentionally preserved:

- `Metadata/Effects/Spells/grd_Zones/grd_Chilled01.ao` -> owner unknown / preserve-visible
- `Metadata/Effects/Spells/grd_Zones/grd_Shocked01.ao` -> category skip / preserve-visible
- `Metadata/Effects/Spells/ascendancy_classes/wildspeaker/Sacred_GroundTrail.ao` -> category skip / preserve-visible
- `Metadata/Effects/Spells/supports/ChallengersAscent/Fragment.ao` -> category skip / preserve-visible
- `Metadata/Effects/misc/blank.ao` -> category skip / preserve-visible

Restore evidence from final round:

```text
GENERIC_VFX_RESTORE local restored=0 expired=0 tracked=0
GENERIC_VFX_RESTORE projectile restored=0 expired=0 tracked=0
GENERIC_VFX_RESTORE effect restored=0 expired=40 tracked=40
GENERIC_VFX_RESTORE renderer restored=19 expired=1078 tracked=1097
```

Transient instances that expired naturally were not persistent state requiring restoration. Surviving renderer instances were restored.

## Human Visual Acceptance

Visual acceptance was confirmed during live tests:

1. Projectile/Twister VFX suppression: PASS
   - projectile visual targeted by V5
   - Twister continued moving forward and gameplay remained normal

2. AOE / Explosion suppression: PASS
   - Whirling Slash / AOE visual suppression observed

3. Melee suppression: PASS
   - Whirling Slash is multi-family (`Melee + AOE`) and its targeted visual was suppressed

4. Triggered Effect suppression: PASS
   - Vivid Stag entity remained visible
   - visual effects around Vivid Stag disappeared
   - this is accepted behavior because V5 targets VFX, not the gameplay entity itself

5. Hazard preservation: PASS
   - dangerous ground visuals such as chilled/shocked ground remained visible

6. Gameplay regression check: PASS
   - skill execution and projectile movement remained operational in observed cases

## Offline / Packaged Gates

Before live acceptance:

- SDK/unit/visual/catalog CTest: `3/3 PASS`
- `PoE2EffectProbe` Release build: `0 warnings / 0 errors`
- `V5CatalogBuilder --self-test`: PASS
- Offline content catalog build: PASS
- Packaged visual gate: PASS
- SHA256 integrity verification: PASS at the previous package gate

## Acceptance Boundary

This gate proves the selected architecture and representative live cases for all 4 requested families.

It does **not** claim that every one of the game's 100+ skills has individually been exercised. V5 is family/ownership based rather than a per-skill hardcoded list. New or uncommon effects that classify as `Other` or whose ownership cannot be validated remain visible by design (fail-open).

## Final Decision

**V5_LOCAL_COMBAT_LIVE_PASS**

Approved scope:

`LocalPlayer-owned Triggered Effect + AOE/Explosion + Melee + Projectile VFX suppression`

Safety default:

`Enemy / Environment / Hazard / Unknown owner / Unselected family = KEEP VISIBLE`
