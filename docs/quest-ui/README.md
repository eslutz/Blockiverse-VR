# Blockiverse VR · Quest interface study

Open [index.html](index.html) locally in a desktop browser. No build, server or account is required. Keep the repository layout intact so the page can load the item PNGs and fonts.

**Eric approved [Field Journal Light](index.html#light) and [Field Journal Dark](index.html#dark) on December 12, 2026.** Use the two `.journal.compact` variants in [study.css](study.css) as the Unity design reference. Light uses parchment and evergreen. Dark uses Hearthstone’s warm brown and amber palette. Both share the same layout across six screens. The moon button changes the meadow lighting independently of the UI.

## Current Quest HUD · December 19, 2026

The browser study preserves the December 12 layout for comparison. For the current Unity layout, follow [ADR 0010](../adr/0010-ui-toolkit-runtime-ui.md) and the [menu rules](../rulesets/voxel_survival_menus.md). The clock, vitals and recipe pin now have independent horizontal positions.

At 100% UI scale, each panel sits 1.15 m forward. These centre offsets are relative to the headset, with positive X to the right and positive Y up.

| Panel | X (mm) | Y (mm) | What to check |
| --- | ---: | ---: | --- |
| Day, time and location | −378 | +374 | Moved 28 mm right and 40 mm down, half a panel height. |
| Status notices | +40 | +449 | Leave room for the clock when a notice appears. |
| Health, stamina and conditional vitals | −498 | −480 | Keep a 22 mm gap to the belt. The 40 mm height difference aligns the visible bottom rows with the slots. |
| Ten-slot inventory belt | 0 | −520 | Keep the belt centred and the recipe pin in its existing position. |

Check the defaults at 85%, 100% and 135% scale. Preserve player-adjusted panel positions. In Unity, a tapered white 18 cm controller ray points to a white dot at the full hit distance. Check that a resident between the controller and the conversation panel cannot intercept a button press.

### Original browser study

The original [Hearthstone](index.html#hearthstone), [Field Journal](index.html#journal) and [Signal](index.html#signal) designs remain available for comparison only.

The compact health and stamina panel sits to the left of the unchanged ten-slot row. Point at a slot or use Tab to reveal its name. Moving away hides the label while the selected slot keeps its outline. In Unity, show the name on controller-ray hover and clear it on exit, including when a menu opens. Test the smaller meters for peripheral legibility on both headsets.

### Original directions

| Direction | What changes | What could rule it out |
| --- | --- | --- |
| Hearthstone | Warm opaque panels, beveled slots, slab headings, segmented meters and a centered equipment label. Closest to the shipping tokens. | Players have to search between upper status and lower tools. Dark tools can blend into brown slots. |
| Field Journal | Cream paper, evergreen ink, round tokens, lower-left vitals and a spread for the title menu. | Bright surfaces distract at night, and circular slots leave less room for counts. |
| Signal | Dark blue instruments, cyan focus, grouped slots, lower vitals, a right-hand recipe list and left-aligned title. | The gap between slots five and six may slow scanning. Uppercase item names take more width. |

## A two-minute comparison

1. Select **Compare** and switch among HUD, Inventory, Crafting, Pause, Comfort and Title. The previews share state. Pick a direction to inspect at full size. The surrounding toolbar belongs only to the study.
2. Switch from the pickaxe to the Glowwick with **4**. Check whether you can tell why mining is unavailable. Return to **1**. Toggle night and check the target against the ore.
3. In Crafting make four Glowwicks. Resume and find the missing Fiber Cord on the pin. Craft Fiber Cord, then pin Build Table. Check that the previous pin disappears. The hotbar and backpack share counts.
4. In Inventory select an item, choose a destination and swap. In Pause open Comfort and switch to smooth turning. Check which setting disappears. Reset restores the sample stock and settings. Escape exits expanded view or steps back.

## Research translated into choices

- **Protect the playfield.** Keep the ray hit in the world. Show the target and tool requirement near it only while a target is valid. Group frequent status cues together. Suppress passive gameplay UI under menus. Avoid attaching persistent text rigidly to the head or using head motion as the primary pointer. [Meta on head input and comfort](https://developers.meta.com/vr/design/head/)
- **Size for pointing.** Meta's hand UI guidance suggests about 2.5–3° minimum angular collider size for pointing and 12 mm between adjacent targets. Treat this as a starting point for controller trials. Use the whole tile as the target and keep the art inset. The gaps in this study are visual spacing. Verify physical collider separation after layout and comfort scaling. [Meta spatial UI sizing](https://developers.meta.com/vr/design/hands-ui-best-practices/)
- **Keep counts legible.** Use opaque local surfaces over unpredictable backgrounds. Aim for at least 4.5∶1 for standard text and important detail, 3∶1 for large elements. Check the rendered edge of icons, especially the flint tools. Use a marker and an offset for the selected slot, and words or checks beside counts. A future port should offer scaling and pair important changes with the game's existing haptic and audio cues. [Xbox contrast guidance](https://learn.microsoft.com/en-us/xbox/accessibility/xbox-accessibility-guidelines/102) and [accessibility guidelines](https://learn.microsoft.com/en-us/xbox/accessibility/guidelines)
- **Make the way out predictable.** Keep Resume or Back in a stable location. Give hover, selection and unavailable actions different treatments. Keep missing ingredients visible when crafting is unavailable. In Unity restore focus to the opener and block world actions while a menu owns the ray. [Xbox menu navigation guidance](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/112)
- **Review both headsets.** Meta lists 2064 × 2208 physical pixels per eye for Quest 3 and 1832 × 1920 for 3S. Both have a listed default render resolution of 1680 × 1760 per eye. Headset pixels alone do not predict legibility. Check small labels first on 3S, then repeat at the same in-game quality on 3. [Meta render scale reference](https://developers.meta.com/vr/essentials/render-scale/)

## Quest port and acceptance

Retain the [world-space placement controller](../../Assets/Blockiverse/Scripts/UI/ToolkitScreens/WorldSpaceUiPlacementController.cs), UI Toolkit documents and XRI rays. The current menu is 0.95 m forward, 0.38 m down with 10° pitch. Each HUD panel uses its own offset and tilt. At the default scale 1 UI unit maps to 1 mm. Using twice the arctangent of half-width divided by forward distance, a 64 mm target spans about 3.86° at the menu and 3.19° on the HUD. A 76 mm HUD slot spans about 3.79°. These are centered estimates. Off-axis angles, tilt and scale change the result.

The 1440 × 810 review frame is a composition aid. Do not port it as a single full-width canvas. Anchor the compact groups individually and verify the outermost slot and pin while looking at the ore. Start with the existing 28-unit controls, 26-unit body and 20-unit captions in Unity. Reflow long names and avoid shrinking the ray targets. Keep the selected direction in shared tokens. Use the current splash-only composition layer policy.

On each device, repeat the tasks seated and standing, with both controller hands, in a bright meadow and a dark cave. Rotate the style order between players. Record time to identify the missing material, wrong-slot selections, unintended mining, head turns, unreadable counts and discomfort. Include minimum and enlarged UI scale, recentering and a full backpack. Reject any layout that obscures the target, requires leaning to read, or sends a click through a panel. Compare performance against the current UI on device before adoption.

## Scope and sources

This is a flat browser study with a generated meadow illustration and a tinted night variant. It uses [project item art](../../Assets/Blockiverse/Art/Textures/Items), Barlow and Zilla Slab, with Georgia as a journal display fallback to the system font. It samples [menu flows](../rulesets/voxel_survival_menus.md) and five [handcraft recipes](../../Assets/Blockiverse/Scripts/Survival/CraftingRecipeBook.cs). Title and Pause show selected routes. Inventory demonstrates swaps using simplified stacks. The hit, time, vitals and world are fixtures. Comfort controls change preview state only. There is no Unity integration, headset input, persistence, performance measurement or user-test result.
