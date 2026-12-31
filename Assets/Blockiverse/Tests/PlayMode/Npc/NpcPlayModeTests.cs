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
    public sealed class NpcFieldSoundTests
    {
        // A preceding Boot fixture can leave the title menu publishing a paused
        // world every frame. These tests own their emitters and need a running
        // scene even when executed immediately after that fixture.
        [UnitySetUp]
        public IEnumerator PrepareFieldScene()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            Assert.That(BlockiverseRuntimeState.WorldRunning, Is.True);
        }

        [UnityTest]
        public IEnumerator SolidActorsStopWalkingPointingAndLandingAndRecycleCleanly()
        {
            var actor = new GameObject("Solid resident");
            var player = new GameObject("Walker");
            try
            {
                var proxy = NpcContactBody.Attach(actor.transform);
                var walker = player.AddComponent<CharacterController>();
                walker.radius = .25f;
                walker.height = 1.8f;
                walker.center = Vector3.up * .9f;
                var start = new Vector3(300, 500, 300);
                foreach (var kind in new[] { NpcKind.Artisan, NpcKind.Nell, NpcKind.Tuftback, NpcKind.Veilpaw })
                {
                    actor.transform.position = start + Vector3.forward * 2;
                    player.transform.position = start;
                    proxy.Bind(new NpcView(7, kind, default, NpcAction.Idle, 0, 0, 1, 0));
                    Physics.SyncTransforms();
                    int mask = BlockiverseProject.InteractionLayerMask;
                    Assert.That(Physics.Raycast(start + Vector3.up * .61f, Vector3.forward, out var hit, 3, mask), Is.True, kind.ToString());
                    Assert.That(hit.collider.GetComponent<NpcContactBody>().View.Kind, Is.EqualTo(kind));
                    var landing = actor.transform.position;
                    Assert.That(Physics.CheckCapsule(landing + Vector3.up * .25f, landing + Vector3.up * 1.55f,
                        .25f, mask, QueryTriggerInteraction.Ignore), Is.True);
                    walker.Move(Vector3.forward * 3.6f);
                    Assert.That(player.transform.position.z - start.z, Is.InRange(.7f, 1.85f), kind.ToString());
                }
                actor.SetActive(false);
                Physics.SyncTransforms();
                Assert.That(Physics.Raycast(start + Vector3.up * .61f, Vector3.forward, 3,
                    BlockiverseProject.InteractionLayerMask), Is.False);
                yield return null;
            }
            finally { Object.Destroy(actor); Object.Destroy(player); }
        }

        [UnityTest]
        public IEnumerator ResidentStrideAndContactCountFollowTravelAcrossPoseRates()
        {
            var root = new GameObject("Resident stride");
            try
            {
                var rig = new NpcRig(root.transform);
                foreach (var kind in new[] { NpcKind.Clara, NpcKind.Bram, NpcKind.Porter })
                foreach (int interval in new[] { 1, 3, 7 })
                {
                    rig.SetModel(new NpcRigArt(kind, 0, 0));
                    rig.Root.gameObject.SetActive(true);
                    NpcView At(int z, NpcAction action) =>
                        new(1, kind, new BlockPosition(1, 1, z), action, 0, 0, 8, 0);
                    rig.UpdateView(At(1, NpcAction.Idle), 0);
                    rig.UpdateView(At(2, kind == NpcKind.Porter ? NpcAction.Carry : NpcAction.Walk), 1);
                    int contacts = 0;
                    for (int frame = 1; frame <= 72; frame++)
                    {
                        var from = rig.Root.position;
                        float time = 1 + frame / 72f;
                        rig.Move(time, 1 / 72f);
                        if (frame % interval == 0) rig.PoseBody(time, interval / 72f);
                        if (rig.StepContact) contacts++;
                        Assert.That(Vector3.Distance(rig.Root.position, from), Is.LessThan(.04f));
                    }
                    Assert.That(contacts, Is.EqualTo(2), $"{kind}, interval {interval}");
                    Assert.That(rig.Corrected, Is.False);
                    rig.UpdateView(At(10, NpcAction.Idle), 2);
                    Assert.That(rig.Corrected, Is.True);
                    rig.ReturnToPool();
                }
                yield return null;
            }
            finally { Object.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator DistanceDrivenHoovesStopWhenGrazing()
        {
            var root = new GameObject("Gait");
            try
            {
                var rig = new NpcRig(root.transform);
                rig.SetModel(new NpcRigArt(NpcKind.Tuftback, 0, 0));
                NpcView At(int z, NpcAction action) =>
                    new(1, NpcKind.Tuftback, new BlockPosition(1, 1, z), action, 0, 0, 8, 0);
                rig.UpdateView(At(1, NpcAction.Idle), 0);
                rig.UpdateView(At(2, NpcAction.Walk), 1);
                int beats = 0;
                for (int i = 1; i <= 72; i++)
                {
                    rig.Animate(1 + i / 72f, 1 / 72f);
                    if (rig.StepContact) beats++;
                }
                Assert.That(beats, Is.InRange(3, 4));
                rig.UpdateView(At(2, NpcAction.Graze), 2);
                for (int i = 1; i <= 72; i++)
                {
                    rig.Animate(2 + i / 72f, 1 / 72f);
                    Assert.That(rig.StepContact, Is.False);
                }
                yield return null;
            }
            finally { Object.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator GrazingPlaysAMasteredCallAndKeepsTheWarningDistinct()
        {
            var owner = new GameObject("Activity calls");
            try
            {
                var mix = owner.AddComponent<NpcSoundscape>();
                NpcView View(NpcAction action) => new(1, NpcKind.Chimehorn, default, action, 0, 0, 10, 0);
                mix.React(View(NpcAction.Graze), Vector3.forward);
                var voice = owner.GetComponentInChildren<AudioSource>();
                Assert.That(mix.AmbientCount, Is.EqualTo(1));
                float until = Time.realtimeSinceStartup + 5f;
                while (!voice.clip && Time.realtimeSinceStartup < until) yield return null;
                Assert.That(voice.clip, Is.Not.Null);
                Assert.That(voice.clip.name, Does.Match("^chimehorn_[0-4]$"));
                var clip = voice.clip;
                var take = new NpcAmbientCalls().Get(NpcKind.Chimehorn, 0, AmbientGesture.Call, clip.name[^1] - '0');
                Assert.That(take.samples, Is.EqualTo(clip.samples));
                var rig = new NpcRig(owner.transform);
                var grazing = View(NpcAction.Graze);
                foreach (int lod in new[] { 0, 1, 2, 0 })
                {
                    rig.SetModel(new NpcRigArt(grazing.Kind, 0, lod));
                    rig.UpdateView(grazing, 0);
                    rig.Animate(1, .04f);
                    var jaw = rig.Skin.bones[(int)NpcRigArt.Joint.Jaw];
                    var closed = jaw.localRotation;
                    // Use the selected clip's own PCM clock even on batch
                    // machines where the native output is disabled.
                    rig.PerformCall(grazing.Kind, AmbientGesture.Call, take, take.envelope.IndexOf('Z') * 480);
                    Assert.That(Quaternion.Angle(closed, jaw.localRotation), Is.GreaterThan(5f));
                    rig.PoseBody(1, .04f);
                    Assert.That(Quaternion.Angle(closed, jaw.localRotation), Is.LessThan(.1f));
                    mix.React(grazing, Vector3.forward, changed: false);
                    mix.AnimateCall(grazing, rig, 4);
                    Assert.That(voice.clip, Is.SameAs(clip), "The detail switch must keep the current recording.");
                    Assert.That(voice.transform.position, Is.EqualTo(rig.HeadPosition));
                }
                mix.React(View(NpcAction.Warn), Vector3.forward);
                Assert.That(mix.AmbientCount, Is.Zero);
                Assert.That(voice.clip, Is.Null);
                rig.UpdateView(View(NpcAction.Warn), 1);
                rig.Animate(1.1f, .1f);
                mix.AnimateCall(View(NpcAction.Warn), rig, 4);
                Assert.That(mix.AmbientCount, Is.Zero, "An interrupted call cannot restart during a warning.");
                var warning = owner.GetComponentsInChildren<AudioSource>().Single(v => v.priority == 16);
                until = Time.realtimeSinceStartup + 5f;
                while (!warning.clip && Time.realtimeSinceStartup < until) yield return null;
                Assert.That(warning.clip, Is.Not.Null);
                Assert.That(warning.clip.name, Is.EqualTo("chimehorn_warn"));
            }
            finally { Object.Destroy(owner); }
        }

        [UnityTest]
        public IEnumerator MovementUsesOneSoftVoiceAndNeverCompetesWithWarnings()
        {
            var owner = new GameObject("Wing and water sound budget");
            try
            {
                var mix = owner.AddComponent<NpcSoundscape>();
                var rig = new NpcRig(owner.transform);
                NpcView View(int id, NpcKind kind) => new(id, kind, default, NpcAction.Walk, 0, 0, 10, 0);
                var insect = View(1, NpcKind.Reedwing);
                var bird = View(2, NpcKind.Windcrest);
                mix.React(insect, Vector3.right);
                mix.React(View(3, NpcKind.Ribbonfin), Vector3.left);
                Assert.That(mix.AmbientCount, Is.Zero, "Old action cues must not duplicate movement.");
                rig.SetModel(new NpcRigArt(insect.Kind, 0, 0));
                rig.Pose(insect.Kind, insect.Action, .01f, 1, true);
                mix.AnimateCall(insect, rig, 144);
                Assert.That(mix.AmbientCount, Is.Zero);
                mix.AnimateCall(insect, rig, 4);
                Assert.That(mix.AmbientCount, Is.EqualTo(1));
                var wing = owner.GetComponentInChildren<AudioSource>();
                Assert.That(wing.maxDistance, Is.EqualTo(NpcSoundscape.FootfallRange));
                Assert.That(wing.priority, Is.EqualTo(185));
                Assert.That(wing.spatialBlend, Is.EqualTo(1));
                // The recording can still be loading when the insect lands.
                rig.Pose(insect.Kind, NpcAction.Rest, 1, 1, false);
                mix.AnimateCall(insect, rig, 4);
                Assert.That(mix.AmbientCount, Is.Zero);
                Assert.That(wing.clip, Is.Null);
                yield return new WaitForSeconds(.35f);
                Assert.That(wing.clip, Is.Null, "A late load must not play after landing.");

                mix.React(bird, Vector3.forward);
                rig.SetModel(new NpcRigArt(bird.Kind, 0, 0));
                rig.Pose(bird.Kind, bird.Action, .01f, 1, true);
                mix.AnimateCall(bird, rig, 4);
                Assert.That(mix.AmbientCount, Is.EqualTo(NpcSoundscape.AmbientLimit), "Song plus flap.");
                mix.React(new NpcView(4, NpcKind.SlateRattler, default, NpcAction.Telegraph, 0, 0, 10, 0, 0),
                    Vector3.back);
                Assert.That(mix.AmbientCount, Is.Zero);
                Assert.That(owner.GetComponentsInChildren<AudioSource>().Count(v => v.priority == 16), Is.EqualTo(1));
            }
            finally { Object.Destroy(owner); }
        }

        [UnityTest]
        public IEnumerator SwimStrokeSurvivesADetailChangeAndStopsWhenTheAnimalLeavesWater()
        {
            var owner = new GameObject("Swimming audio");
            try
            {
                const NpcKind kind = NpcKind.SiltbackTerrapin;
                var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
                var start = new BlockPosition(3, 3, 3);
                var end = new BlockPosition(4, 3, 3);
                world.SetBlock(start, BlockRegistry.Freshwater, false);
                world.SetBlock(end, BlockRegistry.Freshwater, false);
                var mix = owner.AddComponent<NpcSoundscape>();
                var rig = new NpcRig(owner.transform);
                NpcView At(BlockPosition p) => new(1, kind, p, NpcAction.Walk, 0, 0, 1, 0);
                rig.SetModel(new NpcRigArt(kind, 0, 0));
                rig.UpdateView(At(start), 0, world);
                rig.Animate(.01f, .01f);
                rig.UpdateView(At(end), .02f, world);
                rig.Animate(.04f, .02f);
                Assert.That(rig.StrokeStarted, Is.True);
                mix.AnimateCall(At(end), rig, 4);
                Assert.That(mix.AmbientCount, Is.EqualTo(1));
                var stroke = owner.GetComponentInChildren<AudioSource>();
                foreach (int lod in new[] { 1, 2, 0 })
                {
                    rig.SetModel(new NpcRigArt(kind, 0, lod));
                    rig.PoseBody(.04f, 0);
                    Assert.That(rig.StrokeStarted, Is.False, "No extra splash at the detail boundary.");
                    mix.AnimateCall(At(end), rig, 4);
                    Assert.That(mix.AmbientCount, Is.EqualTo(1));
                }
                // A dry target must also cancel a pending asynchronous load.
                world.SetBlock(start, BlockRegistry.Air, false);
                rig.UpdateView(At(start), .05f, world);
                rig.Animate(.06f, .01f);
                mix.AnimateCall(At(start), rig, 4);
                Assert.That(mix.AmbientCount, Is.Zero);
                yield return null;
                Assert.That(stroke.clip, Is.Null);
            }
            finally { Object.Destroy(owner); }
        }

        [UnityTest]
        public IEnumerator WarningPressureRetainsDirectionsAndPreemptsOnlyLowerPriorityVoices()
        {
            var owner = new GameObject("Field mix under pressure");
            try
            {
                var settings = owner.AddComponent<BlockiverseFeedbackSettings>();
                settings.NpcDialogueVolume = 0f;
                settings.WorldVolume = .5f;
                settings.MasterVolume = .8f;
                var mix = owner.AddComponent<NpcSoundscape>();
                NpcView View(int id, NpcAction action) =>
                    new(id, NpcKind.SlateRattler, default, action, 0, 0, 10, 0, 0);
                var axes = new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
                    Vector3.up, Vector3.down };
                for (int i = 0; i < axes.Length; i++)
                    mix.React(View(i + 1, i < 4 ? NpcAction.Recoil : NpcAction.Telegraph), axes[i] * 3f);
                var voices = owner.GetComponentsInChildren<AudioSource>();
                Assert.That(voices.Length, Is.EqualTo(6));
                CollectionAssert.AreEquivalent(axes.Select(axis => axis * 3f), voices.Select(s => s.transform.position));
                var additional = new Vector3(1, 3, -2);
                mix.React(View(7, NpcAction.Telegraph), additional);
                var warnings = voices.Where(s => s.priority == 16).ToArray();
                CollectionAssert.AreEquivalent(new[] { Vector3.up * 3f, Vector3.down * 3f, additional },
                    warnings.Select(s => s.transform.position));
                foreach (var source in warnings)
                {
                    Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
                    Assert.That(source.maxDistance, Is.EqualTo(NpcSoundscape.WarningRange));
                    Assert.That(source.minDistance, Is.EqualTo(1.5f));
                    Assert.That(source.spatialBlend, Is.EqualTo(1f));
                    Assert.That(source.dopplerLevel, Is.Zero);
                    Assert.That(source.volume, Is.EqualTo(.8f * .5f * .8f * .95f).Within(.001f));
                }
                settings.WorldVolume = 0f;
                yield return null;
                Assert.That(voices.All(s => s.volume == 0f), Is.True);
                Assert.That(settings.MasterVolume, Is.EqualTo(.8f));
                mix.enabled = false;
                Assert.That(voices.All(s => s.clip == null), Is.True);
            }
            finally { Object.Destroy(owner); }
        }

        // Unloading in the frame a voice stops blocks the main thread on the mixer. The clip
        // stays for half a second, a new user in that time keeps it, and it is unloaded in the end.
        [UnityTest]
        public IEnumerator AStoppedCueKeepsItsClipForAMomentAndThenReleasesIt()
        {
            var host = new GameObject("Field sound release");
            try
            {
                double Now() => Time.realtimeSinceStartupAsDouble;
                double limit = Now() + 10;
                while (NpcWorldPresenter.ResidentResourceCount != 0 && Now() < limit) yield return null;
                Assert.That(NpcWorldPresenter.ResidentResourceCount, Is.Zero, "Another test's clips have drained.");
                var mix = host.AddComponent<NpcSoundscape>();
                NpcView View(NpcAction action) => new(1, NpcKind.SlateRattler, default, action, 0, 0, 10, 0, 0);

                mix.React(View(NpcAction.Telegraph), Vector3.forward);
                var voice = host.GetComponentInChildren<AudioSource>();
                limit = Now() + 8;
                while (voice.clip == null && Now() < limit) yield return null;
                var clip = voice.clip;
                Assert.That(clip, Is.Not.Null);

                mix.Silence(1);
                double stopped = Now();
                Assert.That(voice.clip, Is.Null, "The sound itself stops at once.");
                Assert.That(NpcWorldPresenter.ResidentResourceCount, Is.EqualTo(1), "Nothing is unloaded in this frame.");
                while (Now() < stopped + .3) yield return null;
                if (Now() < stopped + .45)
                    Assert.That(NpcWorldPresenter.ResidentResourceCount, Is.EqualTo(1), "The clip is resting.");

                // Heard again while it rests: the same clip, at once, for longer than the first rest.
                mix.React(View(NpcAction.Telegraph), Vector3.forward);
                Assert.That(NpcWorldPresenter.ResidentResourceCount, Is.EqualTo(1));
                Assert.That(voice.clip, Is.SameAs(clip), "A resting clip needs no second load.");
                while (Now() < stopped + .7) yield return null;
                Assert.That(NpcWorldPresenter.ResidentResourceCount, Is.EqualTo(1), "A clip in use is never released.");

                // Two stops in one rest: the second one counts.
                mix.Silence(1);
                double first = Now();
                while (Now() < first + .35) yield return null;
                mix.React(View(NpcAction.Telegraph), Vector3.forward);
                mix.Silence(1);
                double last = Now();
                while (Now() < first + .6) yield return null;
                if (Now() < last + .45)
                    Assert.That(NpcWorldPresenter.ResidentResourceCount, Is.EqualTo(1), "The rest starts again at the last stop.");
                while (NpcWorldPresenter.ResidentResourceCount != 0 && Now() < last + 3) yield return null;
                Assert.That(NpcWorldPresenter.ResidentResourceCount, Is.Zero, "An unused clip is released.");
                Assert.That(Now() - last, Is.GreaterThanOrEqualTo(.5));
            }
            finally { Object.Destroy(host); }
        }

        [UnityTest]
        public IEnumerator WarningsAreBoundedSpatialCuesAndStopAtTheLightBoundary()
        {
            var host = new GameObject("Field mix test");
            try
            {
                var settings = host.AddComponent<BlockiverseFeedbackSettings>();
                settings.WorldVolume = 1;
                settings.MasterVolume = 1;
                var mix = host.AddComponent<NpcSoundscape>();
                var p = new Vector3(1, 2, 3);
                NpcView View(int id, NpcAction action, byte light) =>
                    new(id, NpcKind.SlateRattler, default, action, 0, 0, 10, 0, light);
                mix.React(View(1, NpcAction.Telegraph, 5), p);
                Assert.That(host.GetComponentsInChildren<AudioSource>(), Is.Empty);
                mix.React(View(1, NpcAction.Telegraph, 4), p);
                var first = host.GetComponentInChildren<AudioSource>();
                Assert.That(first, Is.Not.Null);
                double limit = Time.realtimeSinceStartupAsDouble + 8;
                while (first.clip == null && Time.realtimeSinceStartupAsDouble < limit) yield return null;
                Assert.That(first.clip, Is.Not.Null);
                Assert.That(first.clip.name, Is.EqualTo("slate_rattler"));
                Assert.That(first.spatialBlend, Is.EqualTo(1));
                Assert.That(first.transform.position, Is.EqualTo(p));
                mix.React(View(1, NpcAction.Hesitate, 5), p);
                Assert.That(first.clip, Is.Null);
                mix.React(View(1, NpcAction.Recoil, 6), p);
                limit = Time.realtimeSinceStartupAsDouble + 8;
                while (!host.GetComponentsInChildren<AudioSource>().Any(a => a.clip != null) &&
                    Time.realtimeSinceStartupAsDouble < limit) yield return null;
                Assert.That(host.GetComponentsInChildren<AudioSource>()
                    .Any(a => a.clip != null && a.clip.name == "slate_rattler_recoil"), Is.True);
                settings.WorldVolume = 0;
                mix.React(View(2, NpcAction.Telegraph, 0), p);
                Assert.That(first.clip, Is.Null);
                settings.WorldVolume = 1;
                for (int i = 2; i <= NpcCatalog.MaxActors; i++)
                    mix.React(View(i, NpcAction.Telegraph, 0), p);
                Assert.That(host.GetComponentsInChildren<AudioSource>().Length, Is.LessThanOrEqualTo(6));
                yield return null;
            }
            finally { Object.Destroy(host); }
        }
    }

    public sealed class NpcPlayModeTests : BootScenePlayModeFixture
    {
        static T Find<T>() where T : Object => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        static IEnumerator AwaitSpeech(NpcWorldPresenter presenter)
        {
            double limit = Time.realtimeSinceStartupAsDouble + 10;
            while (presenter.PreparingSpeech && Time.realtimeSinceStartupAsDouble < limit) yield return null;
            Assert.That(presenter.PreparingSpeech, Is.False, "Timed out loading resident assets.");
        }

        static void Click(VisualElement root, string label)
        {
            var button = root.Query<Button>().ToList().FirstOrDefault(b => b.text == label);
            Assert.That(button, Is.Not.Null, label + " among " +
                string.Join(" | ", root.Query<Button>().ToList().Select(x => x.text)));
            Assert.That(button.enabledInHierarchy, Is.True, label);
            using var evt = ClickEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }

        [UnityTest]
        public IEnumerator NewSurvivalWorldSupportsAConversationAnErrandAndALiveTrade()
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
            NpcResult lastReply = default;
            void Receive(NpcResult result) => lastReply = result;
            sync.NpcFeedback += Receive;

            void Choose(NpcRequest request, string expected)
            {
                var rows = journal.Root.Q<ScrollView>("bv-visit-rows");
                var action = rows.Q<Button>("bv-offer-" + request);
                Assert.That(action, Is.Not.Null, expected);
                Assert.That(action.text, Does.Contain(expected), request.ToString());
                Click(rows, action.text);
            }

            IEnumerator AskAbout(string subject)
            {
                for (int pageNumber = 0; pageNumber < 10; pageNumber++)
                {
                    if (journal.Root.Q("bv-visit-rows").Query<Button>().ToList().Any(b => b.text == subject))
                    {
                        Click(journal.Root, subject);
                        yield return null;
                        yield break;
                    }
                    Click(journal.Root, "More topics");
                    yield return null;
                    yield return null;
                }
                Assert.Fail(subject + " was not on any Talk page.");
            }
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
                Assert.That(sync.Journal.Feelings(NpcKind.Nell).met, Is.True, "One visit should start one conversation.");
                Assert.That(journal.Root.ClassListContains("npc-meeting"), Is.True);
                Assert.That(journal.Root.Q<Label>("bv-visit-title").text, Does.Contain("Nell Alder"));
                Assert.That(menu.Router.IsGamePaused, Is.False);
                Assert.That(menu.Router.AllowWorldInput, Is.False);
                Assert.That(journal.Root.Q("bv-content").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(rig.PanelOwnsInput, Is.True);
                var panelInput = Find<PanelInputConfiguration>();
                Assert.That(panelInput.interactionLayers.value, Is.EqualTo(BlockiverseProject.PanelLayerMask),
                    "All panels share a single input layer.");
                FieldJournalPlayModeTests.CapturePanel("NPC-00-Meeting", journal);
                var home = journal.Root.Q<ScrollView>("bv-visit-rows");
                Assert.That(home.Q<Button>("bv-offer-Quest").text, Does.Contain("6 × Glowwick"));
                Assert.That(home.Q<Button>("bv-offer-Quest").text, Does.Contain(NpcSimulation.Objective(NpcQuest.Sundown)));
                Assert.That(journal.Root.Q("bv-visit").Query<Button>().ToList().Any(b => b.text == "Journal"), Is.False);
                Assert.That(home.contentContainer.layout.height, Is.LessThanOrEqualTo(home.contentViewport.layout.height + 1),
                    "Both of Nell's one-press offers must fit without scrolling.");
                var presenter = Find<NpcWorldPresenter>();
                yield return AwaitSpeech(presenter);
                var source = presenter.GetComponentsInChildren<AudioSource>(true)
                    .Single(x => x.name == "Resident dialogue");
                Assert.That(source.clip, Is.Not.Null);
                var greeting = source.clip;
                Assert.That(source.spatialBlend, Is.EqualTo(1));
                Assert.That(source.ignoreListenerPause, Is.True);
                Assert.That(source.priority, Is.EqualTo(25));
                Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
                Assert.That(source.minDistance, Is.EqualTo(2.7f));
                Assert.That(source.maxDistance, Is.EqualTo(10f));
                Assert.That(source.dopplerLevel, Is.Zero);
                // A recorded greeting must move beyond jaw amplitude even
                // while the journal is open. Some CI players have no output.
                if (source.isPlaying)
                {
                    var face = presenter.GetComponentsInChildren<SkinnedMeshRenderer>()
                        .Single(item => item.name == NpcCatalog.Get(NpcKind.Nell).Name);
                    double limit = Time.realtimeSinceStartupAsDouble + greeting.length + 1;
                    float shape = 0;
                    while (shape < 10 && source.isPlaying && Time.realtimeSinceStartupAsDouble < limit)
                    {
                        shape = Mathf.Max(face.GetBlendShapeWeight(5), face.GetBlendShapeWeight(6));
                        yield return null;
                    }
                    Assert.That(shape, Is.GreaterThanOrEqualTo(10), "Nell should round or spread her lips in the greeting.");
                }
                Assert.That(presenter.GetComponentsInChildren<Canvas>(true)
                    .Any(x => x.name == "Resident caption"), Is.False, "Speech uses the shared caption line.");
                var caption = Find<StatusToastController>();
                Assert.That(caption.CurrentCaption, Does.StartWith("Nell"));
                var words = caption.CurrentCaption;
                caption.ShowTimedStatus("Pack full");
                Assert.That(caption.CurrentCaption, Is.EqualTo(words));
                var settings = Find<BlockiverseFeedbackSettings>();
                if (settings != null)
                {
                    int oldCaptions = settings.CaptionPercent;
                    float oldVolume = settings.NpcDialogueVolume;
                    try
                    {
                        settings.NpcDialogueVolume = 0;
                        yield return null;
                        Assert.That(caption.CurrentCaption, Is.Not.Empty);
                        Assert.That(source.volume, Is.Zero);
                        settings.CaptionPercent = 0;
                        yield return null;
                        Assert.That(caption.CurrentCaption, Is.Empty);
                    }
                    finally
                    {
                        settings.CaptionPercent = oldCaptions;
                        settings.NpcDialogueVolume = oldVolume;
                    }
                }
                long viewRevision = sync.LocalViewRevision;
                Choose(NpcRequest.Quest, "Accept task");
                yield return null;
                Assert.That(menu.Router.IsGamePaused, Is.False);
                Assert.That(sync.LocalViewRevision, Is.GreaterThan(viewRevision),
                    "A live task request republishes nearby speakers.");
                Assert.That(sync.Journal.Started(NpcQuest.Sundown), Is.True);
                yield return AwaitSpeech(presenter);
                Assert.That(source.clip, Is.Not.Null, "Accepting the task has its own voice line.");
                Assert.That(source.clip, Is.Not.EqualTo(greeting), "A quest has its own line.");
                // The clip rests for half a second after its last user before it is unloaded.
                deadline = Time.realtimeSinceStartupAsDouble + 2;
                while (greeting.loadState != AudioDataLoadState.Unloaded && Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;
                Assert.That(greeting.loadState, Is.EqualTo(AudioDataLoadState.Unloaded),
                    "Release the decoded greeting when a new line starts.");
                Assert.That(greeting.LoadAudioData(), Is.True);
                deadline = Time.realtimeSinceStartupAsDouble + 10;
                while (greeting.loadState == AudioDataLoadState.Loading && Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;
                Assert.That(greeting.loadState, Is.EqualTo(AudioDataLoadState.Loaded));
                Assert.That(greeting.UnloadAudioData(), Is.True);
                // Barlow has no arrow glyphs. Keep the exchange legible in the button and reply.
                Assert.That(NpcGoods.Offer(NpcKind.Nell), Is.EqualTo("1 × Resin Knot for 3 × Glowwick"));
                Choose(NpcRequest.Trade, NpcGoods.Offer(NpcKind.Nell));
                yield return null;
                Assert.That(sync.LocalInventory.CountOf(ItemId.Glowwick), Is.EqualTo(wicks + 3));
                Click(journal.Root, "Leave");
                yield return null;
                Assert.That(menu.Router.AllowWorldInput, Is.True);
                Assert.That(sync.Journal.Feelings(NpcKind.Nell).friendsOnly, Is.False, "Leave is local navigation.");
                menu.OnMenuPressed();
                menu.DispatchAction(MenuActions.MenuJournal);
                yield return null;
                yield return null;
                Assert.That(menu.Router.IsGamePaused, Is.False);
                Assert.That(journal.Root.ClassListContains("npc-meeting"), Is.False);
                Assert.That(rig.PanelOwnsInput, Is.True);
                Assert.That(panelInput.interactionLayers.value, Is.EqualTo(BlockiverseProject.PanelLayerMask),
                    "A visit and a journal share one panel input policy.");
                Click(journal.Root, "People");
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-heading").text, Does.Contain("Nell Alder"));
                Assert.That(journal.Root.Q<Image>("bv-npc-art").image, Is.Not.Null);
                Assert.That(journal.Root.Q("bv-npc-actions").Query<Button>().ToList().Select(b => b.text),
                    Is.EquivalentTo(new[] { "Connections", "Story" }));
                FieldJournalPlayModeTests.CapturePanel("NPC-01-Nell", journal);
                var notes = journal.Root.Q<ScrollView>("bv-npc-notes");
                Assert.That(notes.contentViewport.layout.height, Is.GreaterThan(150f));
                Assert.That(notes.verticalScroller.highValue, Is.GreaterThan(20f));
                Assert.That(notes.verticalScrollerVisibility, Is.EqualTo(ScrollerVisibility.Auto));
                Click(journal.Root, "Tasks");
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-body").text, Does.Contain("gold diamond"));
                FieldJournalPlayModeTests.CapturePanel("NPC-02-Tasks", journal);
                Click(journal.Root, "Guide");
                yield return null;
                var query = journal.Root.Q<TextField>("bv-field-query");
                Assert.That(query.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Click(journal.Root, "Recipes");
                yield return null;
                query.value = "spring stew";
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-heading").text, Is.EqualTo("Spring Stew"));
                Assert.That(journal.Root.Q<Label>("bv-npc-body").text, Does.Contain("Anchor Cress Clipping"));
                Assert.That(journal.Root.Q<Label>("bv-npc-subtitle").text, Does.Contain("Campfire"));
                Assert.That(journal.Root.Q<Image>("bv-npc-art").sprite, Is.Not.Null);
                FieldJournalPlayModeTests.CapturePanel("NPC-06-Guide-Light", journal);
                Click(journal.Root, "Pin");
                yield return null;
                Assert.That(sync.RecipePin.Contains(ItemId.SpringStew), Is.True);
                Assert.That(CraftingRecipeBook.Default.GetByOutput(ItemId.SpringStew).RequiredStation, Is.EqualTo(CraftingStation.Campfire));
                Click(journal.Root, "Related");
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-heading").text, Is.EqualTo("Anchor Cress Clipping"));
                Click(journal.Root, "Back");
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-heading").text, Is.EqualTo("Spring Stew"));
                Click(journal.Root, "Close");
                yield return null;
                Assert.That(BlockiversePlayerStorage.GetString("Blockiverse.Journal.LastPage"),
                    Is.EqualTo("Guide/crafting/spring_stew"));
                menu.OnMenuPressed();
                menu.DispatchAction(MenuActions.MenuJournal);
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-heading").text, Is.EqualTo("Spring Stew"));
                query = journal.Root.Q<TextField>("bv-field-query");
                Assert.That(query.value, Is.Empty);
                Click(journal.Root, "Unpin");
                yield return null;
                Assert.That(sync.RecipePin.HasPin, Is.False);
                query.value = "zznomatch";
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-heading").text, Is.EqualTo("No matching pages"));
                Click(journal.Root, "Reset search");
                yield return null;
                Assert.That(query.value, Is.Empty);
                Click(journal.Root, "›");
                yield return null;
                Click(journal.Root, "‹");
                yield return null;
                Click(journal.Root, "Close");
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
                comfort.DarkJournal = true;
                menu.OnMenuPressed();
                yield return null;
                var screens = Find<PauseScreenController>();
                Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                FieldJournalPlayModeTests.CapturePanel("NPC-05-Menu", screens);
                screens.PressAction(MenuActions.MenuJournal);
                yield return null;
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.PeopleScreen), Is.True);
                Click(journal.Root, "People");
                yield return null;
                Click(journal.Root, "Caretakers");
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q("bv-npc-actions").childCount, Is.Zero);
                Assert.That(journal.Root.Q<Image>("bv-npc-art").image, Is.Not.Null);
                FieldJournalPlayModeTests.CapturePanel("NPC-03-Caretakers", journal);
                Click(journal.Root, "Guide");
                yield return null;
                query.value = "Clara Vale";
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-body").text, Does.Contain("Life partners"));
                Assert.That(journal.Root.Q<Label>("bv-npc-subtitle").text, Does.Contain("32"));
                FieldJournalPlayModeTests.CapturePanel("NPC-07-Guide-Dark", journal);
                query.value = "glassleaf eelgrass";
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-body").text, Does.Contain("Brine"));
                FieldJournalPlayModeTests.CapturePanel("NPC-08-Guide-Garden", journal);
                Assert.That(journal.Root.Q("bv-npc-tabs").Query<Button>().ToList()
                    .Select(x => x.text), Does.Not.Contain("Gear"));
                query.value = "bronze guard";
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-npc-body").text, Does.Contain("Wear"));
                FieldJournalPlayModeTests.CapturePanel("NPC-04-Gear", journal);
                menu.ClosePeopleScreen();
                yield return null;

                var clock = world.WorldTimeClock;
                clock.SetNormalizedTime(.78f);
                foreach (var i in Enumerable.Range(0, NpcSimulation.LightPathCount))
                {
                    var marker = NpcQuestMarkers.Marker(camp, NpcQuest.Sundown, i);
                    Assert.That(NpcQuestMarkers.MarkerLit(world.World, marker), Is.False);
                    world.World.SetBlock(marker, BlockRegistry.Glowwick);
                    Assert.That(NpcQuestMarkers.MarkerLit(world.World, marker), Is.True);
                }
                clock.RestoreElapsedTicks(clock.TotalElapsedTicks + NpcSimulation.Period);
                yield return null;
                yield return null;
                Assert.That(sync.Journal.Achieved(NpcQuest.Sundown), Is.True);
                sync.InspectNpc(nell.Id);
                yield return null;
                yield return null;
                // A dialog stays on the menu layer. Raised over the card it has to lift both
                // conversation masks, or nothing on screen answers the trigger.
                Assert.That(rig.PanelOwnsInput, Is.True);
                menu.ShowError("Visit dialog");
            Assert.That(rig.PanelOwnsInput, Is.True);
            Assert.That(panelInput.interactionLayers.value, Is.EqualTo(BlockiverseProject.PanelLayerMask));
                menu.DispatchAction(MenuActions.ErrorClose);
                Assert.That(rig.PanelOwnsInput, Is.True);
                Assert.That(panelInput.interactionLayers.value, Is.EqualTo(BlockiverseProject.PanelLayerMask));
                Click(journal.Root, "Talk");
                yield return null;
                yield return null;
                Click(journal.Root, "Your past");
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Label>("bv-visit-title").text, Does.Contain("Talk"));
                var questions = journal.Root.Q("bv-visit-rows").Query<Button>().ToList();
                Assert.That(questions.Count, Is.InRange(2, 4));
                Assert.That(questions[0].text, Is.EqualTo("Chat"));
                foreach (var option in questions)
                {
                    Assert.That(option.worldBound.width, Is.GreaterThan(0), option.text);
                    Assert.That(questions.Any(other => other != option && option.worldBound.Overlaps(other.worldBound)),
                        Is.False, option.text);
                }
                FieldJournalPlayModeTests.CapturePanel("NPC-10-Follow-up", journal);
                Click(journal.Root, "Tell me more");
                yield return null;
                yield return null;
                Assert.That(sync.Journal.Done(NpcQuest.Sundown), Is.False);
                Assert.That(menu.Router.IsGamePaused, Is.False);
                Click(journal.Root.Q("bv-visit-actions"), "Back");
                yield return null;
                yield return null;
                Assert.That(journal.Root.Q<Button>("bv-offer-Quest").text, Does.StartWith("Turn in"));
                Choose(NpcRequest.Quest, "Turn in");
                yield return null;
                Assert.That(sync.Journal.Done(NpcQuest.Sundown), Is.True);
                var thanks = lastReply.Spoken;
                Assert.That(thanks, Does.StartWith("See those three lights?"));
                yield return AwaitSpeech(presenter);
                var rewardLine = Resources.Load<AudioClip>(NpcWorldPresenter.RecordingPath(NpcKind.Nell, thanks));
                Assert.That(rewardLine, Is.Not.Null);
                Assert.That(source.clip, Is.SameAs(rewardLine), "Turning in a task speaks the actual reward line.");
                Assert.That(caption.CurrentCaption, Does.StartWith("Nell"));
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

                foreach (var host in new[] { NpcKind.Mara, NpcKind.Owen })
                {
                    var person = sync.ExportPopulation().actors.Single(a => a.kind == host);
                    Travel(person.Feet);
                    yield return null;
                    yield return null;
                    sync.InspectNpc(person.id);
                    yield return null;
                    yield return null;
                var service = host == NpcKind.Mara ? NpcRequest.Supper : NpcRequest.Provisions;

                    var offer = NpcGoods.InnBundle(host, sync.Journal);
                    var bag = sync.LocalInventory;
                    int ingredients = bag.CountOf(offer.Cost);
                    if (ingredients != 0) Assert.That(bag.Remove(offer.Cost, ingredients), Is.True);
                Choose(service, offer.Label);
                    yield return null;
                    yield return null;
                var reply = lastReply.Text;
                    Assert.That(reply, Does.EndWith("\n" + offer.Label));
                    yield return AwaitSpeech(presenter);
                    var quote = Resources.Load<AudioClip>(NpcWorldPresenter.RecordingPath(host, reply.Split('\n')[0]));
                    Assert.That(quote, Is.Not.Null);
                    Assert.That(source.clip, Is.SameAs(quote));
                    FieldJournalPlayModeTests.CapturePanel("NPC-09-Inn-" + host, journal);

                    int before = bag.CountOf(offer.Goods);
                    Assert.That(bag.TryAddAll(new ItemStack(offer.Cost, offer.Count)), Is.True);
                Choose(service, offer.Label);
                    yield return null;
                    Assert.That(bag.CountOf(offer.Goods), Is.EqualTo(before + offer.Quantity));
                    Assert.That(bag.CountOf(offer.Cost), Is.Zero);
                var served = lastReply.Spoken;
                    yield return AwaitSpeech(presenter);
                    var receipt = Resources.Load<AudioClip>(NpcWorldPresenter.RecordingPath(host, served));
                    Assert.That(receipt, Is.Not.Null.And.Not.SameAs(quote));
                    Assert.That(source.clip, Is.SameAs(receipt));

                    // Nell and the innkeeper have both been met in this run.
                    // Reveal the rest in the local journal copy to exercise all
                    // pages without granting the player any real discoveries.
                    Assert.That(sync.Journal.Knows(NpcKind.Nell) && sync.Journal.Knows(host), Is.True);
                    var original = sync.Journal.seen;
                    foreach (var neighbor in NpcCatalog.Residents) sync.Journal.seen |= 1UL << (int)neighbor;
                Click(journal.Root, "Talk");
                    yield return null;
                    yield return null;
                    string beforeAccount = JsonUtility.ToJson(sync.Journal);
                yield return AskAbout("Ask about Nell");
                    yield return null;
                    yield return null;
                    string account = NpcGuide.Load().Account(sync.Journal, host, NpcKind.Nell);
                    yield return AwaitSpeech(presenter);
                    Assert.That(presenter.Speech.Text, Is.EqualTo(account));
                    Assert.That(source.clip, Is.SameAs(Resources.Load<AudioClip>(NpcWorldPresenter.RecordingPath(host, account))));
                    FieldJournalPlayModeTests.CapturePanel("NPC-10-Connections-" + host, journal);
                yield return AskAbout("Ask about Ben");
                    yield return null;
                    string last = NpcGuide.Load().Account(sync.Journal, host, NpcKind.Ben);
                    yield return AwaitSpeech(presenter);
                    Assert.That(presenter.Speech.Text, Is.EqualTo(last));
                    Assert.That(source.clip, Is.SameAs(Resources.Load<AudioClip>(NpcWorldPresenter.RecordingPath(host, last))));
                    Assert.That(JsonUtility.ToJson(sync.Journal), Is.EqualTo(beforeAccount));
                    sync.Journal.seen = original;
                    menu.ClosePeopleScreen();
                    yield return null;
                }

                // Reuse the real generated residents. A retired request must
                // never bind to the next actor, even with a recycled renderer.
                foreach (var kind in NpcCatalog.Residents)
                {
                    var person = sync.ExportPopulation().actors.Single(a => a.kind == kind);
                    Travel(person.Feet);
                    yield return null;
                    yield return null;
                    string musing = NpcLines.Musing(kind);
                    string path = NpcWorldPresenter.RecordingPath(kind, musing);
                    for (int visit = 0; visit < 2; visit++)
                    {
                        Assert.That(presenter.PlayLine(person.id, kind, musing, NpcMood.Grateful, "nod"), Is.True, path);
                        Assert.That(presenter.Speech.Text, Is.EqualTo(musing));
                        yield return AwaitSpeech(presenter);
                        Assert.That(presenter.Speech.Kind, Is.EqualTo(kind));
                        Assert.That(presenter.Speech.Text, Is.EqualTo(musing));
                        Assert.That(source.clip, Is.Not.Null, path);
                        Assert.That(source.clip, Is.SameAs(Resources.Load<AudioClip>(path)));
                        Assert.That(presenter.ResidentModelCount, Is.LessThanOrEqualTo(NpcCatalog.MaxActors));
                        presenter.StopLine();
                        Assert.That(source.clip, Is.Null);
                    }
                    Assert.That(presenter.PlayLine(person.id, kind, musing, NpcMood.Grateful, "nod"), Is.True);
                    presenter.StopLine();
                    yield return null;
                    Assert.That(source.clip, Is.Null);
                }
                presenter.enabled = false;
                Assert.That(presenter.ResidentModelCount, Is.Zero);
                Assert.That(presenter.VisibleCount, Is.Zero);
                Assert.That(presenter.Speech.Text, Is.Null);
                deadline = Time.realtimeSinceStartupAsDouble + 10;
                while (NpcWorldPresenter.ResidentResourceCount != 0 &&
                    Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That(NpcWorldPresenter.ResidentResourceCount, Is.Zero, "Retired native requests must drain.");
                presenter.enabled = true;
            }
            finally
            {
                sync.NpcFeedback -= Receive;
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
            var people = new[] { At(1, NpcKind.Veilpaw, 3), At(2, NpcKind.Nell, 2) };
            Assert.That(BlockiverseCreativeInputBridge.FindNpc(people, ray, 3, false, out var person), Is.True);
            Assert.That(person.Id, Is.EqualTo(2));
            Assert.That(BlockiverseCreativeInputBridge.FindNpc(people, ray, 1.5f, false, out _), Is.False);
            Assert.That(BlockiverseCreativeInputBridge.FindNpc(people, ray, 3, true, out _), Is.False,
                "A person between the hand and a hostile blocks the swing.");
            var blocked = people.Append(At(3, NpcKind.Artisan, 1)).ToArray();
            Assert.That(BlockiverseCreativeInputBridge.FindNpc(blocked, ray, 3, false, out _), Is.False);
            Assert.That(BlockiverseCreativeInputBridge.FindNpc(new[] { people[0] }, ray, 3, true, out _), Is.True);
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
            Assert.That(count, Is.EqualTo(System.Enum.GetValues(typeof(NpcKind)).Cast<NpcKind>().Sum(k => 3 * k.AppearanceCount())));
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
            Assert.That(a.Mesh.bindposeCount, Is.EqualTo((int)NpcRigArt.Joint.Count));
            Assert.That(a.Mesh.isReadable, Is.EqualTo(Application.isEditor));
            Assert.That(a.Mesh, Is.SameAs(b.Mesh));
            Assert.That(a.Surface, Is.SameAs(b.Surface));
            Assert.That(a.Pivots, Is.EqualTo(b.Pivots));
            if (!Application.isEditor) return;
            Assert.That(a.Mesh.uv.Length, Is.EqualTo(a.Mesh.vertexCount));
            Assert.That(a.Mesh.colors32.Length, Is.EqualTo(a.Mesh.vertexCount));
            // The metal bell is articulated at rigid hinges. The other actors
            // also blend surfaces through their bending joints.
            if (kind == NpcKind.Hollowbell)
                Assert.That(a.Mesh.boneWeights.Select(w => w.boneIndex0).Distinct().Count(), Is.GreaterThan(6));
            else
                Assert.That(a.Mesh.boneWeights.Any(w => w.weight1 > .01f), Is.True);
            Assert.That(a.Mesh.boneWeights.All(w => w.weight0 >= w.weight1 &&
                Mathf.Abs(w.weight0 + w.weight1 - 1) < .002f), Is.True);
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

        [TestCase(NpcAction.Idle)]
        [TestCase(NpcAction.Watch)]
        public void ListeningSuppressesInspectionOnlyDuringTheConversation(NpcAction action)
        {
            var rig = new NpcRig(null);
            try
            {
                const NpcKind kind = NpcKind.Nell;
                rig.SetModel(new NpcRigArt(kind, 0, 0));
                rig.UpdateView(new NpcView(1, kind, default, action, 0, 0, 10, 0), 0);
                var head = rig.Skin.bones[(int)NpcRigArt.Joint.Head];
                var listener = rig.HeadPosition + Vector3.forward;
                void Listen(float age) => rig.Attend(kind, listener, 1.4f, age, NpcMood.Grateful, false, false, .02f);
                Listen(0);
                var neutral = head.localRotation;
                Listen(2);
                Assert.That(Quaternion.Angle(head.localRotation, neutral), Is.LessThan(.2f));
                rig.Pose(kind, action, 1.4f, 2, false);
                Assert.That(Quaternion.Angle(head.localRotation, neutral), Is.GreaterThan(5));
            }
            finally { Object.Destroy(rig.Root.gameObject); }
        }

        [TestCase(NpcKind.Nell, true, false)]
        [TestCase(NpcKind.Bram, true, false)]
        [TestCase(NpcKind.Iri, true, false)]
        [TestCase(NpcKind.Della, false, false)]
        [TestCase(NpcKind.Clara, false, true)]
        [TestCase(NpcKind.Kate, true, false)]
        [TestCase(NpcKind.Mara, true, false)]
        [TestCase(NpcKind.Owen, true, false)]
        [TestCase(NpcKind.Tess, false, false)]
        [TestCase(NpcKind.Ben, true, false)]
        public void GreetingLeavesOccupiedHandsSteady(NpcKind kind, bool right, bool left)
        {
            var rig = new NpcRig(null);
            try
            {
                rig.SetModel(new NpcRigArt(kind, 0, 0));
                var bones = rig.Skin.bones;
                void Greet(string gesture) => rig.Converse(kind, rig.HeadPosition + Vector3.forward, 1,
                    .56f, NpcMood.Grateful, gesture, .6f, .02f);
                void Listen(float age, bool hearing, bool waiting) => rig.Attend(kind, rig.HeadPosition + Vector3.forward,
                    1, age, NpcMood.Grateful, hearing, waiting, .02f);
                Listen(0, false, false);
                var head = bones[(int)NpcRigArt.Joint.Head];
                var rest = head.localRotation;
                Listen(.77f, true, false);
                Assert.That(Quaternion.Angle(rest, head.localRotation), Is.GreaterThan(3));
                Listen(.45f, false, true);
                Assert.That(Quaternion.Angle(rest, head.localRotation), Is.GreaterThan(6));
                Assert.That(rig.Skin.GetBlendShapeWeight(4), Is.Zero);
                Listen(2, false, true);
                Assert.That(Quaternion.Angle(rest, head.localRotation), Is.LessThan(.2f));
                Greet("nod");
                var before = bones.Select(b => b.localRotation).ToArray();
                Greet("wave");
                float Angle(NpcRigArt.Joint joint) =>
                    Quaternion.Angle(bones[(int)joint].localRotation, before[(int)joint]);
                void Check(NpcRigArt.Joint joint, bool free)
                {
                    if (free) Assert.That(Angle(joint), Is.GreaterThan(15), joint.ToString());
                    else Assert.That(Angle(joint), Is.LessThan(.1f), joint.ToString());
                }
                Check(NpcRigArt.Joint.LeftArm, left);
                Check(NpcRigArt.Joint.LeftHand, left);
                Check(NpcRigArt.Joint.RightArm, right);
                Check(NpcRigArt.Joint.RightHand, right);
                if (!left && !right) Assert.That(Angle(NpcRigArt.Joint.Head), Is.GreaterThan(5));
            }
            finally
            {
                Object.Destroy(rig.Root.gameObject);
            }
        }

        [Test]
        public void AReusedRendererClearsThePreviousSpeakersMouthEvenAfterALowerDetailModel()
        {
            var rig = new NpcRig(null);
            try
            {
                rig.SetModel(new NpcRigArt(NpcKind.Nell, 0, 0));
                rig.Articulate(new NpcMouthPose(.9f, .6f));
                Assert.That(rig.Skin.GetBlendShapeWeight(8), Is.EqualTo(100));
                rig.SetModel(new NpcRigArt(NpcKind.Artisan, 0, 1));
                rig.SetModel(new NpcRigArt(NpcKind.Bram, 0, 0));
                for (int i = 0; i < rig.Skin.sharedMesh.blendShapeCount; i++)
                    Assert.That(rig.Skin.GetBlendShapeWeight(i), Is.Zero);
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
                        bool facial = level == 0 && kind.Named();
                        Assert.That(model.Mesh.blendShapeCount, Is.EqualTo(facial ? 9 : 0));
                        if (facial)
                        {
                            rig.Converse(kind, rig.HeadPosition + Vector3.forward, 1, .7f, NpcMood.Hurt, "still", .8f, .02f);
                            Assert.That(rig.Skin.GetBlendShapeWeight(0), Is.GreaterThan(95));
                            Assert.That(rig.Skin.GetBlendShapeWeight(4), Is.EqualTo(80).Within(.01f));
                            rig.Converse(kind, rig.HeadPosition + Vector3.forward, 2, .2f, NpcMood.Playful, "smile", 0, .02f);
                            Assert.That(rig.Skin.GetBlendShapeWeight(0), Is.Zero);
                            Assert.That(rig.Skin.GetBlendShapeWeight(3), Is.Positive);
                            Assert.That(rig.Skin.GetBlendShapeWeight(4), Is.Zero);
                            rig.Converse(kind, rig.HeadPosition + Vector3.forward, 2, .2f, NpcMood.Playful,
                                "smile", new NpcMouthPose(.4f, .8f, .1f, .05f), .02f);
                            Assert.That(rig.Skin.GetBlendShapeWeight(5), Is.EqualTo(80).Within(.01f));
                            Assert.That(rig.Skin.GetBlendShapeWeight(6), Is.EqualTo(10).Within(.01f));
                            Assert.That(rig.Skin.GetBlendShapeWeight(7), Is.EqualTo(5).Within(.01f));
                            rig.CloseMouth();
                            Assert.That(rig.Skin.GetBlendShapeWeight(3), Is.Positive);
                            for (int iShape = 4; iShape < 9; ++iShape)
                                Assert.That(rig.Skin.GetBlendShapeWeight(iShape), Is.Zero);
                            foreach (var (listening, thinking) in new[] { (false, false), (true, false), (false, true) })
                            {
                                rig.Attend(kind, rig.HeadPosition + Vector3.forward, 2.5f, .4f,
                                    NpcMood.Playful, listening, thinking, .02f);
                                for (int shape = 4; shape < 9; ++shape)
                                    Assert.That(rig.Skin.GetBlendShapeWeight(shape), Is.Zero, $"{kind} silent shape {shape}");
                            }
                        }
                        var p = new BlockPosition(5 + i, 1, 3);
                        rig.UpdateView(new NpcView(1, kind, p, NpcAction.Walk, 0, style, 0, 0), 2);
                        rig.Animate(2.1f, .016f);
                        for (int shape = 0; shape < model.Mesh.blendShapeCount; shape++)
                            Assert.That(rig.Skin.GetBlendShapeWeight(shape), Is.Zero);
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
