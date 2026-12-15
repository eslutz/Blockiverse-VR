using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.MetaAvatars;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.VR;
using Oculus.Avatar2;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Unity.XR.CoreUtils;

namespace Blockiverse.Editor
{
    public static partial class BlockiverseProjectBootstrapper
    {
        static void EnsureXrRigLocomotion(GameObject rig, BlockiverseInputRig inputRig, XROrigin origin)
        {
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(rig);

            BlockiverseComfortSettings settings = rig.GetComponent<BlockiverseComfortSettings>();

            if (settings == null)
                settings = rig.AddComponent<BlockiverseComfortSettings>();

            // Comfort-first baseline. The motion tunneling vignette only renders during locomotion,
            // so the title/menu stays readable while every regenerated rig ships nausea reduction on
            // at a low strength for players who never open the comfort menu.
            settings.VignetteEnabled = true;
            settings.VignetteStrength = 0.3f;

            if (origin != null)
                origin.CameraYOffset = BlockiverseComfortSettings.FixedStandingEyeHeight;

            BlockiverseGlideBobController bobController = rig.GetComponent<BlockiverseGlideBobController>();

            if (bobController == null)
                bobController = rig.AddComponent<BlockiverseGlideBobController>();

            // Collision capsule so gravity/jumping land on the voxel terrain. Added before the body
            // transformer so it auto-binds a CharacterControllerBodyManipulator when it initializes.
            CharacterController characterController = rig.GetComponent<CharacterController>();

            if (characterController == null)
                characterController = rig.AddComponent<CharacterController>();

            BlockiverseInputRig.ConfigureCharacterController(characterController);

            // The shared walk cycle. Both the camera bob and the footstep cues read this one phase,
            // so the step always lands on the bob rather than drifting against it.
            BlockiverseGaitCycle gaitCycle = rig.GetComponent<BlockiverseGaitCycle>();

            if (gaitCycle == null)
                gaitCycle = rig.AddComponent<BlockiverseGaitCycle>();

            gaitCycle.Configure(characterController);
            SetSerializedReference(bobController, "gaitCycle", gaitCycle);
            SetSerializedReference(bobController, "inputRig", inputRig);
            SetSerializedReference(bobController, "xrOrigin", origin);
            SetSerializedReference(bobController, "comfortSettings", settings);

            // Underwater fog and camera clear. It lives on the rig (not the world root) because it
            // samples the head camera every frame; both rig entry paths reach this method, so there
            // is no second call site to forget.
            BlockiverseWaterView waterView = rig.GetComponent<BlockiverseWaterView>();

            if (waterView == null)
                waterView = rig.AddComponent<BlockiverseWaterView>();

            waterView.Configure(
                UnityEngine.Object.FindAnyObjectByType<CreativeWorldManager>(),
                origin != null ? origin.Camera : null);

            XRBodyTransformer bodyTransformer = rig.GetComponent<XRBodyTransformer>();

            if (bodyTransformer == null)
                bodyTransformer = rig.AddComponent<XRBodyTransformer>();

            bodyTransformer.xrOrigin = origin;

            LocomotionMediator mediator = rig.GetComponent<LocomotionMediator>();

            if (mediator == null)
                mediator = rig.AddComponent<LocomotionMediator>();

            // Gravity must exist before Jump: JumpProvider disables itself in Awake without a GravityProvider.
            GravityProvider gravityProvider = rig.GetComponent<GravityProvider>();

            if (gravityProvider == null)
                gravityProvider = rig.AddComponent<GravityProvider>();

            gravityProvider.mediator = mediator;
            gravityProvider.enabled = true;
            gravityProvider.useGravity = true;
            gravityProvider.useLocalSpaceGravity = true;
            // Solid terrain only, deliberately excluding the fluid layer. GravityProvider resolves
            // "grounded" with a PhysicsScene.SphereCast, and scene queries ignore
            // Collider.excludeLayers — so putting fluid in this mask makes water read as solid
            // ground and the player walks on lakes. Do not widen this to the targeting mask.
            gravityProvider.sphereCastLayerMask = GetInteractionLayerMask();
            gravityProvider.sphereCastTriggerInteraction = QueryTriggerInteraction.Ignore;

            // Swimming. After the gravity provider so it can register itself as an IGravityController
            // on enable: GravityProvider only auto-populates that list once, from components already
            // present, so a provider added later would never be consulted and the player would sink
            // at XRI's terminal velocity instead of swimming.
            BlockiverseSwimProvider swimProvider = rig.GetComponent<BlockiverseSwimProvider>();

            if (swimProvider == null)
                swimProvider = rig.AddComponent<BlockiverseSwimProvider>();

            SetSerializedReference(inputRig, "swimProvider", swimProvider);
            swimProvider.mediator = mediator;
            swimProvider.Configure(
                inputRig,
                null,
                gravityProvider,
                gaitCycle,
                origin != null && origin.Camera != null ? origin.Camera.transform : null);

            JumpProvider jumpProvider = rig.GetComponent<JumpProvider>();

            if (jumpProvider == null)
                jumpProvider = rig.AddComponent<JumpProvider>();

            jumpProvider.mediator = mediator;
            jumpProvider.jumpHeight = JumpHeightMeters;
            jumpProvider.disableGravityDuringJump = false;
            jumpProvider.unlimitedInAirJumps = false;
            jumpProvider.inAirJumpCount = 0;
            jumpProvider.jumpInput = MakeButtonReader(
                jumpProvider.jumpInput,
                "Jump",
                LoadInputActionReference(BlockiverseInputActionNames.RightHandMap, BlockiverseInputActionNames.PrimaryButton));

            TeleportationProvider teleport = rig.GetComponent<TeleportationProvider>();

            // Upgrade the stock provider on an existing rig. The rig, mediator and
            // comfort vignette are all rebound below during prefab generation.
            if (teleport != null && teleport.GetType() == typeof(TeleportationProvider))
                UnityEngine.Object.DestroyImmediate(teleport);
            if (teleport == null)
                teleport = rig.AddComponent<BlockiverseTeleportationProvider>();

            teleport.mediator = mediator;
            teleport.delayTime = 0.0f;

            ContinuousMoveProvider continuousMove = rig.GetComponent<ContinuousMoveProvider>();

            if (continuousMove == null)
                continuousMove = rig.AddComponent<ContinuousMoveProvider>();

            continuousMove.mediator = mediator;
            continuousMove.forwardSource = origin != null && origin.Camera != null ? origin.Camera.transform : rig.transform;
            continuousMove.enableStrafe = true;
            continuousMove.enableFly = false;
            continuousMove.moveSpeed = settings.ContinuousMoveSpeed;

            SnapTurnProvider snapTurn = rig.GetComponent<SnapTurnProvider>();

            if (snapTurn == null)
                snapTurn = rig.AddComponent<SnapTurnProvider>();

            snapTurn.mediator = mediator;
            snapTurn.turnAmount = settings.SnapTurnDegrees;
            snapTurn.enableTurnLeftRight = true;
            snapTurn.enableTurnAround = settings.SnapTurnAroundEnabled;
            snapTurn.delayTime = 0.0f;

            ContinuousTurnProvider continuousTurn = rig.GetComponent<ContinuousTurnProvider>();

            if (continuousTurn == null)
                continuousTurn = rig.AddComponent<ContinuousTurnProvider>();

            continuousTurn.mediator = mediator;

            BlockiverseHeightReset heightReset = rig.GetComponent<BlockiverseHeightReset>();

            if (heightReset == null)
                heightReset = rig.AddComponent<BlockiverseHeightReset>();

            heightReset.Configure(origin, settings);
            SetSerializedReference(heightReset, "bobController", bobController);
            inputRig.ConfigureLocomotion(teleport, snapTurn, heightReset, continuousMove, mediator, bodyTransformer, settings, continuousTurn, gravityProvider, jumpProvider, characterController);
            ConfigureDefaultLocomotionInputReferences(continuousMove, snapTurn, continuousTurn);

            BlockiverseAudioCuePlayer audioCuePlayer = rig.GetComponent<BlockiverseAudioCuePlayer>();
            inputRig.ConfigureTeleportFeedback(audioCuePlayer);
        }

