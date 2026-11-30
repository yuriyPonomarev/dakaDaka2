using UnityEngine;

namespace Emberdelve.AI
{
    /// <summary>Presentation for the optional greatsword encounter. EnemyAgent owns movement and hits.
    /// The clips carry the Mixamo body motion unchanged; the sword rides in the right hand.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class OathbrokenKnightVisual : MonoBehaviour
    {
        public const string Idle = "Idle";
        public const string Advance = "Advance";
        public const string Retreat = "Retreat";
        public const string Aggro = "Aggro";
        public const string Hit = "Hit";
        public const string Death = "Death";

        public static string AttackState(int variant) => variant == 1 ? "Spin" : variant == 2 ? "Heavy" : "Attack";

        [SerializeField] private Vector2[] contactWindows;
        [SerializeField] private float hitSeconds = 1.27f;
        private EnemyAgent _agent;
        private Animator _animator;
        private Vector3 _lastPosition;
        private uint _damageSequence;
        private float _hitUntil;
        private bool _hitPending;
        private int _attackState;
        private string _state;
        private float _advanceSeconds;
        private float _retreatSeconds;

        public string PresentedState => _state;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = false;
            _agent = GetComponentInParent<EnemyAgent>();
            if (_agent == null || _animator.runtimeAnimatorController == null) { enabled = false; return; }
            _lastPosition = _agent.transform.position;
            foreach (var clip in _animator.runtimeAnimatorController.animationClips)
            {
                if (clip.name == Advance) _advanceSeconds = clip.length;
                if (clip.name == Retreat) _retreatSeconds = clip.length;
            }
        }

        private void LateUpdate()
        {
            if (_agent == null || _agent.Brain == null) return;
            float dt = Time.deltaTime;
            Vector3 moved = _agent.transform.position - _lastPosition;
            _lastPosition = _agent.transform.position;

            if (_agent.IsDead) { Play(Death); return; }
            bool damaged = _damageSequence != _agent.DamageSequence;
            _damageSequence = _agent.DamageSequence;
            if (damaged)
            {
                _hitPending = true;
            }

            if (_agent.IsWaking)
            {
                _animator.speed = 1f;
                float progress = _agent.Brain.WakeElapsed / Mathf.Max(.02f, _agent.Data.wakeDurationOverride);
                _animator.Play(Aggro, 0, Mathf.Clamp01(progress));
                _state = Aggro;
                return;
            }

            EnemyAttackPhase phase = _agent.AttackPresentation;
            if (phase.Phase != 0)
            {
                int variant = _agent.AttackVariantIndex;
                string state = AttackState(variant);
                if (_state != state)
                {
                    _state = state;
                    _attackState = Animator.StringToHash(state);
                }
                _animator.speed = 1f;
                _animator.Play(_attackState, 0, AttackTime(phase, contactWindows[variant], variant));
                return;
            }

            if (_hitPending)
            {
                _hitPending = false;
                _hitUntil = Time.time + hitSeconds;
                if (_state == Hit) _state = null;
            }
            if (Time.time < _hitUntil) { Play(Hit); return; }
            moved.y = 0f;
            string locomotion = Locomotion(moved, _agent.transform.forward, dt);
            float speed = dt > 0f ? moved.magnitude / dt : 0f;
            float strideSeconds = locomotion == Advance ? _advanceSeconds : _retreatSeconds;
            Play(locomotion, locomotion == Idle ? 1f : Mathf.Clamp(speed * strideSeconds / 1.68f, .5f, 1.75f));
        }

        public static string Locomotion(Vector3 displacement, Vector3 forward, float dt)
        {
            if (dt <= 0f || displacement.sqrMagnitude < dt * dt * .0256f) return Idle;
            return Vector3.Dot(displacement, forward) < 0f ? Retreat : Advance;
        }

        public static float AttackTime(EnemyAttackPhase phase, Vector2 contact, int variant)
        {
            float t = Mathf.Clamp01(phase.Elapsed / Mathf.Max(.02f, phase.Duration));
            switch (phase.Phase)
            {
                case 1: return Mathf.Lerp(0f, contact.x, t);
                case 2: return Mathf.Lerp(contact.x, contact.y, t);
                case 3: return Mathf.Lerp(contact.y, 1f, t);
                case 4:
                    EnemyAttackPhase.SweepWindow(variant, out float start, out float end);
                    float stoppedAt = Mathf.InverseLerp(start, end, phase.RecoilStart);
                    return Mathf.Lerp(Mathf.Lerp(contact.x, contact.y, stoppedAt), 0f, t);
                default: return 0f;
            }
        }

        private void Play(string state, float speed = 1f)
        {
            _animator.speed = speed;
            if (_state == state) return;
            _state = state;
            _animator.CrossFadeInFixedTime(state, .10f, 0);
        }
    }
}
