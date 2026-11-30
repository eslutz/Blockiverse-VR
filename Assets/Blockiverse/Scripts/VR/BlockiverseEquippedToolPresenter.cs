using Blockiverse.Core;
using Blockiverse.Networking;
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
        BlockiverseControllerAnchor leftHand;
        BlockiverseControllerAnchor rightHand;
        MultiplayerSurvivalSync survival;
        float nextSyncSearch;
        BlockiverseNetworkAvatarRig remoteRig;
        Transform remoteGrip;

        string selectedId;
        Transform grip;
        AsyncOperationHandle<GameObject> load;
        GameObject instance;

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
            if (inputRig == null)
                return;

            foreach (var hand in inputRig.GetComponentsInChildren<BlockiverseControllerAnchor>(true))
            {
                if (hand.Role == BlockiverseControllerRole.Left)
                    leftHand = hand;
                else if (hand.Role == BlockiverseControllerRole.Right)
                    rightHand = hand;
            }
        }

        void LateUpdate()
        {
            if (remoteRig != null)
            {
                RefreshRemoteTool();
                return;
            }

            if (inputRig == null)
                return;

            if (survival == null && Time.unscaledTime >= nextSyncSearch)
            {
                nextSyncSearch = Time.unscaledTime + 1f;
                survival = FindFirstObjectByType<MultiplayerSurvivalSync>();
            }

            bool left = inputRig.ActiveToolHand == BlockiverseControllerRole.Left;
            BlockiverseControllerAnchor hand = left ? leftHand : rightHand;
            bool tracked = inputRig.isActiveAndEnabled && hand != null && hand.isActiveAndEnabled &&
                           hand.IsTracked && !BlockiverseKeyboardHandVisibilityController.KeyboardVisible;
            if (survival != null)
                survival.SetLocalToolHand(left, tracked);
            Show(tracked && survival != null ? survival.LocalEquippedToolId : null, tracked ? hand.transform : null);
        }

        void RefreshRemoteTool()
        {
            string id = remoteRig.HasFreshRemotePose ? remoteRig.EquippedToolId : null;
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
            Show(id, remoteGrip);
        }

        void Show(string id, Transform target)
        {
            if (id == selectedId && target == grip)
                return;

            grip = target;
            if (id == selectedId)
            {
                if (instance != null)
                    AttachAtGrip();
                return;
            }

            ReleaseTool();
            selectedId = id;
            if (id == null || grip == null)
                return;

            load = Addressables.LoadAssetAsync<GameObject>("equipped/" + id);
            load.Completed += OnLoaded;
        }

        void OnLoaded(AsyncOperationHandle<GameObject> completed)
        {
            if (!completed.Equals(load) || grip == null || !isActiveAndEnabled)
                return;
            if (completed.Status != AsyncOperationStatus.Succeeded)
            {
                Debug.LogWarning($"Could not load equipped tool '{selectedId}'.", this);
                return;
            }
            instance = Instantiate(completed.Result, grip, false);
            instance.name = selectedId;
            AttachAtGrip();
        }

        void AttachAtGrip()
        {
            instance.transform.SetParent(grip, false);
            instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.transform.localScale = Vector3.one;
        }

        void ReleaseTool()
        {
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
