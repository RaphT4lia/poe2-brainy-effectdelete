# Test Evidence — Skill Effect Filter

## สถานะปัจจุบัน

- Core API / policy tests: PASS
- Actual draw-call visual integration harness: PASS
- Packaged DLL visual integration: PASS
- F9 ON → OFF → ON runtime toggle demo: PASS
- V5 Local Combat preset (`Triggered`, `AOE/Explosion`, `Melee`, `Projectile`, owner=`SELF` only): PASS in deterministic policy + visual harness
- PoE2 live V5 — Projectile: LIVE PASS (Twister visual hidden, projectile movement/gameplay preserved)
- PoE2 live V5 — AOE/Explosion: LIVE PASS (Whirling Slash AOE / impact visual hidden)
- PoE2 live V5 — Melee: LIVE PASS (Whirling Slash classified multi-family `Melee + AOE`; targeted visual hidden)
- PoE2 live V5 — Triggered Effect: LIVE PASS (Vivid Stag entity remained, surrounding triggered VFX hidden; gameplay entity preserved)
- PoE2 live safety gate: PASS — `grd_Chilled01`, `grd_Shocked01`, `Sacred_GroundTrail`, enemy/environment/unknown-owner visuals remained visible
- Final live gate: **V5_LOCAL_COMBAT_LIVE_PASS**
- Built-in packaged SDK callback gate remains separate from the external PoE2 live probe evidence above

## Visual Integration Gate

Harness สร้าง offscreen renderer จริงบน Windows และให้ visual 3 กลุ่มผ่าน `Sef_ShouldRender()` ก่อน draw:

1. Ally impact — non-critical
2. Enemy ground telegraph — critical
3. Self cosmetic aura — non-critical

Base actor/gameplay geometry ถูกวาดนอก filter เพื่อยืนยันว่าการปิด effect ไม่ได้ตัด scene/gameplay object ทั้งหมด

ผลจาก DLL ใน customer runtime package:

```text
ON drawn=3 evaluated=3 allowed=3 suppressed=0 preserved=0 pixel_hash=0x2620d1cd46672a1b
REDUCED drawn=1 evaluated=3 allowed=1 suppressed=2 preserved=1 pixel_hash=0x16cbff1c2b4fc9f3
OFF drawn=0 evaluated=3 allowed=0 suppressed=3 preserved=0 pixel_hash=0x8ce79a0e5b77d243
ON_AGAIN drawn=3 evaluated=3 allowed=3 suppressed=0 preserved=0 pixel_hash=0x2620d1cd46672a1b
V5_LOCAL_COMBAT drawn=5 evaluated=9 allowed=5 suppressed=4 preserved=0 pixel_hash=0x44a54f028a3ba6d3
VISUAL_INTEGRATION=PASS
```

Interpretation:

- ON แสดง visual ทั้ง 3
- REDUCED ซ่อน non-critical 2 รายการและคง critical telegraph 1 รายการ
- OFF ซ่อน visual ทั้ง 3
- ON_AGAIN กลับมาเหมือน ON เดิมแบบ bit-for-bit ตาม pixel hash
- V5_LOCAL_COMBAT ใช้ preset `SEF_PRESET_HIDE_LOCAL_COMBAT_VFX` และประเมิน visual 9 รายการ: suppress 4 รายการของ LocalPlayer (`Projectile`, `AOE/Explosion`, `Melee`, `Triggered`) และคง 5 รายการที่ไม่ควรถูกซ่อน (`Enemy Ground/AOE`, `Enemy Projectile`, `Self Aura`, `Self Buff`, `Unknown-owner AOE`)

ภาพหลักฐาน:

- `runtime/visual_evidence/01_effects_on.bmp`
- `runtime/visual_evidence/02_effects_reduced.bmp`
- `runtime/visual_evidence/03_effects_off.bmp`
- `runtime/visual_evidence/04_effects_on_again.bmp`
- `runtime/visual_evidence/05_v5_local_combat.bmp`

## F9 Toggle Gate

เพิ่ม `runtime/SkillEffectF9Demo.exe` เพื่อจำลอง integration แบบ input handler ของเกม โดยเริ่มต้น ON และ toggle preset เมื่อได้รับ F9 หนึ่งครั้งต่อหนึ่ง key press

ทดสอบ runtime จริงตามลำดับ:

```text
START  -> Skill Effect Filter - F9 Demo - EFFECTS ON
F9 #1  -> Skill Effect Filter - F9 Demo - EFFECTS OFF
F9 #2  -> Skill Effect Filter - F9 Demo - EFFECTS ON
```

Gate: `F9_EFFECT_TOGGLE_ON_OFF_ON = PASS`

## สิ่งที่ผลนี้พิสูจน์

พิสูจน์ว่า `SkillEffectFilter.dll` สามารถควบคุมการสร้างภาพจริงได้เมื่อถูกเรียกอยู่ก่อน draw/spawn visual และ runtime toggle สามารถคืนภาพกลับสู่สถานะเดิมได้

## สิ่งที่ผลนี้ยังไม่พิสูจน์

ยังไม่พิสูจน์ว่า built-in skill effects ของเกมผู้ว่าจ้างจะหายทันทีโดยไม่เชื่อม DLL เข้ากับ effect-spawn/render callback ของเกม เพราะ SDK ถูกออกแบบเป็น component สำหรับเจ้าของเกม integrate เอง ไม่ได้ค้นหรือแก้ renderer ของเกมโดยอัตโนมัติ

Final in-game acceptance ต้องทำหลังมี integration point จริง โดยใช้ ON → OFF → ON พร้อมตรวจ gameplay regression
