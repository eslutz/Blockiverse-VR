using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;

namespace Blockiverse.UI
{
    // Both target labels and captions read the dispatcher's decision. Translation
    // happens when the decision changes, never in the per-frame hit test.
    internal static class AimText
    {
        public static string Trigger(UseVerb value) => value switch
        {
            UseVerb.Select => UiText.Get("ui.trigger.select"),
            UseVerb.ApplyTool => UiText.Get("ui.trigger.apply_tool"),
            UseVerb.Strike => UiText.Get("ui.trigger.strike"),
            UseVerb.Visit => UiText.Get("ui.trigger.visit"),
            UseVerb.Feed => UiText.Get("ui.trigger.feed"),
            UseVerb.Care => UiText.Get("ui.trigger.care"),
            UseVerb.Identify => UiText.Get("ui.trigger.identify"),
            UseVerb.RecoverPack => UiText.Get("ui.trigger.recover_pack"),
            UseVerb.MarkExit => UiText.Get("ui.trigger.mark_exit"),
            UseVerb.RestoreHearth => UiText.Get("ui.trigger.restore_hearth"),
            UseVerb.Sleep => UiText.Get("ui.trigger.sleep"),
            UseVerb.Sit => UiText.Get("ui.trigger.sit"),
            UseVerb.PlantGarden => UiText.Get("ui.trigger.plant_garden"),
            UseVerb.Gather => UiText.Get("ui.trigger.gather"),
            UseVerb.Compost => UiText.Get("ui.trigger.compost"),
            UseVerb.Tend => UiText.Get("ui.trigger.tend"),
            UseVerb.Retrieve => UiText.Get("ui.trigger.retrieve"),
            UseVerb.ChangeRoute => UiText.Get("ui.trigger.change_route"),
            UseVerb.OpenDoor => UiText.Get("ui.trigger.open_door"),
            UseVerb.CloseDoor => UiText.Get("ui.trigger.close_door"),
            UseVerb.OpenContainer => UiText.Get("ui.trigger.open_container"),
            UseVerb.OpenStation => UiText.Get("ui.trigger.open_station"),
            UseVerb.DrinkWater => UiText.Get("ui.trigger.drink_water"),
            UseVerb.Strip => UiText.Get("ui.trigger.strip"),
            UseVerb.Refuel => UiText.Get("ui.lantern.refuel"),
            UseVerb.DirtPath => UiText.Get("ui.path.dirt"),
            UseVerb.GravelPath => UiText.Get("ui.path.gravel"),
            UseVerb.StonePath => UiText.Get("ui.path.stone"),
            UseVerb.RemovePath => UiText.Get("ui.path.remove"),
            UseVerb.Till => UiText.Get("ui.trigger.till"),
            UseVerb.Plant => UiText.Get("ui.trigger.plant"),
            UseVerb.Fill => UiText.Get("ui.trigger.fill"),
            UseVerb.Pour => UiText.Get("ui.trigger.pour"),
            UseVerb.Eat => UiText.Get("ui.trigger.eat"),
            UseVerb.Drink => UiText.Get("ui.trigger.drink"),
            UseVerb.Bandage => UiText.Get("ui.trigger.bandage"),
            UseVerb.Place => UiText.Get("ui.trigger.place"),
            _ => string.Empty
        };

        public static string Grip(TakeVerb value) => value switch
        {
            TakeVerb.Stop => UiText.Get("ui.grip.stop"),
            TakeVerb.PickUp => UiText.Get("ui.grip.pick_up"),
            TakeVerb.Mine => UiText.Get("ui.grip.mine"),
            TakeVerb.Break => UiText.Get("ui.grip.break"),
            _ => string.Empty
        };

