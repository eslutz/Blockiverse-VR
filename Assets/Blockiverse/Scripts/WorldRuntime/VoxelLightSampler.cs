using System.Collections.Generic;
using Blockiverse.Voxel;
using UnityEngine;
using Unity.Profiling;

namespace Blockiverse.Gameplay
{
    // Conservative footprint of a mesh's light reads. Fold distant columns and clamp
    // vertical overflow to boundary bits. Aliases can cost a rebuild, never hide one.
    public sealed class MeshLightReads
    {
        readonly ulong[] columns = new ulong[32 * 32];
        // Two positions 32 blocks apart share a column. Keep the actual horizontal
        // bounds too, so a long-range emitter cannot make an edit outside the
        // sampled region look like a hit. Aliases inside it remain conservative.
        int minX, maxX, minZ, maxZ;
        int bottom;

        public void Reset(int baseY)
        {
            bottom = baseY;
            minX = minZ = int.MaxValue;
            maxX = maxZ = int.MinValue;
            System.Array.Clear(columns, 0, columns.Length);
        }

        static int Index(BlockPosition p) => (p.X & 31) | ((p.Z & 31) << 5);
        int Shift(int y) => Mathf.Clamp(y - bottom, 0, 63);
        public void Cell(BlockPosition p)
        {
            if (p.X < minX) minX = p.X;
            if (p.X > maxX) maxX = p.X;
            if (p.Z < minZ) minZ = p.Z;
            if (p.Z > maxZ) maxZ = p.Z;
            columns[Index(p)] |= 1UL << Shift(p.Y);
        }

        // Store the actual probes. The sky map knows how far down *this edit*
        // can change a column. A probe below both opaque roofs stays dark.
        // A point-light ray checks only the edited cell. Inclusive masks keep
        // both endpoints even when a tall shaft extends beyond our 64 bits.
        public bool Contains(BlockPosition p, int? lowestAffectedY = null)
        {
            if (p.X < minX || p.X > maxX || p.Z < minZ || p.Z > maxZ) return false;
            ulong throughEdit = ulong.MaxValue >> (63 - Shift(p.Y));
            ulong fromBottom = ulong.MaxValue << Shift(lowestAffectedY ?? p.Y);
            return (columns[Index(p)] & throughEdit & fromBottom) != 0;
        }
    }

    // Bakes the per-face light data that the Voxel Lit shader reads from vertex colour:
    //   R = sky exposure   (gates sun/moon/ambient — 1 under open sky, 0 fully enclosed)
    //   G = emitter reach  (gates realtime point lights — 1 if any emitter in range has clear
    //                       line of sight to the face, else 0; this is what stops a glowwick
    //                       outside a wall, or above the ground, lighting the far side)
    //   B = self-emission  (the block's own calibrated visual emission, so a torch stays visible in
    //                       the dark it creates)
    //   A = light pool on nearby surfaces even without a realtime light slot.
    // SampleAirLight keeps its original max(sky, emissive) contract on the 0–15 gameplay scale;
    // crop growth reads it and tests pin it.
    public static class VoxelLightSampler
    {
        static readonly ProfilerMarker s_SampleAirLightMarker = new ProfilerMarker("VoxelLightSampler.SampleAirLight");
        static readonly ProfilerMarker s_SampleEmitterReachMarker = new ProfilerMarker("VoxelLightSampler.SampleEmitterReach");

        public const float SurfaceLight = 1.0f;

        // Presentation only. The water column attenuates skylight on the receiving
        // surface independently of viewer depth, crop light and local emitters.
        public static float UnderwaterSkyTransmission(float depth, FluidFamily family)
        {
            float extinction = family == FluidFamily.Brine ? .085f : .065f;
            return 1f / (1f + Mathf.Clamp(depth, 0f, FluidSubmersion.OpticalScanCells) * extinction);
        }

