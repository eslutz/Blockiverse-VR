using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Own only assets created for this hand. A scene unload or a tool preview
    // can destroy a rig directly without returning it to the presenter pool.
    [DisallowMultipleComponent]
    internal sealed class NpcWorkshopAssets : MonoBehaviour
    {
        internal Mesh mallet, tongs, pane;
        internal Material palette;

        void OnDestroy() => Release();

        internal void Release()
        {
            Dispose(palette);
            Dispose(mallet);
            Dispose(tongs);
            Dispose(pane);
            mallet = tongs = pane = null;
            palette = null;

            static void Dispose(Object asset)
            {
                if (asset == null) return;
                if (Application.isPlaying) Destroy(asset);
                else DestroyImmediate(asset);
            }
        }
    }
}