        public static string Hint(UseHint value) => value switch
        {
            UseHint.PanelOpen => UiText.Get("ui.hint.panel_open"),
            UseHint.MoveCloser => UiText.Get("ui.hint.move_closer"),
            UseHint.Retreating => UiText.Get("ui.hint.retreating"),
            UseHint.NeedsFuel => UiText.Get("ui.hint.needs_fuel"),
            UseHint.NeedsStriker => UiText.Get("ui.hint.needs_striker"),
            UseHint.Recovering => UiText.Get("ui.hint.recovering"),
            UseHint.Working => UiText.Get("ui.hint.working"),
            UseHint.Sleeping => UiText.Get("ui.hint.sleeping"),
            UseHint.Sitting => UiText.Get("ui.hint.sitting"),
            UseHint.Resting => UiText.Get("ui.aim.rest"),
            UseHint.Walking => UiText.Get("ui.hint.walking"),
            UseHint.Carrying => UiText.Get("ui.hint.carrying"),
            UseHint.Watching => UiText.Get("ui.hint.watching"),
            UseHint.Speaking => UiText.Get("ui.hint.speaking"),
            UseHint.Eating => UiText.Get("ui.hint.eating"),
            UseHint.Reading => UiText.Get("ui.hint.reading"),
            UseHint.Fishing => UiText.Get("ui.hint.fishing"),
            UseHint.Sweeping => UiText.Get("ui.hint.sweeping"),
            UseHint.Waving => UiText.Get("ui.hint.waving"),
            UseHint.Pointing => UiText.Get("ui.hint.pointing"),
            UseHint.Playing => UiText.Get("ui.hint.playing"),
            UseHint.Celebrating => UiText.Get("ui.hint.celebrating"),
            UseHint.Idle => UiText.Get("ui.hint.idle"),
            UseHint.HostileNear => UiText.Get("ui.hint.hostile_near"),
            UseHint.EmptyHandDrinks => UiText.Get("ui.hint.empty_hand_drinks"),
            UseHint.NoBenefit => UiText.Get("ui.hint.no_benefit"),
            UseHint.NeedsWater => UiText.Get("ui.hint.needs_water"),
            UseHint.CannotPlace => UiText.Get("ui.hint.cannot_place"),
            UseHint.StandFirst => UiText.Get("ui.hint.stand_first"),
            UseHint.Growing => UiText.Get("ui.hint.growing"),
            UseHint.NeedsTool => UiText.Get("ui.hint.needs_tool"),
            UseHint.RestoreWater => UiText.Get("ui.hint.restore_water"),
            UseHint.Occupied => UiText.Get("ui.hint.occupied"),
            UseHint.AlreadyFed => UiText.Get("ui.hint.already_fed"),
            _ => string.Empty
        };

