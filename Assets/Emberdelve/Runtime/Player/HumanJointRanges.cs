using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// How far the joints of a human body may turn, and where a posed body stands against those ranges. Every human body the
    /// game poses is held to the same ranges: the first-person arms, other players and bots, human mobs from their clips
    /// (owner, 6 Dec 2026: the skeleton rules apply to every animation of the project; Docs/AI-Pipeline/ASSET_STANDARDS.md,
    /// "Realistic low-poly and anatomy" and "Поза боевого персонажа и приёмка", and the animation contact skill).
    ///
    /// Ranges: the normal active ranges of an adult from clinical goniometry tables (AAOS), with the weapon arm's limits the
    /// project set earlier (<see cref="RemoteWeaponPresentation"/>: wrist 40 towards the little finger and 20 towards the thumb,
    /// forearm 80 either way, upper arm 85 outward and 100 inward: the owner widened it from 65 on 14 Dec 2026 for the
    /// reference's high two-handed hold). The trunk leans back as far as 45 (clinical tables: 30) for
    /// the lean towards the view: the owner's halfway (7 Dec 2026) between our 30 and the reference's trunk, which takes 57 of
    /// a 90 degree upward look (<see cref="BodyAimOffset"/>).
    ///
    /// Angles are read in frames built from the body itself, without assuming axes in any rig. The pelvis, chest, head and feet
    /// carry their rest frames. An arm is read from shoulder, elbow, wrist and knuckles, a leg from hip, knee and ankle. Near
    /// full knee extension the thigh carries the knee hinge calibrated from the avatar's rest pose. A left limb is mirrored.
    /// </summary>
    public static class HumanJointRanges
    {
        public enum Motion
        {
            SpineTwist, SpineBend, SpineSide, NeckTurn, NeckBend, NeckSide,
            ArmBehind, ArmAcross, ArmRoll, Elbow, Forearm, WristBend, WristSide,
            HipBend, HipSide, HipRoll, Knee, Ankle,
        }

        public const int MotionCount = 18;
        /// <summary>Minimum bend for the elbow-based arm readings and full confidence in the knee's positional hinge (degrees).</summary>
        public const float BentEnough = 20f;

        public readonly struct Range
        {
            public readonly float Min, Max; public readonly string What;
            public Range(float min, float max, string what) { Min = min; Max = max; What = what; }
            /// <summary>Degrees beyond the range (0 inside it).</summary>
            public float Beyond(float value) => value > Max ? value - Max : value < Min ? Min - value : 0f;
            public float Clamp(float value) => Mathf.Clamp(value, Min, Max);
        }

        /// <summary>The ranges, in <see cref="Motion"/> order (degrees; the sign of each motion in its text).</summary>
        public static readonly Range[] Ranges =
        {
            new Range(-45f, 45f, "chest turned on the pelvis, + to its right"),
            new Range(-45f, 80f, "trunk bent, + forward (back to 45: the lean towards the view)"),
            new Range(-35f, 35f, "trunk bent sideways, + to its right"),
            new Range(-80f, 80f, "head turned on the chest, + to its right"),
            new Range(-60f, 50f, "head bent, + chin down"),
            new Range(-45f, 45f, "head tilted sideways, + to its right"),
            new Range(-90f, 60f, "upper arm behind the chest's side plane"),
            new Range(-90f, 45f, "upper arm past the midline plane towards the other side"),
            new Range(-RemoteWeaponPresentation.ShoulderOutward, RemoteWeaponPresentation.ShoulderInwardMost, "upper arm turned, + inward (elbow bent)"),
            new Range(0f, 150f, "elbow bent"),
            new Range(-RemoteWeaponPresentation.ForearmTwist, RemoteWeaponPresentation.ForearmTwist, "forearm turned from thumb-up, + palm down (elbow bent)"),
            new Range(-70f, 80f, "wrist bent, + towards the palm"),
            new Range(-RemoteWeaponPresentation.WristUlnar, RemoteWeaponPresentation.WristRadial, "wrist bent sideways, + towards the thumb"),
            new Range(-30f, 120f, "thigh raised, + forward"),
            new Range(-30f, 45f, "thigh out to the side, + outward"),
            new Range(-45f, 45f, "thigh turned, + inward"),
            new Range(0f, 140f, "knee bent"),
            new Range(-50f, 20f, "foot raised, + toes up"),
        };

        public static Range For(Motion motion) => Ranges[(int)motion];
        /// <summary>Spine and neck motions have one reading; limbs one per side (0 right, 1 left).</summary>
        public static bool Paired(Motion motion) => motion >= Motion.ArmBehind;
        public static int Slot(Motion motion, int side) => (int)motion * 2 + side;

        /// <summary>The bones of a human body and its rest pose, bound once.</summary>
        public sealed class Body
        {
            public Transform Root, Hips, Chest, Head;
            public readonly Transform[] UpperArm = new Transform[2], LowerArm = new Transform[2], Hand = new Transform[2];
            public readonly Transform[] Index = new Transform[2], Middle = new Transform[2], Little = new Transform[2];
            public readonly Transform[] UpperLeg = new Transform[2], LowerLeg = new Transform[2], Foot = new Transform[2];
            // A bone's rotation relative to the body frame in the rest pose: the bone carries the frame as bone * inverse(this).
            internal Quaternion HipsRest, ChestRest, HeadRest;
            internal readonly Quaternion[] FootRest = new Quaternion[2];
            internal readonly Vector3[] ThighLocalHinge = new Vector3[2];
            // Readings of the rest pose, subtracted where a rig's own neutral is not zero (finger bones off the forearm line, the
            // foot's angle to the shin).
            internal readonly float[] RestWristBend = new float[2], RestWristSide = new float[2], RestAnkle = new float[2];
            /// <summary>The hip joints' midpoint (both upper legs' heads) above the body's root in the rest pose (the animator's space).</summary>
            public float RestHipsHeight;
            /// <summary>Each ankle (foot bone) above the body's root in the rest pose: right, left.</summary>
            public readonly float[] RestAnkleHeight = new float[2];
            /// <summary>Bone lengths when bound (world metres): upper arm, forearm, thigh, shin per side.</summary>
            public readonly float[] UpperArmLength = new float[2], ForearmLength = new float[2], ThighLength = new float[2], ShinLength = new float[2];

            /// <summary>The most any arm or leg bone is now longer or shorter than when bound (a share: 0.01 = 1 %).</summary>
            public float Stretch()
            {
                float most = 0f;
                void Check(Transform a, Transform b, float length) { if (a != null && b != null && length > 1e-5f) most = Mathf.Max(most, Mathf.Abs(Vector3.Distance(a.position, b.position) / length - 1f)); }
                for (int side = 0; side < 2; side++)
                {
                    Check(UpperArm[side], LowerArm[side], UpperArmLength[side]); Check(LowerArm[side], Hand[side], ForearmLength[side]);
                    Check(UpperLeg[side], LowerLeg[side], ThighLength[side]); Check(LowerLeg[side], Foot[side], ShinLength[side]);
                }
                return most;
            }

            /// <summary>The chest's body frame now (x right, y up, z ahead), carried by the chest bone from the rest pose.</summary>
            public Quaternion ChestFrame => Chest != null ? Chest.rotation * Quaternion.Inverse(ChestRest) : PelvisFrame;
            /// <summary>The pelvis's body frame now, carried by the hips from the rest pose.</summary>
            public Quaternion PelvisFrame => Hips != null ? Hips.rotation * Quaternion.Inverse(HipsRest) : Root.rotation;

            public bool HasArm(int side) => UpperArm[side] != null && LowerArm[side] != null && Hand[side] != null;
            public bool HasHand(int side) => HasArm(side) && Index[side] != null && Middle[side] != null && Little[side] != null;
            public bool HasLeg(int side) => UpperLeg[side] != null && LowerLeg[side] != null && Foot[side] != null;

            /// <summary>Binds a humanoid animator's bones; null for a body that is not humanoid.</summary>
            public static Body From(Animator animator)
            {
                if (animator == null || !animator.isHuman) return null;
                Transform B(HumanBodyBones b) => animator.GetBoneTransform(b);
                var body = new Body { Root = animator.transform, Hips = B(HumanBodyBones.Hips), Head = B(HumanBodyBones.Head) };
                body.Chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine);
                for (int side = 0; side < 2; side++)
                {
                    bool r = side == 0;
                    body.UpperArm[side] = B(r ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                    body.LowerArm[side] = B(r ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                    body.Hand[side] = B(r ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                    body.Index[side] = B(r ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
                    body.Middle[side] = B(r ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                    body.Little[side] = B(r ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
                    body.UpperLeg[side] = B(r ? HumanBodyBones.RightUpperLeg : HumanBodyBones.LeftUpperLeg);
                    body.LowerLeg[side] = B(r ? HumanBodyBones.RightLowerLeg : HumanBodyBones.LeftLowerLeg);
                    body.Foot[side] = B(r ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
                }
                for (int side = 0; side < 2; side++)
                {
                    float D(Transform a, Transform b) => a != null && b != null ? Vector3.Distance(a.position, b.position) : 0f;
                    body.UpperArmLength[side] = D(body.UpperArm[side], body.LowerArm[side]); body.ForearmLength[side] = D(body.LowerArm[side], body.Hand[side]);
                    body.ThighLength[side] = D(body.UpperLeg[side], body.LowerLeg[side]); body.ShinLength[side] = D(body.LowerLeg[side], body.Foot[side]);
                }
                body.BindRest(animator);
                return body;
            }

            // The rest pose is the avatar's own skeleton (the pose it was made from), not whatever pose the bones hold now.
            private void BindRest(Animator animator)
            {
                var skeleton = new Dictionary<string, SkeletonBone>();
                if (animator.avatar != null)
                    foreach (SkeletonBone bone in animator.avatar.humanDescription.skeleton)
                        if (!string.IsNullOrEmpty(bone.name)) skeleton[bone.name] = bone;
                var rest = new Rest(Root, skeleton);

                Vector3 legR = UpperLeg[0] != null ? rest.Position(UpperLeg[0]) : Vector3.right, legL = UpperLeg[1] != null ? rest.Position(UpperLeg[1]) : Vector3.left;
                Vector3 right = Vector3.ProjectOnPlane(legR - legL, Vector3.up);
                if (right.sqrMagnitude < 1e-8f && UpperArm[0] != null && UpperArm[1] != null) right = Vector3.ProjectOnPlane(rest.Position(UpperArm[0]) - rest.Position(UpperArm[1]), Vector3.up);
                if (right.sqrMagnitude < 1e-8f) right = Vector3.right;
                Quaternion frame = Quaternion.LookRotation(Vector3.Cross(right.normalized, Vector3.up), Vector3.up);
                Quaternion inverse = Quaternion.Inverse(frame);
                if (Hips != null) { HipsRest = inverse * rest.Rotation(Hips); RestHipsHeight = rest.Position(Hips).y; }
                if (UpperLeg[0] != null && UpperLeg[1] != null) RestHipsHeight = (legR.y + legL.y) * .5f;
                if (Chest != null) ChestRest = inverse * rest.Rotation(Chest);
                if (Head != null) HeadRest = inverse * rest.Rotation(Head);
                for (int side = 0; side < 2; side++)
                {
                    if (Foot[side] != null) { FootRest[side] = inverse * rest.Rotation(Foot[side]); RestAnkleHeight[side] = rest.Position(Foot[side]).y; }
                    if (HasHand(side))
                    {
                        Mirror m = new Mirror(frame, side);
                        Hand(m.P(rest.Position(LowerArm[side])), m.P(rest.Position(Hand[side])), m.P(rest.Position(Index[side])), m.P(rest.Position(Middle[side])),
                            m.P(rest.Position(Little[side])), out RestWristBend[side], out RestWristSide[side]);
                    }
                    if (HasLeg(side))
                    {
                        Mirror m = new Mirror(frame, side);
                        Vector3 knee = rest.Position(LowerLeg[side]);
                        Vector3 thigh = m.D(knee - rest.Position(UpperLeg[side])).normalized;
                        Vector3 shin = m.D(rest.Position(Foot[side]) - knee).normalized;
                        RestAnkle[side] = Vector3.Angle(shin, Vector3.forward);
                        Vector3 neutral = NeutralKneeHinge(thigh);
                        Vector3 hinge = Vector3.Cross(thigh, shin);
                        // When the rest knee is straight, the pelvis supplies the anatomical side axis. Align a measurable
                        // rest hinge to the forward-bending convention in case the rest pose has slight hyperextension.
                        Vector3 calibrated = hinge.sqrMagnitude > 1e-4f ? hinge.normalized : neutral;
                        if (Vector3.Dot(calibrated, neutral) < 0f) calibrated = -calibrated;
                        ThighLocalHinge[side] = Quaternion.Inverse(rest.Rotation(UpperLeg[side])) * m.ToWorld(calibrated);
                    }
                }
            }
        }

        // Rest positions and rotations in the animator's space, composed from the avatar skeleton's local transforms by name
        // (a bone it does not list keeps its current local transform).
        private readonly struct Rest
        {
            private readonly Transform _root; private readonly Dictionary<string, SkeletonBone> _skeleton;
            public Rest(Transform root, Dictionary<string, SkeletonBone> skeleton) { _root = root; _skeleton = skeleton; }

            private void Compose(Transform bone, out Vector3 position, out Quaternion rotation)
            {
                position = Vector3.zero; rotation = Quaternion.identity;
                float scale = 1f;   // uniform scale carried down the chain (an armature node at 0.01, say)
                var chain = new List<Transform>();
                for (Transform t = bone; t != null && t != _root; t = t.parent) chain.Add(t);
                for (int i = chain.Count - 1; i >= 0; i--)
                {
                    Transform t = chain[i];
                    Vector3 lp = t.localPosition; Quaternion lr = t.localRotation; float ls = t.localScale.x;
                    if (_skeleton.TryGetValue(t.name, out SkeletonBone s)) { lp = s.position; lr = s.rotation; ls = s.scale.x; }
                    position += rotation * (lp * scale);
                    rotation *= lr;
                    if (Mathf.Abs(ls) > 1e-6f) scale *= ls;
                }
            }

            public Vector3 Position(Transform bone) { Compose(bone, out Vector3 p, out _); return p; }
            public Quaternion Rotation(Transform bone) { Compose(bone, out _, out Quaternion r); return r; }
        }

        /// <summary>A world direction in a body frame (x right, y up, z ahead), a left limb's mirrored to read as a right one's.</summary>
        public static Vector3 InFrame(Quaternion frame, int side, Vector3 world) => new Mirror(frame, side).D(world);

        // A frame (x right, y up, z ahead) with the left side mirrored to read as a right one.
        private readonly struct Mirror
        {
            private readonly Quaternion _inverse; private readonly float _x;
            public Mirror(Quaternion frame, int side) { _inverse = Quaternion.Inverse(frame); _x = side == 0 ? 1f : -1f; }
            public Vector3 D(Vector3 world) { Vector3 v = _inverse * world; v.x *= _x; return v; }
            public Vector3 P(Vector3 world) => D(world);
            public Vector3 ToWorld(Vector3 local) { local.x *= _x; return Quaternion.Inverse(_inverse) * local; }
        }

        /// <summary>
        /// Reads the body as it stands now into <paramref name="values"/> (length <see cref="MotionCount"/> * 2, slot
        /// <see cref="Slot"/>): degrees, NaN where the reading needs a bone the body lacks or a bend it does not have.
        /// </summary>
        public static void Measure(Body body, float[] values)
        {
            for (int i = 0; i < values.Length; i++) values[i] = float.NaN;
            if (body == null) return;
            Quaternion pelvis = body.PelvisFrame, chest = body.ChestFrame;
            if (body.Chest != null && body.Hips != null)
                Turn(Quaternion.Inverse(pelvis) * chest, out values[Slot(Motion.SpineTwist, 0)], out values[Slot(Motion.SpineBend, 0)], out values[Slot(Motion.SpineSide, 0)]);
            if (body.Head != null && body.Chest != null)
            {
                Quaternion head = body.Head.rotation * Quaternion.Inverse(body.HeadRest);
                Turn(Quaternion.Inverse(chest) * head, out values[Slot(Motion.NeckTurn, 0)], out values[Slot(Motion.NeckBend, 0)], out values[Slot(Motion.NeckSide, 0)]);
            }
            for (int side = 0; side < 2; side++)
            {
                if (body.HasArm(side)) Arm(body, side, chest, values);
                if (body.HasLeg(side)) Leg(body, side, pelvis, values);
            }
        }

        // Yaw (+ right), bend (+ forward) and sideways bend (+ right) of a turn given in its parent's body frame.
        private static void Turn(Quaternion relative, out float yaw, out float bend, out float sideways)
        {
            Vector3 ahead = relative * Vector3.forward, up = relative * Vector3.up;
            yaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
            bend = Mathf.Atan2(up.z, up.y) * Mathf.Rad2Deg;
            sideways = Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg;
        }

        private static void Arm(Body body, int side, Quaternion chest, float[] values)
        {
            var m = new Mirror(chest, side);
            Vector3 shoulder = m.P(body.UpperArm[side].position), elbow = m.P(body.LowerArm[side].position), wrist = m.P(body.Hand[side].position);
            Vector3 upper = (elbow - shoulder).normalized, fore = (wrist - elbow).normalized;
            values[Slot(Motion.ArmBehind, side)] = Mathf.Asin(Mathf.Clamp(-upper.z, -1f, 1f)) * Mathf.Rad2Deg;
            values[Slot(Motion.ArmAcross, side)] = Mathf.Asin(Mathf.Clamp(-upper.x, -1f, 1f)) * Mathf.Rad2Deg;
            float elbowBend = Vector3.Angle(upper, fore);
            values[Slot(Motion.Elbow, side)] = elbowBend;
            if (elbowBend >= BentEnough)
            {
                values[Slot(Motion.ArmRoll, side)] = ArmRoll(upper, fore);
                if (body.HasHand(side))
                {
                    Vector3 thumbUp = Vector3.ProjectOnPlane(shoulder - elbow, fore), knuckles = Vector3.ProjectOnPlane(m.P(body.Index[side].position) - m.P(body.Little[side].position), fore);
                    if (thumbUp.sqrMagnitude > 1e-8f && knuckles.sqrMagnitude > 1e-8f) values[Slot(Motion.Forearm, side)] = Vector3.SignedAngle(thumbUp, knuckles, fore);
                }
            }
            if (body.HasHand(side))
            {
                Hand(elbow, wrist, m.P(body.Index[side].position), m.P(body.Middle[side].position), m.P(body.Little[side].position), out float bend, out float sideways);
                values[Slot(Motion.WristBend, side)] = Mathf.DeltaAngle(body.RestWristBend[side], bend);
                values[Slot(Motion.WristSide, side)] = Mathf.DeltaAngle(body.RestWristSide[side], sideways);
            }
        }

        /// <summary>
        /// Turn of the upper arm about its length (+ inward), from the neutral in which a hanging arm bends its elbow straight
        /// forward. The convention of <see cref="RemoteWeaponPresentation"/>'s arm solver. Right-side frame (x outward, y up, z ahead).
        /// </summary>
        public static float ArmRoll(Vector3 upper, Vector3 fore)
        {
            Vector3 hinge = Vector3.Cross(upper, fore);
            if (hinge.sqrMagnitude < 1e-8f || Vector3.Dot(upper, Vector3.up) > .97f) return float.NaN;
            Vector3 neutral = Quaternion.FromToRotation(Vector3.down, upper) * Vector3.left;
            return Vector3.SignedAngle(neutral, hinge.normalized, upper);
        }

        // Wrist bend (+ towards the palm) and sideways bend (+ towards the thumb) of a right hand, from the elbow, the wrist and
        // the index, middle and little finger roots.
        private static void Hand(Vector3 elbow, Vector3 wrist, Vector3 index, Vector3 middle, Vector3 little, out float bend, out float sideways)
        {
            bend = sideways = float.NaN;
            Vector3 fore = (wrist - elbow).normalized, fingers = (middle - wrist).normalized, knuckles = (index - little).normalized;
            Vector3 fore1 = Vector3.ProjectOnPlane(fore, knuckles);
            if (fore1.sqrMagnitude < 1e-8f) return;
            fore1.Normalize();
            Vector3 palm1 = Vector3.Cross(fore1, knuckles).normalized;
            bend = Mathf.Atan2(Vector3.Dot(fingers, palm1), Vector3.Dot(fingers, fore1)) * Mathf.Rad2Deg;
            Vector3 palm = Vector3.Cross(fingers, knuckles);
            if (palm.sqrMagnitude < 1e-8f) return;
            palm.Normalize();
            Vector3 fore2 = Vector3.ProjectOnPlane(fore, palm);
            if (fore2.sqrMagnitude < 1e-8f) return;
            sideways = Vector3.SignedAngle(fore2.normalized, Vector3.ProjectOnPlane(fingers, palm), palm);
        }

        /// <summary>
        /// The thigh's turn (+ inward) read from the knee's hinge at any bend (NaN for a straight knee or a thigh raised
        /// overhead), as <see cref="Measure"/> reads it from <see cref="BentEnough"/> on.
        /// </summary>
        public static float HipRollAtHinge(Body body, int side)
        {
            if (body == null || !body.HasLeg(side)) return float.NaN;
            var m = new Mirror(body.PelvisFrame, side);
            Vector3 hip = m.P(body.UpperLeg[side].position), knee = m.P(body.LowerLeg[side].position), ankle = m.P(body.Foot[side].position);
            return HingeRoll((knee - hip).normalized, (ankle - knee).normalized);
        }

        private static float HingeRoll(Vector3 thigh, Vector3 shin)
        {
            Vector3 hinge = Vector3.Cross(thigh, shin);
            if (hinge.sqrMagnitude <= 1e-8f || Vector3.Dot(thigh, Vector3.up) >= .97f) return float.NaN;
            return Vector3.SignedAngle(NeutralKneeHinge(thigh), hinge, thigh);
        }

        private static Vector3 NeutralKneeHinge(Vector3 thigh) => Quaternion.FromToRotation(Vector3.down, thigh) * Vector3.right;

        private static float HipRoll(Body body, int side, Mirror pelvis, Vector3 thigh, Vector3 shin, float kneeBend)
        {
            float hingeRoll = HingeRoll(thigh, shin);
            if (kneeBend >= BentEnough || Vector3.Dot(thigh, Vector3.up) >= .97f) return hingeRoll;

            Vector3 hinge = pelvis.D(body.UpperLeg[side].rotation * body.ThighLocalHinge[side]);
            hinge = Vector3.ProjectOnPlane(hinge, thigh);
            if (hinge.sqrMagnitude <= 1e-8f) return hingeRoll;
            float thighRoll = Vector3.SignedAngle(NeutralKneeHinge(thigh), hinge, thigh);
            if (float.IsNaN(hingeRoll)) return thighRoll;

            // The plane through hip, knee and ankle loses its direction as those points become collinear.
            // The thigh frame carries that direction at extension, independently of foot yaw.
            float confidence = Mathf.SmoothStep(0f, 1f, kneeBend / BentEnough);
            return Mathf.DeltaAngle(0f, Mathf.LerpAngle(thighRoll, hingeRoll, confidence));
        }

        private static void Leg(Body body, int side, Quaternion pelvis, float[] values)
        {
            var m = new Mirror(pelvis, side);
            Vector3 hip = m.P(body.UpperLeg[side].position), knee = m.P(body.LowerLeg[side].position), ankle = m.P(body.Foot[side].position);
            Vector3 thigh = (knee - hip).normalized, shin = (ankle - knee).normalized;
            values[Slot(Motion.HipBend, side)] = Mathf.Atan2(thigh.z, -thigh.y) * Mathf.Rad2Deg;
            values[Slot(Motion.HipSide, side)] = Mathf.Atan2(thigh.x, -thigh.y) * Mathf.Rad2Deg;
            float kneeBend = Vector3.Angle(thigh, shin);
            values[Slot(Motion.Knee, side)] = kneeBend;
            Vector3 toes = m.D(body.Foot[side].rotation * Quaternion.Inverse(body.FootRest[side]) * Vector3.forward);
            values[Slot(Motion.Ankle, side)] = Vector3.Angle(shin, toes) - body.RestAnkle[side];
            values[Slot(Motion.HipRoll, side)] = HipRoll(body, side, m, thigh, shin, kneeBend);
        }
    }
}
