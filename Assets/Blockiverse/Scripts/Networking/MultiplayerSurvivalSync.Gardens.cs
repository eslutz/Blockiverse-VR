using System.Collections.Generic;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Collections;
using Unity.Netcode;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        const string GardensMessage = "Blockiverse.Gardens";
        const int GardenHeader = 13, PlotBytes = 11;
        readonly List<GardenView> localBeds = new(GardenCatalog.MaxVisible);
        readonly List<GardenView> bedScratch = new(GardenCatalog.MaxVisible);
        readonly HashSet<BlockPosition> bedKeys = new();
        public IReadOnlyList<GardenView> VisibleBeds => localBeds;
        public uint GardenRevision { get; private set; }
        long lastGardenTick = -1;

        void ResetGardens()
        {
            lastGardenTick = -1;
            localBeds.Clear();
            GardenRevision++;
        }

        void PublishBeds()
        {
            if (localBeds.Count == bedScratch.Count)
            {
                int i = 0;
                while (i < localBeds.Count && localBeds[i].Equals(bedScratch[i])) i++;
                if (i == localBeds.Count) return;
            }
            localBeds.Clear();
            localBeds.AddRange(bedScratch);
            GardenRevision++;
        }

        // At most 981 bytes, refreshed once per second on remote clients. No
        // player identifiers, relationship values, or conversational data.
        void SendGardens(ulong client, NpcPlayer player)
        {
            population.NearbyBeds(player.Feet, bedScratch);
            using var w = new FastBufferWriter(GardenHeader + PlotBytes * bedScratch.Count, Allocator.Temp);
            w.WriteValueSafe(populationWorld.Seed);
            w.WriteValueSafe(populationTick);
            w.WriteByteSafe((byte)bedScratch.Count);
            foreach (var v in bedScratch)
            {
                w.WriteValueSafe((short)v.Floor.X);
                w.WriteValueSafe((short)v.Floor.Y);
                w.WriteValueSafe((short)v.Floor.Z);
                w.WriteByteSafe((byte)v.Kind);
                w.WriteByteSafe(v.Stage);
                w.WriteByteSafe(v.Depth);
                w.WriteByteSafe(v.Destination);
                w.WriteByteSafe(v.Flags);
            }
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(GardensMessage, client, w, NetworkDelivery.Unreliable);
        }

        void ReceiveGardens(ulong sender, FastBufferReader r)
        {
            if (!IsMessageFromHost(sender) || !ReadyForNpcs || populationWorld != worldManager.World ||
                !r.TryBeginRead(GardenHeader)) return;
            r.ReadValueSafe(out int seed);
            r.ReadValueSafe(out long tick);
            r.ReadByteSafe(out byte count);
            if (seed != populationWorld.Seed || tick <= lastGardenTick || count > GardenCatalog.MaxVisible ||
                r.Length - r.Position != count * PlotBytes) return;
            bedScratch.Clear();
            bedKeys.Clear();
            for (int i = 0; i < count; i++)
            {
                r.ReadValueSafe(out short x);
                r.ReadValueSafe(out short y);
                r.ReadValueSafe(out short z);
                r.ReadByteSafe(out byte kind);
                r.ReadByteSafe(out byte stage);
                r.ReadByteSafe(out byte depth);
                r.ReadByteSafe(out byte destination);
                r.ReadByteSafe(out byte flags);
                var floor = new BlockPosition(x, y, z);
                if (!populationWorld.Bounds.Contains(floor) || !populationWorld.Bounds.Contains(GardenCatalog.Up(floor)) ||
                    !bedKeys.Add(floor) || !GardenCatalog.Known((GardenKind)kind) || stage > GardenCatalog.Mature ||
                    depth > GardenCatalog.MaxDepth || flags > 15 || destination > NpcCatalog.PeopleCount ||
                    destination > 0 && kind != (byte)GardenKind.RouteBoard) return;
                bedScratch.Add(new GardenView(floor, (GardenKind)kind, stage, depth, destination, flags));
            }
            lastGardenTick = tick;
            PublishBeds();
        }

        public bool TryGetBed(BlockPosition position, out GardenView view)
        {
            for (int i = 0; i < localBeds.Count; i++)
                if (localBeds[i].Floor == position) { view = localBeds[i]; return true; }
            view = default;
            return false;
        }

        // Empty hands still drink on open water. Target a known bed directly
        // below the hit surface, or use a sickle for precise underwater aiming.
        bool GardenTarget(VoxelWorld world, BlockPosition hit, ItemStack held, out BlockPosition target)
        {
            target = hit;
            if (world == null || !world.Bounds.Contains(hit)) return false;
            if (GardenCatalog.Special(held.ItemId)) return true;
            if (!held.IsEmpty && (!ItemRegistry.Default.TryGet(held.ItemId, out var tool) ||
                tool.ToolClass is not (HarvestToolKind.Sickle or HarvestToolKind.Spade or HarvestToolKind.Pickaxe or
                    HarvestToolKind.Mallet or HarvestToolKind.Knife))) return false;
            if (held.IsEmpty)
            {
                for (int n = 0; n < GardenCatalog.MaxDepth && FluidBlocks.IsFluid(GardenCatalog.At(world, target)); n++)
                    target = GardenCatalog.Up(target, -1);
            }
            return TryGetBed(target, out _);
        }

        SurvivalCommandResult HostGarden(ulong client, uint request, BlockPosition floor, int slot, bool sendResponse)
        {
            NpcResult action = NpcResult.No("Move closer to the planting bed.");
            if (population != null && populationWorld == ResolveWorld() && TryObserve(client, false, out var player) &&
                slot == player.EquippedSlot) action = population.Tend(player, floor);
            if (client == ResolveLocalClientId())
            {
                NpcFeedback?.Invoke(action);
                if (action.Accepted)
                {
                    population.NearbyBeds(floor, bedScratch);
                    PublishBeds();
                }
            }
            if (!action.Accepted)
            {
                var failure = SurvivalCommandResult.Reject(SurvivalCommandKind.PlantSeed,
                    SurvivalCommandFailureReason.NotPlantable, request);
                SendCommandFailure(client, failure, sendResponse);
                return failure;
            }
            if (action.InventoryChanged) SendInventorySnapshot(client);
            AcceptedPlantCount++;
            var accepted = SurvivalCommandResult.Accept(SurvivalCommandKind.PlantSeed, request);
            SendCommandResult(client, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }
    }
}
