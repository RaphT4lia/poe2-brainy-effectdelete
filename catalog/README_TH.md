# V5 Catalog

ไฟล์ในโฟลเดอร์นี้เป็นตัวช่วยจัด resource path เข้า V5 family แบบ offline

## ไฟล์

- `v5_resource_catalog.tsv` — catalog ที่สร้างจาก `Bundles2/Content` ของเกมเวอร์ชันที่ติดตั้งอยู่
- `V5_COVERAGE_REPORT_TH.md` — รายงาน coverage และข้อจำกัด
- `../tools/V5CatalogBuilder.exe` — ตัวสร้าง catalog

## วิธีรันใหม่หลังเกมอัปเดต

```text
V5CatalogBuilder.exe "<Path of Exile 2>/Bundles2/Content" "<output>/v5_resource_catalog.tsv"
```

## กฎสำคัญ

Catalog บอกได้เพียง family จาก resource path และ confidence เท่านั้น

**ห้ามใช้ catalog เป็น owner proof**

ก่อน suppress visual จริง runtime ต้องยืนยันว่า effect เป็นของ LocalPlayer ถ้ายืนยันไม่ได้ให้ KEEP VISIBLE

V5 เลือกปิดเฉพาะ:

- TriggeredEffect
- AOE/Explosion
- Melee
- Projectile

อื่น ๆ รวมถึง `Other`, enemy, environment และ unknown owner ต้องปล่อยให้แสดง