        // Fully enclosed cells receive no sky light at all. A sealed room or a deep tunnel is dark
        // unless something in it emits; the ruleset's visibleLight = max(skyLight, blockLight)
        // sanctions 0 (voxel_world_environment_effects.md §5.4 "new-moon storm night -> 0").
        public const float CaveMinimumLight = 0.0f;
        public const float CaveEntranceLight = 0.72f;
        public const int DefaultProbeDistance = 12;
        public const int DefaultEmissiveProbeDistance = LightSources.MaxRadius;

        // Storage range for artificial sources only. Sky and gameplay remain on their own scale.
        public const int MaxEmissiveLevel = LightSources.Maximum;

        // How far the line-of-sight bake looks for emitters: the brightest emitter's range plus a
        // one-block margin so the bake never cuts off inside the realtime light's own range.
        public const int MaxEmitterReachDistance = LightSources.MaxRadius + 1;

        // Where an emitter's realtime point light sits inside its block. The LOS bake aims at the
        // same point so the two agree on what is and is not occluded.
        public static readonly Vector3 EmitterLightOffset = new(0.5f, 0.86f, 0.5f);

        // Nudge off the face plane into the adjacent air cell before tracing, so the ray's start
        // cell is unambiguous.
        const float FaceRayEpsilon = 0.01f;

        static readonly BlockPosition[] ProbeDirections =
        {
            new(1, 0, 0),
            new(-1, 0, 0),
            new(0, 0, 1),
            new(0, 0, -1),
            new(0, 1, 0)
        };

        public static Vector3 EmitterOffset(VoxelWorld world, BlockRegistry registry, BlockPosition cell, BlockId id)
        {
            if (id == BlockRegistry.Fireplace) return new Vector3(.5f, .45f, .5f);
            if (!LightSources.IsFixture(id)) return EmitterLightOffset;
            var side = LightSources.Support(world, registry, cell);
            float head = id == BlockRegistry.Glowwick ? LightSources.Torch.Height :
                id == BlockRegistry.LumenLamp ? .30f : .11f;
            return new Vector3(.5f + side.X * LightSources.WallOffset, LightSources.Bottom(id, side) + head,
                .5f + side.Z * LightSources.WallOffset);
        }

        static readonly BlockPosition[] EmissiveProbeDirections =
        {
            new(1, 0, 0),
            new(-1, 0, 0),
            new(0, 0, 1),
            new(0, 0, -1),
            new(0, 1, 0),
            new(0, -1, 0)
        };

        // Combined gameplay light on the 0..1 scale: max(sky, emissive), the ruleset's visibleLight.
        //
        // simulation: the caller feeds a lockstep sim (crop growth), so the probes stop at the
        // core/frontier seam exactly as an unloaded cell would (ADR 0013). Without it a core cell
        // beside the seam reads different light on a peer that has loaded the next column.
        public static float SampleAirLight(
            VoxelWorld world,
            BlockRegistry registry,
            BlockPosition airPosition,
            int maxProbeDistance = DefaultProbeDistance,
            VoxelSkyLightMap skyLight = null,
            bool simulation = false)
        {
            using (s_SampleAirLightMarker.Auto())
            {
                if (world == null || registry == null)
                    return SurfaceLight;

                if (!world.Contains(airPosition))
                    return SurfaceLight;

                BlockDefinition[] defs = registry.CachedDefinitions;

                if (!IsLightPassable(world, registry, defs, airPosition))
                    return CaveMinimumLight;

                float emissiveLight = SampleEmissiveLight(world, registry, defs, airPosition, maxProbeDistance, simulation);
                float sky = SampleSkyExposureCore(world, registry, defs, airPosition, maxProbeDistance, skyLight, simulation);
                return Mathf.Max(sky, emissiveLight);
            }
        }

