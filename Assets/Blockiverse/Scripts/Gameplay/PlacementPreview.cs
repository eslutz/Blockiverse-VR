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
        Mesh originalMesh;
        ChunkMeshBuilder.FixturePreview fixture;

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

        public void ShowAt(BlockPosition position, bool canPlace) =>
            ShowAt(position, canPlace, BlockRegistry.Air, default);

        internal void ShowAt(BlockPosition position, bool canPlace, BlockId id, BlockPosition support,
            bool highlightTarget = false)
        {
            bool shaped = meshFilter != null && ChunkMeshBuilder.HasFixtureMesh(id);
            if (shaped)
            {
                fixture ??= new ChunkMeshBuilder.FixturePreview();
                fixture.Update(id, support);
                if (meshFilter.sharedMesh != fixture.Mesh) meshFilter.sharedMesh = fixture.Mesh;
            }
            else if (fixture != null && meshFilter != null && meshFilter.sharedMesh != originalMesh)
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
                Color color = canPlace ? PlaceableColor : BlockedColor;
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
