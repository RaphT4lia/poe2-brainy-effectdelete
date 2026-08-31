# POE2 Rune Reward Scanner — Customer Handoff

สถานะส่งมอบ: **FINAL LIVE PASS**

Final Gate: `RUNE_REWARD_SCANNER_FINAL_PASS`

โปรแกรมนี้ใช้สำหรับสแกน Runeshape / Expedition2 monolith ใน Path of Exile 2 แล้วแสดงว่าเสาแต่ละต้นมีสูตร Reward อะไรบ้าง, Reward ที่มีราคาสูงสุดคืออะไร, ราคาตลาดประมาณเท่าไร และตำแหน่ง Grid X,Y ของเสาอยู่ที่ไหน

---

## 1. วิธีทดสอบเร็วที่สุด

1. เปิด `Path of Exile 2`
2. เข้า Character และเข้าแมพที่มี Runeshape / เสารูน
3. รอแมพโหลดเสร็จ
4. ดับเบิลคลิก `START_GUI.cmd`
5. กด `SCAN RUNES`
6. ตารางจะเรียงเสาจาก Reward ที่มีราคาสูงสุดลงมาต่ำสุด
7. คลิกแถวของเสาที่ต้องการเพื่อดู Reward candidates ทั้งหมดด้านล่าง

ถ้าต้องการอัปเดตราคาตลาด ให้กด `REFRESH PRICES` แล้วสแกนใหม่

> ตัว runtime เป็น Windows x64 self-contained ไม่จำเป็นต้อง build source ก่อนใช้ทดสอบ

---

## 2. สิ่งที่ GUI แสดง

- Rune หลักของเสา
- จำนวน Slots / holes
- Best Reward
- Best Price
- Grid X,Y
- จำนวน Reward offers
- Collected state
- Entity address สำหรับ debug
- รายละเอียดสูตร Rune และ Reward ทั้งหมดของเสาที่เลือก

ถ้า Reward เป็นชนิดสุ่ม เช่น `Unique Ring`, `Unique Amulet`, `Random Currency` หรือเป็น description-only ที่ไม่มี fixed item price ระบบจะแสดง `N/A` แทนการเดาราคา

---

## 3. ระบบทำงานอย่างไร

```text
PathOfExileSteam.exe
        ↓ ReadProcessMemory เท่านั้น
GameState → InGameState → AreaInstance
        ↓
Awake + Sleeping entity maps
        ↓
Metadata/MiscellaneousObjects/Expedition2/Expedition2Encounter
        ↓
StateMachine → RuneStation
        ↓
hole count + anchor rune + anchor position
        ↓
local expedition2_recipes.json
        ↓
Reward candidates
        ↓
PriceResolver / local price cache
        ↓
GUI เรียง Best Reward จากแพงสุดลงมา
```

ตัวโปรแกรมเปิด process ด้วยสิทธิ์อ่าน (`PROCESS_VM_READ` + `PROCESS_QUERY_INFORMATION`) และไม่มี `WriteProcessMemory`

ขอบเขตปัจจุบัน:

- Read-only memory scan
- ไม่มี injection
- ไม่มี hook
- ไม่มี auto-click
- ไม่มีการเดิน/โจมตีแทนผู้เล่น
- ไม่มีการแก้ไฟล์เกม

---

## 4. Price Data

ราคาถูก cache ไว้ใน:

`runtime/cache/prices.json`

ระบบรองรับการ refresh จาก public market data และเก็บ cache ลงดิสก์ เพื่อไม่ยิง API ทุกครั้งที่กด Scan

ราคาตลาดเปลี่ยนได้ตลอด จึงไม่ควรถือค่าที่เห็นว่าเป็นราคาตายตัว

หาก item หา price ไม่เจอ ระบบจะแสดง `N/A`

---

## 5. โครงสร้างแพ็กเกจ

