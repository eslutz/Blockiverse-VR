using Blockiverse.Gameplay;
using Blockiverse.Survival;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    static class JournalItemArt
    {
        public static BlockiverseItemIconLibrary.Artwork Resolve(BlockiverseItemIconLibrary library, ItemId id) =>
            library != null && !id.IsNone ? library.ResolveArtwork(id.Value) : default;

        public static void Apply(VisualElement target, BlockiverseItemIconLibrary.Artwork art, bool hideMissing = false)
        {
            if (target == null)
                return;
            bool hasSprite = art.Sprite != null;
            // An emptied or recycled slot must retain neither its old sprite nor its palette.
            target.style.backgroundImage = hasSprite
                ? new StyleBackground(art.Sprite) : new StyleBackground(StyleKeyword.None);
            target.style.unityBackgroundImageTintColor = hasSprite ? art.Tint : Color.white;
            if (hideMissing)
                target.style.visibility = hasSprite ? Visibility.Visible : Visibility.Hidden;
        }
    }
}
