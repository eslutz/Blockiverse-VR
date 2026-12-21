using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Core;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Tables;

namespace Blockiverse.Editor
{
    // The UI Toolkit screens' localization backfill (ADR 0010 Phases 2–5).
    //
    // The uGUI menus reached the table through the bootstrapper's reverse English lookup, so
    // strings the bootstrapper hard-coded (comfort rows, LAN buttons, the controller-mapping
    // copy) never received keys. The UI Toolkit controllers render those strings through
    // UiText against the keys below; until an entry exists UiText falls back to the raw key,
    // which is exactly what this backfill exists to prevent shipping.
    //
    // The ui.value.canonical.* block deliberately populates part of a namespace ADR 0011 left
    // to the humanize fallback: every English value is byte-identical to the fallback's
    // output, so uGUI behaviour (table-first, then humanize) is unchanged and the strings
    // become genuinely translatable. This is the ADR's deferred "registry display names"
    // seam landing with the screens that consume it.
    //
    // Re-run after editing this list. Named arguments use Smart formatting.
    public static class BlockiverseUiToolkitTableBackfill
    {
        const string TableName = "UI";

        // key → (english, translator comment)
        static readonly (string key, string english, string comment)[] Entries =
        {
            ("ui.pack.items", "Items", "Quest pack · items"),
            ("ui.pack.craft", "Craft", "Quest pack · craft"),
            ("ui.pack.shared", "Shared", "Quest pack · shared"),
            ("ui.warning.health", "Health", "Quest warning · health"),
            ("ui.warning.food", "Food", "Quest warning · food"),
            ("ui.warning.water", "Water", "Quest warning · water"),
            ("ui.warning.stamina", "Stamina", "Quest warning · stamina"),
            ("ui.warning.quarter", "{names} down to 25%", "Quest warning · quarter"),
            ("ui.warning.half", "{names} down to 50%", "Quest warning · half"),
            ("ui.wrist.pack", "Pack", "Quest wrist · pack"),
            ("ui.wrist.journal", "Journal", "Quest wrist · journal"),
            ("ui.wrist.menu", "Menu", "Quest wrist · menu"),
            ("ui.wrist.blocks", "Blocks", "Quest wrist · blocks"),
            ("ui.wrist.tools", "Tools", "Quest wrist · tools"),
            ("ui.wrist.needs", "Needs {items}", "Quest wrist · needs"),
            ("ui.wrist.ready", "Ready to craft", "Quest wrist · ready"),
            ("ui.wrist.flying", "Creative  ·  Flying", "Quest wrist · flying"),
            ("ui.wrist.grounded", "Creative  ·  On the ground", "Quest wrist · grounded"),
            ("ui.menu.help", "How to play", "Quest menu · help"),
            ("ui.menu.live", "World is live", "Quest menu · live"),
            ("ui.menu.saving", "Saving…", "Quest menu · saving"),
            ("ui.menu.saved", "Saved {time}", "Quest menu · saved"),
            ("ui.menu.host_saves", "The host saves this world", "Quest menu · host saves"),
            ("ui.menu.vitals", "Health {health}   Food {food}   Water {water}", "Quest menu · vitals"),
            ("ui.menu.time", "Day {day}  ·  {time}", "Quest menu · time"),
            ("ui.menu.paused", "Paused", "Quest menu · paused"),
            ("ui.menu.exit", "Exit to title", "Quest menu · exit"),
            ("ui.action.inventory.swap", "Swap with slot {slot}",
                "Button. Replace the chosen hotbar slot with the selected backpack stack. Slot numbers start at one."),
            ("ui.journal.backpack", "BACKPACK",
                "Section above the paged backpack."),
            ("ui.journal.hotbar", "HOTBAR",
                "Section above the ten destination slots."),
            ("ui.journal.handcraft", "Handcraft",
                "Button to see the crafting list."),
            ("ui.journal.needs", "Hunger {hunger}   ·   Thirst {thirst}",
                "Current hunger and thirst in the inventory. Higher is better."),
            ("ui.journal.durability", "Durability {current} / {maximum}",
                "Tool wear in the inventory preview. Current and maximum durability points."),
            ("ui.journal.select", "Choose a backpack slot to swap",
                "Instruction beside the backpack. Choose one of the round slots first."),
            ("ui.journal.no_space", "No backpack slots",
                "Empty state for an inventory consisting entirely of the hotbar."),
            ("ui.journal.day", "Day {day}  ·  {time}",
                "Current world day and in-game time, for worlds without biomes."),
            ("ui.journal.day_biome", "Day {day}  ·  {time}  ·  {biome}",
                "Current world day, in-game time and biome, aligned over the health meter."),
            ("ui.journal.pinned", "PINNED RECIPE",
                "Passive recipe tracker above the right edge of the hotbar."),
            ("ui.journal.pin", "Pin",
                "Show this recipe on the HUD."),
            ("ui.journal.unpin", "Unpin",
                "Clear this recipe from the HUD."),
            ("ui.journal.pin_station", "Pin Recipe",
                "Track the selected station recipe in the same slot as a handcraft recipe."),
            ("ui.journal.have_need", "{have} / {need}",
                "Quantity of an ingredient held and quantity required to make the recipe."),
            ("ui.journal.materials", "MATERIALS   ·   HAVE / NEED",
                "Title over the recipe requirements."),
            ("ui.journal.craft_count", "Craft ×{count}",
                "Craft once. The number is the output count of one craft."),
            ("ui.journal.pinned_item", "Pinned · {name}",
                "Name of the one recipe shown on the HUD."),
            ("ui.journal.no_pin", "No pinned recipe",
                "Nothing is tracked in the HUD slot."),
            ("ui.journal.station", "Requires {station}",
                "The recipe must be made at this station."),
            ("ui.journal.ready", "Ready to craft",
                "All recipe materials and tools are present."),
            ("ui.journal.missing", "Gather missing materials",
                "At least one required ingredient is missing."),
            ("ui.journal.output_blocked", "Make room for the result",
                "The inventory cannot hold the crafted item or a byproduct."),
            ("ui.journal.access_unverified", "Quest access unverified.\nLocal play is available.",
                "On the title cover after a platform or access check fails. Keep two short lines."),
            ("ui.journal.no_reply", "No reply yet. Check your inventory.",
                "The client did not receive the host response to a craft or repair in time."),
            ("ui.journal.collect", "Collect to complete",
                "A timed station has finished the pinned recipe."),
            ("ui.journal.vital", "{count}",
                "Compact meter value. The bar indicates the fraction of the maximum."),
            ("ui.journal.world", "{name}\n{mode} · Day {day}",
                "World name on the first line. Keep mode and day together on the second."),
            ("ui.journal.mode_day", "{mode} · Day {day}",
                "Play mode and current day when a world name is unavailable."),
            ("ui.generated.comfort.place_modifier_toggle", "Toggle Grip to Use",
                "Tap grip to keep the place and use modifier active."),
            ("ui.value.weather_state.falling_as_snow", "falling as snow",
                "Weather detail for rain below freezing."),
            ("ui.status.inventory.waiting", "Waiting for the host…",
                "Pending inventory change on a LAN client."),
            ("ui.status.inventory.failed", "Inventory change declined",
                "The host rejected a swap, drop or use."),
            ("ui.status.inventory.not_needed", "Already full. Item kept.",
                "All meters restored by this item are already full. The item stays in inventory."),
            ("ui.status.inventory.unconfirmed", "No reply yet. Check the slots.",
                "No host response before the timeout."),
            ("ui.generated.crate.hint", "Choose a stack to take it",
                "Hint above the twelve shared crate slots."),
            ("ui.journal.light", "Light",
                "Parchment journal."),
            ("ui.journal.dark", "Dark",
                "Amber journal."),
            ("ui.journal.theme", "Journal",
                "Heading for light and dark options."),
            ("ui.journal.left", "Left",
                "Controller hand."),
            ("ui.journal.right", "Right",
                "Controller hand."),
            ("ui.journal.hand", "Dominant hand",
                "Primary controller in two-hand mode."),
            ("ui.journal.single_hand", "Controller hand",
                "Active hand in one-controller mode."),
            ("ui.journal.snap", "Snap",
                "Comfort turning method."),
            ("ui.journal.smooth", "Smooth",
                "Continuous turning method."),
            ("ui.journal.basics", "Quick settings",
                "First comfort page."),
            ("ui.journal.motion", "Movement",
                "Movement and swimming options."),
            ("ui.journal.controls", "Controls & view",
                "Button toggles and view options."),
            ("ui.journal.swim", "Swimming",
                "Settings group."),
            ("ui.journal.angle", "Snap angle",
                "Snap turn amount."),
            ("ui.journal.degrees", "{0}°",
                "Quick snap turn button, angle in degrees."),
            ("ui.layout.arrange", "Arrange HUD", "Arrange HUD in Comfort settings."),
            ("ui.layout.hintline", "Point at a panel. Hold grip, move or tilt, then release.", "Arrange HUD in Comfort settings."),
            ("ui.layout.reset", "Reset", "Arrange HUD in Comfort settings."),
            ("ui.layout.cancel", "Cancel", "Arrange HUD in Comfort settings."),
            ("ui.layout.save", "Save layout", "Arrange HUD in Comfort settings."),
            ("ui.layout.clock", "Time and place", "Arrange HUD in Comfort settings."),
            ("ui.layout.belt", "Inventory", "Arrange HUD in Comfort settings."),
            ("ui.layout.hint", "Action hints", "Arrange HUD in Comfort settings."),
            ("ui.layout.pin", "Pinned recipe", "Arrange HUD in Comfort settings."),
            ("ui.layout.notice", "Notifications", "Arrange HUD in Comfort settings."),
            ("ui.layout.vitals", "Vitals", "Arrange HUD in Comfort settings."),
            ("ui.comfort.survival_pointer", "Show pointer in Survival", "Menus always show the pointer."),
            ("ui.mining.method", "Survival mining", "Survival mining method label."),
            ("ui.mining.swing", "Swing", "Survival mining swing label."),
            ("ui.mining.trigger", "Trigger", "Survival mining trigger label."),
            ("ui.mining.prompt", "Mine · Swing to strike", "Survival mining prompt label."),
            ("ui.journal.mine", "Mine · {0} s",
                "Hold time in seconds for the current block and tool."),
            ("ui.journal.no_drop", "No drops with this tool",
                "The block can be broken but will not yield ore."),
            ("ui.journal.pickaxe", "Tier {0} pickaxe for drops",
                "Minimum pickaxe tier needed to collect this ore."),
            ("ui.journal.no_worlds", "No saved worlds yet",
                "Heading for the first world in the load menu."),
            ("ui.generated.crate.storage", "Storage",
                "Title of the storage container opened in the world."),
            ("ui.status.crate.stored", "Items stay in this container.",
                "Status when looking at a container placed in the world."),
            ("ui.status.crate.tools", "This rack holds tools only.",
                "Restriction shown when looking at a tool rack and on refusal."),
            ("ui.status.transfer.stored", "Stack stored",
                "Confirmation after placing a stack into a container."),
            ("ui.status.transfer.taken", "Moved to inventory",
                "Confirmation after taking a stack out of storage or a smelting station."),
            ("ui.status.transfer.collected", "Output collected",
                "Confirmation after taking the finished product from a smelting station."),
            ("ui.journal.smelting", "Smelting · {0} s",
                "Whole seconds remaining until the current kiln or forge operation finishes."),
            ("ui.journal.output_ready", "Ready to collect",
                "A completed smelting recipe can be picked up."),
            ("ui.generated.audio_feedback.npc_dialogue_volume", "NPC Dialogue Volume",
                "Independent level of conversations with residents."),
            ("ui.generated.audio_feedback.npc_caption_bubbles", "NPC Caption Bubbles",
                "Display captions beside the resident who is speaking."),
            ("ui.settings.npc_memories", "NPC Memories",
                "Private pilot settings for reviewing and forgetting conversation notes."),
            ("ui.generated.audio_feedback.creature_volume", "Creature Volume",
                "Slider. Wildlife calls, warning sounds and hostile reactions."),
            ("ui.journal.people", "People & Wildlife",
                "Survival field guide, nearby conversations and animal care."),
            ("ui.generated.audio_feedback.ambience_volume", "Ambience Volume",
                "Optional day, night, wind and cave background sound level."),
            ("ui.lan.remember_passwords", "Remember room passwords on this device (plain text)",
                "LAN preference. Turning it off asks for confirmation before clearing saved room keys."),
            ("ui.lan.clear_passwords_prompt", "Clear all saved Blockiverse room passwords and stop saving new ones? Your server list will stay.",
                "Confirmation for clearing all locally saved server passwords."),
            ("ui.lan.clear_passwords", "Clear passwords",
                "Confirm password removal. Keeps bookmarks and connection settings."),
            ("ui.status.lan.clear_passwords_failed", "Could not update saved room passwords. Your setting is unchanged.",
                "Could not safely read or write the local server bookmark file."),
            ("ui.status.lan.rejected.player_hello_required", "Player setup timed out. Try joining again.",
                "The server did not receive the player profile during sign-in."),
            ("ui.status.lan.rejected.secret_required", "This room needs a password. Enter it and try again.",
                "A password is required to sign in to this server."),
            ("ui.status.lan.rejected.secret_rejected", "The room password was declined. Check it and try again.",
                "The password challenge failed. Never include the password."),
            ("ui.status.lan.rejected.identity_required", "This server requires a verified Meta account. Sign in and try again.",
                "The server requires proof of player identity."),
            ("ui.status.lan.rejected.identity_rejected", "The server could not verify your account. Sign in again.",
                "The account or proof supplied to the server failed verification."),
            ("ui.status.lan.rejected.banned", "This server has blocked your account. Contact its administrator.",
                "Server-specific ban. Avoid implying a platform ban."),
            ("ui.status.lan.invalid_address", "Enter a server address. If you add a port, use a number from 1 to 65535.",
                "Invalid network address before the first connection attempt."),
            ("ui.action.inventory.drop_one", "Drop One",
                "Drop one unit of the selected hotbar item within reach of the player."),
            ("ui.action.inventory.hold", "Hold",
                "Return to the world holding the selected hotbar item."),
            ("ui.action.inventory.use", "Use",
                "Use one serving of the selected food, drink or healing item."),
            ("ui.action.lan.host", "Host",
                "LAN multiplayer screen: button that starts hosting a LAN session (verb, imperative). The uGUI panel hard-coded this label unlocalized."),
            ("ui.action.lan.join", "Join",
                "LAN multiplayer screen: button that joins the LAN session at the entered address (verb, imperative). The uGUI panel hard-coded this label unlocalized."),
            ("ui.action.lan.stop", "Stop",
                "LAN multiplayer screen: button that stops the current hosted or joined LAN session (verb, imperative). The uGUI panel hard-coded this label unlocalized."),
            ("ui.action.pause.screens", "Screens",
                "Pause-menu row and hub title: opens the list of gameplay screens (inventory, "
                + "crafting, shared crate, blocks). The guaranteed route to them when the wrist "
                + "menu is unavailable."),
            ("ui.generated.audio_feedback.classic_block_sounds", "Classic Block Sounds",
                "Easter-egg toggle label on the audio settings screen. Swaps block break/place cues back to the original synthesized sounds; 'Classic' as in retro/original."),
            ("ui.generated.audio_feedback.haptics", "Haptics",
                "Toggle label on the audio settings screen. Enables controller vibration feedback; noun, the haptic system as a whole."),
            ("ui.generated.audio_feedback.mute_all", "Mute All",
                "Toggle label on the audio settings screen. Silences every audio bus while on. 'Mute' is a verb-phrase acting on all sound."),
            ("ui.generated.audio_feedback.reduced_flash", "Reduced Flash",
                "Accessibility toggle label on the audio settings screen. Softens bright flashing effects such as lightning; adjective + noun describing the resulting mode."),
            ("ui.generated.audio_feedback.reduced_particles", "Reduced Particles",
                "Accessibility/comfort toggle label on the audio settings screen. Lowers particle effect density; adjective + noun describing the resulting mode."),
            ("ui.generated.comfort.control_options", "Control Options",
                "Group heading on the comfort screen for input-style options (handedness, mining input, sprint/crouch toggle modes)."),
            ("ui.generated.comfort.crouch_toggle", "Click To Toggle Crouch",
                "Toggle label: stick-click toggles crouch on/off instead of the default click-and-hold. Independent of the sprint setting."),
            ("ui.generated.comfort.glide_motion", "Glide Motion",
                "Toggle label: smooth/continuous stick locomotion mode. One half of a radio pair with Teleport."),
            ("ui.generated.comfort.single_controller", "Use One Controller",
                "Enable all actions on one controller. See Controls for grip combinations."),
            ("ui.generated.comfort.single_left", "Use Left Controller",
                "Select left instead of right in one-controller mode."),
            ("ui.generated.comfort.left_handed", "Left-Handed",
                "Toggle label: makes the left controller the dominant hand. Off = right-handed."),
            ("ui.generated.comfort.motion_vignette", "Motion Vignette",
                "Toggle label: tunnel-vision vignette that narrows the view during locomotion to reduce motion sickness."),
            ("ui.generated.comfort.view_anchor", "View Anchor",
                "Toggle label: a small static dot at the centre of vision that gives the eye a fixed "
                + "reference during continuous locomotion, reducing motion sickness. Not an aiming "
                + "reticle — this game aims with the controller ray."),
            ("ui.generated.comfort.move_speed", "Move Speed",
                "Slider label: continuous movement speed in metres per second while gliding."),
            ("ui.generated.comfort.movement_mode", "Movement Mode",
                "Group heading on the comfort screen for the locomotion controls (glide vs teleport, move speed, head-bob)."),
            ("ui.generated.comfort.player_view", "Player View",
                "Group heading on the comfort screen for player height/body options (height reset, real-height mode)."),
            ("ui.generated.comfort.real_player_height", "Use My Real Height",
                "Toggle label: player collision and view follow their real tracked height instead of the fixed in-game player size."),
            ("ui.generated.comfort.reset_height", "Reset Height",
                "Button label: recalibrates the player's standing height to their current headset position. Imperative verb."),
            ("ui.generated.comfort.smooth_turn", "Smooth Turn",
                "Toggle label: continuous turning instead of discrete snap turns."),
            ("ui.generated.comfort.smooth_turn_speed", "Smooth Turn Speed",
                "Slider label: continuous turn speed in degrees per second (30-180)."),
            ("ui.generated.comfort.snap_turn", "Snap Turn",
                "Slider label: the angle in degrees of each discrete snap turn (15-90)."),
            ("ui.generated.comfort.sprint_toggle", "Click To Toggle Sprint",
                "Toggle label: stick-click toggles sprint on/off instead of the default click-and-hold. Independent of the crouch setting."),
            ("ui.generated.comfort.swim_climb_out", "Climb Out At Low Banks",
                "Toggle label: automatic assist that lifts a swimmer over a low shore edge instead of gravity pulling them back into the water."),
            ("ui.generated.comfort.swim_sink", "Sink When Not Swimming",
                "Toggle label: while in water and not actively swimming the player slowly sinks. Off = neutral buoyancy."),
            ("ui.generated.comfort.swim_speed", "Swim Speed",
                "Slider label: horizontal swim speed as a fraction of walking speed (0.30-1.00)."),
            ("ui.generated.comfort.swim_vignette", "Vignette While Sinking",
                "Toggle label: the motion vignette also engages during passive underwater descent, not only during driven movement."),
            ("ui.generated.comfort.teleport", "Teleport",
                "Toggle label: teleport locomotion mode (point and blink). One half of a radio pair with Glide Motion. Noun, the movement style."),
            ("ui.generated.comfort.title", "Comfort Settings",
                "Comfort settings screen title. Noun phrase heading the VR comfort/accessibility options panel."),
            ("ui.generated.comfort.toggle_to_mine", "Toggle To Mine",
                "Toggle label: mining input becomes press-once-to-start / press-again-to-stop instead of hold-to-mine."),
            ("ui.generated.comfort.turn_around", "Turn Around",
                "Toggle label: enables a quick 180-degree turn gesture (stick pulled back)."),
            ("ui.generated.comfort.turning", "Turning",
                "Group heading on the comfort screen for the turn controls (smooth turn, snap turn angle, turn-around)."),
            ("ui.generated.comfort.dark_journal", "Dark Journal",
                "Comfort switch. On uses warm brown and amber. Off uses parchment and evergreen. Independent of the time of day."),
            ("ui.generated.comfort.ui_scale", "UI Scale",
                "Slider label: size multiplier for the world-space menu panels (0.85-1.35)."),
            ("ui.generated.comfort.view_comfort", "View Comfort",
                "Group heading on the comfort screen for the anti-nausea view aids (motion vignette and its strength, UI scale)."),
            ("ui.generated.comfort.vignette_strength", "Strength",
                "Slider label directly under the Motion Vignette toggle: how strongly the vignette narrows the view (0 = open, 1 = strongest)."),
            ("ui.generated.comfort.walk_head_bob", "Walk Head-Bob",
                "Toggle label: adds a subtle vertical bobbing to glide movement to mimic walking. Off = perfectly smooth glide."),
            ("ui.generated.crafting.repair", "Repair Held Tool",
                "Crafting screen repair button label; byte-parity with the uGUI crafting panel's bootstrapper-generated button text, which has no table entry today."),
            ("ui.generated.crate.deposit", "Deposit Held",
                "CrateScreen deposit button label (deposits the whole selected-hotbar stack into the shared crate). The uGUI panel hardcoded this button text."),
            ("ui.generated.crate.title", "Shared Crate",
                "CrateScreen (station_crate) header title. The generated uGUI crate panel hardcoded this as scene text."),
            ("ui.generated.creative_tools.environment", "Environment",
                "Section heading on the Creative Tools screen above the time-of-day/day-speed sliders and cycle/weather controls."),
            ("ui.generated.creative_tools.region_operations", "Region Operations",
                "Section heading on the Creative Tools screen above the fill/replace/delete/copy/paste/undo/redo rows."),
            ("ui.generated.lan.encryption_toggle", "Encrypted (server must offer TLS)",
                "LAN multiplayer screen: label on the transport-encryption toggle. The parenthetical explains that the server must support TLS for the option to work."),
            ("ui.generated.lan.saved_servers", "Saved Servers",
                "LAN multiplayer screen: heading above the bookmark rows (servers previously joined, most recent first, rejoinable in one tap). The rows themselves are addresses/nicknames and stay unlocalized."),
            ("ui.status.blocks.none_selected", "No block",
                "Empty-hotbar selected-block line on the creative hotbar. uGUI hard-coded the literal 'No block'."),
            ("ui.toolkit.controller_map.body", BlockiverseProjectBootstrapper.ControllerMappingText,
                "Two-controller controls reference. Preserve the eleven lines."),
            ("ui.toolkit.controller_map.single", BlockiverseProjectBootstrapper.SingleControllerMappingText,
                "One-controller controls reference. A and B refer to right, X and Y to left. Preserve the eleven lines."),
            ("ui.value.canonical.balanced", "Balanced",
                "New World starting-biome value label; humanize-fallback parity for canonical id 'balanced'."),
            ("ui.value.canonical.creative", "Creative",
                "New World game-mode value label; humanize-fallback parity for canonical id 'creative'."),
            ("ui.value.canonical.drybrush", "Drybrush",
                "New World starting-biome value label; humanize-fallback parity for canonical id 'drybrush'."),
            ("ui.value.canonical.dunes", "Dunes",
                "New World starting-biome value label; humanize-fallback parity for canonical id 'dunes'."),
            ("ui.value.canonical.easy", "Easy",
                "New World difficulty value label; humanize-fallback parity for canonical id 'easy'."),
            ("ui.value.canonical.flat_builder", "Flat Builder",
                "New World world-preset value label; humanize-fallback parity for canonical id 'flat_builder'."),
            ("ui.value.canonical.hard", "Hard",
                "New World difficulty value label; humanize-fallback parity for canonical id 'hard'."),
            ("ui.value.canonical.highlands", "Highlands",
                "New World starting-biome value label; humanize-fallback parity for canonical id 'highlands'."),
            ("ui.value.canonical.meadow", "Meadow",
                "New World starting-biome value label; humanize-fallback parity for canonical id 'meadow'."),
            ("ui.value.canonical.normal", "Normal",
                "New World difficulty value label; humanize-fallback parity for canonical id 'normal'."),
            ("ui.value.canonical.pinewild", "Pinewild",
                "New World starting-biome value label; humanize-fallback parity for canonical id 'pinewild'."),
            ("ui.value.canonical.small", "Small (192x192)",
                "New World world-size value label for the 192x192 bounded world."),
            ("ui.value.canonical.medium", "Medium (256x256)",
                "New World world-size value label for the 256x256 bounded world."),
            ("ui.value.canonical.large", "Large (384x384)",
                "New World world-size value label for the 384x384 bounded world."),
            ("ui.value.canonical.x_large", "X-Large (512x512)",
                "New World world-size value label for the 512x512 bounded world."),
            ("ui.value.canonical.survival", "Survival",
                "New World game-mode value label; humanize-fallback parity for canonical id 'survival'."),
            ("ui.value.canonical.survival_terrain", "Survival Terrain",
                "New World world-preset value label; humanize-fallback parity for canonical id 'survival_terrain'."),
            ("ui.value.canonical.tundra", "Tundra",
                "New World starting-biome value label; humanize-fallback parity for canonical id 'tundra'."),
            ("ui.value.canonical.wetland", "Wetland",
                "New World starting-biome value label; humanize-fallback parity for canonical id 'wetland'."),

            // Gameplay vitals readout. The uGUI HUD wrote these words into one concatenated
            // sentence, so they never existed as entries of their own; the metered rows need each
            // as a standalone label (ADR 0010 amendment 2026-08-25).
            ("ui.screen.vitals.health", "Health",
                "Gameplay HUD vital label, beside a meter and a number. Noun, not a verb. The label column is about 110 px wide, so a long translation clips rather than wraps."),
            ("ui.screen.vitals.hunger", "Hunger",
                "Gameplay HUD vital label. The player's need for food, not their appetite. Same 110 px width constraint as Health."),
            ("ui.screen.vitals.thirst", "Thirst",
                "Gameplay HUD vital label. The player's need for water. Same 110 px width constraint."),
            ("ui.screen.vitals.stamina", "Stamina",
                "Gameplay HUD vital label. The exertion budget sprinting and harvesting consume. Same 110 px width constraint."),
            ("ui.screen.vitals.marker.low", "!",
                "One-character marker beside a gameplay HUD vital that has fallen below half. It exists so the warning does not depend on colour alone. Keep to one or two characters and prefer ASCII - it must render in every locale's font."),
            // Multiplayer presence subtitles. Hard-coded English in SurvivalFeedbackBridge until
            // 2026-08-25 — the bridge had no localization access, so there was nowhere to put a key.
            ("ui.status.multiplayer.player_joined", "Player joined.",
                "Subtitle shown when another player joins the session. A full sentence with a period, matching the other subtitle lines. 'Player' is any other person in the session, not a role or class."),
            ("ui.status.multiplayer.player_left", "Player left.",
                "Subtitle shown when another player leaves the session, whether deliberately or by disconnecting. Full sentence with a period."),
            ("ui.status.world.edge_near", "The land ends a little further on.",
                "Subtitle shown when the player comes within about fifty blocks of the edge of the world, which lies 8,192 blocks from where the world began. Gentle and in the voice of the world rather than a system warning. Full sentence with a period."),

            // Settings row for the diagnostic readout. Two entries rather than one Smart entry with
            // a state argument, because MenuAction labels resolve through Text(key, fallback) and
            // carry no arguments — the factory picks the key instead.
            ("ui.action.settings.debug_overlay_on", "Debug Overlay: On",
                "Settings row that turns the diagnostic readout OFF when pressed - the label states the CURRENT state, not the action, matching how the other stateful rows in this game read. 'Debug Overlay' is the developer-facing readout of position, biome, weather and frame time."),
            ("ui.action.settings.debug_overlay_off", "Debug Overlay: Off",
                "Settings row that turns the diagnostic readout ON when pressed. The label states the CURRENT state, not the action."),

            ("ui.screen.vitals.marker.critical", "!!",
                "Marker beside a gameplay HUD vital below a quarter - the more urgent partner of the low marker, and it must read as MORE severe than that one. Same one-to-two character ASCII constraint."),
        };

