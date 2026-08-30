# V5 Offline Catalog Coverage Report

## เป้าหมาย

V5 ปิดเฉพาะ visual ของ LocalPlayer ใน 4 family:

- TriggeredEffect
- AOE/Explosion
- Melee
- Projectile

Catalog นี้มีหน้าที่ช่วยจัด family จาก resource path เท่านั้น **ไม่ใช้ตัดสิน ownership** และไม่อนุญาตให้ปิด effect ด้วยตัวมันเอง

Runtime ต้องยืนยัน owner เป็น LocalPlayer ก่อนทุกครั้ง ถ้า owner ไม่ชัด / เป็น enemy / environment ให้ fail-open และคง visual ไว้

## แหล่งข้อมูลที่สแกน

อ่านแบบ read-only จาก:

`Path of Exile 2/Bundles2/Content`

สถานะ tree ที่มีอยู่ในเครื่อง ณ รอบนี้:

- files ทั้งหมด: 1,735
- resource ที่เข้า scope skill/effect catalog: 99
- หมายเหตุ: `Bundles2/Content` เป็น materialized subset/cache ไม่ใช่ resource ทั้งเกม จึง **ไม่ใช่ coverage 100% ของสกิลทั้งหมด**

## ผลรวม 99 resource

- AOE/Explosion: 15
- Melee: 5
- Projectile: 4
- TriggeredEffect: 0
- Other: 75

Scope hint:

- enemy_or_monster: 69
- noncombat_or_unselected: 2
- player_candidate: 28

ตัวเลข scope เป็นเพียง filename/path hint ไม่ใช่ owner proof

## Player-candidate subset 28 resource

- AOE/Explosion: 7
- Melee: 1
- Projectile: 2
- TriggeredEffect: 0
- Other: 18

ตัวอย่างที่ classifier จับได้:

- `cold_frostbomb/frostbomb.ao` -> AOE/Explosion
- `holy_consecrate/consecrate_nova.ao` -> AOE/Explosion
- `bow_spiralvolley/.../arrowvisibility.epk` -> Projectile
- `spear_bloodhunt/.../bloodhunt_spearfield.pet` -> Melee

ตัวอย่างที่ตั้งใจปล่อยเป็น Other เพราะข้อมูลจากชื่อไม่พอ:

- `lightninghurricane.ot`
- `firebeam_burning_large.epk`
- `storm_barrier.ao`
- `speardown.ao`
- `ground_effects/...`

คำอย่าง `storm`, `ground`, `beam` ไม่ถูกใช้เป็น broad suppression keyword เพราะอาจครอบคลุม family ที่ผู้ใช้ไม่ได้เลือกหรือ hazard ที่ควรเห็น

## Safety contract

Catalog row ทุกแถวมี `owner_verification_required=true`

ลำดับที่ V5 ต้องใช้จริง:

1. ยืนยัน LocalPlayer ownership จาก runtime
2. จัด family เป็นหนึ่งใน 4 กลุ่มที่อนุญาต
3. ถ้า Projectile -> suppress visual particle path โดยไม่หยุด projectile gameplay/movement
4. ถ้า TriggeredEffect / AOE-Explosion / Melee -> suppress เฉพาะ visual AO/components
5. ถ้า family=Other หรือ owner ไม่ยืนยัน -> KEEP VISIBLE

## Gate ล่าสุด

- SDK/unit/visual/catalog CTest: 3/3 PASS
- PoE2EffectProbe Release build: 0 warnings / 0 errors
- V5CatalogBuilder self-test: PASS
- Offline game-content catalog build: PASS
- PoE2 live Projectile: PASS — `Twister` visual suppressed while movement/gameplay remained normal
- PoE2 live AOE/Explosion: PASS — `whirlingSlash_AoE.ao` / owned impact visuals suppressed
- PoE2 live Melee: PASS — multi-family tagging identified `Whirling Slash` as `Melee + AOE`
- PoE2 live Triggered Effect: PASS — `VividStag.ao`, `VividStag_Impact.ao`, and `VividStag_Collide.ao` observed as LocalPlayer-owned Triggered VFX; surrounding VFX suppressed while the Vivid Stag gameplay entity remained
- PoE2 live hazard preservation: PASS — chilled/shocked ground and preserved ground trail remained visible
- Final gate: **V5_LOCAL_COMBAT_LIVE_PASS**

## Acceptance boundary

ทั้ง 4 family มี representative live evidence แล้ว แต่ไม่ได้หมายความว่าสกิล 100+ รายการถูกยิงทดสอบทีละสกิล ระบบจงใจใช้ ownership + family classification แทน per-skill hardcode

Family ที่ถูกจัดเป็น `Other` หรือ owner ไม่ยืนยัน จะไม่ถูกปิดจนกว่าจะมีหลักฐานเพิ่ม ไม่ควรขยาย keyword แบบกว้างเพื่อไล่ coverage เพราะจะเพิ่ม false positive
