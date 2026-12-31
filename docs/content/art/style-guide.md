# Blockiverse VR Art Direction

## Direction

[Grove](../../validation/art-and-audio.md) keeps the Enhanced palette. Preserve the
open rim and weave of the Reed Basket, the narrow neck of the Pantry Jar, the
amber wick and the blue lantern glass. The handheld, placement and inventory
views share the world shapes. The tilted torch follows the hand. The lantern
hangs vertically. Keep a translucent placement cue and make the bracket reach
the supporting surface.

Keep water clear enough to read shallow ground. Freshwater is blue, brine
leans green and Emberflow has hot channels between cooler crusts. The flow
and ripple motion stays inside each tile, including imported packs. Accumulated
snow follows the surface in three thin steps and leaves solid snowpack distinct.

Use the canonical Blockiverse rulesets as the source of truth for current block, item, biome, structure, menu, audio/VFX, and world vocabulary. This art-direction note records visual principles and historical asset provenance; it does not define gameplay content.

Use a readable, blocky, colorful voxel style with a distinct identity:

- Softer, toy-like block edges
- Brighter storybook explorer palette
- Original block names
- Original item icons
- Original UI panels
- VR-readable contrast and silhouettes

## Historical Authored Visual Pass

The earlier Art and Texture Assets milestone committed a small authored texture set for headset readability validation. Those assets remain useful as migration input and renderer validation coverage, but canonical names and target content now come from [../rulesets/](../../game-design/rulesets).

Missing or incorrectly wired block atlases should fail validation instead of silently falling back to runtime-generated visuals.

This pass is intentionally functional and VR-readable:

- 32×32 source tiles with an eight-pixel extended border
- Flat pixel interiors at magnification, with trilinear mip transitions for
  the world atlas and inventory artwork. Match sampling on installed packs.
  Reapply the import policy with `python scripts/art/generate-art-assets.py --refresh-sampling`.
  This preserves source images and asset identities.
- High block-to-block contrast in VR
- Distinct color families for grass, soil, stone, wood, leaves, glass, ores, crafted blocks, and light sources
- Original names and visual motifs only

The historical committed block atlas covered temporary validation names:

- Meadow Turf
- Loam
- Slate
- Timber
- Leafmass
- Clearstone
- Coalstone
- Copperstone
- Ironstone
- Workbench
- Storage Crate
- Torchbud

Committed authored texture assets now live under:

- `Assets/Blockiverse/Art/Textures/Blocks/Source/`
- `Assets/Blockiverse/Art/Textures/Blocks/TextureSets/original/blockiverse_block_atlas.png`
- `Assets/Blockiverse/Art/Textures/Blocks/TextureSets/enhanced/blockiverse_block_atlas.png`
- `Assets/Blockiverse/Art/Textures/Blocks/TextureSets/ai_simplified/blockiverse_block_atlas.png`
- `Assets/Blockiverse/Art/Textures/Blocks/TextureSets/ai/blockiverse_block_atlas.png`
- `Assets/Blockiverse/Art/Textures/Items/`
- `Assets/Blockiverse/Art/Sprites/UI/`
- `Assets/Blockiverse/Art/Sprites/VFX/`
- `Assets/Blockiverse/Art/Sprites/Branding/`

## Branding Assets

Branding assets should stay readable at headset distance and in the Quest installed-app grid:

- The app icon should use a simple original mark with strong contrast, not a detailed landscape.
- Startup/loading artwork can show the voxel landscape direction, but exact game-name text should be rendered by Unity UI unless a reviewed title treatment is committed.
- Android launcher resources should use the same icon direction across density variants under `Assets/Plugins/Android/res/mipmap-*`.

## Palette And Naming Rules

Use original Blockiverse names in filenames, issue text, UI labels, prompts, and provenance notes. New filenames, UI labels, prompts, and registries should use canonical IDs and display names from `docs/game-design/rulesets/`. Historical validation names may appear only in provenance notes, migration fixtures, or explicit legacy mapping code.

The palette should stay bright, readable, and varied:

- Terrain: meadow greens, warm soil browns, cool stone grays
- Organic: amber timber and saturated leaf greens
- Glass/crystal: cyan transparent and luminous tones
- Resources: dark coal contrast, orange copper accents, pale iron accents
- Crafted blocks: warm utility browns with distinct crate/workbench construction marks
- Light sources: botanical or crafted silhouettes with warm yellow light
- UI: dark translucent work surfaces with green, gold, red, and blue accents

