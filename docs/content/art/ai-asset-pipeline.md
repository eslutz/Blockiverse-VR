# AI asset generation

Run the AI commands through the existing art generator. They use Python and Pillow during development and write candidates, contact sheets, and staged approvals to the ignored `.blockiverse-art/` directory. Unity and the released game consume conventional art files. The AI commands leave the live asset tree alone.

## Catalog and representation

| Category | Current coverage | Production approach |
| --- | --- | --- |
| Environment | 39 registered environment entries with existing art | Use the chunk mesher's crossed alpha-cutout geometry for upright grass, flowers, reeds, shrubs, and ferns. A single facing sprite looks flat from the side in stereo. Preserve existing cubes and decals. Evaluate small opaque low-poly meshes for mushroom clusters, fallen branches, and rounded rocks where depth is visible. Batch repeated elements and measure alpha overdraw. |
| Equipped tools | 49 canonical tool IDs have grip-centered prefabs in the local Equipped Tools Addressables group | Generate a design reference and material samples. Model a UV-mapped working head and grip in meters. Start with one mesh and one material, use shape and material color to differentiate categories and tiers, and render inventory art from the same mesh. |
| Inventory | 141 registered items have transparent 64 px sprites bound in the XR rig, including 44 block renders, 49 tool renders and 48 standalone sprites. | Use existing block-face textures for block renders, the equipped mesh for tool renders, and generated or edited isolated art for resources and crafted items that lack suitable geometry. Prepare at 64 px and review at the nominal 48 px hotbar and crafting size. |

The manifest reports the item and block IDs, art paths, sprite bindings, source dimensions and alpha coverage, vegetation placement, and proposed approaches. It distinguishes current Survival biome scatter from intended habitats. Frost Fern currently scatters in Tundra, for example, and Hanging Reed has an existing Creative asset with zero Survival scatter entries. Mushroom, branch and rock variants are proposals awaiting placement decisions. See the [biome and vegetation ruleset](../../game-design/rulesets/voxel_biome_vegetation_ruleset.md), [survival ruleset](../../game-design/rulesets/voxel_survival_ruleset.md), and [Quest rendering policy](../../architecture/decisions/0006-quest-openxr-rendering-and-asset-policy.md).

## Setup and cost

Use Python 3.11 or newer with Pillow 13.0.0 for image editing inputs, image validation, and preparation. For example, with an existing `uv` installation, run `uv run --no-project --with pillow==13.0.0 python` in place of `python` below. The direct image client uses Python's standard library. [Pillow 13.0.0 release notes](https://pillow.readthedocs.io/en/stable/releasenotes/13.0.0.html)

