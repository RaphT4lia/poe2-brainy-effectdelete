# Gate Status

## Build

- Release build: PASS
- Warnings: 0
- Errors: 0

## Gate 1 — Rune Scanner

Status: **LIVE + STRESS PASS**

- Catalog self-test: PASS
- Recipes: 321
- Rune rows: 34
- Read-only attach to live `PathOfExileSteam.exe`: PASS
- Awake + Sleeping entity maps: PASS
- Representative map: 3 monoliths, resolved 3/3, unresolved 0
- Stress map: 9 monoliths, resolved 9/9, unresolved 0
- Repeated stress scans: monolith identity / holes / anchor / offers remained stable
- Render position read: 9/9 valid

## Gate 2 — Price Resolver

Status: **PASS**

- Current softcore league: `Runes of Aldur`
- poe.ninja refresh: PASS
- Cached priced items: 1,063
- Cache-backed scan: PASS
- Unknown/non-market reward: `N/A` instead of guessed value

Prices are market snapshots and can change.

## Gate 3 — Simple GUI

Status: **IMPLEMENTED + GUI_SMOKE PASS**

- `SCAN RUNES` button
- `REFRESH PRICES` button
- Sort by best priced reward descending
- Columns: Rune / Slots / Best Reward / Best Price / Grid X,Y / Offers / Collected / Entity
- Selected-row reward detail panel
- Core → GUI transport uses structured `GUI_JSON` summary
- GUI headless smoke on stress map: `rows=9 sorted=true positions=9/9`
- Native GUI window launched successfully on Desktop

Latest verified ranking from the 9-monolith map:

1. Oath — `3x Greater Chaos Orb` — ~350.63 Ex — grid 856.5,317.5
2. Toxic — `Ancient Rune of the Titan` — ~148.71 Ex — grid 729.5,1093.5
3. Adaptive — `3x Chaos Orb` — ~111.54 Ex — grid 1045.5,436.5

## Gate 4 — User Visual Acceptance / Final UX

Status: **FINAL LIVE ACCEPTANCE PASS**

Verified with the user on a fresh map after changing away from the previous stress-test area:

1. GUI visibly contained all 9 monolith rows — PASS
2. ranking matched the live Core result — PASS
3. selected row showed full reward details — PASS
4. manual `SCAN RUNES` refreshed the current map — PASS
5. refreshed market cache was used — PASS
6. old-map entity IDs / positions were replaced by the new map — PASS

Final live Core evidence on the new map:

- `monoliths=9`
- `resolved=9`
- `unresolved=0`
- all displayed monoliths had valid grid positions
- #1 Oath — `3x Greater Chaos Orb` — ~350.63 Ex — grid `926.5,666.5`
- #2 Ward — `Warding Rune of Salvaging` — ~204.47 Ex — grid `546.5,632.5`
- Wisdom correctly displayed `N/A` because its eligible rewards were description-only random Unique item classes, not fixed market items

Final gate: **`RUNE_REWARD_SCANNER_FINAL_PASS`**