        // Sky exposure only (0..1). This is what gates the sun, moon and ambient in the shader —
        // emissive blocks must NOT raise it, or a torch in a cave would let sunlight in.
        public static float SampleSkyExposure(
            VoxelWorld world,
            BlockRegistry registry,
            BlockPosition airPosition,
            int maxProbeDistance = DefaultProbeDistance,
            VoxelSkyLightMap skyLight = null, MeshLightReads reads = null, bool simulation = false)
        {
            if (world == null || registry == null)
                return SurfaceLight;

            if (!world.Contains(airPosition))
                return SurfaceLight;

            BlockDefinition[] defs = registry.CachedDefinitions;

            reads?.Cell(airPosition);
            if (!IsLightPassable(world, registry, defs, airPosition))
                return CaveMinimumLight;

            return SampleSkyExposureCore(world, registry, defs, airPosition, maxProbeDistance, skyLight, simulation, reads);
        }

        // The mesh window has already resolved and tested the neighbour. Keep
        // sky attenuation and opening probes identical to SampleSkyExposure.
        public static float SkyAtPassableCell(VoxelWorld world, BlockRegistry registry,
            BlockPosition cell, VoxelSkyLightMap skyLight, MeshLightReads reads = null) =>
            SampleSkyExposureCore(world, registry, registry.CachedDefinitions, cell, DefaultProbeDistance, skyLight, reads: reads);

        static float SampleSkyExposureCore(
            VoxelWorld world,
            BlockRegistry registry,
            BlockDefinition[] defs,
            BlockPosition airPosition,
            int maxProbeDistance,
            VoxelSkyLightMap skyLight,
            bool simulation = false, MeshLightReads reads = null)
        {
            reads?.Cell(airPosition);
            if (skyLight == null && HasSkyAccess(world, registry, defs, airPosition, null))
                return SurfaceLight;

            // Nothing but canopy overhead: shaded, not dark.
            //
            // Without this, a cell under leaves had no sky access, the sideways probe below
            // immediately hit more leaves (not light-passable), and the cell fell through to cave
            // darkness -- a forest floor lit only by ambient, which reads as pitch black from
            // inside the headset. Real canopies are gappy; this is that gappiness as a single
            // multiplier rather than as geometry the mesher would have to resolve.
            if (skyLight != null)
            {
                float transmittance = skyLight.SkyTransmittance(airPosition);
                if (transmittance > 0.0f)
                    return SurfaceLight * transmittance;
            }

            int nearestOpening = maxProbeDistance + 1;

            foreach (BlockPosition direction in ProbeDirections)
            {
                // Only a closer opening can affect the result.
                if (nearestOpening == 1) break;
                for (int step = 1; step < nearestOpening; step++)
                {
                    BlockPosition probe = new(
                        airPosition.X + direction.X * step,
                        airPosition.Y + direction.Y * step,
                        airPosition.Z + direction.Z * step);

                    if (simulation ? !world.SimSees(airPosition, probe) : !world.Contains(probe))
                    {
                        nearestOpening = Mathf.Min(nearestOpening, step);
                        break;
                    }

                    reads?.Cell(probe);
                    if (!IsLightPassable(world, registry, defs, probe))
                        break;

                    if (HasSkyAccess(world, registry, defs, probe, skyLight))
                    {
                        nearestOpening = Mathf.Min(nearestOpening, step);
                        break;
                    }
                }
            }

            if (nearestOpening > maxProbeDistance)
                return CaveMinimumLight;

            float openness = 1.0f - (nearestOpening - 1) / (float)maxProbeDistance;
            return Mathf.Lerp(CaveMinimumLight, CaveEntranceLight, openness);
        }

        // Both paths share one visibility test. A default normal samples at the cell centre
        // with no backface rejection for cross-quad plants and fixtures.
        public static float SampleEmitterReach(VoxelWorld world, BlockRegistry registry,
            BlockPosition airPosition, BlockPosition faceNormal, IReadOnlyList<BlockPosition> emitters) =>
            SampleEmitterReach(world, registry, airPosition, faceNormal, emitters, out _);

