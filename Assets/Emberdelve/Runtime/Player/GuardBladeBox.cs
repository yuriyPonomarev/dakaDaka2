using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// The authored local cube used by the visible sword blade, expressed as a world oriented box for
    /// authoritative projectile sweeps. It intentionally follows the displayed weapon transform.
    /// </summary>
    public readonly struct GuardBladeBox
    {
        public readonly Vector3 Center;
        public readonly Quaternion Rotation;
        public readonly Vector3 HalfExtents;

        public GuardBladeBox(Transform blade, Vector3 authoredSize)
        {
            Center = blade.TransformPoint(Vector3.zero);
            Rotation = blade.rotation;
            Vector3 scale = blade.lossyScale;
            HalfExtents = new Vector3(Mathf.Abs(scale.x * authoredSize.x),
                Mathf.Abs(scale.y * authoredSize.y), Mathf.Abs(scale.z * authoredSize.z)) * 0.5f;
        }

        public GuardBladeBox(Vector3 center, Quaternion rotation, Vector3 size)
        {
            Center = center;
            Rotation = rotation;
            HalfExtents = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f;
        }

        /// <summary>Returns the first contact distance along a swept projectile segment, including its radius.</summary>
        public bool TrySweep(Vector3 start, Vector3 end, float radius, out float distance)
        {
            Vector3 delta = end - start;
            float length = delta.magnitude;
            distance = 0f;
            if (length <= 0.00001f) return false;

            Vector3 localStart = Quaternion.Inverse(Rotation) * (start - Center);
            Vector3 localDirection = Quaternion.Inverse(Rotation) * (delta / length);
            float r = Mathf.Max(0f, radius);
            float lo = 0f, hi = length;
            // Squared distance from a point on the segment to the actual blade box is convex. Locate
            // its minimum, then find the first point whose rounded-box distance reaches projectile radius.
            for (int i = 0; i < 36; i++)
            {
                float a = lo + (hi - lo) / 3f;
                float b = hi - (hi - lo) / 3f;
                if (DistanceSquaredToBox(localStart + localDirection * a) <= DistanceSquaredToBox(localStart + localDirection * b)) hi = b;
                else lo = a;
            }
            float closest = (lo + hi) * 0.5f;
            if (DistanceSquaredToBox(localStart) <= r * r) { distance = 0f; return true; }
            if (DistanceSquaredToBox(localStart + localDirection * closest) > r * r) return false;

            lo = 0f;
            hi = closest;
            for (int i = 0; i < 36; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (DistanceSquaredToBox(localStart + localDirection * mid) <= r * r) hi = mid;
                else lo = mid;
            }
            distance = hi;
            return true;
        }

        private float DistanceSquaredToBox(Vector3 point)
        {
            Vector3 closest = new Vector3(Mathf.Clamp(point.x, -HalfExtents.x, HalfExtents.x),
                Mathf.Clamp(point.y, -HalfExtents.y, HalfExtents.y), Mathf.Clamp(point.z, -HalfExtents.z, HalfExtents.z));
            return (point - closest).sqrMagnitude;
        }

        /// <summary>Classifies an already confirmed blade contact, along the blade from hilt to tip.</summary>
        public bool IsInParryRegion(Vector3 contact, Vector2 region)
        {
            if (!(HalfExtents.z > 0f) || !(region.x >= 0f) || !(region.y <= 1f) || !(region.x < region.y)) return false;
            float along = ((Quaternion.Inverse(Rotation) * (contact - Center)).z + HalfExtents.z) / (2f * HalfExtents.z);
            // The caller already proved physical contact. Full-length parry includes the
            // rounded end contacts and avoids projection roundoff excluding the exact tips.
            if (region.x == 0f && region.y == 1f) return float.IsFinite(along);
            return along >= region.x && along <= region.y;
        }
    }

    /// <summary>Single authored local pose and shape shared by first-person visuals and authority queries.</summary>
    public static class GuardBladePose
    {
        public static readonly Vector3 RootRestPosition = new Vector3(0.26f, -0.20f, 0.30f);
        public static readonly Quaternion RootRestRotation = Quaternion.Euler(-8f, 12f, 14f);
        // One-handed guard stance: the fist at eye height on the right, the blade laid across the front towards the left and a
        // little down, between our earlier high "ox" ward (tip forward and down to the waist) and the reference's blade flat
        // across the view (owner's pick "guard C", 6 Dec 2026; reference grip (0.30, 0.03, 0.31), blade yaw -60, pitch -3, in
        // Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md, section 5). Its tip is dropped to the earlier ward's 30 degrees
        // (owner, 6 Dec 2026): at the picked 16 the blade ran at face height and a frontal arrow at the chest passed 0.40 m from
        // it; at 30 the tip ends 0.47 m below the eyes and that arrow passes 0.22 m from it, inside ProjectileCatchRadius.
        // The first-person hand is placed exactly here, so the visible sword and the authority's block volume are the same thing.
        public static readonly Vector3 GuardHandPosition = new Vector3(0.27f, 0.01f, 0.36f);
        public static readonly Quaternion GuardBladeRotation = Quaternion.Euler(30f, -38f, 0f);
        // Two-handed guard stance (the Dark and Darker hanging parry, the user's capture): the hands and the cross-guard are above and
        // left of the view, the blade enters at the top-left corner and runs diagonally down so its tip ends just right of and below
        // the crosshair (viewport about 0.56, 0.43).
        public static readonly Vector3 TwoHandedGuardHandPosition = new Vector3(-0.36f, 0.20f, 0.06f);
        public static readonly Quaternion TwoHandedGuardBladeRotation = Quaternion.Euler(12f, 22f, 0f);

        /// <summary>Guard root offset from the rest root (local to the aim frame) for a one- or two-handed weapon.</summary>
        public static Vector3 RootGuardOffset(bool twoHanded) =>
            (twoHanded ? TwoHandedGuardHandPosition : GuardHandPosition) - RootRestPosition;

        /// <summary>Guard root rotation relative to the rest root for a one- or two-handed weapon.</summary>
        public static Quaternion RootGuardRotation(bool twoHanded) =>
            Quaternion.Inverse(RootRestRotation) * (twoHanded ? TwoHandedGuardBladeRotation : GuardBladeRotation);
        // The first-person sword model is held at its grip (the root) and its blade runs about 1.05 m along +forward, so the
        // shared contact box covers that blade, starting just above the cross-guard and ending at the tip.
        // The fist sits right under the cross-guard, so the blade runs from just above the root to about 0.96 m.
        /// <summary>
        /// A raised blade deflects a projectile that passes within this distance of it (metres). OUR OWN tuning, not a decoded
        /// value: the blade box is 5.5 cm wide and, seen from the front, lies beside the body's middle line, so an arrow aimed at
        /// the chest of a guarding swordsman always slipped past it ("arrows are not parried", user, 25 Nov 2026). With this
        /// radius the one-handed guard covers the face and the chest of its holder against a shot from the front (the hilt is
        /// 0.23 m beside the eyes, the tip 0.47 m below them and 0.24 m left); legs, flanks and the back stay open. Melee contact keeps the exact
        /// box, and a shot straight into the hand on the grip is still a hit on the arm.
        /// </summary>
        public const float ProjectileCatchRadius = 0.24f;
        public static readonly Vector3 BladeLocalCenter = new Vector3(0f, 0f, 0.52f);
        public static readonly Vector3 BladeSize = new Vector3(0.055f, 0.03f, 0.88f);

        public static readonly Vector3 GripLocalCenter = new Vector3(0f, -0.02f, -0.07f);
        public static readonly Vector3 GripSize = new Vector3(0.035f, 0.035f, 0.15f);

        // The two-handed sword's visible blade, measured in the guard root's frame from the held model (review: Emberdelve
        // ShieldMotionReview.RenderGuardStill): the arms hold it 0.092 m right of and 0.068 m below the root axis, the cross-guard at
        // 0.12 m and the tip at 1.51 m. The block box is exactly that blade (FirstPersonSwingTests pins it to the drawn model).
        public static readonly Vector3 TwoHandedBladeLocalCenter = new Vector3(0.092f, -0.068f, 0.819f);
        public static readonly Vector3 TwoHandedBladeSize = new Vector3(0.055f, 0.03f, 1.39f);
        public static readonly Vector3 TwoHandedGripLocalCenter = new Vector3(0.092f, -0.088f, -0.07f);

        public static Vector3 BladeLocalCenterFor(bool twoHanded) => twoHanded ? TwoHandedBladeLocalCenter : BladeLocalCenter;
        public static Vector3 BladeSizeFor(bool twoHanded) => twoHanded ? TwoHandedBladeSize : BladeSize;
        public static Vector3 GripLocalCenterFor(bool twoHanded) => twoHanded ? TwoHandedGripLocalCenter : GripLocalCenter;

        /// <summary>The hand around the visible grip is vulnerable flesh, never defensive metal.</summary>
        public static Emberdelve.Combat.HitShape ResolveGripHitShape(Vector3 aimOrigin, Quaternion aimRotation, bool twoHanded = false)
        {
            ResolveRoot(aimOrigin, aimRotation, true, out Vector3 rootPosition, out Quaternion rootRotation, twoHanded);
            Vector3 center = rootPosition + rootRotation * GripLocalCenterFor(twoHanded);
            float radius = Mathf.Max(GripSize.x, GripSize.y) * .5f;
            Vector3 axis = rootRotation * Vector3.forward * (GripSize.z * .5f - radius);
            return new Emberdelve.Combat.HitShape(Emberdelve.Core.HitLocation.Arms, center - axis, center + axis, radius);
        }

        // WeaponViewModelSet measures from the fist to the tip along model +Y.
        // Leave the grip and crossguard out of the metal that can intercept a strike.
        public static GuardBladeBox FromHeldModel(Transform held, float length, bool twoHanded)
        {
            float end = length * Mathf.Abs(held.lossyScale.y);
            float start = Mathf.Min(twoHanded ? .124f : .08f, end);
            Vector3 size = BladeSizeFor(twoHanded);
            size.z = end - start;
            return new GuardBladeBox(held.position + held.up * ((end + start) * .5f),
                held.rotation * Quaternion.Euler(-90f, 0f, 0f), size);
        }

        public static GuardBladeBox Resolve(Vector3 aimOrigin, Quaternion aimRotation, bool guarding, bool twoHanded = false)
        {
            ResolveRoot(aimOrigin, aimRotation, guarding, out Vector3 rootPosition, out Quaternion rootRotation, twoHanded);
            Vector3 center = rootPosition + rootRotation * BladeLocalCenterFor(twoHanded);
            Quaternion rotation = rootRotation;
            return new GuardBladeBox(center, rotation, BladeSizeFor(twoHanded));
        }

        public static void ResolveRoot(Vector3 aimOrigin, Quaternion aimRotation, bool guarding,
            out Vector3 rootPosition, out Quaternion rootRotation, bool twoHanded = false)
        {
            Vector3 localPosition = RootRestPosition + (guarding ? RootGuardOffset(twoHanded) : Vector3.zero);
            Quaternion localRotation = RootRestRotation * (guarding ? RootGuardRotation(twoHanded) : Quaternion.identity);
            rootPosition = aimOrigin + aimRotation * localPosition;
            rootRotation = aimRotation * localRotation;
        }
    }
}
