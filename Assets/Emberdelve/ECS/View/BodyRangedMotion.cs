using Emberdelve.Combat;
using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// How a body (a bot, another player) handles a bow or a crossbow, seen from outside: the ready stance, the bow's draw, hold
    /// and release, the crossbow's shot, both reloads, the guard and the blocks (owner, 6 Dec 2026: "the bow and the crossbow
    /// shooting, their reload, the block", stick skeletons coinciding with the reference's).
    ///
    /// Source: the reference game's own third-person montages of its longbow and crossbow (Item/Weapon/Longbow, Item/Weapon/Crossbow),
    /// measured by Tools/DarkerReference/player_bones.py and reduced to sparse key poses by body_keys.py --set ranged
    /// (BodyRangedMotion.Keys.cs): each phase's ends and as many more as keep every joint within 2 cm between keys. A key holds
    /// the weapon (origin, ahead, up; the bow's string draw), both wrists and elbows, which way both hands' fingers and palms
    /// face, the arrow in the hand, and the whole stance (<see cref="BodySwordMotion.Stance"/>). The timing is ours: the draw
    /// follows the authority's charge, a reload its progress (the reference reloads at 2.50 s on the bow and 2.673 s on the
    /// crossbow, as our weapons do), the rest the reference's seconds.
    ///
    /// Positions: metres from the standing eye in the aim frame (x right, y up, z ahead). Directions in the same frame.
    /// </summary>
    public static partial class BodyRangedMotion
    {
        public struct Pose
        {
            public BodySwordMotion.Stance Body;
            public Vector3 Weapon, Ahead, Up;
            public float Draw;
            public Vector3 RightHand, RightElbow, LeftHand, LeftElbow;
            public Vector3 RightFingers, RightPalm, LeftFingers, LeftPalm;
            /// <summary>
            /// Each shoulder's rise and bearing from rest on the chest (degrees; x the rise above the chest's level, y the bearing
            /// from straight ahead towards its side): the reference lifts and brings forward its bow shoulder 38 and 20 degrees
            /// into the guard (see SwingMotion.TurnClavicle).
            /// </summary>
            public Vector2 RightShoulder, LeftShoulder;
            /// <summary>0 none, 1 one arrow (in the string hand or on the string), 2 a handful in the string hand (a reload).</summary>
            public int Arrow;
            public bool HasArrowPoints;
            public Vector3 ArrowTail, ArrowTip;

            public static Pose Lerp(in Pose a, in Pose b, float t)
            {
                t = Mathf.Clamp01(t);
                Vector3 D(Vector3 x, Vector3 y) => Vector3.Slerp(x, y, t).normalized;
                return new Pose
                {
                    Body = BodySwordMotion.Stance.Lerp(a.Body, b.Body, t),
                    Weapon = Vector3.Lerp(a.Weapon, b.Weapon, t), Ahead = D(a.Ahead, b.Ahead), Up = D(a.Up, b.Up), Draw = Mathf.Lerp(a.Draw, b.Draw, t),
                    RightHand = Vector3.Lerp(a.RightHand, b.RightHand, t), RightElbow = Vector3.Lerp(a.RightElbow, b.RightElbow, t),
                    LeftHand = Vector3.Lerp(a.LeftHand, b.LeftHand, t), LeftElbow = Vector3.Lerp(a.LeftElbow, b.LeftElbow, t),
                    RightFingers = D(a.RightFingers, b.RightFingers), RightPalm = D(a.RightPalm, b.RightPalm),
                    LeftFingers = D(a.LeftFingers, b.LeftFingers), LeftPalm = D(a.LeftPalm, b.LeftPalm),
                    RightShoulder = Vector2.Lerp(a.RightShoulder, b.RightShoulder, t), LeftShoulder = Vector2.Lerp(a.LeftShoulder, b.LeftShoulder, t),
                    Arrow = t < .5f ? a.Arrow : b.Arrow,
                    HasArrowPoints = t < .5f ? a.HasArrowPoints : b.HasArrowPoints,
                    ArrowTail = a.HasArrowPoints && b.HasArrowPoints ? Vector3.Lerp(a.ArrowTail, b.ArrowTail, t) : t < .5f ? a.ArrowTail : b.ArrowTail,
                    ArrowTip = a.HasArrowPoints && b.HasArrowPoints ? Vector3.Lerp(a.ArrowTip, b.ArrowTip, t) : t < .5f ? a.ArrowTip : b.ArrowTip,
                };
            }
        }

        internal struct Key
        {
            public float Phase;
            public Pose Pose;
        }

        private static BodySwordMotion.Stance S(params float[] v) => BodySwordMotion.S(v);

        /// <summary>
        /// The bow's string hand: how far each finger joint is bent towards the palm (degrees; index, middle, ring and little finger,
        /// each knuckle, middle and end joint), as the reference's right hand is in the same table at the same phase
        /// (BodyRangedMotion.StringFingers.cs, Tools/DarkerReference/finger_keys.py).
        /// </summary>
        internal struct FingerKey
        {
            public float Phase;
            public float[] Bend;
        }

        /// <summary>Joints in a string-hand key: four fingers, three joints each.</summary>
        public const int StringFingerJoints = 12;

        private static FingerKey F(float phase, params float[] bend) => new FingerKey { Phase = phase, Bend = bend };

        // A string-hand table at a phase: straight between its keys (as the generator chose them).
        private static void FingersAt(FingerKey[] keys, float phase, float[] into)
        {
            int n = keys.Length;
            int i = 0;
            while (i < n - 2 && phase > keys[i + 1].Phase) i++;
            FingerKey a = keys[i], b = keys[Mathf.Min(i + 1, n - 1)];
            float u = b.Phase > a.Phase ? Mathf.Clamp01((phase - a.Phase) / (b.Phase - a.Phase)) : phase >= b.Phase ? 1f : 0f;
            for (int j = 0; j < StringFingerJoints; j++) into[j] = Mathf.Lerp(a.Bend[j], b.Bend[j], u);
        }

        /// <summary>
        /// How far a bow pose has the bow raised from the ready stance to the aimed hold (0..1, by the bow's height in the view):
        /// the share of the arrow's aim onto the line of sight a body gives it (RemoteWeaponPresentation.ArrowOnSight). A pose
        /// number, so it follows every hand-over without a jump.
        /// </summary>
        public static float BowRaised(in Pose pose) => Mathf.InverseLerp(BowReady.Pose.Weapon.y, BowHold.Pose.Weapon.y, pose.Weapon.y);

        // phase, stance; weapon origin, ahead, up; draw; right wrist, right elbow, left wrist, left elbow; right fingers, palm;
        // left fingers, palm; right shoulder rise, bearing; left shoulder rise, bearing; arrow [, arrow nock end, arrow head].
        private static Key R(float phase, in BodySwordMotion.Stance body, params float[] v)
        {
            Vector3 P(int i) => new Vector3(v[i], v[i + 1], v[i + 2]);
            var pose = new Pose
            {
                Body = body, Weapon = P(0), Ahead = P(3).normalized, Up = P(6).normalized, Draw = v[9],
                RightHand = P(10), RightElbow = P(13), LeftHand = P(16), LeftElbow = P(19),
                RightFingers = P(22).normalized, RightPalm = P(25).normalized, LeftFingers = P(28).normalized, LeftPalm = P(31).normalized,
                RightShoulder = new Vector2(v[34], v[35]), LeftShoulder = new Vector2(v[36], v[37]),
                Arrow = Mathf.RoundToInt(v[38]),
            };
            if (v.Length >= 45) { pose.HasArrowPoints = true; pose.ArrowTail = P(39); pose.ArrowTip = P(42); }
            return new Key { Phase = phase, Pose = pose };
        }

        /// <summary>Seconds of the bow's release and follow-through (reference End section 3.467-4.393 s).</summary>
        public const float BowReleaseSeconds = 0.926f;
        /// <summary>Seconds from the end of a bow reload back to ready (reference 2.50-2.967 s).</summary>
        public const float BowReloadTailSeconds = 0.467f;
        /// <summary>Seconds of the crossbow's shot and kick back to the shoulder (reference Stand_Attack, 0.8 s).</summary>
        public const float CrossbowFireSeconds = 0.8f;
        /// <summary>Seconds from the end of a crossbow reload back to the shoulder (reference 2.673-3.46 s).</summary>
        public const float CrossbowReloadTailSeconds = 0.787f;
        /// <summary>Seconds to raise the guard (both: 0-0.4 s) and to lower it (bow End 1.567-1.977 s, crossbow 2.0-2.46 s).</summary>
        public const float GuardRaiseSeconds = 0.4f, BowGuardLowerSeconds = 0.41f, CrossbowGuardLowerSeconds = 0.46f;
        /// <summary>
        /// Hand-overs (seconds, see <see cref="PoseHandOver"/>) into what the body shows next, back to ready, and into a bow's
        /// release or a crossbow's shot (a snap: the string goes).
        /// </summary>
        public const float BlendIn = 0.25f, ReadyBlendIn = 0.4f, SnapBlendIn = 0.1f;

        public static bool IsCrossbow(IWeaponPose w) => w != null && w.IsRanged &&
            (w.rangedGuardShape == RangedGuardShape.Crossbow || (w.weaponId != null && w.weaponId.Contains("crossbow")));
        public static bool IsBow(IWeaponPose w) => w != null && w.IsRanged && !IsCrossbow(w) &&
            (w.rangedGuardShape == RangedGuardShape.Bow || (w.weaponId != null && w.weaponId.Contains("bow")));
        /// <summary>A weapon whose body motion these tables show.</summary>
        public static bool Covers(IWeaponPose w) => IsBow(w) || IsCrossbow(w);

        // ---- Sampling: cubic Hermite through the keys for points, a turn between keys for directions (as the generator measured) ----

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
            int ip = Mathf.Max(0, i - 1), inx = Mathf.Min(n - 1, i + 2);
            float da = Mathf.Max(1e-5f, times[i + 1] - times[ip]), db = Mathf.Max(1e-5f, times[inx] - times[i]);
            Pose a = keys[i].Pose, b = keys[i + 1].Pose, ap = keys[ip].Pose, bn = keys[inx].Pose;
            Vector3 V(Vector3 p0, Vector3 p1, Vector3 pa, Vector3 pb) => h00 * p0 + h10 * h * ((p1 - pa) / da) + h01 * p1 + h11 * h * ((pb - p0) / db);
            float F(float p0, float p1, float pa, float pb) => h00 * p0 + h10 * h * ((p1 - pa) / da) + h01 * p1 + h11 * h * ((pb - p0) / db);
            Vector3 D(Vector3 x, Vector3 y) => Vector3.Slerp(x, y, u).normalized;
            BodySwordMotion.Stance sa = a.Body, sb = b.Body, sp = ap.Body.Valid ? ap.Body : a.Body, sn = bn.Body.Valid ? bn.Body : b.Body;
            var body = new BodySwordMotion.Stance
            {
                Valid = sa.Valid && sb.Valid,
                Pelvis = V(sa.Pelvis, sb.Pelvis, sp.Pelvis, sn.Pelvis), KneeL = V(sa.KneeL, sb.KneeL, sp.KneeL, sn.KneeL),
                KneeR = V(sa.KneeR, sb.KneeR, sp.KneeR, sn.KneeR), AnkleL = V(sa.AnkleL, sb.AnkleL, sp.AnkleL, sn.AnkleL),
                AnkleR = V(sa.AnkleR, sb.AnkleR, sp.AnkleR, sn.AnkleR),
                PelvisTurn = Quaternion.Slerp(sa.PelvisTurn, sb.PelvisTurn, u), ChestTurn = Quaternion.Slerp(sa.ChestTurn, sb.ChestTurn, u),
                HeadTurn = Quaternion.Slerp(sa.HeadTurn, sb.HeadTurn, u), FootTurnL = Quaternion.Slerp(sa.FootTurnL, sb.FootTurnL, u),
                FootTurnR = Quaternion.Slerp(sa.FootTurnR, sb.FootTurnR, u), RestFix = Mathf.Lerp(sa.RestFix, sb.RestFix, u),
            };
            var pose = new Pose
            {
                Body = body,
                Weapon = V(a.Weapon, b.Weapon, ap.Weapon, bn.Weapon), Ahead = D(a.Ahead, b.Ahead), Up = D(a.Up, b.Up),
                Draw = Mathf.Clamp01(F(a.Draw, b.Draw, ap.Draw, bn.Draw)),
                RightHand = V(a.RightHand, b.RightHand, ap.RightHand, bn.RightHand), RightElbow = V(a.RightElbow, b.RightElbow, ap.RightElbow, bn.RightElbow),
                LeftHand = V(a.LeftHand, b.LeftHand, ap.LeftHand, bn.LeftHand), LeftElbow = V(a.LeftElbow, b.LeftElbow, ap.LeftElbow, bn.LeftElbow),
                RightFingers = D(a.RightFingers, b.RightFingers), RightPalm = D(a.RightPalm, b.RightPalm),
                LeftFingers = D(a.LeftFingers, b.LeftFingers), LeftPalm = D(a.LeftPalm, b.LeftPalm),
                RightShoulder = new Vector2(F(a.RightShoulder.x, b.RightShoulder.x, ap.RightShoulder.x, bn.RightShoulder.x), F(a.RightShoulder.y, b.RightShoulder.y, ap.RightShoulder.y, bn.RightShoulder.y)),
                LeftShoulder = new Vector2(F(a.LeftShoulder.x, b.LeftShoulder.x, ap.LeftShoulder.x, bn.LeftShoulder.x), F(a.LeftShoulder.y, b.LeftShoulder.y, ap.LeftShoulder.y, bn.LeftShoulder.y)),
                Arrow = u < .5f ? a.Arrow : b.Arrow,
            };
            if (a.HasArrowPoints && b.HasArrowPoints)
            {
                pose.HasArrowPoints = true;
                pose.ArrowTail = Vector3.Lerp(a.ArrowTail, b.ArrowTail, u); pose.ArrowTip = Vector3.Lerp(a.ArrowTip, b.ArrowTip, u);
            }
            else if (a.HasArrowPoints || b.HasArrowPoints)
            {
                Pose with = a.HasArrowPoints ? a : b;
                pose.HasArrowPoints = true; pose.ArrowTail = with.ArrowTail; pose.ArrowTip = with.ArrowTip;
            }
            return pose;
        }

        /// <summary>
        /// The points a pose's motion is measured by for its clock (BodySwordMotion.EasedClock; metres in the aim frame): the
        /// weapon and a point half a metre ahead of it, both hands and elbows, the stance's.
        /// </summary>
        private static int MotionPoints(in Pose p, Vector3[] a)
        {
            int n = 0;
            a[n++] = p.Weapon; a[n++] = p.Weapon + p.Ahead * .5f; a[n++] = p.RightHand; a[n++] = p.RightElbow; a[n++] = p.LeftHand; a[n++] = p.LeftElbow;
            return BodySwordMotion.MotionPoints(p.Body, a, n);
        }

        /// <summary>A table at a phase (its keys' own phase marks: 0-1, or 0-2 for a reload with its way back).</summary>
        private static Pose AtPhase(Key[] keys, float phase)
        {
            for (int i = 0; i < keys.Length; i++) Times[i] = keys[i].Phase + i * 1e-6f;
            return Sample(keys, Times, phase);
        }

        // Right wrist and elbow guide in millimetres, sampled at the montage's 30 Hz.
        // Down in the canted bow frame is down and right on the body. The first key also
        // starts the hand-over, so the wrist leaves its string contact continuously.
        // Round the elbow's low point as the wrist passes the jaw and settles by the ear.
        private static readonly (Vector3 wrist, Vector3 elbow)[] BowFollowThrough =
        {
            (new Vector3(0, -190, 0), Vector3.zero),
            (new Vector3(0, -190, 0), Vector3.zero),
            (new Vector3(-10, -192, 28), new Vector3(-6, -7, -1)),
            (new Vector3(1, -160, 28), new Vector3(4, 4, 0)),
            (new Vector3(-1, -94, 14), new Vector3(11, 14, 1)),
            (new Vector3(-14, -26, 6), new Vector3(18, 27, 2)),
            (new Vector3(-6, -19, 3), new Vector3(15, 24, 2)),
            (new Vector3(-4, -10, -2), new Vector3(6, 10, 1)),
            (new Vector3(-2, -4, 0), new Vector3(-2, -3, 0)),
            (Vector3.zero, new Vector3(-4, -8, 0)),
            (Vector3.zero, new Vector3(-2, -4, 0)),
            default
        };

        private static Pose BowDrawPose(float phase)
        {
            Pose pose = AtPhase(BowDraw, phase);
            // The longbow dips 39 cm below ready while the right hand fetches the arrow.
            // Keep the support arm on one rising arc from ready to the pull instead. The
            // quiver hand, arrow, stance and the actual pull still use the same draw clock.
            const float pull = .8f;
            if (phase >= pull) return pose;
            Pose ready = BowReady.Pose, raised = AtPhase(BowDraw, pull);
            float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BowPresentation.ArrowTakenAt, pull, phase));
            pose.LeftShoulder = Vector2.Lerp(ready.LeftShoulder, raised.LeftShoulder, lift);
            pose.LeftElbow = Vector3.Lerp(ready.LeftElbow, raised.LeftElbow, lift);
            pose.LeftHand = Vector3.Lerp(ready.LeftHand, raised.LeftHand, lift);
            Quaternion hand = Quaternion.Slerp(HandFrame(ready.LeftFingers, ready.LeftPalm),
                HandFrame(raised.LeftFingers, raised.LeftPalm), lift);
            pose.LeftFingers = hand * Vector3.forward;
            pose.LeftPalm = hand * Vector3.up;
            return InBowHand(pose, false);
        }

        private static Pose BowReleasePose(float seconds)
        {
            Pose pose = AtPhase(BowRelease, seconds / BowReleaseSeconds);
            float frame = seconds * 30f;
            int last = BowFollowThrough.Length - 1;
            if (frame >= last) return pose;
            int i = Mathf.Max(1, Mathf.FloorToInt(frame));
            float t = Mathf.Max(0f, frame - i);
            var prior = BowFollowThrough[i - 1];
            var a = BowFollowThrough[i];
            var b = BowFollowThrough[i + 1];
            var next = BowFollowThrough[Mathf.Min(i + 2, last)];
            // Hermite interpolation with stationary ends for render rates above the key rate.
            Vector3 Offset(Vector3 before, Vector3 start, Vector3 end, Vector3 after)
            {
                Vector3 enter = i == 1 ? Vector3.zero : .5f * (end - before);
                Vector3 leave = i + 1 == last ? Vector3.zero : .5f * (after - start);
                return .001f * (Vector3.Lerp(start, end, t * t * (3f - 2f * t))
                    + t * (1f - t) * ((1f - t) * enter - t * leave));
            }
            pose.RightHand += Offset(prior.wrist, a.wrist, b.wrist, next.wrist);
            pose.RightElbow += Offset(prior.elbow, a.elbow, b.elbow, next.elbow);
            return pose;
        }

        // ---- What a body shows from one frame to the next --------------------------------------------------------------

        /// <summary>The table's memory for one body: what it did last frame, the release, the shot, the reload's end, the guard.</summary>
        public sealed class Tracker
        {
            internal int Source = -1;
            internal Pose Shown;
            // The hand-over from one source to the next (see PoseHandOver), on the pose as flat numbers (PoseNumbers).
            internal readonly PoseHandOver Blend = new PoseHandOver(PoseNumbers, PoseTurns, null);
            internal readonly float[] Target = new float[PoseNumbers], Result = new float[PoseNumbers];
            internal bool HasShown, WasDrawing, WasReloading, WasLoaded, GuardHeld, GuardFromString;
            internal float LastCharge, ReleaseDraw, ReleaseFor = float.PositiveInfinity, FireFor = float.PositiveInfinity, TailFor = float.PositiveInfinity;
            internal float GuardFor, LowerFor = float.PositiveInfinity;
            // The clocks of the guard's raise and of a reload, picking up their pace from a standstill (BodySwordMotion.EasedClock).
            internal readonly BodySwordMotion.EasedClock GuardClock = new BodySwordMotion.EasedClock(), ReloadClock = new BodySwordMotion.EasedClock(),
                LowerClock = new BodySwordMotion.EasedClock();
            internal string Weapon;
            /// <summary>How far the body has blended from the animated pose into the table's (0..1, kept by the presenter).</summary>
            internal float Hold;
            public Pose LastPose => Shown;
            /// <summary>What it is showing: "ready", "draw", "release", "fire", "reload", "reload back", "guard", "lower" or a block.</summary>
            public string State { get; internal set; } = "";
            /// <summary>Reference seconds into the crossbow reload it is showing (reload and its way back), below 0 when none.</summary>
            public float CrossbowReloadSeconds { get; internal set; } = -1f;
            /// <summary>
            /// The bow's string hand as shown this frame: each finger joint's bend towards the palm (degrees; index, middle, ring,
            /// little x knuckle, middle, end joint), the reference's at the same table and phase, handed over between tables as the
            /// pose is (<see cref="StringFingersShown"/> once a bow has shown it).
            /// </summary>
            public readonly float[] StringFingers = new float[StringFingerJoints];
            public bool StringFingersShown { get; internal set; }
            internal readonly float[] FingerFrom = new float[StringFingerJoints], FingerTarget = new float[StringFingerJoints];
            internal float FingerBlendAt = 1f, FingerBlendSeconds;
        }

        private const int SourceReady = 0, SourceDraw = 1, SourceRelease = 2, SourceFire = 3, SourceReload = 4, SourceTail = 5,
            SourceGuard = 6, SourceLower = 7, SourceBlock = 10;

        /// <summary>
        /// One frame of a body's bow or crossbow given the authority's state: drawing (and the charge), reloading (and its progress),
        /// a crossbow loaded, the guard and a block reaction. Network poses and staged draws have no bow shot
        /// confirmation, so they infer the release from the last charge.
        /// </summary>
        public static Pose Step(Tracker s, IWeaponPose weapon, bool drawing, float charge, bool reloading, float reloadProgress, bool loaded,
            bool guard, in CombatReactionState reaction, float dt, bool? bowShot = null)
        {
            if (!(dt >= 0f)) dt = 0f;
            bool crossbow = IsCrossbow(weapon);
            string id = weapon != null ? weapon.weaponId : "";
            if (s.Weapon != id) { s.Weapon = id; s.HasShown = false; s.Blend.Reset(); s.Source = -1; s.ReleaseFor = s.FireFor = s.TailFor = s.LowerFor = float.PositiveInfinity; s.WasLoaded = loaded; s.StringFingersShown = false; }
            if (guard && !s.GuardHeld)
            {
                s.GuardFor = 0f;
                Key[] raise = crossbow ? CrossbowGuardRaise : BowGuardRaise;
                s.GuardClock.Start(0f, GuardRaiseSeconds, (seconds, points) => MotionPoints(AtPhase(raise, Mathf.Clamp01(seconds / GuardRaiseSeconds)), points));
            }
            Key[] lower = crossbow ? CrossbowGuardLower : BowGuardLower;
            float lowerSeconds = crossbow ? CrossbowGuardLowerSeconds : BowGuardLowerSeconds;
            if (!guard && s.GuardHeld)
            {
                s.LowerFor = 0f;
                s.LowerClock.Start(0f, lowerSeconds, (seconds, points) => MotionPoints(AtPhase(lower, Mathf.Clamp01(seconds / lowerSeconds)), points));
            }
            s.GuardHeld = guard;
            float reloadSeconds = weapon != null && weapon.reloadTime > .1f ? weapon.reloadTime : 1.7f;
            if (reloading && !s.WasReloading)
            {
                Key[] reload = crossbow ? CrossbowReload : BowReload;
                s.ReloadClock.Start(0f, BodySwordMotion.StrikeEaseIn, (seconds, points) => MotionPoints(AtPhase(reload, seconds / reloadSeconds), points));
            }
            float minCharge = weapon != null ? weapon.minChargeToFire : .18f;
            if (!crossbow && s.WasDrawing && !drawing && !reloading && !guard && (bowShot ?? s.LastCharge >= minCharge))
            {
                s.ReleaseDraw = s.Shown.Draw;
                s.ReleaseFor = 0f;
            }
            if (crossbow && s.WasLoaded && !loaded && !reloading && !guard) s.FireFor = 0f;
            if (s.WasReloading && !reloading) s.TailFor = 0f;
            if (drawing || guard) { s.TailFor = float.PositiveInfinity; }
            if (drawing || reloading || guard) { s.ReleaseFor = float.PositiveInfinity; }
            if (reloading || guard) s.FireFor = float.PositiveInfinity;

            int source; float blend = BlendIn; Pose target; string state; float reloadAt = -1f;
            // The string hand's table and phase (the bow's): the reference's fingers in the same montage at the same time.
            FingerKey[] fingers = null; float fingerPhase = 0f;
            Key[] block = reaction.IsActive && (reaction.IsBlock || reaction.Kind == CombatReactionKind.GuardBroken) ? BlockTable(crossbow, reaction.Kind) : null;
            if (block != null)
            {
                target = AtPhase(block, reaction.Progress);
                if (reaction.Kind == CombatReactionKind.BlockHeavy || reaction.Kind == CombatReactionKind.GuardBroken)
                {
                    Pose held = AtPhase(crossbow ? CrossbowGuardRaise : BowGuardRaise, 1f);
                    target = GuardReactionMotion.Ranged(held, target, crossbow, reaction);
                }
                source = SourceBlock + (int)reaction.Kind; state = reaction.Kind.ToString();
                fingers = StringBlockTable(reaction.Kind); fingerPhase = reaction.Progress;
            }
            else if (guard)
            {
                // The reference's raise and reload start at full pace (the bow hand at 16 cm a frame, the crossbow's at 18), as a
                // sword's strike does: their clocks are eased in (BodySwordMotion.EasedClock). Handed over from a body at rest
                // they overshot and stuttered (the bow reload's elbow 9, 6, 12 cm a frame; owner, 7 Dec 2026: no jerk anywhere).
                // After a nocked draw the arms are already up. Playing the raise from the hip underneath
                // the draw's momentum sweeps the string arm across the face. Join the held key directly.
                if (s.Source != SourceGuard)
                    s.GuardFromString = !crossbow && s.Source == SourceDraw && s.Shown.Draw > .01f;
                if (s.GuardFromString) blend = GuardRaiseSeconds;
                float raised = s.GuardFromString ? GuardRaiseSeconds : s.GuardClock.At(s.GuardFor);
                target = AtPhase(crossbow ? CrossbowGuardRaise : BowGuardRaise, Mathf.Clamp01(raised / GuardRaiseSeconds));
                source = SourceGuard; state = "guard";
                fingers = StringGuardRaise; fingerPhase = Mathf.Clamp01(raised / GuardRaiseSeconds);
            }
            else if (s.LowerClock.At(s.LowerFor) < lowerSeconds)
            {
                // So does the lowering (the right hand at 7 cm a frame at once): handed over from the held guard it stood still for
                // two frames, ran after the clip and stopped short (the right hand's turn 8, 10, then 1 degree a frame).
                target = AtPhase(lower, s.LowerClock.At(s.LowerFor) / lowerSeconds);
                source = SourceLower; state = "lower";
                fingers = StringGuardLower; fingerPhase = s.LowerClock.At(s.LowerFor) / lowerSeconds;
            }
            else if (reloading)
            {
                float progress = s.ReloadClock.At(Mathf.Clamp01(reloadProgress) * reloadSeconds) / reloadSeconds;
                target = AtPhase(crossbow ? CrossbowReload : BowReload, progress); source = SourceReload; state = "reload";
                fingers = StringReload; fingerPhase = progress;
                if (crossbow) reloadAt = progress * CrossbowReloadEvent;
            }
            else if (s.TailFor < (crossbow ? CrossbowReloadTailSeconds : BowReloadTailSeconds))
            {
                float tail = crossbow ? CrossbowReloadTailSeconds : BowReloadTailSeconds;
                target = AtPhase(crossbow ? CrossbowReload : BowReload, 1f + s.TailFor / tail); source = SourceReload; state = "reload back";
                fingers = StringReload; fingerPhase = 1f + s.TailFor / tail;
                if (crossbow) reloadAt = CrossbowReloadEvent + s.TailFor;
            }
            else if (!crossbow && drawing)
            {
                target = BowDrawPose(Mathf.Clamp01(charge)); source = SourceDraw; state = "draw";
                fingers = StringDraw; fingerPhase = Mathf.Clamp01(charge);
            }
            else if (!crossbow && s.ReleaseFor < BowReleaseSeconds)
            {
                // An early release must not hoist the bow to the full aim in the string's
                // snap time. Carry only the follow-through the visible pull has earned.
                float pull = Mathf.SmoothStep(0f, 1f, s.ReleaseDraw);
                target = Pose.Lerp(BowReady.Pose, BowReleasePose(s.ReleaseFor), pull);
                target.Draw = s.ReleaseDraw * Mathf.SmoothStep(1f, 0f, s.ReleaseFor / SnapBlendIn);
                blend = Mathf.Lerp(ReadyBlendIn, SnapBlendIn, pull);
                source = SourceRelease; state = "release";
                fingers = StringRelease; fingerPhase = s.ReleaseFor / BowReleaseSeconds;
            }
            else if (crossbow && s.FireFor < CrossbowFireSeconds)
            {
                target = AtPhase(CrossbowFire, s.FireFor / CrossbowFireSeconds); source = SourceFire; state = "fire";
            }
            else
            {
                target = crossbow ? CrossbowReady.Pose : BowReady.Pose; source = SourceReady; blend = ReadyBlendIn; state = "ready";
            }
            if (reloadAt >= 0f) target = CrossbowReloadHeld(target, reloadAt);

            s.WasDrawing = drawing; s.LastCharge = drawing ? charge : s.LastCharge; s.WasReloading = reloading; s.WasLoaded = loaded;
            if (guard) s.GuardFor += dt;
            if (!guard && s.LowerFor < float.PositiveInfinity) s.LowerFor += dt;
            if (s.ReleaseFor < float.PositiveInfinity) s.ReleaseFor += dt;
            if (s.FireFor < float.PositiveInfinity) s.FireFor += dt;
            if (s.TailFor < float.PositiveInfinity) s.TailFor += dt;

            bool switched = source != s.Source;
            bool cancelledDraw = source == SourceReady && s.Source == SourceDraw;
            if (switched) { s.Source = source; if (source == SourceFire) blend = SnapBlendIn; }
            if (crossbow) s.StringFingersShown = false;
            else StepStringFingers(s, fingers, fingerPhase, switched, blend, dt);
            // The guard and the blocks carry the weapon in the bow hand (see InBowHand), hand-overs into them included.
            bool inBowHand = source == SourceGuard || source == SourceLower || block != null;
            if (inBowHand) target = InBowHand(target, crossbow);
            Write(target, s.Target);
            // A charge can repeat or advance several ticks per render. Join at the
            // sampled pose, so the hand-over never extrapolates acceleration from
            // three uneven samples of a draw, or carries it into a cancellation.
            bool fromString = source == SourceGuard && s.GuardFromString;
            bool join = fromString || source == SourceDraw || cancelledDraw || source == SourceRelease || source == SourceFire;
            float[] start = switched && join ? s.Target : null;
            s.Blend.Step(s.Target, switched, reaction.IsActive && reaction.Kind == CombatReactionKind.GuardBroken && switched, blend, dt, s.Result, start);
            Pose pose = Read(s.Result, target);
            if (fromString && s.GuardFor < GuardRaiseSeconds)
            {
                // In the canted bow frame, carry the wrist low and out to the right before lifting it
                // to guard. Zero offset and slope at both ends. Shown below retains the arc if interrupted.
                float t = s.GuardFor / GuardRaiseSeconds;
                float arc = 16f * t * t * (1f - t) * (1f - t);
                pose.RightHand += new Vector3(.11f, -.16f, .045f) * arc;
                pose.RightElbow += new Vector3(.07f, -.055f, 0f) * arc;
            }
            if (inBowHand) { pose = InBowHand(pose, crossbow); Write(pose, s.Result); s.Blend.Shown(s.Result); }
            s.Shown = pose; s.HasShown = true; s.State = state; s.CrossbowReloadSeconds = reloadAt;
            return pose;
        }

        // The string hand's bends this frame: the table's at its phase (the ready stance's without one), handed over from what
        // was shown when the table changes, over the pose's own hand-over time (a smooth step: the reference's fingers hand over
        // with the body, they do not jump). The release starts from the draw's end, which its first key matches within 2 degrees.
        private static void StepStringFingers(Tracker s, FingerKey[] table, float phase, bool switched, float blend, float dt)
        {
            if (table != null) FingersAt(table, phase, s.FingerTarget);
            else System.Array.Copy(StringReady.Bend, s.FingerTarget, StringFingerJoints);
            // The right index misses the upper string at full draw on our hollow bow.
            // Open its knuckle onto the cord as the draw settles; the normal hand-over carries it into release.
            if (s.Weapon == "hollow_bow" && table == StringDraw)
                s.FingerTarget[0] -= Mathf.SmoothStep(0f, 5f, Mathf.InverseLerp(.95f, 1f, phase));
            if (!s.StringFingersShown)
            {
                System.Array.Copy(s.FingerTarget, s.StringFingers, StringFingerJoints);
                s.FingerBlendAt = 1f; s.StringFingersShown = true;
                return;
            }
            if (switched)
            {
                System.Array.Copy(s.StringFingers, s.FingerFrom, StringFingerJoints);
                s.FingerBlendAt = 0f; s.FingerBlendSeconds = blend;
            }
            s.FingerBlendAt = s.FingerBlendSeconds > 1e-4f ? Mathf.Min(1f, s.FingerBlendAt + dt / s.FingerBlendSeconds) : 1f;
            float w = Mathf.SmoothStep(0f, 1f, s.FingerBlendAt);
            for (int j = 0; j < StringFingerJoints; j++) s.StringFingers[j] = Mathf.Lerp(s.FingerFrom[j], s.FingerTarget[j], w);
        }

        private static FingerKey[] StringBlockTable(CombatReactionKind kind) => kind switch
        {
            CombatReactionKind.BlockWeak => StringBlockWeak,
            CombatReactionKind.BlockMid => StringBlockMid,
            _ => StringBlockHeavy,
        };

        // ---- A pose as flat numbers for the hand-over ------------------------------------------------------------------
        // Stance (points, then five turns); weapon origin and turn (ahead, up); draw; wrists and elbows; the hands' turns (fingers,
        // palm); the shoulders' rise and bearing. The arrow is not among them: its points ride the hand nearest each of them in
        // the target (see Read).

        internal const int PoseNumbers = 15 + 20 + 7 + 1 + 12 + 8 + 4;
        internal static readonly int[] PoseTurns = { 15, 19, 23, 27, 31, 38, 55, 59 };

        private static void Put(float[] a, ref int i, Vector3 v) { a[i++] = v.x; a[i++] = v.y; a[i++] = v.z; }
        private static void Put(float[] a, ref int i, Quaternion q) { a[i++] = q.x; a[i++] = q.y; a[i++] = q.z; a[i++] = q.w; }
        private static Vector3 V(float[] a, ref int i) { var v = new Vector3(a[i], a[i + 1], a[i + 2]); i += 3; return v; }
        private static Quaternion Q(float[] a, ref int i)
        {
            var q = new Quaternion(a[i], a[i + 1], a[i + 2], a[i + 3]); i += 4;
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m > 1e-6f ? new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m) : Quaternion.identity;
        }
        // A point of the target's arrow moved as the hand nearest it was.
        private static Vector3 Ride(Vector3 x, in Pose target, in Pose shown) =>
            x + ((x - target.RightHand).sqrMagnitude <= (x - target.LeftHand).sqrMagnitude ? shown.RightHand - target.RightHand : shown.LeftHand - target.LeftHand);

        private static void Write(in Pose p, float[] a)
        {
            int i = 0;
            BodySwordMotion.Stance b = p.Body;
            Put(a, ref i, b.Pelvis); Put(a, ref i, b.KneeL); Put(a, ref i, b.KneeR); Put(a, ref i, b.AnkleL); Put(a, ref i, b.AnkleR);
            Put(a, ref i, b.Valid ? b.PelvisTurn : Quaternion.identity); Put(a, ref i, b.Valid ? b.ChestTurn : Quaternion.identity);
            Put(a, ref i, b.Valid ? b.HeadTurn : Quaternion.identity); Put(a, ref i, b.Valid ? b.FootTurnL : Quaternion.identity);
            Put(a, ref i, b.Valid ? b.FootTurnR : Quaternion.identity);
            Put(a, ref i, p.Weapon); Put(a, ref i, BodySwordMotion.HandTurn(p.Ahead, p.Up));
            a[i++] = p.Draw;
            Put(a, ref i, p.RightHand); Put(a, ref i, p.RightElbow); Put(a, ref i, p.LeftHand); Put(a, ref i, p.LeftElbow);
            Put(a, ref i, BodySwordMotion.HandTurn(p.RightFingers, p.RightPalm)); Put(a, ref i, BodySwordMotion.HandTurn(p.LeftFingers, p.LeftPalm));
            a[i++] = p.RightShoulder.x; a[i++] = p.RightShoulder.y; a[i++] = p.LeftShoulder.x; a[i++] = p.LeftShoulder.y;
        }

        private static Pose Read(float[] a, in Pose target)
        {
            int i = 0;
            Pose p = target;
            BodySwordMotion.Stance b = target.Body;
            b.Pelvis = V(a, ref i); b.KneeL = V(a, ref i); b.KneeR = V(a, ref i); b.AnkleL = V(a, ref i); b.AnkleR = V(a, ref i);
            b.PelvisTurn = Q(a, ref i); b.ChestTurn = Q(a, ref i); b.HeadTurn = Q(a, ref i); b.FootTurnL = Q(a, ref i); b.FootTurnR = Q(a, ref i);
            if (target.Body.Valid) p.Body = b;
            // Each turn as the target's directions turned by the difference (exactly the target's when there is none).
            p.Weapon = V(a, ref i);
            Quaternion weapon = Q(a, ref i) * Quaternion.Inverse(BodySwordMotion.HandTurn(target.Ahead, target.Up));
            p.Ahead = weapon * target.Ahead; p.Up = weapon * target.Up;
            p.Draw = Mathf.Clamp01(a[i++]);
            p.RightHand = V(a, ref i); p.RightElbow = V(a, ref i); p.LeftHand = V(a, ref i); p.LeftElbow = V(a, ref i);
            Quaternion right = Q(a, ref i) * Quaternion.Inverse(BodySwordMotion.HandTurn(target.RightFingers, target.RightPalm));
            Quaternion left = Q(a, ref i) * Quaternion.Inverse(BodySwordMotion.HandTurn(target.LeftFingers, target.LeftPalm));
            p.RightFingers = right * target.RightFingers; p.RightPalm = right * target.RightPalm;
            p.LeftFingers = left * target.LeftFingers; p.LeftPalm = left * target.LeftPalm;
            p.RightShoulder = new Vector2(a[i], a[i + 1]); p.LeftShoulder = new Vector2(a[i + 2], a[i + 3]); i += 4;
            if (target.HasArrowPoints)
            {
                p.ArrowTail = Ride(target.ArrowTail, target, p); p.ArrowTip = Ride(target.ArrowTip, target, p);
            }
            return p;
        }

        /// <summary>
        /// The weapon in the bow hand, held as the ready stance holds it (owner, 6 Dec 2026: "ПОЧЕМУ РУКИ НЕ НА ОРУЖИИ?"). The
        /// reference keys its weapon bone (weapon_l) in its ready, shot, draw, release and reload montages, where the weapon rides
        /// the left wrist rigidly (within 0.5 cm in every clip). Its guard and block montages leave that bone at its bind offset,
        /// decoded 12.4 cm (bow) and 5.5 cm (crossbow) further from the wrist than in all the others, so the weapon hung beside the
        /// hand. Those states carry the weapon by the left wrist and hand with the ready key's hold.
        /// </summary>
        public static Pose InBowHand(in Pose pose, bool crossbow)
        {
            Pose ready = crossbow ? CrossbowReady.Pose : BowReady.Pose;
            Quaternion turn = HandFrame(pose.LeftFingers, pose.LeftPalm) * Quaternion.Inverse(HandFrame(ready.LeftFingers, ready.LeftPalm));
            Pose held = pose;
            held.Weapon = pose.LeftHand + turn * (ready.Weapon - ready.LeftHand);
            held.Ahead = (turn * ready.Ahead).normalized;
            held.Up = (turn * ready.Up).normalized;
            return held;
        }

        private static Quaternion HandFrame(Vector3 fingers, Vector3 palm) => Quaternion.LookRotation(fingers, palm);

        private static Key[] BlockTable(bool crossbow, CombatReactionKind kind) => kind switch
        {
            CombatReactionKind.BlockWeak => crossbow ? CrossbowBlockWeak : BowBlockWeak,
            CombatReactionKind.BlockMid => crossbow ? CrossbowBlockMid : BowBlockMid,
            // No guard-broken montage in the reference's weapon folders: the heavy block's shape (ours to change).
            CombatReactionKind.BlockHeavy or CombatReactionKind.GuardBroken => crossbow ? CrossbowBlockHeavy : BowBlockHeavy,
            _ => null,
        };
    }
}
