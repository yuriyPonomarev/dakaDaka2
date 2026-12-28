using System.Collections.Generic;
using Mob = Emberdelve.Rules.CryptPostPlan.Kind;
using Tick = Unity.NetCode.NetworkTick;
using System.Globalization;
using Emberdelve.AI;
using Emberdelve.Data;
using Emberdelve.Net.Rules;
using UnityEngine;
using Unity.Netcode;

namespace Emberdelve.Net
{
    /// <summary>
    /// U3B3, client process: the minimal presence of enemies. Client processes have no enemies (the scene's enemy spawner is a server system and
    /// NetSceneRoles switches it off for clients), so the server sends each client snapshots through its own player object (NetPlayerRig
    /// EnemyPoseRpc, unreliable, a few times a second; EnemyVitalsRpc and EnemyPresentationRpc, reliable) and this class keeps one PROXY per enemy: a CC0
    /// skeleton visual that eases to the last position and animates locomotion from received pose deltas. A proxy has no collider, brain or
    /// health component; its pose snapshots remain scoped to the owning client's channel.
    ///
    ///   [client] enemy-view id=.. health=.. max=.. dead=..       when an enemy's reported vitals change
    ///   [client] enemy-view summary total=.. alive=.. dead=.. poses=..   at most every 2 s while enemies are known
    /// </summary>
    public static class NetEnemyViews
    {
        private const string VisualResourcePath = "Emberdelve/NetEnemyVisuals/EnemyVisual_";

        private sealed class Entry
        {
            public NetEnemyProxy Proxy;
            public float Health;
            public float MaxHealth;
            public bool Dead;
            public bool HasVitals;
            public byte VisualKind;
            public bool HasPresentation;
            public bool HasPosition;
            public Vector3 LastPosition;
            public EnemyPresentationWire Presentation;
            public readonly EnemyHitPresentationQueue PendingHits = new EnemyHitPresentationQueue();
        }

        private static readonly Dictionary<int, Entry> Entries = new Dictionary<int, Entry>();
        private static readonly HashSet<int> RetiredEnemies = new HashSet<int>();
        private static readonly List<Rect> RetiredFloors = new List<Rect>();
        private static int _poses;
        private static float _nextSummary;

        public static int Total => Entries.Count;
        public static int PoseCount => _poses;

        internal static bool TryGetAudioEmitter(int enemyId, out Transform emitter)
        {
            emitter = Entries.TryGetValue(enemyId, out Entry entry) && entry.Proxy != null ? entry.Proxy.transform : null;
            return emitter != null;
        }

        public static bool TryGetNearestAliveProxy(Vector3 from, out int enemyId, out Vector3 position)
        {
            enemyId = 0;
            position = default;
            float best = float.PositiveInfinity;
            foreach (KeyValuePair<int, Entry> pair in Entries)
            {
                Entry entry = pair.Value;
                if (entry.Dead || entry.Proxy == null) continue;
                float distance = (entry.Proxy.transform.position - from).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                enemyId = pair.Key;
                position = entry.Proxy.transform.position;
            }
            return enemyId > 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Clear(); }

        public static int AliveCount
        {
            get
            {
                int alive = 0;
                foreach (KeyValuePair<int, Entry> pair in Entries) if (!pair.Value.Dead) alive++;
                return alive;
            }
        }

        public static void Clear()
        {
            foreach (KeyValuePair<int, Entry> pair in Entries)
                DestroyProxy(pair.Value.Proxy);
            Entries.Clear();
            RetiredEnemies.Clear(); RetiredFloors.Clear();
            _poses = 0;
        }

        private static void DestroyProxy(NetEnemyProxy proxy)
        {
            if (proxy == null) return;
            proxy.gameObject.SetActive(false);
            if (Application.isPlaying) Object.Destroy(proxy.gameObject); else Object.DestroyImmediate(proxy.gameObject);
        }

        private static bool IsRetiredPosition(Vector3 position)
        {
            foreach (var bounds in RetiredFloors)
                if (bounds.Contains(new Vector2(position.x, position.z))) return true;
            return false;
        }

        private static void RetireEnemy(int id)
        {
            RetiredEnemies.Add(id);
            if (!Entries.TryGetValue(id, out var entry)) return;
            DestroyProxy(entry.Proxy); Entries.Remove(id);
        }

        public static void RetireFloor(Rect bounds)
        {
            if (RetiredFloors.Contains(bounds)) return;
            RetiredFloors.Add(bounds);
            var retired = new List<int>();
            foreach (var pair in Entries)
                if (pair.Value.HasPosition && IsRetiredPosition(pair.Value.LastPosition)) retired.Add(pair.Key);
            foreach (int id in retired) RetireEnemy(id);
        }

        private static Entry Get(int id)
        {
            if (!Entries.TryGetValue(id, out Entry entry))
            {
                entry = new Entry();
                Entries[id] = entry;
            }

            return entry;
        }

