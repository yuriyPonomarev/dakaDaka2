using System;
using UnityEngine;

namespace Emberdelve.Data
{
    public enum SwingKind { HorizontalLeftToRight, HorizontalRightToLeft, Overhead, Thrust }

    /// <summary>
    /// One key of a swing path. The weapon segment is described in the ATTACKER'S AIM FRAME (origin = the eye,
    /// +Z = where the player looks, +X = right, +Y = up, rotated by the aim yaw/pitch, no roll):
    /// <see cref="basePos"/> is where the hand/pommel is (metres), <see cref="bladeYaw"/> / <see cref="bladePitch"/>
    /// give the direction the blade points relative to the aim (degrees; yaw positive to the right, pitch
    /// positive DOWN, the same convention as Quaternion.Euler(pitch, yaw, 0)). <see cref="t"/> is the
    /// normalised time within the ACTIVE phase (0..1, ascending). Between keys everything is linearly
    /// interpolated in time, so the curve is exactly the data.
    /// </summary>
    [Serializable]
    public struct SwingKey
    {
        [Range(0f, 1f)] public float t;
        public Vector3 basePos;
        public float bladeYaw;
        public float bladePitch;

        public SwingKey(float t, Vector3 basePos, float bladeYaw, float bladePitch)
        {
            this.t = t;
            this.basePos = basePos;
            this.bladeYaw = bladeYaw;
            this.bladePitch = bladePitch;
        }
    }

    /// <summary>A sampled weapon pose in the aim frame. Roll is cosmetic only (the damage segment ignores it).</summary>
    public readonly struct SwingPose
    {
        public readonly Vector3 Base;
        public readonly float Yaw;
        public readonly float Pitch;
        public readonly float Roll;

        public SwingPose(Vector3 basePos, float yaw, float pitch, float roll)
        {
            Base = basePos;
            Yaw = yaw;
            Pitch = pitch;
            Roll = roll;
        }

        /// <summary>Unit blade direction in the aim frame.</summary>
        public Vector3 LocalDirection => Quaternion.Euler(Pitch, Yaw, 0f) * Vector3.forward;

        public Quaternion LocalRotation => Quaternion.Euler(Pitch, Yaw, Roll);

        public static SwingPose Lerp(in SwingPose a, in SwingPose b, float k) =>
            new SwingPose(Vector3.Lerp(a.Base, b.Base, k), Mathf.Lerp(a.Yaw, b.Yaw, k),
                Mathf.Lerp(a.Pitch, b.Pitch, k), Mathf.Lerp(a.Roll, b.Roll, k));
    }

    /// <summary>
    /// The resolved timing of ONE swing (authority clock, seconds): the pattern's own phase durations after a combo
    /// step's windup/recovery scales and the finisher's extra recovery were applied (D1b). The authority, the thin
    /// client and the weapon visual all take their phase boundaries from this one value, so a chain step that is
    /// faster or has a longer recovery changes the sweep, the animation and the cooldown floor together.
    /// </summary>
    public readonly struct SwingTiming
    {
        public readonly float Windup;
        public readonly float Active;
        public readonly float Recovery;
        public readonly float WallRecoil;

        public SwingTiming(float windup, float active, float recovery, float wallRecoil)
        {
            Windup = Mathf.Max(0f, windup);
            Active = Mathf.Max(0.02f, active);
            Recovery = Mathf.Max(0f, recovery);
            WallRecoil = Mathf.Max(0f, wallRecoil);
        }

        public float ActiveEnd => Windup + Active;
        public float Total => Windup + Active + Recovery;
    }

    /// <summary>
    /// D1a swing pattern: the full, data-defined weapon motion of one melee attack. It is the ONE source for
    /// three consumers - the authority's continuous damage sweep (only the ACTIVE phase deals damage), the
    /// first-person weapon visual (windup, active and recovery all animate from <see cref="Evaluate"/>) and
    /// the gates - so what the player sees is the real sweep path. Nothing in an AttackIntent can change it.
    ///
    /// Our own authored tunables (Docs/Tasks/D1a.md); a combo chain (D1b) only adds patterns and an ordering.
    /// </summary>
    [CreateAssetMenu(menuName = "Emberdelve/05 Swing Pattern", fileName = "SwingPattern")]
    public class SwingPatternData : ScriptableObject
    {
        [Header("Identity")]
        public string patternId = "pattern";
        public SwingKind kind = SwingKind.HorizontalLeftToRight;