        // One batchmode entry for the whole UI Toolkit integration step: table entries first
        // (the generated screens bind them), then the Boot-scene menu generation.
        public static void ApplyAndGenerateMenus()
        {
            Apply();
            BlockiverseProjectBootstrapper.BootstrapUiToolkitMenus();
        }

        [MenuItem("Blockiverse/Localization/Backfill UI Toolkit Entries")]
        public static void Apply()
        {
            UpdateEnglishEntries(addMissingOnly: false);
            AssetDatabase.SaveAssets();
        }

        // Regenerating a menu should never ship a new key as its visible label, or
        // overwrite existing hand-edited English copy. Only explicit backfill updates
        // existing values. The menu generator saves assets once after generation.
        internal static void EnsureEntries() => UpdateEnglishEntries(addMissingOnly: true);

        static void UpdateEnglishEntries(bool addMissingOnly)
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(TableName);

            if (collection == null)
                throw new InvalidOperationException("UI String Table Collection missing — run the table migrator first.");

            Locale english = LocalizationEditorSettings.GetLocale("en");

            if (english == null)
                throw new InvalidOperationException("en locale missing.");

            var table = (StringTable)collection.GetTable(english.Identifier);
            int added = 0;

            foreach ((string key, string value, string commentText) in Entries.OrderBy(e => e.key, StringComparer.Ordinal))
            {
                StringTableEntry entry = table.GetEntry(key);

                if (entry == null)
                {
                    entry = table.AddEntry(key, value);
                    added++;
                }
                else if (addMissingOnly)
                    continue;

                entry.Value = value;
                // New formatted Journal strings use named arguments, e.g. {slot}.
                entry.IsSmart = value.Contains("{");
                EnsureComment(entry.SharedEntry, commentText);
            }

            if (addMissingOnly && added == 0)
                return;

            EditorUtility.SetDirty(table);
            EditorUtility.SetDirty(table.SharedData);
            EditorUtility.SetDirty(collection);

            BlockiverseLog.Info(
                BlockiverseLogCategory.Bootstrap,
                $"UI Toolkit table backfill: {added} entries added, {Entries.Length - added} already present.");
        }

        static void EnsureComment(SharedTableData.SharedTableEntry shared, string text)
        {
            Comment comment = shared.Metadata.GetMetadata<Comment>();

            if (comment == null)
            {
                comment = new Comment();
                shared.Metadata.AddMetadata(comment);
            }

            // The enforcement suite rejects empty and constructor-default comments; a
            // hand-written comment that already exists is left alone.
            if (string.IsNullOrWhiteSpace(comment.CommentText) || comment.CommentText == "Comment Text")
                comment.CommentText = text;
        }
    }
}
