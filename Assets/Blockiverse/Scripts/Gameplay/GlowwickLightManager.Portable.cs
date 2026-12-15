using System.Collections.Generic;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed partial class GlowwickLightManager
    {
        // The surface animation is up to 5 cm below the sampled mesh. Extinguish
        // on entry, then require a definite lift before relighting. This also
        // keeps centimetre-scale hand jitter from creating a train of ripples.
        const float LiftClearance = .06f;

        struct Carrier
        {
            public Transform Model;
            public BlockId Id;
            public bool Local;
            public Vector3? LastSample;
            public bool Wet;
            public MeshFilter Torch;
            public Mesh Dry;

            public void ResetContact()
            {
                if (Wet && Torch != null)
                    Torch.sharedMesh = Dry;
                LastSample = null;
                Wet = false;
            }
        }

        readonly List<Carrier> carriers = new();
        Mesh wetTorch;
        BlockiverseWaterView waterView;
        public Light CarriedLight { get; private set; }
        public BlockId CarriedBlock { get; private set; } = BlockRegistry.Air;
        public Transform MovingWick => CarriedBlock == BlockRegistry.Glowwick &&
            CarriedLight != null && CarriedLight.isActiveAndEnabled ? CarriedLight.transform : null;

        public void Carry(Transform model, BlockId id, bool local)
        {
            if (!bound || model == null || (id != BlockRegistry.Glowwick && id != BlockRegistry.LumenLamp))
                return;
            for (int i = 0; i < carriers.Count; i++)
            {
                if (carriers[i].Model != model) continue;
                if (carriers[i].Id == id && carriers[i].Local == local) return;
                RemoveCarrier(i);
                break;
            }
            var carrier = new Carrier { Model = model, Id = id, Local = local };
            if (id == BlockRegistry.Glowwick && model.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
            {
                // One alternative for every hand. Never tint the shared atlas or
                // rewrite the dry mesh used by other players and loose items.
                if (wetTorch == null)
                {
                    wetTorch = HeldItemGeometry.BuildBlock(id, out _, wetWick: true);
                    wetTorch.name = "Submerged Glowwick";
                    wetTorch.UploadMeshData(true);
                }
                carrier.Torch = filter;
                carrier.Dry = filter.sharedMesh;
            }
            carriers.Add(carrier);
        }

        void RemoveCarrier(int index)
        {
            var carrier = carriers[index];
            carrier.ResetContact();
            carriers.RemoveAt(index);
        }

        void ClearCarriers()
        {
            while (carriers.Count > 0)
                RemoveCarrier(carriers.Count - 1);
            if (wetTorch == null) return;
            if (Application.isPlaying)
                Destroy(wetTorch);
            else
                DestroyImmediate(wetTorch);
            wetTorch = null;
        }

        public void PutAway(Transform model)
        {
            for (int i = carriers.Count - 1; i >= 0; i--)
                if (carriers[i].Model == null || carriers[i].Model == model)
                    RemoveCarrier(i);
            if (CarriedLight != null)
                RefreshCarriers();
        }

        void LateUpdate()
        {
            if (carriers.Count != 0 || CarriedLight != null)
                RefreshCarriers();
        }

        void SampleWater(ref Carrier carrier, Vector3 point, BlockPosition cell)
        {
            // On exit retain the last actual water sample for the returning
            // ring. Re-check the lower probe in its own cell across chunk edges.
            bool wet = FluidSurface.TrySample(world, cell, point.x, point.y, point.z, out _);
            if (!wet && carrier.Wet)
            {
                Vector3 lower = point - Vector3.up * LiftClearance;
                if (FluidSurface.TrySample(world, VoxelWorldCoordinates.ToBlockPosition(lower),
                    lower.x, lower.y, lower.z, out _))
                {
                    wet = true;
                    point = lower;
                }
            }
            // Ignore a new grip, tracking recovery, a teleport and interpolated
            // peer poses. The view owns particle reduction and pool teardown.
            if (carrier.Local && wet != carrier.Wet && carrier.LastSample is Vector3 last &&
                (point - last).sqrMagnitude < 1f && waterView != null)
                waterView.EmitSurfaceContact(wet ? point : last);
            if (wet != carrier.Wet && carrier.Torch != null)
                carrier.Torch.sharedMesh = wet ? wetTorch : carrier.Dry;
            carrier.LastSample = point;
            carrier.Wet = wet;
        }

        // A moving light cannot use the static emitter reach baked into the
        // terrain. Give it the one real shadow slot, shared across all players.
        // Prioritise this player's hand, then the nearest visible peer.
        void RefreshCarriers()
        {
            if (!bound || world == null) return;
            Vector3 eye = ResolveViewerPosition();
            BlockId winner = BlockRegistry.Air;
            Vector3 socket = default;
            float best = float.PositiveInfinity;
            for (int i = carriers.Count - 1; i >= 0; i--)
            {
                var carrier = carriers[i];
                var model = carrier.Model;
                BlockId id = carrier.Id;
                bool local = carrier.Local;
                if (model == null)
                {
                    RemoveCarrier(i);
                    continue;
                }
                if (!model.gameObject.activeInHierarchy)
                {
                    carrier.ResetContact();
                    carriers[i] = carrier;
                    continue;
                }

                Vector3 point = HeldItemGeometry.LightSocket(model, id);
                var cell = VoxelWorldCoordinates.ToBlockPosition(point);
                if (!world.Bounds.Contains(cell) || blockRegistry.Get(world.GetBlock(cell)).BlocksLight)
                {
                    carrier.ResetContact();
                    carriers[i] = carrier;
                    continue;
                }
                if (local || id == BlockRegistry.Glowwick)
                {
                    SampleWater(ref carrier, point, cell);
                    carriers[i] = carrier;
                    if (carrier.Wet && id == BlockRegistry.Glowwick) continue;
                }
                // Every visible torch needs the correct wick, including peers
                // that do not own the one moving point light.
                float distance = (point - eye).sqrMagnitude;
                float range = blockRegistry.Get(id).EmissiveLight;
                if (!local && (distance >= best || distance >= range * range)) continue;
                best = local ? -1f : distance;
                winner = id;
                socket = point;
            }

            if (winner == BlockRegistry.Air)
            {
                if (CarriedLight == null) return;
                DestroyLight(CarriedLight);
                CarriedLight = null;
                CarriedBlock = BlockRegistry.Air;
                slotsDirty = true;
                RefreshShadowCasters();
                return;
            }

            if (CarriedLight == null)
            {
                if (lightsByPosition.Count >= MaxRuntimePointLights &&
                    TryFindFarthestLight(eye, out var farthest, out _))
                    CarriedLight = TakeLight(farthest);
                else
                {
                    var host = new GameObject("Carried light");
                    host.transform.SetParent(transform, false);
                    CarriedLight = host.AddComponent<Light>();
                }
                CarriedLight.type = LightType.Point;
                CarriedLight.renderMode = LightRenderMode.ForcePixel;
                CarriedLight.shadowNearPlane = .06f;
                CarriedLight.shadowStrength = 1;
                CarriedLight.shadows = LightShadows.Hard;
                RefreshShadowCasters();
            }

            if (winner != CarriedBlock)
            {
                CarriedBlock = winner;
                int level = blockRegistry.Get(winner).EmissiveLight;
                CarriedLight.color = LightColorForBlock(winner);
                CarriedLight.range = GetLightRange(level);
                CarriedLight.intensity = GetLightIntensity(level);
            }
            CarriedLight.transform.position = socket;
        }
    }
}