        public static void OnPose(in EnemyPoseWire pose)
        {
            if (!pose.IsValid || RetiredEnemies.Contains(pose.Enemy)) return;
            Vector3 where = new Vector3(pose.X, pose.Y, pose.Z);
            if (IsRetiredPosition(where)) { RetireEnemy(pose.Enemy); return; }
            Entry entry = Get(pose.Enemy);
            entry.HasPosition = true; entry.LastPosition = where;
            if (entry.Dead) return;
            _poses++;

            if (entry.Proxy == null)
            {
                entry.Proxy = CreateProxy(pose.Enemy, entry.VisualKind, entry.PendingHits);
                entry.Proxy.Snap(where, pose.Yaw);
                if (entry.HasPresentation)
                    entry.Proxy.ApplyPresentation(in entry.Presentation, true);
            }
            else
            {
                entry.Proxy.SetTarget(where, pose.Yaw);
            }
        }

        public static void OnVitals(in EnemyVitalsWire vitals)
        {
            if (RetiredEnemies.Contains(vitals.Enemy)) return;
            Entry entry = Get(vitals.Enemy);
            bool changed = !entry.HasVitals || entry.Dead != vitals.Dead || !Mathf.Approximately(entry.Health, vitals.Health) ||
                           !Mathf.Approximately(entry.MaxHealth, vitals.MaxHealth);
            entry.HasVitals = true;
            entry.Health = vitals.Health;
            entry.MaxHealth = vitals.MaxHealth;
            if (vitals.Dead && !entry.Dead && entry.Proxy != null) entry.Proxy.SetDead();
            entry.Dead = vitals.Dead;

            if (changed)
            {
                Debug.Log(NetTuning.LogPrefix + "[client] enemy-view id=" + vitals.Enemy + " health=" + F(vitals.Health) +
                          " max=" + F(vitals.MaxHealth) + " dead=" + vitals.Dead);
            }
        }

        public static void OnPresentation(in EnemyPresentationWire state)
        {
            if (!state.IsValid || RetiredEnemies.Contains(state.Enemy)) return;
            Entry entry = Get(state.Enemy);
            byte oldKind = entry.VisualKind;
            bool hadPresentation = entry.HasPresentation;
            entry.PendingHits.Observe(state.HitSequence, state.IsDead);
            entry.VisualKind = state.VisualKind;
            entry.HasPresentation = true;
            entry.Presentation = state;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.Log(NetTuning.LogPrefix + "[client] enemy-presentation id=" + state.Enemy + " kind=" + state.VisualKindName +
                      " windingUp=" + state.IsWindingUp + " swings=" + state.SwingsBegun + " hits=" + state.HitSequence + " dead=" + state.IsDead);
#endif
            if (entry.Proxy != null)
            {
                entry.Proxy.SetIdentity(state.Enemy, state.VisualKind);
                if (!hadPresentation || oldKind != state.VisualKind) entry.Proxy.SetVisual(LoadVisual(state.VisualKind));
                entry.Proxy.ApplyPresentation(in state, !hadPresentation);
            }
            entry.Dead |= state.IsDead;
        }

        /// <summary>Called from the owner's NetOwnerCombatView.Update: at most one summary line every 2 s while enemies are known.</summary>
        public static void TickSummary(float unscaledNow)
        {
            if (Entries.Count == 0 || unscaledNow < _nextSummary) return;
            _nextSummary = unscaledNow + 2f;
            int alive = AliveCount;
            Debug.Log(NetTuning.LogPrefix + "[client] enemy-view summary total=" + Entries.Count + " alive=" + alive + " dead=" + (Entries.Count - alive) + " poses=" + _poses);
        }

        private static string F(float value) { return value.ToString("F1", CultureInfo.InvariantCulture); }

        /// <summary>The authored visual a proxy of <paramref name="visualKind"/> wears (an unknown kind falls back to the Minion).</summary>
        public static GameObject LoadVisual(byte visualKind)
        {
            string name = EnemyPresentationWire.NameOfVisual(visualKind <= EnemyPresentationWire.MaxVisualKind ? visualKind : (byte)0);
            return Resources.Load<GameObject>(VisualResourcePath + name);
        }

        private static NetEnemyProxy CreateProxy(int enemyId, byte visualKind, EnemyHitPresentationQueue pendingHits)
        {
            GameObject root = new GameObject("NetEnemyProxy_" + enemyId);
            NetEnemyProxy proxy = root.AddComponent<NetEnemyProxy>();
            proxy.SetIdentity(enemyId, visualKind);
            proxy.SetPendingHitQueue(pendingHits);
            proxy.SetVisual(LoadVisual(visualKind));
            return proxy;
        }
    }

    /// <summary>Client-only enemy view. Eases to server snapshots and drives locomotion from their positional deltas.</summary>
    public sealed class NetEnemyProxy : MonoBehaviour, View.ISliceMonster
    {
        // ECS supplies the already interpolated feet, pose clock and velocity. Do not start
        // NGO, register in Entries or run the proxy's second transform/smoothing loop.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterMonsterView() => View.SlicePresentation.CreateMonster = CreateMonster;