        public static string Refused(SurvivalCommandFailureReason value) => value switch
        {
            SurvivalCommandFailureReason.AwaitingHostWorldSnapshot => UiText.Get("ui.refused.awaiting_host_world_snapshot"),
            SurvivalCommandFailureReason.HostOnlyAuthorityOperation => UiText.Get("ui.refused.host_only_authority_operation"),
            SurvivalCommandFailureReason.HarvestRejected => UiText.Get("ui.refused.harvest_rejected"),
            SurvivalCommandFailureReason.MutationRejected => UiText.Get("ui.refused.mutation_rejected"),
            SurvivalCommandFailureReason.MissingRecipe => UiText.Get("ui.refused.missing_recipe"),
            SurvivalCommandFailureReason.CraftingRejected => UiText.Get("ui.refused.crafting_rejected"),
            SurvivalCommandFailureReason.InvalidTransfer => UiText.Get("ui.refused.invalid_transfer"),
            SurvivalCommandFailureReason.InventoryFull => UiText.Get("ui.refused.inventory_full"),
            SurvivalCommandFailureReason.SharedCrateEmpty => UiText.Get("ui.refused.shared_crate_empty"),
            SurvivalCommandFailureReason.DuplicateRequest => UiText.Get("ui.refused.duplicate_request"),
            SurvivalCommandFailureReason.NotPlaceable => UiText.Get("ui.refused.not_placeable"),
            SurvivalCommandFailureReason.PlacementRejected => UiText.Get("ui.refused.placement_rejected"),
            SurvivalCommandFailureReason.NotStrippable => UiText.Get("ui.refused.not_strippable"),
            SurvivalCommandFailureReason.StripRejected => UiText.Get("ui.refused.strip_rejected"),
            SurvivalCommandFailureReason.NotTillable => UiText.Get("ui.refused.not_tillable"),
            SurvivalCommandFailureReason.TillRejected => UiText.Get("ui.refused.till_rejected"),
            SurvivalCommandFailureReason.TillRequiresWater => UiText.Get("ui.refused.till_requires_water"),
            SurvivalCommandFailureReason.NotPlantable => UiText.Get("ui.refused.not_plantable"),
            SurvivalCommandFailureReason.PlantRejected => UiText.Get("ui.refused.plant_rejected"),
            SurvivalCommandFailureReason.RepairRejected => UiText.Get("ui.refused.repair_rejected"),
            SurvivalCommandFailureReason.NotAStation => UiText.Get("ui.refused.not_a_station"),
            SurvivalCommandFailureReason.StationRejected => UiText.Get("ui.refused.station_rejected"),
            SurvivalCommandFailureReason.NotConsumable => UiText.Get("ui.refused.not_consumable"),
            SurvivalCommandFailureReason.NotBucketUse => UiText.Get("ui.refused.not_bucket_use"),
            SurvivalCommandFailureReason.BucketRejected => UiText.Get("ui.refused.bucket_rejected"),
            SurvivalCommandFailureReason.GameModeRejected => UiText.Get("ui.refused.game_mode_rejected"),
            SurvivalCommandFailureReason.OutOfReach => UiText.Get("ui.refused.out_of_reach"),
            SurvivalCommandFailureReason.PendingRequestLimitReached => UiText.Get("ui.refused.pending_request_limit_reached"),
            SurvivalCommandFailureReason.DeathDropCooldown => UiText.Get("ui.refused.death_drop_cooldown"),
            SurvivalCommandFailureReason.NoConsumableBenefit => UiText.Get("ui.refused.no_consumable_benefit"),
            _ => UiText.Get("ui.aim.failure")
        };

        public static string Rest(RestNotice notice) => notice.Outcome switch
        {
            RestOutcome.TooFar => UiText.Get("ui.hint.move_closer"),
            RestOutcome.Occupied => UiText.Get("ui.hint.occupied"),
            RestOutcome.Obstructed => UiText.Get("ui.rest.obstructed"),
            RestOutcome.Daytime => UiText.Get("ui.rest.day"),
            RestOutcome.Unsafe => UiText.Get("ui.rest.danger"),
            RestOutcome.StandFirst => UiText.Get("ui.hint.stand_first"),
            RestOutcome.Seated => UiText.Get("ui.rest.seated"),
            RestOutcome.Waiting => UiText.Get("ui.rest.waiting", ("count", notice.Sleepers), ("active", notice.Active)),
            RestOutcome.Sleeping => UiText.Get("ui.rest.sleeping", ("count", notice.Sleepers), ("active", notice.Active)),
            RestOutcome.Awake => UiText.Get("ui.rest.awake"),
            RestOutcome.StandBlocked => UiText.Get("ui.rest.blocked"),
            _ => UiText.Get("ui.rest.not_ready")
        };