```text
CUSTOMER_HANDOFF_POE2_RUNE_REWARD_SCANNER/
├─ README_FIRST_TH.md
├─ START_GUI.cmd
├─ THIRD_PARTY_NOTICES.md
├─ SHA256SUMS.txt
│
├─ runtime/
│  ├─ RuneRewardScanner.exe
│  ├─ data/expedition2_recipes.json
│  └─ cache/prices.json
│
├─ source/
│  ├─ Program.cs
│  ├─ RuneCatalog.cs
│  ├─ PriceResolver.cs
│  ├─ GuiModels.cs
│  ├─ RuneScannerGui.cs
│  ├─ RuneRewardScanner.csproj
│  └─ data/expedition2_recipes.json
│
├─ docs/
│  ├─ GATE_STATUS.md
│  ├─ RESEARCH_NOTES.md
│  ├─ MERGE_GUIDE_TH.md
│  └─ TEST_EVIDENCE_TH.md
│
└─ licenses/
   └─ POE2Radar-MIT.txt
```

---

## 6. วิธี Merge เข้าระบบอื่น

อ่าน `docs/MERGE_GUIDE_TH.md` ก่อนเริ่ม Merge

โดยสรุปมี 2 ทาง:

### ทาง A — External Sidecar

คง `RuneRewardScanner.exe` เป็นโปรแกรมแยก แล้วให้ระบบหลักเรียก/อ่านผลจาก scanner

เหมาะกับการทดสอบเร็วและลดผลกระทบกับระบบหลัก

### ทาง B — Source-level Integration

นำ source ไปใช้โดยแบ่งหน้าที่:

- `Program.cs` — read-only memory scanner / entity + RuneStation decoder
- `RuneCatalog.cs` — recipe resolver
- `PriceResolver.cs` — price API + cache
- `GuiModels.cs` — structured DTO สำหรับ GUI
- `RuneScannerGui.cs` — WinForms UI
- `data/expedition2_recipes.json` — recipe catalog ที่ runtime ต้องมี

แนะนำให้แยก scanner core ออกจาก `Program.cs` เป็น service/class ที่คืน `MonolithRow` หรือ DTO โดยตรง แล้วให้ GUI/ระบบของเจ้าของเรียก service นี้ แทนการ parse console text

**อย่าเปลี่ยน read-only process access เป็น write access หากไม่จำเป็น**

---

## 7. ผลทดสอบที่ผ่านแล้ว

- Release build: PASS — 0 warnings / 0 errors
- Catalog self-test: PASS
- 321 recipes
- 34 runes
- Representative live map: 3 monoliths → resolved 3/3
- Stress map: 9 monoliths → resolved 9/9, unresolved 0
- Stress scan ซ้ำหลายรอบ → identity / holes / anchor / rewards คงที่
- Position read → 9/9 valid
- GUI smoke → 9 rows / sorted correctly / positions 9/9
- User visual GUI acceptance → PASS
- Map change refresh → PASS, old entity/position set ถูกแทนด้วยข้อมูลแมพใหม่
- Final new-map Core verification → 9/9 resolved / unresolved 0
- Packaged self-contained runtime self-test → PASS

รายละเอียดเต็มอยู่ใน `docs/TEST_EVIDENCE_TH.md`

---

## 8. สิ่งที่ต้องระวังหลังเกม Update

Offset / structure ของ PoE2 สามารถเปลี่ยนตาม patch ได้

ถ้าเกมอัปเดตแล้วเกิดอาการ:

- Scan ไม่เจอเสาทั้งที่มีเสา
- `resolved=0`
- จำนวนเสาผิดปกติ
- Rune/position ดูไม่สมเหตุผล

ให้หยุดใช้งานผลลัพธ์นั้นและ revalidate offsets ก่อน ไม่ควรเดาหรือฝืนใช้ offset เก่า

Price cache กับ memory offsets เป็นคนละส่วนกัน: ราคายัง refresh ได้แม้ offset เกมเปลี่ยน แต่ scanner memory อาจต้อง update

---

## 9. Third-party / License

มีการศึกษาและ reimplement technical reference จาก `Sikaka/POE2Radar` ภายใต้ MIT License และใช้ `expedition2_recipes.json` ตามรายละเอียดใน `THIRD_PARTY_NOTICES.md`

สำเนา MIT License อยู่ใน `licenses/POE2Radar-MIT.txt`

---

## 10. Acceptance Boundary

ชุดนี้ผ่าน live representative + stress + map-change acceptance บน build เกมที่ใช้ทดสอบ ณ วันที่ส่งมอบ

ไม่ได้หมายความว่าจะทำงานตลอดไปโดยไม่ต้อง update หลัง PoE2 patch และไม่ได้รับประกันราคาตลาดคงที่

สำหรับ build เกมที่ทดสอบ: **Ready for owner testing / integration**
