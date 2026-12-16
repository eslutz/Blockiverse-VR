# Expansion notes

[Field guide](README.md)

## Adoption order

Use the first NPC milestone's validated build as the starting point. Verify multiplayer state, darkness and retreat, save and reload, and physical Quest performance before adding more actors. The waves below describe the original 50 proposals. The later additions layer on twelve submerged plants, four named residents and seven proposed craftable items.

| Wave | Additions | What to prove |
|---|---|---|
| A · More life on land | 17 entries spanning village work, land wildlife, night enemies, dryland and garden crops, and decorative materials | Reuse ground navigation and settlement routines. Test that the new encounters are distinguishable, all daytime refuge rules hold and planting stays compatible with the current Survival loop. |
| B · Life around and below water | 16 entries spanning shore workers, freshwater and brine wildlife, the first submerged crops, flying wildlife and an amphibious hostile | Separate routes for grounded waders and swimmers. Verify the first underwater planting cycle, a safe route out of pools and correct fluid behavior after edits and late joins. |
| C · Specialized habitats | 17 entries spanning cold and subterranean wildlife, flying species, specialized hostiles and decorative materials | Activate advanced behaviors only in suitable space. Test culling, per-habitat population limits, readable warnings and performance in lit and dark scenarios. |

## Design and implementation boundaries

- After the first four submerged crops have been validated, add Anchor Cress, Button Lily, Bluewater Moss, Glassleaf Eelgrass, Salt Buttons and Mirror Fan to the aquatic wave. Follow with the six cold, cave and deeper-water species. Use Tess's dock to introduce propagation. Add the inn and its two staff after settlement schedules and barter are validated. Add Ben with shore-route landmarks.

- Reuse the validated ground, steering and schedule systems. Workers reserve work points and use props. Reuse the existing food and material economy before adding more aliases or new tiers.
- For aquatic plants, derive fluid type and submersion from the authoritative voxel and fluid data. Overlap the plant with existing water instead of placing an air pocket or a source block. Validate light, substrate and plant clearance at placement and growth. Harvest and water edits must reconcile on the host and all peers. Test trim, uproot, drain, reflood, fresh-to-brine replacement and save and reload.
- For swimmers, limit navigation to connected volumes with sufficient depth. Flyers use bounded circuits between authored or generated perches, with a simple retreat route. Skip a spawn if its escape route is invalid. Test changes to shoreline, structures and clearance while an animal is active.
- Keep all hostile species on the same light rules. Cancel pending attacks and damage when adequate light arrives, including for swimming and flying species. Keep attack warning, player personal space, and encounter caps in the validated baseline. Monitor total actor, rendering and animation cost on Quest 3 and 3S during each wave.
- NPC and resource IDs in proposed filenames are suggestions. Finalize them in the owning rulesets before wiring game data. Verify the completed entry against the actual build before promoting it to the player wiki.

## Two-way voice for named characters

1. **Voice the scripted conversations.** Bundle reviewed recordings for all six named characters. Add optional caption bubbles, on by default, and a separate dialogue volume control. Future interactive named characters get the same voice coverage.
2. **Pilot one character on Quest.** Invite opted-in adult testers to hold a button and speak. The character answers aloud in their assigned voice and uses the same words in the caption bubble. Ground replies in that character's personality, relationships, lore and approved world events. Keep quest progress, trades and rewards under game control.
3. **Expand to the other five.** Confirm listening stops on release or exit, captions match speech, and the game falls back to recorded dialogue when network, permissions or budget prevent a live reply. Then extend the pilot to the other named characters and reuse it for future ones.

The [Living Settlements ruleset](../rulesets/voxel_living_settlements_ruleset.md) defines the pilot's scope and acceptance checks.

## Source references

- [Survival rules](../rulesets/voxel_survival_ruleset.md) and [Biome and vegetation rules](../rulesets/voxel_biome_vegetation_ruleset.md) define the intended world content.
- [Block registry](../../Assets/Blockiverse/Scripts/Voxel/VoxelTypes.cs), [item registry](../../Assets/Blockiverse/Scripts/Survival/ItemRegistry.cs), [harvest rules](../../Assets/Blockiverse/Scripts/Survival/BlockHarvestRules.cs) and [recipes](../../Assets/Blockiverse/Scripts/Survival/CraftingRecipeBook.cs) establish current registered content and acquisition.
- [Farming service](../../Assets/Blockiverse/Scripts/Survival/FarmingService.cs) and [resource vein tuning](../../Assets/Blockiverse/Scripts/WorldGen/SurvivalResourceTuning.cs) establish current growth profiles and nominal depth ranges.
- The first-rollout descriptions were compared with the in-progress NPC implementation on the shared checkout. Those figures and behaviors should be confirmed when that rollout is tested.
- [People of Blockiverse source](../../Assets/Blockiverse/UI/Resources/People/guide.json) supplies the six current bios, relationships and quest descriptions. [Field gear recipes](../../Assets/Blockiverse/Scripts/Survival/FieldGear.cs) are included with a first-rollout label.

## Offline review

From the repository root, run `node scripts/art/build-field-guide-review.mjs` to refresh the Field Guide chapter of the private gameplay review. The script also accepts the path to an existing review folder as its first argument. The exported chapter embeds the guide and uses local copies of the portraits and printable guide.