        public static string Target(in InteractionAim aim, string panel = null, bool visiting = false)
        {
            ref readonly var c = ref aim.Context;
            if (aim.Tool != CreativeTool.None) return UiText.Get("ui.tools.cancel");
            if (aim.Contact.HasValue) return Block(c.Solid);
            if (c.PanelOpen)
            {
                string key = panel switch
                {
                    MenuActions.PeopleScreen => visiting ? "ui.aim.visit" : "ui.wrist.journal",
                    MenuActions.CreativeToolsScreen => "ui.wrist.tools",
                    MenuActions.CatalogScreen => "ui.wrist.blocks",
                    MenuActions.StationMenuScreen => "ui.aim.station",
                    MenuActions.StationCrateScreen => "ui.aim.crate",
                    _ => "ui.wrist.pack"
                };
                return UiText.Get("ui.aim.open", ("name", UiText.Get(key)));
            }
            if (c.Drop != 0) return Item(aim.Pickup);
            if (c.Actor is { } actor)
            {
                var spec = NpcCatalog.Get(actor.Kind);
                if (actor.Kind.Named() || actor.Kind.Worker())
                {
                    // A food action or an out-of-reach hint can occupy the action line.
                    var status = UseVerbResolver.Activity(actor);
                    if (actor.Refueling || aim.Decision.Hint != status || aim.Decision.Trigger == UseVerb.Visit)
                        return UiText.Get("ui.aim.pair", ("name", spec.Name),
                            ("detail", actor.Refueling ? UiText.Get("ui.hint.refueling") : Hint(status)));
                }
                return actor.Kind.Hostile()
                    ? UiText.Get("ui.aim.health", ("name", spec.Name), ("current", actor.Hp),
                        ("maximum", spec.Health)) : spec.Name;
            }
            if (c.Site == UseVerb.RecoverPack) return UiText.Get("ui.aim.pack");
            if (c.Site == UseVerb.MarkExit) return UiText.Get("ui.aim.dock");
            if (c.Site == UseVerb.RestoreHearth) return UiText.Get("ui.aim.kiln");
            if (c.Garden is { } garden)
            {
                var name = Item(GardenCatalog.Get(garden.Kind).Stock);
                if (garden.Kind == GardenKind.RouteBoard && garden.Destination > 0 &&
                    garden.Destination <= NpcCatalog.Residents.Count)
                    return UiText.Get("ui.aim.pair", ("name", name),
                        ("detail", NpcCatalog.Get(NpcCatalog.Residents[garden.Destination - 1]).Name));
                return name;
            }
            if (c.Block.HasValue || c.Solid.HasValue)
            {
                string name = Block(c.Block ?? c.Solid);
                if (!c.Creative && c.Block == BlockRegistry.Fireplace)
                {
                    string fuel = !FireplaceFuel.Lit(c.GroundState) ? Hint(UseHint.NeedsFuel) :
                        UiText.Get("ui.lantern.charge", ("percent", FireplaceFuel.Percent(c.GroundState)));
                    return UiText.Get("ui.aim.pair", ("name", name), ("detail", fuel));
                }
                if (!c.Creative && c.Block == BlockRegistry.Lantern)
                {
                    string detail = !c.MirroredFuel
                        ? UiText.Get("ui.lantern.charge", ("percent", LanternFuel.Percent(c.GroundState)))
                        : UiText.Get(LanternFuel.IsEmpty(c.GroundState) ? "ui.lantern.empty" :
                            LanternFuel.IsLow(c.GroundState) ? "ui.lantern.low_fuel" : "ui.lantern.lit");
                    return UiText.Get("ui.aim.pair", ("name", name), ("detail", detail));
                }
                if (aim.Decision.Hint != UseHint.None &&
                    (aim.Decision.Trigger != UseVerb.None || aim.Decision.Grip != TakeVerb.None))
                    return UiText.Get("ui.aim.pair", ("name", name), ("detail", Reason(aim)));
                if (NoDrop(aim))
                    return UiText.Get("ui.aim.pair", ("name", name), ("detail", MiningRequirement(aim)));
                return name;
            }
            return c.Resting ? UiText.Get("ui.aim.rest") : Item(c.Held.ItemId);
        }

        static string Block(BlockId? id) => id is { } value && BlockRegistry.Default.TryGet(value, out var definition)
            ? definition.Name : string.Empty;

        static string Item(ItemId id) => !id.IsNone && ItemRegistry.Default.TryGet(id, out var definition)
            ? definition.Name : string.Empty;

        public static string Use(in InteractionAim aim)
        {
            var verb = aim.Decision.Trigger;
            if (verb == UseVerb.ApplyTool)
                return UiText.Get(aim.Tool switch
                {
                    CreativeTool.FirstCorner => "ui.tools.first",
                    CreativeTool.SecondCorner => "ui.tools.second",
                    CreativeTool.DirtPath => "ui.path.dirt",
                    CreativeTool.GravelPath => "ui.path.gravel",
                    CreativeTool.StonePath => "ui.path.stone",
                    CreativeTool.RemovePath => "ui.path.remove",
                    CreativeTool.Pick => "ui.tools.pick",
                    CreativeTool.Paste => "ui.tools.paste",
                    CreativeTool.SpawnTree => "ui.tools.tree",
                    CreativeTool.SpawnRuin => "ui.tools.ruin",
                    _ => "ui.trigger.apply_tool"
                });
            string text = Trigger(verb);
            if (verb == UseVerb.Place) return UiText.Get("ui.aim.place",
                ("name", Block(aim.Context.SelectedBlock)));
            // Food always acts on the held stack, never on the distant target.
            if (verb == UseVerb.Eat) return string.Empty;
            if (verb == UseVerb.Drink && (aim.Context.Block.HasValue || aim.Context.Actor.HasValue))
                return UiText.Get("ui.aim.use", ("action", text), ("name", Item(aim.Context.Held.ItemId)));
            return text;
        }

