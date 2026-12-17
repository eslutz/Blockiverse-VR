#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Blockiverse.Npc.NpcNavigation;
using Object = UnityEngine.Object;
using K = Blockiverse.Npc.NpcKind;

namespace Blockiverse.Tests.PlayMode
{
    // Optional companion to BlockiverseFieldStudy. The scout varies location,
    // clock and sight line. Only the production host chooses who spawns and where.
    public sealed partial class BlockiverseFieldStudy
    {
        readonly HashSet<K> photographed = new();

        [UnityTest]
        public IEnumerator ObserveCreaturesInSurvival()
        {
            string dir = Environment.GetEnvironmentVariable("BLOCKIVERSE_FIELD_STUDY");
            if (string.IsNullOrWhiteSpace(dir)) yield break;
            Directory.CreateDirectory(dir);
            photographed.Clear();
            foreach (int seed in new[] { 6401, 6402, 6403, 6538 })
                yield return InSurvival(seed, Survey);
            var species = Enum.GetValues(typeof(K)).Cast<K>().Where(k => k.Animal() || k.Hostile()).ToArray();
            Assert.That(photographed, Is.EquivalentTo(species));
        }

        // Sites outside the settlements, real banks, tunnels and underground landmarks.
        IEnumerable<BlockPosition> VantagePoints(NpcNavigation nav)
        {
            var sites = world.Sites;
            var bounds = world.World.Bounds;
            for (int x = 8; x < bounds.Width; x += 15)
            for (int z = 8; z < bounds.Depth; z += 15)
                if (nav.FindFloor(new BlockPosition(x, sites.SurfaceY(x, z) + 1, z), 3, out var ground))
                    yield return ground;
            foreach (var pool in sites.Pools)
            foreach (var d in new[] { Vector2Int.left, Vector2Int.right, Vector2Int.down, Vector2Int.up })
            {
                int x = pool.X + 16 * d.x, z = pool.Z + 16 * d.y;
                if (x > 0 && z > 0 && x < bounds.Width && z < bounds.Depth &&
                    nav.FindFloor(new BlockPosition(x, sites.SurfaceY(x, z) + 1, z), 3, out var shore))
                    yield return shore;
            }
            foreach (var site in sites.Landmarks)
                if (site.Underground && nav.FindFloor(site.Feet, 3, out var floor)) yield return floor;
            int every = Math.Max(1, sites.CaveFloors.Count / 85);
            for (int i = 0; i < sites.CaveFloors.Count; i += every)
                if (nav.Walkable(sites.CaveFloors[i])) yield return sites.CaveFloors[i];
        }

        sealed class Encounter
        {
            public K kind;
            public long tick;
            public float phase;
            public BlockPosition scout, home;
            public int score, light;
        }

        static int PreferredWorld(K kind) => kind switch
        {
            K.Siftfoot or K.Sunpelt or K.Dunewheel => 6402,
            K.MossbackHare or K.Brambleback or K.Sailbill or K.Reedwing or K.GloamSnail or K.QuartzwingMoth
                or K.SiltbackTerrapin or K.Duskfin or K.Reedcaller or K.Siltmaw or K.Rootlurker => 6403,
            K.Chimehorn or K.IroncrestIbex or K.Windcrest or K.Shadehorn or K.KelpbackRay or K.Saltclaw => 6538,
            _ => 6401
        };

