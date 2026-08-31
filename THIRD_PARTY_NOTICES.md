# Third-Party Notices

## POE2Radar

This project uses public technical reference material and data derived from:

- Project: `Sikaka/POE2Radar`
- Repository: https://github.com/Sikaka/POE2Radar
- License: MIT
- Reference commit used during initial implementation: `2615bec65caf62589c4e80dca9b6f75425c9c014`

The following parts were studied/reimplemented for this project:

- PoE2 read-only game-state resolution
- Awake/Sleeping entity-map layout
- `Expedition2Encounter` / `StateMachine` / `RuneStation` structure
- Runeshape monolith offer rules
- `expedition2_recipes.json` catalog format/data

A copy of the upstream MIT license is stored under `licenses/POE2Radar-MIT.txt`.

This project intentionally keeps only the parts needed for a read-only Runeshape reward scanner. It does not include POE2Radar's unrelated navigation, automation, input, or full radar features.
