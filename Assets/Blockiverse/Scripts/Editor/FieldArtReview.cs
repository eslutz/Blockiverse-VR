using System;
using System.Collections.Generic;
using System.IO;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Blockiverse.Editor
{
    // Asset review uses the same meshes, rig, animation functions and shader as
    // NpcWorldPresenter. Nothing is added to Boot, and no save data is read.
    public sealed partial class FieldArtReview : IDisposable
    {
        static readonly string Folder = Path.GetFullPath("TestResults/Unity/CharacterPilot");
        static readonly NpcKind[] Cast = (NpcKind[])Enum.GetValues(typeof(NpcKind));
        readonly Scene scene;
        readonly Camera camera;
        readonly Light key;
        readonly NpcRig rig;
        readonly Mesh posed = new Mesh();
        readonly MeshRenderer preview;
        readonly MaterialPropertyBlock properties = new();
        readonly RenderTexture previous;
        RenderTexture target;
        Texture2D sheet;
        readonly List<Vector3> vertices = new();
        bool measuring;
        float sequenceSpan;

        FieldArtReview()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Field art review needs a graphics device.");
            Directory.CreateDirectory(Folder);
            previous = RenderTexture.active;
            scene = EditorSceneManager.NewPreviewScene();
            camera = Make<Camera>("Lens");
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.16f, .25f, .29f);
            camera.orthographic = true;
            camera.nearClipPlane = .02f;
            camera.farClipPlane = 30;
            key = Make<Light>("Key");
            key.type = LightType.Directional;
            key.intensity = 1;
            key.transform.rotation = Quaternion.Euler(35, 205, 0);
            rig = new NpcRig(null);
            SceneManager.MoveGameObjectToScene(rig.Root.gameObject, scene);
            // Editor batch capture can request many poses without advancing the
            // player loop. Sample the real skin explicitly so no frame uses stale bones.
            rig.Skin.enabled = false;
            preview = Make<MeshRenderer>("Current frame");
            preview.gameObject.AddComponent<MeshFilter>().sharedMesh = posed;
            preview.shadowCastingMode = ShadowCastingMode.Off;
            preview.receiveShadows = false;
        }

        T Make<T>(string name) where T : Component
        {
            var obj = new GameObject(name);
            SceneManager.MoveGameObjectToScene(obj, scene);
            return obj.AddComponent<T>();
        }

        void Format(int width, int height, int views)
        {
            ReleaseTarget();
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            camera.targetTexture = target;
            sheet = new Texture2D(width * views, height, TextureFormat.RGB24, false);
        }

        void Frame(int index, NpcKind kind, float yaw, Vector3 center, float span,
            float time = 2.4f, NpcAction action = NpcAction.Idle, float age = .4f,
            bool walking = false, float light = 1, float elevation = 3)
        {
            rig.SetLight(light);
            rig.Pose(kind, action, time, age, walking);
            DrawPose(index, kind, yaw, center, span, elevation);
        }

        void DrawPose(int index, NpcKind kind, float yaw, Vector3 center, float span, float elevation)
        {
            rig.Skin.BakeMesh(posed);
            posed.RecalculateBounds();
            preview.sharedMaterial = rig.Skin.sharedMaterial;
            rig.Skin.GetPropertyBlock(properties);
            preview.SetPropertyBlock(properties);
            if (!kind.Named() && !kind.Worker() && kind is not (NpcKind.Veilpaw or NpcKind.Tuftback))
            {
                // Use the same scale for every yaw of a long animal, including wings and tails.
                Bounds bind = rig.Skin.sharedMesh.bounds;
                center = bind.center;
                if (kind is NpcKind.KelpbackRay or NpcKind.Saltclaw or NpcKind.SaltfanShrimp or NpcKind.Reedwing or NpcKind.QuartzwingMoth or NpcKind.RiftSkimmer)
                    elevation += 19;
                float diameter = Mathf.Max(bind.size.x, bind.size.z);
                span = Mathf.Max(span, diameter * 1.17f * target.height / target.width);
            }
            var offset = Quaternion.Euler(-elevation, yaw, 0) * Vector3.forward * 4;
            camera.transform.position = center + offset;
            camera.transform.LookAt(center);
            if ((kind.Animal() || kind.Hostile()) && (measuring || sequenceSpan == 0))
            {
                // A bind pose misses sweeping forelimbs and wings at full
                // extension. Measure their actual projection in this camera.
                Vector3 x = camera.transform.right * ((float)target.height / target.width);
                Vector3 y = camera.transform.up;
                posed.GetVertices(vertices);
                float radius = 0;
                foreach (var vertex in vertices)
                {
                    var v = vertex - center;
                    radius = Mathf.Max(radius, Mathf.Abs(Vector3.Dot(x, v)));
                    radius = Mathf.Max(radius, Mathf.Abs(Vector3.Dot(y, v)));
                }
                span = Mathf.Max(span, radius * 2.14f);
                if (measuring)
                {
                    sequenceSpan = Mathf.Max(sequenceSpan, span);
                    return;
                }
            }
            camera.orthographicSize = Mathf.Max(sequenceSpan, span) * .5f;
            camera.Render();
            RenderTexture.active = target;
            sheet.ReadPixels(new Rect(0, 0, target.width, target.height), index * target.width, 0, false);
            RenderTexture.active = previous;
        }

        void Save(string file)
        {
            File.WriteAllBytes(Path.Combine(Folder, file + ".png"), sheet.EncodeToPNG());
        }

        void Select(NpcKind kind, int style = 0, int lod = 0)
        {
            var model = new NpcRigArt(kind, style, lod);
            if (!model.Surface || !model.Surface.shader.isSupported || ShaderUtil.ShaderHasError(model.Surface.shader))
                throw new InvalidOperationException($"Field model {kind} needs its imported surface shader.");
            rig.SetModel(model);
        }

        public static void Portrait()
        {
            using var booth = new FieldArtReview();
            booth.Clara();
        }

        public static void Capture()
        {
            NpcArtReview.RenderAll();
            using var booth = new FieldArtReview();
            booth.Clara();
            booth.CastSheets();
            foreach (var kind in Cast)
            {
                booth.Select(kind);
                booth.Views(kind);
                booth.Actions(kind);
                booth.WritePoses(kind);
            }
        }

        public static void Residents()
        {
            using var booth = new FieldArtReview();
            booth.CastSheets();
            foreach (var kind in Cast)
            {
                if (!kind.Named() && !kind.Worker()) continue;
                booth.Select(kind);
                booth.Views(kind);
                booth.Actions(kind);
            }
        }

        void CastSheets()
        {
            for (int row = 0; row < 2; row++)
            {
                bool portraits = row == 1;
                Format(portraits ? 452 : 394, portraits ? 524 : 812, NpcCatalog.PeopleCount);
                for (int i = 0; i < NpcCatalog.PeopleCount; i++)
                {
                    var kind = NpcCatalog.Residents[i];
                    float height = NpcCatalog.Get(kind).Height;
                    Select(kind);
                    Frame(i, kind, portraits ? -12 : -8, Vector3.up * height * (portraits ? .85f : .5f),
                        height * (portraits ? .345f : 1.106f), 2.6f + i * .31f);
                }
                Save(portraits ? "Resident-faces" : "Residents");
            }
            foreach (var kind in Cast)
            {
                if (!kind.ChangesHair() && !kind.Worker()) continue;
                bool hair = kind.ChangesHair();
                float height = NpcCatalog.Get(kind).Height;
                Format(hair ? 546 : 322, hair ? 584 : 656, kind.AppearanceCount());
                for (int i = 0; i < kind.AppearanceCount(); i++)
                {
                    Select(kind, i);
                    Frame(i, kind, hair ? -43 : -15, Vector3.up * height * (hair ? .826f : .5f),
                        height * (hair ? .408f : 1.094f), 2.42f + i * .36f);
                }
                Save(NpcCatalog.Get(kind).Id + "-styles");
            }
        }

        // The usual turnarounds normalize each actor to fill the frame. For
        // silhouettes, keep one floor and a metre on screen the same size.
        public static void Inn()
        {
            using var booth = new FieldArtReview();
            booth.CastSheets();
            var cast = new[] { NpcKind.Della, NpcKind.Mara, NpcKind.Owen, NpcKind.Bram };
            booth.Format(448, 880, cast.Length);
            for (int i = 0; i < cast.Length; ++i)
            {
                booth.Select(cast[i]);
                booth.Frame(i, cast[i], -12, Vector3.up * .94f, 2.024f, elevation: 0);
            }
            booth.Save("Copper-Kettle");
            booth.Format(440, 490, cast.Length);
            for (int i = 0; i < cast.Length; ++i)
            {
                booth.Select(cast[i]);
                float height = NpcCatalog.Get(cast[i]).Height;
                booth.Frame(i, cast[i], i % 2 == 0 ? 21 : -21, Vector3.up * (.863f * height),
                    .56f, 2.38f, NpcAction.Talk, elevation: 1);
            }
            booth.Save("Copper-Kettle-faces");
            foreach (var kind in new[] { NpcKind.Mara, NpcKind.Owen })
            {
                booth.Select(kind);
                booth.Views(kind);
                booth.Actions(kind);
                booth.WritePoses(kind);
                var face = Vector3.up * (.875f * NpcCatalog.Get(kind).Height);
                booth.Format(480, 510, 4);
                booth.Frame(0, kind, -74, face, .49f, elevation: 1);
                booth.Frame(1, kind, -131, face, .49f, elevation: 13);
                booth.Frame(2, kind, 179, face, .49f, elevation: -3);
                booth.Frame(3, kind, 39, face, .49f, elevation: 48);
                booth.Save(NpcCatalog.Get(kind).Id + "-hair");
            }
        }

        public static void Selected()
        {
            using var booth = new FieldArtReview();
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-fieldModels");
            if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Pass -fieldModels followed by the model IDs.");
            string[] selected = args[index + 1].Split(',');
            foreach (var kind in Cast)
            {
                if (Array.IndexOf(selected, NpcCatalog.Get(kind).Id) < 0) continue;
                booth.Select(kind);
                booth.Views(kind);
                booth.Actions(kind);
                booth.WritePoses(kind);
            }
        }

        public static void Wildlife()
        {
            using var booth = new FieldArtReview();
            foreach (var kind in Cast)
            {
                if (!kind.Animal() && !kind.Hostile()) continue;
                booth.Select(kind);
                booth.Views(kind);
                booth.Actions(kind);
            }
        }

        static float Span(NpcKind kind)
        {
            float height = NpcCatalog.Get(kind).Height;
            return kind switch
            {
                NpcKind.Veilpaw => 1.54f,
                NpcKind.Sailbill or NpcKind.Reedcaller => height * 1.22f,
                _ => height * 1.14f
            };
        }

        static NpcAction Signature(NpcKind kind) => kind switch
        {
            NpcKind.Kate => NpcAction.Guard,
            NpcKind.Siftfoot => NpcAction.Dig,
            NpcKind.GloamSnail => NpcAction.Cower,
            NpcKind.Chimehorn or NpcKind.Reedcaller => NpcAction.Warn,
            _ when kind.Hostile() => NpcAction.Telegraph,
            _ when kind.Animal() => NpcAction.Graze,
            _ when kind.Worker() => NpcAction.Work,
            _ => NpcAction.Talk
        };

        void Clara()
        {
            var kind = NpcKind.Clara;
            Select(kind);
            Format(592, 736, 3);
            var face = new Vector3(0, 1.535f, .023f);
            Frame(0, kind, 1, face, .386f, elevation: 0);
            Frame(1, kind, -38, face, .386f, elevation: 0);
            Frame(2, kind, 88, face, .386f, elevation: 0);
            Save("Clara-face");
            Format(548, 760, 3);
            for (int i = 0; i < 3; i++)
                Frame(i, kind, i == 0 ? 0 : i == 1 ? -37 : 91, Vector3.up * 1.298f, .902f);
            Save("Clara-fit");
            Format(582, 748, 3);
            var shoulder = new Vector3(0, 1.374f, .018f);
            Frame(0, kind, -88, shoulder, .749f, elevation: 1);
            Frame(1, kind, 53, shoulder, .749f, elevation: 1);
            Frame(2, kind, -148, shoulder, .749f, elevation: 4);
            Save("Clara-shoulder");
            Format(784, 560, 2);
            var collar = new Vector3(0, 1.216f, .1f);
            Frame(0, kind, 0, collar, .404f, elevation: 7);
            Frame(1, kind, 40, collar, .404f, elevation: 24);
            Save("Clara-neckline");
            Format(616, 718, 3);
            var fitting = new Vector3(0, 1.302f, .052f);
            Frame(0, kind, 86, fitting, .604f, elevation: 49);
            Select(kind, 1);
            Frame(1, kind, 76, new Vector3(.095f, 1.26f, .041f), .454f, elevation: 31);
            Frame(2, kind, 144, new Vector3(.085f, 1.241f, -.008f), .52f, elevation: 22);
            Save("Clara-construction");
            Format(574, 590, 3);
            var armhole = new Vector3(-.115f, 1.182f, .005f);
            Frame(0, kind, -64, armhole, .571f, 2, NpcAction.Talk);
            Frame(1, kind, -108, armhole, .571f, .53f, NpcAction.Work);
            Frame(2, kind, -132, armhole, .571f, .86f, NpcAction.Celebrate, .5f, elevation: -9);
            Save("Clara-sleeves");
            Format(548, 516, 3);
            var cuff = new Vector3(.162f, 1.106f, .098f);
            Frame(0, kind, 68, cuff, .457f, elevation: -4);
            Frame(1, kind, 38, cuff, .482f, .51f, NpcAction.Work, elevation: 5);
            Frame(2, kind, 119, cuff, .49f, .84f, NpcAction.Talk, elevation: -12);
            Save("Clara-cuffs");
            Format(526, 618, 3);
            for (int i = 0; i < 3; i++)
            {
                Select(kind, 1, i);
                Frame(i, kind, 23, new Vector3(0, 1.214f, .015f), .764f, elevation: 11);
            }
            Save("Clara-detail-levels");
            Format(440, 540, 4);
            for (int i = 0; i < 4; i++)
            {
                Select(kind, i);
                Frame(i, kind, i == 1 ? -39 : i == 2 ? -60 : 18, Vector3.up * 1.414f, .66f);
            }
            Save("Clara-hair");
            Select(kind);
            Format(416, 470, 4);
            for (int i = 0; i < 4; i++)
                Frame(i, kind, 0, face, .334f, new[] { .28f, .37f, .41f, .59f }[i], NpcAction.Talk);
            Save("Clara-expression");
        }

        void Views(NpcKind kind)
        {
            string id = NpcCatalog.Get(kind).Id;
            bool human = kind.Named() || kind.Worker();
            bool cat = kind == NpcKind.Veilpaw;
            var center = Vector3.up * (NpcCatalog.Get(kind).Height * .5f);
            if (cat) center.z -= .158f;
            float span = Span(kind);
            Format(human ? 570 : 784, human ? 906 : 536, 3);
            Frame(0, kind, 0, center, span);
            Frame(1, kind, -41, center, span);
            Frame(2, kind, 90, center, cat ? 1.53f : span);
            Save(id + "-views");
            if (kind.Named())
            {
                float height = NpcCatalog.Get(kind).Height;
                Format(616, 728, 3);
                for (int i = 0; i < 3; i++)
                    Frame(i, kind, i == 0 ? 0 : i == 1 ? -36 : 83,
                        Vector3.up * (.858f * height), .33f * height, elevation: 1);
                Save(id + "-portrait");
            }
            if (kind == NpcKind.Kate)
            {
                Format(474, 526, 4);
                Vector3 focus = Vector3.up * 1.556f;
                Frame(0, kind, 0, focus, .456f, elevation: 0);
                Frame(1, kind, -32, focus, .456f, 1.71f, NpcAction.Talk, elevation: 2);
                Frame(2, kind, 22, focus, .456f, 2.26f, NpcAction.Talk, elevation: 4);
                Frame(3, kind, 61, focus, .456f, 1.34f, NpcAction.Guard, elevation: 1);
                Save("Kate-expression");
                Format(486, 551, 4);
                Frame(0, kind, -31, focus, .452f, .083f, elevation: 2);
                Frame(1, kind, -61, new Vector3(-.098f, 1.599f, .004f), .116f, .083f, elevation: 2);
                Frame(2, kind, 63, new Vector3(.098f, 1.599f, .004f), .116f, .083f, elevation: 2);
                Frame(3, kind, 31, focus, .452f, .083f, elevation: 2);
                Save("Kate-piercings");
                var ear = new Vector3(.098f, 1.602f, .004f);
                Format(387, 443, 4);
                for (int i = 0; i < 4; i++)
                    Frame(i, kind, 43 + 21 * i, ear, .089f, .083f, elevation: i == 3 ? 18 : 2);
                Save("Kate-bar");
                var clasp = new Vector3(-.045f, 1.324f, .118f);
                Format(450, 460, 4);
                Frame(0, kind, 26, clasp, .41f, elevation: 3);
                Frame(1, kind, -24, clasp, .41f, elevation: 19);
                Frame(2, kind, 54, clasp, .41f, .95f, NpcAction.Guard, elevation: 6);
                Frame(3, kind, 3, clasp, .41f, .65f, NpcAction.Celebrate, .45f, elevation: 10);
                Save("Kate-baldric");
                var tunic = new Vector3(0, 1.323f, .107f);
                Format(525, 496, 3);
                Frame(0, kind, 0, tunic, .36f, .083f, elevation: 74);
                Frame(1, kind, 0, tunic, .415f, .083f, elevation: 18);
                Frame(2, kind, 38, tunic, .405f, .083f, elevation: 14);
                Save("Kate-tunic");
                Format(534, 636, 4);
                Frame(0, kind, 9, Vector3.up * 1.342f, 1.015f);
                Frame(1, kind, 53, Vector3.up * 1.342f, 1.015f);
                Frame(2, kind, 92, Vector3.up * 1.342f, 1.015f);
                Frame(3, kind, 35, new Vector3(.25f, 1.04f, .02f), .754f);
                Save("Kate-details");
                Format(404, 692, 4);
                for (int i = 0; i < 3; i++)
                    Frame(i, kind, 12 + 58 * i, new Vector3(.265f, 1.056f, .03f), .83f);
                Frame(3, kind, 82, new Vector3(.298f, .755f, .073f), .23f);
                Save("Kate-serpent");
            }
            if (kind is NpcKind.Nell or NpcKind.Della or NpcKind.Clara)
            {
                // Keep a straight-on and elevated view of the same neckline.
                float height = NpcCatalog.Get(kind).Height;
                bool clara = kind == NpcKind.Clara;
                var focus = new Vector3(0, height * (clara ? .715f : .735f), .105f);
                Format(476, 478, 3);
                Frame(0, kind, 0, focus, .55f, elevation: 4);
                Frame(1, kind, 38, focus, .55f, .85f, NpcAction.Talk, elevation: 13);
                Frame(2, kind, 0, focus, .416f, elevation: 62);
                Save(id + "-fit");
            }
            if (kind == NpcKind.Mara)
            {
                // Compare the gathered blouse with the apron at the waist.
                var waist = new Vector3(0, 1.004f, .086f);
                Format(542, 658, 3);
                Frame(0, kind, 0, waist, .756f, elevation: 1);
                Frame(1, kind, 35, waist, .763f, .85f, NpcAction.Talk, elevation: 6);
                Frame(2, kind, -13, new Vector3(0, .913f, .105f), .463f, .76f, NpcAction.Work, elevation: -8);
                Save(id + "-fit");
            }
            if (kind == NpcKind.Iri)
            {
                var pack = new Vector3(0, 1.145f, -.175f);
                Format(456, 536, 4);
                Frame(0, kind, 180, pack, .8f);
                Frame(1, kind, 127, pack, .88f, .52f, NpcAction.Walk, walking: true);
                Frame(2, kind, -93, pack, .88f, .93f, NpcAction.Work);
                Frame(3, kind, -152, pack, .76f, elevation: 45);
                Save(id + "-pack");
            }
            if (kind.Worker())
            {
                Format(442, 468, 3);
                var focus = new Vector3(0, NpcCatalog.Get(kind).Height * .69f, .025f);
                int[] styles = { 0, 3, 4 };
                for (int i = 0; i < styles.Length; i++)
                {
                    Select(kind, styles[i]);
                    Frame(i, kind, i == 0 ? 0 : i == 1 ? -48 : 137, focus, .807f, .71f, NpcAction.Work);
                }
                Save(id + "-fit");
            }
            Format(human ? 538 : 680, human ? 863 : 500, 3);
            for (int i = 0; i < 3; i++)
            {
                Select(kind, 0, i);
                Frame(i, kind, -25, center, span);
            }
            Save(id + "-lods");
        }

        void Actions(NpcKind kind)
        {
            bool human = kind.Named() || kind.Worker(), cat = kind == NpcKind.Veilpaw;
            Select(kind);
            var moves = kind.Worker() ? new[] { NpcAction.Work, NpcAction.Rest, NpcAction.Warn, NpcAction.Walk } :
                human ? new[] { NpcAction.Talk, NpcAction.Work, NpcAction.Celebrate, NpcAction.Walk } :
                kind.Hostile() ? new[] { NpcAction.Stalk, Signature(kind), NpcAction.Strike, NpcAction.Retreat } :
                new[] { NpcAction.Watch, NpcAction.Follow, Signature(kind), NpcAction.Rest };
            Format(human ? 430 : 556, human ? 632 : 396, 4);
            for (int i = 0; i < moves.Length; i++)
            {
                var target = Vector3.up * (.5f * NpcCatalog.Get(kind).Height);
                if (cat) target.z -= .117f;
                Frame(i, kind, human ? i == 1 ? -83 : 25 : i == 2 ? 74 : -31, target,
                    Span(kind) * (i == 2 ? 1.17f : 1.055f),
                    .95f, moves[i], moves[i] == NpcAction.Strike ? .175f : .52f,
                    moves[i] is NpcAction.Walk or NpcAction.Follow or NpcAction.Retreat, kind.Hostile() ? .54f : 1);
            }
            Save(NpcCatalog.Get(kind).Id + "-actions");
        }

        void ReleaseTarget()
        {
            camera.targetTexture = null;
            RenderTexture.active = previous;
            if (target) Object.DestroyImmediate(target);
            if (sheet) Object.DestroyImmediate(sheet);
        }

        public void Dispose()
        {
            ReleaseTarget();
            EditorSceneManager.ClosePreviewScene(scene);
            Object.DestroyImmediate(posed);
        }
    }
}
