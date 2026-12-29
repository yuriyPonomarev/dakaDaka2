using UnityEngine;
using Emberdelve.Player;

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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Player.IPreviewEnemy _source;
        private Player.IPreviewEnemy _agent => _source?.Actor() != null ? _source : null;
#endif
        private Animator _animator;
        private Vector3 _lastPosition;
        private uint _damageSequence;
        private float _hitUntil;
        private bool _hitPending;
        private int _attackState;
        private string _state;
        private float _advanceSeconds;
        private float _retreatSeconds;
        private float _aggroSeconds = 1f;
        // Client proxy mode (NetEnemyProxy): there is no EnemyAgent, so the proxy hands this state over each frame.
        private Transform _proxyBody;
        private bool _proxyPrimed, _proxyHitSeen, _proxyDead, _proxyWaking;
        private float _proxyWakeElapsed;
        private EnemyAttackPhase _proxyPhase;
        private int _proxyVariant;
        private uint _proxyHitSequence;

        public string PresentedState => _state;
        public bool IsProxyDriven => _proxyBody != null;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = false;
            SkeletonBreak.Warm(_animator);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _source = GetComponentInParent<Player.IPreviewEnemy>();
            if (_agent == null || _animator.runtimeAnimatorController == null) { enabled = false; return; }
            _lastPosition = _agent.Actor().transform.position;
            ReadClipLengths();
#else
            enabled = false;
#endif
        }

        private void ReadClipLengths()
        {
            foreach (var clip in _animator.runtimeAnimatorController.animationClips)
            {
                if (clip.name == Advance) _advanceSeconds = clip.length;
                if (clip.name == Retreat) _retreatSeconds = clip.length;
                if (clip.name == Aggro) _aggroSeconds = clip.length;
            }
        }

        /// <summary>Client view: take the state from <paramref name="body"/> (the proxy, which eases to the server's position) and from
        /// <see cref="SetProxyState"/> instead of an EnemyAgent. Does nothing for a visual that has an agent.</summary>
        public void BindProxy(Transform body)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_agent != null || body == null) return;
#else
            if (body == null) return;
#endif
            _animator = GetComponent<Animator>();
            if (_animator == null || _animator.runtimeAnimatorController == null) return;
            _animator.applyRootMotion = false;
            _proxyBody = body;
            _proxyPrimed = false;
            ReadClipLengths();
            enabled = true;
        }

        /// <summary>The server's presentation for this frame: <paramref name="phase"/> is already aged to the render time. The first call only
        /// seeds the hit baseline, so a joiner does not flinch for past hits.</summary>
        public void SetProxyState(bool waking, float wakeElapsed, in EnemyAttackPhase phase, int variant, uint hitSequence)
        {
            _proxyWaking = waking;
            _proxyWakeElapsed = wakeElapsed;
            _proxyPhase = phase;
            _proxyVariant = Mathf.Clamp(variant, 0, 2);
            _proxyHitSequence = hitSequence;
            if (!_proxyHitSeen) { _proxyHitSeen = true; _damageSequence = hitSequence; }
        }

        public void SetProxyDead() { _proxyDead = true; }

        private void ProxyFrame()
        {
            float dt = Time.deltaTime;
            Vector3 position = _proxyBody.position;
            if (!_proxyPrimed) { _proxyPrimed = true; _lastPosition = position; }
            Vector3 moved = position - _lastPosition;
            _lastPosition = position;
            if (moved.sqrMagnitude > 4f) moved = Vector3.zero; // a snap, not a stride

            if (_proxyDead) { Play(Death); return; }
            if (_damageSequence != _proxyHitSequence) { _damageSequence = _proxyHitSequence; _hitPending = true; }
            if (_proxyWaking)
            {
                _animator.speed = 1f;
                _animator.Play(Aggro, 0, Mathf.Clamp01(_proxyWakeElapsed / Mathf.Max(.02f, _aggroSeconds)));
                _state = Aggro;
                return;
            }
            if (_proxyPhase.Phase != 0) { PlayAttack(_proxyPhase, _proxyVariant); return; }
            PlayRest(moved, _proxyBody.forward, dt);
        }

        private void PlayAttack(EnemyAttackPhase phase, int variant)
        {
            string state = AttackState(variant);
            if (_state != state)
            {
                _state = state;
                _attackState = Animator.StringToHash(state);
            }
            _animator.speed = 1f;
            _animator.Play(_attackState, 0, AttackTime(phase, contactWindows[variant], variant));
        }

        private void PlayRest(Vector3 moved, Vector3 forward, float dt)
        {
            if (_hitPending)
            {
                _hitPending = false;
                _hitUntil = Time.time + hitSeconds;
                if (_state == Hit) _state = null;
            }
            if (Time.time < _hitUntil) { Play(Hit); return; }
            moved.y = 0f;
            string locomotion = Locomotion(moved, forward, dt);
            float speed = dt > 0f ? moved.magnitude / dt : 0f;
            float strideSeconds = locomotion == Advance ? _advanceSeconds : _retreatSeconds;
            Play(locomotion, locomotion == Idle ? 1f : Mathf.Clamp(speed * strideSeconds / 1.68f, .5f, 1.75f));
        }

        private void LateUpdate()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_agent == null) { if (_proxyBody != null) ProxyFrame(); return; }
            if (!_agent.HasTimeline) return;
            float dt = Time.deltaTime;
            Vector3 moved = _agent.Actor().transform.position - _lastPosition;
            _lastPosition = _agent.Actor().transform.position;

            if (_agent.IsDead)
            {
                if (_state != Death) SkeletonBreak.Arm(_animator);
                Play(Death);
                return;
            }
            bool damaged = _damageSequence != _agent.DamageSequence;
            _damageSequence = _agent.DamageSequence;
            if (damaged)
            {
                _hitPending = true;
            }

            if (_agent.IsWaking)
            {
                _animator.speed = 1f;
                float progress = _agent.WakeElapsed / Mathf.Max(.02f, _agent.Data.wakeDurationOverride);
                _animator.Play(Aggro, 0, Mathf.Clamp01(progress));
                _state = Aggro;
                return;
            }

            EnemyAttackPhase phase = _agent.AttackPresentation;
            if (phase.Phase != 0)
            {
                PlayAttack(phase, _agent.AttackVariantIndex);
                return;
            }

            PlayRest(moved, _agent.Actor().transform.forward, dt);
#else
            if (_proxyBody != null) ProxyFrame();
#endif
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
