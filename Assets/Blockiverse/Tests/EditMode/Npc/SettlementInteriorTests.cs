using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;
using B = Blockiverse.Voxel.BlockRegistry;
using S = Blockiverse.WorldGen.SettlementFurnishings;

namespace Blockiverse.Tests.EditMode
{
    public sealed class SettlementInteriorTests : INpcEnvironment
    {
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void SeatExitUsesApproachOrDeterministicClearSide(int side)
        {
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 6401);
            var seat = new BlockPosition(3, 2, 3);
            var approach = RestPlace.At(seat, side);
            var fallback = RestPlace.At(seat, side % 4 + 1);
            foreach (var block in new[] { B.Bench, B.Stool })
            {
                world.SetBlock(seat, block);
                world.SetBlock(Offset(approach, 0, -1, 0), B.Graystone);
                world.SetBlock(Offset(fallback, 0, -1, 0), B.Graystone);
                world.SetBlock(approach, B.Air);
                world.SetBlock(Offset(approach, 0, 2, 0), B.Graystone);
                Assert.That(RestPlace.TryStand(world, B.Default, seat, approach, 2, null, out var feet), Is.True);
                Assert.That(feet, Is.EqualTo(approach));
                Assert.That(RestPlace.TryStand(world, B.Default, seat, approach, 3, null, out feet), Is.True);
                Assert.That(feet, Is.EqualTo(fallback), "A tall player must not stand through the ceiling.");
                Assert.That(RestPlace.TryStand(world, B.Default, seat, approach, 3, p => p == fallback, out _), Is.False);
                foreach (var obstacle in new[] { B.Bench, B.Stool, B.Table, B.Campfire, B.Fireplace, B.Graystone })
                {
                    world.SetBlock(approach, obstacle);
                    Assert.That(RestPlace.TryStand(world, B.Default, seat, approach, 2, p => p == fallback, out _),
                        Is.False, $"Cannot dismount onto {obstacle} or another player's cell.");
                }
            }
            Assert.That(RestPlace.StandClear(world, B.Default, new BlockPosition(-1, 2, 3), 2, null), Is.False);
            world.SetBlock(seat, B.Air);
            world.SetBlock(Offset(seat, 0, -1, 0), B.Graystone);
            Assert.That(RestPlace.TryStand(world, B.Default, seat, approach, 2, p => p == fallback, out var recovery), Is.True);
            Assert.That(recovery, Is.EqualTo(seat), "The former seat cell is safe only after removal.");
        }