        public static float SampleOmnidirectionalEmitterReach(VoxelWorld world, BlockRegistry registry,
            BlockPosition cell, IReadOnlyList<BlockPosition> emitters) =>
            SampleEmitterReach(world, registry, cell, default, emitters, out _);

        // Keep the binary reach for URP. The signed pool is the strongest visible contribution,
        // positive for firelight, negative for cool lamps and luminous minerals. Taking the max
        // avoids overexposure around a lake of Emberflow or a dense row of lamps.
        public static float SampleEmitterReach(VoxelWorld world, BlockRegistry registry,
            BlockPosition airPosition, BlockPosition faceNormal, IReadOnlyList<BlockPosition> emitters,
            out float pool) =>
            SampleEmitterReachCore(world, registry, airPosition, faceNormal, emitters, null, out pool);

        // A mesh build freezes its inputs. Resolve each source's material once for
        // all faces in that build, with the same ray and falloff rules as live reads.
        public readonly struct MeshEmitter
        {
            public readonly BlockPosition Position;
            public readonly Vector3 Point;
            public readonly float RadiusSquared, SignedBrightness;

            // One value per source, shared by every receiving face. A tile
            // holds no material references and never resolves a block profile.
            public MeshEmitter(BlockPosition position, Vector3 offset, LightSourceDefinition light)
            {
                Position = position;
                Point = new Vector3(position.X, position.Y, position.Z) + offset;
                RadiusSquared = light.Radius * light.Radius;
                SignedBrightness = light.Cool ? -light.Brightness : light.Brightness;
            }
        }

        static MeshEmitter ResolveEmitter(VoxelWorld world, BlockRegistry registry, BlockPosition p)
        {
            var id = world.GetBlock(p);
            return new MeshEmitter(p, EmitterOffset(world, registry, p, id), LightSources.Get(id));
        }

        // Adjacent faces trace many of the same cells. Keep an exact, bounded
        // memo of those reads for one bake. A collision replaces an entry, never
        // the answer. Missing frontier cells still terminate the ray immediately.
        public sealed class RayCells
        {
            const int Size = 4096;
            struct Cell
            {
                public BlockPosition Position;
                public int Stamp;
                public bool Open;
                public sbyte Panel;
            }
            readonly Cell[] cells = new Cell[Size];
            int stamp = 1;

            public void Begin()
            {
                if (++stamp != int.MaxValue) return;
                System.Array.Clear(cells, 0, Size);
                stamp = 1;
            }

            internal bool TryPassage(VoxelWorld world, BlockRegistry registry, BlockDefinition[] defs,
                BlockPosition p, MeshLightReads reads, out bool open, out sbyte panel)
            {
                int hash = (p.X & 15) | ((p.Z & 15) << 4) | ((p.Y & 15) << 8);
                ref Cell cell = ref cells[hash];
                if (cell.Stamp == stamp && cell.Position == p)
                {
                    open = cell.Open;
                    panel = cell.Panel;
                    return true;
                }
                reads?.Cell(p);
                open = true;
                panel = 0;
                if (!world.TryGetLoadedBlock(p, out var id)) return false;
                cell.Stamp = stamp;
                cell.Position = p;
                panel = cell.Panel = Furniture.IsDoor(id) ? DoorPanel(world, registry, p, id, reads) : (sbyte)0;
                open = cell.Open = panel != 0 || IsLightPassable(world, p, GetDefinition(registry, defs, id));
                return true;
            }
        }

        public static float SampleMeshEmitters(VoxelWorld world, BlockRegistry registry, BlockPosition airPosition,
            BlockPosition faceNormal, List<MeshEmitter> sources, out float pool, MeshLightReads reads = null,
            RayCells rays = null, bool panelEdge = false) =>
            SampleEmitterReachCore(world, registry, airPosition, faceNormal, null, sources, out pool, reads, rays, panelEdge);

