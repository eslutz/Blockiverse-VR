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
        public IEnumerator EveryProbeLookChangesThePictureAndPutsItBack()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            var world = Object.FindAnyObjectByType<CreativeWorldManager>();
            var rig = GameObject.Find(BlockiverseProject.XrRigRootName).GetComponent<XROrigin>();
            var renderer = world.GetComponent<BlockiverseWorldPresentation>().Renderer;
            float limit = Time.realtimeSinceStartup + 90;
            while (renderer.PendingVisualRebuildCount > 0 && Time.realtimeSinceStartup < limit) yield return null;
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            limit = Time.realtimeSinceStartup + 10;
            while (displays.Count > 0 && !displays.Exists(d => d.running) && Time.realtimeSinceStartup < limit) yield return null;
            var display = displays.Find(d => d.running);

            var route = new GameObject("Probe").AddComponent<BlockiverseReviewRoute>();
            Set("world", world);
            Set("origin", rig);
            Set("display", display);
            var sight = new ChunkSightlines(world.World.Bounds.Height, world.World.ChunkSize);
            for (int y = 0; y < world.World.Bounds.Height / 16; y++)
            for (int z = 0; z < world.World.Bounds.Depth / 16; z++)
            for (int x = 0; x < world.World.Bounds.Width / 16; x++)
            {
                var chunk = new ChunkCoordinate(x, y, z);
                sight.Set(chunk, sight.Openings(world.World, BlockRegistry.Default, chunk));
            }
            Set("sight", sight);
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
            Assert.That(Count("reached", "tris"), Is.LessThan(Count("shipped", "tris")));
            foreach (string look in new[] { "far-none", "far-no-leaves", "far-no-water", "far-no-wet" })
                Assert.That(Count(look, "tris"), Is.LessThan(Count("shipped", "tris")), look);
            Assert.That(Count("far-none", "tris"), Is.LessThanOrEqualTo(Count("reached-far-dry", "tris")));
            Assert.That(Count("reached-far-dry", "tris"), Is.LessThanOrEqualTo(Count("reached", "tris")));
            if (display == null) yield break;
            Assert.That(seen["small"].Groups["eye"].Value != seen["shipped"].Groups["eye"].Value ||
                seen["small-view"].Groups["eye"].Value != seen["shipped"].Groups["eye"].Value, Is.True,
                "Neither way of asking for fewer pixels took effect.");

            int Count(string look, string field) => int.Parse(seen[look].Groups[field].Value);
            void Set(string field, object value) => typeof(BlockiverseReviewRoute).GetField(field, Private).SetValue(route, value);
            void Call(string method, params object[] args) => typeof(BlockiverseReviewRoute).GetMethod(method, Private).Invoke(route, args);
            string[] State() => Object.FindObjectsByType<VoxelChunkTarget>(FindObjectsInactive.Exclude)
                .SelectMany(t => t.GetComponentsInChildren<MeshRenderer>())
                .Select(r => r.transform.parent.name + r.name + r.forceRenderingOff + string.Join(",", r.sharedMaterials.Select(m => m.GetEntityId().ToString())))
                .OrderBy(s => s).ToArray();
        }
    }
}
#endif
