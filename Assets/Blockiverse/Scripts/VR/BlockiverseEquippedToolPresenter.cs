using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Blockiverse.VR
{
    // Run after the remote rig has interpolated this frame's hand anchors. The local grip is
    // parented directly to the controller so before-render tracking updates still reach it.
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class BlockiverseEquippedToolPresenter : MonoBehaviour
    {
        BlockiverseInputRig inputRig;
        [SerializeField] MultiplayerSurvivalSync survival;
        SceneBinding<MultiplayerSurvivalSync> survivalBinding;
        SceneBinding<CreativeHotbar> creativeBinding;
        CreativeHotbar creative;
        SceneBinding<GlowwickLightManager> lightBinding;
        GlowwickLightManager lights;
        BlockId portable;
        BlockiverseItemIconLibrary icons;
        BlockiverseNetworkAvatarRig remoteRig;
        Transform remoteGrip;

        string selectedId;
        Transform grip;
        AsyncOperationHandle<GameObject> load;
        GameObject instance;
        bool attached;
        bool visible;
        bool attachedLeft;
        bool loadedToolPrefab;
        bool waitingForArtwork;
        float nextArtworkAttempt;

        public BlockiverseControllerAnchor ToolHand => inputRig != null ? inputRig.ToolHandAnchor : null;
        bool LeftGrip => remoteRig != null ? remoteRig.EquippedToolIsLeft
            : inputRig != null && inputRig.ActingHand == BlockiverseControllerRole.Left;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ListenForRemotePlayers()
        {
            // Also supports entering play with domain reload disabled.
            BlockiverseNetworkAvatarRig.RemoteClientRigSpawned -= AttachToRemote;
            BlockiverseNetworkAvatarRig.RemoteClientRigSpawned += AttachToRemote;
        }

        static void AttachToRemote(BlockiverseNetworkAvatarRig rig)
        {
            if (!rig.TryGetComponent(out BlockiverseEquippedToolPresenter presenter))
                presenter = rig.gameObject.AddComponent<BlockiverseEquippedToolPresenter>();

            presenter.remoteRig = rig;
            presenter.enabled = true;
            rig.RigDespawned -= presenter.HideDespawnedPlayer;
            rig.RigDespawned += presenter.HideDespawnedPlayer;
        }

        void HideDespawnedPlayer()
        {
            remoteRig.RigDespawned -= HideDespawnedPlayer;
            enabled = false;
        }

        void Awake()
        {
            inputRig = GetComponent<BlockiverseInputRig>();
            icons = GetComponent<BlockiverseItemIconLibrary>();
        }

        void LateUpdate()
        {
            if (remoteRig != null)
            {
                RefreshRemoteTool();
                UpdateLightGrip();
                return;
            }

            if (inputRig == null)
                return;

            survivalBinding.Resolve(this, ref survival);

            bool left = inputRig.ActingHand == BlockiverseControllerRole.Left;
            BlockiverseControllerAnchor hand = ToolHand;
            bool tracked = BlockiverseRuntimeState.AllowWorldInput && inputRig.isActiveAndEnabled &&
                           hand != null && inputRig.CanUseHand(inputRig.ActingHand) &&
                           !BlockiverseKeyboardHandVisibilityController.KeyboardVisible;
            string equipped = null;
            if (survival != null)
            {
                BlockId selected = BlockRegistry.Air;
                if (survival.CurrentMode == PlayerModeState.Creative)
                {
                    creativeBinding.Resolve(this, ref creative, FindObjectsInactive.Include);
                    if (creative != null) selected = creative.SelectedBlockId;
                }
                survival.SetLocalToolHand(left, tracked, selected);
                // A playable world can exist before its first save target is bound.
                // Only a return to the title route ends ownership of the equipment.
                if (BlockiverseRuntimeState.AllowWorldInput || !BlockiverseRuntimeState.InTitleWorld)
                    equipped = survival.LocalEquippedItemId;
            }
            Show(equipped, hand != null ? hand.transform : null, tracked);
            UpdateLightGrip();
        }

        void RefreshRemoteTool()
        {
            string id = remoteRig.EquippedToolId;
            if (id == null)
            {
                Show(null, null);
                return;
            }

            // The fallback hand anchors keep receiving poses under the INACTIVE proxy root
            // when the Meta avatar is visible. Mirror the grip outside that hierarchy.
            if (remoteGrip == null)
            {
                remoteGrip = new GameObject("Equipped Tool Grip").transform;
                remoteGrip.SetParent(transform, false);
            }
            Transform hand = remoteRig.EquippedToolIsLeft ? remoteRig.LeftHandAnchor : remoteRig.RightHandAnchor;
            remoteGrip.SetPositionAndRotation(hand.position, hand.rotation);
            Show(id, remoteGrip, remoteRig.HasFreshRemotePose && !remoteRig.EquippedToolHidden);
        }

        void Show(string id, Transform target, bool show = false)
        {
            visible = show && target != null;
            if (target == null)
                id = null;

            bool moved = grip != target;
            grip = target;
            if (id == selectedId && (!attached || instance != null))
            {
                // The same remote grip follows either hand. A role swap still needs a
                // fresh local pose even when the slot and item remain unchanged.
                if (instance != null && instance.activeSelf != visible)
                {
                    if (!visible && portable != BlockRegistry.Air && lights != null)
                        lights.PutAway(instance.transform);
                    instance.SetActive(visible);
                }
                if (instance != null && (moved || attachedLeft != LeftGrip))
                    AttachAtGrip();
                else if (waitingForArtwork && Time.unscaledTime >= nextArtworkAttempt)
                    ShowCatalogItem();
                return;
            }

            ReleaseTool();
            selectedId = id;
            if (id == null)
                return;

            if (!BlockiverseItemIconLibrary.IsTool(id))
            {
                ShowCatalogItem();
                return;
            }
            load = Addressables.LoadAssetAsync<GameObject>("equipped/" + id);
            load.Completed += OnLoaded;
        }

        void ShowCatalogItem()
        {
            if (icons == null)
                icons = FindAnyObjectByType<BlockiverseItemIconLibrary>();
            if (icons != null && icons.TryCreateHeldItem(selectedId, grip, out instance))
            {
                AttachAtGrip();
                return;
            }

            // A remote inventory update can arrive before the local rig has loaded.
            waitingForArtwork = true;
            nextArtworkAttempt = Time.unscaledTime + 0.5f;
        }

        void OnLoaded(AsyncOperationHandle<GameObject> completed)
        {
            if (!completed.Equals(load) || grip == null || !isActiveAndEnabled)
                return;
            if (completed.Status != AsyncOperationStatus.Succeeded)
            {
                Debug.LogWarning($"Could not load equipped tool '{selectedId}'.", this);
                ShowCatalogItem();
                return;
            }
            instance = Instantiate(completed.Result, grip, false);
            loadedToolPrefab = true;
            instance.name = selectedId;
            AttachAtGrip();
        }

        void AttachAtGrip()
        {
            instance.SetActive(visible);
            attached = true;
            attachedLeft = LeftGrip;
            waitingForArtwork = false;
            instance.transform.SetParent(grip, false);
            if (selectedId == "glowwick" || selectedId == "lumen_lamp")
            {
                portable = selectedId == "glowwick" ? BlockRegistry.Glowwick : BlockRegistry.LumenLamp;
                instance.transform.localScale = Vector3.one * HeldItemGeometry.GripScale(portable);
                if (portable == BlockRegistry.Glowwick)
                {
                    instance.transform.SetLocalPositionAndRotation(
                        Vector3.forward * (HeldItemGeometry.TorchLength * .22f),
                        HeldItemGeometry.ToolGripRotation(selectedId));
                }
                UpdateLightGrip();
                return;
            }
            if (!loadedToolPrefab)
            {
                // The fallback palm extends 80 mm above the grip. Rest the base of
                // the art there and turn its readable face toward the player.
                bool block = BlockiverseItemIconLibrary.IsHeldBlock(selectedId);
                float sign = attachedLeft ? -1f : 1f;
                instance.transform.SetLocalPositionAndRotation(
                    block ? new Vector3(0f, 0.141f, 0.028f) : new Vector3(0f, 0.122f, 0.038f),
                    block ? Quaternion.Euler(2f, sign * 19f, 0f) : Quaternion.Euler(18f, sign * 30f, 0f));
                return;
            }
            instance.transform.SetLocalPositionAndRotation(Vector3.zero, HeldItemGeometry.ToolGripRotation(selectedId));
            instance.transform.localScale = Vector3.one;
        }

        void UpdateLightGrip()
        {
            if (!visible || portable == BlockRegistry.Air || instance == null || grip == null) return;
            Transform model = instance.transform;
            if (portable == BlockRegistry.LumenLamp)
            {
                // The bail turns with the palm. Keep the body plumb when pointing
                // at a floor or wall, without a physics joint pulling on the hand.
                Vector3 across = Vector3.ProjectOnPlane(grip.right, Vector3.up);
                if (across.sqrMagnitude < .001f)
                    across = Vector3.ProjectOnPlane(grip.forward, Vector3.up);
                model.SetPositionAndRotation(grip.position - Vector3.up * HeldItemGeometry.LanternHandleHeight,
                    Quaternion.LookRotation(Vector3.Cross(across, Vector3.up), Vector3.up));
            }
            lightBinding.Resolve(this, ref lights);
            if (lights != null) lights.Carry(model, portable, remoteRig == null);
        }

        void ReleaseTool()
        {
            if (portable != BlockRegistry.Air && lights != null && instance != null)
                lights.PutAway(instance.transform);
            portable = BlockRegistry.Air;
            attached = false;
            loadedToolPrefab = false;
            waitingForArtwork = false;
            if (instance != null)
            {
                instance.SetActive(false);
                Destroy(instance);
                instance = null;
            }
            if (load.IsValid())
            {
                load.Completed -= OnLoaded;
                Addressables.Release(load);
                load = default;
            }
        }

        void OnDestroy()
        {
            if (remoteRig != null)
                remoteRig.RigDespawned -= HideDespawnedPlayer;
            if (remoteGrip != null)
                Destroy(remoteGrip.gameObject);
        }

        void OnDisable()
        {
            if (inputRig != null && survival != null)
                survival.SetLocalToolHand(false, false);
            selectedId = null;
            grip = null;
            ReleaseTool();
        }
    }
}