        IEnumerator Survey()
        {
            var clock = world.WorldTimeClock;
            int seed = world.World.Seed;
            var nav = new NpcNavigation(world.World, world.Registry);
            var sites = world.Sites;
            var baseline = new NpcSimulation(world.World, world.Registry, sites, world.Settings.SpawnPosition, world);
            baseline.Advance(0, .23f, Array.Empty<NpcPlayer>());
            var save = baseline.Save();
            // A probe is an independent visit by a player past the welcome period.
            save.players = new[] { new NpcProfile { key = "scout" } };
            var visits = VantagePoints(nav).Distinct().ToArray();
            var bag = new Inventory();
            NpcSimulation Observe(long t, float at, BlockPosition from)
            {
                save.phase = at;
                var sim = new NpcSimulation(world.World, world.Registry, sites, world.Settings.SpawnPosition, world, save);
                sim.Advance(t, at, new[] { new NpcPlayer("scout", from, bag) });
                return sim;
            }

            long tick = 4L * WorldConstants.TicksPerDay;
            var choices = new Dictionary<K, Encounter>();
            using var records = new StreamWriter(Path.Combine(output, seed + ".tsv"));
            records.WriteLine("id\tseed\ttick\tphase\tx\ty\tz\tbiome\tlight\tplayerX\tplayerY\tplayerZ\tface\tsubstrate\tcell\tparty");
            // Search a second night on the island. Only a small part of its
            // tundra is unlit, above the waterline and outside the exclusion zones.
            var hours = new[] { .18f, .28f, .085f, .48f, .58f, .74f };
            if (seed == 6401) hours = hours.Concat(new[] { .67f, .77f, .88f, .64f, .8f, .7f }).ToArray();
            foreach (float phase in hours)
            {
                foreach (var at in visits)
                {
                    clock.RestoreElapsedTicks(tick);
                    clock.SetNormalizedTime(phase);
                    var sim = Observe(tick, phase, at);
                    Assert.That(sim.Actors.Count, Is.LessThanOrEqualTo(NpcCatalog.MaxActors));
                    foreach (var a in sim.Actors)
                    {
                        if (a.id < save.nextId) continue;
                        var p = a.Home;
                        var kind = a.kind;
                        int light = sim.LightAt(p);
                        if (kind == K.GloamSnail) Assert.IsFalse(sim.HasBed(Offset(p, 0, -1, 0)));
                        if (kind.Hostile())
                        {
                            Assert.That(light, Is.LessThanOrEqualTo(NpcCatalog.Dark));
                            Assert.That(nav.SpawnClearance(p, kind), Is.True, kind.ToString());
                        }
                        Assert.That(nav.Passable(p, kind.Motion()), Is.True, kind.ToString());
                        var zone = (TerrainBiome)world.BiomeIndexAt(p.X, p.Z);
                        records.WriteLine(string.Join("\t", NpcCatalog.Get(kind).Id, seed, tick, phase.ToString(CultureInfo.InvariantCulture),
                            p.X, p.Y, p.Z, zone, light, at.X, at.Y, at.Z, a.facing, world.World.GetBlock(Offset(p, 0, -1, 0)),
                            world.World.GetBlock(p), sim.Actors.Count(b => b.kind == kind && b.id >= save.nextId)));
                        if (PreferredWorld(kind) != seed) continue;
                        int score = light * 2;
                        // Leave room on the facing side for a three-quarter view.
                        var front = Quaternion.Euler(0, a.facing * 45, 0) * Vector3.forward;
                        var focus = Center(a.Feet) + Vector3.up * (.55f * NpcCatalog.Get(kind).Height);
                        float distance = Mathf.Max(1.6f, NpcCatalog.Get(kind).Height * 2.45f);
                        for (int direction = -1; direction <= 1; direction++)
                        {
                            var angle = Quaternion.Euler(0, 38 * direction, 0) * front;
                            if (LensClear(focus + distance * angle + Vector3.up * .38f, focus)) score += 14;
                        }
                        if (kind is K.Siftfoot or K.Sunpelt or K.Dunewheel && zone == TerrainBiome.Dunes) score += 15;
                        if (kind is K.Reedcaller or K.Sailbill && zone == TerrainBiome.Wetland) score += 9;
                        if (kind == K.Brambleback && zone == TerrainBiome.Pinewild) score += 5;
                        if (kind == K.Tuftback && phase == .28f) score += 9;
                        if (kind == K.Snowkite && zone == TerrainBiome.Tundra) score += 9;
                        if (kind == K.Sailbill && nav.Shore(p, BlockRegistry.Freshwater)) score += 28;
                        if (kind == K.GloamSnail && !sim.Actors.Any(b => b.kind.Hostile() && Distance2(b.Feet, p) <= 100))
                            score += 24;
                        if (kind == K.KelpbackRay && world.World.GetBlock(Offset(p, 0, 1, 0)) == BlockRegistry.Brine) score += 30;
                        if (kind.Motion() == NpcMotion.Walk && world.World.GetBlock(p) == BlockRegistry.Air) score += 8;
                        // Prefer a clear, level foreground for the orbiting lens.
                        for (int dx = -2; dx <= 2; dx++)
                        for (int dz = -2; dz <= 2; dz++)
                        {
                            var q = Offset(p, dx, 0, dz);
                            if (nav.Passable(q, kind.Motion())) score++;
                            if (kind.Motion() == NpcMotion.Walk && world.World.Bounds.Contains(q) &&
                                world.World.GetBlock(q) == BlockRegistry.Air && !sim.HasBed(Offset(q, 0, -1, 0))) score++;
                        }
                        if (choices.TryGetValue(kind, out var previous) && previous.score >= score) continue;
                        choices[kind] = new Encounter { kind = kind, tick = tick, phase = phase, scout = at, home = p, score = score, light = light };
                    }
                    tick += 40;
                }
                records.Flush();
            }

            Debug.Log($"[Survey] Seed {seed} checked {visits.Length * hours.Length} independent visits");
            foreach (var e in choices.Values.OrderBy(e => e.kind))
            {
                clock.RestoreElapsedTicks(e.tick);
                clock.SetNormalizedTime(e.phase);
                var hosts = Observe(e.tick, e.phase, e.scout);
                var who = hosts.Actors.First(a => a.id >= save.nextId && a.kind == e.kind && a.Home == e.home);
                string id = NpcCatalog.Get(e.kind).Id;
                // Place the viewer in free space. A camera inside solid rock can
                // cause neighbouring underground chunks to be culled.
                var eye = Center(who.Feet) + new Vector3(-3.4f, 1.55f, 1.8f);
                if (e.kind == K.GloamSnail)
                    eye = Center(who.Feet) + new Vector3(4.6f, 1.41f, 2.9f);
                if (who.Feet.Y + 5 < sites.SurfaceY(who.x, who.z))
                {
                    if (e.kind.Motion() == NpcMotion.Walk)
                        eye = Center(Approach(nav, who.Feet)) + Vector3.up * 1.57f;
                    else eye = Center(who.Feet) + Vector3.up * .71f;
                }
                Stand(eye);
                var visit = hosts.Save();
                sync.RestorePopulation(visit);
                Step();
                yield return Settle();
                var draw = sync.VisibleNpcs.Single(a => a.Id == who.id);
                Assert.That(draw.Kind, Is.EqualTo(e.kind));
                var mesh = Object.FindObjectsByType<SkinnedMeshRenderer>()
                    .Where(r => r.enabled && r.sharedMesh && r.sharedMesh.name == id + "_0_lod0")
                    .OrderBy(r => Vector3.Distance(r.transform.position, Center(draw.Feet))).FirstOrDefault();
                Assert.IsNotNull(mesh, "In-world appearance " + id);
                Assert.AreSame(new NpcRigArt(e.kind, 0, 0).Mesh, mesh.sharedMesh);
                Assert.That(mesh.sharedMaterial.shader.name, Is.EqualTo("Blockiverse/Field Surface"));
                Debug.Log($"[Survey] {id} world {seed} {e.phase} at {e.home} observed at {draw.Feet} light {draw.Light} action {draw.Action}");
                File.WriteAllText(Path.Combine(output, id + ".tsv"), string.Join("\t", id, seed, e.tick,
                    e.phase.ToString(CultureInfo.InvariantCulture), e.home.X, e.home.Y, e.home.Z,
                    e.light, draw.Feet.X, draw.Feet.Y, draw.Feet.Z, draw.Light, draw.Action, mesh.sharedMesh.name,
                    (TerrainBiome)world.BiomeIndexAt(draw.Feet.X, draw.Feet.Z), draw.Facing));
                if (e.kind == K.SlateRattler)
                {
                    var head = origin.Camera.transform.position;
                    var floor = Center(draw.Feet) + Vector3.up * .25f;
                    Assert.That(LensClear(head, floor), Is.True, "Slate Rattler eye height");
                    camera.transform.SetPositionAndRotation(head, Quaternion.LookRotation(floor - head));
                    Capture(id + "-standing");
                }
                Photograph(mesh, id, e.kind);
                photographed.Add(e.kind);
            }
        }

