using UnityEngine;
using UnityEngine.Rendering;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.InputLayer;
using Emberdelve.Net.Rules;
using Emberdelve.Player;

namespace Emberdelve.Interaction
{
    /// <summary>
    /// The player-side half of interaction: it decides what the local player is aiming at and
    /// whether the interact key was held long enough, then calls the interactable. It never performs
    /// the effect itself, so the same interactable can later be driven by a server-validated request.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerRig))]
    public sealed class Interactor : MonoBehaviour
    {
        private const int MaxProbeResults = 12;
        private static readonly Collider[] _probeBuffer = new Collider[MaxProbeResults];

        [Header("Wiring")]
        [SerializeField] private PlayerRig rig;
        [SerializeField] private GameConfig config;

        private IInteractable _current;
        private MonoBehaviour _currentHost;
        private float _holdProgress;
        private float _holdDuration;
        private bool _holdLifecycleActive;
        private Vector3 _holdOrigin;
        private string _lastPrompt = string.Empty;
        private HealthComponent _health;
        private bool _runEnded;
        private bool _canInteract;
        private LootOutlinePass _outline;

        public IInteractable CurrentTarget => _current;
        public float HoldProgress => _holdProgress;
        public float CapturedHoldDuration => _holdDuration;

        private void Awake()
        {
            if (rig == null) rig = GetComponent<PlayerRig>();
        }

        private void Update()
        {
            if (rig == null || config == null) return;

            EmberdelveInput input = rig.Input;
            if (input == null) return;

            if (rig.IsDead || !rig.IsInPlay || _runEnded)
            {
                ClearTarget();
                return;
            }

            IInteractable target = ResolveTarget();

            bool changed = !ReferenceEquals(target, _current);
            if (changed)
            {
                CancelHoldLifecycle();
                _current = target;
                _currentHost = target as MonoBehaviour;
                ResetHold();
            }

            // The same target can become blocked without the player moving. Share this
            // frame's permission check between the prompt and the visible silhouette.
            _canInteract = false;
            string prompt = _current == null ? string.Empty : BuildPrompt(rig, _current, out _canInteract);
            if (changed || prompt != _lastPrompt)
            {
                _lastPrompt = prompt;
                GameEvents.RaiseInteractionPrompt(rig.PlayerId, prompt);
            }

            if (_current == null) return;
            if (_current.RequiresHold)
            {
                // Every extraction is an uninterrupted channel offline too (R0: moving or a hit cancels it and the progress
                // resets), as the network server already enforces; it used to apply only to the floor 3 exit.
                bool offlineExtraction = NetRole.IsOffline && _current is ExtractionPoint;
                bool uninterrupted = offlineExtraction || _current is DescentPortalSlot or ReplicatedDescentPortalSlot;
                if (input.InteractHeld)
                {
                    float moveTolerance = ExtractionHoldWindow.MovementToleranceMeters;
                    if (uninterrupted && _holdLifecycleActive
                        && (rig.transform.position - _holdOrigin).sqrMagnitude > moveTolerance * moveTolerance)
                    {
                        CancelActiveHold();
                        return;
                    }
                    if (!_holdLifecycleActive && _current is IInteractableHoldLifecycle lifecycle)
                    {
                        if (!lifecycle.OnHoldStarted(rig))
                        {
                            ResetHold();
                            return;
                        }
                        _holdLifecycleActive = true;
                        if (uninterrupted) _holdOrigin = rig.transform.position;
                    }

                    if (_holdLifecycleActive && _current is IInteractableHoldLifecycle progressing)
                        progressing.OnHoldProgress(rig);

                    float duration;
                    if (_current is IActorHoldDuration timed)
                    {
                        // Keep the capture while partial progress decays, so repress/regear cannot retime it.
                        if (_holdDuration <= 0f) _holdDuration = Mathf.Max(0.1f, timed.ResolveHoldDuration(rig));
                        duration = _holdDuration;
                    }
                    else
                    {
                        // Extraction and other non-opted-in holds retain their original timing path.
                        duration = Mathf.Max(0.1f, _current.HoldDuration);
                    }
                    _holdProgress += Time.deltaTime / duration;
                    GameEvents.RaiseInteractionHold(rig.PlayerId, _holdProgress);

                    if (_holdProgress >= 1f)
                    {
                        _holdLifecycleActive = false;
                        ResetHold();

                        // The target may have become invalid during the hold (rule changed, run ended):
                        // ask again instead of trusting the answer from when the hold began.
                        if (_current.CanInteract(rig, out string blockedReason))
                        {
                            _current.OnHoldComplete(rig);
                        }
                        else
                        {
                            GameEvents.RaiseToast(rig.PlayerId, string.IsNullOrEmpty(blockedReason) ? "Cannot interact" : blockedReason);
                        }
                    }
                }
                else if (_holdLifecycleActive && (NetRole.IsClientOnly || uninterrupted))
                {
                    // Extraction, descent portals and client holds are uninterrupted: releasing cancels them.
                    CancelActiveHold();
                }
                else
                {
                    // Offline holds keep their original partial-decay/regear behavior even when the target
                    // participates in the lifecycle API for network clients.
                    if (_holdLifecycleActive) CancelHoldLifecycle();
                    if (_holdProgress > 0f)
                    {
                        _holdProgress = Mathf.Max(0f, _holdProgress - Time.deltaTime * 1.6f);
                        if (_holdProgress <= 0f) _holdDuration = 0f;
                        GameEvents.RaiseInteractionHold(rig.PlayerId, _holdProgress);
                    }
                }
            }
            else if (input.InteractPressed)
            {
                _current.OnInteractInstant(rig);
            }
        }

