using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.Player
{
    /// <summary>
    /// The bow hand on the riser, the same in first person and on other players' bodies (owner, 7 Dec 2026: the first-person hand
    /// missed the grip, the third-person one hid its little finger and sank into the wood). Where the hand goes: the riser's axis
    /// through its palm, its index finger along <see cref="BowRiserGeometry.IndexLine"/> under the shelf, the hand turned on the bow
    /// as the bodies' reference hand holds it (<see cref="FrameOnBow"/>). How it closes
    /// (<see cref="Grip"/>): a finger starts from the same fist in both views (<see cref="FistCurl"/>), opens, then its three
    /// joints close together towards the palm, past the fist up to each joint's anatomical limit; a segment whose skin (the hand's
    /// own skinned meshes, as bound) touches the grip stops with the joints before it while the joints after it close on. The
    /// thumb turns at its base out of the wood, or in until it touches the grip. Presentation only.
    /// </summary>
    public static class BowHandFit
    {
        /// <summary>A finger's half thickness round its bone at the knuckle, the middle joint, the last joint and the tip, where the hand's meshes do not say.</summary>
        public static readonly float[] FingerRadius = { .0100f, .0093f, .0085f, .0077f };
        /// <summary>The thumb's half thickness round its three bones where the hand's meshes do not say.</summary>
        public static readonly float[] ThumbRadius = { .0150f, .0110f, .0090f };
        /// <summary>
        /// The fist both views start from: each finger segment's direction from the fingers' line towards the palm, degrees, knuckle
        /// to tip (the bodies' fist, RemoteWeaponPresentation).
        /// </summary>
        public static readonly float[] FistCurl = { 65f, 150f, 215f };
        /// <summary>How far each finger joint opens from the fist before it closes onto the grip, degrees.</summary>
        public static readonly float[] Open = { 70f, 95f, 75f };
        /// <summary>From the middle of the middle and ring knuckles to the riser's axis: into the palm and back towards the wrist, for a hand of <see cref="SpanReference"/>.</summary>
        public const float PalmDepth = .0515f, BackFromKnuckles = .006f;
        /// <summary>Index-to-little knuckle span the depths above are for (the low-poly bodies' hands).</summary>
        public const float SpanReference = .077f;

        /// <summary>
        /// How the hand's frame at its hold point (forward from the wrist to the knuckles, up from the little finger to the index)
        /// turns on the bow: as the low-poly archer's hand holds it in AS_Longbow_Stand_Idle (measured 7 Dec 2026: knuckles towards
        /// the target, the wrist-to-knuckle line 11 degrees away from the arrow's side and 12 degrees up). The owner chose that grip
        /// over the first person's earlier one (knuckles turned 33 degrees towards the arrow side, which hooked the fingers).
        /// </summary>
        public static Quaternion FrameOnBow => Quaternion.Euler(-11.7f, -10.6f, 4f);

        /// <summary>Where on the bow (bow space) the hold point goes, for a hand whose index knuckle lies <paramref name="indexAbove"/> above it along the knuckles.</summary>
        public static Vector3 GripOnBow(float indexAbove) => new Vector3(0f, BowRiserGeometry.IndexLine - indexAbove, 0f);

        /// <summary>
        /// The point of a hand the riser's axis passes through and the hand's frame there; false when a bone is missing. Depends on
        /// the hand and its knuckles only, not on how the fingers are curled.
        /// </summary>
        public static bool HoldPoint(Transform hand, Transform index, Transform middle, Transform ring, Transform little, bool left,
            out Vector3 point, out Quaternion frame, out float indexAbove)
        {
            point = default; frame = Quaternion.identity; indexAbove = 0f;
            if (hand == null || index == null || middle == null || ring == null || little == null) return false;
            Vector3 across = (index.position - little.position) * 1000f;
            float span = across.magnitude / 1000f;
            Vector3 k = across.normalized;
            Vector3 f = Vector3.ProjectOnPlane((middle.position - hand.position) * 1000f, k).normalized;
            if (span < 1e-4f || f.sqrMagnitude < .5f) return false;
            Vector3 palm = Palm(f, k, left);
            float scale = span / SpanReference;
            Vector3 knuckles = (middle.position + ring.position) * .5f;
            point = knuckles + palm * (PalmDepth * scale) - f * (BackFromKnuckles * scale);
            frame = Quaternion.LookRotation(f, k);
            indexAbove = Vector3.Dot(index.position - knuckles, k);
            return true;
        }

        /// <summary>
        /// A hand's palm as its skinned mesh was bound: the bones between the hand and its fingers' first bones that a humanoid
        /// avatar does not map (a rig's metacarpals), turned and placed as bound, and the fingers' first bones placed as bound (their
        /// turn is the finger's curl and stays). A humanoid animator puts these bones at its avatar's skeleton: on the low-poly
        /// bodies (avatar from another model) that turned the little finger's metacarpal 19 degrees, its knuckle 1.4 cm into the
        /// ring finger's; on the first-person gloves it set the knuckles 4.4, 4.6 and 3.1 cm apart where the mesh has 2.2, 2.1 and 2.1.
        /// With <paramref name="phalanges"/> the fingers' second and third bones are placed as bound too (their turn stays): the
        /// first-person gloves' avatar (copied from the Crypt Delver arms) puts them at its own lengths, the index finger's at 61 and
        /// 34 mm where the glove has 42 and 25, which stretches every finger by half.
        /// </summary>
        public static PalmBone[] PalmRest(Animator animator, bool left, bool phalanges = false)
        {
            var found = new List<PalmBone>();
            if (animator == null || !animator.isHuman) return found.ToArray();
            Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (hand == null) return found.ToArray();
            SkinnedMeshRenderer[] skins = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int finger = 0; finger < 5; finger++)
            {
                Transform first = animator.GetBoneTransform((left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal) + finger * 3);
                if (first == null) continue;
                for (Transform bone = first; bone != null && bone != hand; bone = bone.parent)
                {
                    if (found.Exists(p => p.Bone == bone) || !Bound(skins, bone, out Quaternion turn, out Vector3 place)) continue;
                    found.Add(new PalmBone(bone, turn, place, bone != first));
                }
                for (int j = 1; phalanges && j < 3; j++)
                {
                    Transform bone = animator.GetBoneTransform((left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal) + finger * 3 + j);
                    if (bone != null && Bound(skins, bone, out Quaternion turn, out Vector3 place)) found.Add(new PalmBone(bone, turn, place, false));
                }
            }
            return found.ToArray();
        }

        public readonly struct PalmBone
        {
            public readonly Transform Bone;
            public readonly Quaternion Turn;
            public readonly Vector3 Place;
            public readonly bool Turns;
            public PalmBone(Transform bone, Quaternion turn, Vector3 place, bool turns) { Bone = bone; Turn = turn; Place = place; Turns = turns; }
            /// <summary>Puts the bone back as bound (a finger's first bone keeps its turn).</summary>
            public void Apply()
            {
                if (Bone == null) return;
                Bone.localPosition = Place;
                if (Turns) Bone.localRotation = Turn;
            }
        }

        /// <summary>How far a point lies outside the riser (m), the leather included; negative inside.</summary>
        public static float Clearance(Transform riser, Vector3 world) =>
            BowRiserGeometry.Clearance(riser.InverseTransformPoint(world)) * riser.lossyScale.x;

        /// <summary>
        /// One rig's bow hand: its finger and thumb bones, its palm as bound, and its skin (from the rig's skinned meshes as bound,
        /// measured once per set of meshes). Build it once per rig with <see cref="For"/>; then each pose <see cref="RestPalm"/>,
        /// place the hand at <see cref="HoldPoint"/>, and <see cref="Close"/> it onto the riser.
        /// </summary>
        public sealed class Grip
        {
            /// <summary>
            /// Air kept between the skin and the leather, m: covers the skin between the kept points and the skin a joint's two bones
            /// share (the default first-person arms' ring finger went 1.1 mm into the leather with half a millimetre).
            /// </summary>
            public const float Margin = .0010f;
            /// <summary>Parts of a segment's length and sectors round its palm side and flanks one skin point is kept for.</summary>
            public const int Parts = 4, Sectors = 6;
            /// <summary>
            /// How far each finger joint may close past the fist it was given, degrees, and the most it may bend at all (knuckle, middle,
            /// last joint): clinical active ranges for adults (MCP 90, PIP 100-110, DIP 80-90) less 5 degrees.
            /// </summary>
            public static readonly float[] Beyond = { 20f, 60f, 60f }, MostBend = { 85f, 100f, 80f };
            private const int Segments = 15, Coarse = 10, Bisect = 5;
            private const float SideReach = 105f, ThumbStep = 2f, ThumbOut = 60f, ThumbIn = 30f;
            // Inside this radius of the riser's straight middle no point is near the leather (thickest section 32.6 mm + 2.3 mm leather).
            private const float FarRadius = .040f, FarHalfHeight = .075f, NearSurface = .035f;

            public readonly Transform Hand;
            private readonly bool _left;
            private readonly Transform[] _fingers = new Transform[12], _thumb = new Transform[3];
            private readonly PalmBone[] _palm;
            // The rig's skinned meshes that the hand moves, and the skin of those worn now.
            private readonly SkinnedMeshRenderer[] _handSkins;
            private Shape _shape;
            private long _shapeKey;
            private Matrix4x4 _toBow;
            private float _bowScale = 1f;
            // The last fit: the riser, the hand in its frame, the fifteen bones as given and as fitted. The thumb starts from the
            // view's animation and the fingers do not, so each keeps its own: an idle thumb must not search the fingers again.
            private Transform _lastRiser, _thumbRiser;
            private Matrix4x4 _lastHand, _thumbHand;
            private readonly Quaternion[] _given = new Quaternion[Segments], _fitted = new Quaternion[Segments];
            // Each finger bone's turn as its mesh was bound: where every grip starts, whatever the view's animation gave the fingers.
            private readonly Quaternion[] _bound = new Quaternion[12];
            private readonly bool[] _hasBound = new bool[12];

            // Per segment (index, middle, ring and little finger x knuckle, middle and last bone, then the thumb's three bones): skin
            // points in the segment bone's frame, the outermost per part of its length and sector round its palm side and flanks,
            // and its fingertip's end; null where no readable mesh says. The pad at a finger's root and the ball of the thumb are left
            // out: they lie in the palm and go where the hand is placed.
            private sealed class Shape
            {
                public readonly Vector3[][] Points = new Vector3[Segments][];
                public readonly Vector3[] Tip = new Vector3[5];
                public readonly bool[] TipKnown = new bool[5];
                public bool Measured;
                public bool ArcherGlove;
            }

            private static readonly Dictionary<long, Shape> Shapes = new Dictionary<long, Shape>();

            // The key includes mesh instance IDs. Once a scene unloads its assets,
            // these IDs no longer identify the same gloves on the next visit.
            // Live grips retain their measured shape. Additive sections share the cache.
            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            private static void StartSceneCache()
            {
                Shapes.Clear();
                SceneManager.sceneLoaded -= EnterScene;
                SceneManager.sceneLoaded += EnterScene;
            }

            private static void EnterScene(Scene scene, LoadSceneMode mode)
            {
                if (mode == LoadSceneMode.Single) Shapes.Clear();
            }
#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
            public static int CachedShapeCount => Shapes.Count;
#endif

            private static readonly Quaternion[] Opened = new Quaternion[3];
            private static readonly float[] Turned = new float[3], Limit = new float[3];

            // A digit's skin while its joints turn about one axis (bow space): each point as the part that stays, the part that goes
            // with the cosine and the part that goes with the sine of the turn, from its segment's joint. A search then moves no bone.
            private const int Kept = Parts * Sectors + 1;
            private static readonly Vector3[] Stay = new Vector3[3 * Kept], Cosine = new Vector3[3 * Kept], Sine = new Vector3[3 * Kept];
            private static readonly float[] Thick = new float[3 * Kept];
            private static readonly int[] Count = new int[3];
            private static readonly Vector3[] JointStay = new Vector3[3], JointCosine = new Vector3[3], JointSine = new Vector3[3];
            private static readonly Vector3[] Joint = new Vector3[3];
            private static readonly float[] Cos = new float[3], Sin = new float[3];
            private Vector3 _knuckle;

            /// <summary>True when the skin came from the rig's meshes (else fingers of <see cref="FingerRadius"/>).</summary>
            public bool Measured => _shape.Measured;

            /// <summary>Skin points kept for a segment (0 where its bone has no readable mesh).</summary>
            public int PointCount(int segment) => _shape.Points[segment]?.Length ?? 0;

            /// <summary>The least distance from a segment's kept skin to the riser's leather now (m; negative inside), for checks and reviews.</summary>
            public float SkinGap(Transform riser, int segment)
            {
                if (riser == null || Bone(segment) == null) return float.NaN;
                WearShape();
                _toBow = riser.worldToLocalMatrix;
                _bowScale = riser.lossyScale.x;
                return Gap(segment);
            }

            /// <summary>The bow hand of a humanoid rig, or null without one (or without its index, middle, ring and little fingers).</summary>
            public static Grip For(Animator animator, bool left)
            {
                if (animator == null || !animator.isHuman) return null;
                Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (hand == null) return null;
                HumanBodyBones index = left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal;
                for (int finger = 0; finger < 4; finger++) if (animator.GetBoneTransform(index + finger * 3) == null) return null;
                return new Grip(animator, hand, left);
            }

            private Grip(Animator animator, Transform hand, bool left)
            {
                Hand = hand;
                _left = left;
                HumanBodyBones index = left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal;
                HumanBodyBones thumb = left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal;
                for (int i = 0; i < 12; i++) _fingers[i] = animator.GetBoneTransform(index + i);
                for (int i = 0; i < 3; i++) _thumb[i] = animator.GetBoneTransform(thumb + i);
                _palm = PalmRest(animator, left, true);
                SkinnedMeshRenderer[] all = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < 12; i++) _hasBound[i] = _fingers[i] != null && Bound(all, _fingers[i], out _bound[i], out _);
                var skins = new List<SkinnedMeshRenderer>();
                foreach (SkinnedMeshRenderer skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (skin != null && System.Array.IndexOf(skin.bones, hand) >= 0) skins.Add(skin);
                _handSkins = skins.ToArray();
                WearShape();
            }

            // The skin of the meshes worn now (equipment shown and hidden changes it), measured once per set of meshes.
            private void WearShape()
            {
                long key = _left ? 1L : 2L;
                foreach (SkinnedMeshRenderer skin in _handSkins)
                    if (Worn(skin)) key = key * 1000003L + skin.sharedMesh.GetInstanceID();
                if (_shape != null && key == _shapeKey) return;
                _shapeKey = key;
                _lastRiser = _thumbRiser = null;
                if (Shapes.TryGetValue(key, out _shape)) return;
                _shape = new Shape();
                MeasureShape();
                Shapes[key] = _shape;
            }

            private static bool Worn(SkinnedMeshRenderer skin) =>
                skin != null && skin.enabled && skin.gameObject.activeInHierarchy && skin.sharedMesh != null;

            /// <summary>The palm bones back as bound (<see cref="PalmRest"/>); <paramref name="changing"/> hears of each first.</summary>
            public void RestPalm(System.Action<Transform> changing = null)
            {
                foreach (PalmBone bone in _palm)
                {
                    if (bone.Bone == null) continue;
                    changing?.Invoke(bone.Bone);
                    bone.Apply();
                }
            }

            /// <summary><see cref="BowHandFit.HoldPoint"/> of this hand.</summary>
            public bool HoldPoint(out Vector3 point, out Quaternion frame, out float indexAbove) =>
                BowHandFit.HoldPoint(Hand, _fingers[0], _fingers[3], _fingers[6], _fingers[9], _left, out point, out frame, out indexAbove);

            /// <summary>
            /// Closes the four fingers onto the riser and brings the thumb to it (out of the wood, or in until it touches).
            /// <paramref name="changing"/> hears of each bone just before it turns. A hand given the same fist at the same place on
            /// the same riser as last time gets the same fit without searching again.
            /// </summary>
            public void Close(Transform riser, System.Action<Transform> changing = null)
            {
                if (riser == null || Hand == null) return;
                Transform index = _fingers[0], middle = _fingers[3], little = _fingers[9];
                if (index == null || middle == null || little == null) return;
                WearShape();
                _toBow = riser.worldToLocalMatrix;
                _bowScale = riser.lossyScale.x;
                Matrix4x4 handOnBow = _toBow * Hand.localToWorldMatrix;
                bool fitThumb = true;
                if (riser == _lastRiser && Near(handOnBow, _lastHand) && SameGiven(0, 12)) Reuse(0, 12, changing);
                else
                {
                    // The fingers start as bound, so the view's own animation (first-person clip, third-person keys) leaves no twist
                    // or spread in the grip: both views close the same fingers the same way (owner rule, 7 Dec 2026: first person is
                    // the third-person body seen from its eyes).
                    for (int i = 0; i < 12; i++)
                    {
                        if (!_hasBound[i]) continue;
                        changing?.Invoke(_fingers[i]);
                        _fingers[i].localRotation = _bound[i];
                    }
                    Given(0, 12);
                    _lastRiser = riser;
                    _lastHand = handOnBow;
                    Vector3 k = ((index.position - little.position) * 1000f).normalized;
                    Vector3 f = Vector3.ProjectOnPlane((middle.position - Hand.position) * 1000f, k).normalized;
                    fitThumb = k.sqrMagnitude > .5f && f.sqrMagnitude > .5f;
                    if (fitThumb)
                    {
                        Vector3 palm = Palm(f, k, _left);
                        // Which way about the knuckle line bends a finger towards the palm, whatever the rig's axes.
                        float sign = Vector3.Dot(Quaternion.AngleAxis(10f, k) * f, palm) > 0f ? 1f : -1f;
                        for (int finger = 0; finger < 4; finger++)
                        {
                            Fist(finger, f, palm, changing);
                            CloseFinger(finger, k, sign, changing);
                        }
                        // The Archer glove's last middle phalanx stops short on the conservative leather
                        // envelope. Fit its measured pad after the other joints have settled.
                        if (_shape.ArcherGlove)
                        {
                            float curl = Mathf.Clamp(MostBend[2] - Bend(1, 2, k, sign), 0f, 6f);
                            Transform tip = _fingers[5];
                            tip.rotation = Quaternion.AngleAxis(sign * curl, k) * tip.rotation;
                        }
                    }
                    Fitted(0, 12);
                }
                if (!fitThumb) { _lastRiser = null; return; }
                if (riser == _thumbRiser && Near(handOnBow, _thumbHand) && SameGiven(12, Segments)) { Reuse(12, Segments, changing); return; }
                Given(12, Segments);
                _thumbRiser = riser;
                _thumbHand = handOnBow;
                FitThumb(changing);
                Fitted(12, Segments);
            }

            private void Given(int from, int to)
            {
                for (int i = from; i < to; i++) if (Bone(i) != null) _given[i] = Bone(i).localRotation;
            }

            private void Fitted(int from, int to)
            {
                for (int i = from; i < to; i++) if (Bone(i) != null) _fitted[i] = Bone(i).localRotation;
            }

            private void Reuse(int from, int to, System.Action<Transform> changing)
            {
                for (int i = from; i < to; i++)
                {
                    Transform bone = Bone(i);
                    if (bone == null) continue;
                    changing?.Invoke(bone);
                    bone.localRotation = _fitted[i];
                }
            }

            private Transform Bone(int segment) => segment < 12 ? _fingers[segment] : _thumb[segment - 12];

            // The rotations a fit started from; a finger bone that starts as bound always does.
            private bool SameGiven(int from, int to)
            {
                for (int i = from; i < to; i++)
                {
                    if (i < 12 && _hasBound[i]) continue;
                    Transform bone = Bone(i);
                    if (bone != null && Mathf.Abs(Quaternion.Dot(bone.localRotation, _given[i])) < .999996f) return false;
                }
                return true;
            }

            private static bool Near(Matrix4x4 a, Matrix4x4 b) =>
                ((Vector3)(a.GetColumn(3) - b.GetColumn(3))).sqrMagnitude < .0003f * .0003f
                && ((Vector3)(a.GetColumn(0) - b.GetColumn(0))).sqrMagnitude < .005f * .005f
                && ((Vector3)(a.GetColumn(1) - b.GetColumn(1))).sqrMagnitude < .005f * .005f;

            // The fist every bow hand starts from, whatever its animation gave it: each segment in the plane of the fingers' line and
            // the palm, at FistCurl from that line, so the four fingers lie side by side as on the bodies (owner, 7 Dec 2026: the
            // third-person grip is the good one, the first-person fingers were fanned and hooked).
            private void Fist(int finger, Vector3 along, Vector3 palm, System.Action<Transform> changing)
            {
                int first = finger * 3;
                for (int j = 0; j < 3; j++)
                {
                    Transform bone = _fingers[first + j];
                    Transform next = j < 2 ? _fingers[first + j + 1] : null;
                    if (bone == null || (j < 2 && next == null)) return;
                    Vector3 current = (j < 2 ? next.position : bone.TransformPoint(TipLocal(finger))) - bone.position;
                    if (current.sqrMagnitude < 1e-10f) continue;
                    float a = FistCurl[j] * Mathf.Deg2Rad;
                    changing?.Invoke(bone);
                    bone.rotation = Quaternion.FromToRotation(current, along * Mathf.Cos(a) + palm * Mathf.Sin(a)) * bone.rotation;
                }
            }

            // A finger opens from its fist, then its joints close together (each at its own rate, to its own limit). The first
            // segment whose skin touches stops with every joint before it, the joints after it close on; then the next, and so on.
            // A segment already in the wood when the finger is open (the hand was placed so) does not stop it.
            private void CloseFinger(int finger, Vector3 k, float sign, System.Action<Transform> changing)
            {
                int first = finger * 3;
                for (int j = 0; j < 3; j++) if (_fingers[first + j] == null) return;
                for (int j = 0; j < 3; j++)
                {
                    Transform bone = _fingers[first + j];
                    changing?.Invoke(bone);
                    bone.rotation = Quaternion.AngleAxis(-sign * Open[j], k) * bone.rotation;
                    Opened[j] = bone.localRotation;
                    Turned[j] = 0f;
                }
                for (int j = 0; j < 3; j++) Limit[j] = Mathf.Clamp(MostBend[j] - Bend(finger, j, k, sign), 0f, Open[j] + Beyond[j]);
                for (int j = 0; j < 3; j++) Take(first + j, j, _fingers[first + j].position, k);
                _knuckle = _toBow.MultiplyPoint3x4(_fingers[first].position);
                int ignored = Touching(0, 0, 0f, sign, true);
                int still = 0;
                float from = 0f;
                while (still < 3)
                {
                    float clear = from, hit = -1f;
                    int touching = -1;
                    for (int i = 1; i <= Coarse; i++)
                    {
                        float s = from + (1f - from) * i / Coarse;
                        touching = Touching(still, ignored, s, sign);
                        if (touching >= 0) { hit = s; break; }
                        clear = s;
                    }
                    if (hit < 0f) { for (int j = still; j < 3; j++) Turned[j] = Limit[j]; break; }
                    for (int i = 0; i < Bisect; i++)
                    {
                        float mid = (clear + hit) * .5f;
                        int now = Touching(still, ignored, mid, sign);
                        if (now >= 0) { hit = mid; touching = now; } else clear = mid;
                    }
                    for (int j = still; j < 3; j++) Turned[j] = clear * Limit[j];
                    still = touching + 1;
                    from = clear;
                }
                // The bones move once, to where the search ended; knuckle first.
                for (int j = 0; j < 3; j++)
                {
                    Transform bone = _fingers[first + j];
                    bone.localRotation = Opened[j];
                    bone.rotation = Quaternion.AngleAxis(sign * Turned[j], k) * bone.rotation;
                }
            }

            // A segment's skin and the joint after it, from `pivot` (world), for turns about `axis` (world, unit).
            private void Take(int segment, int slot, Vector3 pivot, Vector3 axis)
            {
                Transform bone = Bone(segment);
                Vector3[] points = _shape.Points[segment];
                int digit = segment / 3, joint = segment % 3, at = slot * Kept;
                Vector3 end = joint < 2 ? Bone(segment + 1).position : bone.position;
                Split(end - pivot, axis, out JointStay[slot], out JointCosine[slot], out JointSine[slot]);
                if (points != null && points.Length > 0)
                {
                    Matrix4x4 m = bone.localToWorldMatrix;
                    for (int i = 0; i < points.Length; i++, at++)
                    {
                        Split(m.MultiplyPoint3x4(points[i]) - pivot, axis, out Stay[at], out Cosine[at], out Sine[at]);
                        Thick[at] = 0f;
                    }
                    Count[slot] = points.Length;
                    return;
                }
                // Without a readable mesh: the bone's axis and a default finger's thickness, as Gap has it.
                Vector3 a = bone.position, b = joint < 2 ? end : bone.TransformPoint(TipLocal(digit));
                for (int i = 1; i <= 4; i++, at++)
                {
                    Split(Vector3.Lerp(a, b, i / 4f) - pivot, axis, out Stay[at], out Cosine[at], out Sine[at]);
                    Thick[at] = (segment < 12 ? Mathf.Lerp(FingerRadius[joint], FingerRadius[joint + 1], i / 4f) : ThumbRadius[joint]) * Hand.lossyScale.x;
                }
                Count[slot] = 4;
            }

            // v turned by an angle about `axis` = stay + cosine * cos + sine * sin; returned in bow space.
            private void Split(Vector3 v, Vector3 axis, out Vector3 stay, out Vector3 cosine, out Vector3 sine)
            {
                Vector3 along = axis * Vector3.Dot(v, axis);
                stay = _toBow.MultiplyVector(along);
                cosine = _toBow.MultiplyVector(v - along);
                sine = _toBow.MultiplyVector(Vector3.Cross(axis, v));
            }

            // The last segment of the taken finger that touches the grip (skin under Margin from the leather) with the joints from
            // `still` on at progress s of their limits and the others where they stopped, or -1; `all`: every such segment, as bits.
            // Closing a finger only needs the first contact. The thumb and SkinGap still need the true minimum.
            private int Touching(int still, int ignored, float s, float sign, bool all = false)
            {
                float turn = 0f;
                Vector3 joint = _knuckle;
                for (int j = 0; j < 3; j++)
                {
                    turn += sign * (j >= still ? s * Limit[j] : Turned[j]) * Mathf.Deg2Rad;
                    float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
                    Joint[j] = joint; Cos[j] = cos; Sin[j] = sin;
                    joint += JointStay[j] + JointCosine[j] * cos + JointSine[j] * sin;
                }
                int found = all ? 0 : -1;
                for (int j = 2; j >= still; j--)
                {
                    if ((ignored & (1 << j)) != 0 || !Touches(j, Joint[j], Cos[j], Sin[j])) continue;
                    if (!all) return j;
                    found |= 1 << j;
                }
                return found;
            }

            private bool Touches(int slot, Vector3 joint, float cos, float sin)
            {
                float far = (FarRadius - NearSurface) * _bowScale;
                for (int i = slot * Kept, end = i + Count[slot]; i < end; i++)
                {
                    Vector3 stay = Stay[i], c = Cosine[i], n = Sine[i], p;
                    p.x = joint.x + stay.x + c.x * cos + n.x * sin;
                    p.y = joint.y + stay.y + c.y * cos + n.y * sin;
                    p.z = joint.z + stay.z + c.z * cos + n.z * sin;
                    float need = Margin + Thick[i];
                    if (p.y > -FarHalfHeight && p.y < FarHalfHeight && p.x * p.x + p.z * p.z > FarRadius * FarRadius)
                    {
                        if (far >= need || GapOnBow(p) >= need) continue;
                        return true;
                    }
                    if (BowRiserGeometry.OutsideGrip(p, need / _bowScale)) continue;
                    if (BowRiserGeometry.Clearance(p) * _bowScale < need) return true;
                }
                return false;
            }

            // A finger joint's bend towards the palm, degrees: its segment against the one before it (the knuckle against the
            // wrist-to-knuckle line), about the knuckle line.
            private float Bend(int finger, int j, Vector3 k, float sign)
            {
                Vector3 Joint(int i) => i < 3 ? _fingers[finger * 3 + i].position : _fingers[finger * 3 + 2].TransformPoint(TipLocal(finger));
                Vector3 before = j == 0 ? Joint(0) - Hand.position : Joint(j) - Joint(j - 1), after = Joint(j + 1) - Joint(j);
                return sign * Vector3.SignedAngle(Vector3.ProjectOnPlane(before, k), Vector3.ProjectOnPlane(after, k), k);
            }

            // The thumb at its base (a saddle joint): turned out of the wood by as little as clears it (or else as far as leaves it
            // least deep), or turned in until its skin meets the grip.
            private void FitThumb(System.Action<Transform> changing)
            {
                Transform root = _thumb[0];
                if (root == null || _thumb[1] == null || _thumb[2] == null) return;
                // Rotating the base alone leaves the Archer glove's folded distal pad inside the grip.
                // This shared local pose seats it against the back of the wrap, below the top binding.
                // Calibrated on the baked three-joint chain in the glove's own bind frames.
                if (_shape.ArcherGlove && root.parent == Hand)
                {
                    foreach (Transform joint in _thumb) changing?.Invoke(joint);
                    root.localRotation = new Quaternion(.392907f, -.808947f, .051837f, .434278f).normalized;
                    _thumb[1].localRotation = new Quaternion(.131588f, .072489f, .095259f, .984068f).normalized;
                    _thumb[2].localRotation = new Quaternion(.338933f, .020755f, .118957f, .933048f).normalized;
                    return;
                }
                float gap = ThumbGap(out Vector3 at);
                bool inside = gap < Margin;
                Vector3 local = _toBow.MultiplyPoint3x4(at);
                Vector3 outward = (_toBow.inverse.MultiplyVector(new Vector3(local.x, 0f, local.z))).normalized;
                Vector3 axis = Vector3.Cross((at - root.position) * 1000f, (inside ? outward : -outward) * 1000f);
                if (axis.sqrMagnitude < 1e-10f) return;
                axis.Normalize();
                changing?.Invoke(root);
                Quaternion start = root.rotation;
                Vector3 pivot = root.position;
                for (int j = 0; j < 3; j++) Take(12 + j, j, pivot, axis);
                float best = 0f, bestGap = gap;
                for (float angle = ThumbStep; angle <= (inside ? ThumbOut : ThumbIn); angle += ThumbStep)
                {
                    float now = ThumbGap(pivot, angle);
                    if (inside)
                    {
                        if (now >= Margin) { best = angle; break; }
                        if (now > bestGap) { bestGap = now; best = angle; }
                    }
                    else if (now < Margin) break;
                    else best = angle;
                }
                root.rotation = Quaternion.AngleAxis(best, axis) * start;
            }

            private float ThumbGap(out Vector3 at)
            {
                float least = float.MaxValue;
                at = _thumb[2].position;
                for (int j = 0; j < 3; j++)
                {
                    float gap = Gap(12 + j, out Vector3 point);
                    if (gap < least) { least = gap; at = point; }
                }
                return least;
            }

            // The same least distance with the taken thumb turned by an angle at its base. A point that lies outside the grip by more
            // than the least so far cannot lower it.
            private float ThumbGap(Vector3 pivot, float angle)
            {
                float cos = Mathf.Cos(angle * Mathf.Deg2Rad), sin = Mathf.Sin(angle * Mathf.Deg2Rad), least = float.MaxValue;
                Vector3 joint = _toBow.MultiplyPoint3x4(pivot);
                for (int slot = 0; slot < 3; slot++)
                    for (int i = slot * Kept, end = i + Count[slot]; i < end; i++)
                    {
                        Vector3 p = joint + Stay[i] + Cosine[i] * cos + Sine[i] * sin;
                        bool far = p.y > -FarHalfHeight && p.y < FarHalfHeight && p.x * p.x + p.z * p.z > FarRadius * FarRadius;
                        if (!far && BowRiserGeometry.OutsideGrip(p, Mathf.Max(0f, least + Thick[i]) / _bowScale)) continue;
                        float gap = GapOnBow(p) - Thick[i];
                        if (gap < least) least = gap;
                    }
                return least;
            }

            private float Gap(int segment) => Gap(segment, out _);

            // The least distance from a segment's skin to the leather (m; negative inside): its kept skin points, or where no mesh
            // said, its bone's axis less a default finger's thickness.
            private float Gap(int segment, out Vector3 at)
            {
                Transform bone = Bone(segment);
                at = bone.position;
                float least = float.MaxValue;
                Vector3[] points = _shape.Points[segment];
                if (points != null && points.Length > 0)
                {
                    Matrix4x4 m = bone.localToWorldMatrix;
                    foreach (Vector3 p in points)
                    {
                        Vector3 world = m.MultiplyPoint3x4(p);
                        float gap = BowGap(world);
                        if (gap < least) { least = gap; at = world; }
                    }
                    return least;
                }
                int digit = segment / 3, joint = segment % 3;
                Vector3 a = bone.position, b = joint < 2 ? Bone(segment + 1).position : bone.TransformPoint(TipLocal(digit));
                for (int i = 1; i <= 4; i++)
                {
                    Vector3 p = Vector3.Lerp(a, b, i / 4f);
                    float radius = segment < 12 ? Mathf.Lerp(FingerRadius[joint], FingerRadius[joint + 1], i / 4f) : ThumbRadius[joint];
                    float gap = BowGap(p) - radius * Hand.lossyScale.x;
                    if (gap < least) { least = gap; at = p; }
                }
                return least;
            }

            // Clearance of a world point from the riser (m), with points well away from the grip's middle answered at once.
            private float BowGap(Vector3 world) => GapOnBow(_toBow.MultiplyPoint3x4(world));

            private float GapOnBow(Vector3 p)
            {
                if (p.y > -FarHalfHeight && p.y < FarHalfHeight)
                {
                    float r2 = p.x * p.x + p.z * p.z;
                    if (r2 > FarRadius * FarRadius) return (Mathf.Sqrt(r2) - NearSurface) * _bowScale;
                }
                return BowRiserGeometry.Clearance(p) * _bowScale;
            }

            private Vector3 TipLocal(int digit)
            {
                if (_shape.TipKnown[digit]) return _shape.Tip[digit];
                Transform last = digit < 4 ? _fingers[digit * 3 + 2] : _thumb[2], before = digit < 4 ? _fingers[digit * 3 + 1] : _thumb[1];
                return last.InverseTransformPoint(Tip(last, before));
            }

            private Transform SegmentBone(int segment, int offset)
            {
                int digit = segment / 3, joint = segment % 3 + offset;
                if (joint < 0 || joint > 2) return null;
                return digit < 4 ? _fingers[digit * 3 + joint] : _thumb[joint];
            }

            // Every skinned vertex that follows one of the hand's segment bones most, placed round that segment as bound: per part of
            // its length and sector round its palm side and flanks (the back of a finger never meets the grip), the one farthest
            // from the bone is kept, in the bone's frame; a fingertip ends where its last bone's vertices end, its end point kept too.
            private void MeasureShape()
            {
                const int cells = Parts * Sectors + 1;
                var best = new float[Segments * cells];
                var kept = new Vector3[Segments * cells];
                var has = new bool[Segments * cells];
                var start = new Vector3[Segments];
                var along = new Vector3[Segments];
                var side = new Vector3[Segments];
                var flank = new Vector3[Segments];
                var length = new float[Segments];
                int middleTipSkins = 0;
                foreach (SkinnedMeshRenderer skin in _handSkins)
                {
                    if (!Worn(skin) || !skin.sharedMesh.isReadable) continue;
                    Mesh mesh = skin.sharedMesh;
                    Transform[] bones = skin.bones;
                    Matrix4x4[] bind = mesh.bindposes;
                    int IndexOf(Transform t) { int i = t == null ? -1 : System.Array.IndexOf(bones, t); return i < bind.Length ? i : -1; }
                    Vector3 At(int i) => bind[i].inverse.GetColumn(3);
                    int hand = IndexOf(Hand), index = IndexOf(_fingers[0]), middle = IndexOf(_fingers[3]), little = IndexOf(_fingers[9]);
                    if (hand < 0 || index < 0 || middle < 0 || little < 0) continue;
                    Vector3 k = (At(index) - At(little)).normalized;
                    Vector3 f = Vector3.ProjectOnPlane(At(middle) - At(hand), k).normalized;
                    Vector3 palm = Palm(f, k, _left);
                    Vector3 thumbBend = (palm - k).normalized;   // the thumb bends across the palm towards the little finger
                    var segmentOf = new int[bones.Length];
                    for (int i = 0; i < segmentOf.Length; i++) segmentOf[i] = -1;
                    var boneOf = new int[Segments];
                    for (int s = 0; s < Segments; s++)
                    {
                        boneOf[s] = -1;
                        int bone = IndexOf(SegmentBone(s, 0));
                        if (bone < 0) continue;
                        Vector3 a = At(bone), end;
                        int next = IndexOf(SegmentBone(s, 1));
                        if (next >= 0) end = At(next);
                        else
                        {
                            int before = IndexOf(SegmentBone(s, -1));
                            if (before < 0) continue;
                            end = a + (a - At(before)) * .85f;
                        }
                        length[s] = (end - a).magnitude;
                        if (length[s] < 1e-5f) continue;
                        start[s] = a;
                        along[s] = (end - a) / length[s];
                        side[s] = Vector3.ProjectOnPlane(s < 12 ? palm : thumbBend, along[s]).normalized;
                        flank[s] = Vector3.Cross(along[s], side[s]);
                        boneOf[s] = bone;
                        segmentOf[bone] = s;
                    }
                    Vector3[] vertices = mesh.vertices;
                    BoneWeight[] weights = mesh.boneWeights;
                    if (weights.Length != vertices.Length) continue;
                    var segmentOfVertex = new int[vertices.Length];
                    var reach = new float[Segments];
                    var reachAt = new int[Segments];
                    for (int v = 0; v < vertices.Length; v++)
                    {
                        int bone = Most(weights[v]);
                        int s = bone >= 0 && bone < segmentOf.Length ? segmentOf[bone] : -1;
                        segmentOfVertex[v] = s;
                        if (s < 0 || s % 3 != 2) continue;
                        float on = Vector3.Dot(vertices[v] - start[s], along[s]);
                        if (on > reach[s]) { reach[s] = on; reachAt[s] = v; }
                    }
                    if (_left && reach[5] > 0f)
                    {
                        middleTipSkins++;
                        // Calibrated against the baked glove and rendered riser in draw, hold and
                        // release. Keep the unadjusted fit for other gloves or layered fingertips.
                        _shape.ArcherGlove = middleTipSkins == 1 && mesh.name == "Archer_GlovesLeather";
                    }
                    // The fingertips end where their skin does.
                    for (int s = 2; s < Segments; s += 3)
                    {
                        if (boneOf[s] < 0 || reach[s] < length[s] * .5f) continue;
                        int digit = s / 3;
                        length[s] = reach[s];
                        Vector3 tip = bind[boneOf[s]].MultiplyPoint3x4(start[s] + along[s] * reach[s]);
                        if (!_shape.TipKnown[digit] || tip.sqrMagnitude > _shape.Tip[digit].sqrMagnitude)
                        {
                            _shape.Tip[digit] = tip;
                            _shape.TipKnown[digit] = true;
                        }
                        int cell = s * cells + cells - 1;
                        if (!has[cell] || reach[s] > best[cell])
                        {
                            best[cell] = reach[s];
                            kept[cell] = bind[boneOf[s]].MultiplyPoint3x4(vertices[reachAt[s]]);
                            has[cell] = true;
                        }
                    }
                    float scale = skin.transform.lossyScale.x;
                    for (int v = 0; v < vertices.Length; v++)
                    {
                        int s = segmentOfVertex[v];
                        if (s < 0) continue;
                        Vector3 d = vertices[v] - start[s];
                        float on = Vector3.Dot(d, along[s]), t = on / length[s];
                        float from = s == 12 ? .5f : s % 3 == 0 && s < 12 ? .25f : 0f;
                        if (t < from || t > 1f) continue;
                        Vector3 off = d - along[s] * on;
                        float r = off.magnitude;
                        if (r < 1e-6f) continue;
                        float angle = Mathf.Atan2(Vector3.Dot(off, flank[s]), Vector3.Dot(off, side[s])) * Mathf.Rad2Deg;
                        if (Mathf.Abs(angle) > SideReach) continue;
                        int sector = Mathf.Min(Sectors - 1, (int)((angle + SideReach) / (2f * SideReach) * Sectors));
                        int cell = s * cells + Mathf.Min(Parts - 1, (int)(t * Parts)) * Sectors + sector;
                        if (has[cell] && r * scale <= best[cell]) continue;
                        best[cell] = r * scale;
                        kept[cell] = bind[boneOf[s]].MultiplyPoint3x4(vertices[v]);
                        has[cell] = true;
                    }
                }
                var points = new List<Vector3>();
                for (int s = 0; s < Segments; s++)
                {
                    points.Clear();
                    for (int c = 0; c < cells; c++) if (has[s * cells + c]) points.Add(kept[s * cells + c]);
                    if (points.Count == 0) continue;
                    _shape.Points[s] = points.ToArray();
                    _shape.Measured = true;
                }
            }

            private static int Most(BoneWeight w)
            {
                int bone = w.boneIndex0;
                float most = w.weight0;
                if (w.weight1 > most) { most = w.weight1; bone = w.boneIndex1; }
                if (w.weight2 > most) { most = w.weight2; bone = w.boneIndex2; }
                if (w.weight3 > most) { most = w.weight3; bone = w.boneIndex3; }
                return most > 0f ? bone : -1;
            }
        }

        // A bone's turn and place in its parent as a skinned mesh bound both: from the mesh's bind poses.
        private static bool Bound(SkinnedMeshRenderer[] skins, Transform bone, out Quaternion turn, out Vector3 place)
        {
            turn = Quaternion.identity; place = Vector3.zero;
            foreach (SkinnedMeshRenderer skin in skins)
            {
                if (skin == null || skin.sharedMesh == null) continue;
                Transform[] bones = skin.bones;
                Matrix4x4[] bind = skin.sharedMesh.bindposes;
                int child = System.Array.IndexOf(bones, bone), parent = System.Array.IndexOf(bones, bone.parent);
                if (child < 0 || parent < 0 || child >= bind.Length || parent >= bind.Length) continue;
                turn = Quaternion.Inverse(bind[parent].inverse.rotation) * bind[child].inverse.rotation;
                place = (bind[parent] * bind[child].inverse).GetColumn(3);
                return true;
            }
            return false;
        }

        // Unity's cross: for a right hand (fingers x little-to-index) points out of the palm; a left hand's palm is on the other side.
        private static Vector3 Palm(Vector3 fingers, Vector3 knuckles, bool left) =>
            Vector3.Cross(fingers, knuckles).normalized * (left ? -1f : 1f);

        // A finger's tip: its last bone's child where the rig has one, else the last bone carried on by 85% of the one before.
        private static Vector3 Tip(Transform last, Transform before)
        {
            if (last.childCount > 0 && (last.GetChild(0).position - last.position).sqrMagnitude > 1e-6f) return last.GetChild(0).position;
            Vector3 along = before != null ? last.position - before.position : last.forward * .02f;
            return last.position + along * .85f;
        }
    }
}
