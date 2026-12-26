using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Interaction;

namespace Emberdelve.AI
{
    /// <summary>
    /// Scene object for one monster. Owns identity (combat id), health and movement; all decisions
    /// come from EnemyBrain and all damage goes through the combat authority, exactly like the player.
    /// D1c4: its melee is the same authority-owned swept swing the player uses. The agent is the pose provider (eye at its
    /// attack origin, yaw frozen to the direction the brain committed at windup start, pitch 0); the brain's windup stays the
    /// telegraph and the swing begins when the brain asks for the attack.
    /// Movement is grid-steered (transform based) rather than CharacterController based, so the body
    /// and head hit colliders can stay plain colliders on child objects.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(HealthComponent))]
    public sealed class EnemyAgent : MonoBehaviour, ICombatEntity, IStatusTarget, IDamageOutgoingProvider, IActiveWeaponProvider, IHitShapeProvider, IAimPoseProvider,
        IGuardBreakDefender, IStaggerable
    {
        [Header("Data")]
        [SerializeField] private EnemyData data;
        [SerializeField] private NavGridData navGrid;
        [SerializeField] private GameConfig config;

        [Header("Wiring")]
        [Tooltip("RunDirector, assigned by the level builder. Used to drop loot on death.")]
        [SerializeField] private MonoBehaviour lootHost;
        [SerializeField] private Collider headCollider;
        [SerializeField] private Transform bodyTransform;

        [Header("Movement")]
        [SerializeField] private float groundHeight = 0f;
        [SerializeField] private float repathInterval = 0.55f;
        [SerializeField] private float waypointTolerance = 0.85f;

        private HealthComponent _health;
        private NavGridPathfinder _nav;
        private EnemyBrain _brain;
        private Animator _restAnimator;
        private Collider[] _standingColliders;
        private bool[] _standingColliderEnabled;
        private readonly List<HitShape> _restShapes = new List<HitShape>(8);
        private CapsuleCollider[] _restColliders;
        private Collider _restHead;
        private bool _restHitPose;
        private readonly List<Vector3> _path = new List<Vector3>(64);
        private readonly RaycastHit[] _doorMoveHits = new RaycastHit[16];
        private readonly Collider[] _doorOverlapHits = new Collider[8];
        private int _pathIndex;
        private float _repathTimer;
        private float _timeSinceDamage;
        private int _combatId;
        private Vector3 _lastPathRequest = new Vector3(float.MaxValue, 0f, float.MaxValue);
        private Vector3 _bodyHomePosition;
        private Quaternion _lookRotation;
        private AttackTelegraphVisual _telegraph;
        private Emberdelve.Player.SwingTrail _attackLine;
        private bool _attackLineShown, _ribbonEnabled;
        private Vector3 _lineEye;
        private Emberdelve.Player.SwingTrail _leftLine;
        private float _lineTravel, _lineRoom, _lineYaw;
        private SwingPatternData _linePattern;
        private StatusComponent _status;
        private float _whiffTimer;
        private float _enemyDoorCooldown;
        private string _dropKey;

        private const float AggressorMemorySeconds = 4f;
        private const float TargetSwitchFactor = 0.75f;
        private int _lastAggressorId;
        private float _aggressorUntil;
        private int _currentTargetId;

        // D1c4: the swept swing in flight. _latchedDirection is the committed direction snapshot taken when the swing began, so
        // a new windup (a short attackCooldown) can never turn a swing that is still running.
        private int _swingId;
        private bool _swingLatched;
        private bool _swingResolved;
        private Vector3 _latchedDirection;
        private SwingPhase _swingPhase;

        // Attack variant (index into the attack weapon's swing patterns). Chosen on the authority side when a windup starts, so the
        // telegraph shows the blow that will really come; frozen into _swingVariant when the swing begins.
        private int _pendingVariant;
        private int _swingVariant;
        private bool _wasWindingUp;
        private System.Random _variantRandom;
        private int _telegraphVariant;

        /// <summary>Height above the root of the swing's eye: the origin the attack has always been aimed from.</summary>
        public const float AttackEyeHeight = 1.2f;

        public EntityKind Kind => EntityKind.Enemy;
        public int CombatId => _combatId;
        public int TeamId => CombatTeams.MonsterTeam;
        // Only actors with these clips substitute the axe for the old claw or maul.
        internal bool HasAxeClips { get; set; }
        public bool UsesCinderClub => data != null && data.IsCinderWarden;
        public Vector3 CombatCenter => _restHitPose && _restShapes.Count > 1
            ? (_restShapes[1].A + _restShapes[1].B) * .5f
            : transform.position + Vector3.up * (UsesCinderClub ? EnemyData.CinderWardenCenterHeight : 1.15f);
        public Collider HeadCollider => _restHitPose ? _restHead : headCollider;
        public bool IsDormant => _brain != null && _brain.IsDormant;
        public bool IsWaking => _brain != null && _brain.IsWaking;

        private HitVolume[] _hitVolumes;

        /// <summary>
        /// D1a: this monster's hit volumes (head, torso, arms, legs, feet), sized from its body scale and created
        /// once. They are analytic shapes the swept melee reads; the Body/Head colliders stay as they were (ranged
        /// rays, movement blockers).
        /// </summary>
        public void CollectHitShapes(List<HitShape> shapes)
        {
            if (_hitVolumes == null) _hitVolumes = HitVolumeLayout.EnsureHumanoid(gameObject, data != null ? data.BodyScale : 1f);
            if (_restHitPose) { shapes.AddRange(_restShapes); return; }
            HitVolumeLayout.Collect(_hitVolumes, shapes);
        }

        // The visual is lying on the floor, so both ranged colliders and swept hit shapes must follow it.
        // Normal upright collision stays untouched and is restored after the rise.
        public void RefreshDormantHitPose(Animator posedAnimator)
        {
            if (IsDead) return; // the body's colliders were switched off at death and must stay off
            bool resting = (IsDormant || IsWaking) && !IsDead;
            if (!resting)
            {
                if (!_restHitPose) return;
                for (int i = 0; i < _standingColliders.Length; i++)
                    if (_standingColliders[i] != null) _standingColliders[i].enabled = _standingColliderEnabled[i];
                foreach (var collider in _restColliders) collider.enabled = false;
                _restHitPose = false;
                return;
            }
            if (posedAnimator == null || !posedAnimator.isHuman) return;
            _restAnimator = posedAnimator;
            _restShapes.Clear();
            float scale = data != null && data.isElite ? 1.25f : 1f;
            AddRestShape(HitLocation.Head, HumanBodyBones.Head, HumanBodyBones.Head, .20f * scale);
            AddRestShape(HitLocation.Body, HumanBodyBones.Hips, HumanBodyBones.Chest, .25f * scale);
            AddRestShape(HitLocation.Arms, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftHand, .11f * scale);
            AddRestShape(HitLocation.Arms, HumanBodyBones.RightUpperArm, HumanBodyBones.RightHand, .11f * scale);
            AddRestShape(HitLocation.Legs, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftFoot, .14f * scale);
            AddRestShape(HitLocation.Legs, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightFoot, .14f * scale);
            if (_restShapes.Count != 6) return;
            if (_restColliders == null)
            {
                _standingColliders = GetComponentsInChildren<Collider>();
                _standingColliderEnabled = new bool[_standingColliders.Length];
                for (int i=0;i<_standingColliders.Length;i++) _standingColliderEnabled[i]=_standingColliders[i].enabled;
                _restColliders = new CapsuleCollider[6];
                for (int i=0;i<6;i++)
                {
                    var go = new GameObject("RestingHit_"+i);
                    go.layer = headCollider != null ? headCollider.gameObject.layer : gameObject.layer;
                    go.transform.SetParent(transform, false);
                    _restColliders[i]=go.AddComponent<CapsuleCollider>();
                }
                _restHead=_restColliders[0];
            }
            foreach (var collider in _standingColliders) if(collider!=null) collider.enabled=false;
            for(int i=0;i<6;i++)
            {
                var shape=_restShapes[i]; var collider=_restColliders[i];
                collider.transform.position=(shape.A+shape.B)*.5f;
                var axis=shape.B-shape.A;
                collider.transform.rotation=axis.sqrMagnitude>.0001f ? Quaternion.FromToRotation(Vector3.up,axis.normalized) : Quaternion.identity;
                collider.radius=shape.Radius;
                collider.height=axis.magnitude+shape.Radius*2f;
                collider.enabled=true;
            }
            _restHitPose=true;
        }

        private void AddRestShape(HitLocation location, HumanBodyBones from, HumanBodyBones to, float radius)
        {
            Transform a=_restAnimator.GetBoneTransform(from), b=_restAnimator.GetBoneTransform(to);
            if(a!=null && b!=null) _restShapes.Add(new HitShape(location,a.position,b.position,radius));
        }

        /// <summary>
        /// An enemy attacks with its authored attack weapon and nothing else. While stunned it holds no weapon, which is how
        /// the authority learns that a stun cut a running swing short (it ends a swing whose weapon is no longer in hand).
        /// </summary>
        public WeaponData ActiveWeapon => data != null && !IsStunned && !IsDormant && !IsWaking ? data.attackWeapon : null;

        /// <summary>True while the brain is stunned (see <see cref="EnemyBrain.SetStunned"/>).</summary>
        public bool IsStunned => _brain != null && _brain.IsStunned;

        /// <summary>Stuns or releases this monster (the seam a stun source will use; nothing stuns an enemy yet).</summary>
        public void SetStunned(bool stunned) => _brain?.SetStunned(stunned);
        public bool IsDead => _health != null && _health.IsDead;
        public float CurrentHealth => _health != null ? _health.CurrentHealth : 0f;
        public float MaxHealth => _health != null ? _health.MaxHealth : 0f;
        public EnemyData Data => data;

        /// <summary>R7: combat id of the player this monster is currently targeting (0 = none). Read-only, for tools and tests.</summary>
        public int CurrentTargetCombatId => _currentTargetId;
        public EnemyBrain Brain => _brain;
        public HealthComponent Health => _health;

        /// <summary>True when the last committed swing warned a wedge the player was not inside, so nothing was submitted.</summary>
        public bool LastAttackWhiffed { get; private set; }
        public bool IsWindingUp => _brain != null && _brain.IsWindingUp;
        /// <summary>Authoritative, monotonically increasing count of accepted damage events, for remote flinch presentation.</summary>
        public uint DamageSequence { get; private set; }
        public float WindupSeconds => data != null ? Mathf.Clamp(data.attackWindup, 0f, 10f) : 0f;

        /// <summary>A bowman: its attack weapon is ranged, so it draws and looses arrows through the projectile authority instead of swinging.</summary>
        public bool IsArcher => data != null && data.IsArcher;

        /// <summary>A Bell Keeper: no attack; while it remembers a player it rings and rouses its module.</summary>
        public bool IsAlarmRinger => data != null && data.IsAlarmRinger;
        public bool IsRingingAlarm => IsAlarmRinger && !IsDead && _brain != null && _brain.IsRinging;
        /// <summary>Alarm calls made and monsters roused by them (diagnostics and gates).</summary>
        public int AlarmCalls { get; private set; }
        public int MonstersRoused { get; private set; }

        /// <summary>
        /// Which dungeon module a point lies in: the modular plan tiles the floor's navigation grid into 18 x 18-cell modules from its
        /// origin. Monsters on another floor (another grid) never share a module.
        /// </summary>
        public static bool SameModule(NavGridData grid, Vector3 a, NavGridData otherGrid, Vector3 b, int moduleCells = DungeonModuleCells)
        {
            if (grid == null || otherGrid != grid) return false;
            float sizeX = Mathf.Max(1, moduleCells) * Mathf.Max(0.01f, grid.cellSize);
            Vector3 da = a - grid.origin, db = b - grid.origin;
            return Mathf.FloorToInt(da.x / sizeX) == Mathf.FloorToInt(db.x / sizeX) && Mathf.FloorToInt(da.z / sizeX) == Mathf.FloorToInt(db.z / sizeX);
        }

        /// <summary>Cells along one side of a dungeon module (DungeonModulePlan.ModuleWidthCells).</summary>
        public const int DungeonModuleCells = 18;

        /// <summary>
        /// Cells along one side of the module this monster's alarm reaches. The raid plan uses 18; a map with other rooms
        /// (the crypt mini-map's 32 m modules) sets its own span when it raises the monster.
        /// </summary>
        public int AlarmModuleCells { get; set; } = DungeonModuleCells;

        /// <summary>Wakes every living monster in this monster's module and sends it at <paramref name="threat"/>. Returns how many were roused.</summary>
        public int RaiseAlarm(Vector3 threat)
        {
            int roused = 0;
            var all = CombatRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (!(all[i] is EnemyAgent other) || other == this || other.IsDead || other._brain == null) continue;
                if (!SameModule(navGrid, transform.position, other.navGrid, other.transform.position, AlarmModuleCells)) continue;
                other._brain.NotifyAlarm(threat, Time.time);
                roused++;
            }
            AlarmCalls++;
            MonstersRoused += roused;
            return roused;
        }