        static float SampleEmitterReachCore(VoxelWorld world, BlockRegistry registry,
            BlockPosition airPosition, BlockPosition faceNormal, IReadOnlyList<BlockPosition> emitters,
            List<MeshEmitter> prepared, out float pool, MeshLightReads reads = null, RayCells rays = null,
            bool panelEdge = false)
        {
            using (s_SampleEmitterReachMarker.Auto())
            {
                pool = 0f;
                int count = prepared?.Count ?? emitters?.Count ?? 0;
                if (world == null || registry == null || count == 0)
                    return 0f;

                BlockDefinition[] defs = registry.CachedDefinitions;
                reads?.Cell(airPosition);
                var normal = new Vector3(faceNormal.X, faceNormal.Y, faceNormal.Z);
                Vector3 sample = new Vector3(airPosition.X + .5f, airPosition.Y + .5f, airPosition.Z + .5f)
                                 - normal * (.5f - FaceRayEpsilon);
                bool directional = faceNormal != default;
                float reach = 0f;
                int directCandidates = 0;
                bool mixed = false;
                float best = 0f;
                sbyte panel = world.TryGetLoadedBlock(airPosition, out var start) && Furniture.IsDoor(start)
                    ? DoorPanel(world, registry, airPosition, start, reads) : (sbyte)0;
                // The cell centre and the thin strip behind a door are separated by
                // the leaf. Trace from inside that strip so the first ray segment
                // still tests the panel, including on a chunk boundary.
                if (panelEdge && panel != 0)
                    sample[Mathf.Abs(panel) - 1] += (panel > 0 ? 1f : -1f) * (.5f - FaceRayEpsilon);
                float cutoff = MaxEmitterReachDistance * MaxEmitterReachDistance;
                for (int i = 0; i < count; i++)
                {
                    var source = prepared != null ? prepared[i] :
                        ResolveEmitter(world, registry, emitters[i]);
                    Vector3 point = source.Point;
                    Vector3 delta = point - sample;
                    float d2 = delta.sqrMagnitude;
                    if (d2 >= source.RadiusSquared) continue;
                    bool facing = !directional || Vector3.Dot(delta, normal) > 0f;
                    // Vertex green is shared by every unshadowed light. It is only safe
                    // when all front-facing candidates are visible. Resolve two exactly
                    // per terrain face, then use the strongest occlusion-tested pool in
                    // crowded cells. Foliage and props sample once per object and face
                    // all directions, so verify all sources until the first obstruction.
                    if (directional && facing && ++directCandidates > 2) mixed = true;
                    bool verifyDirect = facing && !mixed;
                    if (!verifyDirect && (d2 > cutoff || (!facing && d2 > 36f))) continue;

                    var emitter = source.Position;
                    const float falloff = .10f;
                    float attenuation = Mathf.Max(0f, 1f - d2 / source.RadiusSquared);
                    float strength = Mathf.Abs(source.SignedBrightness) * attenuation * attenuation / (1f + falloff * d2);
                    bool cool = source.SignedBrightness < 0f;
                    // Equal brightness uses warm first, independent of index insertion order.
                    if (!verifyDirect && reach != 0f && strength < best) continue;
                    if (facing && HasLineOfSight(world, registry, defs, sample, point, emitter, reads, rays, panel))
                        reach = 1f;
                    else
                    {
                        if (facing) mixed = true;
                        // A lip can shade the face while the adjacent air is lit.
                        // Allow a weak indirect pool without unlocking realtime lights.
                        if (d2 > 36f || strength * .3f <= best ||
                            panel == 0 && !IsLightPassable(world, registry, defs, airPosition)) continue;
                        var center = sample + normal * (.5f - FaceRayEpsilon);
                        if (directional && HasLineOfSight(world, registry, defs, center, point, emitter, reads, rays, panel))
                            strength *= .3f;
                        else
                        {
                            // A recessed fixture illuminates the air just outside its
                            // opening. Both legs must stay clear. This contributes only
                            // diffuse colour, never direct light through a solid wall.
                            if (panel != 0 || strength * .18f <= best || !HasBounce(world, registry, defs, center, emitter, reads, rays)) continue;
                            strength *= .18f;
                        }
                    }
                    if (strength < best || (strength == best && (cool || pool >= 0f))) continue;
                    best = strength;
                    pool = cool ? -best : best;
                    // Even a 100% source cannot beat this beyond this distance. Skip
                    // world/registry reads and further DDA walks for weaker candidates.
                    if (reach != 0f && best > 0f)
                        cutoff = Mathf.Min(cutoff, (1f / best - 1f) / falloff);
                }
                return mixed ? 0f : reach;
            }
        }