        [Header("Timing (seconds, authority clock)")]
        [Range(0f, 2f)] public float windupTime = 0.24f;
        [Range(0.02f, 1f)] public float activeTime = 0.14f;
        [Range(0f, 2f)] public float recoveryTime = 0.30f;
        [Tooltip("Extra recovery after the swing is stopped by level geometry (the recoil).")]
        [Range(0f, 2f)] public float wallRecoilTime = 0.35f;

        [Header("Damage")]
        [Tooltip("Multiplies the weapon's damage for this pattern's SHAPE (1 for every authored pattern). The per-step combo multiplier (1.00 / 1.05 / 1.10) is chain data on the weapon, not here.")]
        [Range(0.1f, 3f)] public float damageMultiplier = 1f;
        [Tooltip("Scales the weapon's impact power for this pattern (a heavier overhead can break a guard a slash only blocks). Guard break compares weapon.impactPower x this against the defender's impact resist.")]
        [Range(0.5f, 3f)] public float impactPowerScale = 1f;

        [Header("Move speed while swinging (D1b, authority clock phases)")]
        [Tooltip("Move-speed multiplier during the windup. Our own tunable.")]
        [Range(0.1f, 1f)] public float windupMoveMultiplier = 0.85f;
        [Tooltip("Move-speed multiplier during the active (hit) phase. Our own tunable.")]
        [Range(0.1f, 1f)] public float activeMoveMultiplier = 0.70f;
        [Tooltip("Move-speed multiplier during the recovery (and the wall recoil).")]
        [Range(0.1f, 1f)] public float recoveryMoveMultiplier = 0.85f;
        [Tooltip("Most distinct targets one swing can hit (cleave). Each target is still hit at most once per strike.")]
        [Range(1, 8)] public int maxTargets = 4;
        [Tooltip("Normalised ACTIVE times (ascending, strictly inside 0..1) where a further strike of the same swing begins. Each strike can hit a target once, so one entry makes a two-stroke attack in one animation. Empty = one strike.")]
        public float[] strikeStarts = new float[0];

        [Header("Enemy use")]
        [Tooltip("Distance from the target (m) an ENEMY starts this attack from: x = nearest (closer, it steps back first), y = farthest (0 = the enemy's attack range). For attacks whose animation carries the body forward, so the lunge does not pass through the target.")]
        public Vector2 enemyStartDistance = Vector2.zero;
        [Tooltip("ENEMY only: metres the monster's root travels forward along the committed direction, against the normalized time of its attack clip (the time the visual shows). Empty = it stands its ground. The code moves the body; the clip has no travel of its own (a leap).")]
        public AnimationCurve enemyTravel = new AnimationCurve();
        [Tooltip("ENEMY only: the travel stops this far (m) in front of the target's centre, and at walls.")]
        [Min(0f)] public float enemyTravelStop = 0.7f;
        public bool HasEnemyTravel => enemyTravel != null && enemyTravel.length >= 2;
        [Tooltip("ENEMY only: the travel carries the body through the target instead of stopping before it (walls still stop it).")]
        public bool enemyPassThrough = false;
        [Tooltip("ENEMY only: index of the attack (pattern) chained straight after this one, without the usual pause between attacks. -1 = none.")]
        public int enemyFollowUp = -1;
        [Tooltip("ENEMY only: this attack's own clip timeline, in normalized time of its clip: x = end of the wind-up pose, y = start of the blow, z = end of the blow, w = end of the recovery. x <= 0 = the shared sword timeline (EnemyAttackPhase).")]
        public Vector4 enemyClipWindows = Vector4.zero;
        [Tooltip("ENEMY only, with clip windows: seconds of the telegraph kept for the last of the wind-up (x..y of the windows).")]
        [Min(0f)] public float enemyChopLeadSeconds = 0.14f;
        [Tooltip("ENEMY only, with clip windows: the Animator state that plays this attack, and its clip length (s).")]
        public string enemyStateName = "";
        [Min(0.05f)] public float enemyClipSeconds = 1f;
        public bool HasEnemyClipWindows => enemyClipWindows.x > 0f && enemyClipWindows.y >= enemyClipWindows.x
            && enemyClipWindows.z > enemyClipWindows.y && enemyClipWindows.w >= enemyClipWindows.z;

