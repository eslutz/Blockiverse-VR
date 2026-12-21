"""Field Journal one-shots. Only this module is needed by the validators.
Change a menu row's variant and rebuild to audition a different mix.
The world recordings always select a numbered take where one exists.
"""

# Shipping WAV stem -> (variant, generator key, trigger).
JOURNAL = {
    "ui_select": ("A", "ui_select", "Navigate menus or choose a recipe"),
    "ui_confirm": ("A", "ui_confirm", "Confirm a choice"),
    "ui_cancel": ("A", "ui_cancel", "Back out of a dialog or menu"),
    "ui_setting": ("A", "setting", "Change a control or preference"),
    "ui_page": ("A", "page", "Change tab, category or page"),
    "inventory_open": ("A", "inventory_open", "Open inventory or Creative catalog"),
    "inventory_close": ("A", "inventory_close", "Stow inventory or Creative catalog"),
    "ui_slot": ("A", "slot", "Select a stack, block or hotbar slot"),
    "ui_swap": ("A", "swap", "Move, exchange, transfer or drop a stack"),
    "ui_pin": ("A", "pin", "Pin or replace a recipe"),
    "ui_unpin": ("A", "unpin", "Remove a recipe pin"),
    "listen_start": ("A", "listen_start", "A held press starts recording"),
    "listen_stop": ("A", "listen_stop", "Recording has stopped"),
    "wrist_open": ("A", "wrist", "Set down the wrist menu"),
    "vital_half": ("A", "half", "Health, food, water or stamina falls to half"),
    "vital_quarter": ("A", "quarter", "Health, food, water or stamina falls to a quarter"),
    "craft_success": ("B", "craft_success", "Craft or repair succeeded"),
    "craft_fail": ("A", "craft_fail", "Craft or repair failed"),
    "multiplayer_join": ("B", "multiplayer_join", "A player joined"),
    "multiplayer_leave": ("B", "multiplayer_leave", "A player left"),
    "pickup_item": ("World", "pickup_item", "Collect a loose stack"),
    "tool_wrong": ("World", "tool_wrong", "Action blocked or inventory full"),
    "container_open": ("World", "container_open", "Open storage"),
    "container_close": ("World", "container_close", "Close storage"),
}

for family in ("wood", "stone", "soil"):
    for action in ("break", "place"):
        key = f"block_{action}_{family}"
        JOURNAL[key] = ("World", key, f"{action.capitalize()} {family}")

for material in ("soft", "stone"):
    for take in range(1, 4):
        key = f"tool_hit_{material}_{take:02}"
        JOURNAL[key] = ("World", key, f"Tool contact with {material} material, take {take}")