        private static GameObject CreateMonster(Mob kind)
        {
            byte visual = kind switch
            {
                Mob.Archer => EnemyPresentationWire.ArcherKind,
                Mob.Mage => EnemyPresentationWire.EmberKeeperKind,
                Mob.Widow => EnemyPresentationWire.TempleWidowKind,
                Mob.Axeman => EnemyPresentationWire.SkeletonAxemanKind,
                Mob.Bell => EnemyPresentationWire.BellKeeperKind,
                Mob.Knight => EnemyPresentationWire.OathbrokenKnightKind,
                _ => throw new System.ArgumentOutOfRangeException(nameof(kind))
            };
            var prefab = NetEnemyViews.LoadVisual(visual);
            if (!prefab) throw new System.InvalidOperationException("Missing visual for "+kind);
            var root = new GameObject(prefab.name);
            var proxy = root.AddComponent<NetEnemyProxy>();
            proxy.enabled = false;
            proxy._visualKind = visual;
            proxy.SetVisual(prefab);
            root.transform.GetChild(0).localPosition = Vector3.zero;
            foreach (var collider in root.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            return root;
        }

        void View.ISliceMonster.Present(in Components.AttackChoice attack, Tick tick, in Components.Health health,
            Vector3 velocity, bool fresh, in Components.EnemyProfile profile)
        {
            if (_dead || !_animator) return;
            bool dead = health.Value <= 0;
            uint hit = health.Hurt.IsValid ? health.Hurt.TickIndexForValidTick : 0;
            if (fresh) _pendingHits.Reset(hit);
            _pendingHits.Observe(hit,dead);
            var state = new EnemyPresentationWire
            {
                Enemy = 1, Version = EnemyPresentationWire.CurrentVersion, VisualKind = _visualKind,
                HitSequence = hit, SampleTime = Time.unscaledTimeAsDouble
            };
            const float hz = Components.SliceRoom.Hz;
            if (dead) state.Flags = EnemyPresentationWire.DeadFlag;
            else if (attack.Dormant) state.Flags = EnemyPresentationWire.DormantFlag;
            else if (attack.Wake > 0)
            {
                state.Flags = EnemyPresentationWire.WakingFlag;
                state.WakeElapsed = attack.Wake/hz;
            }
            else if (attack.Alarmed) state.Flags = EnemyPresentationWire.AlarmFlag;
            else if (attack.Swing.IsValid)
            {
                state.AttackVariant = (byte)attack.Variant;
                int elapsed = tick.TicksSince(attack.Swing);
                int active = elapsed-attack.Anticipation;
                int recovery = active-attack.Active;
                if (elapsed >= 0 && recovery < attack.Recovery)
                {
                    if (active < 0) state.Flags = EnemyPresentationWire.WindingUpFlag;
                    state.AttackPhase = (byte)(active < 0 ? 1 : recovery < 0 ? 2 : 3);
                    state.PhaseElapsed = (active < 0 ? elapsed : recovery < 0 ? active : recovery)/hz;
                    state.PhaseDuration = (active < 0 ? attack.Anticipation : recovery < 0 ? attack.Active : attack.Recovery)/hz;
                    if (attack.Recoil.IsValid && recovery >= 0)
                    {
                        state.AttackPhase = 4;
                        if (profile.Kit.IsCreated)
                        {
                            ref var step = ref profile.Kit.Value.Steps[attack.Variant];
                            state.RecoilStart = Mathf.Lerp(step.ClipWindow.x,step.ClipWindow.y,
                                attack.Active/(float)Mathf.Max(1,step.ActiveEnd-step.Windup));
                        }
                    }
                }
            }
            if (!fresh && IsArcherVisual && state.AttackPhase == 2 && _attackPhase.Phase != 2)
                Feedback.WorldAudio.PlayAttached(Feedback.WorldSound.Bow,transform,Vector3.up,.8f);
            ShowWarning(attack,tick,state.AttackPhase,profile,fresh);
            ApplyPresentation(state,fresh);
            if (_knight || dead || _dormant || _waking) return;
            EnemyDormantPose.BlendShieldArm(_animator,true,Time.deltaTime);
            velocity.y = 0;
            _visualVelocity = velocity;
            _visualSpeed = velocity.magnitude;
            _animator.SetFloat(SpeedHash,_visualSpeed < SpeedParameterCutoff ? 0f : _visualSpeed);
            ApplyGait();
        }

        private Combat.AttackTelegraphVisual _warning;
        private Tick _preview;
        private Vector3[] _bases, _tips;
        private float _done, _room;
        private Vector3 _previewOrigin;
        private bool _ribbon;

        private void ShowWarning(in Components.AttackChoice attack,Tick tick,byte phase,
            in Components.EnemyProfile profile,bool fresh)
        {
            if (!profile.Kit.IsCreated || (phase != 1 && phase != 2) || IsKeeperVisual ||
                (IsArcherVisual && phase != 1))
            {
                if (_warning && _warning.gameObject.activeSelf) _warning.HideSamples();
                _preview = default;
                return;
            }
            if (!_warning)
            {
                var tint = profile.Stats.Tint;
                float half = IsArcherVisual ? EnemyAgent.ArcherStripHalfAngle : 60;
                _warning = Combat.AttackTelegraphVisual.Create(transform,-half,half,new Color(tint.x,tint.y,tint.z,tint.w));
            }
            Vector3 direction = attack.Direction;
            if (direction.sqrMagnitude < .01f) direction = transform.forward;
            int age = tick.TicksSince(attack.Swing);
            float progress = Mathf.Clamp01(age/(float)Mathf.Max(1,profile.Stats.Windup));
            if (IsArcherVisual)
            {
                _warning.SetState(true,progress,direction,Mathf.Clamp(attack.AimDistance,1,40),false);
                return;
            }
            ref var step = ref profile.Kit.Value.Steps[attack.Variant];
            int samples = step.Warning.Length;
            if (samples == 0) return;
            float done = step.Travel.Length > 0 ? step.Travel[Mathf.Clamp(age,0,step.Travel.Length-1)] : 0;
            float room = step.PassThrough ? step.TravelLength : Mathf.Clamp(attack.AimDistance-step.TravelStop,0,step.TravelLength);
            Vector3 eye = transform.position+Vector3.up*profile.Kit.Value.Eye;
            bool same = !fresh && _preview == attack.Swing && _ribbon == EnemyAgent.DrawAttackLine;
            if (!same || Mathf.Abs(_done-done) >= .01f || Mathf.Abs(_room-room) >= .01f ||
                (_previewOrigin-eye).sqrMagnitude >= .0001f)
            {
                if (_bases == null || _bases.Length < samples)
                {
                    _bases = new Vector3[samples];
                    _tips = new Vector3[samples];
                }
                for (int i = 0; i < samples; i++)
                {
                    var mark = step.Warning[i];
                    Vector3 delta = Vector3.forward*Mathf.Clamp(mark.Travel-done,0,room);
                    _bases[i] = (Vector3)mark.A+delta;
                    _tips[i] = (Vector3)mark.B+delta;
                }
                _previewOrigin = eye;
                _done = done;
                _room = room;
                _preview = attack.Swing;
                _ribbon = EnemyAgent.DrawAttackLine;
                _warning.ProjectSamples(_bases,_tips,65,samples/65,step.Radius,eye,Quaternion.LookRotation(direction),_ribbon,same);
            }
            _warning.SetState(true,progress,direction,1f,false);
        }

        GameObject View.ISliceMonster.CreateProjectile()
        {
            if (!IsKeeperVisual) return Combat.ProjectileVisual.CreateModel(null,.8f);
            var weapon = Resources.Load<WeaponData>("Emberdelve/NetWeapons/Weapon_EmberKeeperFireball");
            return Object.Instantiate(weapon.projectilePrefab);
        }

        void View.ISliceMonster.EndProjectile(GameObject model, in Components.AttackChoice attack)
        {
            if (attack.Burst.IsValid && model.TryGetComponent<Combat.IProjectileBurst>(out var burst))
            {
                model.transform.SetParent(null,true);
                burst.Burst(attack.Contact,attack.OnBody);
            }
            else Object.Destroy(model);
        }

        private const float Ease = 10f;
        private const float SpeedParameterCutoff = 0.1f;
        private const float StaleSnapshotSeconds = 0.75f;
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int HitHash = Animator.StringToHash("Hit");
        private static readonly int DeadHash = Animator.StringToHash("Dead");
        private static readonly int AttackStateHash = Animator.StringToHash("Attack");
        private static readonly int OverheadStateHash = Animator.StringToHash("Overhead");
        private static readonly int HitStateHash = Animator.StringToHash("Hit");
        private static readonly int DeathStateHash = Animator.StringToHash("Death");
        private Vector3 _target;
        private float _yaw;
        private Animator _animator;
        private AnimatorControllerParameter[] _parameters;
        private Vector3 _previousSnapshotPosition;
        private float _previousSnapshotTime;
        private float _snapshotSpeed;
        private Vector3 _snapshotVelocity, _visualVelocity;
        private float _bodyTurn;
        private LocomotionStrides _strides;
        private bool _hasLocoScale;
        private static readonly int LocoScaleHash = Animator.StringToHash(LocomotionGait.ScaleParameter);
        private float _visualSpeed;
        // Rebound once during CreateProxy so Entry can retain presentation edges received before the first pose.
        private EnemyHitPresentationQueue _pendingHits = new EnemyHitPresentationQueue();
        private bool _wasWindingUp;
        private bool _dead;
        private float _deathAt;
        private float _deathDuration = 2.5f;
        private EnemyAttackPhase _attackPhase;
        private double _phaseSampleTime;
        private float _phaseReceivedAt;
        private bool _phaseDriven;
        private bool _restDriven, _dormant, _waking;
        private float _wakeElapsed;
        private int _enemyId;
        private byte _visualKind;
        private int _attackVariant;
        private int _overheadHash;
        private int _lastAnimatorStateHash;
        private EnemyBowRig _bowRig;
        // The Oathbroken Knight animates itself (OathbrokenKnightVisual: Mixamo clips, its own controller without parameters); the proxy only
        // hands it the server's state each frame. Its tabard cloth rides on the visual untouched.
        private OathbrokenKnightVisual _knight;
        private bool _presented;
        private uint _hitSequence;
        private bool IsArcherVisual => _visualKind == EnemyPresentationWire.ArcherKind;
        private bool IsKeeperVisual => _visualKind == EnemyPresentationWire.EmberKeeperKind;
        private bool IsWidowVisual => _visualKind == EnemyPresentationWire.TempleWidowKind;
        private bool IsAxemanVisual => _visualKind == EnemyPresentationWire.SkeletonAxemanKind;
        /// <summary>The axeman's attack clip playing on after its recovery (the way back to ready), as on the server's visual driver.</summary>
        private bool _axemanTail;

        // The Ember Keeper's throws (Enemy_EmberKeeper: castReleaseFraction / castUnderhandReleaseFraction), by wire variant 0 / 1.
        private const float KeeperOverhandRelease = 0.58064514f;
        private const float KeeperUnderhandRelease = 0.617647f;
        private const string KeeperUnderhandState = "AttackUnderhand";
        private const string WidowSpinState = "Spin";
        private static SwingPatternData _widowSpin;

        // The widow's spinning leap clip timeline (Pattern_WidowSpin), mirrored: the client has no pattern assets.
        private static SwingPatternData WidowSpin
        {
            get
            {
                if (_widowSpin == null)
                {
                    _widowSpin = ScriptableObject.CreateInstance<SwingPatternData>();
                    _widowSpin.hideFlags = HideFlags.HideAndDontSave;
                    _widowSpin.enemyClipWindows = new Vector4(.26f, .40f, .65f, 1f);
                    _widowSpin.enemyChopLeadSeconds = .28f;
                    _widowSpin.enemyStateName = WidowSpinState;
                    _widowSpin.enemyClipSeconds = 2f;
                }
                return _widowSpin;
            }
        }
        private static readonly int AlarmedHash = Animator.StringToHash(BellRingerAudio.AlarmedParameter);

        public void SetIdentity(int enemyId, byte visualKind)
        {
            _enemyId = enemyId;
            if (GetComponent<Emberdelve.Feedback.WorldFootsteps>() == null)
                gameObject.AddComponent<Emberdelve.Feedback.WorldFootsteps>().Audible = false;
            _visualKind = visualKind;
        }

        public void SetPendingHitQueue(EnemyHitPresentationQueue pendingHits)
        {
            _pendingHits = pendingHits ?? new EnemyHitPresentationQueue();
        }

        public void SetVisualAnimator(Animator animator)
        {
            _animator = animator;
            _parameters = animator && animator.runtimeAnimatorController ? animator.parameters : null;
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                // Keep the state probe deterministic in development builds even outside the camera frustum.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
#endif
            }
        }

