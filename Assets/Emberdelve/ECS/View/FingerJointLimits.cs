using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// Anatomical range of motion of the finger and thumb joints (owner, 7 Dec 2026: fingers must not bend inside out). Applied last,
    /// after the clips, muscle curls, grip poses and fists have posed the fingers: every joint's bend is measured from the bones
    /// themselves (the segment against the one before it; the knuckle against the wrist-to-knuckle line) and brought back inside
    /// its range, its sideways spread and its twist about the finger too. Presentation only, for first-person arms and bodies alike.
    ///
    /// Ranges, degrees (flexion towards the palm; negative = bent backwards): clinical active ranges for adults, rounded to the
    /// generous side so a firm grip keeps its curl. Finger MCP 10-20 hyperextension to 90 flexion, PIP 0-100/110, DIP 0-60/90;
    /// thumb MCP 0-55/60, IP 0-80 with up to 20 hyperextension (a clinical protocol's normal ranges; a review's pooled means:
    /// index MCP 80, PIP 104, DIP 68, thumb MCP 61, IP 81). The thumb's base (carpometacarpal) is a saddle with a wide cone and
    /// is not limited here.
    /// </summary>
    public sealed class FingerJointLimits
    {
        public readonly struct Range
        {
            public readonly float FlexMin, FlexMax, Spread, Twist;
            public Range(float flexMin, float flexMax, float spread, float twist) { FlexMin = flexMin; FlexMax = flexMax; Spread = spread; Twist = twist; }
        }

        /// <summary>Knuckle (MCP), middle (PIP) and end (DIP) joints of the four fingers.</summary>
        public static readonly Range FingerKnuckle = new Range(-20f, 90f, 22f, 12f), FingerMiddle = new Range(-5f, 105f, 6f, 6f),
            FingerEnd = new Range(-5f, 85f, 6f, 6f);
        /// <summary>The thumb's MCP and IP joints.</summary>
        public static readonly Range ThumbMiddle = new Range(-10f, 60f, 15f, 15f), ThumbEnd = new Range(-20f, 85f, 8f, 8f);
        /// <summary>The thumb's base: measured (its axes carry on to the thumb's MCP) but not limited.</summary>
        public static readonly Range Free = new Range(-180f, 180f, 90f, 180f);

        private sealed class Joint
        {
            public Transform Bone, Parent;        // Parent null: the knuckle, measured against the wrist-to-knuckle line
            public Transform Next;                // the segment's far end: the next joint, or the digit's end bone
            public Vector3 Tip;                   // without either: the far end in the bone's own frame (0: none)
            public Vector3 Along, Bend;           // in the bone's own frame: towards the next joint, towards the bend side
            public Range Range;
            public int Digit, Segment;            // 0 thumb .. 4 little; 0 base .. 2 end
        }

        private sealed class Hand
        {
            public Transform Root;
            public bool Right;
            public Vector3 Palm, ToLittle;         // in the hand's frame
            public readonly List<Joint> Joints = new List<Joint>();
        }

        private readonly List<Hand> _hands = new List<Hand>();
        private readonly Dictionary<Transform, Joint> _byBone = new Dictionary<Transform, Joint>();

        public int JointCount => _byBone.Count;

        /// <summary>The limits of a humanoid's two hands, or null when the animator is not humanoid. Pose-independent: the axes come from the avatar's rest skeleton.</summary>
        public static FingerJointLimits For(Animator animator)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return null;
            var rest = new Dictionary<string, (Vector3 p, Quaternion r)>();
            foreach (SkeletonBone b in animator.avatar.humanDescription.skeleton)
                if (!string.IsNullOrEmpty(b.name) && !rest.ContainsKey(b.name)) rest[b.name] = (b.position, b.rotation);
            var limits = new FingerJointLimits();
            for (int side = 0; side < 2; side++)
            {
                bool right = side == 1;
                Transform B(HumanBodyBones left, HumanBodyBones r) => animator.GetBoneTransform(right ? r : left);
                Transform hand = B(HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
                Transform index = B(HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal);
                Transform middle = B(HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal);
                Transform little = B(HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightLittleProximal);
                if (hand == null || index == null || middle == null || little == null) continue;
                var h = new Hand { Root = hand, Right = right };
                Vector3 i = RestIn(hand, index, rest).p, m = RestIn(hand, middle, rest).p, l = RestIn(hand, little, rest).p;
                // Unity's left-handed cross: for the right hand (little - index) x (knuckles - wrist) points out of the palm.
                h.Palm = Vector3.Cross(l - i, m).normalized * (right ? 1f : -1f);
                h.ToLittle = Vector3.ProjectOnPlane(l - i, m).normalized;
                Vector3 thumbBend = (h.Palm + h.ToLittle).normalized;   // the thumb bends across the palm towards the little finger
                for (int finger = 0; finger < 5; finger++)
                {
                    int first = (int)(right ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal) + finger * 3;
                    var chain = new Transform[3];
                    for (int k = 0; k < 3; k++) chain[k] = animator.GetBoneTransform((HumanBodyBones)(first + k));
                    for (int k = 0; k < 3; k++)
                    {
                        Transform bone = chain[k];
                        if (bone == null || (k > 0 && chain[k - 1] == null)) break;
                        Vector3 along = AlongOf(bone, k < 2 ? chain[k + 1] : null, rest);
                        if (along.sqrMagnitude < 1e-8f) break;
                        Quaternion inHand = RestIn(hand, bone, rest).r;
                        Vector3 bend = Quaternion.Inverse(inHand) * (finger == 0 ? thumbBend : h.Palm);
                        bend = Vector3.ProjectOnPlane(bend, along);
                        if (bend.sqrMagnitude < 1e-8f) break;
                        var joint = new Joint
                        {
                            Bone = bone, Parent = k == 0 ? null : chain[k - 1], Along = along, Bend = bend.normalized,
                            Next = k < 2 ? chain[k + 1] : bone.childCount > 0 ? bone.GetChild(0) : null, Digit = finger, Segment = k,
                            // A last bone without an end bone: its tip four fifths of the segment before it on (a distal phalanx is
                            // about 0.7-0.8 of the middle one).
                            Tip = k == 2 && bone.childCount == 0 ? along * bone.localPosition.magnitude * .8f : Vector3.zero,
                            Range = finger == 0 ? (k == 0 ? Free : k == 1 ? ThumbMiddle : ThumbEnd) : (k == 0 ? FingerKnuckle : k == 1 ? FingerMiddle : FingerEnd)
                        };
                        h.Joints.Add(joint);
                        limits._byBone[bone] = joint;
                    }
                }
                limits._hands.Add(h);
            }
            return limits._byBone.Count > 0 ? limits : null;
        }

        /// <summary>
        /// Brings every finger joint back inside its range; parents first, so a corrected knuckle carries its finger.
        /// <paramref name="changing"/> hears of each bone just before it turns (a caller that undoes its own poses remembers it).
        /// </summary>
        public void Apply(System.Action<Transform> changing = null)
        {
            foreach (Hand h in _hands)
            {
                if (h.Root == null) continue;
                foreach (Joint j in h.Joints)
                    if (j.Bone != null && ParentFrame(h, j, out Vector3 parentDir, out Vector3 parentBend))
                        Limit(j, parentDir, parentBend, changing);
            }
        }

        /// <summary>
        /// Most a joint bends when it closes on a held surface it does not reach (degrees; fingers knuckle, middle, end; thumb
        /// middle, end): a loosely curled hand rather than a fist through its own palm.
        /// </summary>
        public static readonly float[] WrapFinger = { 75f, 95f, 70f }, WrapThumb = { 0f, 50f, 60f };

        /// <summary>
        /// Closes one hand on a held surface: every joint, knuckle first, bends from straight towards the palm as far as its segment
        /// stays <paramref name="radius"/> (a finger's half thickness) clear of the surface (<paramref name="distance"/>: signed
        /// distance from a world point to it), within its range and <see cref="WrapFinger"/> / <see cref="WrapThumb"/>. Where the
        /// segment after it cannot clear the surface at any bend, the joint opens 10 degrees at a time until it can. A joint whose
        /// segment is inside the surface even straight stays straight. The thumb's base keeps its pose; so do sideways spread and
        /// twist. <paramref name="weight"/> blends from the current bend (0) to the closed one (1).
        /// </summary>
        public void Wrap(bool right, System.Func<Vector3, float> distance, float radius, float weight, System.Action<Transform> changing = null)
        {
            if (distance == null || weight <= 0f) return;
            Hand h = _hands.Find(x => x.Right == right);
            if (h == null || h.Root == null) return;
            weight = Mathf.Clamp01(weight);
            for (int digit = 0; digit < 5; digit++)
            {
                int count = 0;
                foreach (Joint j in h.Joints)
                    if (j.Digit == digit && j.Bone != null && HasEnd(j) && !(digit == 0 && j.Segment == 0) && count < 3)
                    {
                        if (!ParentFrame(h, j, out Vector3 dir, out Vector3 bend)) break;
                        Angles(j, dir, bend, out _given[count], out _spread[count], out _);
                        _chain[count++] = j;
                    }
                if (count == 0) continue;
                for (int i = 0; i < count; i++) changing?.Invoke(_chain[i].Bone);
                Close(h, 0, count, distance, radius);
                if (weight >= 1f) continue;
                // Blend from the given bends, base first (each joint's bend is measured on its parent as it ends up).
                for (int i = 0; i < count; i++)
                {
                    if (!ParentFrame(h, _chain[i], out Vector3 dir, out Vector3 bend)) break;
                    Angles(_chain[i], dir, bend, out float closed, out _, out _);
                    _closed[i] = closed;
                }
                for (int i = 0; i < count; i++)
                {
                    if (!ParentFrame(h, _chain[i], out Vector3 dir, out Vector3 bend)) break;
                    SetBend(_chain[i], dir, bend, Mathf.Lerp(_given[i], _closed[i], weight), _spread[i]);
                }
            }
        }

        // Close an empty hand without a handle. ParentFrame also supplies the axis of a distal
        // phalanx on a rig that ends at that bone, so the fingertip turns back towards the palm.
        public void CloseEmptyFist(bool right, float weight, System.Action<Transform> changing)
        {
            Hand h = _hands.Find(hand => hand.Right == right);
            if (h == null || weight <= 0f) return;
            Joint thumbBase = null, thumbTip = null, indexMiddle = null, indexEnd = null;
            foreach (Joint j in h.Joints)
            {
                if (j.Bone == null) continue;
                if (j.Digit == 0)
                {
                    if (j.Segment == 0) thumbBase = j;
                    if (j.Segment == 2) thumbTip = j;
                    continue;
                }
                if (j.Digit == 1 && j.Segment == 1) indexMiddle = j;
                if (j.Digit == 1 && j.Segment == 2) indexEnd = j;
                BendTo(j, j.Segment == 0 ? 85f : j.Segment == 1 ? 101f : 74f);
            }

            // Place the thumb on the outside of the curled index. The target follows the actual
            // finger, including a model's hand size and the fractional pose during recovery.
            if (thumbBase == null || thumbTip == null || !HasEnd(thumbTip) || indexMiddle == null || indexEnd == null) return;
            foreach (Joint j in h.Joints)
                if (j.Digit == 0 && j.Segment > 0) BendTo(j, j.Segment == 1 ? 44f : 50f);
            Vector3 side = h.Root.rotation * (h.Palm - h.ToLittle).normalized;
            float radius = Vector3.Distance(indexMiddle.Bone.position, indexEnd.Bone.position) * .38f;
            Vector3 contact = Vector3.Lerp(indexMiddle.Bone.position, indexEnd.Bone.position, .55f) + side * radius;
            Transform thumb = thumbBase.Bone;
            Quaternion opposition = Quaternion.FromToRotation(End(thumbTip) - thumb.position, contact - thumb.position);
            changing?.Invoke(thumb);
            thumb.rotation = Quaternion.Slerp(Quaternion.identity, opposition, weight) * thumb.rotation;

            void BendTo(Joint joint, float target)
            {
                if (!ParentFrame(h, joint, out Vector3 dir, out Vector3 bend)) return;
                Angles(joint, dir, bend, out float given, out float spread, out _);
                changing?.Invoke(joint.Bone);
                SetBend(joint, dir, bend, Mathf.Lerp(given, target, weight), Mathf.Lerp(spread, 0f, weight));
            }
        }

        private readonly Joint[] _chain = new Joint[3];
        private readonly float[] _given = new float[3], _spread = new float[3], _closed = new float[3];

        // Bends chain[i] as far as it stays clear, then the rest of the digit; opens chain[i] while the rest cannot clear.
        private bool Close(Hand h, int i, int count, System.Func<Vector3, float> distance, float radius)
        {
            Joint j = _chain[i];
            if (!ParentFrame(h, j, out Vector3 dir, out Vector3 bend)) return false;
            float spread = _spread[i];
            float cap = Mathf.Min(j.Range.FlexMax, (j.Digit == 0 ? WrapThumb : WrapFinger)[j.Segment]);
            float low = Mathf.Max(0f, j.Range.FlexMin);
            // Straight into the surface (a thumb along the stock that meets the prod): the first bend that clears is the lowest.
            while (Enters(j, dir, bend, low, spread, distance, radius))
            {
                low += 5f;
                if (low <= cap) continue;
                if (i + 1 < count) Close(h, i + 1, count, distance, radius);
                return false;
            }
            // Scan up in 5 degree steps to the first bend that enters the surface, then halve the step four times.
            float clear = low;
            for (float a = low + 5f; ; a += 5f)
            {
                float t = Mathf.Min(a, cap);
                if (Enters(j, dir, bend, t, spread, distance, radius))
                {
                    float inside = t;
                    for (int k = 0; k < 4; k++)
                    {
                        float mid = (clear + inside) * .5f;
                        if (Enters(j, dir, bend, mid, spread, distance, radius)) inside = mid; else clear = mid;
                    }
                    break;
                }
                clear = t;
                if (t >= cap) break;
            }
            for (float a = clear; ; a -= 10f)
            {
                float t = Mathf.Max(a, low);
                SetBend(j, dir, bend, t, spread);
                if (i + 1 >= count || Close(h, i + 1, count, distance, radius)) return true;
                if (t <= low) return false;
            }
        }

        /// <summary>Whether the joint's segment, bent <paramref name="flex"/> degrees, comes nearer than <paramref name="radius"/> to the surface.</summary>
        private static bool Enters(Joint j, Vector3 dir, Vector3 bend, float flex, float spread, System.Func<Vector3, float> distance, float radius)
        {
            SetBend(j, dir, bend, flex, spread);
            Vector3 a = j.Bone.position, b = End(j);
            for (int i = 1; i <= 4; i++)
                if (distance(Vector3.Lerp(a, b, i * .25f - .05f)) < radius) return true;
            return false;
        }

        private static bool HasEnd(Joint j) => j.Next != null || j.Tip.sqrMagnitude > 0f;
        private static Vector3 End(Joint j) => j.Next != null ? j.Next.position : j.Bone.TransformPoint(j.Tip);

        /// <summary>The far end of a finger bone's segment (the next joint or the fingertip), for checks and reviews.</summary>
        public bool SegmentEnd(Transform bone, out Vector3 end)
        {
            end = default;
            if (bone == null || !_byBone.TryGetValue(bone, out Joint j) || !HasEnd(j)) return false;
            end = End(j);
            return true;
        }

        private static void SetBend(Joint j, Vector3 parentDir, Vector3 parentBend, float flex, float spread)
        {
            Vector3 side = Vector3.Cross(parentDir, parentBend);
            float fr = flex * Mathf.Deg2Rad, sr = spread * Mathf.Deg2Rad;
            Vector3 wanted = Mathf.Cos(sr) * (Mathf.Cos(fr) * parentDir + Mathf.Sin(fr) * parentBend) + Mathf.Sin(sr) * side;
            j.Bone.rotation = Quaternion.FromToRotation(j.Bone.rotation * j.Along, wanted) * j.Bone.rotation;
        }

        /// <summary>The direction a joint's bend is measured from and the bend side: the segment before it, or for a knuckle the wrist-to-knuckle line and the palm.</summary>
        private bool ParentFrame(Hand h, Joint j, out Vector3 parentDir, out Vector3 parentBend)
        {
            if (j.Parent == null)
            {
                parentDir = (j.Bone.position - h.Root.position).normalized;
                parentBend = Vector3.ProjectOnPlane(h.Root.rotation * h.Palm, parentDir).normalized;
                return true;
            }
            if (!_byBone.TryGetValue(j.Parent, out Joint p)) { parentDir = parentBend = default; return false; }
            parentDir = j.Parent.rotation * p.Along;
            parentBend = j.Parent.rotation * p.Bend;
            return true;
        }

        /// <summary>The bend, spread and twist of one joint, degrees (for checks and reviews).</summary>
        public bool Measure(Transform bone, out float flex, out float spread, out float twist)
        {
            flex = spread = twist = 0f;
            if (bone == null || !_byBone.TryGetValue(bone, out Joint j)) return false;
            Hand h = _hands.Find(x => x.Joints.Contains(j));
            if (h == null || !ParentFrame(h, j, out Vector3 parentDir, out Vector3 parentBend)) return false;
            Angles(j, parentDir, parentBend, out flex, out spread, out twist);
            return true;
        }

        private static void Angles(Joint j, Vector3 parentDir, Vector3 parentBend, out float flex, out float spread, out float twist)
        {
            Vector3 side = Vector3.Cross(parentDir, parentBend);
            Vector3 c = j.Bone.rotation * j.Along;
            flex = Mathf.Atan2(Vector3.Dot(c, parentBend), Vector3.Dot(c, parentDir)) * Mathf.Rad2Deg;
            float inPlane = Mathf.Sqrt(Mathf.Pow(Vector3.Dot(c, parentBend), 2) + Mathf.Pow(Vector3.Dot(c, parentDir), 2));
            spread = Mathf.Atan2(Vector3.Dot(c, side), inPlane) * Mathf.Rad2Deg;
            // Twist: the bone's bend side against the parent's carried over by the shortest swing.
            Vector3 expected = Vector3.ProjectOnPlane(Quaternion.FromToRotation(parentDir, c) * parentBend, c);
            Vector3 actual = Vector3.ProjectOnPlane(j.Bone.rotation * j.Bend, c);
            twist = Vector3.SignedAngle(expected, actual, c);
        }

        private static void Limit(Joint j, Vector3 parentDir, Vector3 parentBend, System.Action<Transform> changing)
        {
            Angles(j, parentDir, parentBend, out float flex, out float spread, out float twist);
            Range r = j.Range;
            float f = Mathf.Clamp(flex, r.FlexMin, r.FlexMax), s = Mathf.Clamp(spread, -r.Spread, r.Spread);
            bool told = false;
            if (!Mathf.Approximately(f, flex) || !Mathf.Approximately(s, spread))
            {
                changing?.Invoke(j.Bone); told = true;
                Vector3 side = Vector3.Cross(parentDir, parentBend);
                float fr = f * Mathf.Deg2Rad, sr = s * Mathf.Deg2Rad;
                Vector3 wanted = Mathf.Cos(sr) * (Mathf.Cos(fr) * parentDir + Mathf.Sin(fr) * parentBend) + Mathf.Sin(sr) * side;
                Vector3 c = j.Bone.rotation * j.Along;
                j.Bone.rotation = Quaternion.FromToRotation(c, wanted) * j.Bone.rotation;
                Angles(j, parentDir, parentBend, out _, out _, out twist);
            }
            float t = Mathf.Clamp(twist, -r.Twist, r.Twist);
            if (!Mathf.Approximately(t, twist))
            {
                if (!told) changing?.Invoke(j.Bone);
                j.Bone.rotation = Quaternion.AngleAxis(t - twist, j.Bone.rotation * j.Along) * j.Bone.rotation;
            }
        }

        /// <summary>The bone's rest position and rotation in the frame of <paramref name="hand"/>, chained through the rest skeleton (current local values where it has no entry).</summary>
        private static (Vector3 p, Quaternion r) RestIn(Transform hand, Transform bone, Dictionary<string, (Vector3 p, Quaternion r)> rest)
        {
            Vector3 p = Vector3.zero;
            Quaternion r = Quaternion.identity;
            for (Transform t = bone; t != null && t != hand; t = t.parent)
            {
                (Vector3 lp, Quaternion lr) = rest.TryGetValue(t.name, out var found) ? found : (t.localPosition, t.localRotation);
                p = lp + lr * p;
                r = lr * r;
            }
            return (p, r);
        }

        /// <summary>Towards the next joint in the bone's own frame; the last bone of a digit runs on from the one before it, as at rest.</summary>
        private static Vector3 AlongOf(Transform bone, Transform next, Dictionary<string, (Vector3 p, Quaternion r)> rest)
        {
            if (next == null && bone.childCount > 0) next = bone.GetChild(0);
            if (next != null)
                return (rest.TryGetValue(next.name, out var n) ? n.p : next.localPosition).normalized;
            (Vector3 lp, Quaternion lr) = rest.TryGetValue(bone.name, out var own) ? own : (bone.localPosition, bone.localRotation);
            return (Quaternion.Inverse(lr) * lp).normalized;
        }
    }
}
