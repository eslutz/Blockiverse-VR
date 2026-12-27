using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using UnityEngine;
using UnityEngine.Pool;

namespace Blockiverse.VR
{
    [DisallowMultipleComponent]
    public sealed class BlockiverseGroundItemPresenter : MonoBehaviour
    {
        // No colliders, physics bodies, per-item Updates, or UI canvases in the voxel ray mask.
        const int MaxVisible = 24;
        const float DrawDistance = 10f;
        const float GripRadius = 0.19f;
        internal const float AimRadius = 0.115f;
        readonly ObjectPool<Model> pool = new(() => new Model(), null, view => view.Hide(),
            view => view.Dispose(), defaultCapacity: MaxVisible, maxSize: MaxVisible);
        readonly Dictionary<long, Model> active = new(MaxVisible);
        readonly HashSet<long> chosen = new();
        readonly List<long> retired = new(MaxVisible);
        readonly int[] indices = new int[MaxVisible];
        readonly float[] distances = new float[MaxVisible];
        BlockiverseItemIconLibrary icons;
        long newest;
        bool initialized;

        public static GroundItemView FindTarget(IReadOnlyList<GroundItemView> items, Vector3 head,
            Vector3 hand, Ray ray, float obstruction, bool directOnly, BlockiverseGroundItemPresenter presenter = null)
        {
            GroundItemView target = default;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < items.Count; i++)
            {
                GroundItemView item = items[i];
                if ((item.Position - head).sqrMagnitude > MultiplayerSurvivalSync.PickupRadius * MultiplayerSurvivalSync.PickupRadius)
                    continue;

                // Reach and line-of-sight are independently validated at the
                // settled point by the host. Aim at the model during its fall.
                if (presenter != null)
                {
                    if (!presenter.active.TryGetValue(item.Id, out var view) || view.Root == null) continue;
                    item = new GroundItemView(item.Id, item.ItemId, view.DisplayPosition);
                }
                float handDistance = (item.Position - hand).sqrMagnitude;
                if (handDistance <= GripRadius * GripRadius)
                {
                    // An item at the palm takes precedence over every ray intersection.
                    float score = handDistance - 1f;
                    if (score < closest)
                    {
                        closest = score;
                        target = item;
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
                target = item;
            }
            return target;
        }

        public void ShowNearby(IReadOnlyList<GroundItemView> items, Transform head, long target, long other = 0)
        {
            if (!isActiveAndEnabled || items == null || head == null ||
                !BlockiverseRuntimeState.WorldRunning || (icons == null && !TryGetComponent(out icons)))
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
                if (items[i].Id == target || items[i].Id == other)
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

            chosen.Clear();
            for (int n = 0; n < count; ++n) chosen.Add(items[indices[n]].Id);
            retired.Clear();
            foreach (var pair in active)
                if (!chosen.Contains(pair.Key)) retired.Add(pair.Key);
            foreach (long key in retired)
            {
                pool.Release(active[key]);
                active.Remove(key);
            }

            for (int n = 0; n < count; ++n)
            {
                var item = items[indices[n]];
                bool existing = active.TryGetValue(item.Id, out var view);
                if (!existing) active.Add(item.Id, view = pool.Get());
                view.Bind(item.ItemId, icons);
                bool spawned = !existing && initialized && item.Id > newest;
                view.Place(item, existing, spawned, spawned ? Contact(items, item) : item.Position);
                view.Highlight(item.Id == target || item.Id == other);
            }
            for (int i = 0; i < items.Count; ++i)
                if (items[i].Id > newest) newest = items[i].Id;
            initialized = true;
        }

        // Host snapshots carry resting points. Reconstruct the short deflection
        // at spawn only, without running a competing simulation on each client.
        static Vector3 Contact(IReadOnlyList<GroundItemView> items, GroundItemView drop)
        {
            var end = drop.Position;
            var nearest = end;
            float best = .5f * .5f;
            for (int i = 0; i < items.Count; i++)
            {
                var other = items[i];
                if (other.Id >= drop.Id || Mathf.Abs(other.Position.y - end.y) > .001f ||
                    Mathf.Floor(other.Position.x) != Mathf.Floor(end.x) ||
                    Mathf.Floor(other.Position.z) != Mathf.Floor(end.z)) continue;
                float d = (other.Position - end).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                nearest = other.Position;
            }
            return nearest;
        }

        // Drop roots are stable in world space. The shared catalog owns meshes
        // and materials. Only dedicated tool prefabs need an Addressables lease.
        sealed class Model
        {
            public Transform Root;
            readonly EquippedToolAsset tool = new();
            MaterialPropertyBlock properties;
            BlockiverseItemIconLibrary icons;
            GameObject model;
            string id;
            Renderer surface;
            bool marked;
            Vector3 start, end;
            float began, duration;
            Quaternion restingRotation;
            Vector3 rollAxis;
            bool deflected;
            const float ImpactTime = .38f;

            public void Bind(string item, BlockiverseItemIconLibrary catalog, Transform parent = null)
            {
                if (Root == null)
                {
                    Clear();
                    Root = new GameObject(parent == null ? "Dropped item" : "Collected item").transform;
                    Root.SetParent(parent, false);
                }
                if (!Root.gameObject.activeSelf) Root.gameObject.SetActive(true);
                if (id == item && icons == catalog) return;
                Root.localScale = Vector3.one;
                Clear();
                id = item;
                icons = catalog;
                if (BlockiverseItemIconLibrary.IsTool(item)) tool.Request(item, Load);
                else Load(null);
            }

            void Load(GameObject prefab)
            {
                if (Root == null || icons == null) return;
                if (prefab != null) model = Instantiate(prefab, Root, false);
                else if (!icons.TryCreateHeldItem(id, Root, out model)) return;
                surface = model.GetComponentInChildren<Renderer>(true);
                if (surface == null) return;

                // Normalize once in the model's frame. The camera and the
                // equipped hand have no part in the orientation on the floor.
                bool block = BlockiverseItemIconLibrary.IsHeldBlock(id);
                model.transform.localRotation = block ? Quaternion.identity : Quaternion.Euler(74, 0, 0);
                model.transform.localPosition = Vector3.zero;
                var box = surface.localBounds;
                var matrix = Root.worldToLocalMatrix * surface.transform.localToWorldMatrix;
                var bounds = new Bounds(matrix.MultiplyPoint3x4(box.center), Vector3.zero);
                for (int i = 0; i < 8; ++i)
                {
                    var v = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                    bounds.Encapsulate(matrix.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, v)));
                }
                var size = bounds.size;
                float span = block ? .18f : prefab != null ? .23f : .20f;
                float scale = span / Mathf.Max(.001f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
                model.transform.localScale *= scale;
                model.transform.localPosition = -bounds.center * scale +
                    Vector3.up * (bounds.extents.y * scale - GroundItemStore.CenterHeight);
                ApplyTint();
            }

            public void Highlight(bool value)
            {
                if (value == marked) return;
                marked = value;
                ApplyTint();
            }

            void ApplyTint()
            {
                if (surface != null)
                    BlockiverseRayDefaults.SetPointerTint(surface, marked ? new Color(1.45f, 1.16f, .58f) : Color.white,
                        properties ??= new MaterialPropertyBlock());
            }

            public Vector3 DisplayPosition
            {
                get
                {
                    if (duration <= 0) return end;
                    float t = Mathf.Clamp01((Time.unscaledTime - began) / duration);
                    if (!deflected) return Vector3.LerpUnclamped(start, end, t * t);
                    if (t < ImpactTime)
                    {
                        float fall = t / ImpactTime;
                        return start - Vector3.up * (.17f * fall * fall);
                    }
                    float roll = (t - ImpactTime) / (1f - ImpactTime);
                    // Roll clear of the support before descending alongside it.
                    var p = Vector3.Lerp(start, end, Mathf.Min(1f, roll * 1.5f));
                    p.y = end.y + .23f * (1f - roll * roll) + .27f * roll * (1f - roll);
                    return p;
                }
            }

            public void Place(GroundItemView item, bool existing, bool spawned, Vector3 contact)
            {
                if (!existing || item.Position != end)
                {
                    var previous = existing ? DisplayPosition : item.Position;
                    end = item.Position;
                    start = end;
                    // Spawn and loss of support both finish at the host point.
                    // Streamed or restored stacks appear already settled.
                    deflected = false;
                    if (existing && previous.y > end.y) start = previous;
                    else if (spawned && !Physics.Raycast(end, Vector3.up, .5f,
                        BlockiverseProject.VoxelGroundLayerMask, QueryTriggerInteraction.Ignore))
                    {
                        start = contact + Vector3.up * .4f;
                        deflected = contact != end;
                        rollAxis = Vector3.Cross(Vector3.up, end - contact).normalized;
                    }
                    began = Time.unscaledTime;
                    duration = deflected ? .41f : Mathf.Min(.42f, Mathf.Sqrt((start.y - end.y) / 8f));
                    restingRotation = Quaternion.Euler(0, (item.Id * 137L) % 360, 0);
                    Root.rotation = restingRotation;
                }
                if (deflected)
                {
                    float t = Mathf.InverseLerp(ImpactTime, 1f, (Time.unscaledTime - began) / duration);
                    Root.rotation = Quaternion.AngleAxis(40f * Mathf.Sin(Mathf.PI * t), rollAxis) * restingRotation;
                    if (t >= 1f)
                    {
                        deflected = false;
                        Root.rotation = restingRotation;
                    }
                }
                var point = DisplayPosition;
                if (!Root.position.Equals(point)) Root.position = point;
            }

            public void Hide()
            {
                if (Root != null && Root.gameObject.activeSelf) Root.gameObject.SetActive(false);
                // A pooled root may outlive a world. Release pending loads and
                // active leases immediately. Catalog meshes remain shared.
                if (id != null && BlockiverseItemIconLibrary.IsTool(id)) Clear();
            }

            void Clear()
            {
                if (model != null)
                {
                    model.SetActive(false);
                    Destroy(model);
                }
                tool.Release();
                id = null;
                icons = null;
                model = null;
                surface = null;
                marked = false;
            }

            public void Dispose()
            {
                Clear();
                if (Root != null) Destroy(Root.gameObject);
            }
        }