        public void SetVisual(GameObject prefab)
        {
            bool wasDead = _dead;
            for (int i = transform.childCount - 1; i >= 0; i--) Object.Destroy(transform.GetChild(i).gameObject);
            _animator = null;
            _knight = null;
            _dead = false;
            if (prefab == null)
            {
                GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.name = "CapsuleFallback";
                capsule.transform.SetParent(transform, false);
                Collider collider = capsule.GetComponent<Collider>();
                if (collider != null) Object.Destroy(collider);
                if (wasDead) SetDead();
                return;
            }
            GameObject visual = Object.Instantiate(prefab, transform, false);
            visual.name = "SkeletonVisual";
            visual.transform.localPosition = Vector3.down * (_visualKind == EnemyPresentationWire.CinderWardenKind
                ? EnemyData.CinderWardenCenterHeight : 1.15f);
            EnemyVisualDriver driver = visual.GetComponent<EnemyVisualDriver>();
            if (driver != null) Object.Destroy(driver);
            Transform blood = visual.transform.Find("BloodHit");
            if (blood != null) Object.Destroy(blood.gameObject);
            SetVisualAnimator(visual.GetComponentInChildren<Animator>());
            _bowRig = visual.GetComponent<EnemyBowRig>();
            _knight = _visualKind == EnemyPresentationWire.OathbrokenKnightKind ? visual.GetComponentInChildren<OathbrokenKnightVisual>(true) : null;
            if (_knight != null) _knight.BindProxy(transform);
            _strides = visual.GetComponent<LocomotionStrides>();
            _hasLocoScale = false;
            if (_animator != null)
                foreach (AnimatorControllerParameter p in _animator.parameters)
                    if (p.nameHash == LocoScaleHash && p.type == AnimatorControllerParameterType.Float) _hasLocoScale = true;
            if (wasDead) SetDead();
        }

