using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed partial class CreativeInteractionController
    {
        PlacementPreview leftGhost, rightFrame, leftFrame;

        public void ShowHandPreviews(in InteractionAim right, in InteractionAim left)
        {
            CurrentTarget = right.Outline ?? left.Outline;
            if (placementPreview == null) return;
            if (!Blockiverse.Core.BlockiverseRuntimeState.AllowWorldInput)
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

        void ShowFrame(ref PlacementPreview frame, BlockPosition? cell, string name)
        {
            if (!cell.HasValue)
            {
                if (frame != null) frame.Hide();
                return;
            }
            if (frame == null) frame = placementPreview.Sibling(name);
            frame.ShowAt(cell.Value, true, BlockRegistry.Air, default, highlightTarget: true);
        }

        void ShowGhost(PlacementPreview preview, in InteractionAim aim)
        {
            if (aim.Ghost is not { } id) { preview.Hide(); return; }
            var cell = aim.Context.Placement;
            bool valid = aim.Decision.HasGhost;
            var support = valid ? ChunkMeshBuilder.LightSupport(world, registry, cell, id) : default;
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
