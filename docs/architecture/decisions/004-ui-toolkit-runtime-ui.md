# ADR 004: UI Toolkit runtime UI

## Decision

Use UI Toolkit for routed menus and contextual documents. The startup splash
and legacy Block Menu use uGUI. Keep the menu router and action IDs stable
behind the frontend boundary. Generate documents from `[UiToolkitScreen]`
declarations through the bootstrapper. Use the shared stylesheet plus
screen-specific sheets resolved by document name.

### Screen lifecycle

`UiToolkitScreenController` owns `Awake`, `OnEnable`, and `OnDisable`.
Screens use its lifecycle hooks. Unity dispatches the derived lifecycle
message in place of the base handler, which can prevent document attachment.
Apply screen-specific collapse rules to a child of `bv-screen-root`. The
router controls the root's inline display value.

### Input and rendering

Each tracked controller uses one XRI interaction ray and one passive reticle.
Use the cached physics contact for panel picking. Resolve virtual world targets
along that same path, respecting blocking surfaces. The selected point drives
the reticle, tool feedback and gameplay. Neither the target name nor the current
screen chooses a cursor implementation. Keep the reticle free of colliders.
The separate teleport arc handles landing selection only.

Give each interactive world-space document a trigger collider on Unity UI
layer 5. The rig's two interaction rays include this layer plus the world
layers. Panel input accepts only layer 5. Narrow the runtime rays to panel
input when the router reserves input for a panel. In play enable the panel
layer only for a hand eligible to select the nearby wrist menu. Keep the
world behind passive information reachable. The editor validator inspects
the intersection of both rays and the panel input configuration. A single
misconfigured hand must fail validation.

Route the main-camera transparent interaction pass over layers 5 and 10
after water. Exclude both from the earlier transparent pass. Render the
stereo reticle last with a dark rim and bright centre. It follows the resolved
hit, scales by distance and disappears on a miss. Never attach a graphic to the
UI document to simulate the pointer. The 18 cm line indicates aim direction.
Its drawn length does not cap the six-metre ray.

Use direct world-space panels and reserve UI composition layers for the
startup splash. The Quest implementation uses XRI. The
[capability policy](../architecture-plan.md#2-how-to-choose-an-sdk) governs
future providers while preserving the shared interaction path.

The [menu rules](../../game-design/rulesets/voxel_survival_menus.md) own
gestures, placement, wrist content, passive displays and dismissal. See
[Addendum G](../addenda/G-ui-accessibility.md) for accessibility and shared
interaction across devices.