        public void ApplyPresentation(in EnemyPresentationWire state, bool initial = false)
        {
            if (!state.IsValid || _animator == null) return;
            var footsteps = GetComponent<Emberdelve.Feedback.WorldFootsteps>();
            if (footsteps != null) footsteps.Audible = !state.IsDead && !state.IsDormant && !state.IsWaking;
            // An archer's release is heard from its arrow's shot event (NetCombatFx.OnShot); the proxy only voices melee swings.
            if (!initial && !state.IsDead && state.AttackPhase == 2 && _attackPhase.Phase != 2 && !IsArcherVisual && !IsKeeperVisual)
                Emberdelve.Feedback.WorldAudio.PlayAttached(Emberdelve.Feedback.WorldSound.Swing, transform, Vector3.up, .8f);
            // The keeper's charge cue runs from the start of its windup and ends in the throw (as EnemyVisualDriver does offline).
            if (!initial && !state.IsDead && IsKeeperVisual && state.AttackPhase == 1 && _attackPhase.Phase != 1)
                Emberdelve.Feedback.WorldAudio.PlayAttached(Emberdelve.Feedback.WorldSound.FireballCharge, transform, Vector3.up * 1.5f, .9f);
            bool starting = state.AttackPhase != 0 && (_attackPhase.Phase == 0 || initial);
            _attackPhase = new EnemyAttackPhase(state.AttackPhase, state.PhaseElapsed, state.PhaseDuration, state.RecoilStart);
            _attackVariant = state.AttackVariant;
            _phaseSampleTime = state.SampleTime;
            _phaseReceivedAt = Time.unscaledTime;
            _wasWindingUp = state.IsWindingUp;
            _dormant = state.IsDormant;
            _waking = state.IsWaking;
            _wakeElapsed = state.WakeElapsed;
            _hitSequence = state.HitSequence;
            _presented = true;
            if (HasParameter(AlarmedHash, AnimatorControllerParameterType.Bool)) _animator.SetBool(AlarmedHash, state.IsAlarmed && !state.IsDead);
            if (state.IsDead) { SetDead(); return; }
            if (_knight != null)
            {
                if (starting) LogAction("Attack");
                ApplyAttackClock();
                return;
            }
            if (_dormant || _waking) { LogAction(_dormant ? "Dormant" : "Wake"); ApplyRestClock(); return; }
            ApplyRestClock();
            if (starting) LogAction("Attack");
            ApplyAttackClock();
            TryPlayPendingHit(_wasWindingUp, starting);
        }

