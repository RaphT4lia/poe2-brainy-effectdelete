# Test Evidence — POE2 Rune Reward Scanner

Final Gate: **`RUNE_REWARD_SCANNER_FINAL_PASS`**

## Build / Static Gate

- Release build: PASS
- Warnings: 0
- Errors: 0
- Windows x64 self-contained publish: PASS

## Catalog Gate

Self-test:

```text
RUNE_SCANNER_SELFTEST=PASS recipes=321 runes=34 rune12=Cyclonic uniqueOffers=321
```

Packaged runtime self-test หลัง publish: PASS เช่นกัน

## Price Gate

Live refresh ที่ทดสอบ:

- League: `Runes of Aldur`
- Cached items: 1,063
- Price cache integration: PASS
- Example verified during development: `Cyclonic Alloy ≈ 10.77 Ex`
- Missing/non-fixed reward → `N/A`

ราคาเป็น market snapshot และเปลี่ยนได้

## Representative Live Map

Map แรกที่มี Runeshape:

```text
monoliths=3
resolved=3
unresolved=0
```

ตัวอย่าง:

- Cold / 6 slots → Lesser Glacial Rune ≈ 75.62 Ex
- Tidal / 4 slots → Expansive Alloy ≈ 15.70 Ex
- Arcane / 3 slots → reward candidates resolve สำเร็จ

## Stress Map

Map ที่มีเสาจำนวนมาก:

```text
monoliths=9
resolved=9
unresolved=0
```

สแกนซ้ำหลายรอบแล้ว:

- จำนวน monolith คงที่ 9
- entity identity ของเสาคงที่ใน AreaInstance เดียวกัน
- holes คงที่
- anchor rune / position คงที่
- reward set คงที่
- price ranking คงที่

ตัวอย่าง top rewards ใน stress map:

1. Oath → 3x Greater Chaos Orb ≈ 350.63 Ex
2. Toxic → Ancient Rune of the Titan ≈ 148.71 Ex
3. Adaptive → 3x Chaos Orb ≈ 111.54 Ex

## Position Gate

Render position read บน stress map:

```text
positions=9/9 valid
```

ตัวอย่าง:

- Oath → Grid `856.5,317.5`
- Toxic → Grid `729.5,1093.5`
- Adaptive → Grid `1045.5,436.5`

## GUI Smoke Gate

Headless GUI parser/sort ใช้ code path เดียวกับ GUI จริง:

```text
GUI_SMOKE=PASS rows=9 sorted=true positions=9/9
```

Verified ranking:

```text
#1 Oath       350.6267 Ex
#2 Toxic      148.7138 Ex
#3 Adaptive   111.5354 Ex
#4 Adaptive    74.3569 Ex
#5 Fire        49.9909 Ex
#6 Sky         32.9916 Ex
#7 Prismatic   32.2240 Ex
#8 Prismatic   32.2240 Ex
#9 Adaptive    11.2108 Ex
```

Native WinForms GUI launched successfully and was visually accepted by the user

## Map-change Final UX Gate

ผู้ใช้เปลี่ยนไปแมพใหม่ แล้วกด `SCAN RUNES` เองจาก GUI

ผล GUI:

- 9 monolith rows
- old map rows ถูกแทนด้วยข้อมูลใหม่
- Entity IDs เปลี่ยน
- Grid positions เปลี่ยน
- ranking ตรงกับ Core
- selected Oath row แสดง reward details ถูกต้อง

Core scan หลังจากภาพ GUI:

```text
area=0x43DAD30B000
areaLevel=79
monoliths=9
resolved=9
unresolved=0
```

Top rows ที่ Core ยืนยันตรงกับ GUI:

1. Oath → `3x Greater Chaos Orb` ≈ 350.63 Ex → Grid `926.5,666.5`
2. Ward → `Warding Rune of Salvaging` ≈ 204.47 Ex → Grid `546.5,632.5`
3. Gasp → `Mind Rune` ≈ 49.99 Ex
4. Electrocuting → `Warding Rune of Reinforcement` ≈ 42.84 Ex
5. Sky → `Saqawal's Rune of the Sky` ≈ 32.99 Ex
6. Prismatic → `3x Gemcutter's Prism` ≈ 32.22 Ex
7. Moon → `Medved's Saga` ≈ 14.68 Ex
8. Adaptive → `6x Arcanist's Etcher` ≈ 11.21 Ex
9. Wisdom → `N/A`

Wisdom `N/A` ถูกต้อง เพราะ eligible rewards เป็น description-only random Unique Amulet/Belt/Ring ไม่ใช่ fixed market item

## Safety / Scope Gate

Current feature contract:

- `OpenProcess` read/query rights only
- `ReadProcessMemory`
- no `WriteProcessMemory`
- no injection
- no hooks
- no input automation
- no game-file modification

## Packaging Verification

Self-contained package `runtime/RuneRewardScanner.exe --self-test`:

```text
PASS
exit_code=0
```

หลัง publish มีการพยายามรัน live GUI smoke จาก runtime อีกครั้ง แต่ ณ ตอนนั้น `PathOfExileSteam.exe` ถูกปิดไปแล้ว จึงได้ `coreExit=3 / game not running` ซึ่งไม่ใช่ scanner regression; live final acceptance ข้างต้นถูกทำก่อนเกมปิดด้วย source build เดียวกับที่ publish

## Acceptance Boundary

PASS นี้ครอบคลุม build เกมที่ใช้ทดสอบ ณ วันที่ส่งมอบ, representative map, stress map, position, price integration, GUI และ map-change lifecycle

PoE2 patch ในอนาคตอาจเปลี่ยน offsets และต้อง revalidate
