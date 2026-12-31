using Blockiverse.Npc;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.Rendering;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        public readonly Transform Root;
        public readonly SkinnedMeshRenderer Skin;
        readonly Transform[] joints = new Transform[(int)Joint.Count];
        readonly MaterialPropertyBlock properties = new();
        static readonly int LocalPool = Shader.PropertyToID("_LocalPool");
        static readonly int Exposure = Shader.PropertyToID("_Exposure");
        Vector3 from, to;
        bool onStair, crossingStair;
        float leadingPad, trailingPad;
        Quaternion look;
        float movedAt, moveTime, actedAt, unfoldUntil;
        long lastStep = -1;
        const float WingUnfoldSeconds = .4f;
        bool initialized, takingOff;
        // Render-only travel state. Never move the authority cell to produce a pose.
        float stridePhase, strideWeight, bow, bank, restAttention, restYaw, restFold;
        Vector3 approach;
        bool posingTravel;
        public bool StepContact { get; private set; }
        public bool Corrected { get; private set; }
        NpcView view;
        NpcRigArt rig;

        public NpcRig(Transform parent)
        {
            var obj = new GameObject("Field actor");
            Root = obj.transform;
            Root.SetParent(parent, false);
            Skin = obj.AddComponent<SkinnedMeshRenderer>();
            Skin.shadowCastingMode = ShadowCastingMode.Off;
            Skin.receiveShadows = false;
            Skin.lightProbeUsage = LightProbeUsage.Off;
            Skin.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Skin.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            Skin.quality = SkinQuality.Bone2;
            CreateJoints();
            Skin.bones = joints;
            Skin.rootBone = joints[0];
        }

        void CreateJoints()
        {
            for (int i = 0; i < joints.Length; i++)
            {
                var t = new GameObject(((Joint)i).ToString()).transform;
                t.SetParent(i == 0 ? Root : joints[(int)NpcRigArt.Parent[i]], false);
                joints[i] = t;
            }
        }

        public void ReturnToPool()
        {
            offsets = 0;
            initialized = takingOff = false;
            onStair = crossingStair = false;
            lastStep = -1;
            bedTransition = reclined = false;
            bedProgress = 0;
            stridePhase = strideWeight = bow = bank = 0;
            restAttention = restYaw = restFold = 0;
            StepContact = posingTravel = false;
            ashore = wet = false;
            Stroke(AmbientGesture.None, false, 0);
            ClearGrips();
            ReleaseImplements();
            Skin.sharedMesh = null;
            Skin.sharedMaterial = null;
            rig = null;
            Root.gameObject.SetActive(false);
        }

        public void SetModel(NpcRigArt next)
        {
            if (rig == next) return;
            // The same creature can cross a detail boundary during a single
            // downstroke. Keep its phase so the new mesh cannot retrigger it.
            if (rig == null || rig.Kind != next.Kind) Stroke(AmbientGesture.None, false, 0);
            else StrokeStarted = false;
            offsets = 0;
            rig = next;
            Skin.sharedMesh = null;
            Skin.sharedMaterial = rig.Surface;
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i].localRotation = Quaternion.identity;
                joints[i].localScale = Vector3.one;
                joints[i].localPosition = rig.Pivots[i] - rig.Pivots[(int)NpcRigArt.Parent[i]];
            }
            Skin.sharedMesh = rig.Mesh;
            BindGrips();
            facialControls = rig.Mesh.blendShapeCount == FaceControls;
            // Unity can retain weights when a pooled renderer changes mesh.
            // Always start a near face at rest, including a return from LOD1.
            ResetExpression(true);
            // The skimmer banks and the crab sweeps its claws sideways.
            // Allow the longest axis of large creatures to turn across the box.
            var bounds = new Bounds(Vector3.up * .93f, new Vector3(3.2f, 2.7f, 3.4f));
            var span = rig.Mesh.bounds;
            if (span.size.x > 2 || span.size.z > 2)
            {
                float reach = Mathf.Max(Mathf.Abs(span.center.x) + span.extents.x,
                    Mathf.Abs(span.center.z) + span.extents.z) + .4f;
                bounds.Encapsulate(new Vector3(-reach, span.min.y - 1.05f, -reach));
                bounds.Encapsulate(new Vector3(reach, span.max.y + 1.05f, reach));
            }
            Skin.localBounds = bounds;
        }

        public void SetLight(float level, float pool = 0f)
        {
            properties.SetFloat(Exposure, Mathf.Clamp01(level));
            properties.SetFloat(LocalPool, pool);
            Skin.SetPropertyBlock(properties);
            foreach (var grip in grips)
                if (grip != null && grip.renderer != null) grip.renderer.SetPropertyBlock(properties);
            if (workshopRenderer != null) workshopRenderer.SetPropertyBlock(properties);
        }

        public void UpdateView(NpcView next, float time, VoxelWorld world = null, long sampleTick = -1)
        {
            Corrected = false;
            bool first = !initialized || view.Id != next.Id || view.Kind != next.Kind;
            if (first) Stroke(AmbientGesture.None, false, 0);
            if (first || next.Action != view.Action)
            {
                // A bird streamed in on its perch already has folded wings.
                // Reverse that fold on departure, once the body has lifted.
                bool flying = next.Kind.Motion() == NpcMotion.Fly;
                actedAt = first && flying && next.Action == NpcAction.Rest ? time - .3f : time;
                if (first) restFold = next.Kind == NpcKind.Tuftback && next.Action == NpcAction.Rest ? 1 : 0;
                restAttention = restYaw = 0;
                unfoldUntil = !first && flying && view.Action == NpcAction.Rest ? time + WingUnfoldSeconds : time;
            }
            float height = next.Feet.Y + HabitatHeight(next, world);
            var support = NpcNavigation.Offset(next.Feet, 0, -1, 0);
            bool stair = world != null && (next.Kind.Motion() == NpcMotion.Walk || ashore) &&
                world.Contains(support) && BlockState.IsStair(world.GetBlock(support));
            if (stair) height += BlockState.StairHeight(world.GetBlockState(support), .5f, .5f) - 1;
            var target = new Vector3(next.Feet.X + .5f, height, next.Feet.Z + .5f);
            // A planted speaker turns the neck and torso. A gaze sample cannot
            // move its feet, including when the speaker is facing a nearby door.
            // Turn once for a listener behind. The next turn needs another right angle.
            var heading = Quaternion.Euler(0, next.Facing * 45, 0);
            if (first || next.Action != NpcAction.Talk || next.Feet != view.Feet || reclined ||
                Quaternion.Angle(look, heading) > 91)
                look = heading;
            bool wasReclined = reclined;
            ResolveFurniture(next, world, ref target, ref look);
            if (first || target != to || wasReclined != reclined)
            {
                takingOff = unfoldUntil > time && view.Action == NpcAction.Rest;
                from = Root.position;
                to = target;
                crossingStair = stair || !first && onStair;
                onStair = stair;
                leadingPad = trailingPad = 0;
                if (to.y != from.y && (next.Kind.Animal() || next.Kind == NpcKind.Veilpaw) && next.Kind.Motion() == NpcMotion.Walk)
                {
                    // Measure fore and rear support from this skeleton rather
                    // than using the same half-step for a hare and a ram.
                    float scale = next.Young ? .62f : 1;
                    leadingPad = Mathf.Clamp((rig.Pivots[(int)Joint.LeftWrist].z + .09f) * scale, 0, .43f);
                    trailingPad = Mathf.Clamp((.09f - rig.Pivots[(int)Joint.LeftAnkle].z) * scale, 0, .43f);
                }
                movedAt = time;
                approach = Root.forward;
                moveTime = next.Action switch
                {
                    NpcAction.Stalk when next.Kind == NpcKind.Veilpaw => 6f / SimulationTime.TicksPerSecond,
                    NpcAction.Stalk when next.Kind.Hostile() => 10f / SimulationTime.TicksPerSecond,
                    NpcAction.Retreat or NpcAction.Strike => .19f,
                    NpcAction.Guide or NpcAction.Stalk or NpcAction.Follow => .32f,
                    _ => .49f
                };
                if (next.Kind.Motion() == NpcMotion.Fly && next.Action != NpcAction.Rest)
                {
                    float beats = next.Kind == NpcKind.QuartzwingMoth ? 1 : .4f;
                    moveTime = beats * (Mathf.Abs(to.x - from.x) > .65f && Mathf.Abs(to.z - from.z) > .65f ? 1.5f : 1);
                }
                else if (next.Action is NpcAction.Walk or NpcAction.Carry)
                    moveTime = next.Kind switch
                    {
                        NpcKind.Tuftback => 1, NpcKind.Sailbill => .8f,
                        _ when next.Kind.Worker() || next.Kind.Animal() && next.Kind.Motion() == NpcMotion.Walk => .6f,
                        _ => moveTime
                    };
                // Repeated samples and same-tick journal updates do not restart
                // a step. Measure cadence between distinct authoritative cells,
                // ignoring long idle intervals and skipped snapshot bursts.
                bool striding = next.Kind.Named() || next.Kind.Worker() ||
                    next.Kind.Hostile() && next.Action == NpcAction.Stalk;
                if (striding && !first && next.Feet != view.Feet && !wasReclined && !reclined)
                {
                    long ticks = sampleTick - lastStep;
                    if (lastStep >= 0 && ticks is >= 4 and <= 16)
                        moveTime = (float)ticks / SimulationTime.TicksPerSecond;
                    lastStep = sampleTick;
                }
                else lastStep = -1;
                Corrected = !first && (to - from).sqrMagnitude > 36;
                if (first || Corrected) Root.position = from = to;
                BeginBedMotion(first || Corrected, wasReclined);
            }
            if (first)
            {
                Root.rotation = look;
                Root.name = NpcCatalog.Get(next.Kind).Name;
            }
            Root.localScale = Vector3.one * (next.Young ? .62f : 1);
            if (next.Refueling || view.Refueling)
                RefuelSample(next, time, world);
            initialized = true;
            view = next;
            UpdateImplements(next);
        }

        public void Animate(float time, float delta)
        {
            Move(time, delta);
            PoseBody(time, delta);
        }

        bool distanceDriven, moveWalking;

        // Root motion, stride and the footfall contact run every rendered frame,
        // so distant villagers glide instead of stepping at the pose rate.
        public void Move(float time, float delta)
        {
            float t = Mathf.Clamp01((time - movedAt) / moveTime);
            float lift = from == to ? 0 : Mathf.Sin(t * Mathf.PI);
            bool flying = view.Kind.Motion() == NpcMotion.Fly;
            bool pads = (view.Kind.Animal() || view.Kind == NpcKind.Veilpaw) && (view.Kind.Motion() == NpcMotion.Walk || ashore) &&
                view.Kind != NpcKind.GloamSnail;
            bool moving = t < 1 && from != to;
            if (bedTransition)
            {
                MoveToBedEdge(t);
                strideWeight = 0;
                StepContact = moveWalking = false;
                distanceDriven = true;
                return;
            }
            // Keep some velocity through each step instead of freezing on the grid.
            float fraction = pads ? t - Mathf.Sin(t * 2 * Mathf.PI) * .027f : t;
            bool bound = pads && !crossingStair && Mathf.Abs(to.y - from.y) > .5f;
            if (bound)
            {
                // A full voxel exceeds the leg reach. Gather at the lip, then
                // bound up before advancing the forepaws. Reverse for descent.
                float contact = to.y > from.y ? leadingPad : trailingPad;
                float u = to.y > from.y ? t : 1 - t;
                float travel = Mathf.Lerp(u, u * u * (2 - u), contact / .43f);
                fraction = to.y > from.y ? travel : 1 - travel;
            }
            Vector3 point = Vector3.Lerp(from, to, fraction);
            if (flying)
            {
                // The body must clear the perch before the first downstroke. A moth's
                // slow horizontal flight can take much longer than unfolding its wings.
                if (takingOff && to.y > from.y)
                    point.y = Mathf.SmoothStep(from.y, to.y, (time - movedAt) / WingUnfoldSeconds);
                // Bend the approach along the incoming tangent, within the
                // swept cell. Roll into the heading change and level off.
                var course = to - from;
                course.y = 0;
                if (course.sqrMagnitude > .01f && Vector3.Dot(approach, course) >= 0)
                    point += (approach - course.normalized) * (t * (1 - t) * (1 - t) * .82f);
                float turn = Mathf.DeltaAngle(Root.eulerAngles.y, look.eulerAngles.y);
                bank = Mathf.MoveTowards(bank, Mathf.Clamp(-turn * .52f, -28, 28), delta * 103);
            }
            StepContact = false;
            bool person = view.Kind.Named() || view.Kind.Worker();
            if (pads || person)
            {
                float dx = point.x - Root.position.x, dz = point.z - Root.position.z;
                float distance = Mathf.Sqrt(dx * dx + dz * dz) / Root.localScale.x;
                float stride = view.Kind switch
                {
                    NpcKind.Veilpaw => view.Action == NpcAction.Retreat ? 1.02f : .7f,
                    NpcKind.Tuftback => .52f, NpcKind.Chimehorn => .72f, NpcKind.Sailbill => .36f,
                    NpcKind.MossbackHare => .72f,
                    _ when person => 4 * LegReach(view.Kind),
                    _ => Mathf.Clamp(NpcCatalog.Get(view.Kind).Height * .68f, .36f, .82f)
                };
                float phase = stridePhase + distance * (2 * Mathf.PI / stride);
                float period = view.Kind == NpcKind.MossbackHare ? 2 * Mathf.PI : Mathf.PI;
                StepContact = distance > 0 && Mathf.Floor((phase - Mathf.PI / 2) / period) !=
                    Mathf.Floor((stridePhase - Mathf.PI / 2) / period);
                stridePhase = Mathf.Repeat(phase, 2 * Mathf.PI);
                float weight = person && delta > 0 ? Mathf.Clamp01(distance / (1.35f * delta)) : 1;
                strideWeight = Mathf.MoveTowards(strideWeight, moving ? weight : 0, delta * 7);
                bow = Mathf.MoveTowards(bow, view.Action == NpcAction.Graze && !moving ? 1 : 0, delta * 2.5f);
                if (view.Kind == NpcKind.Tuftback)
                {
                    bool beddingDown = view.Action == NpcAction.Rest && !moving;
                    restFold = Mathf.MoveTowards(restFold, beddingDown ? 1 : 0, delta * (beddingDown ? 1.16f : 4f));
                }
            }
            // Step up before the foot reaches the riser, step down after clearing it.
            if (from.y != to.y && !crossingStair && (view.Kind.Motion() == NpcMotion.Walk || ashore))
            {
                // Include the paw's travel beyond its bind pivot. At the lip
                // a reaching hoof can be a full stride radius ahead of the body.
                float reach = view.Kind == NpcKind.Tuftback ? .13f : view.Kind == NpcKind.Veilpaw ? .175f : 0;
                float up = bound ? Mathf.Max(.12f, .43f - (leadingPad + reach) * .68f) : 1 / 2.3f;
                float down = bound ? Mathf.Max(.12f, .5f - (trailingPad + reach) * .68f) : .5f;
                float progress = to.y > from.y ? t / up : 1 - (1 - t) / down;
                point.y = bound ? Mathf.SmoothStep(from.y, to.y, progress) : Mathf.Lerp(from.y, to.y, progress);
            }
            // Keep planted feet on the floor. Other creatures already have
            // a local gait, wing beat or swimming stroke on their skeleton.
            if (view.Kind == NpcKind.Siftfoot) point.y += lift * .16f;
            float speed = flying ? 205 : pads ? 275 : 540;
            Root.SetPositionAndRotation(point, Quaternion.RotateTowards(Root.rotation, look, delta * speed));
            distanceDriven = pads || person;
            moveWalking = moving || distanceDriven && strideWeight > 0;
        }

        // Joint posing can run below the frame rate for distant rigs.
        public void PoseBody(float time, float delta, NpcMood? mood = null)
        {
            bool unfolding = time < unfoldUntil;
            posingTravel = distanceDriven;
            if (view.Refueling) AdvanceRefuelPose(time);
            Pose(view.Kind, unfolding ? NpcAction.Rest : view.Action, time + PhaseOffset(view.Id),
                unfolding ? unfoldUntil - time : time - actedAt, moveWalking);
            posingTravel = false;
            if (mood.HasValue && view.Action != NpcAction.Sleep) Express(mood.Value);
            FinishPose(delta, time - actedAt);
        }

        // Desynchronises neighbouring rigs. Keep the offset small: a raw id times
        // a constant grows without bound in long-lived worlds, and adding a
        // large float to the pose clock quantises it into visible stepping.
        public const int PhaseOffsetPeriod = 97;
        public const float PhaseOffsetStep = 1.73f;

        public static float PhaseOffset(int actorId) =>
            (int)((uint)actorId % PhaseOffsetPeriod) * PhaseOffsetStep;

        void Rotate(Joint j, float x = 0, float y = 0, float z = 0) =>
            joints[(int)j].localRotation = Quaternion.Euler(x, y, z);

        // Joint motion stays local to the skeleton. Combat telegraphs and reactions
        // use the server phase, independent of the walk cycle and render frame rate.
        public void Pose(NpcKind kind, NpcAction action, float time, float age, bool walking)
        {
            UndoCall();
            if (rig.Sleeping != null)
            {
                joints[(int)Joint.Back].localPosition = BindOffset(Joint.Back);
                joints[(int)Joint.Head].localPosition = BindOffset(Joint.Head);
                bool covered = initialized && (bedTransition ? bedProgress >= .89f : reclined && action == NpcAction.Sleep);
                var mesh = covered ? rig.Sleeping : rig.Mesh;
                if (Skin.sharedMesh != mesh)
                {
                    var bounds = Skin.localBounds;
                    Skin.sharedMesh = mesh;
                    Skin.localBounds = bounds;
                    facialControls = mesh.blendShapeCount == FaceControls;
                    ResetExpression(true);
                }
            }
            ResetExpression();
            PoseFieldModel(kind, action, time, age, walking);
            if (action is NpcAction.Rest or NpcAction.Recover) Stroke(AmbientGesture.None, false, 0);
            if (kind.Animal() || kind.Hostile()) return;
            if ((action == NpcAction.Sleep && (!initialized || reclined)) || bedTransition)
            {
                PoseReclining(bedTransition ? bedProgress : 1, time);
                return;
            }
            if (action == NpcAction.Sit)
            {
                Rotate(Joint.LeftArm, -19, 0, -6);
                Rotate(Joint.RightArm, -21, 0, 6);
                Rotate(Joint.LeftHand, -57, 0, 8);
                Rotate(Joint.RightHand, -54, 0, -8);
                Rotate(Joint.LeftWrist);
                Rotate(Joint.RightWrist);
            }
            PoseActivity(action, time, age, walking);
        }
    }
}
