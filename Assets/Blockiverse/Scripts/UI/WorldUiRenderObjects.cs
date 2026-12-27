using Blockiverse.Core;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Blockiverse.UI
{
    // The title world has a clear stage. Respect opaque avatar depth there.
    // In gameplay a document may intersect a wall or the floor. Keep those
    // controls accessible, without another camera, depth copy or extra draw.
    public sealed class WorldUiRenderObjects : RenderObjects
    {
        CompareFunction applied;

        public static CompareFunction DepthFor(bool titleWorld) =>
            titleWorld ? CompareFunction.LessEqual : CompareFunction.Always;

        public override void Create()
        {
            // URP bakes the depth state into the pass in Create. Rebuild on a
            // world transition only, and never persist a runtime value to the asset.
            var configured = settings.depthCompareFunction;
            applied = DepthFor(BlockiverseRuntimeState.InTitleWorld);
            settings.depthCompareFunction = applied;
            try { base.Create(); }
            finally { settings.depthCompareFunction = configured; }
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (applied != DepthFor(BlockiverseRuntimeState.InTitleWorld)) Create();
            base.AddRenderPasses(renderer, ref renderingData);
        }
    }
}
