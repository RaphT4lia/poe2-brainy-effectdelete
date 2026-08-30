# Skill Effect Filter V5 — Final Customer Handoff

> **สถานะโปรเจกต์: FINAL / CLOSED**  
> Gate: **`V5_LOCAL_COMBAT_LIVE_PASS`**

แพ็กเกจนี้พร้อมส่งต่อและพร้อมนำไปเชื่อมกับระบบ VFX ของเกมแล้ว โดย scope สุดท้ายถูกล็อกไว้ให้ซ่อนเฉพาะ **Visual Effect ของ Local Player** ใน 4 กลุ่ม:

- **Triggered Effect**
- **AOE / Explosion**
- **Melee**
- **Projectile**

ระบบตั้งใจ **ไม่ซ่อน** Enemy / Environment / Hazard / Unknown-owner / Aura / Buff / Support / Minion / Totem และไม่ควรใช้ผลของ filter ไปหยุด skill execution, damage, collision, movement, network หรือ server state

---

## 1. ระบบนี้ทำงานอย่างไร

แนวคิดหลักคือให้เกมถาม filter **ก่อนสร้างหรือวาด VFX**:

```text
Gameplay / Skill Event
        |
        v
เกมรู้ว่า Effect นี้คืออะไร และใครเป็นเจ้าของ
        |
        v
สร้าง SefEffectContext
        |
        v
Sef_ShouldRender(&ctx)
        |
        +-- 1 --> Spawn/Draw VFX ตามปกติ
        |
        +-- 0 --> ข้ามเฉพาะ Visual Effect

Gameplay / Damage / Hit / Collision / Network
ยังทำงานเหมือนเดิม
```

V5 ใช้หลัก **fail-open**:

- ยืนยันว่า owner เป็น Local Player และอยู่ใน 4 family ที่เลือก -> สามารถซ่อน VFX
- Enemy -> แสดง
- Environment / Hazard -> แสดง
- หา owner ไม่ได้ -> แสดง
- จัด family ไม่ได้ -> แสดง

ดังนั้นถ้าระบบไม่มั่นใจ จะเลือก **KEEP VISIBLE** แทนการปิดผิด

---

## 2. ผลทดสอบสุดท้าย

### Live acceptance

ผ่านครบ 4 family:

| Family | Representative live case | Result |
|---|---|---|
| Projectile | Twister | PASS |
| AOE / Explosion | Whirling Slash AOE | PASS |
| Melee | Whirling Slash (`Melee + AOE`) | PASS |
| Triggered Effect | Vivid Stag / Impact / Collide | PASS |

Safety ที่ยืนยันใน Live Test:

- Twister ยังเคลื่อนที่และ gameplay ทำงานปกติ
- Vivid Stag entity ยังอยู่ แต่ VFX รอบตัวถูกซ่อนตาม scope
- Chilled Ground ยังเห็น
- Shocked Ground ยังเห็น
- Sacred Ground Trail ยังเห็น
- Unknown-owner effect ถูก preserve-visible

Final telemetry รอบ acceptance:

```text
exit_code=0
selectedFamilies=[AOE/Explosion:36,Melee:19,Projectile:76,TriggeredEffect:27]
projectileWrites=1075
effectAnimatedWrites=46
rendererWrites=1367
```

### Offline / packaged gates

```text
CTest: 3/3 PASS
PoE2EffectProbe Release: 0 warnings / 0 errors
V5CatalogBuilder --self-test: PASS
Packaged Visual Integration: PASS
SHA256 verification: PASS
```

รายละเอียดเต็ม: `docs/V5_FINAL_LIVE_REPORT_TH.md`

> หมายเหตุ: การผ่าน Live Gate หมายถึง architecture และ representative cases ของทั้ง 4 family ผ่าน ไม่ได้หมายความว่ามีการกดทดสอบสกิลทุกสกิลในเกมทีละตัว ระบบถูกออกแบบแบบ family/ownership based ไม่ใช่ hardcode รายชื่อสกิล

---

## 3. ไฟล์สำคัญในแพ็กเกจ

