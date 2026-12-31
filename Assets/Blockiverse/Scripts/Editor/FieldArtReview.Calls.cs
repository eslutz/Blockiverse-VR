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
            html.WriteLine(@"<!doctype html><html lang=en><meta charset=utf-8><meta name=viewport content='width=device-width, initial-scale=1'><title>Village Calls · Wildlife</title>
<style>*{box-sizing:border-box}body{max-width:1320px;background:#15272a;color:#fcf6e6;font:16px system-ui;margin:auto;padding:2rem 4%}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(304px,100%),1fr));gap:1rem}
article{background:#233e40;border-radius:14px;padding:1rem;min-width:0}div{width:224px;height:224px;margin:auto}
small{color:#a5d7c7;letter-spacing:.14em;font-weight:600}h1{font:600 2.5rem Georgia,serif;margin:.4rem 0}
p{color:#c4dad3;margin:.5rem 0 1.6rem}nav{display:flex;gap:6px;margin:12px 0}
button{flex:1;border-radius:9px;border:1px solid #547775;color:inherit;font:inherit;background:#2c4b4d;padding:9px 0;cursor:pointer}
button:hover{background:#416668}button[aria-pressed=true]{background:#b8e5c7;color:#173a32}
button:focus-visible{outline:3px solid #f7cd84}audio{width:100%;height:42px}h2{font-size:1rem;margin:.2rem 0 .6rem}</style>
<small>BLOCKIVERSE VR &nbsp; / &nbsp; VILLAGE CALLS</small><h1>Wildlife</h1>
<p>Choose a number to hear a take with its animation. Each set plays in shuffled order. Birds share soft wingbeats. Frostpad takes 4, 6 and 7 are howls. The hostile calls are separate from attack warnings.</p><main>");
            const int fps = 15, side = 224;
            var habitat = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var cell = new BlockPosition(4, 3, 4);
            void Card(NpcKind kind, AmbientGesture gesture, NpcAction action = NpcAction.Idle)
            {
                var label = NpcCatalog.Get(kind).Name + " · " + (kind.Hostile() ? "Hostile call" : gesture.ToString());
                html.WriteLine($"<article><h2>{label}</h2><div></div><nav aria-label='{label} takes'>");
                for (int take = 0; take < NpcAmbientCalls.TakeCount(kind, gesture); take++)
                    Take(kind, gesture, take, action);
                html.WriteLine("</nav><audio controls preload=none></audio></article>");
            }
            void Take(NpcKind kind, AmbientGesture gesture, int take, NpcAction action)
            {
                var call = bank.Get(kind, 0, gesture, take);
                int frames = Mathf.CeilToInt(call.samples * fps / 24000f);
                booth.Format(side, side, frames);
                booth.Select(kind);
                booth.sequenceSpan = 0;
                booth.rig.SetLight(1);
                var height = NpcCatalog.Get(kind).Height;
                bool animal = NpcAmbientCalls.Enabled(kind);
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
                html.WriteLine($"<button data-sheet='{sheet}.png' data-frames={frames} " +
                    $"data-wav='{call.key}.wav' title='{call.performance ?? gesture.ToString()}' aria-label='Take {take+1}'>{take+1}</button>");
            }
            foreach (NpcKind kind in Cast)
            {
                if (!NpcAmbientCalls.Enabled(kind)) continue;
                Card(kind, NpcAmbientCalls.AnimalGesture(kind));
                if (NpcAmbientCalls.HasFlap(kind)) Card(kind, AmbientGesture.Flap);
            }
            Card(NpcKind.SiltbackTerrapin, AmbientGesture.Huff, NpcAction.Rest);
            // Resting is silent. Show two views with actual ground contact.
            booth.Select(NpcKind.Tuftback);
            booth.rig.SetLight(1);
            booth.rig.Pose(NpcKind.Tuftback, NpcAction.Rest, 4, 3, false);
            float h = NpcCatalog.Get(NpcKind.Tuftback).Height;
            foreach (int yaw in new[] { 90, 38 })
            {
                booth.Format(336, 224, 1);
                booth.DrawPose(0, NpcKind.Tuftback, yaw, Vector3.up * h * .36f, h * 1.35f, 6);
                string name = "tuftback-rest-" + yaw;
                booth.Save(Path.Combine("VillageCalls", name));
                html.WriteLine($"<article class='rest'><h2>Tuftback · Resting</h2><img alt='Resting Tuftback' style='width:100%' src='{name}.png'></article>");
            }
            html.WriteLine("</main><script>const fps=" + fps + ",side=" + side + @";
const sounds = document.querySelectorAll('audio');
for(const a of sounds) {
  const card=a.closest('article'),strip=card.querySelector('div'),buttons=card.querySelectorAll('button');
  let frames=0, tick=0;
  const pose=()=>strip.style.backgroundPositionX=-side*Math.min(frames-1,Math.floor(a.currentTime*fps))+'px';
  function choose(b){
    a.pause();cancelAnimationFrame(tick);a.src=b.dataset.wav;frames=Number(b.dataset.frames);
    strip.style.backgroundImage='url('+b.dataset.sheet+')';pose();
    for(const item of buttons)item.setAttribute('aria-pressed',item===b);
  }
  for(const b of buttons)b.onclick=()=>{choose(b);a.play()};
  choose(buttons[0]);
  const draw=()=>{pose();if(!a.paused)tick=requestAnimationFrame(draw)};
  a.onseeked=pose; a.onplay=()=>{for(const b of sounds)if(a!==b)b.pause();cancelAnimationFrame(tick);draw()};
}</script></html>");
        }
    }
}