        private void TryPlayPendingHit(bool winding, bool swingJustStarted)
        {
            if (_dormant || _waking) return;
            if (!HasParameter(HitHash, AnimatorControllerParameterType.Trigger)) return;
            if (!_pendingHits.TryConsume(_dead, winding, swingJustStarted, _attackPhase.Phase != 0)) return;
            _animator.SetTrigger(HitHash);
            LogAction("Hit");
        }

        private bool ApplyRestClock()
        {
            if (_knight != null) return false; // the knight's own visual poses its wake and its idle
            float age = NetworkManager.Singleton != null
                ? (float)System.Math.Max(0d, NetworkManager.Singleton.ServerTime.Time - _phaseSampleTime)
                : Time.unscaledTime - _phaseReceivedAt;
            return EnemyDormantPose.Apply(_animator, _dormant, _waking, _wakeElapsed + age, ref _restDriven);
        }

        private void PushKnightState()
        {
            if (_knight == null || !_presented || _dead) return;
            float age = NetworkManager.Singleton != null
                ? (float)System.Math.Max(0d, NetworkManager.Singleton.ServerTime.Time - _phaseSampleTime)
                : Time.unscaledTime - _phaseReceivedAt;
            // Extrapolate within the current phase only (OathbrokenKnightVisual.AttackTime clamps it to the phase).
            var aged = new EnemyAttackPhase(_attackPhase.Phase, _attackPhase.Elapsed + (_attackPhase.Phase != 0 ? age : 0f), _attackPhase.Duration, _attackPhase.RecoilStart);
            _knight.SetProxyState(_waking, _wakeElapsed + age, aged, _attackVariant, _hitSequence);
        }