```text
CUSTOMER_HANDOFF_SKILL_EFFECT_FILTER/
|
|-- README.md                         <- เริ่มอ่านจากไฟล์นี้
|-- README_FIRST_TH.md                <- เอกสาร handoff เดิม
|-- SHA256SUMS.txt                    <- checksum สำหรับตรวจไฟล์
|
|-- runtime/
|   |-- SkillEffectFilter.dll         <- DLL สำหรับ Windows x64
|   |-- SkillEffectVisualIntegration.exe
|   |-- SkillEffectF9Demo.exe
|   `-- visual_evidence/
|
|-- lib/
|   `-- SkillEffectFilter.lib         <- import library C/C++
|
|-- include/
|   `-- SkillEffectFilter.h           <- Public C ABI
|
|-- source/                           <- source code + CMake + tests
|-- tests/                            <- deterministic tests
|
|-- docs/
|   |-- INTEGRATION_TH.md
|   |-- DESIGN_TH.md
|   |-- TEST_EVIDENCE_TH.md
|   `-- V5_FINAL_LIVE_REPORT_TH.md
|
|-- tools/
|   `-- V5CatalogBuilder.exe
|
|-- catalog/
|   |-- v5_resource_catalog.tsv
|   |-- V5_COVERAGE_REPORT_TH.md
|   `-- README_TH.md
|
`-- integration/PoE2/                <- reference/live validation integration
```

สำหรับการนำไปใช้จริง เจ้าของเกมต้องใช้หลัก ๆ เพียง:

- `runtime/SkillEffectFilter.dll`
- `lib/SkillEffectFilter.lib`
- `include/SkillEffectFilter.h`

ส่วน `source/`, `tests/`, `catalog/`, `integration/PoE2/` มีไว้สำหรับ audit, build, reference และ verification

---

## 4. วิธีใช้งานแบบสั้นที่สุด

### 4.1 เพิ่ม Header และ Library

ใน C/C++:

```cpp
#include "SkillEffectFilter.h"
```

Link กับ:

```text
SkillEffectFilter.lib
```

และวาง:

```text
SkillEffectFilter.dll
```

ไว้ในตำแหน่งที่ executable ของเกมสามารถโหลด DLL ได้

ก่อนใช้ แนะนำเช็ก ABI:

```cpp
if (Sef_GetAbiVersion() != SEF_ABI_VERSION) {
    // DLL/Header ไม่ตรงเวอร์ชัน
    return;
}
```

ABI ปัจจุบัน:

```text
SEF_ABI_VERSION = 1
```

---

## 5. Preset ที่แนะนำสำหรับโปรเจกต์นี้

Scope Final ของงานนี้คือ:

```cpp
Sef_ApplyPreset(SEF_PRESET_HIDE_LOCAL_COMBAT_VFX);
```

Preset นี้ตั้งใจซ่อนเฉพาะ:

```text
Owner = SELF
AND
Kind = Projectile / AOE / Impact / Melee / Triggered
```

เปิดกลับทั้งหมด:

```cpp
Sef_ApplyPreset(SEF_PRESET_PASS_THROUGH);
```

Preset อื่นที่มีใน SDK:

```text
SEF_PRESET_PASS_THROUGH
SEF_PRESET_HIDE_NONCRITICAL_SKILL_VFX
SEF_PRESET_HIDE_ALL_SKILL_VFX
SEF_PRESET_PERFORMANCE
SEF_PRESET_HIDE_LOCAL_COMBAT_VFX   <- ตัวที่แนะนำสำหรับ scope นี้
```

---

## 6. จุดที่ต้อง Merge เข้ากับระบบเกม

สิ่งสำคัญที่สุดคือ **อย่า merge filter เข้า gameplay ability logic**

ให้ merge ที่ชั้น VFX เช่น:

```text
Particle Spawn
Projectile Visual / Trail Spawn
Impact VFX
Explosion VFX
Melee Slash / Swing VFX
Triggered Visual Spawn
Effect Draw / Render Queue
```

ตำแหน่งที่ดีที่สุดคือ **ก่อน allocation/spawn ของ visual object**

### ตัวอย่างก่อน Merge

```cpp
void SpawnImpactEffect(const EffectData& effect) {
    SpawnParticle(effect);
}
```

### หลัง Merge

```cpp
void SpawnImpactEffect(const EffectData& effect) {
    SefEffectContext ctx{};
    ctx.struct_size = sizeof(ctx);
    ctx.abi_version = SEF_ABI_VERSION;
    ctx.effect_id = effect.stableId;
    ctx.kind_mask = SEF_KIND_IMPACT | SEF_KIND_AOE;
    ctx.owner_mask = ResolveEffectOwner(effect);
    ctx.flags = ResolveEffectFlags(effect);

    if (!Sef_ShouldRender(&ctx)) {
        return; // ข้ามเฉพาะ VFX
    }

    SpawnParticle(effect);
}
```

**ห้าม**ทำแบบนี้:

```cpp
if (!Sef_ShouldRender(&ctx)) {
    CancelSkill();
    CancelDamage();
    DeleteProjectileGameplayObject();
}
```

เพราะ filter มีหน้าที่ตัด **ภาพเท่านั้น**

---

## 7. Mapping Owner

เกมต้นทางควรเป็นผู้ตัดสิน owner เพราะมีข้อมูลที่แม่นที่สุด

```text
Local Player        -> SEF_OWNER_SELF
Party / Ally        -> SEF_OWNER_ALLY
Enemy / Monster     -> SEF_OWNER_ENEMY
Neutral             -> SEF_OWNER_NEUTRAL
Environment / Map   -> SEF_OWNER_ENVIRONMENT
หา owner ไม่ได้      -> SEF_OWNER_UNKNOWN
```

กฎสำคัญ:

```text
ไม่แน่ใจ = SEF_OWNER_UNKNOWN = KEEP VISIBLE
```

อย่าเดา owner จากชื่อ effect เพียงอย่างเดียว

---

## 8. Mapping 4 Family

### Projectile

```cpp
ctx.kind_mask = SEF_KIND_PROJECTILE;
```

ใช้กับ visual ของ projectile เช่น projectile particles/trail/body visual ตามระบบของเกม

**อย่าหยุด gameplay projectile entity**

### AOE / Explosion

```cpp
ctx.kind_mask = SEF_KIND_AOE | SEF_KIND_IMPACT;
```

ใช้กับ explosion, blast, impact, nova, area VFX

### Melee

```cpp
ctx.kind_mask = SEF_KIND_MELEE;
```

ใช้กับ slash, swing, strike, cleave, stab, slam, whirl ฯลฯ

หนึ่ง effect สามารถเป็นหลาย family พร้อมกันได้ เช่น:

```cpp
ctx.kind_mask = SEF_KIND_MELEE | SEF_KIND_AOE;
```

### Triggered Effect

```cpp
ctx.kind_mask = SEF_KIND_TRIGGERED;
```

ใช้กับ visual ที่เกิดอัตโนมัติจาก trigger/proc/on-hit/on-crit/on-kill หรือระบบ trigger ของเกม

---

## 9. Critical / Gameplay Essential Visual

SDK รองรับ flag:

```text
SEF_FLAG_CRITICAL_TELEGRAPH
SEF_FLAG_GAMEPLAY_ESSENTIAL
SEF_FLAG_PERSISTENT
SEF_FLAG_LOCAL_PLAYER
```

ถ้า visual เป็นข้อมูลสำคัญที่ผู้เล่นต้องเห็น ให้เกม mark flag ให้ถูกต้อง

โดยเฉพาะระบบอื่นที่ใช้ preset `HIDE_NONCRITICAL_SKILL_VFX`

---

## 10. วิธี Merge เข้ากับระบบเดิมแบบแนะนำ

### Step 1 — เพิ่ม dependency

นำ:

```text
include/SkillEffectFilter.h
lib/SkillEffectFilter.lib
runtime/SkillEffectFilter.dll
```

เข้า project/game build ของเจ้าของเกม

### Step 2 — สร้าง Adapter ชั้นเดียว

แนะนำอย่าเรียก SDK กระจายทั่วเกม ให้สร้าง adapter เช่น:

```cpp
bool ShouldSpawnGameVfx(const GameEffect& effect);
```

ภายใน adapter ทำหน้าที่:

1. Resolve owner
2. Resolve family/kind
3. Resolve critical flags
4. สร้าง `SefEffectContext`
5. เรียก `Sef_ShouldRender()`

จากนั้น VFX system ทั้งหมดเรียก adapter ตัวเดียว

### Step 3 — ต่อเข้าจุด spawn/draw กลาง

ถ้า engine มี central VFX manager ให้ต่อเพียงจุดเดียวก่อน spawn จะดีที่สุด

ถ้าไม่มี ให้เริ่มจาก 4 path ที่ต้องการ:

```text
Projectile VFX
Melee VFX
AOE/Explosion VFX
Triggered VFX
```

### Step 4 — เพิ่มเมนูเปิด/ปิด

ตัวอย่าง:

```cpp
void SetLocalCombatEffectsHidden(bool hidden) {
    Sef_ApplyPreset(hidden
        ? SEF_PRESET_HIDE_LOCAL_COMBAT_VFX
        : SEF_PRESET_PASS_THROUGH);
}
```

จะ map เป็น checkbox/menu/config ของเกมก็ได้

### Step 5 — อย่า Merge catalog เข้ากับ owner logic

`V5CatalogBuilder` และ `v5_resource_catalog.tsv` มีไว้ช่วยดู **family จาก resource path** เท่านั้น

Catalog **ไม่ใช่ ownership proof**

ลำดับที่ถูกต้องคือ:

```text
Game ownership data
        +