## Texture Rules

Block textures:

- Shipped source tiles are 32×32 RGBA PNGs. User packs can also supply smaller tiles as specified in the [pack format](../../game-design/rulesets/voxel_texture_pack_format.md).
- Grove is the default. It uses 19 original designs and inherits 81 source images from Enhanced. Rebuild just that set with `python scripts/art/generate-art-assets.py --grove-only`. Work on the pixel recipes in `grove_tiles.py` or the Enhanced source, then refresh the inventory renders for any shapes that changed.
- The committed runtime atlas is a 16×10 grid. Each tile has eight extra border pixels per side, giving a 768×480 image with 97 of 160 slots in use. The three flow variants share their source slots. To recompose all five sets from the committed PNGs without regenerating artwork, run `python scripts/art/prepare-block-texture-sets.py --atlas-only`.
- **Columns are fixed at 16 so a tile index is its own coordinate in hex**: `index = row << 4 | column`, so `0x63` is row 6, column 3. Write tile indices as hex in both `generate-art-assets.py` and `BlockVisualAtlas` — in decimal that same tile is `99`, which reads as nothing and hides a wrong row.
- Grow the atlas by adding **rows**, never columns. Appending rows leaves every existing index and every existing pixel where it was; changing the column count reflows the whole atlas. `ATLAS_ROWS` and `BlockVisualAtlas.Rows` must change together, and the four atlas PNGs must be regenerated in the same commit — `ChunkRenderingEditModeTests.VisualAtlasTextureSetManifestIsCompleteAndValid` fails with an explicit height mismatch if they drift apart. Width is fixed at `16*48 = 768`, so height may grow to the importer's `maxTextureSize: 1024` at 21 rows (336 slots).
- Tile order follows the runtime atlas mapping for the current canonical registry. Historical temporary atlas ordering may be retained only while migration tests still cover old saved worlds.
- Use trilinear filtering, mipmaps, clamp wrapping, and the duplicated tile borders to avoid stereo shimmer without mip bleed across neighboring tiles.
- Keep silhouettes and color families distinct enough to read in Quest headset validation.

Item and UI textures:

- New item icons are transparent 64x64 PNG sprites and are reviewed at the nominal 48 px hotbar and crafting size. Existing icons include both 16x16 and 64x64 sources.
- UI sprites are transparent PNG sprites sized for their immediate use: hotbar frame, selected slot, health pip, inventory panel, crafting panel, settings panel, feedback toast, and multiplayer status badge.
- VFX sprites are transparent 32x32 PNG sprites for pooled particles and transient feedback.
- Do not embed text in icon or UI sprites.

Quest import policy:

- Commit Unity `.meta` files with texture import settings.
- Android overrides stay enabled with max texture size matching the authored asset dimensions.
- Compression remains disabled for this first readability pass; revisit compression only with headset evidence that readability is preserved.

## Atlas Validation Policy

Runtime rendering must use either a committed authored block atlas or a **runtime-composited texture-pack atlas** validated by the same contract. `BlockVisualAtlas.IsAuthoredAtlasTexture` requires the expected atlas name and either the authored dimensions or an integer, aspect-preserving multiple of them up to `MaxAtlasScale`. Missing, unrelated, or incorrectly sized textures still fail fast.

A composited atlas is built over a shipped one, so a pack that supplies only some textures blends with the built-in set it names rather than leaving holes. See [voxel_texture_pack_format.md](../../game-design/rulesets/voxel_texture_pack_format.md) and [ADR 0012](../../architecture/decisions/0012-user-supplied-texture-packs.md).

## Prohibited References

Do not use Minecraft textures, screenshots, sounds, music, logos, fonts, mob names, character names, or distinctive item names.

This extends to the texture pack format: it is keyed on Blockiverse's own canonical texture names, reads no other game's pack layout, and names no other game anywhere in the shipped app or its store metadata. A player may install art they hold the rights to; the game never ships, hosts, or transmits it. See [ADR 0012 §1](../../architecture/decisions/0012-user-supplied-texture-packs.md).

Do not prompt image or audio tools for protected Minecraft-specific assets.

See the [development-time AI asset workflow](ai-asset-pipeline.md) for shared image prompts, the catalog, candidate review, and Unity staging.
