#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.UI;
using Blockiverse.Voxel;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR;

namespace Blockiverse.Tests.PlayMode
{
    // A probe that quietly does nothing, or leaves its last look behind, wastes a headset session.
    public sealed class ReviewRouteProbePlayModeTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
        static readonly Regex Line = new(@"map (?<look>\S+) terrain renderers (?<n>\d+) draws (?<draws>\d+) triangles (?<tris>\d+) .*eye target (?<eye>.*)$");

        [UnityTest]
        public IEnumerator StageProfileSeesTheTerrainWork()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            var renderer = Object.FindAnyObjectByType<CreativeWorldManager>().GetComponent<BlockiverseWorldPresentation>().Renderer;
            var type = typeof(BlockiverseReviewRoute).GetNestedType("StageRecorders", BindingFlags.NonPublic);
            var stages = System.Activator.CreateInstance(type);
            var extra = new float[((string[])type.GetField("Extra").GetValue(null)).Length];
            string path = System.IO.Path.Combine(Application.temporaryCachePath, "stages.csv");
            System.IO.File.Delete(path);
            try
            {
                type.GetMethod("Begin").Invoke(stages, null);
                int rebuilt = renderer.RebuiltChunks;
                for (int i = 0; i < 20; i++)
                {
                    if (i == 10) renderer.RebuildAll();
                    yield return null;
                    type.GetMethod("Row").Invoke(stages, new object[] { extra });
                }
                Assert.That(renderer.RebuiltChunks, Is.GreaterThan(rebuilt), "The world is meshed again.");
                type.GetMethod("Write").Invoke(stages, new object[] { path, "test" });
            }
            finally { ((System.IDisposable)stages).Dispose(); }
            var lines = System.IO.File.ReadAllLines(path);
            Assert.That(lines, Has.Length.EqualTo(21));
            var names = lines[0].Split(',');
            foreach (string name in new[] { "Blockiverse.VoxelWorldRenderer.RebuildChunk", "Blockiverse.ChunkMeshBuilder.Build", "PlayerLoop" })
            {
                int column = System.Array.IndexOf(names, name);
                Assert.That(lines.Skip(1).Sum(l => float.Parse(l.Split(',')[column], System.Globalization.CultureInfo.InvariantCulture)),
                    Is.GreaterThan(0), name);
            }
        }

        [UnityTest]
        public IEnumerator EveryProbeLookChangesThePictureAndPutsItBack()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            var world = Object.FindAnyObjectByType<CreativeWorldManager>();
            var rig = GameObject.Find(BlockiverseProject.XrRigRootName).GetComponent<XROrigin>();
            var renderer = world.GetComponent<BlockiverseWorldPresentation>().Renderer;
            float limit = Time.realtimeSinceStartup + 90;
            while (renderer.PendingVisualRebuildCount > 0 && Time.realtimeSinceStartup < limit) yield return null;
            // Batch mode displays nothing, so Unity does not announce a render by itself. This proves the
            // Boot scene's terrain listens for it and hides chunks from the real head camera.
            typeof(Application).GetMethod("InvokeOnBeforeRender", Private).Invoke(null, null);
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            limit = Time.realtimeSinceStartup + 10;
            while (displays.Count > 0 && !displays.Exists(d => d.running) && Time.realtimeSinceStartup < limit) yield return null;
            var display = displays.Find(d => d.running);

            var route = new GameObject("Probe").AddComponent<BlockiverseReviewRoute>();
            Set("world", world);
            Set("origin", rig);
            Set("display", display);
            Set("farBlocks", 24f);

            var seen = new Dictionary<string, Match>();
            void Read(string text, string stack, LogType type)
            {
                var m = Line.Match(text);
                if (m.Success) seen[m.Groups["look"].Value] = m;
            }
            Application.logMessageReceived += Read;
            var before = State();
            try
            {
                foreach (string look in (string[])typeof(BlockiverseReviewRoute).GetField("Looks", Private).GetValue(null))
                {
                    Call("Look", look);
                    for (int i = 0; i < 30; i++) yield return null;
                    Call("Census", look);
                    Call("Restore");
                    Assert.That(State(), Is.EqualTo(before), look + " left something changed.");
                }
            }
            finally
            {
                Application.logMessageReceived -= Read;
                Object.Destroy(route.gameObject);
            }
            foreach (var m in seen.Values) TestContext.WriteLine(m.Value);
            Assert.That(Count("shipped-again", "tris"), Is.EqualTo(Count("shipped", "tris")));
            Assert.That(Count("everything", "tris"), Is.GreaterThan(Count("shipped", "tris")), "Hidden chunks have to come back.");
            Assert.That(Count("full-detail", "tris"), Is.GreaterThanOrEqualTo(Count("shipped", "tris")));
            Assert.That(Count("far-no-plants", "tris"), Is.LessThan(Count("shipped", "tris")));
            Assert.That(Count("far-none", "tris"), Is.LessThan(Count("far-no-plants", "tris")));
            // A batch run draws no eye images, even with a simulated headset. The headset's own log shows this one.
            if (seen["shipped"].Groups["eye"].Value == "none")
            {
                TestContext.WriteLine("No eye image in this run, so small-view was not checked.");
                yield break;
            }
            Assert.That(seen["small-view"].Groups["eye"].Value, Is.Not.EqualTo(seen["shipped"].Groups["eye"].Value), "Fewer pixels were not drawn.");

            int Count(string look, string field) => int.Parse(seen[look].Groups[field].Value);
            void Set(string field, object value) => typeof(BlockiverseReviewRoute).GetField(field, Private).SetValue(route, value);
            void Call(string method, params object[] args) => typeof(BlockiverseReviewRoute).GetMethod(method, Private).Invoke(route, args);
            string[] State() => Object.FindObjectsByType<VoxelChunkTarget>(FindObjectsInactive.Exclude)
                .SelectMany(t => t.GetComponentsInChildren<MeshRenderer>())
                .Select(r => r.transform.parent.name + r.name + r.forceRenderingOff + r.shadowCastingMode + string.Join(",", r.sharedMaterials.Select(m => m.GetEntityId().ToString())))
                .OrderBy(s => s).ToArray();
        }
    }
}
#endif
