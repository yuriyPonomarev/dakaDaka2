using UnityEngine;

namespace Emberdelve.Art
{
    /// <summary>
    /// The Ember Keeper's brazier light. Its clips carry the strength of the fire as the scale of the
    /// Flame bone (1 burns, near 0 is out: the death clip lets it die, the attack dims it while the
    /// fire is drawn into the hand), so the light follows that bone instead of its own animation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EmberKeeperFire : MonoBehaviour
    {
        public Transform flameBone;
        public Light brazierLight;
        [Min(0f)] public float fullIntensity = 3.2f;
        [Min(0f)] public float fullRange = 6f;

        /// <summary>0 = dead brazier, 1 = burning; a little above 1 while it catches again after a throw.</summary>
        public float Strength { get; private set; }

        private void LateUpdate() => Apply();

        /// <summary>Reads the bone and sets the light; public so an Edit Mode review can step it by hand.</summary>
        public void Apply()
        {
            if (!flameBone || !brazierLight) return;
            Strength = BoneStrength(flameBone);
            brazierLight.enabled = Strength > 0f;
            brazierLight.intensity = fullIntensity * Strength;
            brazierLight.range = fullRange * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(Strength));
        }

        /// <summary>The mean scale of an effect bone; the clips hide an effect by shrinking its bone to a thousandth.</summary>
        public static float BoneStrength(Transform bone)
        {
            Vector3 s = bone.localScale;
            float mean = Mathf.Pow(Mathf.Abs(s.x * s.y * s.z), 1f / 3f);
            return mean < 0.01f ? 0f : mean;
        }
    }
}