        /// <summary>The line the HUD shows for a target (public so a gate can assert on the exact text).</summary>
        public static string PromptFor(IInteractionActor actor, IInteractable target) { return BuildPrompt(actor, target, out _); }

        private static string BuildPrompt(IInteractionActor actor, IInteractable target, out bool available)
        {
            string label = target.PromptText;

            available = target.CanInteract(actor, out string reason);
            if (!available)
            {
                string blocked = string.IsNullOrEmpty(reason) ? "Cannot interact" : reason;
                return label + "  -  " + blocked;
            }

            // A prompt that already says "Hold ..." must not be told it is a hold twice.
            bool saysHold = label != null && label.IndexOf("hold", System.StringComparison.OrdinalIgnoreCase) >= 0;
            return target.RequiresHold && !saysHold ? label + "  (hold)" : label;
        }

        private IInteractable ResolveTarget()
        {
            if (_current != null && _currentHost == null) ClearTarget();

            float range = Mathf.Max(0.5f, config.interactionRange);
            float probeRadius = Mathf.Max(0.2f, config.interactSphereRadius) + 0.9f;

            // Probe from chest height, not eye height: loot sits low on the floor and the gate trigger
            // spans the full body height. The aim direction still decides what counts as "in front of you".
            Vector3 origin = rig.transform.position + Vector3.up * 1.0f;
            Vector3 direction = rig.AimDirection;
            Vector3 probe = origin + direction * (range * 0.5f);

            int count = Physics.OverlapSphereNonAlloc(probe, probeRadius, _probeBuffer, config.interactMask, QueryTriggerInteraction.Collide);

            IInteractable best = null;
            float bestDistance = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                Collider collider = _probeBuffer[i];
                if (collider == null) continue;

                // Presentation components may precede the interaction adapter on the same object.
                // Resolve the contract directly rather than relying on component insertion order.
                IInteractable candidate = collider.GetComponentInParent<IInteractable>();
                if (candidate == null) continue;

                Vector3 center = collider.bounds.center;
                Vector3 toTarget = center - origin;
                float distance = toTarget.magnitude;
                if (distance > range) continue;

                if (distance > 0.3f && Vector3.Angle(direction, toTarget) > 80f) continue;

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            return best;
        }

        private void ResetHold()
        {
            _holdProgress = 0f;
            _holdDuration = 0f;
            GameEvents.RaiseInteractionHold(rig.PlayerId, 0f);
        }

        /// <summary>Server rejection/interrupt hook used by the owner-side network interaction bridge.</summary>
        public void CancelActiveHold()
        {
            CancelHoldLifecycle();
            ResetHold();
        }

        private void CancelHoldLifecycle()
        {
            if (!_holdLifecycleActive) return;
            _holdLifecycleActive = false;
            if (_current is IInteractableHoldLifecycle lifecycle) lifecycle.OnHoldCanceled(rig);
        }

        private void ClearTarget()
        {
            CancelHoldLifecycle();
            if (_current != null)
            {
                _current = null;
                _currentHost = null;
                ResetHold();
                _lastPrompt = string.Empty;
                GameEvents.RaiseInteractionPrompt(rig.PlayerId, string.Empty);
            }
        }

        private void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!_canInteract || _currentHost == null || !_currentHost.isActiveAndEnabled ||
                _current is not ILootOutlineTarget loot || rig == null || !rig.IsLocallyControlled ||
                rig.Look == null || rig.Look.AimTransform != camera.transform ||
                rig.Input == null || !rig.Input.GameplayInputEnabled || rig.Input.QuickWheelCaptured) return;

            _outline ??= new LootOutlinePass();
            _outline.Enqueue(camera, loot.LootVisual);
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            _health = GetComponent<HealthComponent>();
            if (_health != null) _health.Damaged += OnDamaged;
            GameEvents.PlayerRunStateChanged += OnRunState;
        }

        // A finished run has nothing left to interact with: drop the target and its prompt at once.
        private void OnRunState(int playerId, RunState state)
        {
            if (rig == null || playerId != rig.PlayerId) return;
            _runEnded = state == RunState.Dead || state == RunState.Extracted;
            if (_runEnded) ClearTarget();
        }

        // Any damage event interrupts a hold in progress: the player has to start over.
        private void OnDamaged(DamageInfo info)
        {
            if (_holdProgress <= 0f && _holdDuration <= 0f) return;
            CancelActiveHold();
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            _outline?.Dispose();
            _outline = null;
            CancelHoldLifecycle();
            if (_health != null) _health.Damaged -= OnDamaged;
            GameEvents.PlayerRunStateChanged -= OnRunState;
            _health = null;
            ClearTarget();
        }
    }
}
