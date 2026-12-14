#if UNITY_EDITOR
// Optional second part of the isolated simulator fixture. The input replay
// changes only tracked poses and OpenXR actions. These observations come from
// the live rig, world, inventory and UI, never from the requested inputs.
using System;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class BlockiverseEnvironmentReview
{
    MultiplayerSurvivalSync local;
    BlockiverseEquippedToolPresenter art;
    CreativeInteractionController editing;
    BlockiverseCreativeFlightController flight;
    GameplayHudController wrist;
    JournalClockController journal;
    BoxCollider wristCollider;
    GameplayScreensScreenController hub;
    InventoryScreenController bag;
    Button destinationButton;
    bool hovered;
    Vector3 lastButtonTarget;

    static readonly ItemId[] Tools =
    {
        ItemId.ReedwoodMallet, ItemId.FlintPickaxe, ItemId.ReedwoodAxe,
        ItemId.FlintSpade, ItemId.ReedwoodTiller, ItemId.FlintSickle, ItemId.ReedwoodKnife
    };
    float nextToolSample;
    BlockiverseLocomotionRayMediator reviewRay;
    BlockiverseNetworkAvatarRig avatar;
    int landings;
    bool watchingLandings;
    BlockiverseVfxCuePlayer reviewEffects;
    GameObject ring;
    HotbarStripController strip;
    Sprite toolIcon;

    void ObserveTool()
    {
        if (Time.unscaledTime < nextToolSample || art.ToolHand == null || local.EquippedItem.IsEmpty)
            return;
        var hand = art.ToolHand.transform;
        var id = local.EquippedItem.ItemId.Value;
        var item = hand.Find(id);
        var mesh = item != null ? item.GetComponentInChildren<MeshFilter>() : null;
        if (mesh == null || mesh.sharedMesh == null)
            return;

        nextToolSample = Time.unscaledTime + .10f;
        // Transform the imported bounds of the rendered instance, including
        // child mesh axes. Keep actual grip and pointer directions separate.
        Transform floor = origin.CameraFloorOffsetObject.transform;
        var eye = origin.Camera;
        Vector3 handle = hand.InverseTransformDirection(item.up);
        Vector3 grip = floor.InverseTransformPoint(hand.position);
        Vector3 axis = floor.InverseTransformDirection(hand.forward);
        rig.TryGetActiveInteractionRayPose(out _, out var ray);
        ray = floor.InverseTransformDirection(ray);
        var bounds = mesh.sharedMesh.bounds;
        var min = Vector3.positiveInfinity;
        var max = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
            var world = mesh.transform.TransformPoint(bounds.center + Vector3.Scale(bounds.extents, corner));
            var projected = eye.WorldToViewportPoint(world, Camera.MonoOrStereoscopicEye.Left);
            min = Vector3.Min(min, projected);
            max = Vector3.Max(max, projected);
        }
        Note("geometry", FormattableString.Invariant($"{id} {rig.ActiveToolHand} {grip.x:F4} {grip.y:F4} {grip.z:F4} {axis.x:F4} {axis.y:F4} {axis.z:F4} {ray.x:F4} {ray.y:F4} {ray.z:F4} {handle.x:F4} {handle.y:F4} {handle.z:F4} {min.x:F4} {min.y:F4} {min.z:F4} {max.x:F4} {max.y:F4} {max.z:F4}"));
    }

    partial void PrepareHand(Scenario scene)
    {
        if (ReviewingLanding)
        {
            if (scene == Scenario.FocusTeleport)
            {
                rig.ComfortSettings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                sound.AmbienceVolume = 0f;
                sound.ReducedParticles = rig.ActiveToolHand == BlockiverseControllerRole.Right;
                manager.WorldTimeClock.SetTimeScale(1f);
                var startingBag = local.LocalInventory.Copy();
                startingBag.SetSlot(0, ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodMallet));
                local.RestoreLocalInventory(startingBag, 0);
                return;
            }
            if (scene == Scenario.FocusWater)
            {
                FillPool(Scenario.Swim, enter: false);
                return;
            }
            if (scene is Scenario.FocusLost or Scenario.FocusAbsent or Scenario.FocusReady)
            {
                rig.SetSessionAvailability(true, scene != Scenario.FocusLost, scene != Scenario.FocusAbsent);
                return;
            }
        }
        if (scene == Scenario.NextTool)
        {
            local.SetSelectedHotbarSlot((local.SelectedHotbarSlotIndex + 1) % Tools.Length);
            return;
        }

        if (scene == Scenario.CampRain)
        {
            // Record one edited block, a single drop and an unambiguous clock/weather state.
            // All later menus, save writes and restores are driven by real controller input.
            manager.World.SetBlock(CampMarker, BlockRegistry.LumenQuartzCluster);
            manager.Presentation.RebuildDirty();
            // Discard the lane's temporary noon override. Set dusk with saved
            // ticks so the same time of day can be reconstructed on Continue.
            var clock = manager.WorldTimeClock;
            clock.ResetForWorld(0);
            clock.SetTimeScale(0f);
            int dusk = Mathf.RoundToInt(Mathf.Repeat(.5f - clock.NormalizedTime, 1f) * WorldConstants.TicksPerDay);
            clock.RestoreElapsedTicks(4L * WorldConstants.TicksPerDay + dusk + 1L);
            manager.SetWeather(WeatherState.HeavyRain);
            if (!local.TrySubmitDropOne(10, out _).Accepted)
                throw new InvalidOperationException("Could not drop the test log.");
            return;
        }
        if (scene == Scenario.DropBandage)
        {
            // A healthy player keeps the bandage. Give the test user a known
            // injury so the trigger must both spend an item and restore health.
            vitals.Vitals.RestoreHealth(65);
            local.LocalInventory.SetSlot(0, new ItemStack(ItemId.FieldBandage, 1));
            local.LocalInventory.SetSlot(2, ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodMallet));
            local.LocalInventory.SetSlot(3, new ItemStack(ItemId.Glowwick, 5));
            local.LocalInventory.SetSlot(6, new ItemStack(ItemId.ClearpaneGlass, 6));
            local.LocalInventory.SetSlot(10, new ItemStack(ItemId.BranchwoodLog, 12));
            local.LocalInventory.SetSlot(11, new ItemStack(ItemId.RawRosycopper, 3));
            local.SetSelectedHotbarSlot(0);
            if (!local.TrySubmitDropOne(0, out _).Accepted)
                throw new InvalidOperationException("The game rejected Drop One.");
            Vector3 drop = origin.CameraFloorOffsetObject.transform.InverseTransformPoint(local.VisibleGroundItems[0].Position);
            Note("drop", FormattableString.Invariant($"{drop.x:F5} {drop.y:F5} {drop.z:F5}"));
            return;
        }

        Move(x, y + .04f, z);
        local = FindAnyObjectByType<MultiplayerSurvivalSync>();
        art = rig.GetComponent<BlockiverseEquippedToolPresenter>();
        editing = FindAnyObjectByType<CreativeInteractionController>();
        flight = FindAnyObjectByType<BlockiverseCreativeFlightController>();
        wrist = FindAnyObjectByType<GameplayHudController>();
        wristCollider = wrist.GetComponent<BoxCollider>();
        if (destination == "CampReturn")
        {
            journal = FindAnyObjectByType<JournalClockController>(FindObjectsInactive.Include);
            pause = FindAnyObjectByType<PauseScreenController>(FindObjectsInactive.Include);
            title = FindAnyObjectByType<TitleScreenController>(FindObjectsInactive.Include);
            confirm = FindAnyObjectByType<ConfirmDialogController>(FindObjectsInactive.Include);
            session = FindAnyObjectByType<BlockiverseWorldSessionController>();
        }
        hub = FindAnyObjectByType<GameplayScreensScreenController>();
        bag = FindAnyObjectByType<InventoryScreenController>();
        var settings = rig.ComfortSettings;
        settings.SingleControllerHand = scene == Scenario.LeftHand ? BlockiverseControllerRole.Left : BlockiverseControllerRole.Right;
        settings.SingleControllerEnabled = true;
        settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
        settings.SmoothTurnEnabled = false;
        settings.SnapTurnDegrees = 45;
        settings.PlaceModifierToggleEnabled = settings.SprintToggleEnabled = settings.CrouchToggleEnabled = false;
        editing.SetBlockEditingEnabled(true);
        if (ReviewingLanding)
        {
            avatar = rig.GetComponent<BlockiverseNetworkAvatarRig>();
            foreach (var ray in rig.GetComponentsInChildren<BlockiverseLocomotionRayMediator>(true))
                if (ray.Hand == settings.SingleControllerHand)
                    reviewRay = ray;
            ring = reviewRay.TeleportRay.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.XRInteractorLineVisual>().reticle;
            if (!watchingLandings)
            {
                strip = FindAnyObjectByType<HotbarStripController>(FindObjectsInactive.Include);
                toolIcon = rig.GetComponent<BlockiverseItemIconLibrary>().ResolveArtwork(ItemId.ReedwoodMallet.Value).Sprite;
                reviewEffects = rig.GetComponent<BlockiverseVfxCuePlayer>();
                reviewEffects.CuePlayed += OnLandingEffect;
                rig.TeleportationProvider.locomotionEnded += CountLanding;
                watchingLandings = true;
            }
        }
        if (ReviewingTools)
        {
            for (int i = 0; i < Tools.Length; i++)
                local.LocalInventory.SetSlot(i, ItemRegistry.Default.CreateItemStack(Tools[i]));
            local.SetSelectedHotbarSlot(0);
        }
    }

    void CountLanding(UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider _)
    {
        landings++;
        int sample = active != null ? System.Threading.Volatile.Read(ref active.Written) : -1;
        Note("arrival", $"{sample} {GaitSample()}");
    }

    void OnLandingEffect(BlockiverseVfxCue cue, Vector3 position)
    {
        if (cue != BlockiverseVfxCue.TeleportArrivalPuff)
            return;

        int particles = 0;
        foreach (var system in reviewEffects.Pool.GetComponentsInChildren<ParticleSystem>())
            if (system.name.StartsWith("VFX Particle ", StringComparison.Ordinal) &&
                Vector3.Distance(system.transform.position, position) < .001f && !system.emission.enabled)
                particles += system.particleCount;
        Note("puff", FormattableString.Invariant($"{particles} {position.x:F3} {position.y:F3} {position.z:F3}"));
    }

    partial void ReleaseHandReview()
    {
        if (reviewEffects != null)
            reviewEffects.CuePlayed -= OnLandingEffect;
        if (watchingLandings && rig != null && rig.TeleportationProvider != null)
            rig.TeleportationProvider.locomotionEnded -= CountLanding;
    }

    partial void ObserveHand()
    {
        if (local == null)
            return;

        if (ReviewingTools)
        {
            ObserveTool();
            return;
        }
        string screen = menu.Router.InputTarget == MenuActions.ConfirmModal ? "Confirm" :
            menu.IsActiveScreen(MenuActions.TitleScreen) ? "Title" :
            menu.IsActiveScreen(MenuActions.GameplayHudScreen) ? "HUD" :
            menu.IsActiveScreen(MenuActions.GameplayScreensScreen) ? "Screens" :
            menu.IsActiveScreen(MenuActions.InventoryScreen) ? "Inventory" :
            menu.IsActiveScreen(MenuActions.CatalogScreen) ? "Blocks" :
            menu.IsActiveScreen(MenuActions.PauseScreen) ? "Pause" : "Other";
        bool inventory = screen == "Inventory";
        if (screen == "Screens")
            ObserveDestination(hub, destination == "HandsCreative" ? "bv-action-3" : "bv-action-0", "button");
        else if (inventory)
        {
            bool hold = local.SelectedHotbarSlotIndex == 2;
            ObserveDestination(bag, hold ? "bv-hold-use" : "bv-slot-3", hold ? "hold" : "mallet");
        }
        else if (destination == "CampReturn")
            ObserveCampButton(screen);
        else
            ForgetDestination();
        var hand = art.ToolHand;
        var held = local.EquippedItem;
        var root = origin.transform;
        var pos = root.position;
        bool shown = !held.IsEmpty && hand != null && hand.transform.Find(held.ItemId.Value) != null;
        bool covered = wrist.IsWristMenuOpen || wristCollider.enabled;
        bool selected = inventory && bag.Root.Q<Button>("bv-slot-3").ClassListContains("hs-button--selected");
        var label = inventory ? bag.Root.Q<Label>("bv-slot-name").text : string.Empty;
        int Bit(bool state) => state ? 1 : 0;
        if (ReviewingLanding)
        {
            if (stage == nameof(Scenario.FocusWater))
            {
                var swim = rig.SwimProvider;
                Note("tread", FormattableString.Invariant($"{pos.y:F4} {head.position.y:F4} {swim.VerticalVelocity:F4} {Bit(swim.GravityLockHeld)} {Bit(swim.Submersion.BodySubmerged)} {Bit(swim.Submersion.HeadSubmerged)} {Bit(water.EyeUnderwater)} {water.SubmergedBlend:F3} {Bit(cues.IsLoopActive(BlockiverseAudioCue.SubmergedLoop))} {water.BubbleVolume?.CurrentEmissionRate ?? 0:F1} {Bit(rig.ComfortSettings.SwimPassiveSinkEnabled)}"));
            }
            var arc = reviewRay.TeleportRay;
            bool hit = arc.isActiveAndEnabled && arc.hasSelection;
            if (arc.isActiveAndEnabled)
            {
                var rayOrigin = arc.rayOriginTransform;
                var point = root.InverseTransformPoint(rayOrigin.position);
                var axis = root.InverseTransformDirection(rayOrigin.forward);
                Note("arc", FormattableString.Invariant($"{point.x:F4} {point.y:F4} {point.z:F4} {axis.x:F4} {axis.y:F4} {axis.z:F4}"));
            }
            Vector3 target = hit && arc.TryGetCurrent3DRaycastHit(out var result) ? result.point : Vector3.zero;
            var slot = strip.Root?.Q<VisualElement>("bv-hotbar-slot-0");
            var icon = slot?.Q<VisualElement>("bv-hotbar-slot-0-icon");
            bool occupied = toolIcon != null && icon != null && icon.style.backgroundImage.value.sprite == toolIcon &&
                slot.ClassListContains("hb-slot--occupied") && slot.ClassListContains("hb-slot--selected");
            bool visible = ring != null && ring.activeInHierarchy;
            float offset = visible ? Vector3.Distance(ring.transform.position, target) : -1f;
            Note("focus", FormattableString.Invariant($"{Bit(rig.InputSuspended)} {Bit(avatar.FirstPersonFallbackVisualsSuppressed)} {Bit(reviewRay.InteractionRay.isActiveAndEnabled)} {Bit(arc.isActiveAndEnabled)} {Bit(hit)} {landings} {target.x:F3} {target.y:F3} {target.z:F3} {manager.WorldTimeClock.TotalElapsedTicks} {Bit(BlockiverseRuntimeState.IsGamePaused)} {Bit(BlockiverseRuntimeState.AllowWorldInput)} {Bit(visible)} {offset:F3} {Bit(rig.SwimLocomotionActive)} {Bit(occupied)}"));
        }
        if (destination == "CampReturn")
            ObserveCampState(screen, shown);
        Note("hand", FormattableString.Invariant($"{screen} {rig.ActiveMoveHand} {rig.ActiveTurnHand} {rig.ActiveToolHand} {rig.ActiveUiHand} {Bit(rig.CanUseToolHand)} {pos.x:F4} {pos.y:F4} {pos.z:F4} {root.eulerAngles.y:F2} {rig.MoveInputMagnitude:F3} {Bit(rig.SprintActive)} {Bit(rig.CrouchHeldRaw)} {Bit(rig.PlaceModifierActive)} {Bit(editing.BlockEditingEnabled)} {Bit(flight != null && flight.IsFlightActive)} {local.SelectedHotbarSlotIndex} {local.VisibleGroundItems.Count} {(held.IsEmpty ? "-" : held.ItemId.Value)} {Bit(shown)} {Bit(hovered)} {Bit(covered)} {Bit(selected)} {Bit(!string.IsNullOrWhiteSpace(label))} {vitals.Vitals.CurrentHealth}"));
    }

    PauseScreenController pause;
    TitleScreenController title;
    ConfirmDialogController confirm;
    BlockiverseWorldSessionController session;
    BlockPosition CampMarker => new(x + 1, y, z + 4);

    void ObserveCampButton(string screen)
    {
        if (screen == "Confirm" && stage == nameof(Scenario.CampConfirm) &&
            confirm.RenderedActionIds.Count > 0 && confirm.RenderedActionIds[0] == MenuActions.ConfirmAccept)
        {
            ObserveDestination(confirm, "bv-confirm-action-0", "accept");
            return;
        }
        if (screen == "Pause" && stage == nameof(Scenario.CampSave))
            ObserveAction(pause, BlockiverseLocalization.Keys.PauseSaveGame, "save");
        else if (screen == "Pause" && stage == nameof(Scenario.CampLeave))
            ObserveAction(pause, BlockiverseLocalization.Keys.PauseReturnToTitle, "leave");
        else if (screen == "Title" && stage == nameof(Scenario.CampContinue))
            ObserveAction(title, BlockiverseLocalization.Keys.TitleContinue, "continue");
        else
            ForgetDestination();
    }

    void ObserveAction(ActionListScreenController controller, string key, string marker)
    {
        if (destinationButton != null && destinationButton.panel != null &&
            destinationButton.text == BlockiverseLocalization.Text(key))
        {
            ObserveDestination(controller, destinationButton.name, marker);
            return;
        }
        ForgetDestination();
        var actions = controller.Root?.Q<ScrollView>("bv-actions");
        if (actions == null)
            return;
        string label = BlockiverseLocalization.Text(key);
        foreach (var child in actions.Children())
        {
            if (child is not Button button || !button.enabledInHierarchy || button.text != label)
                continue;
            actions.ScrollTo(button);
            ObserveDestination(controller, button.name, marker);
            break;
        }
    }

    void ObserveCampState(string screen, bool shown)
    {
        var world = manager.World;
        bool marked = world != null && world.Bounds.Contains(CampMarker) &&
                      world.GetBlock(CampMarker) == BlockRegistry.LumenQuartzCluster;
        bool saved = screen == "Pause" && pause.Root?.Q<Label>("bv-status")?.text ==
                     BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveSucceeded);
        bool live = screen == "HUD" && BlockiverseRuntimeState.AllowWorldInput && !rig.LocomotionSuppressed &&
                    manager.Presentation != null && manager.Presentation.SpawnRegionReady;
        string reading = live ? journal.Root?.Q<Label>("bv-day-time")?.text : null;
        int colon = reading?.IndexOf(':') ?? -1;
        string time = colon >= 2 && colon + 2 < reading.Length ? reading.Substring(colon - 2, 5) : "-";
        Note("camp", $"screen={screen} time={time} live={live} marked={marked} saved={saved} session={session.HasActiveSession} " +
            $"seed={world?.Seed} ticks={manager.WorldTimeClock?.TotalElapsedTicks} weather={manager.CurrentWeatherState} " +
            $"rain={cues.IsLoopActive(BlockiverseAudioCue.RainHeavyLoop)} loops={cues.ActiveLoopCount} " +
            $"logs={local.LocalInventory.GetSlot(10).Count} drops={local.VisibleGroundItems.Count} held={shown}");
    }

    void ObserveDestination(UiToolkitScreenController controller, string name, string marker)
    {
        if (controller == null || !controller.TryGetComponent(out UIDocument document) || !document.TryGetComponent(out BoxCollider panel))
            return;
        var root = document.rootVisualElement;
        var button = root?.Q<Button>(name);
        if (button == null || button.panel == null || !(button.layout.width > 1) || !panel.enabled)
            return;
        if (destinationButton != button)
        {
            ForgetDestination();
            destinationButton = button;
            button.RegisterCallback<PointerEnterEvent>(EnteredButton);
            button.RegisterCallback<PointerLeaveEvent>(LeftButton);
        }

        // A world-space element's worldBound already has panel scale and
        // orientation applied. Start in root pixels before transforming once.
        Vector2 offset = button.ChangeCoordinatesTo(root, button.layout.size * .5f) - root.layout.size * .5f;
        Vector3 target = document.transform.TransformPoint(new Vector3(
            offset.x * panel.size.x / document.worldSpaceSize.x,
            -offset.y * panel.size.y / document.worldSpaceSize.y, 0));
        Vector3 point = origin.CameraFloorOffsetObject.transform.InverseTransformPoint(target);
        if (point.z > 0 && (lastButtonTarget - point).sqrMagnitude > 1e-6f)
        {
            lastButtonTarget = point;
            Note(marker, FormattableString.Invariant($"{point.x:F5} {point.y:F5} {point.z:F5}"));
        }
    }

    void EnteredButton(PointerEnterEvent _) => hovered = true;
    void LeftButton(PointerLeaveEvent _) => hovered = false;

    partial void ForgetDestination()
    {
        if (destinationButton == null)
            return;
        destinationButton.UnregisterCallback<PointerEnterEvent>(EnteredButton);
        destinationButton.UnregisterCallback<PointerLeaveEvent>(LeftButton);
        destinationButton = null;
        lastButtonTarget = default;
        hovered = false;
    }
}
#endif
