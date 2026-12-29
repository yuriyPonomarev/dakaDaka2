using UnityEngine;
using Emberdelve.Feedback;

namespace Emberdelve.AI
{
    /// <summary>
    /// Presentation only: plays a loud bell strike each time the Bell Keeper's clapper hits the bell in the clip that is playing.
    /// The strike times are the clapper simulation's (baked with the clips, normalized per state), so the sound follows the swing
    /// on the server's visual and on every client proxy alike. It reads the Animator and touches nothing else.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BellRingerAudio : MonoBehaviour
    {
        [System.Serializable]
        public struct StateStrikes
        {
            public string state;
            [Tooltip("Normalized times (0..1) of the clapper strikes within one loop of the state.")]
            public float[] times;
        }

        public const string AlarmedParameter = EnemyAnimationParameters.Alarmed;

        [SerializeField] private Animator animator;
        [SerializeField] private StateStrikes[] strikes = new StateStrikes[0];
        [SerializeField, Range(0f, 1f)] private float gain = 1f;

        private int[] _hashes;
        private int _state;
        private float _previous;

        public int StrikesPlayed { get; private set; }

        public void Configure(Animator target, StateStrikes[] table)
        {
            animator = target;
            strikes = table ?? new StateStrikes[0];
            _hashes = null;
        }

        private void LateUpdate()
        {
            if (animator == null || strikes == null || strikes.Length == 0 || animator.layerCount == 0) return;
            if (_hashes == null)
            {
                _hashes = new int[strikes.Length];
                for (int i = 0; i < strikes.Length; i++) _hashes[i] = Animator.StringToHash(strikes[i].state);
            }
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            int entry = -1;
            for (int i = 0; i < _hashes.Length; i++) if (_hashes[i] == info.shortNameHash) { entry = i; break; }
            float now = info.normalizedTime;
            if (entry < 0 || info.shortNameHash != _state) { _state = info.shortNameHash; _previous = now; return; }
            float[] times = strikes[entry].times;
            if (times != null && now > _previous)
            {
                // Strikes crossed since the last frame, across loop boundaries too.
                for (float loop = Mathf.Floor(_previous); loop <= Mathf.Floor(now); loop++)
                    for (int i = 0; i < times.Length; i++)
                    {
                        float at = loop + times[i];
                        if (at > _previous && at <= now)
                        {
                            WorldAudio.PlayAttached(WorldSound.BellToll, transform, Vector3.up * 1.6f, gain, Random.Range(.96f, 1.04f));
                            StrikesPlayed++;
                        }
                    }
            }
            _previous = now;
        }
    }
}
