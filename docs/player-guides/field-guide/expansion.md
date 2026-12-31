# Expansion notes

[Field guide](README.md)

## Development status

The three waves below are the original design notes. The development build now includes all three. Use the [generated index](README.md) for current counts, the [settlement guide](../living-settlements/README.md) for a first walk and the [validation guide](../../validation/residents.md) for repeatable checks. Live conversation quality, hardware performance and release approval remain separate gates.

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

## Voice for named characters

Every named resident has recorded conversations available offline. Captions start enabled and speech has its own volume control. Test the [cast and script](../../../scripts/npc_dialogue/README.md) independently of live dialogue.

A separate private pilot includes all ten characters. Start with Nell and repeat the same checks with the other nine adults. Eligibility, consent, provider setup and a verified budget are prerequisites. Confirm listening stops on release or exit, captions match speech and the game falls back to recorded dialogue when network, permissions or budget prevent a live reply. Check voice continuity before a wider trial.

The [Living Settlements ruleset](../../game-design/rulesets/voxel_living_settlements_ruleset.md) describes the pilot and acceptance checks.

## Source references

- [Survival rules](../../game-design/rulesets/voxel_survival_ruleset.md) and [Biome and vegetation rules](../../game-design/rulesets/voxel_biome_vegetation_ruleset.md) define the intended world content.
- [Block registry](../../../Assets/Blockiverse/Scripts/Voxel/VoxelTypes.cs), [item registry](../../../Assets/Blockiverse/Scripts/Survival/ItemRegistry.cs), [harvest rules](../../../Assets/Blockiverse/Scripts/Survival/BlockHarvestRules.cs) and [recipes](../../../Assets/Blockiverse/Scripts/Survival/CraftingRecipeBook.cs) establish current registered content and acquisition.
- [Farming service](../../../Assets/Blockiverse/Scripts/Survival/FarmingService.cs) and [resource vein tuning](../../../Assets/Blockiverse/Scripts/WorldGen/SurvivalResourceTuning.cs) establish current growth profiles and nominal depth ranges.
- [People of Blockiverse](../../../Assets/Blockiverse/UI/Resources/People/guide.json) supplies ten biographies and all 45 permanent bonds. [Field gear recipes](../../../Assets/Blockiverse/Scripts/Survival/FieldGear.cs) are listed with the other recipes.

## Offline review

From the repository root, run `node scripts/art/build-field-guide-review.mjs` to refresh the Field Guide chapter of the private gameplay review. The script also accepts the path to an existing review folder as its first argument. The exported chapter embeds the guide and uses local copies of the portraits and both printable guides. The [character review](../../../scripts/art/living/README.md) also contains playtests, animations and voice auditions.
