using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Main asset of a .bvskin. The importer builds these once, outside the player.
    // A hair change loads just that style. All its distances share the same atlas.
    public sealed class FieldModel : ScriptableObject
    {
        public Mesh[] levels;
        public Mesh[] grips;
        public Mesh[] sleeping;
        public Material surface;
    }
}