        [Header("Geometry")]
        [Tooltip("Effective reach = (weapon.reach + weapon.hitSphereRadius) * reachScale, measured from the eye to the farthest point the swept segment can touch.")]
        [Range(0.3f, 1.5f)] public float reachScale = 1f;
        [Tooltip("Distance from the eye to the segment base at the pose where the tip is farthest forward. Blade length = effective reach - sweepRadius - reachInset.")]
        public float reachInset = 0.30f;
        [Tooltip("Radius of the swept weapon segment (metres). Added to every hit volume's own radius.")]
        [Range(0.02f, 0.4f)] public float sweepRadius = 0.16f;
        [Tooltip("After a target is first touched, volumes touched within this many seconds are compared and the deepest one decides the hit location.")]
        [Range(0f, 0.1f)] public float contactWindow = 0.02f;

        [Header("Presentation")]
        [Tooltip("Material of the sweep edge bar and the afterimage ribbon. It is a project asset reference so the shader is always in the build; empty = a runtime fallback material.")]
        public Material trailMaterial;
        [Tooltip("The player's own view: a cut falling towards the weapon side starts high on the OFF side (the rapier's diagonal from the left) instead of above the weapon side.")]
        public bool offSideStart;
        [Tooltip("The player's own view: a cut across the whole body. The wind-up keeps the hand in the picture, raised on the side the cut starts from with the blade laid flat back over the shoulder; the strike drives forward and crosses to below the far side (the reference arming sword, Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md). Off: the hand is drawn out of the picture and the strike stays short.")]
        public bool crossBodyCut;

        [Header("Rest pose (before windup / after recovery)")]
        public Vector3 restBase = new Vector3(0.26f, -0.20f, 0.30f);
        public float restYaw = 12f;
        public float restPitch = -8f;
        public float restRoll = 14f;

        [Header("Active path")]
        public SwingKey[] keys = new SwingKey[0];

        /// <summary>The pattern's own timing (combo step 0 without scales or finisher extra).</summary>
        public SwingTiming Timing => new SwingTiming(windupTime, activeTime, recoveryTime, wallRecoilTime);

        /// <summary>Timing after a chain step's scales and the finisher's extra recovery (seconds added to the recovery).</summary>
        public SwingTiming TimingFor(float windupScale, float recoveryScale, float extraRecovery = 0f, float activeScale = 1f) =>
            new SwingTiming(windupTime * Mathf.Max(0.05f, windupScale), activeTime * Mathf.Max(0.05f, activeScale),
                recoveryTime * Mathf.Max(0.05f, recoveryScale) + Mathf.Max(0f, extraRecovery), wallRecoilTime);

        /// <summary>Strikes in one swing (1 + the number of strike starts).</summary>
        public int StrikeCount => (strikeStarts?.Length ?? 0) + 1;

        /// <summary>Which strike normalised ACTIVE time u belongs to (0 for the first).</summary>
        public int StrikeAt(float u)
        {
            int strike = 0;
            if (strikeStarts == null) return strike;
            for (int i = 0; i < strikeStarts.Length; i++)
                if (u >= strikeStarts[i]) strike = i + 1;
            return strike;
        }

        public float ActiveStart => windupTime;
        public float ActiveEnd => windupTime + activeTime;
        public float TotalTime => windupTime + activeTime + recoveryTime;
        public SwingPose RestPose => new SwingPose(restBase, restYaw, restPitch, restRoll);

        /// <summary>Eye-to-farthest-touch distance of this pattern with that weapon.</summary>
        public float EffectiveReach(WeaponData weapon) =>
            weapon == null ? 0f : Mathf.Max(0.5f, (weapon.reach + weapon.hitSphereRadius) * reachScale);

        /// <summary>Length of the damage segment (never shorter than 0.3 m).</summary>
        public float BladeLength(WeaponData weapon) =>
            Mathf.Max(0.3f, EffectiveReach(weapon) - sweepRadius - reachInset);

        /// <summary>
        /// Smallest and largest blade yaw over the keys (degrees, aim frame, positive to the right): the horizontal angular
        /// extent of the sweep. D1c4 uses it as the ONE source of an enemy's telegraph wedge (the ground projection of the
        /// pattern) and the gates pin it against the enemy's authored cone. 0/0 for a pattern with no keys.
        /// </summary>
        public void YawRange(out float minYaw, out float maxYaw)
        {
            minYaw = 0f;
            maxYaw = 0f;
            if (keys == null || keys.Length == 0) return;

            minYaw = float.PositiveInfinity;
            maxYaw = float.NegativeInfinity;
            for (int i = 0; i < keys.Length; i++)
            {
                minYaw = Mathf.Min(minYaw, keys[i].bladeYaw);
                maxYaw = Mathf.Max(maxYaw, keys[i].bladeYaw);
            }
        }

