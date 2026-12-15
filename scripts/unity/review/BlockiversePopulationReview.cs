#if UNITY_EDITOR
// Copy to Assets/ only inside a disposable, idle simulator project. This fixture
// never belongs in the game assembly, the shipping project or the player profile.
using System;
using System.Collections;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.UI;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class BlockiversePopulationReview : MonoBehaviour
{
    static bool Enabled => !Application.isBatchMode &&
        Environment.GetEnvironmentVariable("BLOCKIVERSE_ENVIRONMENT_REVIEW") == "People";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Isolate()
    {
        if (!Enabled) return;
        BlockiversePlayerStorage.BeginTestRun();
        BlockiversePlayerStorage.SetInt(BlockiverseMenuController.ControllerMappingPopupSeenPrefKey, 1);
        BlockiversePlayerStorage.SetInt(BlockiverseMenuController.ComfortScreenSeenPrefKey, 1);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Attach()
    {
        if (Enabled && FindAnyObjectByType<BlockiversePopulationReview>() == null)
            new GameObject("Population review").AddComponent<BlockiversePopulationReview>();
    }

    static T Find<T>() where T : UnityEngine.Object => FindAnyObjectByType<T>(FindObjectsInactive.Include);

    static IEnumerator Until(Func<bool> ready, string step)
    {
        double end = Time.realtimeSinceStartupAsDouble + 60;
        while (!ready())
        {
            if (Time.realtimeSinceStartupAsDouble > end) throw new TimeoutException(step);
            yield return null;
        }
    }

    IEnumerator Start()
    {
        var menu = Find<BlockiverseMenuController>();
        yield return Until(() => menu.IsActiveScreen(MenuActions.TitleScreen), "Title");
        yield return null;
        menu.DispatchAction(MenuActions.TitleNewWorld);
        yield return Until(() => menu.IsActiveScreen(MenuActions.NewWorldScreen), "World options");
        var form = Find<NewWorldScreenController>().Root;
        form.Q<TextField>("bv-name-field").value = "Population review";
        form.Q<TextField>("bv-seed-field").value = "6401";
        menu.DispatchAction(MenuActions.NewWorldCreate);
        var world = Find<CreativeWorldManager>();
        var sync = Find<MultiplayerSurvivalSync>();
        var rig = Find<BlockiverseInputRig>();
        var origin = rig.GetComponent<XROrigin>();
        yield return Until(() => BlockiverseRuntimeState.AllowWorldInput && !rig.LocomotionSuppressed &&
            sync.Journal != null && world.Sites != null, "Survival population");
        yield return new WaitForSecondsRealtime(1);
        var clock = world.WorldTimeClock;
        bool wasEnabled = rig.CharacterController.enabled;
        rig.CharacterController.enabled = false;
        clock.SetTimeScale(0);
        clock.SetNormalizedTime(.25f);
        try
        {
            foreach (var kind in new[] { NpcKind.Nell, NpcKind.Della, NpcKind.Clara, NpcKind.Kate })
            {
                var a = sync.ExportPopulation().actors.Single(person => person.kind == kind);
                var offset = kind == NpcKind.Della ? new Vector3(0, 0, 2.25f) :
                    kind == NpcKind.Clara ? new Vector3(-.2f, 0, -2.45f) : new Vector3(0, 0, -2.25f);
                var pos = new Vector3(a.x + .5f, a.y + 1.55f, a.z + .5f) + offset;
                origin.MatchOriginUpCameraForward(Vector3.up, -offset.normalized);
                origin.MoveCameraToWorldLocation(pos);
                BlockiverseRigPlacement.NotifyRelocation(rig.transform);
                yield return null;
                if (!sync.TryInteractNpc(a.id, NpcRequest.Talk))
                    throw new InvalidOperationException($"Could not approach {kind} at {a.Feet}.");
                clock.RestoreElapsedTicks(clock.TotalElapsedTicks + NpcSimulation.Period);
                yield return new WaitForSecondsRealtime(1);
                Debug.Log($"[Population review] {kind} at {a.Feet}, camera {origin.Camera.transform.position}");
                yield return new WaitForSecondsRealtime(24);
                if (kind != NpcKind.Nell) continue;
                sync.InspectNpc(a.id);
                yield return null;
                Debug.Log("[Population review] Journal");
                yield return new WaitForSecondsRealtime(19);
                menu.ClosePeopleScreen();
                yield return null;
            }
            Debug.Log("[Population review] Finished");
        }
        finally
        {
            clock.SetTimeScale(1);
            rig.CharacterController.enabled = wasEnabled;
        }
    }
}
#endif
