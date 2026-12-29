using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// The goat's-foot lever a body draws its crossbow's string with (owner, 6 Dec 2026: "ПОЧЕМУ РУКИ НЕ НА ОРУЖИИ?": the right
    /// hand cocked nothing). Cosmetic, on the crossbow while a body reloads it; no guard surface, no collider.
    ///
    /// Source: the reference's weapon clip AM_WP_Crossbow_Stand_Reload shows Goatsfoot_Root 0.334-3.160 s; measured, its claw
    /// bone (Bone001) rides about 7 cm behind the string's middle and 8 cm above the stock, the hand holds its handle 31-33 cm from
    /// the claw, and its root end, 21.5 cm from the claw, swings under the stock (the lever bends there by about 30 degrees). The
    /// reference's lever mesh is not decoded: this one is ours, a flat iron bar from a leather-wrapped handle to a crossbar whose
    /// two claws hook the string, with a fork whose prongs straddle the stock.
    /// </summary>
    public sealed class CrossbowGoatsFoot : MonoBehaviour
    {
        /// <summary>From the claw's crossbar to the middle of the handle (m), and half the wrapped handle's length.</summary>
        public const float Length = .32f, GripHalf = .065f;
        /// <summary>The fork's prongs: their length (m) and how far they bend down from the bar (degrees).</summary>
        public const float ForkLength = .215f, ForkBend = 30f;
        /// <summary>The claw's crossbar above the weapon's axis and behind the string's middle (m).</summary>
        public const float ClawHeight = .08f, ClawBehind = .07f;
        private const string ObjectName = "Crossbow_GoatsFoot";

        private Transform _shaft, _grip, _bar, _forkLeft, _forkRight, _clawLeft, _clawRight;
        private Vector3 _ahead = Vector3.forward;

        /// <summary>The claw's crossbar (weapon-local) for a string drawn this far.</summary>
        public static Vector3 Claw(float pull)
        {
            Vector3 nock = WeaponVisualRig.CrossbowNock(pull);
            return new Vector3(0f, ClawHeight, nock.z - ClawBehind);
        }

        /// <summary>The lever on this crossbow, made on first use from the crossbow's own iron and grip leather.</summary>
        public static CrossbowGoatsFoot Ensure(Transform weapon)
        {
            Transform found = weapon.Find(ObjectName);
            if (found != null && found.TryGetComponent(out CrossbowGoatsFoot existing)) return existing;
            var go = new GameObject(ObjectName);
            go.layer = weapon.gameObject.layer;
            go.transform.SetParent(weapon, false);
            var lever = go.AddComponent<CrossbowGoatsFoot>();
            Renderer iron = Find(weapon, "Crossbow_Trigger"), leather = Find(weapon, "Crossbow_Limb_Center");
            Material ironMaterial = iron != null ? iron.sharedMaterial : null, leatherMaterial = leather != null ? leather.sharedMaterial : ironMaterial;
            lever._shaft = lever.Part("Shaft", ironMaterial, leather);
            lever._grip = lever.Part("Grip", leatherMaterial, leather);
            lever._bar = lever.Part("ClawBar", ironMaterial, leather);
            lever._forkLeft = lever.Part("ForkLeft", ironMaterial, leather);
            lever._forkRight = lever.Part("ForkRight", ironMaterial, leather);
            lever._clawLeft = lever.Part("ClawLeft", ironMaterial, leather);
            lever._clawRight = lever.Part("ClawRight", ironMaterial, leather);
            go.SetActive(false);
            return lever;
        }

        /// <summary>Hides the lever of this crossbow, if it has one.</summary>
        public static void Hide(Transform weapon)
        {
            Transform found = weapon != null ? weapon.Find(ObjectName) : null;
            if (found != null && found.gameObject.activeSelf) found.gameObject.SetActive(false);
        }

        private static Renderer Find(Transform weapon, string name)
        {
            foreach (Renderer r in weapon.GetComponentsInChildren<Renderer>(true)) if (r.name == name) return r;
            return null;
        }

        private Transform Part(string name, Material material, Renderer like)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = gameObject.layer;
            if (go.TryGetComponent(out Collider collider)) { if (Application.isPlaying) Destroy(collider); else DestroyImmediate(collider); }
            go.transform.SetParent(transform, false);
            var r = go.GetComponent<Renderer>();
            if (material != null) r.sharedMaterial = material;
            if (like != null) { r.shadowCastingMode = like.shadowCastingMode; r.receiveShadows = like.receiveShadows; }
            return go.transform;
        }

        /// <summary>
        /// Lays the lever on the string drawn this far, its handle pointing at <paramref name="hand"/> (weapon-local) by
        /// <paramref name="follow"/> (0: lying ahead along the stock as placed, 1: at the hand); below 0 it keeps its last way.
        /// </summary>
        public void Pose(float pull, Vector3 hand, float follow)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            Vector3 claw = Claw(pull);
            // Placed: ahead along the stock, its handle just above the prod (the reference's lever at 1.0 s).
            Vector3 placed = new Vector3(0f, -.05f, 1f).normalized;
            if (follow >= 0f)
            {
                Vector3 toHand = hand - claw;
                _ahead = toHand.sqrMagnitude > 1e-6f ? Vector3.Slerp(placed, toHand.normalized, Mathf.Clamp01(follow)).normalized : placed;
            }
            Vector3 u = _ahead;
            Vector3 side = Vector3.ProjectOnPlane(Vector3.right, u).normalized;
            Vector3 up = Vector3.Cross(u, side);
            float bend = ForkBend * Mathf.Deg2Rad;
            Vector3 fork = (-u * Mathf.Cos(bend) - up * Mathf.Sin(bend)).normalized;
            Vector3 nock = WeaponVisualRig.CrossbowNock(pull);
            Between(_shaft, claw, claw + u * (Length + GripHalf), up, .016f, .012f);
            Between(_grip, claw + u * (Length - GripHalf), claw + u * (Length + GripHalf), up, .028f, .026f);
            Between(_bar, claw - side * .055f, claw + side * .055f, up, .016f, .016f);
            Between(_forkLeft, claw - side * .05f, claw - side * .05f + fork * ForkLength, up, .012f, .012f);
            Between(_forkRight, claw + side * .05f, claw + side * .05f + fork * ForkLength, up, .012f, .012f);
            // The claws reach from the crossbar over the string and hook it from the front.
            Vector3 hook = nock + new Vector3(0f, -.004f, .012f);
            Between(_clawLeft, claw - side * .022f, hook - side * .022f, up, .008f, .010f);
            Between(_clawRight, claw + side * .022f, hook + side * .022f, up, .008f, .010f);
        }

        /// <summary>Hides the lever.</summary>
        public void Show(bool shown)
        {
            if (gameObject.activeSelf != shown) gameObject.SetActive(shown);
        }

        // A box from a to b (local to the lever, which is the weapon's own frame), this wide (along x) and thick (along up).
        private static void Between(Transform part, Vector3 a, Vector3 b, Vector3 up, float width, float thickness)
        {
            Vector3 d = b - a;
            float length = d.magnitude;
            if (length < 1e-5f) { part.localScale = Vector3.zero; return; }
            part.localPosition = (a + b) * .5f;
            part.localRotation = Quaternion.LookRotation(d / length, Vector3.ProjectOnPlane(up, d).sqrMagnitude > 1e-8f ? up : Vector3.up);
            part.localScale = new Vector3(width, thickness, length);
        }
    }
}
