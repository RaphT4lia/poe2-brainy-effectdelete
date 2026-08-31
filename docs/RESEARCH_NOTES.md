# Gate 1 Research Notes

## Target entity

Runeshape monolith device metadata:

`Metadata/MiscellaneousObjects/Expedition2/Expedition2Encounter`

## Current read chain

```text
GameState
→ InGameState
→ AreaInstance
→ AwakeEntities (+0x6E0) / SleepingEntities (+0x6F0)
→ Expedition2Encounter entity
→ StateMachine component
→ listener vector (+0x20)
→ RuneStation
```

RuneStation fields used:

- owner `+0x10`
- anchor row ref `+0x28`
- anchor holder `+0x30`
- hole count `+0x38`
- anchor position `+0x3C`
- listener subobject `+0xA0`
- rune row stride `0x68`
- rune rows `0..33`

## Reward calculation

Runtime memory only identifies monolith state. Reward candidates are calculated offline from `data/expedition2_recipes.json`.

For anchored monoliths a recipe is eligible when:

1. recipe size <= hole count
2. area level is within recipe level band
3. rune at anchor position matches anchor rune
4. full-size recipes are allowed directly; partial recipes require the rune-weight rule

Anchorless/unique monoliths use the unique branch and consider recipes that fit hole count + level band.

## Safety / scope

Gate 1 is strictly read-only. No process-memory writes, input automation, hooks, injection, or file modification of Path of Exile 2.

## Patch volatility

Offsets can drift after PoE2 updates. The scanner validates the GameState/AreaInstance/local-player chain and entity metadata before accepting a scan. A successful process attach by itself is not treated as proof that monolith offsets still match.
