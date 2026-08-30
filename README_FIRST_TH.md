# Skill Effect Filter — Customer Handoff

แพ็กเกจนี้เป็นโมดูลสำหรับให้เจ้าของเกมเชื่อมเข้ากับระบบสร้าง/แสดงผล Skill VFX ของเกมเอง

## ของที่ให้มา

- `runtime/SkillEffectFilter.dll` — DLL พร้อมใช้บน Windows x64
- `runtime/SkillEffectF9Demo.exe` — demo แบบกด F9 เพื่อสลับ Effects ON/OFF
- `lib/SkillEffectFilter.lib` — import library สำหรับ C/C++
- `include/SkillEffectFilter.h` — public C ABI
- `docs/INTEGRATION_TH.md` — วิธีเชื่อมเข้ากับ effect pipeline
- `docs/DESIGN_TH.md` — behavior และ safety contract
- `source/` — source + CMake สำหรับ build เอง
- `examples/IntegrationExample.cpp` — ตัวอย่างเรียกใช้งาน
- `tests/SkillEffectFilterTests.cpp` — deterministic tests
- `tools/V5CatalogBuilder.exe` — สแกน resource path แบบ offline เพื่อจัด 4 V5 family
- `catalog/v5_resource_catalog.tsv` — catalog จาก resource cache ของเกมเวอร์ชันที่ติดตั้ง
- `catalog/V5_COVERAGE_REPORT_TH.md` — coverage + safety limitations ของ catalog
- `SHA256SUMS.txt` — checksum ของไฟล์หลัก

## วิธีเชื่อมแบบสั้นที่สุด

ที่จุดก่อนเกมจะ spawn particle / impact / ground effect / aura visual:

```cpp
SefEffectContext ctx{};
ctx.struct_size = sizeof(ctx);
ctx.abi_version = SEF_ABI_VERSION;
ctx.effect_id = effectDefinitionId;
ctx.kind_mask = SEF_KIND_IMPACT;
ctx.owner_mask = SEF_OWNER_ALLY;
ctx.flags = 0;

if (Sef_ShouldRender(&ctx)) {
    SpawnEffect(...);
}
```

จากเมนูเกมสามารถ map เป็น:

- Effects On → `SEF_PRESET_PASS_THROUGH`
- Effects Reduced → `SEF_PRESET_HIDE_NONCRITICAL_SKILL_VFX`
- Effects Off → `SEF_PRESET_HIDE_ALL_SKILL_VFX`
- Local Combat VFX Only → `SEF_PRESET_HIDE_LOCAL_COMBAT_VFX` (ซ่อนเฉพาะ `Projectile`, `AOE/Explosion`, `Melee`, `Triggered` ที่ owner=`SELF`)

### แบบง่ายสุด: F9 เปิด/ปิด

รัน `runtime/SkillEffectF9Demo.exe` แล้วกด `F9` เพื่อสลับ `ON ↔ OFF` ได้ทันที ส่วนในเกมจริงให้ต่อ logic เดียวกันเข้ากับ input handler ของเกม:

```cpp
if (PressedOnce(VK_F9)) {
    effectsOff = !effectsOff;
    Sef_ApplyPreset(effectsOff
        ? SEF_PRESET_HIDE_ALL_SKILL_VFX
        : SEF_PRESET_PASS_THROUGH);
}
```

ปุ่ม F9 ควรสลับเฉพาะ policy ของ VFX; จุด spawn/draw ของ effect ยังคงเรียก `Sef_ShouldRender()` เหมือนเดิม

## คำแนะนำ

เริ่มด้วย `HIDE_NONCRITICAL_SKILL_VFX` ก่อน เพราะจะเก็บ `CRITICAL_TELEGRAPH` และ `GAMEPLAY_ESSENTIAL` ไว้

ระบบนี้ต้องตัดเฉพาะ visual creation เท่านั้น อย่าใช้ผลลัพธ์ไปหยุด skill execution, damage, collision, hit detection, network state หรือ server state

## Verification

Build Release: PASS

CTest: `3/3 PASS`

1. `SkillEffectFilterTests` — deterministic policy/API test
2. `SkillEffectVisualIntegration` — offscreen render integration test ที่ตัด draw call จริงผ่าน `Sef_ShouldRender()`
3. `V5CatalogBuilderSelfTest` — deterministic classifier/scope test สำหรับ offline catalog

Visual gate ที่รันกับ DLL ในแพ็กเกจนี้:

```text
ON              drawn=3 suppressed=0 pixel_hash=0x2620d1cd46672a1b
REDUCED         drawn=1 suppressed=2 pixel_hash=0x16cbff1c2b4fc9f3
OFF             drawn=0 suppressed=3 pixel_hash=0x8ce79a0e5b77d243
ON_AGAIN        drawn=3 suppressed=0 pixel_hash=0x2620d1cd46672a1b
V5_LOCAL_COMBAT drawn=5 evaluated=9 allowed=5 suppressed=4 pixel_hash=0x44a54f028a3ba6d3
VISUAL_INTEGRATION=PASS
```

ไฟล์ภาพหลักฐานอยู่ใน `runtime/visual_evidence/` และสามารถรันซ้ำด้วย `runtime/SkillEffectVisualIntegration.exe`; ภาพ `05_v5_local_combat.bmp` เป็น gate สำหรับ preset Local Combat โดยเฉพาะ

ผลนี้พิสูจน์ว่าเมื่อ DLL ถูกเรียกก่อนจุด draw/spawn VFX จริง จะสามารถซ่อน visual และเปิดกลับได้แบบ deterministic โดย base gameplay geometry ไม่ถูกตัด

External PoE2 live probe ของ V5 ผ่าน representative live cases ครบ 4 family แล้ว: `Projectile`, `AOE/Explosion`, `Melee`, `Triggered Effect` พร้อม hazard-preservation และ gameplay-regression observation ผ่าน โดย gate คือ **`V5_LOCAL_COMBAT_LIVE_PASS`** รายละเอียดอยู่ที่ `docs/V5_FINAL_LIVE_REPORT_TH.md`

Live probe gate แยกจาก packaged SDK callback integration: เจ้าของเกมยังต้องเชื่อม `Sef_ShouldRender()` เข้ากับ renderer/effect-spawn entry point ของเกมตนเองเพื่อใช้ SDK แบบ official integration

Public DLL exports ได้รับการตรวจแล้ว รวม `Sef_ShouldRender`, preset/config APIs, per-effect override และ stats APIs
