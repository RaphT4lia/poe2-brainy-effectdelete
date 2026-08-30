# วิธีเชื่อม Skill Effect Filter เข้ากับเกม

## 1. จุดที่เหมาะที่สุด

ให้เรียก filter ก่อนระบบเกมสร้าง visual effect จริง เช่นก่อน:

- spawn particle/VFX object
- enqueue projectile trail visual
- create impact effect
- create ground decal/ground VFX
- attach aura/buff visual
- spawn cosmetic skill visual

หลักการ:

```text
Gameplay event
   ↓
Build effect context
   ↓
Sef_ShouldRender(context)
   ├─ 1 → สร้าง VFX ตามปกติ
   └─ 0 → ข้ามเฉพาะ visual creation
```

อย่าตัด gameplay object, damage logic, collision, server state หรือ skill execution ออกพร้อมกับ VFX

## 2. สร้าง Context

เจ้าของเกม map ข้อมูลภายในเกมเข้ากับ:

- `effect_id` — stable id/hash ของ effect ถ้ามี
- `kind_mask` — ประเภท visual
- `owner_mask` — ใครเป็นต้นทาง
- `flags` — ความสำคัญของ visual

ตัวอย่าง:

```cpp
SefEffectContext ctx{};
ctx.struct_size = sizeof(ctx);
ctx.abi_version = SEF_ABI_VERSION;
ctx.effect_id = myEffectDefinitionId;
ctx.kind_mask = SEF_KIND_IMPACT;
ctx.owner_mask = SEF_OWNER_ALLY;
ctx.flags = 0;

if (Sef_ShouldRender(&ctx)) {
    SpawnImpactVfx(...);
}
```

## 3. Critical / Gameplay Essential

ถ้า effect เป็นข้อมูลที่ผู้เล่นจำเป็นต้องเห็น ให้ mark:

- `SEF_FLAG_CRITICAL_TELEGRAPH`
- หรือ `SEF_FLAG_GAMEPLAY_ESSENTIAL`

Preset `HIDE_NONCRITICAL_SKILL_VFX` จะคงสองกลุ่มนี้ไว้

## 4. แนะนำ UI ของเกม

เจ้าของเกมสามารถสร้างเมนู:

- Skill Effects: On / Reduced / Off
- Show Self Effects
- Show Ally Effects
- Show Enemy Critical Effects
- Show Environmental Effects

mapping ตัวอย่าง:

- On → `SEF_PRESET_PASS_THROUGH`
- Reduced → `SEF_PRESET_HIDE_NONCRITICAL_SKILL_VFX`
- Off → `SEF_PRESET_HIDE_ALL_SKILL_VFX`
- Local Combat VFX → `SEF_PRESET_HIDE_LOCAL_COMBAT_VFX`

สำหรับ Local Combat VFX ให้ map เฉพาะ visual ของผู้เล่นเองเป็น `SEF_OWNER_SELF` และใช้ kind `SEF_KIND_PROJECTILE`, `SEF_KIND_IMPACT | SEF_KIND_AOE`, `SEF_KIND_MELEE`, หรือ `SEF_KIND_TRIGGERED` ตามประเภทจริงของ effect; ถ้า owner ไม่ชัดให้ใช้ `SEF_OWNER_UNKNOWN` เพื่อ fail-open และคงภาพไว้

## 5. F9 Toggle แบบง่าย

ถ้าต้องการใช้งานแบบง่ายเหมือน switch ในเกม ให้เก็บ boolean หนึ่งตัวไว้ใน game/UI layer แล้ว toggle เมื่อได้รับ F9 แบบ edge-triggered (หนึ่งครั้งต่อหนึ่งการกด):

```cpp
bool effectsOff = false;

void OnKeyPressed(int key) {
    if (key != VK_F9) {
        return;
    }

    effectsOff = !effectsOff;
    Sef_ApplyPreset(effectsOff
        ? SEF_PRESET_HIDE_ALL_SKILL_VFX
        : SEF_PRESET_PASS_THROUGH);
}
```

อย่า toggle ทุก frame ขณะที่ F9 ยังถูกกดค้าง เพราะสถานะจะสลับไปมารัว ๆ; ใช้ event/PressedOnce ของ input system เดิมของเกม

แพ็กเกจมี `runtime/SkillEffectF9Demo.exe` สำหรับดูพฤติกรรมนี้: เริ่มที่ ON, กด F9 เป็น OFF, กด F9 อีกครั้งกลับเป็น ON และกด ESC เพื่อปิด demo

## 6. Performance

`Sef_ShouldRender()` ควรถูกเรียกก่อน allocation ของ particle/VFX object

mask หลักใช้ atomic และออกแบบให้เหมาะกับ hot path

ราย-effect override ใช้ shared lock เฉพาะเมื่อมี `effect_id`

ถ้าเกมมี effect id จำนวนมากและต้องการ override จำนวนมาก ควร benchmark บน workload จริงก่อนเพิ่ม rule จำนวนมาก

## 7. ABI

เช็ก `Sef_GetAbiVersion()` ก่อนเชื่อม DLL เวอร์ชันใหม่

`SefEffectContext` และ `SefStats` มี `struct_size` + `abi_version` เพื่อรองรับการเพิ่ม field ในอนาคตโดยไม่ทำลาย integration เดิมทันที

## 8. Gate ก่อนนำขึ้นเกมจริง

ในแพ็กเกจมี `SkillEffectVisualIntegration.exe` สำหรับพิสูจน์ว่า filter ตัด draw call จริงและเปิดกลับได้ โดยรันกับ `SkillEffectFilter.dll` ที่อยู่โฟลเดอร์เดียวกัน

หลังเจ้าของเกมเชื่อม callback เข้ากับ VFX pipeline จริง ให้ทดสอบสกิลเดิมในสถานการณ์เดียวกันตามลำดับ:

```text
Effects On  -> VFX ต้องแสดง
Effects Off -> VFX เป้าหมายต้องหาย
Effects On  -> VFX ต้องกลับมา
```

พร้อมตรวจว่าระหว่าง `Effects Off`:

- skill execution ยังทำงาน
- damage/hit/collision ยังทำงานตามเดิม
- network/server state ไม่เปลี่ยน
- preset Reduced ยังคง critical telegraph ที่ถูก mark ไว้

ถ้า ON/OFF เปลี่ยนแค่ค่าจาก `Sef_ShouldRender()` แต่ VFX ในเกมยังไม่เปลี่ยน แปลว่าจุด integration ยังไม่ได้อยู่ก่อน visual spawn/draw ที่แท้จริง ต้องย้าย callback ไปยัง effect pipeline ที่ถูกต้อง ไม่ควรใช้ผล filter ไปตัด gameplay logic แทน
