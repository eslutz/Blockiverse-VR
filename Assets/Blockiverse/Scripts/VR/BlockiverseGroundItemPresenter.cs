using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using UnityEngine;

namespace Blockiverse.VR
{
    [DisallowMultipleComponent]
    public sealed class BlockiverseGroundItemPresenter : MonoBehaviour
    {
        // No colliders, physics bodies, per-item Updates, or UI canvases in the voxel ray mask.
        const int MaxVisible = 24;
        const float DrawDistance = 10f;
        const float GripRadius = 0.19f;
        const float AimRadius = 0.115f;
        readonly List<SpriteRenderer> pool = new();
        readonly int[] indices = new int[MaxVisible];
        readonly float[] distances = new float[MaxVisible];
        BlockiverseItemIconLibrary icons;
        int visibleCount;

        public static long FindTarget(IReadOnlyList<GroundItemView> items, Vector3 head,
            Vector3 hand, Ray ray, float obstruction, bool directOnly)
        {
            long target = 0;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < items.Count; i++)
            {
                GroundItemView item = items[i];
                if ((item.Position - head).sqrMagnitude > MultiplayerSurvivalSync.PickupRadius * MultiplayerSurvivalSync.PickupRadius)
                    continue;

                float handDistance = (item.Position - hand).sqrMagnitude;
                if (handDistance <= GripRadius * GripRadius)
                {
                    // An item at the palm takes precedence over every ray intersection.
                    float score = handDistance - 1f;
                    if (score < closest)
                    {
                        closest = score;
                        target = item.Id;
                    }
                    continue;
                }
                if (directOnly)
                    continue;
                float depth = Vector3.Dot(item.Position - ray.origin, ray.direction);
                if (depth <= 0f || depth >= closest || depth > obstruction ||
                    (ray.GetPoint(depth) - item.Position).sqrMagnitude > AimRadius * AimRadius)
                    continue;
                closest = depth;
                target = item.Id;
            }
            return target;
        }

        public void ShowNearby(IReadOnlyList<GroundItemView> items, Transform head, long target)
        {
            if (!isActiveAndEnabled || items == null || items.Count == 0 || head == null ||
                !BlockiverseRuntimeState.AllowWorldInput || (icons == null && !TryGetComponent(out icons)))
            {
                Hide();
                return;
            }

            // Keep the closest items, prioritising the current target even in a crowded pile.
            int count = 0;
            Vector3 eye = head.position;
            for (int i = 0; i < items.Count; i++)
            {
                float d = (eye - items[i].Position).sqrMagnitude;
                if (d > DrawDistance * DrawDistance)
                    continue;
                if (items[i].Id == target)
                    d = -1f;
                int insert = count;
                while (insert > 0 && distances[insert - 1] > d)
                {
                    if (insert < MaxVisible)
                    {
                        distances[insert] = distances[insert - 1];
                        indices[insert] = indices[insert - 1];
                    }
                    insert--;
                }
                if (insert == MaxVisible)
                    continue;
                distances[insert] = d;
                indices[insert] = i;
                count = Mathf.Min(count + 1, MaxVisible);
            }

            int used = 0;
            for (int n = 0; n < count; n++)
            {
                GroundItemView item = items[indices[n]];
                var art = icons.ResolveArtwork(item.ItemId);
                Sprite sprite = art.Sprite;
                if (sprite == null)
                    continue;

                // The sprites live in world space, independently of the moving XR rig.
                // A scene change can destroy a sprite before the presenter is torn down.
                if (used == pool.Count)
                    pool.Add(null);
                SpriteRenderer view = pool[used];
                if (view == null)
                {
                    view = new GameObject("Dropped item").AddComponent<SpriteRenderer>();
                    pool[used] = view;
                }
                used++;
                if (!view.gameObject.activeSelf)
                    view.gameObject.SetActive(true);
                view.sprite = sprite;
                view.color = art.Tint;
                Vector3 direction = item.Position - eye;
                view.transform.SetPositionAndRotation(item.Position, direction.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(direction, head.up) : head.rotation);
                float width = item.Id == target ? 0.24f : 0.18f;
                view.transform.localScale = Vector3.one * (width / sprite.bounds.size.x);
            }
            HideAfter(used);
        }

        void HideAfter(int used)
        {
            for (int i = used; i < visibleCount; i++)
                if (pool[i] != null)
                    pool[i].gameObject.SetActive(false);
            visibleCount = used;
        }

        public void Hide() => HideAfter(0);

        void OnDisable() => Hide();

        void OnDestroy()
        {
            foreach (SpriteRenderer view in pool)
                if (view != null)
                    Destroy(view.gameObject);
        }
    }
}