        [TestCase(1, 0)]
        [TestCase(-1, 0)]
        [TestCase(0, 1)]
        [TestCase(0, -1)]
        public void BenchBackStaysOppositeTheTable(int x, int z)
        {
            var room = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 6401);
            room.SetBlock(new BlockPosition(3, 1, 3), B.Bench);
            room.SetBlock(new BlockPosition(3 + x, 1, 3 + z), B.Table);
            var mesh = Blockiverse.Gameplay.ChunkMeshBuilder.Build(room, B.Default, default);
            var back = mesh.Vertices.Where(v => v.y > 1.8f).ToArray();
            Assert.That(back, Is.Not.Empty);
            Assert.That(back.All(v => (v.x - 3.5f) * x + (v.z - 3.5f) * z < 0), Is.True);
        }

        public int LightAt(BlockPosition p) => 15;

        [TestCase(128, 123)]
        [TestCase(128, 42)]
        [TestCase(128, 2718)]
        [TestCase(128, 6401)]
        [TestCase(192, 6401)]
        [TestCase(256, 6401)]
        [TestCase(128, 8675309)]
        [TestCase(128, -1140249302)]
        [TestCase(128, int.MinValue)]
        [TestCase(256, int.MaxValue)]
        [TestCaseSource(nameof(RandomLots))]
        public void EveryHomeHasAnEntranceAndReachableIndoorFurniture(int size, int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(size, 128, size, 16, seed);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            var nav = new NpcNavigation(world, B.Default);
            Assert.That(sites.TryFind(WorldSites.Village, out var village));
            Assert.That(sites.TryFind(WorldSites.Market, out var market));
            Assert.That(sites.TryFind(WorldSites.Shelter, out var camp));
            // The lamp and its supporting wall must occupy separate cells.
            void WallLamp(BlockPosition site, int x, int y, int wallZ, int lampZ)
            {
                var wall = world.GetBlock(Offset(site, x, y, wallZ));
                Assert.That(wall, Is.Not.EqualTo(B.LumenLamp));
                Assert.That(B.Default.Get(wall).IsSolid, Is.True);
                Assert.That(world.GetBlock(Offset(site, x, y, lampZ)), Is.EqualTo(site == camp ? B.LumenLamp : B.Lantern));
            }
            WallLamp(camp, 2, 2, -2, -3);
            Assert.That(B.Default.Get(world.GetBlock(Offset(camp, 3, 2, -2))).IsSolid);
            Assert.That(world.GetBlock(Offset(camp, 3, 2, -2)), Is.Not.EqualTo(B.LumenLamp));
            WallLamp(market, 0, 2, 14, 13);
            WallLamp(market, 0, -2, 8, 9);
            WallLamp(market, 0, -2, 14, 13);
            Assert.That(world.GetBlock(Offset(market, 0, 6, 10)), Is.EqualTo(B.WorkPlank));
            Assert.That(world.GetBlock(Offset(market, -1, 6, 10)), Is.EqualTo(B.Lantern));
            foreach (var post in new[] {
                S.LodgeFire, S.WickTable, S.WickRack, S.CampLamp, S.Gardens, S.Nursery, S.Mill, S.Oven,
                S.Landing, S.Fishery, S.Workshop, S.Repairs, S.Joinery, S.Furnace, S.CoolingShelf,
                S.Kitchen, S.Pantry, S.Hearth, S.Checkpoint, S.Freight, S.LoadingTable, S.DockTable, S.Nets
            })
            {
                Assert.That(post.Locate(sites, out var at));
                Assert.That(world.GetBlock(at), Is.EqualTo(post.Block), $"Missing {post.Site} fixture at {at}");
            }
            House(village, -6, -6);
            House(village, 6, -6);
            House(village, -6, 6);
            House(market, -10, 10);
            House(market, 10, 10);
            House(market, -10, -10);
            House(market, 0, -10);
            House(market, 10, -10);
            Room(market, -4, 4, 9, 13, 8);
            Room(camp, -3, 3, -1, 3, -2);
            Assert.That(sites.TryFind(WorldSites.Kiln, out var kiln));
            var surveyBase = Offset(kiln, 4, -8, -2);
            Assert.That(nav.Step(surveyBase, -1, 0, out var turn) && turn == Offset(surveyBase, -1, 0, 0));
            Assert.That(nav.Step(turn, 0, 1, out var room) && room == Offset(turn, 0, 0, 1));
            for (int step = 1; step <= 8; step++)
            {
                var next = Offset(surveyBase, 0, step, step);
                var last = Offset(next, 0, -1, -1);
                Assert.That(world.GetBlock(Offset(next, 0, -1, 0)), Is.EqualTo(B.CutstoneStairs));
                Assert.That(nav.Step(last, 0, 1, out var up) && up == next, $"Survey ascent {next}");
                Assert.That(nav.Step(next, 0, -1, out var down) && down == last, $"Survey descent {last}");
            }
            foreach (int face in new[] { -2, 4 })
            for (int x = -1; x <= 0; x++)
            {
                var threshold = Offset(camp, x, 0, face);
                int dz = face < 0 ? -1 : 1;
                var landing = Offset(threshold, 0, 0, dz);
                Assert.That(B.Default.Get(world.GetBlock(Offset(threshold, 0, 2, 0))).HasGroundCollider);
                Assert.That(nav.Step(threshold, 0, dz, out var exit) && exit == landing, $"Flat exit at {threshold}");
                Assert.That(nav.Step(landing, 0, -dz, out var entry) && entry == threshold);
                Assert.That(world.GetBlock(Offset(landing, 0, 2, 0)), Is.EqualTo(B.Air), "Rise outside the landing");
            }
            foreach (int side in new[] { -4, 4 })
            {
                var wall = Offset(camp, side, 0, 0);
                Assert.That(sites.IsPublicEntrance(wall) || nav.Walkable(wall), Is.False);
            }
            Assert.That(sites.TryInnBed(out var guest) && WorldSites.UsableBed(world, guest));
            Assert.That(world.GetBlock(Offset(guest, 0, 0, -1)), Is.EqualTo(B.Air), "Bedroll foot clearance");
            Assert.That(world.GetBlock(Offset(guest, 0, 1, -1)), Is.EqualTo(B.Air), "Bedroll foot headroom");
            Assert.That(sites.TryFind(WorldSites.Inn, out var inn));
            for (int i = 0; i < NpcSimulation.LightPathCount; i++)
            {
                Assert.That(NpcQuestMarkers.MarkerLit(world, NpcQuestMarkers.Marker(village, NpcQuest.Lanterns, i)),
                    Is.False, $"House lighting counted for garden lantern {i}");
                Assert.That(NpcQuestMarkers.MarkerLit(world, NpcQuestMarkers.Marker(camp, NpcQuest.Sundown, i)),
                    Is.False, $"Lodge lighting counted for camp marker {i}");
                var sill = NpcQuestMarkers.Marker(inn, NpcQuest.Windows, i);
                Assert.That(nav.Walkable(sill), Is.True, $"Lantern position at {sill}");
                Assert.That(world.GetBlock(Offset(sill, 0, 1, i == 2 ? -1 : 1)), Is.EqualTo(B.ClearpaneGlass));
            }

            // Compare the dining position relative to the street, ignoring
            // materials and whether the entrance faces north or south.
            int Dining(BlockPosition site, int x, int z)
            {
                var center = Offset(site, x, 0, z);
                var table = WorkshopFixture(world, center, id => id == B.Table);
                int distance = (table.Z - center.Z) * System.Math.Sign(z);
                if (site == market && z < 0 && x <= 0)
                    return table.X == center.X + 1 ? 0 : distance > 0 ? 1 : 2;
                var seat = WorkshopFixture(world, center, Furniture.IsSeat);
                return seat.X == table.X ? 2 : table.X < center.X ? 0 : 1;
            }
            Assert.That(new[] { Dining(village, -6, -6), Dining(village, 6, -6), Dining(village, -6, 6) },
                Is.Unique, "Mossroot homes should have three different dining layouts.");
            Assert.That(new[] { Dining(market, -10, -10), Dining(market, 0, -10), Dining(market, 10, -10) },
                Is.Unique, "The row facing the inn should have three different dining layouts.");
            Assert.That(Dining(market, -10, 10), Is.Not.EqualTo(Dining(market, 10, 10)));
            foreach (int side in new[] { -10, 10 })
                Assert.That(Dining(market, side, 10), Is.Not.EqualTo(Dining(market, side, -10)));

            void House(BlockPosition site, int x, int z)
            {
                var center = Offset(site, x, 0, z);
                if (site != market || z > 0 || x > 0)
                {
                    Room(center, -2, 2, z < 0 ? -3 : -1, z < 0 ? 1 : 3, z < 0 ? 2 : -2);
                    return;
                }
                bool extended = world.GetBlock(Offset(center, 3, -1, 0)) == B.WorkPlank;
                Room(center, -1, extended ? 2 : 1, -1, 1, z < 0 ? 2 : -2);
            }

            void Room(BlockPosition center, int left, int right, int back, int front, int doorZ)
            {
                var door = Offset(center, 0, 0, doorZ);
                bool upstairs = center == market || center == Offset(village, -6, 0, 6) ||
                    center == Offset(market, 10, 0, 10);
                Assert.That(sites.IsPublicEntrance(door));
                // Generated doors start closed. Check both panels and the exterior
                // mount before opening them for the existing aisle and stair checks.
                for (int x = left; x <= right; x++)
                foreach (int z in new[] { back - 1, front + 1 })
                {
                    var p = Offset(center, x, 0, z);
                    if (!sites.IsPublicEntrance(p)) continue;
                    var upper = Offset(p, 0, 1, 0);
                    Assert.That(world.GetBlock(p), Is.EqualTo(B.Doorleaf));
                    Assert.That(world.GetBlock(upper), Is.EqualTo(B.DoorleafUpper));
                    Assert.That(world.DoorFrame(p).Y, Is.EqualTo(z < back ? 0 : 1));
                    Assert.That(nav.Walkable(p), Is.False);
                    world.SetBlock(p, B.DoorleafOpen);
                    world.SetBlock(upper, B.DoorleafUpperOpen);
                }
                Assert.That(world.GetBlock(door), Is.EqualTo(B.DoorleafOpen), door.ToString());
                Assert.That(world.GetBlock(Offset(door, 0, 1, 0)), Is.EqualTo(B.DoorleafUpperOpen));
                Assert.That(nav.Walkable(door));
                HashSet<BlockPosition> Walk(BlockPosition? blocked)
                {
                    var reached = new HashSet<BlockPosition> { door };
                    var wave = new Queue<BlockPosition>();
                    wave.Enqueue(door);
                    while (wave.Count > 0)
                    {
                        var p = wave.Dequeue();
                        for (int i = 1; i <= 4; i++)
                        {
                            var q = RestPlace.At(p, i);
                            int x = q.X - center.X, z = q.Z - center.Z;
                            if (x < left || x > right || z < back || z > front || q == blocked) continue;
                            if (!nav.Walkable(q))
                            {
                                if (!upstairs || !nav.Step(p, q.X - p.X, q.Z - p.Z, out q) ||
                                    !nav.Step(q, p.X - q.X, p.Z - q.Z, out var reverse) || reverse != p) continue;
                            }
                            if (q == blocked) continue;
                            if (reached.Add(q)) wave.Enqueue(q);
                        }
                    }
                    return reached;
                }
                var reached = Walk(null);
                bool shared = right - left >= 4;
                if (shared)
                {
                    var worker = center == market ? Offset(center, -1, 0, 12) : center;
                    Assert.That(reached.Contains(worker), Is.True, $"Worker at {worker}");
                    var passing = Walk(worker);
                    Assert.That(passing.Any(p => p.Z - center.Z == (doorZ < back ? front : back)), Is.True,
                        $"No route past worker at {worker}");
                    Assert.That(passing.Count(p => p.Y == center.Y), Is.GreaterThanOrEqualTo(17), $"Shared floor near {door}");
                    for (int i = 1; i <= 3; i++)
                    for (int x = 0; x < 2; x++)
                    {
                        int lane = center == camp ? x - 1 : x;
                        var p = Offset(door, lane, 0, doorZ < back ? i : -i);
                        Assert.That(reached.Contains(p), Is.True, $"Two-person aisle at {p}");
                    }
                }
                int doors = 0, hearths = 0, lamps = 0;
                // Inspect the actual structure independently of the plan's symbol checks.
                for (int x = left - 1; x <= right + 1; x++)
                for (int z = back - 1; z <= front + 1; z++)
                {
                    var p = Offset(center, x, 0, z);
                    if (center != market || x != 3 || z < back || z > front)
                        Assert.That(world.GetBlock(Offset(p, 0, -1, 0)), Is.EqualTo(B.WorkPlank), $"Floor at {p}");
                    int roof = upstairs ? 7 : 3;
                    for (int h = center == market ? -4 : 0; h < roof; h++)
                    {
                        var block = world.GetBlock(Offset(p, 0, h, 0));
                        if (block == B.Campfire) Assert.Fail($"Open fire in building at {p}");
                        if (block == B.Lantern && h == 2) lamps++;
                    }
                    if (world.GetBlock(p) == B.Fireplace)
                    {
                        hearths++;
                        Assert.That(world.GetBlockState(p), Is.EqualTo(FireplaceFuel.FullState));
                        Assert.That(StationProximity.TryGetActiveStation(world, p, out var cooking), Is.True);
                        Assert.That(cooking, Is.EqualTo(CraftingStation.Campfire));
                        Assert.That(reached.Any(q => Distance2(q, p) == 1), Is.True, $"Access to fireplace at {p}");
                        int cap = StructureService.FindSurfaceY(world, p.X, p.Z);
                        Assert.That(cap - p.Y, Is.InRange(roof + 1, roof + 3), $"Chimney outlet at {p}");
                        for (int y = p.Y + 1; y <= cap; y++)
                            Assert.That(world.GetBlock(new BlockPosition(p.X, y, p.Z)), Is.EqualTo(B.Chimney));
                        Assert.That(world.GetBlock(new BlockPosition(p.X, cap + 1, p.Z)), Is.EqualTo(B.Air));
                        Assert.That(Blockiverse.Gameplay.WeatherExposure.Sample(world, p).IsOpen, Is.False);
                    }
                    else
                        Assert.That(Enumerable.Range(roof, 3).Any(y => world.Bounds.Contains(Offset(p, 0, y, 0)) &&
                            (world.GetBlock(Offset(p, 0, y, 0)) == B.DarkSlate ||
                            world.GetBlock(Offset(p, 0, y, 0)) == B.WorkPlank)), Is.True, $"Roof at {p}");
                    if (x >= left && x <= right && z >= back && z <= front) continue;
                    if (sites.IsPublicEntrance(p))
                    {
                        doors++;
                        Assert.That(world.GetBlock(p), Is.EqualTo(B.DoorleafOpen));
                        Assert.That(world.GetBlock(Offset(p, 0, 1, 0)), Is.EqualTo(B.DoorleafUpperOpen));
                        int dx = x < left ? -1 : x > right ? 1 : 0;
                        int dz = z < back ? -1 : z > front ? 1 : 0;
                        Assert.That(reached.Contains(Offset(p, -dx, 0, -dz)), Is.True, $"Inside {p}");
                        Assert.That(nav.Step(p, dx, dz, out var step) &&
                            nav.Step(step, -dx, -dz, out var backStep) && backStep == p, Is.True, $"Outside {p}");
                        continue;
                    }
                    for (int h = 0; h < 2; h++)
                        Assert.That(B.Default.Get(world.GetBlock(Offset(p, 0, h, 0))).HasGroundCollider, Is.True, $"Wall at {p}");
                }
                Assert.That(doors, Is.EqualTo(center == market ? 6 : center == camp ? 4 : shared ? 2 : 1));
                bool kitchen = center == market || center == camp || center == Offset(village, -6, 0, -6);
                Assert.That(hearths, Is.EqualTo(kitchen ? 1 : 0), $"Kitchen at {center}");
                Assert.That(lamps, Is.Positive, $"Indoor lighting at {center}");
                if (upstairs)
                {
                    int stair = center == market ? 3 : 2;
                    for (int flight = center == market ? -4 : 0; flight <= 0; flight += 4)
                    for (int step = 0; step <= 4; step++)
                    {
                        var feet = Offset(center, stair, flight + step, back + step);
                        Assert.That(reached.Contains(feet), Is.True, $"Stair landing {feet}");
                        if (step > 0)
                        {
                            var support = Offset(feet, 0, -1, 0);
                            Assert.That(B.Default.Get(world.GetBlock(support)).CanonicalId,
                                Is.EqualTo(flight == 0 ? "wooden_stairs" : "cutstone_stairs"), $"Flight at {feet}");
                            Assert.That(nav.Step(feet, 0, -1, out var below) && below == Offset(feet, 0, -1, -1),
                                Is.True, $"Descent at {feet}");
                        }
                        Assert.That(world.GetBlock(Offset(feet, 0, 2, 0)), Is.EqualTo(B.Air), $"Headroom {feet}");
                    }
                    if (center == market)
                        Assert.That(reached.Contains(Offset(center, -3, -4, 9)), Is.True, "Cellar storage");
                }
                int beds = 0, seats = 0;
                for (int level = 0; level <= (upstairs ? 4 : 0); level += 4)
                for (int x = left; x <= right; x++)
                for (int z = back; z <= front; z++)
                {
                    var p = Offset(center, x, level, z);
                    var id = world.GetBlock(p);
                    bool bed = id == B.WoodenBed;
                    if (!bed && !Furniture.IsSeat(id)) continue;
                    Assert.That(RestPlace.Usable(world, p, bed), Is.True, $"Clearance at {p}");
                    Assert.That(reached.Any(q => q != door && Distance2(q, p) == 1), Is.True, $"Approach to {p}");
                    if (bed) beds++;
                    else
                    {
                        Assert.That(Enumerable.Range(1, 4).Any(i => world.GetBlock(RestPlace.At(p, i)) == B.Table),
                            Is.True, $"Table at {p}");
                        seats++;
                    }
                }
                Assert.That(beds, Is.EqualTo(center == camp || center == market ? 2 : 1), door.ToString());
                Assert.That(seats, Is.EqualTo(center == market ? 4 : center == camp || upstairs ? 2 : 1), door.ToString());
            }
        }

        // Keep failures reproducible and show the exact seed in the test runner.
        static IEnumerable<TestCaseData> RandomLots()
        {
            var random = new System.Random(6401);
            foreach (int size in new[] { 128, 192, 256 })
            {
                yield return new TestCaseData(size, random.Next());
                yield return new TestCaseData(size, -random.Next());
            }
        }

        static BlockPosition WorkshopFixture(VoxelWorld world, BlockPosition center, System.Func<BlockId, bool> match) =>
            (from x in Enumerable.Range(-2, 5)
             from z in Enumerable.Range(Furniture.IsDoor(world.GetBlock(Offset(center, 0, 0, 2))) ? -3 : -1, 5)
             let p = Offset(center, x, 0, z)
             where match(world.GetBlock(p))
             select p).Single();

        [Test]
        public void SeedChangesInteriorAndRoofButRepeatsAfterOtherWorlds()
        {
            var rooms = new HashSet<string>[] { new(), new(), new() };
            var roofs = new HashSet<string>[] { new(), new(), new() };
            BlockId[] first = null;
            foreach (var seed in new[] { 6401, 2, 4, 6401 })
            {
                var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, seed);
                var preset = new SurvivalTerrainPreset(B.Default, settings);
                var world = preset.GenerateNewWorld();
                Assert.That(preset.Sites.TryFind(WorldSites.Shelter, out var camp));
                Assert.That(preset.Sites.TryFind(WorldSites.Market, out var market));
                var snapshot = new List<BlockId>();
                Inspect(0, Offset(camp, -4, 0, -2), 9, 7);
                Inspect(1, Offset(market, -5, 0, 8), 11, 7);
                Inspect(2, Offset(market, -13, 0, 8), 7, 7);
                if (first == null) first = snapshot.ToArray();
                else if (seed == 6401) Assert.That(snapshot, Is.EqualTo(first));

                void Inspect(int index, BlockPosition corner, int width, int depth)
                {
                    var interior = new List<(int x, int z, int id)>();
                    var roof = new List<int>();
                    for (int x = 0; x < width; x++)
                    for (int z = 0; z < depth; z++)
                    {
                        var p = Offset(corner, x, 0, z);
                        var block = world.GetBlock(p);
                        if (Furniture.IsSeat(block) || block == B.Table || block == B.WoodenBed)
                            interior.Add((x, z, block.Value));
                        roof.Add(Enumerable.Range(3, 7).Last(y => world.Bounds.Contains(Offset(p, 0, y, 0)) &&
                            world.GetBlock(Offset(p, 0, y, 0)) != B.Air));
                        for (int y = -5; y <= 9 && world.Bounds.Contains(Offset(p, 0, y, 0)); y++)
                            snapshot.Add(world.GetBlock(Offset(p, 0, y, 0)));
                    }
                    rooms[index].Add(string.Join(",", interior));
                    roofs[index].Add(string.Join(",", roof));
                }
            }
            for (int i = 0; i < rooms.Length; i++)
            {
                Assert.That(rooms[i].Count, Is.EqualTo(3), $"Furniture layout {i}");
                Assert.That(roofs[i].Count, Is.EqualTo(3), $"Roof shape {i}");
            }
        }

        // Both meal windows from the ruleset: 0.35-0.39 and 0.414-0.44.
        [TestCase(6401, .36f)]
        [TestCase(2, .36f)]
        [TestCase(4, .36f)]
        [TestCase(6401, .414f)]
        [TestCase(6401, .43f)]
        public void ResidentSitsAndSleepsInTheGeneratedWorkshop(int seed, float meal)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, seed);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            Assert.That(preset.Sites.TryFind(WorldSites.Market, out var market));
            var center = Offset(market, -10, 0, 10);
            var bram = new NpcActor { id = 1, kind = NpcKind.Bram, Home = center,
                Feet = Offset(center, 0, 0, -3), hp = NpcCatalog.Get(NpcKind.Bram).Health };
            var sim = new NpcSimulation(world, B.Default, preset.Sites, settings.SpawnPosition, this,
                new NpcSave { actors = new[] { bram }, nextId = 2, populated = true, nextSpawn = 90000 });
            var host = BlockMutationAuthority.CreateHost(world, B.Default);
            sim.OpenEntrance = p => host.TryCommit(new BlockMutationRequest(0, p, B.DoorleafOpen, B.Doorleaf)).Accepted;
            sim.CloseEntrance = p => host.TryCommit(new BlockMutationRequest(0, p, B.Doorleaf, B.DoorleafOpen)).Accepted;
            var visitor = new[] { new NpcPlayer("observer", Offset(center, 1, 0, -3), new Inventory()) };
            for (int t = 0; t < 160; t += NpcSimulation.Period) sim.Advance(t, meal, visitor);
            Assert.That(sim.Actors[0].action, Is.EqualTo(NpcAction.Sit));
            var seat = WorkshopFixture(world, center, Furniture.IsSeat);
            Assert.That(sim.ResidentUsing(seat));
            Assert.That(sim.ResidentUsing(WorkshopFixture(world, center, id => id == B.Table)));
            for (int t = 160; t < 320; t += NpcSimulation.Period) sim.Advance(t, .8f, visitor);
            Assert.That(sim.Actors[0].action, Is.EqualTo(NpcAction.Sleep));
            Assert.That(sim.ResidentUsing(WorkshopFixture(world, center, id => id == B.WoodenBed)));
            Assert.That(sim.ResidentUsing(seat), Is.False);
        }

        [TestCase(6401)]
        [TestCase(2)]
        [TestCase(4)]
        public void InnLateShiftUsesBothCellsAt1257DuringABlizzardAndWakesOnSchedule(int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, seed);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            Assert.That(preset.Sites.TryFind(WorldSites.Market, out var market));
            Assert.That(preset.Sites.TryInnBed(out var roll));
            Assert.That(roll, Is.EqualTo(Offset(market, 2, 0, 13)));
            Assert.That(world.GetBlock(roll), Is.EqualTo(B.Bedroll));
            var foot = Offset(roll, 0, 0, -1);
            var start = Offset(roll, -1, 0, 0);
            var mara = new NpcActor { id = 1, kind = NpcKind.Mara, Home = start, Feet = start,
                hp = NpcCatalog.Get(NpcKind.Mara).Health };
            var sim = new NpcSimulation(world, B.Default, preset.Sites, settings.SpawnPosition, this,
                new NpcSave { actors = new[] { mara }, nextId = 2, populated = true, nextSpawn = 90000 });
            // The production adapter maps a blizzard to the Storm input.
            sim.Storm = true;
            sim.PlayerUsing = p => p != roll;
            var visitor = new[] { new NpcPlayer("observer", Offset(market, 0, 0, 8), new Inventory()) };
            const float time = (6 * 60 + 57.5f) / 1440;
            for (int tick = 0; tick < 120; tick += NpcSimulation.Period) sim.Advance(tick, time, visitor);
            var resident = sim.Actors[0];
            TestContext.WriteLine($"seed={seed} clock=12:57 weather=Blizzard lateShift={NpcWhereabouts.SleepHours(resident.kind, time)} " +
                $"action={resident.action} bed={resident.InteractionCell} type={world.GetBlock(roll)} reserved={sim.ResidentUsing(roll)}");
            Assert.That(resident.action, Is.EqualTo(NpcAction.Sleep));
            Assert.That(sim.ResidentUsing(roll), Is.True);
            Assert.That(sim.ActorOccupies(foot), Is.True);
            Assert.That(world.GetBlock(foot), Is.EqualTo(B.Air));
            Assert.That(world.GetBlock(Offset(foot, 0, 1, 0)), Is.EqualTo(B.Air));
            // The storm continues after the end of the shift's sleep window.
            for (int tick = 120; tick < 160; tick += NpcSimulation.Period) sim.Advance(tick, .32f, visitor);
            Assert.That(resident.action, Is.Not.EqualTo(NpcAction.Sleep));
            Assert.That(sim.ResidentUsing(roll), Is.False);
        }

        [TestCase(6401)]
        [TestCase(2)]
        [TestCase(4)]
        public void DellaClimbsToTheOnlyAvailablePillowAndReturnsToWork(int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, seed);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            Assert.That(preset.Sites.TryFind(WorldSites.Village, out var village));
            var home = Offset(village, -6, 0, 6);
            var della = new NpcActor { id = 1, kind = NpcKind.Della, Home = home, Feet = home,
                hp = NpcCatalog.Get(NpcKind.Della).Health };
            var sim = new NpcSimulation(world, B.Default, preset.Sites, settings.SpawnPosition, this,
                new NpcSave { actors = new[] { della }, nextId = 2, populated = true, nextSpawn = 90000 });
            var visitor = new[] { new NpcPlayer("observer", Offset(home, -3, 0, -4), new Inventory()) };
            var pillow = Offset(home, -2, 4, -1);
            sim.PlayerUsing = p => p != pillow;
            var heights = new HashSet<int>();
            for (int tick = 0; tick < 400; tick += NpcSimulation.Period)
            {
                sim.Advance(tick, .8f, visitor);
                heights.Add(sim.Actors[0].Feet.Y - home.Y);
            }
            Assert.That(heights, Is.SupersetOf(new[] { 1, 2, 3, 4 }));
            Assert.That(sim.ResidentUsing(pillow));
            Assert.That(sim.Actors[0].action, Is.EqualTo(NpcAction.Sleep));
            sim.PlayerUsing = null;
            for (int tick = 400; tick < 800; tick += NpcSimulation.Period)
                sim.Advance(tick, .15f, visitor);
            Assert.That(sim.Actors[0].Feet.Y, Is.EqualTo(home.Y));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReloadPreservesOnlyResidentDoorClosuresAcrossBlockedExits(bool playerOpened)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            Assert.That(preset.Sites.TryFind(WorldSites.Market, out var market));
            var center = Offset(market, -10, 0, 10);
            var door = Offset(center, 0, 0, -2);
            var upper = Offset(door, 0, 1, 0);
            var outside = Offset(door, 0, 0, -1);
            var host = BlockMutationAuthority.CreateHost(world, B.Default);
            bool Edit(BlockPosition p, BlockId from, BlockId to) =>
                host.TryCommit(new BlockMutationRequest(0, p, to, from)).Accepted;
            if (playerOpened) Assert.That(Edit(door, B.Doorleaf, B.DoorleafOpen));
            bool blocked = false;
            int attempts = 0;
            NpcSimulation Restore(NpcSave snapshot)
            {
                var restored = new NpcSimulation(world, B.Default, preset.Sites, settings.SpawnPosition, this, snapshot);
                restored.OpenEntrance = p => Edit(p, B.Doorleaf, B.DoorleafOpen);
                restored.CloseEntrance = p =>
                {
                    attempts++;
                    return !blocked && Edit(p, B.DoorleafOpen, B.Doorleaf);
                };
                return restored;
            }
            var bram = new NpcActor { id = 1, kind = NpcKind.Bram, Home = center, Feet = outside,
                hp = NpcCatalog.Get(NpcKind.Bram).Health };
            var sim = Restore(new NpcSave { actors = new[] { bram }, nextId = 2, populated = true, nextSpawn = 90000 });
            var visitor = new[] { new NpcPlayer("observer", Offset(outside, 1, 0, 0), new Inventory()) };
            int tick = 0;
            void Advance()
            {
                sim.Advance(tick, .12f, visitor);
                tick += NpcSimulation.Period;
            }
            while (tick < 160 && sim.Actors[0].Feet.Z <= door.Z) Advance();
            Assert.That(sim.Actors[0].Feet.Z, Is.GreaterThan(door.Z));
            Assert.That(world.GetBlock(door), Is.EqualTo(B.DoorleafOpen));
            var saved = sim.Save();
            sim = Restore(saved.Copy());
            if (playerOpened)
            {
                Assert.That(saved.pendingDoors, Is.Empty);
                while (tick < 240) Advance();
                Assert.That(attempts, Is.Zero);
                Assert.That(world.GetBlock(upper), Is.EqualTo(B.DoorleafUpperOpen));
                return;
            }

            var entry = saved.pendingDoors.Single();
            Assert.That(entry.Position, Is.EqualTo(door));
            Assert.That(entry.due, Is.GreaterThan(tick));
            while (tick < entry.due) Advance();
            Assert.That(attempts, Is.Zero);
            blocked = true;
            Advance();
            Assert.That(attempts, Is.EqualTo(1));
            sim = Restore(sim.Save().Copy());
            Advance();
            Assert.That(attempts, Is.EqualTo(2));
            Assert.That(world.GetBlock(upper), Is.EqualTo(B.DoorleafUpperOpen));
            blocked = false;
            Advance();
            Assert.That(world.GetBlock(door), Is.EqualTo(B.Doorleaf));
            Assert.That(world.GetBlock(upper), Is.EqualTo(B.DoorleafUpper));
            Assert.That(sim.Save().pendingDoors, Is.Empty);

            // A stale obligation cannot claim a replacement or a manual reopening.
            sim = Restore(saved);
            Assert.That(sim.Save().pendingDoors, Is.Empty);
            Assert.That(Edit(door, B.Doorleaf, B.DoorleafOpen));
            sim = Restore(saved);
            Assert.That(Edit(upper, B.DoorleafUpperOpen, B.DoorleafUpper));
            sim.PlayerToggledDoor(Furniture.Anchor(upper, B.DoorleafUpperOpen));
            Assert.That(Edit(door, B.Doorleaf, B.DoorleafOpen));
            Assert.That(sim.Save().pendingDoors, Is.Empty);
        }

        [Test]
        public void ClosedWorkshopReopensForBramThroughAuthorityAndReplaysChanges()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            Assert.That(preset.Sites.TryFind(WorldSites.Market, out var market));
            var center = Offset(market, -10, 0, 10);
            var door = Offset(center, 0, 0, -2);
            var outside = Offset(door, 0, 0, -1);
            var seat = WorkshopFixture(world, center, Furniture.IsSeat);
            var host = BlockMutationAuthority.CreateHost(world, B.Default);
            bool Edit(BlockPosition p, BlockId from, BlockId to) =>
                host.TryCommit(new BlockMutationRequest(0, p, to, from)).Accepted;
            Assert.That(world.GetBlock(door), Is.EqualTo(B.Doorleaf));
            Assert.That(Edit(seat, world.GetBlock(seat), B.Air));
            Assert.That(new NpcNavigation(world, B.Default).Walkable(door), Is.False);
            var edits = world.GetChangedBlocks().ToArray();
            world = preset.Generate(world.TerrainRevision);
            foreach (var edit in edits) world.SetBlock(edit.Position, edit.NewBlock);
            Assert.That(world.GetBlock(seat), Is.EqualTo(B.Air));
            Assert.That(world.GetBlock(Offset(door, 0, 1, 0)), Is.EqualTo(B.DoorleafUpper));
            host = BlockMutationAuthority.CreateHost(world, B.Default);
            var bram = new NpcActor { id = 1, kind = NpcKind.Bram, Home = center, Feet = outside,
                hp = NpcCatalog.Get(NpcKind.Bram).Health };
            var sim = new NpcSimulation(world, B.Default, preset.Sites, settings.SpawnPosition, this,
                new NpcSave { actors = new[] { bram }, nextId = 2, populated = true, nextSpawn = 90000 });
            int calls = 0;
            sim.OpenEntrance = p =>
            {
                Assert.That(p, Is.EqualTo(door));
                Assert.That(sim.Actors[0].Feet, Is.EqualTo(outside));
                calls++;
                return Edit(p, B.Doorleaf, B.DoorleafOpen);
            };
            bool blocked = true;
            sim.CloseEntrance = p => !blocked && Edit(p, B.DoorleafOpen, B.Doorleaf);
            var visitor = new[] { new NpcPlayer("observer", Offset(outside, 1, 0, 0), new Inventory()) };
            for (int t = 0; t < 160 && sim.Actors[0].Feet != center; t += NpcSimulation.Period)
                sim.Advance(t, .12f, visitor);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(sim.Actors[0].Feet, Is.EqualTo(center));
            for (int t = 160; t < 240; t += NpcSimulation.Period) sim.Advance(t, .12f, visitor);
            Assert.That(world.GetBlock(Offset(door, 0, 1, 0)), Is.EqualTo(B.DoorleafUpperOpen));
            blocked = false;
            for (int t = 240; t < 280; t += NpcSimulation.Period) sim.Advance(t, .12f, visitor);
            Assert.That(world.GetBlock(door), Is.EqualTo(B.Doorleaf));
            Assert.That(world.GetBlock(Offset(door, 0, 1, 0)), Is.EqualTo(B.DoorleafUpper));
        }
    }
}
