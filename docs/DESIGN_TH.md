# Design Notes — Skill Effect Filter SDK

## Design goals

1. ตัวกรองแยกออกจาก gameplay logic
2. ค่าเริ่มต้น fail-open/pass-through
3. รองรับ runtime toggle
4. owner/game code เป็นคนจัดประเภท effect เพราะมีข้อมูล semantic ที่แม่นที่สุด
5. มี safety classification เพื่อไม่ซ่อน critical telegraph โดยไม่ตั้งใจ
6. ไม่ผูกกับ renderer API ใด API หนึ่ง

## Decision order

`Sef_ShouldRender()` ตัดสินตามลำดับ:

1. context ใช้ไม่ได้ → allow
2. filter disabled → allow
3. preserve flag ตรง → allow
4. per-effect override → allow/suppress
5. kind + owner policy → suppress
6. อย่างอื่น → allow

## เหตุผลที่แยก Gameplay กับ Visual

ระบบปิด effect ควรตัดเฉพาะ visual creation

ไม่ควรหยุด:

- skill execution
- damage
- hit detection
- collision
- timing
- network messages
- server-side state

จึงควร integrate ในชั้น effect/VFX pipeline ไม่ใช่ชั้น gameplay ability

## Threading

ค่าหลักเป็น atomic เพื่อให้เปลี่ยนเมนูได้ runtime โดยไม่ล็อก hot path ทั้งหมด

override map ใช้ `shared_mutex` เพื่อรองรับ read หลาย thread

## Safe default

Recommended preset คือ `HIDE_NONCRITICAL_SKILL_VFX` เพราะลด visual load แต่ยัง preserve telegraph/gameplay-essential effects

ถ้าเจ้าของเกมต้องการ Off แบบเต็ม สามารถใช้ `HIDE_ALL_SKILL_VFX` หรือปรับ preserve mask เองได้

## V5 Local Combat preset

`SEF_PRESET_HIDE_LOCAL_COMBAT_VFX` เป็น preset แบบ owner-scoped สำหรับกรณีที่ต้องการซ่อนเฉพาะเอฟเฟกต์การต่อสู้ของผู้เล่นเอง โดย suppress เฉพาะ kind ต่อไปนี้เมื่อ `owner_mask` มี `SEF_OWNER_SELF`:

- `SEF_KIND_PROJECTILE`
- `SEF_KIND_IMPACT` / `SEF_KIND_AOE` สำหรับ AOE/Explosion
- `SEF_KIND_MELEE`
- `SEF_KIND_TRIGGERED`

Preset นี้ไม่ suppress `Aura`, `Buff`, `Summon`, `Environmental`, enemy/ally/neutral หรือ `SEF_OWNER_UNKNOWN` โดย default จึงเป็น fail-open สำหรับ effect ที่หา owner ไม่ได้ และไม่ทำให้ enemy/environment hazard หายเพียงเพราะใช้ visual family เดียวกัน