        public static string Take(in InteractionAim aim) =>
            aim.Decision.Grip == TakeVerb.Mine && aim.Decision.Trigger == UseVerb.Strip
                ? UiText.Get("ui.aim.chop") : Grip(aim.Decision.Grip);

        public static bool Plain(in InteractionAim aim) =>
            aim.Decision.Trigger == UseVerb.Place && aim.Decision.Grip is TakeVerb.Mine or TakeVerb.Break &&
            aim.Decision.Hint == UseHint.None && !aim.Contact.HasValue && !NoDrop(aim);

        static bool NoDrop(in InteractionAim aim) =>
            aim.Harvest.Succeeded && aim.Harvest.Drops.Count == 0 &&
            BlockRegistry.Default.TryGet(aim.Harvest.BlockId, out var block) &&
            block.Category == BlockCategory.Resource && block.HarvestTierMin > 0;

        static string MiningRequirement(in InteractionAim aim)
        {
            if (aim.Context.Solid is { } id && BlockRegistry.Default.TryGet(id, out var block) &&
                block.HarvestTierMin > 0 && aim.Harvest.EffectiveTool == HarvestToolKind.Pickaxe)
                return Pickaxe(block.HarvestTierMin);
            return UiText.Get(aim.Harvest.Succeeded ? "ui.aim.no_yield" : "ui.aim.bad_target");
        }

        static string Pickaxe(int tier) => UiText.Get(tier switch
        {
            2 => "ui.aim.pick2",
            3 => "ui.aim.pick3",
            > 3 => "ui.aim.pick4",
            _ => "ui.aim.pick"
        });

        public static string Reason(in InteractionAim aim)
        {
            var hint = aim.Decision.Hint;
            if (hint == UseHint.PanelOpen) return UiText.Get("ui.aim.close");
            if (hint == UseHint.NoBenefit)
            {
                var id = aim.Context.Held.ItemId;
                return UiText.Get(id == ItemId.FieldBandage ? "ui.aim.wound" :
                    id == ItemId.CleanWaterFlask ? "ui.aim.water" : "ui.aim.not_hungry");
            }
            if (hint == UseHint.NeedsTool && aim.Context.Garden is { } view)
            {
                var plant = GardenCatalog.Get(view.Kind);
                return plant.Tool switch
                {
                    HarvestToolKind.Pickaxe => Pickaxe(plant.Tier),
                    HarvestToolKind.Spade => UiText.Get("ui.aim.spade"),
                    HarvestToolKind.Sickle => UiText.Get("ui.aim.sickle"),
                    _ => UiText.Get("ui.aim.mallet")
                };
            }
            if (hint == UseHint.Working && aim.Context.Actor is { Action: NpcAction.Work } worker)
                return worker.Kind switch
                {
                    NpcKind.Lamptender => UiText.Get("ui.hint.check_lamp"),
                    NpcKind.Mason => UiText.Get("ui.hint.cut_stone"),
                    NpcKind.Archivist => UiText.Get("ui.hint.draw_routes"),
                    NpcKind.Salvager => UiText.Get("ui.hint.sort_rubble"),
                    _ => Hint(hint)
                };
            if (hint != UseHint.None) return Hint(hint);
            if (aim.Context.CannotMine) return MiningRequirement(aim);
            return UiText.Get(aim.Context.Resting ? "ui.aim.stand" : "ui.aim.unknown");
        }
    }
}
