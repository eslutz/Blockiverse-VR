using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Survival.GardenCatalog;
using B = Blockiverse.Voxel.BlockRegistry;
using K = Blockiverse.Npc.NpcKind;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        bool Visitor(BlockPosition place, int radius, bool moving, out BlockPosition visitor)
        {
            visitor = default;
            int best = radius * radius + 1;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                int d = Distance2(player.Feet, place);
                if (moving && !player.Moving || d >= best || !nav.Clear(Up(player.Feet), place)) continue;
                best = d;
                visitor = player.Feet;
            }
            return best <= radius * radius;
        }

        // A single fixed-size stencil supplies collision avoidance, headings and
        // school cohesion. The authoritative cell never interpolates through walls.
        void Steer(NpcActor a)
        {
            if (a.nextMove > now) return;
            var motion = a.kind.Motion();
            bool flying = motion == NpcMotion.Fly;
            bool land = flying && (Storm || a.kind == K.Reedwing && (Wet || WorldConstants.IsNight(phase)) ||
                a.kind == K.Windcrest && (!Morning || Wet) || a.kind == K.LanternSwift && !Dusk ||
                a.kind == K.QuartzwingMoth && !Dusk || a.kind == K.Snowkite && WorldConstants.IsNight(phase));
            bool perch = SolidBelow(a.Feet) || a.kind == K.Reedwing && ReedPerch(a.Feet);
            bool roost = land && WorldConstants.IsNight(phase) && a.kind is K.Windcrest or K.Snowkite or K.Reedwing;
            // Looking up in response to the viewer is local. A real disturbance
            // or threat still interrupts rest, including a fresh mining strike.
            BlockPosition visitor = default;
            bool startled = !(roost && a.action == NpcAction.Rest && perch) &&
                Visitor(a.Feet, 4, true, out visitor);
            if (!startled) startled = StartledByNoise(a, out visitor);
            bool bask = a.kind == K.SiltbackTerrapin && WorldConstants.IsDay(phase) && !Wet && !startled;
            int period = a.kind switch
            {
                K.QuartzwingMoth or K.SiltbackTerrapin => 20,
                K.Duskfin or K.KelpbackRay => 12,
                K.SaltfanShrimp when !startled => 16,
                K.LanternSwift or K.GlassMinnow => 6,
                _ => 8
            };
            if ((land && perch && (!roost || QuietSite(a.Feet) && (environment.LightAt(a.Feet) <= 5 || now < a.memoryUntil)) ||
                 bask && nav.Walkable(a.Feet)) && !startled)
            {
                a.action = NpcAction.Rest;
                a.nextMove = now + 24;
                return;
            }

            int fx = 0, fy = 0, fz = 0, peers = 0;
            foreach (var other in actors)
            {
                if (other == a || other.kind != a.kind) continue;
                int distance = Distance2(a.Feet, other.Feet);
                if (distance > 36 || !nav.Clear(a.Feet, other.Feet)) continue;
                int weight = distance <= 1 ? -4 : 1;
                fx += weight * (other.x - a.x) + HeadingX[other.facing];
                fy += weight * (other.y - a.y);
                fz += weight * (other.z - a.z) + HeadingZ[other.facing];
                peers++;
            }
            uint pick = Roll(1880, a.id);
            int bestScore = int.MinValue;
            var best = a.Feet;
            int options = flying ? 10 : 6;
            for (int t = 0; t < options; t++)
            {
                int side = (t + (int)(pick % options)) % options;
                BlockPosition q;
                if (side < 6)
                {
                    if (!nav.Neighbor(a.Feet, side, motion, out q)) continue;
                }
                else
                {
                    // Forty-five degree turns are safe only if the whole
                    // swept corner is clear of branches and other actors.
                    int x = (side & 1) != 0 ? 1 : -1;
                    int z = (side & 2) != 0 ? 1 : -1;
                    q = Offset(a.Feet, x, 0, z);
                    if (!FreeAir(q) || !FreeAir(Offset(a.Feet, x, 0, 0)) ||
                        !FreeAir(Offset(a.Feet, 0, 0, z))) continue;
                }
                if (occupied.Contains(q)) continue;
                int dx = q.X - a.x, dy = q.Y - a.y, dz = q.Z - a.z;
                int radius = Distance2(a.Home, q);
                int score = (int)(Roll(1890 + t, a.id) % 5) - Math.Max(0, radius - (flying ? 64 : 18));
                score += 2 * (dx * HeadingX[a.facing] + dz * HeadingZ[a.facing]);
                if (peers > 0) score += (dx * fx + dy * fy + dz * fz) * 3 / peers;
                if (startled) score += 3 * (Distance2(q, visitor) - Distance2(a.Feet, visitor));
                if (flying)
                {
                    if (Visitor(q, 2, false, out _)) continue;
                    if (!land && dy == 0)
                    {
                        int turn = Math.Abs(Facing(a.Feet, q) - a.facing);
                        score -= 3 * Math.Min(turn, 8 - turn);
                        if (dx != 0 && dz != 0) score -= 2;
                    }
                    if (land)
                    {
                        bool supported = SolidBelow(q) || a.kind == K.Reedwing && ReedPerch(q);
                        if (roost && supported)
                        {
                            if (!QuietSite(q)) continue;
                            score += 46 - environment.LightAt(q) * 5;
                        }
                        else score += supported ? 40 : -16 * dy;
                        if (a.kind == K.Reedwing && ReedPerch(q)) score += 50;
                        if (a.kind == K.Snowkite && RoofNear(q)) score += 9;
                        if (a.kind == K.QuartzwingMoth) score -= LightAt(q) * 2;
                    }
                    else
                    {
                        // Tangent to the home circle, with vertical correction.
                        score += Math.Clamp((a.x - a.homeX) * dz - (a.z - a.homeZ) * dx, -4, 4);
                        score -= Math.Abs(q.Y - a.homeY) * 4;
                        if (a.kind == K.Reedwing)
                            score += At(world, Up(q, -1)) != B.Freshwater ? -22 : HasBed(Up(q, -2)) ? 9 : 0;
                        if (a.kind == K.QuartzwingMoth) score -= Math.Abs(LightAt(q) - 6) * 3;
                        if (a.kind == K.LanternSwift)
                        {
                            if (q.Y < a.homeY - 2) continue;
                            score += Math.Min(10, LightAt(q)) * 2;
                        }
                    }
                }
                else
                {
                    var floor = Up(q, -1);
                    score += a.kind switch
                    {
                        K.SiltbackTerrapin when nav.Walkable(q) => bask ? 32 : -30,
                        K.SiltbackTerrapin => HasCover(floor, GardenKind.SiltFan) ? 12 : 2 * dy,
                        K.GlassMinnow when startled || LightAt(q) < 6 => -13 * dy,
                        K.GlassMinnow => At(world, floor) == B.PaleSand ? 8 : 0,
                        K.Duskfin => -LightAt(q) * 3 - (LightAt(a.Feet) > 7 ? 10 * dy : 0),
                        K.SaltfanShrimp => (At(world, floor) == B.ShellgritBed ? 12 : 0) -
                            (startled ? 12 : 3) * radius,
                        K.Ribbonfin when startled => -14 * dy,
                        K.Ribbonfin => (HasCover(floor, GardenKind.BrookRibbon) ? 9 : 1) + Math.Min(9, LightAt(q)),
                        K.KelpbackRay => HasCover(Up(q, -2), GardenKind.TideKelp) ? 7 : -Math.Abs(q.Y - a.homeY),
                        _ => 0
                    };
                }
                if (score <= bestScore) continue;
                best = q;
                bestScore = score;
            }
            if (best != a.Feet)
            {
                if (flying && best.X != a.x && best.Z != a.z)
                    period = (int)Math.Round(period * 1.414 / Period) * Period;
                if (roost && perch && !startled && environment.LightAt(best) >= environment.LightAt(a.Feet) && QuietSite(a.Feet))
                {
                    // No better option. Settle for a while instead of pacing
                    // between two equally bright eaves.
                    a.memoryUntil = now + 160;
                    a.action = NpcAction.Rest;
                    a.nextMove = now + 24;
                    return;
                }
                StepTo(a, best, startled ? NpcAction.Retreat : NpcAction.Walk, period);
            }
            else
            {
                a.action = NpcAction.Idle;
                a.nextMove = now + period;
            }
        }

        bool FreeAir(BlockPosition p) => !occupied.Contains(p) && nav.Passable(p, NpcMotion.Fly);

        static readonly int[] HeadingX = { 0, 1, 1, 1, 0, -1, -1, -1 };
        static readonly int[] HeadingZ = { 1, 1, 0, -1, -1, -1, 0, 1 };

        bool SolidBelow(BlockPosition p) =>
            B.Default.TryGet(At(world, Up(p, -1)), out var b) && b.HasGroundCollider;

        bool ReedPerch(BlockPosition p) =>
            At(world, p) == B.Reedgrass || At(world, p) == B.SaltReed ||
            At(world, Up(p, -1)) == B.Freshwater && HasBed(Up(p, -2));

        bool Forage(NpcActor a)
        {
            K kind = a.kind;
            if (kind is K.Tuftback or K.Chimehorn or K.Sailbill) return false;
            bool disturbed = Visitor(a.Feet, kind == K.MossbackHare ? 6 : 4, kind == K.MossbackHare, out var close);
            if (disturbed)
            {
                if (kind == K.GloamSnail || kind == K.MossbackHare && a.memoryUntil <= now)
                {
                    a.action = kind == K.GloamSnail ? NpcAction.Cower : NpcAction.Watch;
                    a.nextMove = now + (kind == K.GloamSnail ? 36 : 12);
                    a.memoryUntil = now + 52;
                    a.lastSeen = close;
                    return true;
                }
                if (kind is K.Siftfoot or K.MossbackHare or K.Brambleback)
                {
                    if (!Move(a, Offset(a.Feet, Math.Sign(a.x - close.X) * 4, 0, Math.Sign(a.z - close.Z) * 4),
                        NpcAction.Retreat, kind == K.MossbackHare ? 4 : 10)) a.action = NpcAction.Cower;
                    return true;
                }
            }
            if (kind == K.GloamSnail)
            {
                if (!Wet && LightAt(a.Feet) > 6 || !Move(a, a.Home, NpcAction.Graze, 32))
                {
                    a.action = Wet ? NpcAction.Graze : NpcAction.Rest;
                    a.nextMove = now + 44;
                }
                return true;
            }
            if (kind == K.Frostpad)
            {
                // Only the trailing member closes a gap. Both would otherwise trade
                // places or spend every decision following one another.
                foreach (var mate in actors)
                    if (mate.kind == K.Frostpad && mate.id < a.id && Distance2(mate.Home, a.Home) <= 4 &&
                        Distance2(mate.Feet, a.Feet) > 9 && Move(a, mate.Feet, NpcAction.Follow, 10)) return true;
            }
            bool denTime = kind switch
            {
                K.MossbackHare or K.Brambleback => !Morning,
                _ => false
            };
            if (denTime)
            {
                if (a.Feet != a.Home && !occupied.Contains(a.Home) && Move(a, a.Home, NpcAction.Walk, 14)) return true;
                a.action = NpcAction.Rest;
                a.nextMove = now + 32;
                return true;
            }
            if (kind == K.IroncrestIbex)
            {
                for (int i = 0; i < 4; i++)
                {
                    int side = 2 * ((i + (int)(Roll(1852, a.id) % 4)) % 4);
                    if (!nav.Step(a.Feet, HeadingX[side], HeadingZ[side], out var q) || q.Y >= a.y ||
                        occupied.Contains(q) || Distance2(q, a.Home) > 64) continue;
                    if (a.intent != q)
                    {
                        a.intent = q;
                        a.action = NpcAction.Watch;
                        a.facing = (byte)side;
                        a.nextMove = now + 20;
                    }
                    else return StepTo(a, q, NpcAction.Guide, 14);
                    return true;
                }
            }
            if (kind is not (K.Brambleback or K.Frostpad or K.MossbackHare or K.Sunpelt)) return false;
            bool shelter = kind == K.Frostpad && Storm || kind == K.Sunpelt && !Twilight;
            for (int r = 0; r <= 3; r++)
            for (int i = 0; i < 8; i++)
            {
                var near = Offset(a.Feet, r * HeadingX[i], 0, r * HeadingZ[i]);
                if (!world.Contains(near)) continue;
                var block = world.GetBlock(near);
                bool interesting = kind switch
                {
                    K.MossbackHare => FarmingService.IsBerrybushStage(block),
                    K.Brambleback => block == B.WindrootShrub || At(world, Up(near, -1)) == B.Claybed,
                    K.Frostpad when shelter => block == B.Graystone || block == B.WarmGranite,
                    K.Frostpad => block == B.FrostFern || block == B.SnowLichen,
                    _ => nav.Walkable(near) && (shelter ? LightAt(near) < 8 : nav.Shore(near, B.Freshwater))
                };
                if (!interesting || !nav.Clear(a.Feet, near)) continue;
                if (r > 1)
                {
                    if (Move(a, near, NpcAction.Guide, 12)) return true;
                    continue;
                }
                a.action = shelter ? NpcAction.Rest : kind == K.Brambleback ? NpcAction.Dig : NpcAction.Graze;
                a.nextMove = now + 36;
                a.facing = (byte)Facing(a.Feet, near, a.facing);
                return true;
            }
            if (shelter) { a.action = NpcAction.Rest; a.nextMove = now + 44; }
            return shelter;
        }
    }
}