Family classification
        |
        v
Sef_ShouldRender
```

ไม่ใช่:

```text
ชื่อไฟล์เหมือน skill
        |
        v
เดาว่าเป็นของ Player แล้วปิดทันที   <- ห้าม
```

---

## 11. ตัวอย่าง Integration Function แบบครบ

```cpp
bool ShouldSpawnVfx(
    std::uint64_t effectId,
    std::uint64_t kind,
    std::uint32_t owner,
    std::uint32_t flags)
{
    SefEffectContext ctx{};
    ctx.struct_size = sizeof(ctx);
    ctx.abi_version = SEF_ABI_VERSION;
    ctx.effect_id = effectId;
    ctx.kind_mask = kind;
    ctx.owner_mask = owner;
    ctx.flags = flags;

    return Sef_ShouldRender(&ctx) != 0;
}
```

ใช้งาน:

```cpp
if (ShouldSpawnVfx(
        effect.id,
        SEF_KIND_MELEE | SEF_KIND_AOE,
        SEF_OWNER_SELF,
        SEF_FLAG_NONE)) {
    SpawnVfx(effect);
}
```

Enemy hazard:

```cpp
if (ShouldSpawnVfx(
        hazard.id,
        SEF_KIND_GROUND,
        SEF_OWNER_ENEMY,
        SEF_FLAG_CRITICAL_TELEGRAPH)) {
    SpawnHazardVfx(hazard);
}
```

V5 Local Combat preset จะไม่ซ่อน enemy hazard นี้

---

## 12. ถ้าใช้ CMake

ตัวอย่างแนวทาง:

```cmake
add_library(SkillEffectFilter SHARED IMPORTED)