        // A single indirect path may turn at an open voxel beside the emitter.
        static bool HasBounce(VoxelWorld world, BlockRegistry registry, BlockDefinition[] defs,
            Vector3 sample, BlockPosition source, MeshLightReads reads, RayCells rays)
        {
            for (int axis = 0; axis < 3; ++axis)
            {
                float d = sample[axis] - (axis == 0 ? source.X : axis == 1 ? source.Y : source.Z) - .5f;
                if (Mathf.Abs(d) < .49f) continue;
                int step = d > 0 ? 1 : -1;
                var opening = new BlockPosition(source.X + (axis == 0 ? step : 0),
                    source.Y + (axis == 1 ? step : 0), source.Z + (axis == 2 ? step : 0));
                reads?.Cell(opening);
                if (!world.TryGetLoadedBlock(opening, out var block) || Furniture.IsDoor(block) ||
                    !IsLightPassable(world, opening, GetDefinition(registry, defs, block))) continue;
                var bounce = new Vector3(opening.X + .5f, opening.Y + .5f, opening.Z + .5f);
                if (HasLineOfSight(world, registry, defs, sample, bounce, opening, reads, rays)) return true;
            }
            return false;
        }

        static sbyte DoorPanel(VoxelWorld world, BlockRegistry registry, BlockPosition cell, BlockId id, MeshLightReads reads)
        {
            if (reads != null && !Furniture.IsHatch(id))
            {
                var lower = Furniture.Anchor(cell, id);
                reads.Cell(lower);
                if (world.DoorFrame(lower) == default)
                {
                    // Player-built doors infer their hinge from the surrounding jambs.
                    reads.Cell(lower + new BlockPosition(-1, 0, 0));
                    reads.Cell(lower + new BlockPosition(1, 0, 0));
                    reads.Cell(lower + new BlockPosition(0, 0, -1));
                    reads.Cell(lower + new BlockPosition(0, 0, 1));
                }
            }
            return Furniture.PanelAxis(id, Furniture.DoorMount(world, registry, cell, id));
        }

        // Only test the ray segment inside this cell. An oblique ray through the
        // unused space beside a closed panel can light the sill on the same side.
        static bool HitsPanel(sbyte panel, BlockPosition cell, Vector3 from, Vector3 dir, float enter, float leave)
        {
            int axis = Mathf.Abs(panel) - 1;
            float local = from[axis] - (axis == 0 ? cell.X : axis == 1 ? cell.Y : cell.Z);
            float a = local + dir[axis] * enter, b = local + dir[axis] * leave;
            const float edge = Furniture.DoorStileInset / 16f;
            const float thickness = Furniture.DoorStileDepth / 16f;
            float lo = panel > 0 ? 1f - edge - thickness : edge;
            return Mathf.Min(a, b) <= lo + thickness && Mathf.Max(a, b) >= lo;
        }

