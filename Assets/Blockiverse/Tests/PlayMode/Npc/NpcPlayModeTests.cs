using System.Collections;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.Profiling;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class NpcPlayModeTests : BootScenePlayModeFixture
    {
        static T Find<T>() where T : Object => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        static void Click(VisualElement root, string label)
        {
            var button = root.Query<Button>().ToList().FirstOrDefault(b => b.text == label);
            Assert.That(button, Is.Not.Null, label);
            using var evt = ClickEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }

        [UnityTest]
        public IEnumerator NewSurvivalWorldSupportsAConversationAnErrandAndAPausedTrade()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var world = Find<CreativeWorldManager>();
            var sync = Find<MultiplayerSurvivalSync>();
            var rig = Find<BlockiverseInputRig>();
            var origin = rig.GetComponent<XROrigin>();
            var comfort = Find<BlockiverseComfortSettings>();
            var journal = Find<NpcJournalController>();
            Assert.That(journal, Is.Not.Null);
            bool dark = comfort.DarkJournal;
            bool enabled = rig.CharacterController.enabled;
            try
            {
                menu.ShowTitleScreen();
                menu.DispatchAction(MenuActions.TitleNewWorld);
                yield return null;
                var create = Find<NewWorldScreenController>().Root;
                create.Q<TextField>("bv-name-field").value = "Field walk";
                create.Q<TextField>("bv-seed-field").value = "6401";
                menu.DispatchAction(MenuActions.NewWorldCreate);
                double deadline = Time.realtimeSinceStartupAsDouble + 60;
                while ((!BlockiverseRuntimeState.AllowWorldInput || rig.LocomotionSuppressed) &&
                       Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
                Assert.That(world.GameMode, Is.EqualTo(WorldGameMode.Survival));
                Assert.That(world.Sites, Is.Not.Null);
                Assert.That(world.Sites.TryFind(WorldSites.Shelter, out var camp), Is.True);
                Assert.That(Find<VoxelWorldRenderer>().EmitterIndex, Is.SameAs(world.Emitters));
                var transition = rig.GetComponent<BlockiverseComfortTransition>();
                while (transition != null && transition.IsTransitioning &&
                       Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                rig.CharacterController.enabled = false;
                origin.MoveCameraToWorldLocation(new Vector3(camp.X + .5f, camp.Y + 1.6f, camp.Z + .5f));
                BlockiverseRigPlacement.NotifyRelocation(rig.transform);
                deadline = Time.realtimeSinceStartupAsDouble + 8;
                while ((!sync.VisibleNpcs.Any(n => n.Kind == NpcKind.Nell) || Find<NpcWorldPresenter>().VisibleCount == 0) &&
                       Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                var nell = sync.VisibleNpcs.FirstOrDefault(n => n.Kind == NpcKind.Nell);
                Assert.That(nell.Id, Is.Positive, "The host should publish a nearby wickkeeper.");
                Assert.That(Find<NpcWorldPresenter>().VisibleCount, Is.Positive);
                Assert.That(sync.LocalInventory.TryAddAll(new ItemStack(ItemId.ResinKnot, 1)), Is.True);
                int wicks = sync.LocalInventory.CountOf(ItemId.Glowwick);
                comfort.DarkJournal = false;
                sync.InspectNpc(nell.Id);
                yield return null;
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.PeopleScreen), Is.True);
                Assert.That(journal.AcceptsInput, Is.True);
                Assert.That(sync.Journal.Knows(NpcKind.Nell), Is.True);
                Assert.That(sync.Journal.trust[0], Is.EqualTo(1), "One visit should start one conversation.");
                Assert.That(journal.Root.Q<Label>("bv-npc-heading").text, Does.Contain("Nell Alder"));
                Assert.That(journal.Root.Q<Image>("bv-npc-art").image, Is.Not.Null);
                FieldJournalPlayModeTests.CapturePanel("NPC-01-Nell", journal);
                var notes = journal.Root.Q<ScrollView>("bv-npc-notes");
                Click(journal.Root, "↓");
                yield return null;
                Assert.That(notes.scrollOffset.y, Is.GreaterThan(20f));
                Click(journal.Root, "↑");
                yield return null;
                Assert.That(notes.scrollOffset.y, Is.LessThan(2f));
                Click(journal.Root, "Accept task");
                yield return null;
                Assert.That(sync.Journal.Started(NpcQuest.Sundown), Is.True);
                Click(journal.Root, NpcSimulation.Offer(NpcKind.Nell));
                yield return null;
                Assert.That(sync.LocalInventory.CountOf(ItemId.Glowwick), Is.EqualTo(wicks + 3));
                Click(journal.Root, "Tasks");
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-body").text, Does.Contain("gold diamond"));
                FieldJournalPlayModeTests.CapturePanel("NPC-02-Tasks", journal);
                Click(journal.Root, "Close");
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
                comfort.DarkJournal = true;
                rig.ScreensPressed.Invoke();
                yield return null;
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayScreensScreen), Is.True);
                var screens = Find<GameplayScreensScreenController>();
                FieldJournalPlayModeTests.CapturePanel("NPC-05-Screens", screens);
                screens.PressAction(MenuActions.ScreensOpenPeople);
                yield return null;
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.PeopleScreen), Is.True);
                Click(journal.Root, "Caretakers");
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q("bv-npc-actions").childCount, Is.Zero);
                Assert.That(journal.Root.Q<Image>("bv-npc-art").image, Is.Not.Null);
                FieldJournalPlayModeTests.CapturePanel("NPC-03-Caretakers", journal);
                Click(journal.Root, "Gear");
                yield return null;
                yield return null;
                FieldJournalPlayModeTests.CapturePanel("NPC-04-Gear", journal);
                menu.ClosePeopleScreen();
                yield return null;

                var clock = world.WorldTimeClock;
                clock.SetNormalizedTime(.78f);
                foreach (var i in Enumerable.Range(0, NpcSimulation.LightPathCount))
                {
                    var marker = NpcSimulation.Marker(camp, NpcQuest.Sundown, i);
                    Assert.That(NpcSimulation.MarkerLit(world.World, marker), Is.False);
                    world.World.SetBlock(marker, BlockRegistry.Glowwick);
                    Assert.That(NpcSimulation.MarkerLit(world.World, marker), Is.True);
                }
                clock.RestoreElapsedTicks(clock.TotalElapsedTicks + NpcSimulation.Period);
                yield return null;
                yield return null;
                Assert.That(sync.Journal.Achieved(NpcQuest.Sundown), Is.True);
                sync.InspectNpc(nell.Id);
                yield return null;
                yield return null;
                Click(journal.Root, "Story");
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-body").text, Does.StartWith("Return to Nell Alder."));
                Click(journal.Root, "Turn in");
                yield return null;
                Assert.That(sync.Journal.Done(NpcQuest.Sundown), Is.True);
                menu.ClosePeopleScreen();
                yield return null;
                Assert.That(sync.LocalInventory.CountOf(ItemId.Glowwick), Is.EqualTo(wicks + 9));

                // Sample far above generated structures so the same cell covers
                // moonlight, a wet wick, a wall, a waterproof lamp and open day.
                var probe = new BlockPosition(camp.X, world.World.Bounds.Height - 6, camp.Z);
                var lamp = NpcNavigation.Offset(probe, 2, 0, 0);
                var above = NpcNavigation.Offset(lamp, 0, 1, 0);
                var wall = NpcNavigation.Offset(probe, 1, 0, 0);
                Assert.That(world.LightAt(probe), Is.LessThanOrEqualTo(NpcCatalog.Dark));
                world.World.SetBlock(lamp, BlockRegistry.Glowwick);
                Assert.That(world.LightAt(probe), Is.GreaterThanOrEqualTo(NpcCatalog.Repel));
                world.World.SetBlock(above, BlockRegistry.Freshwater);
                Assert.That(world.LightAt(probe), Is.LessThanOrEqualTo(NpcCatalog.Dark));
                world.World.SetBlock(lamp, BlockRegistry.LumenLamp);
                Assert.That(world.LightAt(probe), Is.GreaterThanOrEqualTo(NpcCatalog.Repel));
                world.World.SetBlock(wall, BlockRegistry.Graystone);
                Assert.That(world.LightAt(probe), Is.LessThanOrEqualTo(NpcCatalog.Dark));
                world.World.SetBlock(above, BlockRegistry.Air);
                world.World.SetBlock(lamp, BlockRegistry.Air);
                world.World.SetBlock(wall, BlockRegistry.Air);
                clock.SetNormalizedTime(.25f);
                Assert.That(world.LightAt(probe), Is.GreaterThanOrEqualTo(NpcCatalog.Repel));

                CheckDaytimeCellar(world);

                var bram = sync.ExportPopulation().actors.Single(a => a.kind == NpcKind.Bram);
                void Travel(BlockPosition p)
                {
                    origin.MoveCameraToWorldLocation(new Vector3(p.X + .5f, p.Y + 1.6f, p.Z + .5f));
                    BlockiverseRigPlacement.NotifyRelocation(rig.transform);
                    clock.RestoreElapsedTicks(clock.TotalElapsedTicks + NpcSimulation.Period);
                }
                Travel(bram.Feet);
                yield return null;
                yield return null;
                Assert.That(sync.TryInteractNpc(bram.id, NpcRequest.Quest), Is.True);
                Assert.That(world.Sites.TryFind(WorldSites.Kiln, out var yard), Is.True);
                var hearth = NpcNavigation.Offset(yard, 0, 0, -2);
                Assert.That(sync.LocalInventory.TryAddAll(new ItemStack(ItemId.FiredBrick, 4)), Is.True);
                int bricks = sync.LocalInventory.CountOf(ItemId.FiredBrick);
                Assert.That(sync.TryInteractNpc(0, NpcRequest.Restore), Is.False);
                Assert.That(sync.LocalInventory.CountOf(ItemId.FiredBrick), Is.EqualTo(bricks));
                Travel(yard);
                yield return null;
                yield return null;
                Assert.That(sync.TryInteractNpc(0, NpcRequest.Restore), Is.True);
                Assert.That(world.World.GetBlock(hearth), Is.EqualTo(BlockRegistry.ClayKiln));
                Assert.That(sync.LocalInventory.CountOf(ItemId.FiredBrick), Is.EqualTo(bricks - 4));
                Assert.That(sync.Journal.Achieved(NpcQuest.Forge), Is.True);
            }
            finally
            {
                comfort.DarkJournal = dark;
                rig.CharacterController.enabled = enabled;
            }
        }

        // Exercise the real generated cellar, clock, sky map and emitter index together.
        // No test actor, fixed light provider or hand-picked spawn point.
        static void CheckDaytimeCellar(CreativeWorldManager world)
        {
            var sim = new NpcSimulation(world.World, world.Registry, world.Sites, world.SpawnPosition, world);
            var cellar = sim.Cellar;
            Assert.That(world.LightAt(cellar), Is.LessThanOrEqualTo(NpcCatalog.Dark));
            int dx = cellar.X < world.World.Bounds.Width / 2 ? 16 : -16;
            var near = NpcNavigation.Offset(cellar, dx, 8, 0);
            var group = new[] { new NpcPlayer("walker", near, new Inventory(), forwardX: dx > 0 ? 1 : -1, forwardZ: 0) };
            NpcActor guardian = null;
            long tick = 0;
            while (tick <= 1200 && guardian == null)
            {
                sim.Advance(tick, .25f, group);
                guardian = sim.Actors.FirstOrDefault(a => a.kind == NpcKind.Vaultback &&
                    NpcNavigation.Distance2(a.Home, cellar) <= 9);
                tick += 40;
            }
            Assert.That(guardian, Is.Not.Null, "A dark survey room should support a guardian during daylight.");
            Assert.That(sim.Actors.Where(a => a.kind.Hostile()).All(a => world.LightAt(a.Feet) <= NpcCatalog.Dark), Is.True);
            var at = guardian.Feet;
            var light = NpcNavigation.Offset(at, -1, 0, 0);
            var before = world.World.GetBlock(light);
            int health = guardian.hp;
            try
            {
                world.World.SetBlock(light, BlockRegistry.LumenLamp);
                Assert.That(world.LightAt(at), Is.GreaterThanOrEqualTo(NpcCatalog.Repel));
                sim.Advance(tick, .25f, group);
                Assert.That(guardian.action, Is.EqualTo(NpcAction.Recoil));
                sim.Advance(tick + NpcSimulation.Period, .25f, group);
                Assert.That(guardian.action, Is.EqualTo(NpcAction.Retreat));
                Assert.That(guardian.Feet, Is.Not.EqualTo(at));
                Assert.That(guardian.hp, Is.EqualTo(health));
            }
            finally { world.World.SetBlock(light, before); }
        }

        [Test]
        public void PointerPrefersTheNearestInteractiveActorAndHonorsTheTerrainHit()
        {
            NpcView At(int id, NpcKind kind, int z) =>
                new(id, kind, new BlockPosition(2, 1, z), NpcAction.Idle, 0, 0, NpcCatalog.Get(kind).Health, 0);
            var ray = new Ray(new Vector3(2.5f, 1.7f, .5f), Vector3.forward);
            var people = new[] { At(1, NpcKind.Veilpaw, 3), At(2, NpcKind.Nell, 2), At(3, NpcKind.Artisan, 1) };
            Assert.That(BlockiverseCreativeInputBridge.FindNpc(people, ray, 3, false, out var person), Is.True);
            Assert.That(person.Id, Is.EqualTo(2));
            Assert.That(BlockiverseCreativeInputBridge.FindNpc(people, ray, 1.5f, false, out _), Is.False);
            Assert.That(BlockiverseCreativeInputBridge.FindNpc(people, ray, 3, true, out var hostile), Is.True);
            Assert.That(hostile.Id, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator EveryModelHasOneMaterialAndCheaperDistantGeometry()
        {
            long footprint = 0;
            int total = 0, count = 0, allocations = 0;
            var timer = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < NpcCatalog.SpeciesCount; i++)
            {
                var kind = (NpcKind)i;
                for (int variant = 0; variant < kind.AppearanceCount(); variant++)
                {
                    int previous = int.MaxValue;
                    for (int level = 0; level <= 2; level++)
                    {
                        using var samples = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc", 1024,
                            ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
                        timer.Start();
                        var model = new NpcRigArt(kind, variant, level);
                        timer.Stop();
                        samples.Stop();
                        allocations += samples.Count;
                        var mesh = model.Mesh;
                        footprint += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(mesh);
                        int triangles = (int)mesh.GetIndexCount(0) / 3;
                        Assert.That(mesh.subMeshCount, Is.EqualTo(1));
                        Assert.That(triangles, Is.InRange(1, previous - 1), mesh.name);
                        Assert.That(mesh.bounds.max.y, Is.EqualTo(NpcCatalog.Get(kind).Height).Within(.001f), mesh.name);
                        previous = triangles;
                        total += triangles;
                        count++;
                    }
                }
                yield return null;
            }
            Assert.That(count, Is.EqualTo(126));
            Debug.Log($"NPC model loading in editor: {count} models, {total} triangles, " +
                $"{allocations} managed allocations, {footprint} mesh bytes, {timer.Elapsed.TotalMilliseconds:F1} ms total.");
        }

        [Test]
        public void ImportedActorsShareTheirMeshesAndUseTheFieldShader([Values] NpcKind kind)
        {
            var a = new NpcRigArt(kind, 0, 0);
            var b = new NpcRigArt(kind, 0, 0);
            Assert.That(a.Surface, Is.Not.Null);
            Assert.That(a.Surface.mainTexture, Is.InstanceOf<Texture2D>());
            Assert.That(a.Surface.shader.name, Is.EqualTo("Blockiverse/Field Surface"));
            Assert.That(a.Surface.shader.isSupported, Is.True);
            Assert.That(a.Mesh.uv.Length, Is.EqualTo(a.Mesh.vertexCount));
            Assert.That(a.Mesh.colors32.Length, Is.EqualTo(a.Mesh.vertexCount));
            Assert.That(a.Mesh.bindposeCount, Is.EqualTo((int)NpcRigArt.Joint.Count));
            // The metal bell is articulated at rigid hinges. The other actors
            // also blend surfaces through their bending joints.
            if (kind == NpcKind.Hollowbell)
                Assert.That(a.Mesh.boneWeights.Select(w => w.boneIndex0).Distinct().Count(), Is.GreaterThan(6));
            else
                Assert.That(a.Mesh.boneWeights.Any(w => w.weight1 > .01f), Is.True);
            Assert.That(a.Mesh.boneWeights.All(w => w.weight0 >= w.weight1 &&
                Mathf.Abs(w.weight0 + w.weight1 - 1) < .002f), Is.True);
            Assert.That(a.Mesh, Is.SameAs(b.Mesh));
            Assert.That(a.Surface, Is.SameAs(b.Surface));
        }

        [TestCase(NpcKind.Veilpaw)]
        [TestCase(NpcKind.Reedcaller)]
        public void BothEarsOrFrillsResetWhenAWarningIsInterrupted(NpcKind kind)
        {
            var model = new NpcRigArt(kind, 0, 0);
            var rig = new NpcRig(null);
            try
            {
                rig.SetModel(model);
                var bones = rig.Skin.bones;
                foreach (var joint in new[] { NpcRigArt.Joint.LeftEar, NpcRigArt.Joint.RightEar })
                {
                    var ear = bones[(int)joint];
                    rig.Pose(kind, NpcAction.Stalk, 1, .55f, false);
                    var resting = ear.localRotation;
                    rig.Pose(kind, NpcAction.Telegraph, 1, .55f, false);
                    Assert.That(Quaternion.Angle(ear.localRotation, resting), Is.GreaterThan(45));
                    rig.Pose(kind, NpcAction.Stalk, 1, .55f, false);
                    Assert.That(Quaternion.Angle(ear.localRotation, resting), Is.LessThan(.1f));
                }
            }
            finally
            {
                Object.Destroy(rig.Root.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator ChangingDetailAndReusingTheRigKeepsTheCorrectPoseAndSilhouette()
        {
            var rig = new NpcRig(null);
            var baked = new Mesh();
            try
            {
                int i = 0;
                foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
                {
                    rig.Root.gameObject.SetActive(true);
                    for (byte style = 0; style < kind.AppearanceCount(); style++)
                    foreach (int level in new[] { 2, 1, 0 })
                    {
                        var model = new NpcRigArt(kind, style, level);
                        rig.SetModel(model);
                        Assert.That(rig.Skin.sharedMaterial, Is.SameAs(model.Surface));
                        Assert.That(rig.Skin.quality, Is.EqualTo(SkinQuality.Bone2));
                        Assert.That(rig.Skin.bones.Length, Is.EqualTo(model.Mesh.bindposeCount));
                        var p = new BlockPosition(5 + i, 1, 3);
                        rig.UpdateView(new NpcView(1, kind, p, NpcAction.Walk, 0, style, 0, 0), 2);
                        rig.Animate(2.1f, .016f);
                        yield return null;
                        rig.Skin.BakeMesh(baked);
                        Assert.That(baked.vertexCount, Is.EqualTo(model.Mesh.vertexCount));
                        Assert.That(baked.bounds.size.y, Is.GreaterThan(NpcCatalog.Get(kind).Height * .65f));
                        Assert.That(rig.Root.position.x, Is.EqualTo(p.X + .5f).Within(.01f));
                        Assert.That(rig.Root.name, Is.EqualTo(NpcCatalog.Get(kind).Name));
                    }
                    rig.ReturnToPool();
                    Assert.That(rig.Skin.sharedMesh, Is.Null);
                    Assert.That(rig.Skin.sharedMaterial, Is.Null);
                    i++;
                }
            }
            finally
            {
                Object.Destroy(rig.Root.gameObject);
                Object.Destroy(baked);
            }
            yield return null;
        }
    }
}