        /// <summary>Arrows this archer has loosed that the authority accepted.</summary>
        public int ArrowsLoosed { get; private set; }

        /// <summary>Why the last shot was refused (empty when it was accepted).</summary>
        public string LastShotRejectReason { get; private set; } = string.Empty;

        /// <summary>Half-width (degrees) of the archer's ground strip telegraph along the aim.</summary>
        public const float ArcherStripHalfAngle = 2.5f;

        // Archer state: where the draw is aimed (the target's chest at the end of the draw) and when the last arrow left the bow.
        private Vector3 _aimPoint;
        private bool _hasAimPoint;
        private float _shotAt = -100f;
        private int _drawTargetId;

        /// <summary>The widest angle (degrees) between where the archer faces and where it looses; beyond it the shot is refused.</summary>
        public const float ArcherMaxShotOffFacing = 40f;

        /// <summary>Accepted authority timing when swinging; authored first-step timing during the telegraph.</summary>
        public float AttackSwingSeconds
        {
            get
            {
                if (IsArcher) return EnemyAttackPhase.ArcherReleaseSeconds + RangedRecoverySeconds;
                if (_swingId != 0 && GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority) &&
                    authority.TryGetMeleeSwingStatus(_swingId, out MeleeSwingStatus status))
                    return status.Timing.Total;
                SwingPatternData pattern = AttackPattern;
                return pattern != null && data != null && data.attackWeapon != null
                    ? data.attackWeapon.ComboTiming(0, pattern).Total : 0f;
            }
        }

        public StatusComponent Status => _status;

        public EnemyAttackPhase AttackPresentation
        {
            get
            {
                if (IsDead) return default;
                if (IsArcher) return ArcherPresentation();
                float telegraph = Mathf.Max(0.05f, WindupSeconds);
                if (_swingId != 0 && GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority) &&
                    authority.TryGetMeleeSwingStatus(_swingId, out MeleeSwingStatus status) && !status.Finished)
                {
                    SwingTiming timing = status.Timing;
                    if (status.Phase == SwingPhase.Windup)
                        return new EnemyAttackPhase(1, telegraph + status.Elapsed, telegraph + timing.Windup);
                    if (status.Phase == SwingPhase.Active)
                        return new EnemyAttackPhase(2, status.Elapsed - timing.Windup, timing.Active);
                    return EnemyAttackPhase.Recovery(status, UsesCinderClub, AttackVariantIndex);
                }
                if (_brain != null && _brain.IsWindingUp)
                {
                    SwingPatternData pattern = AttackPattern;
                    float swingWindup = pattern != null && data.attackWeapon != null
                        ? data.attackWeapon.ComboTiming(0, pattern).Windup : 0f;
                    return new EnemyAttackPhase(1, telegraph - _brain.WindupRemaining, telegraph + swingWindup);
                }
                return default;
            }
        }

        /// <summary>The swing pattern this monster's attack weapon swings (its first pattern), or null for a weapon without one.</summary>
        public SwingPatternData AttackPattern => AttackPatternAt(AttackVariantIndex);

        /// <summary>The target is nearer than the pending attack may start from, or farther than its band's far edge: pick, at random,
        /// one of the attacks that may start at this distance (a band with no far edge, y &lt;= x, fits any distance beyond its near edge).
        /// False when none can (the pending one is then made anyway).</summary>
        private bool RepickForDistance(float distance)
        {
            WeaponData weapon = data != null ? data.attackWeapon : null;
            // The pending attack is the next one; a swing still recovering keeps its own variant (AttackVariantIndex), so the next may change.
            if (weapon == null || UsesCinderClub) return false;
            if (EnemyAttackChoice.Override >= 0) return false;   // a pinned attack stays pinned (test/gate seam), at any distance
            var fitting = new System.Collections.Generic.List<int>(3);
            foreach (int index in EnemyAttackChoice.UsableIndices(weapon))
            {
                SwingPatternData pattern = AttackPatternAt(index);
                if (pattern != null && pattern.enemyStartDistance.x <= distance && !BeyondBand(pattern, distance)) fitting.Add(index);
            }
            if (fitting.Count == 0) return false;
            if (_variantRandom == null) _variantRandom = new System.Random(unchecked(System.Environment.TickCount * 397 + _combatId * 7919));
            _pendingVariant = fitting[_variantRandom.Next(fitting.Count)];
            return true;
        }

        private Vector2 AttackStartBand()
        {
            var pattern = AttackPattern;
            if (pattern == null) return Vector2.zero;
            if (pattern.enemyStartDistance.y > 0) return pattern.enemyStartDistance;
            // Do not stop a short weapon at the old mannequin's engagement range.
            var path = WeaponContactPath.Find(data.attackWeapon, pattern, HasAxeClips);
            return path == null ? pattern.enemyStartDistance : new Vector2(0, Mathf.Min(data.attackRange, path.Forward + .1f));
        }

        private static bool BeyondBand(SwingPatternData pattern, float distance) =>
            pattern.enemyStartDistance.y > pattern.enemyStartDistance.x && distance > pattern.enemyStartDistance.y;

        /// <summary>Number of attacks this monster can choose between (the attack weapon's patterns; the Cinder Warden's club has one).</summary>
        public int AttackVariantCount
        {
            get
            {
                WeaponData weapon = data != null ? data.attackWeapon : null;
                if (weapon == null || weapon.swingPatterns == null || UsesCinderClub) return 1;
                return Mathf.Max(1, weapon.swingPatterns.Length);
            }
        }

        /// <summary>The attack of the swing in flight, else the one the current/next windup warns (0 = the original attack).</summary>
        public int AttackVariantIndex => _swingId != 0 ? _swingVariant : _pendingVariant;

        /// <summary>Pattern index <paramref name="index"/> of the attack weapon, or null when the weapon does not allow it.</summary>
        public SwingPatternData AttackPatternAt(int index)
        {
            WeaponData weapon = data != null ? data.attackWeapon : null;
            return weapon != null && weapon.TryResolveSwingPattern(0, index, out SwingPatternData pattern) ? pattern : null;
        }

        private void PickAttackVariant()
        {
            if (_variantRandom == null) _variantRandom = new System.Random(unchecked(System.Environment.TickCount * 397 + _combatId * 7919));
            _pendingVariant = UsesCinderClub ? 0 : EnemyAttackChoice.PickFor(data != null ? data.attackWeapon : null, _variantRandom);
        }

        /// <summary>Radius of the telegraph: the pattern's effective reach from the eye (the legacy reach number for a weapon without a pattern).</summary>
        public float TelegraphReach
        {
            get
            {
                SwingPatternData pattern = AttackPattern;
                if (pattern != null) return pattern.EffectiveReach(data.attackWeapon);
                float reach = data != null && data.attackWeapon != null ? data.attackWeapon.reach + data.attackWeapon.hitSphereRadius : 1f;
                return Mathf.Max(0.6f, Mathf.Max(reach, data != null ? data.attackRange : 1f));
            }
        }

        /// <summary>Half of the telegraph's angle: half the pattern's yaw range (half the authored cone for a weapon without a pattern).</summary>
        public float TelegraphHalfAngle
        {
            get
            {
                SwingPatternData pattern = AttackPattern;
                if (pattern == null) return Mathf.Clamp(data != null ? data.attackTelegraphCone : 120f, 40f, 200f) * 0.5f;
                GetTelegraphWedge(AttackVariantIndex, out float min, out float max);
                return (max - min) * 0.5f;
            }
        }

        /// <summary>Id of the most recent swing the authority accepted from this monster (0 = none yet).</summary>
        public int LastSwingId { get; private set; }

        /// <summary>Swings the authority has accepted from this monster.</summary>
        public int SwingsBegun { get; private set; }

        /// <summary>The swing's eye: the monster's attack origin (root + <see cref="AttackEyeHeight"/>).</summary>
        public Vector3 AttackOrigin => transform.position + Vector3.up * AttackEyeHeight;

        /// <summary>True while a swing of this monster is running on the authority (windup, active or recovery).</summary>
        public bool IsSwinging
        {
            get
            {
                PollSwing();
                return _swingId != 0;
            }
        }

        /// <summary>
        /// The authoritative aim pose of the swing (IAimPoseProvider): the eye at the attack origin, the yaw frozen to the direction
        /// committed at windup start (latched for the whole swing), pitch 0. The body's own turning never enters it.
        /// </summary>
        public bool TryGetAimPose(out Vector3 eye, out float yawDegrees, out float pitchDegrees)
        {
            eye = AttackOrigin;
            if (IsArcher && _hasAimPoint)
            {
                // The bow is aimed at the target's chest as seen at the end of the draw, pitched up for the arrow's drop.
                Vector3 toAim = _aimPoint - eye;
                yawDegrees = Mathf.Atan2(toAim.x, toAim.z) * Mathf.Rad2Deg;
                WeaponData bow = data.attackWeapon;
                // A caster lobs on its own launch angle (the speed is solved instead, see CastCharge); a bow takes the flattest arc.
                if (IsCaster && data.castLaunchAngle > 0f && bow != null && bow.projectileSpeedMin > 0f) pitchDegrees = -CastAngle(eye, bow);
                else TryBallisticPitch(eye, _aimPoint, bow != null ? bow.projectileSpeed : 30f, ArrowGravity(bow), out pitchDegrees);
                return true;
            }
            Vector3 direction = _swingLatched ? _latchedDirection : TelegraphDirection();
            yawDegrees = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            if (UsesCinderClub) yawDegrees = Mathf.DeltaAngle(0f, yawDegrees + EnemyAttackPhase.ClubAimYaw);
            pitchDegrees = 0f;
            return true;
        }

        /// <summary>Chase speed after whatever the authority has currently done to this monster, e.g. a Battle Cry slow.</summary>
        public float EffectiveChaseSpeed => data != null
            ? data.chaseSpeed * (_status != null ? _status.SpeedMultiplier : 1f)
            : 0f;

        /// <summary>Rebinds the grid before Start when the modular scene assembler installs this raid's nav layout.</summary>
        public void ConfigureNavigationGrid(NavGridData grid)
        {
            navGrid = grid;
            if (_nav != null) _nav = new NavGridPathfinder(navGrid);
        }

        /// <summary>Creates a fresh monster under its floor with all wiring assigned before Awake/Start.</summary>
        public static EnemyAgent CreateForFloor(EnemyData definition, NavGridData grid, GameConfig gameConfig,
            MonoBehaviour host, Transform parent, Vector3 position, GameObject visualPrefab, string objectName)
        {
            if (NetRole.IsClientOnly || definition == null || grid == null || !(host is IEnemyDropHost)
                || parent == null || visualPrefab == null) return null;
            var root = new GameObject(objectName);
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            int layer = LayerMask.NameToLayer(GameConfig.EnemyLayerName);
            if (layer >= 0) root.layer = layer;
            var agent = root.AddComponent<EnemyAgent>();
            agent.data = definition; agent.navGrid = grid; agent.config = gameConfig; agent.lootHost = host;
            agent.groundHeight = position.y;
            float scale = definition.BodyScale;
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false); body.layer = root.layer;
            body.transform.localPosition = Vector3.up * (.95f * scale);
            body.AddComponent<BoxCollider>().size = new Vector3(.78f, 1.45f, .58f) * scale;
            agent.bodyTransform = body.transform;
            var head = new GameObject("Head");
            head.transform.SetParent(root.transform, false); head.layer = root.layer;
            head.transform.localPosition = Vector3.up * (1.85f * scale);
            var headBox = head.AddComponent<BoxCollider>(); headBox.size = Vector3.one * (.44f * scale);
            agent.headCollider = headBox;
            var visual = Instantiate(visualPrefab, root.transform, false);
            visual.name = "Visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one * (definition.IsCinderWarden ? 1f : scale);
            root.SetActive(true);
            return agent;
        }

        private void Awake()
        {
            if (_health != null) return;
            _health = GetComponent<HealthComponent>();
            _status = StatusComponent.Ensure(gameObject);
            _combatId = CombatRegistry.AllocateId();
            CombatRegistry.Register(_combatId, this);
            _lookRotation = transform.rotation;
            _bodyHomePosition = bodyTransform != null ? bodyTransform.localPosition : Vector3.zero;
            if (data != null) _hitVolumes = HitVolumeLayout.EnsureHumanoid(gameObject, data.BodyScale);
        }

        private void Start()
        {
            if (!EnsureRuntimeInitialized())
            {
                Debug.LogError("[EnemyAgent] No EnemyData assigned; disabling.", this);
                enabled = false;
            }
        }

        private Vector3[] _passage;
        public void SetPassagePatrol(Vector3 approach, Vector3 beyond)
        {
            _passage = new[] { approach, beyond, approach, transform.position };
            _brain?.SetPatrol(_passage);
        }

        public bool IsRuntimeInitialized { get; private set; }
        public bool EnsureRuntimeInitialized()
        {
            if (IsRuntimeInitialized) return true;
            if (data == null || !gameObject.activeInHierarchy) return false;
            if (_health == null) Awake();

            _dropKey = AllocateDropKey(data.enemyId, transform.position);
            _health.Configure(Mathf.Max(1, data.maxHealth), 0f, 0f);
            _health.Died += HandleDeath;
            _health.Damaged += HandleDamaged;

            _nav = new NavGridPathfinder(navGrid);
            _brain = new EnemyBrain(data, _nav, transform.position, config != null ? config.levelMask : Physics.DefaultRaycastLayers,
                // Archers and the fire mage patrol their area instead of lying dormant (owner, 1 Dec 2026).
                startsDormant: !UsesCinderClub && !data.IsArcher);
            if (_passage != null) _brain.SetPatrol(_passage);
            _brain.AttackStartBand = AttackStartBand;
            _lookRotation = transform.rotation;

            // D1c4: the telegraph is the ground projection of the swing pattern (its yaw range at its effective reach). A weapon
            // without a pattern cannot attack any more (the arc-less claw path is closed for pose providers); warn once.
            if (!IsArcher && !IsAlarmRinger && AttackPatternAt(0) == null)
                Debug.LogWarning("[EnemyAgent] " + data.displayName + ": the attack weapon has no swing pattern, so this monster cannot attack.", this);
            if (!IsAlarmRinger) ApplyTelegraph(0);
            IsRuntimeInitialized = true;
            return true;
        }

        /// <summary>
        /// Shows the ground wedge of attack variant <paramref name="variant"/> on the one telegraph visual (its mesh is rebuilt in place only when
        /// the range changes). The Cinder Warden keeps its legacy cone and never changes.
        /// </summary>
        private void ApplyTelegraph(int variant)
        {
            _telegraphVariant = variant;
            float minYaw, maxYaw;
            if (IsArcher)
            {
                // An archer warns with a narrow strip along its aim (its length follows the target), lit through the draw.
                minYaw = -ArcherStripHalfAngle; maxYaw = ArcherStripHalfAngle;
            }
            else if (UsesCinderClub || AttackPatternAt(variant) == null)
            {
                float half = Mathf.Clamp(data.attackTelegraphCone, 40f, 200f) * 0.5f;
                minYaw = -half; maxYaw = half;
            }
            else GetTelegraphWedge(variant, out minYaw, out maxYaw);

            if (_telegraph == null) _telegraph = AttackTelegraphVisual.Create(transform, minYaw, maxYaw, data.telegraphColor);
            else _telegraph.SetWedge(minYaw, maxYaw);
        }

        /// <summary>Margin (degrees) added to the overhead strip beyond the farthest lateral tip of the baked sweep, and its clamp.</summary>
        public const float OverheadStripMargin = 6f, OverheadStripMin = 12f, OverheadStripMax = 40f;

        /// <summary>
        /// The warned wedge of attack <paramref name="variant"/>: the pattern's blade yaw range. The Servitor's vertical overhead (variant 1; never
        /// the Cinder Warden's club, which keeps its raw yaw range) is a narrow strip along the facing instead, because a near-vertical blade's yaw
        /// is meaningless (it reads 60 degrees off at the top); its half angle covers the farthest lateral tip of the baked sweep plus a margin.
        /// </summary>
        public void GetTelegraphWedge(int variant, out float minYaw, out float maxYaw)
        {
            SwingPatternData pattern = AttackPatternAt(variant);
            if (pattern == null)
            {
                float half = Mathf.Clamp(data != null ? data.attackTelegraphCone : 120f, 40f, 200f) * 0.5f;
                minYaw = -half; maxYaw = half;
                return;
            }
            // the skeleton axeman's attack 1 is its sweep, measured from its own clip: its yaw range is the wedge
            if (!UsesCinderClub && !data.IsOathbrokenKnight && data.enemyId != EnemyData.SkeletonAxemanId && variant == EnemyAttackPhase.OverheadVariant)
            {
                float strip = OverheadStripHalfAngle(pattern, data.attackWeapon);
                minYaw = -strip; maxYaw = strip;
                return;
            }
            pattern.YawRange(out minYaw, out maxYaw);
        }

        /// <summary>Half angle of the overhead strip: the largest lateral angle of the sweep's blade tips (those in front of the eye) plus a margin, clamped.</summary>
        public static float OverheadStripHalfAngle(SwingPatternData pattern, WeaponData weapon)
        {
            float widest = 0f;
            if (pattern != null && weapon != null && pattern.keys != null)
            {
                float length = pattern.BladeLength(weapon);
                for (int i = 0; i < pattern.keys.Length; i++)
                {
                    SwingKey key = pattern.keys[i];
                    Vector3 tip = key.basePos + Quaternion.Euler(key.bladePitch, key.bladeYaw, 0f) * Vector3.forward * length;
                    if (tip.z < 0.3f) continue;
                    widest = Mathf.Max(widest, Mathf.Atan2(Mathf.Abs(tip.x), tip.z) * Mathf.Rad2Deg);
                }
            }
            return Mathf.Clamp(widest + OverheadStripMargin, OverheadStripMin, OverheadStripMax);
        }

        private void OnDestroy()
        {
            if (_attackLine != null) Destroy(_attackLine.gameObject);
            if (_leftLine != null) Destroy(_leftLine.gameObject);
            CombatRegistry.Unregister(_combatId, this);
            if (_health != null)
            {
                _health.Died -= HandleDeath;
                _health.Damaged -= HandleDamaged;
            }
        }

        public void ApplyDamage(DamageInfo damage)
        {
            if (_health == null) return;
            _health.ApplyDamage(damage);
        }

        /// <summary>Statuses only ever arrive here, from the combat authority.</summary>
        public void ApplyStatus(StatusSpec spec, int sourceCombatId)
        {
            if (_status == null || IsDead) return;
            _status.ApplyStatus(spec, sourceCombatId);
        }

        public void ClearStatuses()
        {
            if (_status == null) return;
            _status.ClearStatuses();
        }

        public bool HasStatus(StatusKind kind) => _status != null && _status.HasStatus(kind);

        public float GetOutgoingDamageMultiplier(WeaponData weapon) => _status != null ? _status.OutgoingDamageMultiplier : 1f;

        private void HandleDamaged(DamageInfo damage)
        {
            if (DamageSequence != uint.MaxValue) DamageSequence++;
            _brain?.NotifyDamaged(damage);
            _timeSinceDamage = 0f;

            // R7: remember who hurt us last (a player), so aggro can switch to the attacker.
            if (CombatRegistry.TryGet(damage.SourceCombatId, out ICombatEntity source) && EntityKinds.IsPlayer(source.Kind))
            {
                _lastAggressorId = damage.SourceCombatId;
                _aggressorUntil = Time.time + AggressorMemorySeconds;
            }
        }

        private void HandleDeath()
        {
            _brain?.MarkDead();
            // A corpse is scenery: nothing may block movement, shots or interaction rays while it lies there.
            foreach (var collider in GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            _swingId = 0;
            _swingLatched = false;
            _status?.ClearStatuses();
            _path.Clear();
            _telegraph?.SetState(false, 0f, Vector3.zero, 1f, false);
            _attackLine?.EndStroke();
            _leftLine?.EndStroke();
            _attackLineShown = false;

            if (bodyTransform != null)
            {
                bodyTransform.localRotation = Quaternion.Euler(80f, 0f, 12f);
                bodyTransform.localPosition += Vector3.up * -0.25f;
            }

            // The kill is announced to the player who landed the last hit; with no known killer it is for everybody.
            int killer = GameEvents.NoPlayer;
            if (_lastAggressorId != 0 && CombatRegistry.TryGet(_lastAggressorId, out ICombatEntity last) && last is IPlayerOwned owner) killer = owner.PlayerId;
            GameEvents.RaiseToast(killer, $"{(data != null ? data.displayName : "Enemy")} slain");

            // The body stays on the floor for the rest of the raid; it is searchable when it dropped loot.
            DropLoot();
        }

        /// <summary>
        /// R4: the enemy no longer rolls anything. It tells the loot host which enemy died and where, with a stable
        /// key, and the host rolls the enemy's drop table with the raid seed and the raid's issuer.
        /// </summary>
        private void DropLoot()
        {
            if (data == null || data.dropTable == null) return;

            IEnemyDropHost host = lootHost as IEnemyDropHost;
            if (host == null) return;

            host.DropEnemyLoot(data, DropKey, transform.position, transform);
        }

        /// <summary>
        /// Stable identity of this spawn for drop seeding: enemy id plus the spawn point in quarter-metre units. The
        /// same layout gives the same keys in every raid, so (raid seed, key) fixes the drop.
        /// </summary>
        public string DropKey
        {
            get
            {
                if (_dropKey == null) _dropKey = AllocateDropKey(data != null ? data.enemyId : "enemy", transform.position);
                return _dropKey;
            }
        }

        private static readonly Dictionary<string, int> DropKeyCounts = new Dictionary<string, int>();

        /// <summary>Forgets the drop keys handed out so far. Called when a run starts (RunDirector.Awake).</summary>
        public static void ResetDropKeys() => DropKeyCounts.Clear();

        /// <summary>
        /// Allocates a drop key unique within the run: enemy id plus the spawn point in quarter-metre units (invariant
        /// culture), and for the second and later enemy at the same id and cell a "#n" suffix in allocation order. The
        /// same raid seed and spawn order give the same keys; two enemies can never share a key.
        /// </summary>
        public static string AllocateDropKey(string enemyId, Vector3 position)
        {
            string baseKey = string.Format(CultureInfo.InvariantCulture, "{0}@{1},{2}", enemyId,
                Mathf.RoundToInt(position.x * 4f), Mathf.RoundToInt(position.z * 4f));
            DropKeyCounts.TryGetValue(baseKey, out int used);
            DropKeyCounts[baseKey] = used + 1;
            return used == 0 ? baseKey : baseKey + "#" + used.ToString(CultureInfo.InvariantCulture);
        }

        // ---- guard and stagger --------------------------------------------------------------------------------------------
        private float _staggerUntil, _staggerImmuneUntil;
        // Impact endurance drained by lighter hits since the last full pool, and when the last hit landed.
        private float _enduranceSpent, _lastImpactAt = float.NegativeInfinity;

        /// <summary>Impact endurance left before an accumulated stagger (the full pool when unused, 0 for a monster without one).</summary>
        public float StaggerEnduranceLeft => data != null ? Mathf.Max(0f, data.staggerEndurance - _enduranceSpent) : 0f;

        /// <summary>True while a stagger holds this monster.</summary>
        public bool IsStaggered => _staggerUntil > 0f;

        /// <summary>
        /// True while this monster holds its shield up: it can block (data), is awake and free, not winding up or swinging, and a hostile
        /// target is within its block range. Between its own attacks a shielded monster covers its front.
        /// </summary>
        public bool IsGuardRaised
        {
            get
            {
                if (data == null || data.blockReduction <= 0f || IsDead || IsDormant || IsWaking || IsStunned) return false;
                if (IsWindingUp || IsSwinging) return false;
                return CombatRegistry.TryGet(_currentTargetId, out ICombatEntity target) && !target.IsDead
                    && (target.CombatCenter - CombatCenter).sqrMagnitude <= data.blockRange * data.blockRange;
            }
        }

        /// <summary>A raised shield stops its share of a hit that comes from inside its frontal arc. Shields never parry.</summary>
        public bool TryResolveGuard(in DamageInfo incoming, CombatFlowTuning tuning, out GuardResult result)
        {
            result = default;
            if (!IsGuardRaised) return false;
            Vector3 toSource = incoming.SourcePosition - transform.position;
            toSource.y = 0f;
            if (toSource.sqrMagnitude < 1e-4f) toSource = -incoming.Direction;
            toSource.y = 0f;
            if (toSource.sqrMagnitude < 1e-6f) return false;
            if (Vector3.Angle(transform.forward, toSource) > data.blockArcDegrees * 0.5f) return false;
            result = new GuardResult(Mathf.Clamp01(data.blockReduction), false);
            return true;
        }

        public bool TryStagger(float impactPower)
        {
            if (data == null || data.staggerImpactResist <= 0f || IsDead || IsDormant || IsWaking) return false;
            if (float.IsNaN(impactPower) || impactPower <= 0f || Time.time < _staggerImmuneUntil) return false;

            // Lighter hits add up: each drains its impact power from the endurance pool, which refills after a quiet spell.
            if (Time.time - _lastImpactAt >= data.staggerEnduranceRecoverSeconds) _enduranceSpent = 0f;
            _lastImpactAt = Time.time;
            bool heavy = impactPower >= data.staggerImpactResist;
            if (!heavy)
            {
                if (data.staggerEndurance <= 0f) return false;
                _enduranceSpent += impactPower;
                if (_enduranceSpent < data.staggerEndurance) return false;
            }
            _enduranceSpent = 0f;
            _staggerUntil = Time.time + data.staggerSeconds;
            _staggerImmuneUntil = _staggerUntil + data.staggerImmunitySeconds;
            SetStunned(true);   // the brain holds and winds nothing up; a running swing ends because the weapon is not reported while stunned
            return true;
        }

        private void TickStagger()
        {
            if (_staggerUntil <= 0f || Time.time < _staggerUntil) return;
            _staggerUntil = 0f;
            SetStunned(false);
        }

        private void Update()
        {
            if (IsDead || data == null) return;
            TickStagger();

            // Start() may not have run yet (script execution order, activation before initialisation).
            if (_brain == null || _health == null) return;

            float dt = Time.deltaTime;
            _timeSinceDamage += dt;
            _enemyDoorCooldown = Mathf.Max(0f, _enemyDoorCooldown - dt);

            float perceptionRadius = Mathf.Max(data.sightRange, data.hearingRange) + 6f;
            // R7: the nearest living, in-play player this monster is hostile to (any party, any controller). The current
            // target keeps the choice unless a rival is clearly closer, and whoever hurt us last within the memory window
            // is preferred, so aggro switches sensibly instead of flickering between equidistant players.
            int preferred = Time.time < _aggressorUntil ? _lastAggressorId : _currentTargetId;
            CombatRegistry.TryGetNearestHostilePlayer(this, transform.position, perceptionRadius, preferred, TargetSwitchFactor, out ICombatEntity target);
            _currentTargetId = target != null ? target.CombatId : 0;

            PollSwing();

            ArmFollowUp();
            _brain.AttackLockRemaining = AttackLockRemaining();
            ConsiderGapCloser(target);
            BrainOrder order = data.IsOathbrokenKnight && _swingId != 0
                ? BrainOrder.Hold(transform.position)
                : _brain.Tick(dt, Time.time, transform.position, transform.forward, target);

            // A new windup picks the attack it will deliver (authority side only; this component does not exist on pure clients).
            bool windingNow = _brain.IsWindingUp;
            if (windingNow && !_wasWindingUp)
            {
                if (IsCaster) PickCastVariant();
                else if (_gapCloserPinned) _gapCloserPinned = false;     // the leap chosen from range stays chosen
                else PickAttackVariant();
                // An attack whose lunge would carry the body through a target this near is swapped for one that may
                // start here; the enemy never steps back for it (owner decision, 30 Nov).
                SwingPatternData chosen = AttackPattern;
                if (chosen != null && chosen.enemyStartDistance.x > 0f && target != null)
                {
                    Vector3 apart = target.CombatCenter - transform.position;
                    apart.y = 0f;
                    if (apart.magnitude < chosen.enemyStartDistance.x || BeyondBand(chosen, apart.magnitude)) RepickForDistance(apart.magnitude);
                }
            }
            _wasWindingUp = windingNow;
            if (_telegraph != null && _telegraphVariant != AttackVariantIndex && (windingNow || _swingId != 0)) ApplyTelegraph(AttackVariantIndex);

            if (IsAlarmRinger && _brain.ConsumeAlarmCall())
                RaiseAlarm(target != null ? target.CombatCenter : _brain.LastKnownPosition);

            // D1c4: the windup was the telegraph; its end begins the authority's swept swing along the committed direction.
            // Whether it lands is the sweep's business (arc, reach, walls), not a wedge check made here.
            if (IsArcher)
            {
                // The draw belongs to the target it started on: it tracks that target, and the arrow flies at where its chest was when the
                // string is released. If the brain switched targets mid-draw (an aggressor), the release looses nothing.
                int targetId = target != null ? target.CombatId : 0;
                if (windingNow && _drawTargetId == 0) _drawTargetId = targetId;
                bool drawnOnThis = target != null && targetId == _drawTargetId;
                if ((windingNow || order.RequestAttack) && drawnOnThis) { _aimPoint = order.FaceTowards; _hasAimPoint = true; }
                if (order.RequestAttack && target != null)
                {
                    if (!drawnOnThis) LastShotRejectReason = "the target changed during the draw";
                    else if (!TryShootArrow(out _)) _brain.NotifyAttackRefused();
                }
                if (!windingNow) _drawTargetId = 0;
            }
            else if (order.RequestAttack && target != null && !TryBeginAttack(TelegraphDirection(), out _)) _brain.NotifyAttackRefused();

            RotateTowards(order.FaceTowards, dt);

            // A monster that has begun its swing stands its ground until the swing is over: the eye the sweep follows stays put,
            // unless its attack carries it (a leap): then the code moves it along the pattern's travel and the sweep follows.
            if (_swingId == 0) Move(order, dt);
            ApplyAttackTravel(target);
            PlayTelegraph(target);
        }

        // Chained attacks: the swing seen last frame, so its end can arm the attack that follows it.
        private bool _swungLastFrame;
        private int _lastSwingVariant;

        /// <summary>Follow-up blows this monster has chained (diagnostics and reviews).</summary>
        public int FollowUpsArmed { get; private set; }

        /// <summary>
        /// When a swing whose pattern chains another (<see cref="SwingPatternData.enemyFollowUp"/>: the widow's bullet leap lands behind the
        /// target and turns into a hook uppercut) has just ended, the next attack is that one and the pause between attacks is skipped, so
        /// the brain winds it up as soon as the target is in reach. Our design.
        /// </summary>
        private void ArmFollowUp()
        {
            bool swinging = _swingId != 0;
            if (swinging) _lastSwingVariant = _swingVariant;
            else if (_swungLastFrame && !IsArcher && !IsDead)
            {
                SwingPatternData ended = AttackPatternAt(_lastSwingVariant);
                if (ended != null && ended.enemyFollowUp >= 0 && EnemyAttackChoice.IsValid(ended.enemyFollowUp, AttackVariantCount))
                {
                    _pendingVariant = ended.enemyFollowUp;
                    _gapCloserPinned = true;            // keep this choice through the windup start
                    _brain.ClearAttackCooldown();
                    FollowUpsArmed++;
                }
            }
            _swungLastFrame = swinging;
        }

        // Gap closer: an attack that carries the body is chosen when the target is inside its start band (once per entry).
        private bool _gapCloserPinned;
        private int _gapCloserBands;
        private int _lastGapCloser = -1;
        private const float GapCloserChance = 0.6f;

        /// <summary>Times the target entered a gap-closing attack's band, and times that attack was chosen (diagnostics and reviews).</summary>
        public int GapCloserRolls { get; private set; }
        public int GapClosersChosen { get; private set; }

        /// <summary>
        /// A monster whose weapon has an attack that carries its body (the Temple Widow's leap, <see cref="SwingPatternData.enemyTravel"/>)
        /// uses it to close the gap: when the target comes inside such an attack's start band while the monster is free, it picks one of the
        /// attacks whose band it has just entered (three times in five; half as often for the one it used last time, so they alternate),
        /// so the brain winds up from there instead of running in to arm's length. Our design
        /// after the reference's gap-closing monster leaps (their selection rules are native code).
        /// </summary>
        private void ConsiderGapCloser(ICombatEntity target)
        {
            WeaponData weapon = data != null ? data.attackWeapon : null;
            if (IsArcher || weapon == null || target == null || target.IsDead || _swingId != 0 || _brain.IsWindingUp || UsesCinderClub
                || EnemyAttackChoice.Override >= 0) return;
            Vector3 apart = target.CombatCenter - transform.position;
            apart.y = 0f;
            float distance = apart.magnitude;
            int bands = 0;
            var inBand = new System.Collections.Generic.List<int>(3);
            foreach (int index in EnemyAttackChoice.UsableIndices(weapon))
            {
                SwingPatternData pattern = AttackPatternAt(index);
                if (pattern != null && pattern.HasEnemyTravel && distance >= pattern.enemyStartDistance.x && distance <= pattern.enemyStartDistance.y
                    && TravelPathClear(pattern, apart / Mathf.Max(0.01f, distance), distance))
                { inBand.Add(index); bands |= 1 << Mathf.Min(index, 30); }
            }
            int entered = bands & ~_gapCloserBands;
            _gapCloserBands = bands;
            if (inBand.Count == 0)
            {
                SwingPatternData pinned = _gapCloserPinned ? AttackPatternAt(_pendingVariant) : null;
                if (pinned != null && pinned.HasEnemyTravel) { _gapCloserPinned = false; _pendingVariant = 0; }
                return;
            }
            // a pinned gap closer whose band was left falls back to the one band still held (a pinned follow-up stays)
            SwingPatternData held = _gapCloserPinned ? AttackPatternAt(_pendingVariant) : null;
            if (held != null && held.HasEnemyTravel && !inBand.Contains(_pendingVariant)) _pendingVariant = inBand[0];
            if (entered == 0 || _gapCloserPinned) return;
            GapCloserRolls++;
            if (_variantRandom == null) _variantRandom = new System.Random(unchecked(System.Environment.TickCount * 397 + _combatId * 7919));
            // the roll is for the band just entered; the attack used last time comes half as often, so they alternate
            var fresh = inBand.FindAll(index => (entered & (1 << Mathf.Min(index, 30))) != 0);
            int candidate = fresh[_variantRandom.Next(fresh.Count)];
            float chance = candidate == _lastGapCloser ? GapCloserChance * 0.5f : GapCloserChance;
            if (_variantRandom.NextDouble() >= chance) return;
            _pendingVariant = candidate;
            _lastGapCloser = candidate;
            _gapCloserPinned = true;
            GapClosersChosen++;
        }

        /// <summary>
        /// A carried attack is only chosen when its whole path is open: nothing of the level in the way at body height, and floor at about
        /// the same height where it lands (no wall, pit or ledge to fly into). A pass-through attack needs its full length, one that stops
        /// at the target only the way to it.
        /// </summary>
        private bool TravelPathClear(SwingPatternData pattern, Vector3 direction, float distance)
        {
            float length = pattern.enemyTravel.Evaluate(1f);
            if (!pattern.enemyPassThrough) length = Mathf.Min(length, Mathf.Max(0f, distance - pattern.enemyTravelStop));
            if (length <= 0.05f) return true;
            int levelMask = config != null && config.levelMask.value != 0 ? config.levelMask.value : Physics.DefaultRaycastLayers;
            Vector3 from = transform.position + Vector3.up * 0.9f;
            if (Physics.SphereCast(from, 0.3f, direction, out _, length + 0.3f, levelMask, QueryTriggerInteraction.Ignore)) return false;
            Vector3 land = transform.position + direction * length + Vector3.up * 1.2f;
            return Physics.Raycast(land, Vector3.down, out RaycastHit floor, 2.0f, levelMask, QueryTriggerInteraction.Ignore)
                && Mathf.Abs(floor.point.y - transform.position.y) < 0.35f;
        }

        // Travel of an attack that carries the body (the Temple Widow's leap): metres done so far and the committed direction.
        private float _travelDone;
        private Vector3 _travelDirection;
        private bool _travelling;
        private int _travelPhase;
        private Collider[] _passedThrough;
        private Collider[] _ownColliders;

        /// <summary>
        /// While a pass-through attack carries this monster, its colliders and <paramref name="target"/>'s ignore each other, so the body
        /// flies through instead of shoving the target along (a player's controller would be pushed out of the monster's box). Hit volumes
        /// and the swing's sweep are not colliders contacts, so the blow still lands. null restores the contacts.
        /// </summary>
        private void PassThrough(ICombatEntity target)
        {
            Collider[] theirs = target is Component body ? body.GetComponentsInChildren<Collider>() : null;
            if (_passedThrough != null && (theirs == null || theirs.Length == 0 || theirs[0] != _passedThrough[0]))
            {
                SetIgnored(_passedThrough, false);
                _passedThrough = null;
            }
            if (theirs == null || theirs.Length == 0 || _passedThrough != null) return;
            _passedThrough = theirs;
            SetIgnored(theirs, true);
        }

        private void SetIgnored(Collider[] theirs, bool ignore)
        {
            if (_ownColliders == null) _ownColliders = GetComponentsInChildren<Collider>();
            foreach (Collider mine in _ownColliders)
                foreach (Collider other in theirs)
                    if (mine != null && other != null) Physics.IgnoreCollision(mine, other, ignore);
        }

        /// <summary>Metres the current attack has carried this monster (diagnostics and reviews).</summary>
        public float AttackTravelled => _travelDone;

        /// <summary>
        /// Owner, 1 Dec 2026: the code moves the enemy, not the clip. While an attack whose pattern has <see cref="SwingPatternData.enemyTravel"/>
        /// is presented, the root follows that curve at the normalized time the visual shows, along the direction committed at the
        /// windup, stopping in front of the target's body, at walls and where the floor does not continue. The swing's sweep follows
        /// the eye, so the blow lands where the body has got to.
        /// </summary>
        private void ApplyAttackTravel(ICombatEntity target)
        {
            SwingPatternData pattern = AttackPattern;
            EnemyAttackPhase phase = AttackPresentation;
            // a new windup straight out of the last attack's recovery is a new attack: its travel starts again
            bool fresh = phase.Phase == 1 && _travelPhase >= 2;
            _travelPhase = phase.Phase;
            if (fresh) { _travelling = false; _travelDone = 0f; }
            if (IsArcher || pattern == null || !pattern.HasEnemyTravel || phase.Phase == 0 || phase.Phase == 4)
            {
                _travelling = false;
                if (phase.Phase == 0) _travelDone = 0f;
                PassThrough(null);
                return;
            }
            if (!_travelling)
            {
                _travelling = true;
                _travelDone = 0f;
                _travelDirection = TelegraphDirection();
            }
            // A pass-through attack flies through the target's body: their capsules do not push each other while it lasts.
            PassThrough(pattern.enemyPassThrough && phase.Phase <= 2 ? target : null);
            float wanted = pattern.enemyTravel.Evaluate(pattern.HasEnemyClipWindows ? phase.NormalizedTime(pattern, AttackVariantIndex)
                : phase.NormalizedTime(club: UsesCinderClub, variant: AttackVariantIndex));
            float step = wanted - _travelDone;
            if (step <= 0.0001f) return;
            _travelDone = wanted;
            if (target != null && !target.IsDead && !pattern.enemyPassThrough)
            {
                Vector3 apart = target.CombatCenter - transform.position;
                apart.y = 0f;
                float room = Vector3.Dot(apart, _travelDirection) - pattern.enemyTravelStop;
                if (room <= 0f) return;
                step = Mathf.Min(step, room);
            }
            int levelMask = config != null && config.levelMask.value != 0 ? config.levelMask.value : Physics.DefaultRaycastLayers;
            if (Physics.SphereCast(transform.position + Vector3.up * 0.9f, 0.3f, _travelDirection, out _, step + 0.1f, levelMask, QueryTriggerInteraction.Ignore))
                return;
            Vector3 next = transform.position + _travelDirection * step;
            if (_nav != null && _nav.HasSurfaceHeights)
            {
                if (!NavGridSurface.TryStep(transform.position, next, levelMask, out next)) return;
            }
            else next.y = groundHeight;
            transform.position = next;
            Physics.SyncTransforms();
        }

        private void RotateTowards(Vector3 faceTowards, float dt)
        {
            // The brain commits melee at the first windup frame. Tracking a sidestep
            // after that would turn the animated weapon away from the authoritative sweep.
            if (!IsArcher && !IsAlarmRinger && (_swingLatched || IsWindingUp))
            {
                TryGetAimPose(out _, out float yaw, out _);
                Quaternion committed = Quaternion.Euler(0f, yaw, 0f);
                _lookRotation = _swingLatched ? committed : Quaternion.RotateTowards(_lookRotation, committed, data.turnRate * dt);
                transform.rotation = _lookRotation;
                return;
            }
            Vector3 delta = faceTowards - transform.position;
            delta.y = 0f;

            if (delta.sqrMagnitude > 0.04f)
            {
                Quaternion target = Quaternion.LookRotation(delta.normalized);
                _lookRotation = Quaternion.RotateTowards(_lookRotation, target, Mathf.Max(30f, data.turnRate) * dt);
                transform.rotation = _lookRotation;
            }
        }

        private void Move(BrainOrder order, float dt)
        {
            if (order.Speed <= 0.01f) return;

            Vector3 destination = order.MoveTo;

            if (ShouldRepath(destination)) RequestPath(destination);
            // A blocked terrace path is not permission to beeline up its vertical edge.
            if (_nav != null && _nav.HasSurfaceHeights && _path.Count == 0) return;

            // At the end of a route to the nearest reachable cell there is nowhere further to go.
            if (_pathPartial && _pathIndex >= _path.Count) return;

            Vector3 steer = ChooseSteerPoint(destination);
            Vector3 flat = new Vector3(steer.x - transform.position.x, 0f, steer.z - transform.position.z);

            if (flat.sqrMagnitude < 0.01f) return;

            // The brain asked for its own speed; whatever the authority has currently done to this monster
            // (a Battle Cry slow, for example) is applied here rather than inside the decision making.
            float statusMultiplier = _status != null ? _status.SpeedMultiplier : 1f;
            float step = Mathf.Min(order.Speed, 12f) * statusMultiplier * dt;
            if (step <= 0.0001f) return;

            Vector3 movement = flat.normalized * step;
            Vector3 requestedMovement = movement;
            int levelMask = config != null && config.levelMask.value != 0
                ? config.levelMask.value : Physics.DefaultRaycastLayers;
            movement = DoorwayMovementBlocker.ClampDelta(transform.position, movement, 1.0f, 0.22f,
                levelMask, _doorMoveHits, _doorOverlapHits, out DungeonDoorInteractable blockingDoor);
            if (blockingDoor != null && movement.sqrMagnitude < requestedMovement.sqrMagnitude * 0.25f)
                TryOpenDoorForCurrentTarget(blockingDoor);
            if (movement.sqrMagnitude <= 0.000001f) return;

            Vector3 next = transform.position + movement;
            if (_nav != null && _nav.HasSurfaceHeights)
            {
                if (!NavGridSurface.TryStep(transform.position, next, levelMask, out next)) return;
            }
            else next.y = groundHeight;
            if (!_brain.AllowsRetreatStep(next)) return;
            transform.position = next;

            // Colliders are only moved with transforms on the next physics step. Combat queries run in
            // Update, so sync now or a raycast/overlap this frame would use last frame's position.
            Physics.SyncTransforms();
        }

        private void TryOpenDoorForCurrentTarget(DungeonDoorInteractable door)
        {
            if (door == null || !door.AllowsEnemyOpening || !NetRole.RunsSimulation || !CombatRegistry.TryGet(_currentTargetId, out ICombatEntity target) ||
                target == null || target.IsDead || !EntityKinds.IsPlayer(target.Kind)) return;

            Vector3 delta = door.transform.position - transform.position;
            delta.y = 0f;
            if (!DoorwayMovementBlocker.ShouldEnemyOpenDoor(true, delta.magnitude, _enemyDoorCooldown)) return;

            // Throttle attempts even if the network service is not ready yet; no client is allowed to mutate door state.
            _enemyDoorCooldown = 1.25f;
            if (NetRole.IsOffline)
            {
                door.ApplyReplicatedState(door.DoorId, true);
                return;
            }

            if (GameServices.TryGet<IDoorAiAuthority>(out IDoorAiAuthority authority))
                authority.RequestEnemyDoorOpen(door.DoorId);
        }

        /// <summary>
        /// Seconds until the authority would accept this monster's next attack: weapon cooldown, a parry (deflected) or block
        /// reaction, a guard stagger, or a swing of its own still running. 0 without a local authority.
        /// </summary>
        public float AttackLockRemaining()
        {
            if (!GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority) || !(authority is LocalCombatAuthority local)) return 0f;
            float lockLeft = local.WeaponCooldownRemaining(_combatId, ActiveWeapon);
            lockLeft = Mathf.Max(lockLeft, local.DeflectedRemaining(_combatId));
            lockLeft = Mathf.Max(lockLeft, local.BlockReactionRemaining(_combatId));
            lockLeft = Mathf.Max(lockLeft, local.GuardStaggerRemaining(_combatId));
            if (local.IsSwingInProgress(_combatId)) lockLeft = Mathf.Max(lockLeft, 0.1f);
            return lockLeft;
        }

        // A path search that found nothing is not repeated every frame: a full-grid search per frame per stuck monster.
        private const float FailedPathRetrySeconds = 1f;
        private const float PartialPathRepathSeconds = 1f;
        private float _pathRetryAt;
        private bool _pathPartial;

        private bool ShouldRepath(Vector3 destination)
        {
            if (_path.Count == 0)
                return Time.time >= _pathRetryAt || (destination - _lastPathRequest).sqrMagnitude > 2.25f;
            _repathTimer -= Time.deltaTime;
            if (_repathTimer <= 0f) return true;
            return (destination - _lastPathRequest).sqrMagnitude > 2.25f;
        }

        private void RequestPath(Vector3 destination)
        {
            _lastPathRequest = destination;
            _repathTimer = Mathf.Max(0.15f, repathInterval);

            if (_nav == null || !_nav.HasGrid)
            {
                _path.Clear();
                _path.Add(destination);
                _pathIndex = 0;
                return;
            }

            // An unreachable target (a ledge above the step height, a room cut off) still gets a route: to the reachable
            // cell nearest to it, where the monster waits instead of standing wherever it lost the trail.
            if (_nav.TryFindPathOrNearest(transform.position, destination, _path, out bool reached))
            {
                _pathIndex = _path.Count > 1 ? 1 : 0;
                _pathPartial = !reached;
                if (_pathPartial) _repathTimer = Mathf.Max(_repathTimer, PartialPathRepathSeconds);
            }
            else
            {
                _path.Clear();
                _pathPartial = false;
                _pathRetryAt = Time.time + FailedPathRetrySeconds;
            }
        }

        private Vector3 ChooseSteerPoint(Vector3 destination)
        {
            while (_pathIndex < _path.Count &&
                   HorizontalDistance(transform.position, _path[_pathIndex]) < waypointTolerance)
            {
                _pathIndex++;
            }

            if (_pathIndex < _path.Count) return _path[_pathIndex];
            return destination;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            Vector3 delta = a - b;
            delta.y = 0f;
            return delta.magnitude;
        }

        private void PlayTelegraph(ICombatEntity target)
        {
            if (_brain == null) return;

            float progress = _brain.WindupProgress;
            float height = Mathf.Max(0.05f, data.attackTelegraphHeight);
            if (bodyTransform != null) bodyTransform.localPosition = _bodyHomePosition + Vector3.up * (progress * height);

            UpdateAttackLine(!IsArcher && (_brain.IsWindingUp || (_swingId != 0 && _swingPhase != SwingPhase.Recovery)), target);

            if (_telegraph == null) return;

            if (_whiffTimer > 0f) _whiffTimer -= Time.deltaTime;
            bool whiffed = _whiffTimer > 0f;
            bool winding = _brain.IsWindingUp;

            // The wedge stays lit through the windup and the swing's own windup and active phases, then flashes when the swing found nothing.
            bool striking = _swingId != 0 && _swingPhase != SwingPhase.Recovery;
            if (IsCaster)
            {
                // A caster has no aim strip: the fire it draws into its hand is the warning.
                _telegraph.SetState(false, progress, TelegraphDirection(), 1f, false);
                return;
            }
            if (IsArcher)
            {
                float length = _hasAimPoint ? new Vector2(_aimPoint.x - transform.position.x, _aimPoint.z - transform.position.z).magnitude : 0f;
                _telegraph.SetState(winding && _hasAimPoint, progress, TelegraphDirection(), Mathf.Clamp(length, 1f, 40f), false);
                return;
            }
            _telegraph.SetState(winding || striking || whiffed,
                winding ? progress : 1f,
                Quaternion.Euler(0f, _lineYaw, 0f) * Vector3.forward,
                TelegraphReach,
                whiffed && !winding && !striking);
        }

        /// <summary>
        /// The enemy's own red attack line, the counterpart of the player's amber swing ribbon: the committed blade path of the swing
        /// (the very path the authority sweeps, from <see cref="BladeWarning"/>) is drawn in the world from the start of the windup until
        /// the active phase ends, so the direction of the blow (side, overhead, thrust) can be read before it lands.
        /// </summary>
        /// <summary>Test seam: false hides the red attack telegraph ribbon of every monster (presentation only).</summary>
        public static bool DrawAttackLine = true;

        private void UpdateAttackLine(bool show, ICombatEntity target)
        {
            if (!show)
            {
                if (_attackLineShown) { _attackLine?.EndStroke(); _leftLine?.EndStroke(); _attackLineShown = false; }
                return;
            }

            WeaponData weapon = data != null ? data.attackWeapon : null;
            SwingPatternData pattern = AttackPattern;
            if (weapon == null || pattern == null || !TryGetAimPose(out Vector3 eye, out float yaw, out float pitch)) return;

            float done = pattern.HasEnemyTravel ? _travelDone : 0f;
            float room = float.PositiveInfinity;
            if (pattern.HasEnemyTravel)
            {
                if (!pattern.enemyPassThrough && target != null && !target.IsDead)
                    room = Mathf.Max(0, Vector3.Dot(target.CombatCenter - transform.position, _travelDirection) - pattern.enemyTravelStop);
                // Match ApplyAttackTravel's body clearance when forecasting a lunge.
                int mask = config != null && config.levelMask.value != 0 ? config.levelMask.value : Physics.DefaultRaycastLayers;
                float ahead = Mathf.Min(room, Mathf.Max(0, pattern.enemyTravel.Evaluate(1f) - done));
                if (ahead > 0 && Physics.SphereCast(transform.position + Vector3.up * .9f, .3f, _travelDirection,
                    out var hit, ahead + .1f, mask, QueryTriggerInteraction.Ignore))
                    room = Mathf.Max(0, hit.distance - .1f);
            }
            bool same = _attackLineShown && _linePattern == pattern && _ribbonEnabled == DrawAttackLine;
            if (same && Mathf.Abs(Mathf.DeltaAngle(yaw, _lineYaw)) < .1f && Mathf.Abs(_lineTravel - done) < .01f
                && (room == _lineRoom || Mathf.Abs(_lineRoom - room) < .01f))
            {
                if (_attackLine != null) _attackLine.transform.position = eye - _lineEye;
                if (_leftLine != null) _leftLine.transform.position = eye - _lineEye;
                return;
            }
            BladeWarning warning = BladeWarning.Describe(pattern, weapon, eye, yaw, pitch, null, 64, HasAxeClips);
            if (!warning.IsValid) return;
            _linePattern = pattern;
            _lineEye = eye;
            _lineYaw = yaw;
            _lineTravel = done;
            _lineRoom = room;
            _attackLineShown = true;
            _telegraph?.ProjectSweep(warning, done, room, AttackVariantIndex);
            _ribbonEnabled = DrawAttackLine;
            if (!_ribbonEnabled) { _attackLine?.EndStroke(); _leftLine?.EndStroke(); return; }
            Draw(ref _attackLine, false);
            if (warning.Paired) Draw(ref _leftLine, true);
            else _leftLine?.EndStroke();

            void Draw(ref Emberdelve.Player.SwingTrail line, bool left)
            {
                if (line == null)
                {
                    line = Emberdelve.Player.SwingTrail.Create();
                    line.Tint = new Color(1f, .12f, .08f);
                    line.PeakAlpha = .6f;
                }
                line.transform.position = Vector3.zero;
                if (same) line.RestartStroke();
                else line.Begin(pattern.trailMaterial);
                for (int s = 0; s <= warning.SampleCount; s++)
                {
                    float travel = warning.RemainingTravel(s, done, room, AttackVariantIndex);
                    var frame = new SwingFrame(eye + _travelDirection * travel, yaw, pitch);
                    warning.SegmentAt(frame, s, out var b, out var t, left);
                    line.Add(Vector3.Lerp(b, t, .7f), t, s == warning.SampleCount);
                }
            }
        }

        private void OnDisable()
        {
            if (_attackLine != null) _attackLine.EndStroke();
            _leftLine?.EndStroke();
            _attackLineShown = false;
        }

        /// <summary>Ground-plane direction the brain committed at the start of the windup.</summary>
        private Vector3 TelegraphDirection()
        {
            Vector3 direction = _brain != null ? _brain.TelegraphDirection : Vector3.zero;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;
            return direction.sqrMagnitude < 0.0001f ? Vector3.forward : direction.normalized;
        }

        /// <summary>
        /// D1c4: asks the authority to begin this monster's swept swing along <paramref name="flatDirection"/> (zero = the committed
        /// telegraph direction). The brain calls it when the windup ends; gates and tools use it to swing a frozen agent. The
        /// pose, the weapon and the pattern are the agent's own and the authority validates everything (alive, weapon in hand,
        /// cooldown on its clock, no swing running, aim consistent); nothing about hits or damage is decided here.
        /// </summary>
        // ------------------------------------------------------------------ archer (ranged undead)

        /// <summary>The archer's presentation clock: phase 1 = the brain's draw (windup), 2 = the release, 3 = lowering the bow.</summary>
        private EnemyAttackPhase ArcherPresentation()
        {
            if (_brain != null && _brain.IsWindingUp)
            {
                float windup = Mathf.Max(0.05f, WindupSeconds);
                return new EnemyAttackPhase(1, windup - _brain.WindupRemaining, windup);
            }
            float since = Time.time - _shotAt;
            if (since >= 0f && since < EnemyAttackPhase.ArcherReleaseSeconds)
                return new EnemyAttackPhase(2, since, EnemyAttackPhase.ArcherReleaseSeconds);
            since -= EnemyAttackPhase.ArcherReleaseSeconds;
            if (since >= 0f && since < RangedRecoverySeconds)
                return new EnemyAttackPhase(3, since, RangedRecoverySeconds);
            return default;
        }

        /// <summary>A caster throws a spell (its own timeline and lob) instead of drawing a bow.</summary>
        public bool IsCaster => data != null && data.IsCaster;

        /// <summary>Seconds after the release before a ranged monster is free again: the bow's lowering, or a caster's own recovery.</summary>
        private float RangedRecoverySeconds => IsCaster ? data.castRecoverySeconds : EnemyAttackPhase.ArcherRecoverySeconds;

        /// <summary>
        /// The launch speed (m/s) a caster's lob needs to carry from <paramref name="from"/> through <paramref name="to"/> leaving at
        /// <paramref name="angleDegrees"/> above the horizontal under <paramref name="gravity"/>; infinity when no speed at that angle reaches it.
        /// </summary>
        public static float LobSpeed(Vector3 from, Vector3 to, float angleDegrees, float gravity)
        {
            Vector3 delta = to - from;
            float dx = new Vector2(delta.x, delta.z).magnitude, dy = delta.y;
            float a = angleDegrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(a);
            float lift = dx * Mathf.Tan(a) - dy;
            if (gravity <= 1e-4f || dx < 0.05f) return 0f;
            if (lift <= 1e-4f) return float.PositiveInfinity;
            return Mathf.Sqrt(gravity * dx * dx / (2f * cos * cos * lift));
        }

        /// <summary>The caster's throw of this attack: 0 overhand, 1 underhand (chosen at the windup start).</summary>
        public int CastVariant => IsCaster && _pendingVariant == 1 && data.castUnderhandAngle > 0f ? 1 : 0;
        /// <summary>The Animator state of the caster's current throw.</summary>
        public string CastStateName => CastVariant == 1 ? "AttackUnderhand" : "Attack";
        /// <summary>The release of the caster's current throw, in normalized clip time.</summary>
        public float CastReleaseFraction => CastVariant == 1 ? data.castUnderhandReleaseFraction : data.castReleaseFraction;

        private void PickCastVariant()
        {
            if (_variantRandom == null) _variantRandom = new System.Random(unchecked(System.Environment.TickCount * 397 + _combatId * 7919));
            _pendingVariant = data.castUnderhandAngle > 0f && _variantRandom.NextDouble() < data.castUnderhandChance ? 1 : 0;
        }

        /// <summary>
        /// The launch angle of the caster's current throw, lowered in steps (to 12 degrees at least) while the top of the lob would not
        /// clear the ceiling over the hand or over the middle of the flight by 0.4 m. Our rule: a lob in a low corridor flattens.
        /// </summary>
        private float CastAngle(Vector3 eye, WeaponData spell)
        {
            float angle = CastVariant == 1 ? data.castUnderhandAngle : data.castLaunchAngle;
            if (angle <= 0f || spell == null) return angle;
            int levelMask = config != null && config.levelMask.value != 0 ? config.levelMask.value : Physics.DefaultRaycastLayers;
            float headroom = 30f;
            Vector3 middle = (eye + _aimPoint) * 0.5f;
            middle.y = Mathf.Max(eye.y, _aimPoint.y);
            foreach (Vector3 from in new[] { eye, middle })
                if (Physics.Raycast(from, Vector3.up, out RaycastHit roof, 30f, levelMask, QueryTriggerInteraction.Ignore))
                    headroom = Mathf.Min(headroom, roof.point.y - eye.y);
            float gravity = ArrowGravity(spell);
            while (angle > 12f)
            {
                float speed = LobSpeed(eye, _aimPoint, angle, gravity);
                float rise = float.IsInfinity(speed) ? 99f : Mathf.Pow(speed * Mathf.Sin(angle * Mathf.Deg2Rad), 2f) / (2f * Mathf.Max(0.1f, gravity));
                if (rise <= headroom - 0.4f) break;
                angle -= 4f;
            }
            return Mathf.Max(12f, angle);
        }

        /// <summary>The caster's throw strength (0..1) between its weapon's slowest and fastest launch for the lob at <see cref="_aimPoint"/>.</summary>
        private float CastCharge(Vector3 eye, WeaponData spell)
        {
            if (!IsCaster || data.castLaunchAngle <= 0f || spell == null || spell.projectileSpeedMin <= 0f) return 1f;
            float speed = LobSpeed(eye, _aimPoint, CastAngle(eye, spell), ArrowGravity(spell));
            float slow = Mathf.Min(spell.projectileSpeedMin, spell.projectileSpeed);
            return float.IsInfinity(speed) ? 1f : Mathf.Clamp01(Mathf.InverseLerp(slow, spell.projectileSpeed, speed));
        }

        /// <summary>The gravity the authority will fly this bow's arrow with (zero when it simulates straight flights).</summary>
        private static float ArrowGravity(WeaponData bow)
        {
            if (bow == null) return 0f;
            if (GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority) && authority is LocalCombatAuthority local && !local.SimulateBallistics)
                return 0f;
            return Mathf.Clamp(bow.projectileGravity, 0f, 100f);
        }

        /// <summary>
        /// Pitch (degrees, positive down, the aim-pose convention) of the flatter launch angle that carries a projectile of
        /// <paramref name="speed"/> under <paramref name="gravity"/> from <paramref name="from"/> through <paramref name="to"/>. False when the
        /// point is out of ballistic reach (the pitch is then the straight line, which falls short).
        /// </summary>
        public static bool TryBallisticPitch(Vector3 from, Vector3 to, float speed, float gravity, out float pitchDegrees)
        {
            Vector3 delta = to - from;
            float dx = new Vector2(delta.x, delta.z).magnitude;
            float dy = delta.y;
            float straight = -Mathf.Atan2(dy, Mathf.Max(dx, 1e-4f)) * Mathf.Rad2Deg;
            if (gravity <= 1e-4f || dx < 0.05f || speed <= 0.1f) { pitchDegrees = straight; return true; }
            float v2 = speed * speed;
            float discriminant = v2 * v2 - gravity * (gravity * dx * dx + 2f * dy * v2);
            if (discriminant < 0f) { pitchDegrees = straight; return false; }
            float tangent = (v2 - Mathf.Sqrt(discriminant)) / (gravity * dx);
            pitchDegrees = -Mathf.Atan(tangent) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>
        /// Looses one arrow at the aim point through the authority (the same validated <see cref="ICombatAuthority.LaunchProjectile"/> a player's
        /// bow uses: alive, ranged weapon in hand, cooldown on the authority clock, origin at this monster's eye, direction equal to its own aim
        /// pose, muzzle not inside a wall). The flight, hit location, shields and walls are the authority's; nothing is decided here.
        /// </summary>
        public bool TryShootArrow(out string reason)
        {
            reason = string.Empty;
            if (IsDead) { reason = "dead"; return false; }
            WeaponData bow = ActiveWeapon;
            if (bow == null || !bow.IsRanged) { reason = "no ranged weapon in hand"; return false; }
            if (!_hasAimPoint) { reason = "no aim point"; return false; }
            if (!GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority)) { reason = "no combat authority"; return false; }
            if (!TryGetAimPose(out Vector3 eye, out float yaw, out float pitch)) { reason = "no aim pose"; return false; }

            Vector3 facing = transform.forward;
            if (Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg, yaw)) > ArcherMaxShotOffFacing)
            { reason = "the aim is not in front of the archer"; LastShotRejectReason = reason; return false; }

            Vector3 direction = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
            int sequence = CombatRegistry.NextSequence(_combatId);
            AttackIntent intent = new AttackIntent(_combatId, Kind, bow, CastCharge(eye, bow), eye, direction, Mathf.Max(1f, bow.rangedRange), sequence, Time.time);
            if (!authority.LaunchProjectile(intent))
            {
                reason = authority is LocalCombatAuthority local && !string.IsNullOrEmpty(local.LastAttackRejectReason)
                    ? local.LastAttackRejectReason : "the authority refused the arrow";
                LastShotRejectReason = reason;
                return false;
            }

            _shotAt = Time.time;
            ArrowsLoosed++;
            SwingsBegun++;
            LastShotRejectReason = string.Empty;
            return true;
        }

        public bool TryBeginAttack(Vector3 flatDirection, out string reason)
        {
            reason = string.Empty;
            if (IsDead) { reason = "dead"; return false; }

            WeaponData weapon = ActiveWeapon;
            if (weapon == null) { reason = "no attack weapon in hand"; return false; }
            if (!weapon.UsesSweptMelee) { reason = "the attack weapon has no swing pattern"; return false; }
            if (!GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority)) { reason = "no combat authority"; return false; }
            if (IsSwinging) { reason = "a swing is already running"; return false; }

            flatDirection.y = 0f;
            _latchedDirection = flatDirection.sqrMagnitude < 0.0001f ? TelegraphDirection() : flatDirection.normalized;
            if (!EnemyAttackChoice.IsValid(_pendingVariant, AttackVariantCount)) _pendingVariant = 0;
            _swingLatched = true;
            TryGetAimPose(out _, out float yaw, out float pitch);

            // Same per-combat-id allocator the player's components use, so an enemy that ever carries two attack sources
            // cannot collide with itself.
            int sequence = CombatRegistry.NextSequence(_combatId);
            // The pattern index is the server brain's choice; the authority validates it against the weapon's patterns.
            int variant = _pendingVariant;
            MeleeSwingIntent intent = new MeleeSwingIntent(_combatId, weapon.weaponId, variant, 0, yaw, pitch, sequence);

            if (!authority.TryBeginMeleeSwing(intent, out int swingId, out reason))
            {
                _swingLatched = false;
                LastAttackWhiffed = true;
                _whiffTimer = 0.22f;
                return false;
            }

            _swingId = swingId;
            _swingVariant = variant;
            _swingResolved = false;
            _swingPhase = SwingPhase.Windup;
            LastSwingId = swingId;
            SwingsBegun++;
            LastAttackWhiffed = false;
            return true;
        }

        /// <summary>
        /// Reads the authority's state of the running swing. When its active phase is over (or the swing was stopped by a wall)
        /// with no hit, the attack counts as a whiff (flash + <see cref="LastAttackWhiffed"/>); a swing that ended abnormally (the
        /// monster died or lost its weapon) is not a whiff. The swing is forgotten once the authority calls it finished.
        /// </summary>
        private void PollSwing()
        {
            if (_swingId == 0) return;

            if (!GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority)
                || !authority.TryGetMeleeSwingStatus(_swingId, out MeleeSwingStatus status))
            {
                _swingId = 0;
                _swingLatched = false;
                return;
            }

            _swingPhase = status.Phase;

            if (!_swingResolved && (status.Phase == SwingPhase.Recovery || status.Finished))
            {
                _swingResolved = true;
                bool aborted = status.Finished && status.EndReason != SwingEndReason.Completed && status.EndReason != SwingEndReason.WallStop;
                if (status.Hits.Count == 0 && !aborted)
                {
                    LastAttackWhiffed = true;
                    _whiffTimer = 0.22f;
                }
            }

            if (status.Finished)
            {
                _swingId = 0;
                _swingLatched = false;
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 1.15f, 0.4f);

            if (data == null) return;
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.35f);
            Gizmos.DrawWireSphere(transform.position, data.sightRange);
        }
    }
}