set_target_properties(SkillEffectFilter PROPERTIES
    IMPORTED_IMPLIB "${CMAKE_SOURCE_DIR}/third_party/SkillEffectFilter/lib/SkillEffectFilter.lib"
    IMPORTED_LOCATION "${CMAKE_SOURCE_DIR}/third_party/SkillEffectFilter/runtime/SkillEffectFilter.dll"
    INTERFACE_INCLUDE_DIRECTORIES "${CMAKE_SOURCE_DIR}/third_party/SkillEffectFilter/include"
)

target_link_libraries(YourGameTarget PRIVATE SkillEffectFilter)
```

จากนั้น copy DLL ไปข้าง executable ตอน build/package ตามระบบ deployment ของเกม

---

## 13. วิธี Verify หลัง Merge

ให้ทดสอบอย่างน้อยตามลำดับนี้:

### Test A — Pass Through

```cpp
Sef_ApplyPreset(SEF_PRESET_PASS_THROUGH);
```

ทุก effect ต้องเหมือนก่อน merge

### Test B — Local Combat VFX

```cpp
Sef_ApplyPreset(SEF_PRESET_HIDE_LOCAL_COMBAT_VFX);
```

ควรได้:

```text
Local Projectile VFX        -> Hidden
Local AOE/Explosion VFX     -> Hidden
Local Melee VFX             -> Hidden
Local Triggered VFX         -> Hidden