        bool LensClear(Vector3 position, Vector3 target)
        {
            // Test the actual lens ray. A clear ray between voxel centres can
            // miss an obstruction at the corner of the camera's near plane.
            int steps = Mathf.CeilToInt(Vector3.Distance(position, target) * 40);
            for (int i = 0; i < steps; i++)
            {
                var at = Vector3.Lerp(position, target, (float)i / steps);
                var cell = new BlockPosition(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y), Mathf.FloorToInt(at.z));
                if (!world.World.Bounds.Contains(cell) || world.Registry.Get(world.World.GetBlock(cell)).HasGroundCollider)
                    return false;
            }
            return true;
        }

        void Photograph(SkinnedMeshRenderer mesh, string id, K kind)
        {
            var pose = new Mesh();
            try
            {
                mesh.BakeMesh(pose);
                var root = mesh.transform;
                var points = pose.vertices.Select(v => root.TransformPoint(v)).ToArray();
                camera.fieldOfView = kind is K.SlateRattler or K.Vaultback ? 57 : 42;
                float fov = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
                bool air = kind.Motion() is NpcMotion.Fly or NpcMotion.Glide;
                bool water = !air && kind.Motion() != NpcMotion.Walk;
                float[] angles = { -35, 43, 5, -67, 76, 146, -122, 23, -22, -49, 28 };
                int valid = 0;
                for (int i = 0; i < angles.Length; i++)
                {
                    float elevation = i >= 9 ? (water ? -4 : 3) : i == 7 ? 33 : i == 8 ? 15 : air ? (i == 1 ? 22 : 6) :
                        water ? (i >= 3 ? 3 : i == 1 ? 26 : 8) : (i == 1 ? 16 : 8);
                    var toEye = Vector3.RotateTowards(Quaternion.Euler(0, angles[i], 0) * root.forward, Vector3.up, elevation * Mathf.Deg2Rad, 0);
                    var look = Quaternion.LookRotation(-toEye);
                    var inverse = Quaternion.Inverse(look);
                    var box = new Bounds(inverse * points[0], Vector3.zero);
                    foreach (var p in points) box.Encapsulate(inverse * p);
                    float distance = 0;
                    foreach (var p in points)
                    {
                        var v = inverse * p - box.center;
                        float size = Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.x) / camera.aspect);
                        distance = Mathf.Max(distance, size / (fov * .787f) - v.z);
                    }
                    Vector3 target = look * box.center;
                    Vector3 eye = target + toEye * distance;
                    if (!LensClear(eye, target)) continue;
                    camera.transform.SetPositionAndRotation(eye, look);
                    Capture(id + "-" + i);
                    valid++;
                }
                Assert.Greater(valid, 0, "No clear angle for " + id);
            }
            finally { Object.Destroy(pose); }
        }
    }
}
#endif