        private void ApplyAttackClock()
        {
            if (_knight != null) { PushKnightState(); return; }
            if (_animator == null || _dead || _dormant || _waking) return;
            if (_attackPhase.Phase != 0)
            {
                _axemanTail = false;
                float age = NetworkManager.Singleton != null
                    ? (float)System.Math.Max(0d, NetworkManager.Singleton.ServerTime.Time - _phaseSampleTime)
                    : Time.unscaledTime - _phaseReceivedAt;
                _phaseDriven = true;
                if (HasParameter(AttackHash, AnimatorControllerParameterType.Trigger)) _animator.ResetTrigger(AttackHash);
                if (HasParameter(HitHash, AnimatorControllerParameterType.Trigger)) _animator.ResetTrigger(HitHash);
                _animator.SetFloat(AttackSpeedHash, 0f);
                // Extrapolate within this phase only. Never predict damage/recovery before the authority announces it.
                if (IsArcherVisual)
                {
                    // The bow clip: draw held through the windup, release, lower; the bow rig follows the same clock.
                    float bowTime = _attackPhase.ArcherNormalizedTime(age);
                    _animator.Play(EnemyAttackPhase.DiagonalState, 0, bowTime);
                    if (_bowRig != null)
                    {
                        _bowRig.SetRaise(EnemyAttackPhase.ArcherBowRaise(bowTime));
                        _bowRig.SetDraw(_attackPhase.Phase == 1 ? EnemyAttackPhase.ArcherBowDraw(bowTime) : 0f);
                    }
                    return;
                }
                if (IsKeeperVisual)
                {
                    // A caster's throw: overhand or underhand, each its own state, the clip played to the release at its own pace.
                    bool underhand = _attackVariant == 1 && _animator.HasState(0, Animator.StringToHash(KeeperUnderhandState));
                    var aged = new EnemyAttackPhase(_attackPhase.Phase, _attackPhase.Elapsed + age, _attackPhase.Duration, _attackPhase.RecoilStart);
                    _animator.Play(underhand ? KeeperUnderhandState : EnemyAttackPhase.DiagonalState, 0,
                        aged.CasterNormalizedTime(underhand ? KeeperUnderhandRelease : KeeperOverhandRelease));
                    return;
                }
                if (IsWidowVisual)
                {
                    // Hook (0) on the shared sword timeline, leap (1) on the overhead timeline, spin (2) on its own clip windows.
                    if (_attackVariant == 2 && _animator.HasState(0, Animator.StringToHash(WidowSpinState)))
                    {
                        _animator.Play(WidowSpinState, 0, _attackPhase.NormalizedTime(WidowSpin, 2, age));
                        return;
                    }
                    int widowVariant = _attackVariant == 1 && HasOverheadState() ? EnemyAttackPhase.OverheadVariant : 0;
                    _animator.Play(EnemyAttackPhase.StateName(widowVariant), 0, _attackPhase.NormalizedTime(age, false, widowVariant));
                    return;
                }
                if (IsAxemanVisual)
                {
                    // Each of the axeman's attacks plays its own clip on its own windows (SkeletonAxemanTimeline, mirrored from its patterns).
                    SwingPatternData own = SkeletonAxemanTimeline.Pattern(_attackVariant);
                    if (own != null && _animator.HasState(0, Animator.StringToHash(own.enemyStateName)))
                    {
                        _animator.Play(own.enemyStateName, 0, _attackPhase.NormalizedTime(own, _attackVariant, age));
                        return;
                    }
                }
                bool club = _visualKind == EnemyPresentationWire.CinderWardenKind;
                int variant = !club && _attackVariant == EnemyAttackPhase.OverheadVariant && HasOverheadState() ? EnemyAttackPhase.OverheadVariant : 0;
                _animator.Play(EnemyAttackPhase.StateName(variant), 0, _attackPhase.NormalizedTime(age, club, variant));
            }
            else if (_phaseDriven && IsAxemanVisual)
            {
                // the attack state plays on at clip speed; its exit transition hands it to Idle at the clip's end (EnemyVisualDriver)
                _phaseDriven = false;
                _axemanTail = true;
                _animator.SetFloat(AttackSpeedHash, 1f);
            }
            else if (_axemanTail)
            {
                AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
                bool inAttack = !_animator.IsInTransition(0) && !state.IsName("Idle") && !state.IsName("Walk") && !state.IsName("Run");
                if (!inAttack) _axemanTail = false;
                else if (_visualSpeed > EnemyVisualDriver.TailBreakSpeed)
                {
                    _axemanTail = false;
                    _animator.CrossFadeInFixedTime("Idle", EnemyVisualDriver.TailBreakBlend);
                }
            }
            else if (_phaseDriven)
            {
                _phaseDriven = false;
                _animator.SetFloat(AttackSpeedHash, 1f);
                _animator.CrossFadeInFixedTime("Idle", 0.08f);
                if (_bowRig != null) { _bowRig.SetRaise(0f); _bowRig.SetDraw(0f); }
            }
        }

        private bool HasOverheadState()
        {
            if (_overheadHash == 0) _overheadHash = Animator.StringToHash(EnemyAttackPhase.OverheadState);
            return _animator != null && _animator.HasState(0, _overheadHash);
        }

        public void SetDead()
        {
            if (_dead) return;
            _dead = true;
            var footsteps = GetComponent<Emberdelve.Feedback.WorldFootsteps>();
            if (footsteps != null) footsteps.Audible = false;
            EnemyDormantPose.FinishDead(_animator, ref _restDriven);
            _dormant = _waking = false;
            _pendingHits.Discard();
            _deathAt = Time.unscaledTime;
            if (_knight != null) _knight.SetProxyDead();
            if (_animator != null)
            {
                SkeletonBreak.Arm(_animator);
                if (_knight == null && HasParameter(AttackHash, AnimatorControllerParameterType.Trigger)) _animator.ResetTrigger(AttackHash);
                if (HasParameter(HitHash, AnimatorControllerParameterType.Trigger)) _animator.ResetTrigger(HitHash);
                if (_knight == null) _animator.SetFloat(SpeedHash, 0f);
                if (_knight == null && HasParameter(DeadHash, AnimatorControllerParameterType.Bool))
                {
                    _animator.SetBool(DeadHash, true);
                    LogAction("Death");
                }
                RuntimeAnimatorController controller = _animator.runtimeAnimatorController;
                if (controller != null)
                    foreach (AnimationClip clip in controller.animationClips)
                        if (clip != null && (clip.name.IndexOf("Death", System.StringComparison.OrdinalIgnoreCase) >= 0 || clip.name.IndexOf("Dead", System.StringComparison.OrdinalIgnoreCase) >= 0))
                        { _deathDuration = Mathf.Clamp(clip.length, 0.5f, 10f); break; }
            }
        }

        private void LogAction(string action)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Only remote NGO proxies have a network enemy id. The ECS presenter
            // samples the pose every frame, including long periods of dormancy.
            if (!enabled) return;
            string kind = EnemyPresentationWire.NameOfVisual(_visualKind);
            Debug.Log(NetTuning.LogPrefix + "[client] enemy-animation id=" + _enemyId + " action=" + action + " kind=" + kind);
#endif
        }