Enemy VFX                   -> Visible
Dangerous Ground            -> Visible
Environment                 -> Visible
Unknown Owner               -> Visible
Aura/Buff/Support           -> Visible
```

### Test C — Gameplay Regression

ระหว่างที่ VFX ถูกซ่อน ต้องตรวจว่า:

```text
Skill execution      = Normal
Damage               = Normal
Hit detection        = Normal
Collision            = Normal
Projectile movement  = Normal
Network state        = Normal
Server state         = Normal
```

### Test D — เปิดกลับ

กลับเป็น:

```cpp
Sef_ApplyPreset(SEF_PRESET_PASS_THROUGH);
```

Visual ต้องกลับมาแสดงตามปกติ

---

## 14. Verification Tools ที่ให้มาด้วย

### Visual Integration

รัน:

```text
runtime/SkillEffectVisualIntegration.exe
```

ผลที่คาดหวัง:

```text
VISUAL_INTEGRATION=PASS
```

### Catalog Self Test

รัน:

```text
tools/V5CatalogBuilder.exe --self-test
```

ผลที่คาดหวัง:

```text
V5CatalogBuilder SELFTEST PASS
```

### ตรวจไฟล์ด้วย SHA256

รายการ hash อยู่ที่:

```text
SHA256SUMS.txt
```

ก่อนนำ package ไปใช้ production สามารถคำนวณ SHA256 ของไฟล์แล้วเทียบกับรายการนี้ได้

---

## 15. สิ่งที่ไม่ควรแก้ถ้าไม่มี requirement ใหม่

โปรเจกต์นี้ถือว่า **ปิดแล้ว** สำหรับ scope ปัจจุบัน

ไม่จำเป็นต้องขยาย keyword หรือ hardcode รายชื่อสกิลเพิ่มเพื่อไล่ให้ครบทุกสกิล

อย่าเปลี่ยน safety defaults เหล่านี้โดยไม่มี regression test ใหม่:

```text
Unknown owner       -> KEEP VISIBLE
Enemy               -> KEEP VISIBLE
Environment/Hazard  -> KEEP VISIBLE
Unselected family   -> KEEP VISIBLE
```

อย่าเปลี่ยน filter จาก visual-layer ไปตัด gameplay-layer

ถ้ามี patch เกมหรือ effect family ใหม่ในอนาคต ให้ treat เป็น requirement ใหม่และเปิด test cycle ใหม่ ไม่ควรแก้ V5 Final โดยไม่มีหลักฐาน

---

## 16. ขอบเขตของ `integration/PoE2`

โฟลเดอร์นี้เป็น **reference / live validation implementation** ที่ใช้พิสูจน์ V5 กับ PoE2 runtime ระหว่าง development

สำหรับเจ้าของเกมที่มี source และ VFX pipeline ของตัวเอง วิธี production ที่แนะนำคือ integrate ผ่าน Public SDK:

```text
SkillEffectFilter.h
SkillEffectFilter.lib
SkillEffectFilter.dll
Sef_ShouldRender()
```

ไม่จำเป็นต้องนำ external live probe ไปเป็น dependency ของ production game

---

## 17. สถานะส่งมอบ

```text
Project Status: FINAL / CLOSED
Final Gate: V5_LOCAL_COMBAT_LIVE_PASS
Requested Families: 4/4 representative live PASS
Safety Gate: PASS
Offline Tests: 3/3 PASS
Build: 0 warnings / 0 errors
Integrity: SHA256 PASS
```

ถ้าความต้องการของเกมยังเป็น scope ตามเอกสารนี้ **ไม่ต้องปรับระบบเพิ่มก่อนนำไป merge**

เอกสารอ้างอิงเพิ่มเติม:

- `docs/INTEGRATION_TH.md`
- `docs/DESIGN_TH.md`
- `docs/TEST_EVIDENCE_TH.md`
- `docs/V5_FINAL_LIVE_REPORT_TH.md`
- `catalog/V5_COVERAGE_REPORT_TH.md`

---

**Recommended production preset:**

```cpp
SEF_PRESET_HIDE_LOCAL_COMBAT_VFX
```

**Safety default:**

```text
Enemy / Environment / Hazard / Unknown Owner / Unselected Family = KEEP VISIBLE
```
