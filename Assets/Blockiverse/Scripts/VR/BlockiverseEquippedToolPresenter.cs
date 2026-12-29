using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Blockiverse.VR
{
    // Hands, grounded stacks and pickup flights share the same Addressables
    // key and lifetime. A recycled view cannot receive an earlier request.
    sealed class EquippedToolAsset
    {
        AsyncOperationHandle<GameObject> handle;
        System.Action<GameObject> ready;

        public void Request(string id, System.Action<GameObject> callback)
        {
            Release();
            ready = callback;
            handle = Addressables.LoadAssetAsync<GameObject>("equipped/" + id);
            handle.Completed += OnLoaded;
        }

        void OnLoaded(AsyncOperationHandle<GameObject> completed)
        {
            if (!completed.Equals(handle)) return;
            ready?.Invoke(completed.Status == AsyncOperationStatus.Succeeded ? completed.Result : null);
        }

        public void Release()
        {
            ready = null;
            if (!handle.IsValid()) return;
            handle.Completed -= OnLoaded;
            Addressables.Release(handle);
            handle = default;
        }
    }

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
        BlockiverseItemIconLibrary icons;
        BlockiverseNetworkAvatarRig remoteRig;
        HandView left, right;
        BlockiverseHandLightDriver receiver;
        Blockiverse.MetaAvatars.BlockiverseMetaAvatarPresenter avatarInput;

        public BlockiverseControllerAnchor ToolHand => inputRig != null ? inputRig.ToolHandAnchor : null;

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
            if (!rig.TryGetComponent(out presenter.receiver))
                presenter.receiver = rig.gameObject.AddComponent<BlockiverseHandLightDriver>();
            presenter.receiver.Configure(rig, null);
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
            receiver = GetComponentInParent<BlockiverseHandLightDriver>();
            left = new HandView(this, true);
            right = new HandView(this, false);
            inputRig = GetComponent<BlockiverseInputRig>();
            avatarInput = GetComponent<Blockiverse.MetaAvatars.BlockiverseMetaAvatarPresenter>();
            icons = GetComponent<BlockiverseItemIconLibrary>();
        }

        void LateUpdate()
        {
            if (remoteRig != null)
            {
                left.RefreshRemote(remoteRig);
                right.RefreshRemote(remoteRig);
                return;
            }
            if (inputRig == null) return;
            survivalBinding.Resolve(this, ref survival);
            if (survival == null) return;
            bool primaryLeft = inputRig.ActingHand == BlockiverseControllerRole.Left;
            bool leftTracked = Tracked(BlockiverseControllerRole.Left);
            bool rightTracked = Tracked(BlockiverseControllerRole.Right);
            bool catalog = survival.CurrentMode == PlayerModeState.Creative;
            BlockId selected = BlockRegistry.Air;
            if (catalog)
            {
                creativeBinding.Resolve(this, ref creative, FindObjectsInactive.Include);
                if (creative != null) selected = creative.SelectedBlockId;
            }
            survival.SetLocalToolHand(primaryLeft, primaryLeft ? leftTracked : rightTracked, selected,
                primaryLeft ? rightTracked : leftTracked);
            Refresh(left, BlockiverseControllerRole.Left, leftTracked);
            Refresh(right, BlockiverseControllerRole.Right, rightTracked);

            bool Tracked(BlockiverseControllerRole hand) =>
                BlockiverseRuntimeState.AllowWorldInput && inputRig.isActiveAndEnabled &&
                inputRig.CanUseHand(hand) && !BlockiverseKeyboardHandVisibilityController.KeyboardVisible;

            void Refresh(HandView view, BlockiverseControllerRole role, bool tracked)
            {
                var anchor = inputRig.AnchorFor(role);
                string id = null;
                if (BlockiverseRuntimeState.AllowWorldInput || !BlockiverseRuntimeState.InTitleWorld)
                    id = catalog ? (role == inputRig.ActingHand ? survival.LocalEquippedItemId : null)
                        : survival.HandItem(role == BlockiverseControllerRole.Left);
                if (avatarInput != null)
                {
                    var curl = HeldItemGeometry.FingerCurl(tracked && anchor != null ? id : null, out var block);
                    avatarInput.SetHeldGrip(role == BlockiverseControllerRole.Left, curl, block,
                        relax: tracked && anchor != null && string.IsNullOrEmpty(id));
                }
                view.Show(id, anchor != null ? anchor.transform : null, tracked,
                    !catalog && id == "lantern" && survival.HandLanternEmpty(role == BlockiverseControllerRole.Left));
                view.UpdateLightGrip();
            }
        }

        internal bool TryFoodContact(bool isLeft, string equipped, out Vector3 contact) =>
            (isLeft ? left : right).TryFoodContact(equipped, out contact);

        void OnDestroy()
        {
            if (remoteRig != null) remoteRig.RigDespawned -= HideDespawnedPlayer;
            left?.Dispose();
            right?.Dispose();
        }

        void OnDisable()
        {
            if (inputRig != null && survival != null) survival.SetLocalToolHand(false, false);
            if (avatarInput != null)
            {
                avatarInput.SetHeldGrip(true, 0);
                avatarInput.SetHeldGrip(false, 0);
            }
            left?.Show(null, null);
            right?.Show(null, null);
        }

        sealed class HandView
        {
            readonly BlockiverseEquippedToolPresenter owner;
            readonly bool LeftGrip;
            BlockId portable;
            Transform remoteGrip;

            string selectedId;
            Transform grip;
            readonly EquippedToolAsset tool = new();
            GameObject instance;
            bool attached;
            bool visible;
            bool loadedToolPrefab;
            bool waitingForArtwork;
            float nextArtworkAttempt;

            public HandView(BlockiverseEquippedToolPresenter owner, bool left)
            {
                this.owner = owner;
                LeftGrip = left;
            }

            public void Dispose()
            {
                if (remoteGrip != null) Destroy(remoteGrip.gameObject);
            }

            public void RefreshRemote(BlockiverseNetworkAvatarRig remoteRig)
            {
                bool primary = LeftGrip == remoteRig.EquippedToolIsLeft;
                string id = primary ? remoteRig.EquippedToolId : remoteRig.OtherToolId;
                if (id == null)
                {
                    Show(null, null);
                    return;
                }

                // The fallback hand anchors keep receiving poses under the INACTIVE proxy root
                // when the Meta avatar is visible. Mirror the grip outside that hierarchy.
                if (remoteGrip == null)
                {
                    remoteGrip = new GameObject(LeftGrip ? "Equipped Tool Grip Left" : "Equipped Tool Grip Right").transform;
                    remoteGrip.SetParent(owner.transform, false);
                }
                Transform hand = LeftGrip ? remoteRig.LeftHandAnchor : remoteRig.RightHandAnchor;
                remoteGrip.SetPositionAndRotation(hand.position, hand.rotation);
                Show(id, remoteGrip, remoteRig.HasFreshRemotePose && !(primary ? remoteRig.EquippedToolHidden : remoteRig.OtherToolHidden),
                    id == "lantern" && (primary ? remoteRig.EquippedLanternEmpty : remoteRig.OtherLanternEmpty));
                UpdateLightGrip();
            }

            bool groveLight, lanternEmpty;

            public void Show(string id, Transform target, bool show = false, bool empty = false)
            {
                visible = show && target != null;
                if (target == null)
                    id = null;

                bool moved = grip != target;
                grip = target;
                bool profileChanged = lanternEmpty != empty || attached && (portable != BlockRegistry.Air || id is "lumen_lamp" or "lantern") &&
                    owner.icons != null && groveLight != owner.icons.GroveModels;
                if (!profileChanged && id == selectedId && (!attached || instance != null))
                {
                    if (instance != null && instance.activeSelf != visible)
                    {
                        if (!visible && portable != BlockRegistry.Air && owner.lights != null)
                            owner.lights.PutAway(instance.transform);
                        instance.SetActive(visible);
                    }
                    if (instance != null && moved)
                        AttachAtGrip();
                    else if (waitingForArtwork && Time.unscaledTime >= nextArtworkAttempt)
                        ShowCatalogItem();
                    return;
                }

                ReleaseTool();
                lanternEmpty = empty;
                selectedId = id;
                if (id == null)
                    return;

                if (!BlockiverseItemIconLibrary.IsTool(id))
                {
                    ShowCatalogItem();
                    return;
                }
                tool.Request(id, OnLoaded);
            }

            void ShowCatalogItem()
            {
                if (owner.icons == null)
                    owner.icons = FindAnyObjectByType<BlockiverseItemIconLibrary>();
                if (owner.icons != null && owner.icons.TryCreateHeldItem(selectedId, grip, out instance, lanternEmpty))
                {
                    AttachAtGrip();
                    return;
                }

                // A remote inventory update can arrive before the local rig has loaded.
                waitingForArtwork = true;
                nextArtworkAttempt = Time.unscaledTime + 0.5f;
            }

            void OnLoaded(GameObject prefab)
            {
                if (grip == null || !owner.isActiveAndEnabled)
                    return;
                if (prefab == null)
                {
                    Debug.LogWarning($"Could not load equipped tool '{selectedId}'.", owner);
                    ShowCatalogItem();
                    return;
                }
                instance = Instantiate(prefab, grip, false);
                loadedToolPrefab = true;
                instance.name = selectedId;
                AttachAtGrip();
            }

            Vector3? bite;

            public bool TryFoodContact(string equipped, out Vector3 contact)
            {
                contact = default;
                if (!visible || instance == null || !instance.activeInHierarchy || selectedId != equipped ||
                    bite is not { } point) return false;
                contact = instance.transform.TransformPoint(point);
                return true;
            }

            void AttachAtGrip()
            {
                if (owner.receiver == null) owner.receiver = owner.GetComponentInParent<BlockiverseHandLightDriver>();
                if (owner.receiver != null)
                    owner.receiver.BindHeld(LeftGrip, instance.GetComponentInChildren<Renderer>(true));
                instance.SetActive(visible);
                attached = true;
                waitingForArtwork = false;
                instance.transform.SetParent(grip, false);
                Bounds bounds = default;
                float artworkScale = 1f;
                if (!loadedToolPrefab)
                {
                    if (instance.TryGetComponent<MeshFilter>(out var filter)) bounds = filter.sharedMesh.bounds;
                    else if (instance.TryGetComponent<SpriteRenderer>(out var sprite))
                    {
                        bounds = sprite.sprite.bounds;
                        artworkScale = instance.transform.localScale.x;
                    }
                }
                groveLight = selectedId is "glowwick" or "lumen_lamp" or "lantern" or "everlight_lantern" && owner.icons != null && owner.icons.GroveModels;
                var profile = HeldItemGeometry.GripFor(selectedId, LeftGrip, bounds, loadedToolPrefab, artworkScale, groveLight);
                bite = profile.Bite;
                instance.transform.localScale = Vector3.one * profile.Scale;
                instance.transform.SetLocalPositionAndRotation(profile.Local.position, profile.Local.rotation);
                portable = selectedId == "glowwick" ? BlockRegistry.Glowwick :
                    selectedId == "lantern" ? BlockRegistry.Lantern :
                    selectedId == "everlight_lantern" ? BlockRegistry.EverlightLantern : BlockRegistry.Air;
                UpdateLightGrip();
            }

            public void UpdateLightGrip()
            {
                if (!visible || portable == BlockRegistry.Air || instance == null || grip == null) return;
                Transform model = instance.transform;
                if (portable != BlockRegistry.Glowwick)
                {
                    // The bail turns with the palm. Keep the body plumb when pointing
                    // at a floor or wall, without a physics joint pulling on the hand.
                    Vector3 across = Vector3.ProjectOnPlane(grip.right, Vector3.up);
                    if (across.sqrMagnitude < .001f)
                        across = Vector3.ProjectOnPlane(grip.forward, Vector3.up);
                    model.SetPositionAndRotation(grip.position - Vector3.up * HeldItemGeometry.HandleOffset(groveLight),
                        Quaternion.LookRotation(Vector3.Cross(across, Vector3.up), Vector3.up));
                }
                owner.lightBinding.Resolve(owner, ref owner.lights);
                if (lanternEmpty || owner.lights == null) return;
                bool local = owner.remoteRig == null;
                bool primary = local
                    ? owner.inputRig == null || LeftGrip == (owner.inputRig.ActingHand == BlockiverseControllerRole.Left)
                    : LeftGrip == owner.remoteRig.EquippedToolIsLeft;
                owner.lights.Carry(model, portable, local, primary);
            }

            void ReleaseTool()
            {
                if (portable != BlockRegistry.Air && owner.lights != null && instance != null)
                    owner.lights.PutAway(instance.transform);
                if (owner.receiver != null) owner.receiver.BindHeld(LeftGrip, null);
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
                tool.Release();
            }

        }
    }
}