        private bool HasParameter(int hash, AnimatorControllerParameterType type)
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return false;
            var parameters = _parameters;
            if (parameters == null) return false;
            for (int i = 0; i < parameters.Length; i++)
                if (parameters[i].nameHash == hash && parameters[i].type == type) return true;
            return false;
        }

        public void Snap(Vector3 where, float yaw)
        {
            _target = where;
            _yaw = yaw;
            _previousSnapshotPosition = where;
            _previousSnapshotTime = Time.unscaledTime;
            _snapshotSpeed = 0f;
            _visualSpeed = 0f;
            _snapshotVelocity = _visualVelocity = Vector3.zero;
            transform.position = where;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        public void SetTarget(Vector3 where, float yaw)
        {
            float now = Time.unscaledTime;
            float elapsed = now - _previousSnapshotTime;
            Vector3 displacement = where - _previousSnapshotPosition;
            displacement.y = 0f;
            // Estimate locomotion from the authoritative position samples, not from eased render-frame motion.
            _snapshotSpeed = elapsed > 0.01f && elapsed <= 2f ? displacement.magnitude / elapsed : 0f;
            _snapshotVelocity = elapsed > 0.01f && elapsed <= 2f ? displacement / elapsed : Vector3.zero;
            _previousSnapshotPosition = where;
            _previousSnapshotTime = now;
            _target = where;
            _yaw = yaw;
        }

        private void Update()
        {
            float t = 1f - Mathf.Exp(-Ease * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, _target, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _yaw, 0f), t);
            EnemyDormantPose.BlendShieldArm(_animator, !_dead && !_dormant && !_waking, Time.deltaTime);
            if (_dead)
            {
                if (Time.unscaledTime - _deathAt >= _deathDuration + 0.25f) Object.Destroy(gameObject);
                return;
            }
            if (ApplyRestClock()) return;
            if (_animator != null && _knight == null)
            {
                float requestedSpeed = Time.unscaledTime - _previousSnapshotTime <= StaleSnapshotSeconds ? _snapshotSpeed : 0f;
                float blend = 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime);
                _visualSpeed = Mathf.Lerp(_visualSpeed, requestedSpeed, blend);
                _visualVelocity = Vector3.Lerp(_visualVelocity, requestedSpeed > 0f ? _snapshotVelocity : Vector3.zero, blend);
                _animator.SetFloat(SpeedHash, _visualSpeed < SpeedParameterCutoff ? 0f : _visualSpeed);
                ApplyGait();
            }
            ApplyAttackClock();
            TryPlayPendingHit(_wasWindingUp, false);
        }

        /// <summary>Speed-matched locomotion on the proxy, the same rule as the server's visual driver (LocomotionGait).</summary>
        private void ApplyGait()
        {
            bool running = _animator.GetCurrentAnimatorStateInfo(0).IsName("Run");
            LocomotionGait.Resolve(_visualVelocity, transform.forward, LocomotionStrides.StrideOf(_animator, _strides, running), 1f,
                out float rate, out float turn);
            if (_hasLocoScale) _animator.SetFloat(LocoScaleHash, rate);
            Transform visual = _animator.transform.parent != null && _animator.transform.parent != transform ? _animator.transform.parent : _animator.transform;
            float target = _attackPhase.Phase == 0 ? turn : 0f;
            _bodyTurn = Mathf.Lerp(_bodyTurn, target, 1f - Mathf.Exp(-Time.deltaTime / 0.15f));
            visual.localRotation = Quaternion.Euler(0f, _bodyTurn, 0f);
        }

        private void LateUpdate()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Animator evaluation happens between Update and LateUpdate. This proves the controller entered the actual state,
            // beyond merely accepting a SetTrigger/SetBool command; it does not claim that pixels were rendered or reviewed.
            if (_animator == null || _animator.runtimeAnimatorController == null || _animator.layerCount == 0 || _animator.IsInTransition(0)) return;
            AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
            int hash = state.shortNameHash;
            if (hash == _lastAnimatorStateHash) return;
            _lastAnimatorStateHash = hash;

            string name = IsKeeperVisual && hash == Animator.StringToHash(KeeperUnderhandState) ? KeeperUnderhandState :
                hash == AttackStateHash ? "Attack" : hash == OverheadStateHash ? "Overhead" : hash == HitStateHash ? "Hit" : hash == DeathStateHash ? "Death" : null;
            if (name == null && IsWidowVisual && hash == Animator.StringToHash(WidowSpinState)) name = WidowSpinState;
            if (name == null && IsAxemanVisual)
                foreach (string clip in SkeletonAxemanTimeline.States)
                    if (hash == Animator.StringToHash(clip)) { name = clip; break; }
            if (name == null) return;
            Debug.Log(NetTuning.LogPrefix + "[client] enemy-animation-state id=" + _enemyId + " state=" + name + " kind=" + VisualKindName() +
                      " normalized=" + state.normalizedTime.ToString("F2", CultureInfo.InvariantCulture));
#endif
        }

        private string VisualKindName() => EnemyPresentationWire.NameOfVisual(_visualKind);
    }
}