        /// <summary>Pose at normalised ACTIVE time u (0..1): linear interpolation between the keys.</summary>
        public SwingPose ActivePose(float u)
        {
            if (keys == null || keys.Length == 0) return RestPose;

            u = Mathf.Clamp01(u);
            if (keys.Length == 1 || u <= keys[0].t) return KeyPose(keys[0]);

            for (int i = 0; i < keys.Length - 1; i++)
            {
                SwingKey a = keys[i];
                SwingKey b = keys[i + 1];
                if (u > b.t && i < keys.Length - 2) continue;

                float span = b.t - a.t;
                float k = span <= 1e-6f ? 1f : Mathf.Clamp01((u - a.t) / span);
                return SwingPose.Lerp(KeyPose(a), KeyPose(b), k);
            }

            return KeyPose(keys[keys.Length - 1]);
        }

        private static SwingPose KeyPose(in SwingKey key) => new SwingPose(key.basePos, key.bladeYaw, key.bladePitch, 0f);

        /// <summary>
        /// Pose at swing time t (seconds since the swing began): eased from the rest pose to the first key during
        /// the windup, the keyed path during the active phase, eased back to rest during the recovery. Damage is
        /// only ever dealt by the active part; the other two parts are what the player sees.
        /// </summary>
        public SwingPose Evaluate(float swingTime) => Evaluate(swingTime, Timing);

        /// <summary>Same as <see cref="Evaluate(float)"/> with the phase durations of one resolved swing (a chain step may stretch them).</summary>
        public SwingPose Evaluate(float swingTime, in SwingTiming timing)
        {
            float t = Mathf.Max(0f, swingTime);
            float windup = timing.Windup;
            float active = timing.Active;
            float recovery = timing.Recovery;

            if (t < windup)
            {
                float k = windup <= 1e-5f ? 1f : Smooth(t / windup);
                return SwingPose.Lerp(RestPose, ActivePose(0f), k);
            }

            if (t <= windup + active) return ActivePose((t - windup) / Mathf.Max(1e-5f, active));

            float r = t - windup - active;
            if (recovery <= 1e-5f || r >= recovery) return RestPose;
            return SwingPose.Lerp(ActivePose(1f), RestPose, Smooth(r / recovery));
        }

        /// <summary>Authoring check. Returns false with a reason when the data cannot be swept safely.</summary>
        public bool Validate(out string problem)
        {
            problem = string.Empty;
            if (string.IsNullOrEmpty(patternId)) { problem = "patternId is empty"; return false; }
            if (keys == null || keys.Length < 2) { problem = "needs at least two keys"; return false; }
            if (Mathf.Abs(keys[0].t) > 1e-4f || Mathf.Abs(keys[keys.Length - 1].t - 1f) > 1e-4f)
            {
                problem = "first key must be t=0 and last key t=1";
                return false;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                SwingKey k = keys[i];
                if (!IsFinite(k.basePos) || float.IsNaN(k.bladeYaw) || float.IsNaN(k.bladePitch) || float.IsNaN(k.t)
                    || float.IsInfinity(k.bladeYaw) || float.IsInfinity(k.bladePitch))
                {
                    problem = $"key {i} has a non-finite value";
                    return false;
                }

                if (i > 0 && k.t < keys[i - 1].t) { problem = $"key {i} is out of time order"; return false; }
            }

            if (!(activeTime > 0f) || !(windupTime >= 0f) || !(recoveryTime >= 0f)) { problem = "bad phase durations"; return false; }
            if (strikeStarts != null)
            {
                for (int i = 0; i < strikeStarts.Length; i++)
                {
                    float start = strikeStarts[i];
                    if (!(start > 0f && start < 1f) || (i > 0 && !(start > strikeStarts[i - 1])))
                    {
                        problem = $"strike start {i} must be inside 0..1 and after the previous one";
                        return false;
                    }
                }
            }
            return true;
        }

        private static float Smooth(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        private static bool IsFinite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)
              || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    }
}
