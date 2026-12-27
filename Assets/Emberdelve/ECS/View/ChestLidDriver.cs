using UnityEngine;

namespace Emberdelve.Interaction
{
    internal sealed class ChestLidDriver : MonoBehaviour
    {
        private float _seconds;
        internal static void Open(Transform lid, bool immediate)
        {
            if (!lid) return;
            if (!lid.TryGetComponent<ChestLidDriver>(out var driver)) driver = lid.gameObject.AddComponent<ChestLidDriver>();
            if (immediate) driver.Apply(ChestLidMotion.Seconds);
        }

        private void Update() => Apply(_seconds + Time.deltaTime);

        private void Apply(float elapsed)
        {
            _seconds = elapsed;
            transform.localRotation = Quaternion.Euler(-ChestLidMotion.Angle(elapsed, 60f), 0f, 0f);
            if (elapsed >= ChestLidMotion.Seconds) enabled = false;
        }
    }
}
