using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Imported meshes and materials are owned by the FieldModel asset.
    // The presenter caches only a view of each requested appearance and LOD.
    public sealed class NpcRigArt
    {
        public enum Joint
        {
            Root, Back, Head, LeftArm, LeftHand, RightArm, RightHand,
            LeftLeg, LeftFoot, RightLeg, RightFoot, Tail, LeftEar, RightEar, Trim, Eyes,
            Tip, Brush, Jaw, LeftWrist, RightWrist, LeftAnkle, RightAnkle, Count
        }

        public static readonly Joint[] Parent =
        {
            Joint.Root, Joint.Root, Joint.Back, Joint.Back, Joint.LeftArm, Joint.Back, Joint.RightArm,
            Joint.Root, Joint.LeftLeg, Joint.Root, Joint.RightLeg, Joint.Root, Joint.Head, Joint.Head, Joint.Back, Joint.Head,
            Joint.Tail, Joint.Tip, Joint.Head, Joint.LeftHand, Joint.RightHand, Joint.LeftFoot, Joint.RightFoot
        };

        internal readonly NpcKind Kind;
        public const float HeadSupport = .083f;
        public readonly Mesh Mesh, Sleeping;
        public readonly Mesh LeftGrip, RightGrip;
        public readonly Vector3[] Pivots;
        public readonly Material Surface;

        internal static string ModelPath(NpcKind kind, int style) =>
            $"FieldModels/{NpcCatalog.Get(kind).Id}_{style}";

        // Editor review and synthetic pose tests can explicitly load a rig.
        public NpcRigArt(NpcKind kind, int variant, int lod) : this(kind, variant, lod,
            Resources.Load<FieldModel>(ModelPath(kind, Mathf.Clamp(variant, 0, kind.AppearanceCount() - 1)))) { }

        internal NpcRigArt(NpcKind kind, int variant, int lod, FieldModel source)
        {
            Kind = kind;
            string id = NpcCatalog.Get(kind).Id;
            int style = Mathf.Clamp(variant, 0, kind.AppearanceCount() - 1);
            if (!source || !source.surface || source.levels == null || source.levels.Length != 3)
                throw new System.InvalidOperationException($"Missing field model {id} style {style}.");
            Mesh = source.levels[Mathf.Clamp(lod, 0, 2)];
            if (source.sleeping?.Length == 3)
            {
                Sleeping = source.sleeping[Mathf.Clamp(lod, 0, 2)];
                if (!Application.isEditor && Sleeping.isReadable) Sleeping.UploadMeshData(true);
            }
            if (source.grips?.Length == 6)
            {
                int first = Mathf.Clamp(lod, 0, 2) * 2;
                LeftGrip = source.grips[first];
                RightGrip = source.grips[first + 1];
            }
            if (!Mesh || Mesh.bindposeCount != (int)Joint.Count)
                throw new System.InvalidOperationException($"Invalid rig for {id} style {style}, LOD {lod}.");
            Surface = source.surface;
            var poses = Mesh.bindposes;
            Pivots = new Vector3[poses.Length];
            for (int i = 0; i < poses.Length; i++) Pivots[i] = -poses[i].GetColumn(3);

            // The player animates transforms and blend weights. It never reads or
            // edits vertex buffers. Keep the source readable for editor art checks.
            if (!Application.isEditor && Mesh.isReadable) Mesh.UploadMeshData(true);
        }
    }
}