        public static float DoorSky(VoxelWorld world, BlockRegistry registry, BlockPosition cell, BlockId id,
            VoxelSkyLightMap sky, MeshLightReads reads)
        {
            reads?.Cell(cell);
            sbyte panel = DoorPanel(world, registry, cell, id, reads);
            int step = panel > 0 ? -1 : 1;
            var intoRoom = Mathf.Abs(panel) switch
            {
                1 => new BlockPosition(step, 0, 0),
                2 => new BlockPosition(0, step, 0),
                _ => new BlockPosition(0, 0, step)
            };
            // The unobstructed portion of the doorway receives diffuse sky from
            // its own side. Do not walk through a closed door to sample outdoors.
            return .8f * SampleSkyExposure(world, registry, cell + intoRoom,
                maxProbeDistance: DefaultProbeDistance - 1, skyLight: sky, reads: reads);
        }

        // Amanatides–Woo traversal. Every intermediate cell must transmit light.
        static bool HasLineOfSight(
            VoxelWorld world,
            BlockRegistry registry,
            BlockDefinition[] defs,
            Vector3 from,
            Vector3 to,
            BlockPosition endCell, MeshLightReads reads, RayCells rays, sbyte initialPanel = 0)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 1e-4f)
                return true;

            Vector3 dir = delta / length;

            int x = Mathf.FloorToInt(from.x);
            int y = Mathf.FloorToInt(from.y);
            int z = Mathf.FloorToInt(from.z);

            int stepX = dir.x > 0f ? 1 : dir.x < 0f ? -1 : 0;
            int stepY = dir.y > 0f ? 1 : dir.y < 0f ? -1 : 0;
            int stepZ = dir.z > 0f ? 1 : dir.z < 0f ? -1 : 0;

            float tDeltaX = stepX != 0 ? Mathf.Abs(1f / dir.x) : float.PositiveInfinity;
            float tDeltaY = stepY != 0 ? Mathf.Abs(1f / dir.y) : float.PositiveInfinity;
            float tDeltaZ = stepZ != 0 ? Mathf.Abs(1f / dir.z) : float.PositiveInfinity;

            float tMaxX = stepX > 0 ? (x + 1 - from.x) / dir.x : stepX < 0 ? (x - from.x) / dir.x : float.PositiveInfinity;
            float tMaxY = stepY > 0 ? (y + 1 - from.y) / dir.y : stepY < 0 ? (y - from.y) / dir.y : float.PositiveInfinity;
            float tMaxZ = stepZ > 0 ? (z + 1 - from.z) / dir.z : stepZ < 0 ? (z - from.z) / dir.z : float.PositiveInfinity;

            if (initialPanel != 0 && HitsPanel(initialPanel, new BlockPosition(x, y, z), from, dir,
                0f, Mathf.Min(length, Mathf.Min(tMaxX, Mathf.Min(tMaxY, tMaxZ))))) return false;

            // Bounded by the longest possible traversal so a degenerate direction can never spin.
            int maxSteps = 3 * (MaxEmitterReachDistance + 2);
            for (int i = 0; i < maxSteps; i++)
            {
                float t;
                if (tMaxX < tMaxY && tMaxX < tMaxZ)
                {
                    x += stepX; t = tMaxX; tMaxX += tDeltaX;
                }
                else if (tMaxY < tMaxZ)
                {
                    y += stepY; t = tMaxY; tMaxY += tDeltaY;
                }
                else
                {
                    z += stepZ; t = tMaxZ; tMaxZ += tDeltaZ;
                }

                if (t >= length)
                    return true;

                if (x == endCell.X && y == endCell.Y && z == endCell.Z)
                    return true;

                var cell = new BlockPosition(x, y, z);
                sbyte panel;
                if (rays != null)
                {
                    if (!rays.TryPassage(world, registry, defs, cell, reads, out bool open, out panel)) return true;
                    if (!open) return false;
                }
                else
                {
                    reads?.Cell(cell);
                    if (!world.TryGetLoadedBlock(cell, out var block)) return true;
                    panel = Furniture.IsDoor(block) ? DoorPanel(world, registry, cell, block, reads) : (sbyte)0;
                    if (panel == 0 && !IsLightPassable(world, cell, GetDefinition(registry, defs, block))) return false;
                }
                if (panel != 0 && HitsPanel(panel, cell, from, dir, t,
                    Mathf.Min(length, Mathf.Min(tMaxX, Mathf.Min(tMaxY, tMaxZ))))) return false;
            }

