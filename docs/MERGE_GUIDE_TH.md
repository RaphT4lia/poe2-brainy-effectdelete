# Merge Guide — POE2 Rune Reward Scanner

เอกสารนี้สำหรับทีมที่ต้องการนำ Rune Reward Scanner ไปเชื่อมกับระบบหลักของตัวเอง

## แนวทางที่แนะนำ

เริ่มจากรัน `runtime/RuneRewardScanner.exe --gui` แยกก่อน เพื่อยืนยันว่า environment ของเครื่องปลายทางอ่านเกมได้เหมือนเครื่องทดสอบ จากนั้นค่อยเลือกว่าจะคงเป็น external tool หรือ merge source เข้าระบบหลัก

## Option A — External Sidecar

เหมาะสำหรับทดสอบเร็วที่สุดและลด coupling

```text
Main System
   ↓ launch / request scan
RuneRewardScanner.exe
   ↓
PoE2 read-only scan
   ↓
structured GUI_JSON / console result
```

ข้อดี:

- ไม่ต้องแตะ memory layer ของระบบหลัก
- update scanner แยกได้เมื่อ PoE2 offset เปลี่ยน
- debug ง่าย

หากระบบหลักจะ parse output ให้ parseเฉพาะบรรทัด `GUI_JSON ` ซึ่งเป็น structured JSON อย่า parse ข้อความมนุษย์จากบรรทัด `MONOLITH` / `OFFER`

## Option B — Source-level Integration

แนะนำให้ refactor source เป็น layers ดังนี้:

```text
PoE2MemoryReader / RuneScannerCore
        ↓
List<MonolithRow>
        ├─ RuneCatalog
        ├─ PriceResolver
        └─ Position
        ↓
Host UI / Overlay / API
```

### ไฟล์และหน้าที่

`Program.cs`
- OpenProcess แบบ read-only
- GameState / InGameState / AreaInstance resolution
- Awake + Sleeping entity enumeration
- Expedition2Encounter filtering
- StateMachine → RuneStation decoding
- Render position read
- สร้าง MonolithRow + OfferRow

`RuneCatalog.cs`
- โหลด `data/expedition2_recipes.json`
- rune names
- recipe eligibility
- reward candidates

`PriceResolver.cs`
- price refresh
- league detection
- disk cache
- reward name → Exalted value

`GuiModels.cs`
- DTO ที่ควรใช้เป็น boundary ระหว่าง scanner core กับ UI

`RuneScannerGui.cs`
- WinForms GUI
- sort by best price
- selected-row details

### วิธี merge ที่สะอาด

1. ย้าย logic ใน `ScanOnce` จาก `Program.cs` ไปเป็น class เช่น `RuneScannerService`
2. ให้ method คืน `List<MonolithRow>` แทนการพิมพ์ console
3. Inject `RuneCatalog` และ `PriceResolver` เข้า service
4. ให้ host UI ของระบบเจ้าของ bind กับ `MonolithRow` โดยตรง
5. เก็บ console/JSON mode ไว้เป็น diagnostic tool ถ้าต้องการ

ตัวอย่าง interface ที่แนะนำ:

```csharp
public interface IRuneScannerService
{
    RuneScanResult Scan(int? processId = null);
}

public sealed record RuneScanResult(
    int AreaLevel,
    int MonolithCount,
    int Resolved,
    int Unresolved,
    IReadOnlyList<MonolithRow> Rows);
```

นี่เป็นคำแนะนำ integration ไม่ใช่ requirement ของ runtime ปัจจุบัน

## Runtime Data ที่ห้ามลืม

ต้อง deploy:

`data/expedition2_recipes.json`

Price cache อยู่ที่:

`cache/prices.json`

cache สามารถสร้างใหม่ได้ด้วย price refresh แต่ recipe catalog เป็น input ที่ scanner ต้องมี

## Read-only Contract

รักษา process rights:

- `PROCESS_VM_READ`
- `PROCESS_QUERY_INFORMATION`

ชุดนี้ไม่ต้องการ `WriteProcessMemory`, injection, hook หรือ input automation เพื่อทำ feature ปัจจุบัน

## Map lifecycle

ทุกครั้งที่ scan:

1. resolve AreaInstance ปัจจุบันใหม่
2. enumerate Awake + Sleeping ใหม่
3. สร้าง row set ใหม่
4. replace UI rows เดิม

อย่า append rows จาก map ก่อนหน้าโดยไม่ clear เพราะ entity address ใช้ข้าม AreaInstance ไม่ได้

## Price lifecycle

- ใช้ disk cache ระหว่าง scan
- refresh ราคาเป็น operation แยก
- อย่าทำ network request ทุก frame / ทุก entity
- market price เป็น snapshot ไม่ใช่ค่าคงที่
- missing/non-fixed reward ต้อง preserve `N/A`

## Patch handling

Memory offsets มีโอกาสเปลี่ยนหลัง PoE2 patch

หลัง update ให้ทำ acceptance อย่างน้อย:

1. scanner attach ได้
2. AreaInstance / local player validate ผ่าน
3. map ที่รู้ว่ามี Runeshape ต้อง `monoliths > 0`
4. `resolved` ควรตรงกับจำนวนเสา
5. holes อยู่ช่วงสมเหตุผล
6. anchor/rune name ไม่ผิดปกติ
7. positions อยู่ในขอบเขตแมพ
8. scan ซ้ำ 2-3 รอบแล้ว entity/rune/reward ของเสาคงที่

ถ้า validation เหล่านี้ไม่ผ่าน ให้ถือว่า offset stale และ re-research ก่อนใช้งานจริง

## Build Source

ต้องการ Windows + .NET 8 SDK

```powershell
dotnet build RuneRewardScanner.csproj -c Release
```

Self-test:

```powershell
dotnet run -c Release -- --self-test
```

GUI:

```powershell
dotnet run -c Release -- --gui
```

## License

อ่าน `../THIRD_PARTY_NOTICES.md` และ `../licenses/POE2Radar-MIT.txt` ก่อนนำ source ไป redistribute/merge