Configure `OPENAI_API_KEY` in the process environment using a local secret store. The CLI also accepts `BLOCKIVERSE_OPENAI_KEY_FILE` pointing to an absolute file outside the checkout, containing either the key alone or one `OPENAI_API_KEY=…` entry. Use a project belonging to the organization that received the credits. Set `OPENAI_ORG_ID` and `OPENAI_PROJECT_ID` when the request needs explicit organization and project routing. Check the grant and balance in the API billing dashboard. An organization may need verification before it can use GPT Image. [Credit coverage and activation](https://developers.openai.com/api/docs/guides/chatgpt-api-credits) · [Image API guide](https://developers.openai.com/api/docs/guides/image-generation)

As verified on November 30, 2026, the eligible ChatGPT Pro $200 tier grants $200 per full billing period and covers the Images API, including edits. The default GPT-Image-2.6 Flare uses Standard rates of $5 per million input text tokens, $8 per million input image tokens, and $30 per million output image tokens. Sunburst, GPT-Image-2.5 Flare and Sunburst, and GPT-Image-2 are also selectable. The default is one medium-quality 1024×1024 PNG per request. The CLI supports three sizes and explicit quality settings. [OpenAI API pricing](https://developers.openai.com/api/docs/pricing) · [GPT-Image-2.6 Flare](https://developers.openai.com/api/docs/models/gpt-image-2.6-flare)

Each request reserves a conservative amount before submission and records the token-based estimate when available. The two-variation pilot reserves $4.65 of a cumulative local $10 ceiling. The provider bills actual token use and the API endpoint has no dollar-limit field. The local ledger covers this checkout's requests. Consult the Platform dashboard for billed usage and any other consumers of the credit balance. [Image cost calculator](https://developers.openai.com/api/docs/guides/image-generation#calculating-costs)

## Generate and refine

```sh
python scripts/art/generate-art-assets.py ai manifest
python scripts/art/generate-art-assets.py ai manifest --category tools --missing-only
python scripts/art/equipped_tool_prototype.py
python scripts/art/generate-art-assets.py ai generate --preset pilot --variants 2 --budget 10 --dry-run
python scripts/art/generate-art-assets.py ai generate --preset pilot --variants 2 --budget 10 --execute
python scripts/art/generate-art-assets.py ai usage
python scripts/art/generate-art-assets.py ai preview --name pilot
```

The pilot recipe in [ai-art-direction.json](../../../scripts/art/ai-art-direction.json) covers Frost Fern cutouts, Flint Pickaxe concepts and knapped-flint base color, and Raw Rosycopper icons. It references first-party source art for the fern and ore. With two variations it uses four generation requests and four edits. Stop after reviewing this selection before expanding to the catalog.

Use `--asset environment:frost_fern` or repeat `--asset` to select a few entries. Use `--category` and optionally `--missing-only` for a category. Use `--batch path.json` for a JSON array of rows such as `{"asset":"tools:flint_pickaxe","profile":"tool_albedo","prompt":"Cool, matte flint.","references":["path/to/approved.png"]}`. Relative references resolve from the repository root. Repeat `--reference` to attach reviewed images, or use `--catalog-references` to include the existing first-party art listed by the manifest. References turn generation into an edit. Confirm those files may be uploaded to OpenAI and match the subject.

```sh
python scripts/art/generate-art-assets.py ai generate --asset tools:flint_pickaxe --reference .blockiverse-art/flint_pickaxe/flint_pickaxe_reference.png --round mesh-reference --dry-run
python scripts/art/generate-art-assets.py ai refine FULL_JOB_ID --prompt "Simplify the silhouette and keep the flint palette." --dry-run
```

The default is dry-run. To resume, rerun the same selection, settings, and round with `--execute`. Completed requests are cached by candidate identity, full prompt, request settings and reference hashes. A new `--round` creates a regeneration. Refinement uses the saved candidate as the first image input and links the new job to its source. The local SQLite ledger records prompt, references, usage, request ID, outcome, and original PNG. Back up the ignored directory if you need to resume from another checkout. Larger selections or a budget above $10 require documented owner approval before using `--allow-large-batch`.

The CLI retries short rate-limit responses up to the configured count. It keeps the reservation on uncertain or interrupted requests and skips those candidates on resume. Definitive rejections and exhausted retries also require a new round. After fixing the cause, select only the affected jobs for that round so completed jobs remain cached. For uncertain requests, first reconcile `ai usage` with the Platform dashboard. Only the original local cache can resume a request without resubmitting it.

## Review and Unity integration

The approved catalog now ships as ordinary Unity assets. The [rollout manifest](rollout-catalog.json)
records each canonical ID, source or recipe, applicable local approval receipt, Unity destination
and SHA-256. Paths beginning with an approval profile are relative to `.blockiverse-art/approved`.
The [validation report](../../validation/art-and-audio.md) records test results and capture locations.

### Reproducing the production assets

- Run `python scripts/art/reconcile_catalog.py` with the private staging directory present to verify
  the source chain. The default is read-only. `--import-approved environment|icons|tools` restores
  missing staged files and stops if a production file differs. Review deliberate replacements by ID
  and retain existing sprite metadata. Use `--manifest PATH` to write a fresh comparison.
- Run `python scripts/art/environment_tiles.py` with the project image tools to rebuild the 41
  Enhanced tiles and padded atlas from the committed cutouts and local recipes. The two log end
  faces account for the difference between 41 tiles and 39 environment entries.
- In Unity, **Blockiverse → Art → Render block inventory icons** renders the 44 geometry sprites
  from the chunk mesher and its actual face UVs. A fixed orthographic camera, CPU depth buffer
  and lighting setup reproduce their PNGs. The protected sprite list covers all 141 IDs.
- **Blockiverse → Art → Rebuild equipped tool prefabs** uses each staged OBJ and atlas to build
  its grip-centered prefab. The local Equipped Tools group packs each prefab separately. The
  Android Addressables build produces one local bundle per tool with ASTC-compressed textures.
- With a clean checkout, run the offline art suite and Unity catalog tests. They use the recorded
  hashes and canonical bindings. Access to the raw candidates is only required to recheck their
  original receipts. All rollout operations above run without OpenAI credentials.

### Reviewing new candidates

1. Review the checked transparency preview and the small-size thumbnail on the contact sheet. Use distinct sheet names as candidates are added. Choose by full job ID from the preview output. For tools, compare the working-head shape, grip clearance, and material color with the staged mesh. For plants, check the root baseline, clean alpha, and absence of fine isolated pixels.
2. Run `python scripts/art/generate-art-assets.py ai approve FULL_JOB_ID --reviewer "Reviewer Name"` after human selection. For images with a Unity destination this stages a PNG, metadata, and a receipt with source and output hashes. A concept approval stages a visual reference and receipt. New cutouts use 128 px with mipmaps and alpha coverage preservation. Item icons use 64 px with transparent framing. Square opaque tool samples prepare at 128 px. The approval command never writes to Unity's live Assets directory.
3. For the Flint Pickaxe, run `python scripts/art/equipped_tool_prototype.py --item-id flint_pickaxe --output .blockiverse-art/flint_pickaxe_reviewed`. The material recipe fills a 512 px UV atlas. Export includes an OBJ, MTL, albedo, a render reference, and the 64 px icon from the same geometry. The 364-triangle model uses one material, a grip-centered origin, and meter-scale dimensions of approximately 0.41 × 0.55 × 0.08 m. Test a URP material, verify normals and axes after Unity import, and bind the dominant-hand transform at the grip. The production prefab uses the active tracked controller or the replicated remote grip.
4. Import candidates in a scratch Unity project or an isolated review scene. For the fern, compare the standalone cutout on crossed planes against the current atlas foliage. A production environment change needs a rendering and placement decision and must preserve canonical IDs, terrain art, and atlas geometry. For the item icon, inspect the existing sprite GUID and importer metadata first. If an existing icon is approved for replacement, promote it manually with the same GUID and add its canonical ID to the JSON array in `scripts/art/approved-item-icons.json` in the same change. The legacy generator protects listed icons. Copy only approved Unity files to their intended locations and add the durable design provenance and reviewer decision to the [prompt log](prompt-log.md).
5. Run the project's [Unity validation commands](../../validation/README.md). On Quest, compare the fern at near and far distances in both eyes, including dense terrain. Check tool scale, orientation, handedness, hand overlap, and similarity to its icon. Check the ore icon in the hotbar, inventory and crafting panels. Capture a comparable baseline and candidate frame profile for dense foliage. Follow the [Quest performance runbook](../../validation/performance.md).

The milestone tests can run without contacting OpenAI.

For an individual tool, pass `--item-id CANONICAL_TOOL_ID` and an empty staging directory. The seven tool families share the seven finishes in `tool_surfaces.py`. Each part has a curved side strip and two independent end faces with edge padding. Keep whole-item illustrations as concept references. Feeding one into a material swatch projects miniature tools onto the equipment.

Use `python scripts/art/build_tool_art.py --check` with Pillow to rebuild all 49 tools in temporary storage, compare the OBJ, albedo and icon with the shipped files and verify the rollout catalog. Use `--write` to update those generated files in place after changing the recipe. Keep prefabs, dimensions, import settings and GUIDs. Run `python scripts/art/test_tool_surfaces.py` for the dependency-free geometry, mapping and provenance checks. Inspect the [matching Unity views](../../validation/art-and-audio.md#compare-tool-surfaces-and-capture-stereo-sound) at each tier.

### Pilot validation

On November 30, 2026, the approved Raw Rosycopper and Flint Pickaxe sprites were imported at their canonical item paths with their original Unity GUIDs. The Frost Fern cutout and Flint Pickaxe model were imported as standalone review assets. At the pilot stage, terrain still selected the earlier atlas fern. The grip test used a posed controller stand-in. The rollout now includes the approved fern in Enhanced terrain and binds the pickaxe to the tracked grip.

Run the `Blockiverse.Tests.EditMode.PilotArtImportEditModeTests` fixture with Unity 6000.5.8f1. Use a graphics-enabled editor for the preview case. The five cases verify the rig's inventory sprite bindings, Android texture settings, the 364-triangle model and its meter-scale grip, and a rendered comparison in `TestResults/Unity/PilotArtUnityPreview.png`. The preview shows the atlas source fern, the approved cutout on three crossing planes, and the textured Flint Pickaxe. Inspect the dark pickaxe head against the in-game background on Quest.

The Meta XR Simulator 207.1 smoke test ran Boot in a focused Quest 3 OpenXR session. It captured both eyes with the source fern and the approved cutout at approximately 1.5 m and 3.5 m. A temporary pickaxe attachment stayed at the tracked right-controller origin across two poses. The live inventory panel displayed both approved sprites from an in-memory inventory. Captures are in `TestResults/Unity/PilotMetaLeft.png`, `PilotMetaRight.png`, and `PilotMetaInventory.png`. The pickaxe reads at arm’s length, with some loss of head detail against the darker terrain. Physical headset validation is deferred.

```sh
python -m unittest discover -s scripts/art -p 'test*.py'
```