        static void ConfigureDefaultLocomotionInputReferences(
            ContinuousMoveProvider continuousMove,
            SnapTurnProvider snapTurn,
            ContinuousTurnProvider continuousTurn)
        {
            if (continuousMove != null)
            {
                continuousMove.leftHandMoveInput = MakeVector2Reader(
                    continuousMove.leftHandMoveInput,
                    "Left Hand Move",
                    LoadInputActionReference(BlockiverseInputActionNames.LeftHandMap, BlockiverseInputActionNames.Move));
                continuousMove.rightHandMoveInput = MakeVector2Reader(
                    continuousMove.rightHandMoveInput,
                    "Right Hand Move",
                    null);
                EditorUtility.SetDirty(continuousMove);
            }

            if (snapTurn != null)
            {
                snapTurn.leftHandTurnInput = MakeVector2Reader(
                    snapTurn.leftHandTurnInput,
                    "Left Hand Snap Turn",
                    null);
                snapTurn.rightHandTurnInput = MakeVector2Reader(
                    snapTurn.rightHandTurnInput,
                    "Right Hand Snap Turn",
                    LoadInputActionReference(BlockiverseInputActionNames.RightHandMap, BlockiverseInputActionNames.Turn));
                EditorUtility.SetDirty(snapTurn);
            }

            if (continuousTurn != null)
            {
                continuousTurn.leftHandTurnInput = MakeVector2Reader(
                    continuousTurn.leftHandTurnInput,
                    "Left Hand Smooth Turn",
                    null);
                continuousTurn.rightHandTurnInput = MakeVector2Reader(
                    continuousTurn.rightHandTurnInput,
                    "Right Hand Smooth Turn",
                    LoadInputActionReference(BlockiverseInputActionNames.RightHandMap, BlockiverseInputActionNames.Turn));
                EditorUtility.SetDirty(continuousTurn);
            }
        }

        // ── Game menu system ─────────────────────────────────────────────────────────────────────
    }
}
