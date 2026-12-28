using System.IO;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using UnityEditor;
using UnityEngine;

namespace Blockiverse.Editor
{
    public sealed partial class FieldArtReview
    {
        // Offline, no game, save, microphone, or network. Open the resulting
        // local HTML file to see each production pose against the WAV clock.
        [MenuItem("Blockiverse/Review/Village calls")]
        public static void Calls()
        {
            using var booth = new FieldArtReview();
            var bank = new NpcAmbientCalls();
            string directory = Path.Combine(Folder, "VillageCalls");
            Directory.CreateDirectory(directory);
            using var html = File.CreateText(Path.Combine(directory, "index.html"));
            html.WriteLine(@"<!doctype html><meta charset=utf-8><title>Village calls</title>
<style>body{background:#172427;color:#fcf6e6;font:16px system-ui;margin:3rem}
main{display:grid;grid-template-columns:repeat(auto-fill, minmax(300px,1fr));gap:1rem}
article{background:#243538;border-radius:14px;padding:1rem}div{width:224px;height:224px;margin:auto}
audio{width:100%}h2{font-size:1rem}</style><h1>Village calls</h1>
<p>Press play to review the calls, wingbeats, swimming strokes and resting sounds.</p><main>");
            const int fps = 15, side = 224;
            var habitat = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var cell = new BlockPosition(4, 3, 4);
            void Card(NpcKind kind, AmbientGesture gesture, int take, NpcAction action = NpcAction.Idle)
            {
                var call = bank.Get(kind, 0, gesture, take);
                int frames = Mathf.CeilToInt(call.samples * fps / 24000f);
                booth.Format(side, side, frames);
                booth.Select(kind);
                booth.sequenceSpan = 0;
                booth.rig.SetLight(1);
                var height = NpcCatalog.Get(kind).Height;
                bool animal = kind.Animal();
                bool moving = NpcAmbientCalls.FollowsMotion(gesture);
                if (moving) action = kind == NpcKind.Sailbill ? NpcAction.Retreat : NpcAction.Walk;
                if (animal)
                {
                    var water = kind.Motion() is NpcMotion.Brine or NpcMotion.Ray ? BlockRegistry.Brine : BlockRegistry.Freshwater;
                    habitat.SetBlock(cell, gesture == AmbientGesture.Swim ? water : BlockRegistry.Air, false);
                    booth.rig.UpdateView(new NpcView(1, kind, cell, action, 0, 0, 1, 0), 0, habitat);
                }
                // Start playback on the same wing or swimming stroke as the runtime,
                // including birds that glide through part of their flight cycle.
                float start = 3;
                if (moving)
                {
                    for (int step = 0; step < 360; step++)
                    {
                        start = step / 60f;
                        booth.rig.Pose(kind, action, start, 2, true);
                        if (booth.rig.StrokeStarted && booth.rig.MotionSound == gesture) break;
                        if (step == 359) throw new System.InvalidOperationException("Missing stroke for " + call.key);
                    }
                }
                for (int frame = 0; frame < frames; frame++)
                {
                    float time = frame / (float)fps;
                    booth.rig.Pose(kind, action, start + time, 2 + time, moving);
                    booth.rig.PerformCall(kind, gesture, call, frame * 24000 / fps);
                    var center = Vector3.up * height * (animal ? .55f : .8f);
                    booth.DrawPose(frame, kind, animal ? 45 : 19, center, height * (animal ? 1.6f : .62f), 4);
                }
                string sheet = gesture == AmbientGesture.Flap ? NpcCatalog.Get(kind).Id + "_" + call.key : call.key;
                booth.Save(Path.Combine("VillageCalls", sheet));
                File.Copy($"Assets/Blockiverse/Audio/Resources/{call.Path}.wav",
                    Path.Combine(directory, call.key + ".wav"), true);
                float pitch = animal ? 1 : NpcSoundscape.Pitch(kind, 0);
                string rate = pitch.ToString(System.Globalization.CultureInfo.InvariantCulture);
                html.WriteLine($"<article><h2>{NpcCatalog.Get(kind).Name} · {gesture}</h2>" +
                    $"<div style='background-image:url({sheet}.png)'></div><audio controls preload=none " +
                    $"data-frames={frames} data-rate={rate} src='{call.key}.wav'></audio></article>");
            }
            for (var g = AmbientGesture.Ponder; g <= AmbientGesture.Grunt; g++)
                Card((NpcKind)((int)g - 1), g, (int)g % 3, g == AmbientGesture.Snore ? NpcAction.Sleep : NpcAction.Idle);
            foreach (NpcKind kind in Cast)
            {
                if (!kind.Animal()) continue;
                Card(kind, NpcAmbientCalls.AnimalGesture(kind), (int)kind % 3);
                if (NpcAmbientCalls.HasFlap(kind)) Card(kind, AmbientGesture.Flap, (int)kind % 3);
            }
            Card(NpcKind.SiltbackTerrapin, AmbientGesture.Huff, 0, NpcAction.Rest);
            Card(NpcKind.Tuftback, AmbientGesture.Breathe, 1, NpcAction.Rest);
            html.WriteLine("</main><script>const fps=" + fps + ",side=" + side + @";
const sounds = document.querySelectorAll('audio');
for(const a of sounds) {
  a.preservesPitch=false; a.playbackRate=Number(a.dataset.rate);
  const pose=()=>a.previousElementSibling.style.backgroundPositionX=
    -side*Math.min(a.dataset.frames-1,Math.floor(a.currentTime*fps))+'px';
  const draw=()=>{pose(); if(!a.paused)requestAnimationFrame(draw)};
  a.onseeked=pose; a.onplay=()=>{for(const b of sounds)if(a!==b)b.pause();draw()};
}</script>");
        }
    }
}
