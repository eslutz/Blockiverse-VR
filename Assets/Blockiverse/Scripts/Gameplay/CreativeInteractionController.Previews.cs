using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed partial class CreativeInteractionController
    {
        PlacementPreview leftGhost, rightFrame, leftFrame, regionFrame, otherRegion;

        public void ShowHandPreviews(in InteractionAim right, in InteractionAim left)
        {
            CurrentTarget = right.Outline ?? left.Outline;
            if (placementPreview == null) return;
            bool live = Blockiverse.Core.BlockiverseRuntimeState.AllowWorldInput;
            if (selectedFrom.HasValue && selectedTo.HasValue)
                DrawRegion(ref regionFrame, selectedFrom.Value, selectedTo.Value);
            else if (live && FirstCorner is { } start)
            {
                DrawRegion(ref regionFrame, start, right.Outline ?? left.Outline ?? start);
                if (left.Outline.HasValue && right.Outline.HasValue && left.Outline != right.Outline)
                    DrawRegion(ref otherRegion, start, left.Outline.Value);
                else if (otherRegion != null) otherRegion.Hide();
            }
            else ClearRegionFrames();
            if (!live)
            {
                HidePreview();
                return;
            }

            ShowFrame(ref rightFrame, right.Outline, "Right target");
            ShowFrame(ref leftFrame, right.Outline == left.Outline ? null : left.Outline, "Left target");
            ShowGhost(placementPreview, right);
            if (left.Ghost.HasValue && (!right.Ghost.HasValue || left.Context.Placement != right.Context.Placement))
            {
                if (leftGhost == null) leftGhost = placementPreview.Sibling("Left placement");
                ShowGhost(leftGhost, left);
            }
            else if (leftGhost != null) leftGhost.Hide();
        }

        void ClearRegionFrames()
        {
            if (regionFrame != null && regionFrame.gameObject.activeSelf) regionFrame.Hide();
            if (otherRegion != null && otherRegion.gameObject.activeSelf) otherRegion.Hide();
        }

        void DrawRegion(ref PlacementPreview frame, BlockPosition a, BlockPosition b)
        {
            if (frame == null) frame = placementPreview.Sibling("Region bounds");
            frame.ShowAt(a, true, BlockRegistry.Air, default, highlightTarget: true);
            var delta = new Vector3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            frame.transform.position += .5f * delta;
            frame.transform.localScale += new Vector3(Mathf.Abs(delta.x), Mathf.Abs(delta.y), Mathf.Abs(delta.z));
        }

        void ShowFrame(ref PlacementPreview frame, BlockPosition? cell, string name)
        {
            if (!cell.HasValue)
            {
                if (frame != null) frame.Hide();
                return;
            }
            if (frame == null) frame = placementPreview.Sibling(name);
            if (TryGetBlock(cell.Value, out var target) && BlockState.IsStair(target))
                frame.ShowAt(cell.Value, true, target, BlockState.StairDirection(world.GetBlockState(cell.Value)), highlightTarget: true);
            else frame.ShowAt(cell.Value, true, BlockRegistry.Air, default, highlightTarget: true);
        }

        void ShowGhost(PlacementPreview preview, in InteractionAim aim)
        {
            if (aim.Ghost is not { } id) { preview.Hide(); return; }
            var cell = aim.Context.Placement;
            bool valid = aim.Decision.HasGhost;
            if (aim.Context.PathPreview)
            {
                preview.ShowAt(cell, valid || aim.Context.Creative && aim.Context.CanSurface,
                    BlockRegistry.Air, default);
                preview.transform.position += Vector3.up * .505f;
                preview.transform.localScale = new Vector3(.98f, .012f, .98f);
                return;
            }
            var support = BlockState.Directional(id) ? BlockState.StairDirection(aim.PlacementState) :
                valid ? ChunkMeshBuilder.LightSupport(world, registry, cell, id) : default;
            preview.ShowAt(cell, valid, id, support);
        }

        void HideHandPreviews()
        {
            if (rightFrame != null) rightFrame.Hide();
            if (leftFrame != null) leftFrame.Hide();
            if (leftGhost != null) leftGhost.Hide();
        }

        void ReleaseHandPreviews()
        {
            Release(ref regionFrame);
            Release(ref otherRegion);
            Release(ref leftFrame);
            Release(ref rightFrame);
            Release(ref leftGhost);
            static void Release(ref PlacementPreview preview)
            {
                if (preview == null) return;
                if (Application.isPlaying) Destroy(preview.gameObject);
                else DestroyImmediate(preview.gameObject);
                preview = null;
            }
        }
    }
}
