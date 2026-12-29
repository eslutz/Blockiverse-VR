using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed class PlacementPreview : MonoBehaviour
    {
        static readonly int BaseColorProperty = Shader.PropertyToID("_BaseColor");
        static readonly int ColorProperty = Shader.PropertyToID("_Color");
        static readonly Color PlaceableColor = new(0.34f, 0.84f, 0.52f, 0.42f);
        static readonly Color BlockedColor = new(0.95f, 0.25f, 0.20f, 0.42f);

        [SerializeField] Renderer targetRenderer;

        MaterialPropertyBlock propertyBlock;
        Material ownedMaterial;
        MeshFilter meshFilter;
        Mesh originalMesh, frameMesh, crossedMesh;
        static readonly Color FrameColor = new(.98f, .85f, .50f, .86f);
        ChunkMeshBuilder.FixturePreview fixture;
        VoxelWorldRenderer worldRenderer;

        public bool IsVisible => gameObject.activeSelf;
        public BlockPosition CurrentPosition { get; private set; }

        public void Configure(Renderer renderer, bool ownsMaterial = false)
        {
            targetRenderer = renderer;
            if (ownsMaterial && renderer != null) ownedMaterial = renderer.sharedMaterial;
            meshFilter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
            originalMesh = meshFilter != null ? meshFilter.sharedMesh : null;
            Hide();
        }

        internal PlacementPreview Sibling(string name)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform.parent, false);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = targetRenderer.sharedMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.GetComponent<MeshFilter>().sharedMesh = originalMesh;
            var sibling = go.AddComponent<PlacementPreview>();
            sibling.Configure(renderer);
            return sibling;
        }

        // Each frame is one mesh. A blocked placement also has diagonal
        // strokes on every face, so it is legible without colour vision.
        Mesh BuildFrame(bool crossed)
        {
            var parts = new CombineInstance[crossed ? 24 : 12];
            int i = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                var orientation = axis == 0 ? Quaternion.identity :
                    axis == 1 ? Quaternion.Euler(0, 0, 90) : Quaternion.Euler(0, 90, 0);
                for (int a = -1; a <= 1; a += 2)
                for (int b = -1; b <= 1; b += 2)
                {
                    Bar(orientation * new Vector3(0, a * .5f, b * .5f), orientation, 1.01f);
                    if (crossed)
                        Bar(orientation * new Vector3(a * .5f, 0, 0),
                            orientation * Quaternion.Euler(45 * b, 0, 90), 1.4f);
                }
            }
            var mesh = new Mesh { name = crossed ? "Blocked placement" : "Block edges" };
            mesh.CombineMeshes(parts);
            return mesh;

            void Bar(Vector3 center, Quaternion rotation, float length)
            {
                float width = crossed ? .026f : .012f;
                parts[i++] = new CombineInstance
                {
                    mesh = originalMesh,
                    transform = Matrix4x4.TRS(center, rotation, new Vector3(length, width, width))
                };
            }
        }

        public void ShowAt(BlockPosition position, bool canPlace) =>
            ShowAt(position, canPlace, BlockRegistry.Air, default);

        internal void ShowAt(BlockPosition position, bool canPlace, BlockId id, BlockPosition support,
            bool highlightTarget = false)
        {
            bool shaped = meshFilter != null && ChunkMeshBuilder.HasShapedPreview(id);
            if (meshFilter != null && originalMesh != null && ((highlightTarget && !BlockState.IsStair(id)) || !canPlace))
            {
                var mesh = canPlace ? (frameMesh ??= BuildFrame(false)) : (crossedMesh ??= BuildFrame(true));
                if (meshFilter.sharedMesh != mesh) meshFilter.sharedMesh = mesh;
            }
            else if (shaped)
            {
                fixture ??= new ChunkMeshBuilder.FixturePreview();
                if (ChunkMeshBuilder.PortableLight(id) && worldRenderer == null)
                    worldRenderer = FindAnyObjectByType<VoxelWorldRenderer>();
                fixture.Update(id, support, worldRenderer == null || worldRenderer.GroveModels);
                if (meshFilter.sharedMesh != fixture.Mesh) meshFilter.sharedMesh = fixture.Mesh;
            }
            else if (meshFilter != null && meshFilter.sharedMesh != originalMesh)
                meshFilter.sharedMesh = originalMesh;

            CurrentPosition = position;
            transform.position = new Vector3(position.X + 0.5f, position.Y + 0.5f, position.Z + 0.5f);
            // Placeable fixtures rest directly on their support. A highlight
            // over an existing block must sit just outside its depth surface.
            float scale = highlightTarget || !canPlace ? 1.006f : shaped ? 1f : .98f;
            transform.localScale = Vector3.one * scale;
            gameObject.SetActive(true);

            if (targetRenderer != null)
            {
                targetRenderer.enabled = true;
                propertyBlock ??= new MaterialPropertyBlock();
                targetRenderer.GetPropertyBlock(propertyBlock);
                Color color = canPlace ? (highlightTarget ? FrameColor : PlaceableColor) : BlockedColor;
                if (highlightTarget && BlockState.IsStair(id)) color.a = .2f;
                propertyBlock.SetColor(BaseColorProperty, color);
                propertyBlock.SetColor(ColorProperty, color);
                targetRenderer.SetPropertyBlock(propertyBlock);
            }
        }

        public void Hide()
        {
            if (targetRenderer != null)
                targetRenderer.enabled = false;

            gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            Release(frameMesh);
            Release(crossedMesh);
            Release(fixture?.Mesh);
            Release(ownedMaterial);
        }

        static void Release(Object owned)
        {
            if (owned == null) return;
            if (Application.isPlaying) Destroy(owned);
            else DestroyImmediate(owned);
        }

        void Awake()
        {
            if (targetRenderer == null)
                targetRenderer = GetComponent<Renderer>();

            propertyBlock = new MaterialPropertyBlock();
        }
    }
}