            return true;
        }

        public static Color ToVertexColor(float skyExposure, float emitterReach, float selfEmission, float pool = 0f)
        {
            return new Color(
                Mathf.Clamp01(skyExposure),
                Mathf.Clamp01(emitterReach),
                Mathf.Clamp01(selfEmission),
                // Both endpoints decode to darkness, preserving ordinary opaque meshes
                // (alpha one). Leave room between the two tints after byte quantisation.
                pool < 0f ? -.48f * pool : 1f - .48f * pool);
        }

        static bool HasSkyAccess(VoxelWorld world, BlockRegistry registry, BlockDefinition[] defs, BlockPosition airPosition, VoxelSkyLightMap skyLight)
        {
            // The sky-light map answers in O(1); the column walk remains as the fallback for
            // callers without one (isolated tests).
            if (skyLight != null)
                return skyLight.HasSkyAccess(airPosition);

            for (int y = airPosition.Y + 1; y < world.Bounds.Height; y++)
            {
                if (!IsLightPassable(world, registry, defs, new BlockPosition(airPosition.X, y, airPosition.Z)))
                    return false;
            }

            return true;
        }

        static float SampleEmissiveLight(
            VoxelWorld world,
            BlockRegistry registry,
            BlockDefinition[] defs,
            BlockPosition airPosition,
            int maxProbeDistance,
            bool simulation = false)
        {
            int probeDistance = Mathf.Min(maxProbeDistance, DefaultEmissiveProbeDistance);
            float strongest = 0.0f;

            foreach (BlockPosition direction in EmissiveProbeDirections)
            {
                for (int step = 1; step <= probeDistance; step++)
                {
                    BlockPosition probe = new(
                        airPosition.X + direction.X * step,
                        airPosition.Y + direction.Y * step,
                        airPosition.Z + direction.Z * step);

                    if (simulation ? !world.SimSees(airPosition, probe) : !world.Contains(probe))
                        break;

                    BlockDefinition definition = GetDefinition(registry, defs, world.GetBlock(probe));
                    if (definition.EmissiveLight > 0 &&
                        VoxelEmitterIndex.Active(world, probe, definition.Id, world.GetBlockState(probe)))
                    {
                        int value = LightSources.ProbeLight(definition.Id, step);
                        strongest = Mathf.Max(strongest, value / (float)LightSources.GameplayMax);
                        if (value == LightSources.GameplayMax) return 1f;
                    }

                    if (!IsLightPassable(world, probe, definition))
                        break;
                }
            }

            return strongest;
        }

        public static bool IsLightPassable(VoxelWorld world, BlockRegistry registry, BlockDefinition[] defs, BlockPosition position)
        {
            // Past the loaded world (an unloaded frontier column, or beyond the core) is open air.
            return !world.TryGetLoadedBlock(position, out var block) ||
                IsLightPassable(world, position, GetDefinition(registry, defs, block));
        }

        public static bool IsLightPassable(VoxelWorld world, BlockPosition position, BlockDefinition definition) =>
            IsLightPassable(definition) || definition.Id == BlockRegistry.Chimney && world.Openings.Contains(position);

        public static bool IsLightPassable(BlockDefinition definition) =>
            !definition.IsRenderable || !definition.BlocksLight;

        static BlockDefinition GetDefinition(BlockRegistry registry, BlockDefinition[] defs, BlockId id)
        {
            int val = id.Value;
            if (defs != null && val >= 0 && val < defs.Length)
            {
                BlockDefinition def = defs[val];
                if (def != null)
                    return def;
            }
            return registry.Get(id);
        }
    }
}