        // A flight starts only on an accepted collection, using the same model
        // and material ownership as a grounded stack. No physics authority here.
        sealed class Flight
        {
            public readonly Model View = new();
            public Vector3 Origin;
            public BlockiverseControllerAnchor Destination;
            public float Start;
        }

        readonly Flight left = new(), right = new();

        internal void Summon(ItemId item, Vector3 from, BlockiverseControllerAnchor hand)
        {
            if (!isActiveAndEnabled || item.IsNone || hand == null || !hand.IsTracked ||
                icons == null && !TryGetComponent(out icons)) return;
            var flight = hand.Role == BlockiverseControllerRole.Left ? left : right;
            flight.View.Bind(item.Value, icons, transform);
            flight.Origin = from;
            flight.Destination = hand;
            flight.Start = Time.unscaledTime;
            Advance(flight);
        }

        void LateUpdate()
        {
            Advance(right);
            Advance(left);
        }

        static void Advance(Flight flight)
        {
            var root = flight.View.Root;
            if (root == null || !root.gameObject.activeSelf) return;
            float t = (Time.unscaledTime - flight.Start) / .23f;
            if (t >= 1 || flight.Destination == null || !flight.Destination.IsTracked ||
                !BlockiverseRuntimeState.AllowWorldInput)
            {
                flight.View.Hide();
                return;
            }
            var reach = flight.Destination.transform;
            root.position = Vector3.Lerp(flight.Origin, reach.position, t * t) + Vector3.up * (.42f * t * (1f - t));
            root.localScale = Vector3.one * Mathf.Lerp(1, .25f, t);
        }

        public void Hide()
        {
            foreach (var view in active.Values) pool.Release(view);
            active.Clear();
            initialized = false;
            newest = 0;
            left.View.Hide();
            right.View.Hide();
        }

        void OnDisable() => Hide();

        void OnDestroy()
        {
            Hide();
            pool.Dispose();
            left.View.Dispose();
            right.View.Dispose();
        }
    }
}
