using Emberdelve.Combat;
using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// How a body (a bot, another player, the player's own seen from its eyes) moves a sword: the ready stance, the
    /// guard, the combo strikes, the riposte, the way back to the ready stance after each, and the reactions (parried, blocks).
    /// One <see cref="Set"/> of tables per weapon: the arming sword (BodySwordMotion.Keys.cs) and the rapier
    /// (BodySwordMotion.RapierKeys.cs, the reference's rapier montages; owner, 8 Dec 2026: our own rapier chain kept, "only a
    /// proper animation for it").
    ///
    /// Source: key poses measured on the reference game's own third-person montages for the arming sword (one animation serves
    /// both of its views) by Tools/DarkerReference/player_bones.py and body_keys.py (BodySwordMotion.Keys.cs); the numbers are in
    /// D:/DarkAndDarker-study/Player/ArmingSword and Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md (owner's requests,
    /// 6 Dec 2026: "transfer their attacks and blocks exactly", "the stick bones must coincide"). Sparse poses only: each
    /// phase's ends and as many more as keep every joint within 2 cm of the reference between keys (3 to 27 per clip): where
    /// the sword hand is, where the blade points, where both elbows and the free hand are, and the whole stance (hip joints,
    /// knees, ankles, pelvis, chest, head and feet turns). The timing (the authority's <see cref="SwingTiming"/>) and the
    /// joints that reach each key, inside their ranges, are ours.
    ///
    /// Positions: metres from the eye in the aim frame (x right, y up, z ahead). Blade: yaw + right, pitch + up (0/0 is straight
    /// ahead). Turns in degrees, yaw + right of the body's forward; chest and head pitch + up (a lean forward is negative).
    /// A strike's phase: 0-1 wind-up, 1-2 active, 2-3 recovery, 3-4 back to the ready stance (<see cref="Move.TailSeconds"/>).
    /// </summary>
    public static partial class BodySwordMotion
    {
        /// <summary>
        /// The legs, the pelvis and the trunk of a key pose (owner, 6 Dec 2026: the stick skeletons must coincide, not only the
        /// hands): where the hip joints' midpoint (Pelvis), both knees and both ankles are, in metres from the body's root on the
        /// ground in its own frame (x right, y up, z ahead, at the reference's size: <see cref="ReferencePelvisHeight"/> scales
        /// them to a body; an ankle's height is counted from the reference's rest ankle, <see cref="ReferenceAnkleHeight"/>, so a
        /// body puts its foot as far above its own rest ankle), and how the pelvis, the chest, the head and both feet are turned
        /// from their rest pose in that frame. Invalid in a pose without it.
        /// </summary>
        public struct Stance
        {
            public bool Valid;
            public Vector3 Pelvis, KneeL, KneeR, AnkleL, AnkleR;
            public Quaternion PelvisTurn, ChestTurn, HeadTurn, FootTurnL, FootTurnR;
            /// <summary>
            /// How much of <see cref="ReferenceChestRest"/> the chest takes: 1 for a key measured on the reference, 0 for a pose
            /// authored on our own body; blended between them as the poses are.
            /// </summary>
            public float RestFix;

            public static Stance Lerp(in Stance a, in Stance b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));

            /// <summary>As <see cref="Lerp"/>, past either pose for t outside 0..1 (a pose carried on at its own pace).</summary>
            public static Stance LerpUnclamped(in Stance a, in Stance b, float t)
            {
                if (!a.Valid || !b.Valid) return t < .5f ? a : b;
                return new Stance
                {
                    Valid = true,
                    Pelvis = Vector3.LerpUnclamped(a.Pelvis, b.Pelvis, t), KneeL = Vector3.LerpUnclamped(a.KneeL, b.KneeL, t), KneeR = Vector3.LerpUnclamped(a.KneeR, b.KneeR, t),
                    AnkleL = Vector3.LerpUnclamped(a.AnkleL, b.AnkleL, t), AnkleR = Vector3.LerpUnclamped(a.AnkleR, b.AnkleR, t),
                    PelvisTurn = Quaternion.SlerpUnclamped(a.PelvisTurn, b.PelvisTurn, t), ChestTurn = Quaternion.SlerpUnclamped(a.ChestTurn, b.ChestTurn, t),
                    HeadTurn = Quaternion.SlerpUnclamped(a.HeadTurn, b.HeadTurn, t), FootTurnL = Quaternion.SlerpUnclamped(a.FootTurnL, b.FootTurnL, t),
                    FootTurnR = Quaternion.SlerpUnclamped(a.FootTurnR, b.FootTurnR, t), RestFix = Mathf.LerpUnclamped(a.RestFix, b.RestFix, t),
                };
            }
        }

        /// <summary>
        /// The reference body's hip joints above the ground in its rest pose (m): 95.8 cm on its body mesh
        /// (Characters/Player/Meshes/SK_DC_PC_Male_Body, pelvis and thighs 95.3 cm above the root, the soles 0.5 cm below it).
        /// A stance's positions are scaled by a body's own rest hip height (<see cref="HumanJointRanges.Body.RestHipsHeight"/>) over this.
        /// </summary>
        public const float ReferencePelvisHeight = 0.958f;
        /// <summary>The reference body's ankles (foot bones) above the ground in its rest pose (m): 14.0 cm.</summary>
        public const float ReferenceAnkleHeight = 0.140f;

        public struct Pose
        {
            public Vector3 Grip, Blade, Elbow, LeftHand, LeftElbow;
            public float ChestYaw, ChestPitch, PelvisYaw, HeadYaw, HeadPitch;
            /// <summary>
            /// How the reference's sword hand is turned: its fingers (wrist to the middle finger's base) and its palm, as a ranged
            /// key's (aim frame). The blade alone does not say how far the forearm turns where it lies along the forearm (a
            /// thrust, the end of a cut); the hand's own turn does (owner, 7 Dec 2026: no jerk of the weapon or the body anywhere).
            /// </summary>
            public Vector3 RightFingers, RightPalm;
            internal float HandSpread;
            /// <summary>
            /// The reference's sword-side shoulder joint (metres from the standing eye, aim frame; zero when a key has none). The
            /// elbow's swing about the shoulder-grip line is read on the reference's own arm: the key's elbow seen from our
            /// shoulder swung 130 degrees and back in the second cut's wind-up (owner, 7 Dec 2026: no jerk anywhere).
            /// </summary>
            public Vector3 RightShoulderJoint;
            /// <summary>
            /// Each shoulder's rise and bearing from rest on the chest (x, y; degrees), as a ranged key's
            /// (<see cref="SwingMotion.TurnClavicle"/>). The reference lifts its sword shoulder 12 cm over its collar bone in the
            /// second cut's wind-up; a shoulder left low folded the arm to 30 cm of reach and its elbow swung 15 cm a frame.
            /// </summary>
            public Vector2 RightShoulder, LeftShoulder;
            public Stance Body;

            public static Pose Lerp(in Pose a, in Pose b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));

            /// <summary>As <see cref="Lerp"/>, past either pose for t outside 0..1 (a pose carried on at its own pace).</summary>
            public static Pose LerpUnclamped(in Pose a, in Pose b, float t)
            {
                return new Pose
                {
                    Body = Stance.LerpUnclamped(a.Body, b.Body, t),
                    Grip = Vector3.LerpUnclamped(a.Grip, b.Grip, t),
                    Blade = Vector3.SlerpUnclamped(a.Blade, b.Blade, t).normalized,
                    Elbow = Vector3.LerpUnclamped(a.Elbow, b.Elbow, t),
                    LeftHand = Vector3.LerpUnclamped(a.LeftHand, b.LeftHand, t),
                    LeftElbow = Vector3.LerpUnclamped(a.LeftElbow, b.LeftElbow, t),
                    ChestYaw = Mathf.LerpUnclamped(a.ChestYaw, b.ChestYaw, t),
                    ChestPitch = Mathf.LerpUnclamped(a.ChestPitch, b.ChestPitch, t),
                    PelvisYaw = Mathf.LerpUnclamped(a.PelvisYaw, b.PelvisYaw, t),
                    HeadYaw = Mathf.LerpUnclamped(a.HeadYaw, b.HeadYaw, t),
                    HeadPitch = Mathf.LerpUnclamped(a.HeadPitch, b.HeadPitch, t),
                    RightFingers = Vector3.SlerpUnclamped(a.RightFingers, b.RightFingers, t).normalized,
                    HandSpread = Mathf.LerpUnclamped(a.HandSpread, b.HandSpread, t),
                    RightPalm = Vector3.SlerpUnclamped(a.RightPalm, b.RightPalm, t).normalized,
                    RightShoulderJoint = Vector3.LerpUnclamped(a.RightShoulderJoint, b.RightShoulderJoint, t),
                    RightShoulder = Vector2.LerpUnclamped(a.RightShoulder, b.RightShoulder, t),
                    LeftShoulder = Vector2.LerpUnclamped(a.LeftShoulder, b.LeftShoulder, t),
                };
            }
        }

        internal struct Key
        {
            public float Phase;
            public Pose Pose;
        }

        private static Vector3 Direction(float yaw, float pitch)
        {
            float y = yaw * Mathf.Deg2Rad, p = pitch * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(y) * Mathf.Cos(p), Mathf.Sin(p), Mathf.Cos(y) * Mathf.Cos(p));
        }

        /// <summary>A key with the reference's shoulder joint, both shoulders' rise and bearing and its stance (see <see cref="S"/>).</summary>
        private static Key K(float phase, float gx, float gy, float gz, float bladeYaw, float bladePitch, float ex, float ey, float ez,
            float lx, float ly, float lz, float mx, float my, float mz, float chestYaw, float chestPitch, float pelvisYaw, float headYaw, float headPitch,
            float fx, float fy, float fz, float px, float py, float pz, float sx, float sy, float sz,
            float rightRise, float rightBearing, float leftRise, float leftBearing, in Stance body)
        {
            Key key = K(phase, gx, gy, gz, bladeYaw, bladePitch, ex, ey, ez, lx, ly, lz, mx, my, mz, chestYaw, chestPitch, pelvisYaw, headYaw, headPitch, fx, fy, fz, px, py, pz, body);
            key.Pose.RightShoulderJoint = new Vector3(sx, sy, sz);
            key.Pose.RightShoulder = new Vector2(rightRise, rightBearing);
            key.Pose.LeftShoulder = new Vector2(leftRise, leftBearing);
            return key;
        }

        /// <summary>A key with its stance (see <see cref="S"/>).</summary>
        private static Key K(float phase, float gx, float gy, float gz, float bladeYaw, float bladePitch, float ex, float ey, float ez,
            float lx, float ly, float lz, float mx, float my, float mz, float chestYaw, float chestPitch, float pelvisYaw, float headYaw, float headPitch,
            float fx, float fy, float fz, float px, float py, float pz, in Stance body)
        {
            Key key = K(phase, gx, gy, gz, bladeYaw, bladePitch, ex, ey, ez, lx, ly, lz, mx, my, mz, chestYaw, chestPitch, pelvisYaw, headYaw, headPitch);
            key.Pose.RightFingers = new Vector3(fx, fy, fz).normalized;
            key.Pose.RightPalm = new Vector3(px, py, pz).normalized;
            key.Pose.Body = body;
            return key;
        }

        /// <summary>
        /// A stance from 45 numbers: pelvis, left knee, right knee, left ankle, right ankle (xyz each, metres from the root); then
        /// the pelvis, chest, head, left foot and right foot turns, each as the turned forward (xyz) and up (xyz) of the body frame.
        /// </summary>
        internal static Stance S(params float[] v)
        {
            Vector3 P(int i) => new Vector3(v[i], v[i + 1], v[i + 2]);
            Quaternion T(int i) => Quaternion.LookRotation(P(i), P(i + 3));
            return new Stance
            {
                Valid = true, Pelvis = P(0), KneeL = P(3), KneeR = P(6), AnkleL = P(9), AnkleR = P(12),
                PelvisTurn = T(15), ChestTurn = T(21), HeadTurn = T(27), FootTurnL = T(33), FootTurnR = T(39), RestFix = 1f,
            };
        }

        /// <summary>
        /// A measured key's chest turn is the reference pose over the reference's own rest chest; ours stands 10-12 degrees further
        /// forward at rest. Taken as it was onto our rest, the upper spine leant that much past the reference in every armed stance
        /// (spine_02 to spine_03: sword ready 12.5 degrees against 1.3, longbow 9.0 against 0.8, crossbow 4.3 against 0.1), the head
        /// stood 6.6 cm ahead of the reference's, swung 32.9 cm across in the second cut against its 17.6, and the forearm passed
        /// 24.5 cm from it against 31.6. The chest bone takes this back tilt (RemoteWeaponPresentation.PoseStance; the lower spine
        /// does not). 9 degrees, not the 11 that level the spine's segments: the head is what the first-person view shows, and with
        /// 11 it stood 3.2 cm behind the reference's and swung 14.3 cm. With 9 (stick exports, 15 Dec 2026): spine 3.8, 0.7, -3.0
        /// degrees; the head 0.3 cm behind the reference's in the sword's ready stance, 19.9 cm across in the second cut (first and
        /// third: 9.5 and 12.3 against 10.6 and 12.1), the forearm 28.4 cm from it. Original poses authored on our own body (the
        /// greatsword's) do not take it (<see cref="Stance.RestFix"/>). A property: the key tables in the other parts of this class
        /// read it while their static fields start, before a field here would be set.
        /// </summary>
        internal static Quaternion ReferenceChestRest => Quaternion.Euler(-9f, 0f, 0f);

        // phase; grip xyz; blade yaw, pitch; right elbow xyz; left hand xyz; left elbow xyz; chest yaw, pitch; pelvis yaw; head yaw, pitch.
        private static Key K(float phase, float gx, float gy, float gz, float bladeYaw, float bladePitch, float ex, float ey, float ez,
            float lx, float ly, float lz, float mx, float my, float mz, float chestYaw, float chestPitch, float pelvisYaw, float headYaw, float headPitch) =>
            new Key
            {
                Phase = phase,
                Pose = new Pose
                {
                    Grip = new Vector3(gx, gy, gz), Blade = Direction(bladeYaw, bladePitch), Elbow = new Vector3(ex, ey, ez),
                    LeftHand = new Vector3(lx, ly, lz), LeftElbow = new Vector3(mx, my, mz),
                    ChestYaw = chestYaw, ChestPitch = chestPitch, PelvisYaw = pelvisYaw, HeadYaw = headYaw, HeadPitch = headPitch,
                },
            };

        /// <summary>One strike of the table, by the swing pattern it shows.</summary>
        public sealed class Move
        {
            public readonly string PatternId;
            /// <summary>Seconds from the end of the recovery back to the ready stance when nothing follows.</summary>
            public readonly float TailSeconds;
            /// <summary>
            /// The hand and the blade keep the pattern's own shown path (<see cref="SwingMotion.Body"/>) on the keys' body: a strike
            /// of ours whose shape the reference has no montage for (the rapier's thrust from the left). See <see cref="SampleStrike"/>.
            /// </summary>
            public readonly bool OwnPath;
            internal readonly Key[] Keys;
            internal Move(string patternId, float tailSeconds, Key[] keys) : this(patternId, tailSeconds, false, keys) { }
            internal Move(string patternId, float tailSeconds, bool ownPath, Key[] keys) { PatternId = patternId; TailSeconds = tailSeconds; OwnPath = ownPath; Keys = keys; }
        }

        /// <summary>
        /// One weapon's tables: its ready stance, the held guard, the guard's raise and lowering, its strikes and its reactions
        /// (parried, the three blocks), all measured on that weapon's own reference montages.
        /// </summary>
        public sealed class Set
        {
            public readonly string Name;
            public readonly Pose Ready, GuardLoop;
            internal readonly Key[] GuardRaise, GuardLower, Deflected, BlockWeak, BlockMid, BlockHeavy;
            internal readonly Move[] Moves;
            internal readonly int Index;

            internal Set(int index, string name, in Pose ready, in Pose guardLoop, Key[] guardRaise, Key[] guardLower, Move[] moves,
                Key[] deflected, Key[] blockWeak, Key[] blockMid, Key[] blockHeavy)
            {
                Index = index; Name = name; Ready = ready; GuardLoop = guardLoop; GuardRaise = guardRaise; GuardLower = guardLower; Moves = moves;
                Deflected = deflected; BlockWeak = blockWeak; BlockMid = blockMid; BlockHeavy = blockHeavy;
            }

            /// <summary>This set's strike for a swing pattern, if it has one.</summary>
            public bool TryFind(string patternId, out Move move)
            {
                move = null;
                if (string.IsNullOrEmpty(patternId)) return false;
                foreach (Move candidate in Moves)
                    if (candidate.PatternId == patternId) { move = candidate; return true; }
                return false;
            }
        }

        private static Set[] _sets;

        // Built on first use: the tables are static fields in this class's other files, and the order in which the field
        // initialisers of a partial class's files run is not defined (an initialiser here could see them still empty).
        private static Set[] Sets => _sets ??= new[]
        {
            new Set(0, "arming sword", Ready, GuardLoop, GuardRaise, GuardLower, Moves, Deflected, BlockWeak, BlockMid, BlockHeavy),
            new Set(1, "rapier", RapierReady, RapierGuardLoop, RapierGuardRaise, RapierGuardLower, RapierMoves, RapierDeflected,
                RapierBlockWeak, RapierBlockMid, RapierBlockHeavy),
            GreatswordSet(),
        };

        /// <summary>The arming sword's tables (also what a caller without a weapon's set gets).</summary>
        public static Set Arming => Sets[0];
        /// <summary>The rapier's tables.</summary>
        public static Set Rapier => Sets[1];

        /// <summary>Seconds to raise the guard from the ready stance, and to lower it again.</summary>
        public const float GuardRaiseSeconds = 0.4f, GuardLowerSeconds = 0.4f;

        /// <summary>
        /// Hand-over (seconds, see <see cref="PoseHandOver"/>) into a strike, a reaction, a knock (parried, guard-broken) or a guard
        /// change from whatever was shown before. Long enough that a body at rest picks up a clip that starts moving without a
        /// surge (the reference's strikes start moving: the thrust's tip at 21 cm a frame; taken up from rest over 0.3 s it
        /// caught up at 33 cm a frame with a sudden pull, over 0.4 s at 25, owner 7 Dec 2026: no jerk anywhere).
        /// </summary>
        public const float SwingBlendIn = 0.4f, ReactionBlendIn = 0.3f, KnockBlendIn = 0.4f, GuardBlendIn = 0.25f, ReadyBlendIn = 0.4f;

        // The key tables (Ready, GuardLoop, GuardRaise, GuardLower, Moves, Deflected, BlockWeak, BlockMid, BlockHeavy) are in
        // BodySwordMotion.Keys.cs, generated by Tools/DarkerReference/body_keys.py from the reference's stick skeletons.

        /// <summary>The strike for a swing pattern in any set, if one has it.</summary>
        public static bool TryFind(string patternId, out Move move)
        {
            move = null;
            foreach (Set set in Sets)
                if (set.TryFind(patternId, out move)) return true;
            return false;
        }

        /// <summary>The set with a strike for a swing pattern (null when none has one).</summary>
        public static Set SetOf(string patternId)
        {
            foreach (Set set in Sets)
                if (set.TryFind(patternId, out _)) return set;
            return null;
        }

        /// <summary>
        /// The tables that show a weapon's strikes (they then also show its ready stance, guard and reactions): the
        /// set with a strike for the first of its swing patterns that any set has; null for a weapon no set shows.
        /// </summary>
        public static Set SetFor(WeaponData weapon)
        {
            if (weapon != null && weapon.twoHanded && weapon.weaponId == "two_handed_sword") return Sets[2];
            if (weapon == null || weapon.twoHanded || weapon.IsRanged || weapon.isUnarmed || weapon.swingPatterns == null) return null;
            foreach (SwingPatternData pattern in weapon.swingPatterns)
            {
                Set set = pattern != null ? SetOf(pattern.patternId) : null;
                if (set != null && set != Sets[2]) return set;
            }
            return null;
        }

        /// <summary>A weapon whose strikes a table shows (it then also shows its ready stance and guard).</summary>
        public static bool Covers(WeaponData weapon) => SetFor(weapon) != null;

        // ---- Sampling -----------------------------------------------------------------------------------------------------
        // The keys are placed in seconds and joined by cubic Hermite curves (tangents from the neighbouring keys), so the motion is
        // smooth through the keys and across phase changes of different lengths.

        private static readonly float[] Times = new float[64];

        private static Pose Sample(Key[] keys, float[] times, float t)
        {
            int n = keys.Length;
            if (t <= times[0]) return keys[0].Pose;
            if (t >= times[n - 1]) return keys[n - 1].Pose;
            int i = 0;
            while (i < n - 2 && t > times[i + 1]) i++;
            float t0 = times[i], t1 = times[i + 1], h = Mathf.Max(1e-5f, t1 - t0);
            float u = Mathf.Clamp01((t - t0) / h);
            float u2 = u * u, u3 = u2 * u;
            float h00 = 2f * u3 - 3f * u2 + 1f, h10 = u3 - 2f * u2 + u, h01 = -2f * u3 + 3f * u2, h11 = u3 - u2;
            Pose a = keys[i].Pose, b = keys[i + 1].Pose;
            int ip = Mathf.Max(0, i - 1), inx = Mathf.Min(n - 1, i + 2);
            float da = Mathf.Max(1e-5f, times[i + 1] - times[ip]), db = Mathf.Max(1e-5f, times[inx] - times[i]);
            Pose ap = keys[ip].Pose, bn = keys[inx].Pose;

            Vector3 V(Vector3 p0, Vector3 p1, Vector3 pa, Vector3 pb) =>
                h00 * p0 + h10 * h * ((p1 - pa) / da) + h01 * p1 + h11 * h * ((pb - p0) / db);
            float F(float p0, float p1, float pa, float pb) =>
                h00 * p0 + h10 * h * ((p1 - pa) / da) + h01 * p1 + h11 * h * ((pb - p0) / db);

            Vector3 blade = V(a.Blade, b.Blade, ap.Blade, bn.Blade);
            Vector3 fingers = V(a.RightFingers, b.RightFingers, ap.RightFingers, bn.RightFingers), palm = V(a.RightPalm, b.RightPalm, ap.RightPalm, bn.RightPalm);
            Stance body = a.Body;
            if (a.Body.Valid && b.Body.Valid)
            {
                Stance sa = a.Body, sb = b.Body, sp = ap.Body.Valid ? ap.Body : a.Body, sn = bn.Body.Valid ? bn.Body : b.Body;
                body = new Stance
                {
                    Valid = true,
                    Pelvis = V(sa.Pelvis, sb.Pelvis, sp.Pelvis, sn.Pelvis), KneeL = V(sa.KneeL, sb.KneeL, sp.KneeL, sn.KneeL),
                    KneeR = V(sa.KneeR, sb.KneeR, sp.KneeR, sn.KneeR), AnkleL = V(sa.AnkleL, sb.AnkleL, sp.AnkleL, sn.AnkleL),
                    AnkleR = V(sa.AnkleR, sb.AnkleR, sp.AnkleR, sn.AnkleR),
                    // Turns: along the great arc between the two keys at the key interval's own pace (no stop at a key).
                    PelvisTurn = Quaternion.Slerp(sa.PelvisTurn, sb.PelvisTurn, u), ChestTurn = Quaternion.Slerp(sa.ChestTurn, sb.ChestTurn, u),
                    HeadTurn = Quaternion.Slerp(sa.HeadTurn, sb.HeadTurn, u), FootTurnL = Quaternion.Slerp(sa.FootTurnL, sb.FootTurnL, u),
                    FootTurnR = Quaternion.Slerp(sa.FootTurnR, sb.FootTurnR, u), RestFix = Mathf.Lerp(sa.RestFix, sb.RestFix, u),
                };
            }
            else if (b.Body.Valid && u >= .5f) body = b.Body;
            return new Pose
            {
                Body = body,
                Grip = V(a.Grip, b.Grip, ap.Grip, bn.Grip),
                Blade = blade.sqrMagnitude > 1e-8f ? blade.normalized : Vector3.Slerp(a.Blade, b.Blade, u),
                RightFingers = fingers.sqrMagnitude > 1e-8f ? fingers.normalized : Vector3.Slerp(a.RightFingers, b.RightFingers, u),
                HandSpread = Mathf.Clamp01(F(a.HandSpread, b.HandSpread, ap.HandSpread, bn.HandSpread)),
                RightPalm = palm.sqrMagnitude > 1e-8f ? palm.normalized : Vector3.Slerp(a.RightPalm, b.RightPalm, u),
                Elbow = V(a.Elbow, b.Elbow, ap.Elbow, bn.Elbow),
                RightShoulderJoint = V(a.RightShoulderJoint, b.RightShoulderJoint, ap.RightShoulderJoint, bn.RightShoulderJoint),
                RightShoulder = new Vector2(F(a.RightShoulder.x, b.RightShoulder.x, ap.RightShoulder.x, bn.RightShoulder.x), F(a.RightShoulder.y, b.RightShoulder.y, ap.RightShoulder.y, bn.RightShoulder.y)),
                LeftShoulder = new Vector2(F(a.LeftShoulder.x, b.LeftShoulder.x, ap.LeftShoulder.x, bn.LeftShoulder.x), F(a.LeftShoulder.y, b.LeftShoulder.y, ap.LeftShoulder.y, bn.LeftShoulder.y)),
                LeftHand = V(a.LeftHand, b.LeftHand, ap.LeftHand, bn.LeftHand),
                LeftElbow = V(a.LeftElbow, b.LeftElbow, ap.LeftElbow, bn.LeftElbow),
                ChestYaw = F(a.ChestYaw, b.ChestYaw, ap.ChestYaw, bn.ChestYaw),
                ChestPitch = F(a.ChestPitch, b.ChestPitch, ap.ChestPitch, bn.ChestPitch),
                PelvisYaw = F(a.PelvisYaw, b.PelvisYaw, ap.PelvisYaw, bn.PelvisYaw),
                HeadYaw = F(a.HeadYaw, b.HeadYaw, ap.HeadYaw, bn.HeadYaw),
                HeadPitch = F(a.HeadPitch, b.HeadPitch, ap.HeadPitch, bn.HeadPitch),
            };
        }

        // Carry the forearm in front of the cuirass as the opening cut finishes low across the body.
        private static void FitArmingFollowThrough(ref Pose pose, Move move, in SwingTiming timing, float seconds)
        {
            if (move.PatternId != "arming_cut_1" || seconds < timing.ActiveEnd) return;
            float acrossTorso = Mathf.InverseLerp(.30f, -.08f, pose.Grip.z);
            float fit = Mathf.SmoothStep(0f, 1f, acrossTorso);
            float forward = .20f * fit;
            pose.Grip.z += forward;
            pose.Elbow.z += forward * .5f;
            // Ease the elbow around the shoulder-to-grip line as the arm crosses the chest.
            Vector3 shoulder = pose.RightShoulderJoint;
            Quaternion swivel = Quaternion.AngleAxis(-8f * fit, pose.Grip - shoulder);
            pose.Elbow = shoulder + swivel * (pose.Elbow - shoulder);
        }

        /// <summary>Seconds of a strike's phase on the swing's own clock (the tail after <see cref="SwingTiming.Total"/>).</summary>
        public static float SecondsAt(float phase, in SwingTiming timing, float tailSeconds)
        {
            if (phase <= 1f) return phase * timing.Windup;
            if (phase <= 2f) return timing.Windup + (phase - 1f) * timing.Active;
            if (phase <= 3f) return timing.ActiveEnd + (phase - 2f) * timing.Recovery;
            return timing.Total + (phase - 3f) * tailSeconds;
        }

        /// <summary>The strike at <paramref name="seconds"/> on its clock (wind-up, active, recovery, then the way back to ready).</summary>
        public static Pose SampleMove(Move move, in SwingTiming timing, float seconds)
        {
            Key[] keys = move.Keys;
            float last = -1f;
            for (int i = 0; i < keys.Length; i++)
            {
                float t = SecondsAt(keys[i].Phase, timing, move.TailSeconds);
                Times[i] = last = Mathf.Max(t, last + 1e-4f);
            }
            return Sample(keys, Times, seconds);
        }

        /// <summary>Seconds from the strike's start until it is back in the ready stance.</summary>
        public static float MoveEnd(Move move, in SwingTiming timing) => timing.Total + move.TailSeconds;

        /// <summary>How far the elbow follows the hand carried onto its own path (the elbow lies about halfway along the arm).</summary>
        public const float OwnPathElbowShare = .5f;

        /// <summary>
        /// The strike at <paramref name="seconds"/> on its clock, as <see cref="SampleMove"/>. A move on our own path
        /// (<see cref="Move.OwnPath"/>) that thrusts from the off side on keys thrusting from the sword side keeps the keys' hand,
        /// its timing and its reach, carried over to the off side by as much as the pattern's shown path for a body stands over
        /// there (<see cref="SwingMotion.TryOffSideThrust"/>, <see cref="SwingMotion.Body"/>), by that path's weight: out of the
        /// keys over the start of the wind-up, in full through the strike, back over the end of the recovery. Any other own-path
        /// move has its hand and blade carried onto the shown path itself (<see cref="SwingMotion.TrySample"/>) by the same weight.
        /// The elbow goes <see cref="OwnPathElbowShare"/> of the hand's way and the hand turns with the blade, so it holds the
        /// handle as the key's hand does; the stance, the trunk, the shoulders and the free arm are the keys'.
        /// The left thrust carried onto the path itself pulled the hand back 35 cm early in the recovery while the keys still
        /// held the thrust out, and turned the key's hand onto the path's blade: the hand went 16 cm out and back at 0.73 s and
        /// the forearm turned 95 and -52 degrees a frame (8 Dec 2026).
        /// </summary>
        public static Pose SampleStrike(Move move, SwingPatternData pattern, in SwingTiming timing, float seconds)
        {
            Pose pose = SampleMove(move, timing, seconds);
            if (!move.OwnPath || pattern == null) return pose;
            Vector3 shift; Quaternion turn; float weight;
            if (SwingMotion.TryOffSideThrust(pattern, timing, seconds, SwingMotion.Body, out Vector3 over, out Quaternion overTurn, out weight))
            {
                weight = Mathf.Clamp01(weight);
                if (weight <= 0f) return pose;
                shift = over * weight;
                turn = Quaternion.Slerp(Quaternion.identity, overTurn, weight);
            }
            else
            {
                if (!SwingMotion.TrySample(pattern, timing, seconds, SwingMotion.Body, out Vector3 hand, out Vector3 blade, out _, out weight)) return pose;
                weight = Mathf.Clamp01(weight);
                if (weight <= 0f || blade.sqrMagnitude < 1e-8f) return pose;
                shift = (hand - pose.Grip) * weight;
                turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(pose.Blade, blade.normalized), weight);
            }
            pose.Grip += shift;
            pose.Elbow += shift * OwnPathElbowShare;
            pose.Blade = (turn * pose.Blade).normalized;
            pose.RightFingers = (turn * pose.RightFingers).normalized;
            pose.RightPalm = (turn * pose.RightPalm).normalized;
            return pose;
        }

        /// <summary>
        /// Seconds of a reload's clock that stand for its <see cref="EasedClock"/> length (a strike's is its wind-up, the
        /// guard's its raise).
        /// </summary>
        public const float StrikeEaseIn = 0.4f;

        /// <summary>
        /// The clock of a clip shown from a standstill: a strike from its beginning, the guard's raise, a reload. The reference's
        /// clips start already moving, as its montages are blended in: the second cut's grip leaves at 30 cm a frame, the
        /// thrust's tip at 21. Handed over from a body at rest, the shown pose fell behind, stood still at 0.13 s and then ran
        /// after the clip at 15 cm a frame of elbow (owner, 7 Dec 2026: no jerk anywhere).
        ///
        /// The clock starts still and reaches the clip's own pace over <see cref="RampShare"/> of the length, along the
        /// least-jerk ramp (10x^3 - 15x^4 + 6x^5: no pace and no acceleration at the start). The time it lost (a sixth of the
        /// length) it makes up from <see cref="RepayFrom"/> over <see cref="RepayShare"/> of the length, by a bump of pace
        /// (30x^2 (1-x)^2) weighted by how slowly the clip itself moves there: (M / (M + m))^2, m the clip's motion there (its
        /// points' travel a second, <see cref="MotionPoints(in Pose, Vector3[])"/>), M its median. After that it is the clip's
        /// own clock, with no lag, at the clip's pace and with no acceleration of its own.
        ///
        /// The clock it replaces (6s^3 - 8s^4 + 3s^5 over the whole wind-up) ran up to 1.5 times the clip's pace where the
        /// riposte flicks its blade: the tip at 65 cm a frame against the reference's 47, its body changing its acceleration
        /// 2.3 times the reference's most. Tried on the reference's own sticks (the solver left out), this one keeps every
        /// strike's, guard's and reload's change of acceleration within 0.9 to 1.4 times the reference's around the same time
        /// (the old one 1.2 to 1.8): the riposte's tip 25, 30, 51, 54, 24 cm a frame, the thrust's rising to 26 and making up
        /// its time where it slows.
        /// </summary>
        public sealed class EasedClock
        {
            /// <summary>Shares of the length: the ramp to the clip's pace; where the making up starts, and over how long.</summary>
            public const float RampShare = .35f, RepayFrom = .15f, RepayShare = 1f;
            /// <summary>Seconds past the length over which the clip's motion is also measured (for its median).</summary>
            public const float Look = .3f;
            private const int Steps = 48, Samples = 32, Points = 16, Smooth = 2;
            private readonly float[] _tau = new float[Steps + 1], _rate = new float[Steps + 1];
            private readonly float[] _motion = new float[Samples], _slow = new float[Samples], _sorted = new float[Samples];
            private readonly Vector3[] _a = new Vector3[Points], _b = new Vector3[Points];
            private float _from, _ramp, _repayAt, _repay, _end, _step, _sampleStep;

            /// <summary>True from <see cref="Start"/> until <see cref="Stop"/>; a stopped clock is the clip's own.</summary>
            public bool On { get; private set; }

            public void Stop() => On = false;

            /// <summary>
            /// Starts the clock at <paramref name="from"/> (the clip's seconds) for a clip whose points at a second
            /// <paramref name="points"/> writes (returning how many).
            /// </summary>
            public void Start(float from, float length, System.Func<float, Vector3[], int> points)
            {
                On = false;
                if (!(length > 1e-3f) || points == null) return;
                _from = from; _ramp = RampShare * length; _repayAt = RepayFrom * length; _repay = RepayShare * length;
                _end = _repayAt + _repay; _step = _end / Steps;
                _sampleStep = Mathf.Max(length + Look, _end) / Samples;
                Vector3[] a = _a, b = _b;
                int n = points(from, a);
                for (int i = 0; i < Samples; i++)
                {
                    int k = Mathf.Min(n, points(from + (i + 1) * _sampleStep, b));
                    float d = 0f;
                    for (int j = 0; j < k; j++) d += Vector3.Distance(a[j], b[j]);
                    _motion[i] = d / _sampleStep;
                    (a, b) = (b, a);
                }
                for (int i = 0; i < Samples; i++)
                {
                    float sum = 0f;
                    for (int j = -Smooth; j <= Smooth; j++) sum += _motion[Mathf.Clamp(i + j, 0, Samples - 1)];
                    _sorted[i] = _slow[i] = sum / (2 * Smooth + 1);
                }
                System.Array.Sort(_sorted);
                float median = .5f * (_sorted[Samples / 2 - 1] + _sorted[Samples / 2]);
                for (int i = 0; i < Samples; i++)
                {
                    float w = median > 1e-5f ? median / (_slow[i] + median) : 1f;
                    _slow[i] = w * w;
                }
                float lo = 0f, hi = 64f;
                for (int i = 0; i < 30; i++)
                {
                    float h = .5f * (lo + hi);
                    if (Run(h, false) < _end) lo = h; else hi = h;
                }
                Run(.5f * (lo + hi), true);
                On = true;
            }

            /// <summary>The clip's seconds shown at <paramref name="seconds"/> (the clip's own past the clock's end).</summary>
            public float At(float seconds)
            {
                float x = seconds - _from;
                if (!On || x <= 0f || x >= _end) return seconds;
                float f = x / _step;
                int i = Mathf.Min((int)f, Steps - 1);
                float u = f - i, u2 = u * u, u3 = u2 * u;
                return _from + (2f * u3 - 3f * u2 + 1f) * _tau[i] + (u3 - 2f * u2 + u) * _rate[i] * _step
                    + (3f * u2 - 2f * u3) * _tau[i + 1] + (u3 - u2) * _rate[i + 1] * _step;
            }

            private static float Ramp(float x) { x = Mathf.Clamp01(x); return x * x * x * (10f - 15f * x + 6f * x * x); }
            private static float Bump(float x) => x <= 0f || x >= 1f ? 0f : 30f * x * x * (1f - x) * (1f - x);

            private float Slow(float tau)
            {
                float x = Mathf.Clamp(tau / _sampleStep - .5f, 0f, Samples - 1);
                int i = Mathf.Min((int)x, Samples - 2);
                return Mathf.LerpUnclamped(_slow[i], _slow[i + 1], x - i);
            }

            private float Rate(float t, float tau, float gain) => Ramp(t / _ramp) + gain * Bump((t - _repayAt) / _repay) * Slow(tau);

            // The clock over its length for a gain of the making up (Heun's steps); kept as the clock's table when `keep`.
            private float Run(float gain, bool keep)
            {
                float tau = 0f, rate = Rate(0f, 0f, gain);
                if (keep) { _tau[0] = 0f; _rate[0] = rate; }
                for (int i = 0; i < Steps; i++)
                {
                    float t = (i + 1) * _step;
                    float guess = Rate(t, tau + rate * _step, gain);
                    tau += .5f * (rate + guess) * _step;
                    rate = Rate(t, tau, gain);
                    if (keep) { _tau[i + 1] = tau; _rate[i + 1] = rate; }
                }
                return tau;
            }
        }

        /// <summary>
        /// The points a sword pose's motion is measured by for its <see cref="EasedClock"/> (metres in the eye frame): the grip,
        /// the blade's tip, both elbows, the free hand, the stance's pelvis, knees, ankles, chest and head.
        /// </summary>
        internal static int MotionPoints(in Pose p, Vector3[] a)
        {
            int n = 0;
            a[n++] = p.Grip; a[n++] = p.Grip + p.Blade * .8f; a[n++] = p.Elbow; a[n++] = p.LeftHand; a[n++] = p.LeftElbow;
            return MotionPoints(p.Body, a, n);
        }

        /// <summary>A stance's points among a pose's motion points (from <paramref name="n"/>; none without a stance).</summary>
        internal static int MotionPoints(in Stance b, Vector3[] a, int n)
        {
            if (!b.Valid) return n;
            Vector3 chest = b.Pelvis + b.ChestTurn * new Vector3(0f, .5f, 0f);
            a[n++] = b.Pelvis; a[n++] = b.KneeL; a[n++] = b.KneeR; a[n++] = b.AnkleL; a[n++] = b.AnkleR;
            a[n++] = chest; a[n++] = chest + b.HeadTurn * new Vector3(0f, .2f, .1f);
            // The toes: a foot rolling onto them is motion too (the riposte's stepping foot was sped up through its roll).
            a[n++] = b.AnkleL + b.FootTurnL * new Vector3(0f, 0f, .15f); a[n++] = b.AnkleR + b.FootTurnR * new Vector3(0f, 0f, .15f);
            return n;
        }

        private static Pose SampleShare(Key[] keys, float share, float seconds)
        {
            for (int i = 0; i < keys.Length; i++) Times[i] = keys[i].Phase * seconds + i * 1e-5f;
            return Sample(keys, Times, share * seconds);
        }

        /// <summary>The arming sword's reaction pose at its progress (0..1), if the table has one for it.</summary>
        public static bool TrySampleReaction(in CombatReactionState reaction, out Pose pose) => TrySampleReaction(Arming, reaction, out pose);

        /// <summary>A set's reaction pose at its progress (0..1), if the set has one for it.</summary>
        public static bool TrySampleReaction(Set set, in CombatReactionState reaction, out Pose pose)
        {
            set ??= Arming;
            Key[] keys = reaction.Kind switch
            {
                CombatReactionKind.Deflected => set.Deflected,
                CombatReactionKind.BlockWeak => set.BlockWeak,
                CombatReactionKind.BlockMid => set.BlockMid,
                // No guard-broken montage in the reference's weapon folders: the heavy block's shape (ours to change).
                CombatReactionKind.BlockHeavy or CombatReactionKind.GuardBroken => set.BlockHeavy,
                _ => null,
            };
            pose = default;
            if (keys == null || !reaction.IsActive) return false;
            pose = SampleShare(keys, reaction.Progress, Mathf.Max(0.05f, reaction.Duration));
            return true;
        }

        public static Pose SampleGuardRaise(float seconds) => SampleGuardRaise(Arming, seconds);
        public static Pose SampleGuardLower(float seconds) => SampleGuardLower(Arming, seconds);
        public static Pose SampleGuardRaise(Set set, float seconds) => SampleShare((set ?? Arming).GuardRaise, Mathf.Clamp01(seconds / GuardRaiseSeconds), GuardRaiseSeconds);
        private static float LowerDuration(Set set) => set == Sets[2] ? .5f : GuardLowerSeconds;

        public static Pose SampleGuardLower(Set set, float seconds)
        {
            float duration = LowerDuration(set);
            return SampleShare((set ?? Arming).GuardLower, Mathf.Clamp01(seconds / duration), duration);
        }

        // ---- What a body shows from one frame to the next ----------------------------------------------------------------

        /// <summary>
        /// The table's memory for one body: the way back to ready after a strike, how long the guard has been up or down, and a
        /// crossfade whenever what it shows changes (a new strike, a reaction, the guard). Review tools that rebuild the body each
        /// frame keep one and hand it to every new <see cref="RemoteWeaponPresentation"/>.
        /// </summary>
        public sealed class Tracker
        {
            internal int Source = -1;
            internal float Fade, FadeLength = 1f;
            internal Pose Shown;
            // The hand-over from one source to the next (see PoseHandOver), on the pose as flat numbers (PoseNumbers).
            internal readonly PoseHandOver Blend = new PoseHandOver(PoseNumbers, PoseTurns, PoseDirections);
            internal readonly float[] Target = new float[PoseNumbers], Result = new float[PoseNumbers];
            internal bool HasShown, WasSwinging, GuardHeld;
            internal Move TailMove;
            internal SwingPatternData TailPattern;
            internal SwingTiming TailTiming;
            internal float TailAt, LastElapsed;
            internal float HitStopAt;
            internal Move GuardCut;
            internal SwingPatternData GuardCutPattern;
            internal float GuardCutAt, GuardCutWeight;
            internal Quaternion GuardHandArc;
            // The clocks of a strike shown from its beginning and of the guard's raise, picking up their pace from a standstill.
            internal readonly EasedClock StrikeClock = new EasedClock(), GuardClock = new EasedClock(), LowerClock = new EasedClock();
            internal float ReadyFor, GreatJoin;
            internal Pose GreatStart;
            internal float GuardFor, LowerFor = float.PositiveInfinity;
            /// <summary>How far the arms have blended from the animated pose into the table's (0..1, kept by the presenter).</summary>
            internal float Hold;
            /// <summary>What the body showed last (observability for review tools and tests).</summary>
            public Pose LastPose => Shown;
            /// <summary>What it is showing: a pattern id, "... back to ready", a reaction, "guard", "lower", "recoil" or "ready".</summary>
            public string State { get; internal set; } = "";
            /// <summary>The weapon's tables it showed last (null before its first step).</summary>
            public Set Tables { get; internal set; }
        }

        private const int SourceReady = 0, SourceGuard = 1, SourceLower = 2, SourceRecoil = 3, SourceReaction = 10, SourceSwing = 100, SourcesPerSet = 1000;

        // ---- The hand-over from one source to the next ---------------------------------------------------------------------
        // When what the body shows changes (a strike, the next strike of the combo, a reaction, the guard), the shown pose keeps
        // the pace it had and its difference to the new target dies away along the least-jerk curve (PoseHandOver). A crossfade
        // from the last pose held still made the thrust leave the second cut's end standing and then surge (owner, 7 Dec 2026: no
        // jerk of the weapon or the body anywhere). Being parried or guard-broken is an impact: the strike's pace is lost there.

        /// <summary>Flat numbers of a pose: grip, elbow, free hand and its elbow; blade; the hand's turn; five angles; the stance; the shoulders.</summary>
        internal const int PoseNumbers = 12 + 3 + 4 + 5 + 15 + 20 + 3 + 4;
        private const int ShoulderAt = PoseNumbers - 7;

        private static void Put(float[] a, ref int i, Vector3 v) { a[i++] = v.x; a[i++] = v.y; a[i++] = v.z; }
        private static void Put(float[] a, ref int i, Quaternion q) { a[i++] = q.x; a[i++] = q.y; a[i++] = q.z; a[i++] = q.w; }

        /// <summary>Where the hand's turn and the stance's five turns start among a pose's numbers; where the blade is.</summary>
        internal static readonly int[] PoseTurns = { 15, 39, 43, 47, 51, 55 }, PoseDirections = { 12 };

        /// <summary>A hand's turn from its fingers and palm directions (identity when it has none).</summary>
        internal static Quaternion HandTurn(Vector3 fingers, Vector3 palm)
        {
            if (fingers.sqrMagnitude < 1e-8f) return Quaternion.identity;
            if (Vector3.Cross(fingers, palm).sqrMagnitude < 1e-8f) return Quaternion.LookRotation(fingers);
            return Quaternion.LookRotation(fingers, palm);
        }
        private static Vector3 V(float[] a, ref int i) { var v = new Vector3(a[i], a[i + 1], a[i + 2]); i += 3; return v; }
        private static Quaternion Q(float[] a, ref int i)
        {
            var q = new Quaternion(a[i], a[i + 1], a[i + 2], a[i + 3]); i += 4;
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m > 1e-6f ? new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m) : Quaternion.identity;
        }
        private static Vector3 Unit(Vector3 v, Vector3 otherwise) => v.sqrMagnitude > 1e-8f ? v.normalized : otherwise;

        // A pose as flat numbers (the turns identity when it has no stance).
        private static void Write(in Pose p, float[] a)
        {
            int i = 0;
            Put(a, ref i, p.Grip); Put(a, ref i, p.Elbow); Put(a, ref i, p.LeftHand); Put(a, ref i, p.LeftElbow);
            Put(a, ref i, p.Blade); Put(a, ref i, HandTurn(p.RightFingers, p.RightPalm));
            a[i++] = p.ChestYaw; a[i++] = p.ChestPitch; a[i++] = p.PelvisYaw; a[i++] = p.HeadYaw; a[i++] = p.HeadPitch;
            Stance b = p.Body;
            Put(a, ref i, b.Pelvis); Put(a, ref i, b.KneeL); Put(a, ref i, b.KneeR); Put(a, ref i, b.AnkleL); Put(a, ref i, b.AnkleR);
            Put(a, ref i, b.Valid ? b.PelvisTurn : Quaternion.identity); Put(a, ref i, b.Valid ? b.ChestTurn : Quaternion.identity);
            Put(a, ref i, b.Valid ? b.HeadTurn : Quaternion.identity); Put(a, ref i, b.Valid ? b.FootTurnL : Quaternion.identity);
            Put(a, ref i, b.Valid ? b.FootTurnR : Quaternion.identity);
            Put(a, ref i, p.RightShoulderJoint);
            a[i++] = p.RightShoulder.x; a[i++] = p.RightShoulder.y; a[i++] = p.LeftShoulder.x; a[i++] = p.LeftShoulder.y;
        }

        // The target moved by flat numbers: directions and turns made whole again; the stance only if the target has one.
        private static Pose Read(float[] a, in Pose target, bool rigidGrip)
        {
            int i = 0;
            Pose p = target;
            p.Grip = V(a, ref i); p.Elbow = V(a, ref i); p.LeftHand = V(a, ref i); p.LeftElbow = V(a, ref i);
            p.Blade = Unit(V(a, ref i), target.Blade);
            Quaternion hand = Q(a, ref i) * Quaternion.Inverse(HandTurn(target.RightFingers, target.RightPalm));   // turned from the target's
            // A high reply can interrupt into the low entry. Use a single rotation there:
            // a separate shortest arc for the axis can pass through the palm normal.
            if (rigidGrip)
            {
                p.Blade = hand * target.Blade;
                p.LeftHand = p.Grip - p.Blade * RemoteWeaponPresentation.SecondHandBelow;
            }
            p.RightFingers = hand * target.RightFingers; p.RightPalm = hand * target.RightPalm;
            p.ChestYaw = a[i++]; p.ChestPitch = a[i++]; p.PelvisYaw = a[i++]; p.HeadYaw = a[i++]; p.HeadPitch = a[i++];
            int at = ShoulderAt;
            p.RightShoulderJoint = V(a, ref at);
            p.RightShoulder = new Vector2(a[at], a[at + 1]); p.LeftShoulder = new Vector2(a[at + 2], a[at + 3]);
            if (!target.Body.Valid) return p;
            Stance b = target.Body;
            b.Pelvis = V(a, ref i); b.KneeL = V(a, ref i); b.KneeR = V(a, ref i); b.AnkleL = V(a, ref i); b.AnkleR = V(a, ref i);
            b.PelvisTurn = Q(a, ref i); b.ChestTurn = Q(a, ref i); b.HeadTurn = Q(a, ref i); b.FootTurnL = Q(a, ref i); b.FootTurnR = Q(a, ref i);
            p.Body = b;
            return p;
        }

        // Spread the early RL cut across more frames; rejoin before the wall sample. A light warp (0.04; 0.21 before): with the
        // chest on our rest (ReferenceChestRest) the hand's turning speed at the first frame of the strike changed by 47 degrees
        // per frame with 0.21, 43 with 0.12 and 40 with 0.04 (AnatomyRangeTests.HandJerkLimit 45; 15 Dec 2026).
        private static float RapierDiagonalVisualTime(in SwingTiming timing, float seconds)
        {
            if (timing.Active <= 0f) return seconds;
            const float endPhase = .6125f;
            float phase = (seconds - timing.Windup) / timing.Active;
            if (!(phase > 0f && phase < endPhase)) return seconds;
            float u = phase / endPhase;
            float edge = u * (1f - u);
            return seconds + timing.Active * (.04f * 16f * edge * edge * (.58f - u));
        }

        private static Pose SampleShownStrike(Move move, in SwingTiming timing, float seconds, SwingPatternData pattern = null)
        {
            Pose pose = SampleStrike(move, pattern, timing, seconds);
            FitArmingFollowThrough(ref pose, move, timing, seconds);
            return pose;
        }

        // With only 0.10 s to finish the first arming cut, sampling its recovery at triple speed
        // folds the hand across the chest in two frames. Spread that arc between the same two poses.
        // Keep the original keys for a normal recovery, and the original clock for contact and combos.
        private static Pose EaseHitRecovery(in Pose original, Move move, SwingPatternData pattern,
            in SwingTiming timing, float shown, float hitAt)
        {
            float held = hitAt + WeaponVisualRig.HitStopSeconds * WeaponVisualRig.HitStopRate;
            if (shown <= held || shown >= timing.Total) return original;
            float remaining = timing.Total - hitAt - WeaponVisualRig.HitStopSeconds;
            float compression = Mathf.Clamp01(1f - 2f * remaining / (timing.Total - held));
            if (compression <= 0f) return original;
            Pose contact = SampleShownStrike(move, timing, held, pattern);
            Pose end = SampleShownStrike(move, timing, timing.Total, pattern);
            Quaternion arc = Quaternion.identity;
            Pose spread = BlendCut(ref arc, contact, end, Mathf.InverseLerp(held, timing.Total, shown));
            return Pose.Lerp(original, spread, Mathf.SmoothStep(0f, 1f, 3f * compression));
        }

        // The chest turns through about a right angle between these poses. Blend the arm targets
        // in that moving frame so the hands go around the torso with the shoulders.
        private static Pose BlendCut(ref Quaternion previousArc, in Pose cut, in Pose guard, float t)
        {
            Pose p = Pose.Lerp(cut, guard, t);
            Quaternion from = Quaternion.Inverse(cut.Body.ChestTurn), to = Quaternion.Inverse(guard.Body.ChestTurn);
            Quaternion chest = p.Body.ChestTurn;
            Vector3 shoulder = p.RightShoulderJoint, cutShoulder = cut.RightShoulderJoint, guardShoulder = guard.RightShoulderJoint;
            Vector3 Point(Vector3 a, Vector3 b) =>
                shoulder + chest * Vector3.Lerp(from * (a - cutShoulder), to * (b - guardShoulder), t);
            Vector3 Direction(Vector3 a, Vector3 b) => chest * Vector3.Slerp(from * a, to * b, t);
            p.Grip = Point(cut.Grip, guard.Grip);
            p.Elbow = Point(cut.Elbow, guard.Elbow);
            p.LeftHand = Point(cut.LeftHand, guard.LeftHand);
            p.LeftElbow = Point(cut.LeftElbow, guard.LeftElbow);
            p.Blade = Direction(cut.Blade, guard.Blade);
            Quaternion cutHand = from * HandTurn(cut.RightFingers, cut.RightPalm);
            Quaternion guardHand = to * HandTurn(guard.RightFingers, guard.RightPalm);
            // The moving keys can pass 180 degrees apart during the fade. Keep the same arc
            // as on the preceding frame so the wrist does not reverse around the grip.
            Quaternion arc = guardHand * Quaternion.Inverse(cutHand);
            if (Quaternion.Dot(arc, previousArc) < 0f)
                arc = new Quaternion(-arc.x, -arc.y, -arc.z, -arc.w);
            Vector3 axis = new Vector3(arc.x, arc.y, arc.z);
            float angle = 2f * Mathf.Atan2(axis.magnitude, arc.w) * Mathf.Rad2Deg;
            if (axis.sqrMagnitude < 1e-12f)
                axis = new Vector3(previousArc.x, previousArc.y, previousArc.z);
            previousArc = arc;
            Quaternion hand = chest * Quaternion.AngleAxis(t * angle, axis) * cutHand;
            p.RightFingers = hand * Vector3.forward;
            p.RightPalm = hand * Vector3.up;
            return p;
        }

        // This step's shown pose for `target` (source switched or not).
        private static Pose HandOver(Tracker s, in Pose target, bool switched, bool impact, float seconds, float dt)
        {
            Write(target, s.Target);
            // The two-handed poses already include their entry. Carry the difference from the
            // previous source without subtracting the first part of the new turn a second time.
            bool continuous = s.Tables == Sets[2] && switched && !impact;
            s.Blend.Step(s.Target, switched, impact, seconds, dt, s.Result, continuous ? s.Target : null);
            return Read(s.Result, target, s.Tables == Sets[2] && s.TailMove?.PatternId == "great_thrust" && s.Blend.Active);
        }

        /// <summary>
        /// One frame of a body's sword: what it shows given the authority's swing, recoil, guard and reaction. Priority: being
        /// parried (or guard-broken) over everything, then the own strike, its recoil, a held hit, the guard, its lowering, the way
        /// back to ready after a strike, the ready stance. False when a strike is on that the table has no keys for (the caller
        /// shows it its own way); the tracker then forgets what it showed.
        /// </summary>
        public static bool Step(Tracker s, string patternId, bool swing, float elapsed, in SwingTiming timing, bool recoil, float stop, float recoilProgress,
            bool guard, in CombatReactionState reaction, bool shield, float dt, out Pose pose) =>
            Step(s, SetOf(patternId) ?? s.Tables ?? Arming, null, patternId, swing, elapsed, timing, recoil, stop, recoilProgress, guard, reaction, shield, dt, out pose);

        /// <summary>
        /// As above for a weapon's tables (<see cref="SetFor"/>) and the swing pattern itself, which a strike on our own path
        /// (<see cref="Move.OwnPath"/>) needs.
        /// </summary>
        public static bool Step(Tracker s, Set set, SwingPatternData pattern, bool swing, float elapsed, in SwingTiming timing, bool recoil, float stop,
            float recoilProgress, bool guard, in CombatReactionState reaction, bool shield, float dt, out Pose pose) =>
            Step(s, set ?? Arming, pattern, pattern != null ? pattern.patternId : null, swing, elapsed, timing, recoil, stop, recoilProgress, guard, reaction, shield, dt, out pose);

        private static bool Step(Tracker s, Set set, SwingPatternData pattern, string patternId, bool swing, float elapsed, in SwingTiming timing, bool recoil,
            float stop, float recoilProgress, bool guard, in CombatReactionState reaction, bool shield, float dt, out Pose pose)
        {
            pose = set.Ready;
            if (!(dt >= 0f)) dt = 0f;
            if (s.Tables != set || !guard || swing || recoil || shield || reaction.IsActive)
            {
                s.GuardCut = null;
                s.GuardCutWeight = 0f;
            }
            s.Tables = set;
            bool great = set == Sets[2];
            bool hasMove = set.TryFind(patternId, out Move move);
            bool knocked = reaction.IsActive && (reaction.Kind == CombatReactionKind.Deflected || reaction.Kind == CombatReactionKind.GuardBroken);
            if (guard && !s.GuardHeld)
            {
                s.GuardFor = 0f;
                if (great) s.GuardClock.Stop();
                else s.GuardClock.Start(0f, GuardRaiseSeconds, (seconds, points) => MotionPoints(SampleGuardRaise(set, seconds), points));
            }
            if (!guard && s.GuardHeld)
            {
                s.LowerFor = 0f;
                if (great) s.LowerClock.Stop();
                else s.LowerClock.Start(0f, LowerDuration(set), (seconds, points) => MotionPoints(SampleGuardLower(set, seconds), points));
            }
            s.GuardHeld = guard;
            if (!knocked && (swing || recoil) && !hasMove)
            {
                s.HasShown = false; s.Blend.Reset(); s.TailMove = null; s.TailPattern = null; s.Source = -1; s.WasSwinging = false; s.LowerFor = float.PositiveInfinity; s.State = "untabled";
                return false;
            }

            int source; float blend; Pose target; string state;
            bool swinging = false;
            if (knocked && TrySampleReaction(set, reaction, out target))
            {
                source = SourceReaction + (int)reaction.Kind; blend = great ? .15f : KnockBlendIn; state = reaction.Kind.ToString();
                s.TailMove = null; s.LowerFor = float.PositiveInfinity;
            }
            else if (swing)
            {
                // A new strike (another pattern, or the same one again) fades in from whatever was shown.
                if (!s.WasSwinging || s.TailMove != move || elapsed < s.LastElapsed - 0.03f)
                {
                    s.Source = -1;
                    // Only a strike shown from its beginning eases its clock in; one taken up part-way is handed over as it is.
                    if (!great && elapsed <= 0.05f)
                    {
                        Move shown = move; SwingTiming clock = timing; SwingPatternData path = pattern;
                        s.StrikeClock.Start(elapsed, timing.Windup, (seconds, points) => MotionPoints(SampleStrike(shown, path, clock, seconds), points));
                    }
                    else s.StrikeClock.Stop();
                }
                source = SourceSwing + System.Array.IndexOf(set.Moves, move);
                float visualSeconds = move.PatternId == "rapier_diagonal_rl"
                    ? RapierDiagonalVisualTime(timing, elapsed)
                    : elapsed;
                target = SampleShownStrike(move, timing, s.StrikeClock.At(visualSeconds), pattern);
                if (s.HitStopAt > 0f && move.PatternId == "arming_cut_1")
                    target = EaseHitRecovery(target, move, pattern, timing, elapsed, s.HitStopAt);
                blend = great ? (move.PatternId == "great_thrust" ? .30f : .18f) : SwingBlendIn; state = move.PatternId;
                s.TailMove = move; s.TailPattern = pattern; s.TailTiming = timing; s.TailAt = elapsed; s.LastElapsed = elapsed; s.LowerFor = float.PositiveInfinity;
                swinging = true;
            }
            else if (recoil)
            {
                // Ours (the reference has no wall or guard recoil for this weapon): from where the strike stopped back to ready.
                Pose stopped = SampleStrike(move, pattern, timing, timing.Windup + timing.Active * Mathf.Clamp01(stop));
                target = Pose.Lerp(stopped, set.Ready, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(recoilProgress)));
                source = SourceRecoil; blend = SwingBlendIn; state = "recoil";
                s.TailMove = null; s.LowerFor = float.PositiveInfinity;
            }
            else if (reaction.IsActive && reaction.IsBlock && !shield && TrySampleReaction(set, reaction, out target))
            {
                source = SourceReaction + (int)reaction.Kind; blend = great
                    ? reaction.Kind == CombatReactionKind.BlockWeak ? .05f : reaction.Kind == CombatReactionKind.BlockMid ? .10f : .15f
                    : ReactionBlendIn;
                state = reaction.Kind.ToString();
                s.TailMove = null;
            }
            else if (guard)
            {
                // The reference's raise starts at full pace (the hand at 11 cm a frame), as a strike does: its clock is eased in.
                target = SampleGuardRaise(set, s.GuardClock.At(s.GuardFor));
                if (great && s.GuardFor > GuardRaiseSeconds)
                    target = GreatHold(target, s.GuardFor - GuardRaiseSeconds, true);
                source = SourceGuard; blend = GuardBlendIn; state = "guard";
                // A replicated interruption can enter guard while the upper body is still crossing the chest.
                if (s.WasSwinging && s.TailMove?.PatternId == "arming_cut_1" && !s.Blend.Active
                    && s.LastElapsed + dt < s.TailTiming.Total)
                {
                    s.GuardCut = s.TailMove;
                    s.GuardCutPattern = s.TailPattern;
                    s.GuardHandArc = Quaternion.identity;
                    s.GuardCutAt = s.LastElapsed;
                }
                if (s.GuardCut != null)
                {
                    s.GuardCutAt += dt;
                    float t = Mathf.Clamp01(s.GuardFor / GuardBlendIn);
                    float u = t * t * t * (10f + t * (-15f + 6f * t));
                    s.GuardCutWeight = 1f - u;
                    if (t >= 1f) s.GuardCut = null;
                    else
                    {
                        // The cut as it was shown, with its pattern: sampled without it, the pose could jump at the guard.
                        Pose cut = SampleShownStrike(s.GuardCut, s.TailTiming, s.StrikeClock.At(s.GuardCutAt), s.GuardCutPattern);
                        target = BlendCut(ref s.GuardHandArc, cut, target, u);
                    }
                }
                s.TailMove = null;
            }
            else if (s.LowerClock.At(s.LowerFor) < LowerDuration(set))
            {
                // The reference's lowering also starts at full pace (the blade turning 22 degrees a frame). Handed over from the
                // held guard it stood still for two frames and then ran after the clip at 40 degrees a frame: its clock is eased in.
                target = SampleGuardLower(set, s.LowerClock.At(s.LowerFor));
                source = SourceLower; blend = GuardBlendIn; state = "lower";
            }
            else if (s.TailMove != null)
            {
                s.TailAt = Mathf.Max(s.TailAt, s.TailTiming.Total) + dt;
                target = SampleShownStrike(s.TailMove, s.TailTiming, s.TailAt, s.TailPattern);
                source = SourceSwing + System.Array.IndexOf(set.Moves, s.TailMove); blend = ReadyBlendIn; state = s.TailMove.PatternId + " back to ready";
                if (s.TailAt >= MoveEnd(s.TailMove, s.TailTiming)) s.TailMove = null;
            }
            else
            {
                if (great && !float.IsInfinity(dt)) s.ReadyFor = s.State == "ready" ? s.ReadyFor + dt : 0f;
                target = great ? GreatHold(set.Ready, s.ReadyFor, false) : set.Ready;
                source = SourceReady; blend = ReadyBlendIn; state = "ready";
            }
            s.WasSwinging = swinging;
            if (guard) s.GuardFor += dt;
            if (!guard && s.LowerFor < float.PositiveInfinity) s.LowerFor += dt;

            source += set.Index * SourcesPerSet;   // another weapon's tables are another source
            bool switched = source != s.Source;
            if (switched) { s.Fade = 0f; s.FadeLength = blend; s.Source = source; }
            if (great) GreatEntry(s, switched, state, dt, ref target);
            // The blade has hit a solid surface. Carrying the attack velocity
            // into the return would extrapolate the chest and eyes past contact.
            pose = HandOver(s, target, switched && s.GuardCut == null, knocked || recoil, blend, dt);
            s.Fade += dt;
            s.Shown = pose; s.HasShown = true; s.State = state;
            return true;
        }
    }
}
