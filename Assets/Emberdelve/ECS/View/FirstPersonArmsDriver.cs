using UnityEngine;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using UnityEngine.Rendering;

namespace Emberdelve.Player
{
    /// <summary>
    /// V3c/V3d: drives the first-person arms (a Humanoid mannequin with an arms-only skinned mesh, human skin and gambeson sleeves,
    /// built by the editor from the Quaternius rig) of the LOCAL player. Presentation only, like <c>EnemyVisualDriver</c>: it reads the
    /// state the client already has (ground speed, the guard state, the weapon rig's pose, the damage events of the player's health)
    /// and never changes damage, hit volumes, swing trajectories, timings or messages.
    ///
    /// V3d: the arms no longer play third-person clips for a swing. The Animator only supplies a calm idle base pose; every frame (after
    /// the <see cref="WeaponVisualRig"/> has placed the weapon from the ISwingPose clock - windup, active, recovery, riposte strikes
    /// and the guard pose alike) a two-bone solver (<see cref="SolveArm"/>) puts the right hand on that pose and the left hand on the shield
    /// (rest / raised) or on the second grip of a two-handed weapon. The blade orientation is the rig's own (the yaw, pitch and roll of the
    /// pattern), the hand position is the rig's base position brought to arm's reach (<see cref="ViewHand"/>) and kept inside the camera
    /// frustum (<see cref="ClampToView"/>), because the pattern base travels up to a metre from the eye. The solver is a plain method so
    /// edit-mode tests and the evidence renderer pose the very same arms the game shows.
    ///
    /// The weapon model hangs under the right hand grip (<see cref="gripRight"/>), a shield under the left one (<see cref="gripLeft"/>).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class FirstPersonArmsDriver : MonoBehaviour
    {
        // Animator contract (the controller is built by EmberdelveFirstPersonArms with exactly these names).
        public const string SpeedParameter = "Speed";
        public const string WalkPlaybackParameter = "WalkPlayback";
        public const string SwingSpeedParameter = "SwingSpeed";
        public const string BlockParameter = "Block";
        public const string SwingHorizontalTrigger = "SwingHorizontal";
        public const string SwingOverheadTrigger = "SwingOverhead";
        public const string ThrustTrigger = "Thrust";
        public const string HitReactTrigger = "HitReact";

        /// <summary>Animator layer 1 (avatar mask: left arm and fingers) plays the shield guard of the off hand; its weight is 1 while a shield is held, 0 otherwise.</summary>
        public const int OffHandLayer = 1;

        public const string IdleState = "Idle";
        public const string WalkState = "Walk";
        public const string SwingHorizontalState = "SwingHorizontal";
        public const string SwingOverheadState = "SwingOverhead";
        public const string ThrustState = "Thrust";
        public const string BlockState = "Block";
        public const string HitReactState = "HitReact";

        public static readonly string[] StateNames = { IdleState, WalkState, SwingHorizontalState, SwingOverheadState, ThrustState, BlockState, HitReactState };

        /// <summary>Name of the clip (a project copy of the library take) of each controller state.</summary>
        public static string SwingClipName(string state) => "FP_" + state;

        // ---- the viewmodel layout (metres, aim frame: right, up, forward) --------------------------------

        /// <summary>The arms mannequin is scaled up so that its arms (0.55 m) reach the compressed swing arc.</summary>
        public const float ModelScale = 1.3f;

        /// <summary>Where the middle of the two shoulders sits in the aim frame (behind the eye plane's visible cone, below the eye).</summary>
        public static readonly Vector3 ShoulderCenter = new Vector3(0f, -0.34f, 0.06f);

        /// <summary>The right hand at the pattern's rest base is shown here; offsets from the rest base are scaled by <see cref="HandScale"/>.</summary>
        public static readonly Vector3 HandCenter = new Vector3(0.22f, -0.15f, 0.40f);
        public static readonly Vector3 HandScale = new Vector3(0.62f, 0.52f, 0.5f);
        /// <summary>The pattern's guard base (every melee pattern authors the same rest base).</summary>
        public static readonly Vector3 PatternRest = new Vector3(0.26f, -0.20f, 0.30f);

        /// <summary>
        /// Cosmetic sword ready pose of the first-person hand (aim frame) and its blade direction (rig frame, blade along forward):
        /// the fist low on the right, the blade held up and leaning a little left, between our earlier forward-leaning pose and the
        /// reference's upright one (owner's pick "ready C", 6 Dec 2026, from EmberdelvePoseVariants; reference numbers in
        /// Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md, section 3).
        /// </summary>
        public static readonly Vector3 SwordReadyHand = new Vector3(0.24f, -0.32f, 0.46f);
        public static readonly Quaternion SwordReadyRotation = Quaternion.Euler(-55f, -14f, 0f);
        public static readonly Quaternion ShieldGuardSwordRotation = Quaternion.Euler(-20f, -20f, 0f);
        /// <summary>Where the sword hand goes while a shield blocks: down and to the right, out of the frame (the shield alone is seen).</summary>
        public static readonly Vector3 SwordShieldGuardHand = new Vector3(0.40f, -0.70f, 0.36f);
        public static readonly Quaternion SwordShieldGuardRotation = Quaternion.Euler(15f, 35f, 0f);

        // ---- the shield (aim frame; the pose of the shield MODEL ROOT, the fist is placed on its strap) ----
        /// <summary>Shield at rest: low on the left, only its upper part rises into the frame, the face turned a little towards the view.</summary>
        public static readonly Vector3 ShieldRestRoot = new Vector3(-0.43f, -0.61f, 0.34f);
        public static readonly Vector3 ShieldRestEuler = new Vector3(12f, -20f, -18f);
        /// <summary>Shield while the sword swings: dropped out of the frame below the left edge.</summary>
        public static readonly Vector3 ShieldLoweredRoot = new Vector3(-0.56f, -1.10f, 0.40f);
        public static readonly Vector3 ShieldLoweredEuler = new Vector3(30f, -25f, -25f);
        /// <summary>The fist sits this far from the strap (shield-local, -Z faces the eye): low on the shield's back, below the frame, so
        /// the shield is seen and the hand is not.</summary>
        public static readonly Vector3 ShieldHandBehind = new Vector3(0f, -0.24f, -0.05f);
        public static readonly Quaternion ShieldGripLocal = Quaternion.Euler(90f, -25f, 90f);
        /// <summary>Where the left fist (strap) is at rest, aim frame (derived from the rest pose of the shield).</summary>
        public static Vector3 ShieldRest => ShieldRestRoot + Quaternion.Euler(ShieldRestEuler) * (ShieldHandBehind - GuardShieldPose.Mount);

        /// <summary>Block entry is a quick snap (about 0.14 s), the return to rest slower (about 0.3 s).</summary>
        public const float GuardRaiseRate = 7f, GuardLowerRate = 3.3f;
        /// <summary>The shield drops while the sword attacks and comes back after the combo.</summary>
        public const float ShieldDropRate = 4.5f, ShieldReturnRate = 2.6f;

        /// <summary>Elbow hints (aim frame): below and a little outwards.</summary>
        private static readonly Vector3 RightPole = new Vector3(0.7f, -1f, -0.4f);
        private static readonly Vector3 SwingPole = new Vector3(0.12f, -1f, -0.15f);
        private static readonly Vector3 LeftPole = new Vector3(-0.7f, -1f, -0.4f);
        private static Material _guardDirectionMaterial;
        private static Mesh _guardDirectionMesh;

        /// <summary>The weapon rig's blade runs along its forward; a model grip has the tip on +Y and the flat face on +Z.</summary>
        public static readonly Quaternion GripFromRig = Quaternion.Euler(90f, 0f, 0f);

        /// <summary>The shield model is shown a little smaller than its world size so that it frames the view instead of filling it.</summary>
        /// <summary>Sideways shift of a held weapon in the grip so the handle sits in the middle of the palm.</summary>
        public const float HeldPalmCentre = 0.05f;
        public const float ShieldScale = GuardShieldPose.Scale / ModelScale; // same world size as the authority shape under the scaled arms
        // The kite shield's rear straps sit above its geometric centre.
        public static readonly Vector3 ShieldMountOffset = new Vector3(0f, -0.1415f, 0f);

        /// <summary>
        /// Sword swings in first person (the Dark and Darker look): the hand follows the pattern on a wide arc close to the camera, and
        /// outside the damaging phase it leaves the frame (down/outwards for slashes, up for an overhead), so a combo shows the strikes
        /// sweeping through the view and nothing in between. Pattern offsets from the rest base are scaled by <see cref="SwingScale"/>.
        /// </summary>
        public static readonly Vector3 SwingScale = new Vector3(1.0f, 0.6f, 0.2f);
        public static readonly Vector3 SwingCenter = new Vector3(0.22f, -0.26f, 0.40f);
        public const float SwingOutward = 0.16f, SwingOffscreenDown = 0.26f, SwingOffscreenUp = 0.36f;
        /// <summary>The drawn blade is lifted this much (degrees, about its own right axis) while swinging, so it crosses the view instead of pointing at the horizon.</summary>
        public const float SwingBladeLift = 28f;
        /// <summary>The drawn blade trails the hand's sideways motion (degrees of yaw per m/s of the pattern base, and the limit), so a slash
        /// reads as a sweep across the view rather than a sword carried sideways upright.</summary>
        public const float SwingTrailGain = 14f, SwingTrailMax = 65f;
        /// <summary>Two-handed swords keep the framed swing (hand lowered a little, never below / beside these limits, aim frame).</summary>
        public const float TwoHandedSwingLowering = 0.05f, TwoHandedSwingFloorY = -0.27f, TwoHandedSwingMinX = -0.12f, TwoHandedSwingMaxX = 0.34f;

        /// <summary>Cosmetic orientation of the drawn blade while swinging: trailing yaw about the aim frame's up, and a lift of flat (slashing) blades.</summary>
        public static Quaternion SwingBladeRotation(Quaternion localRotation, float trail, float weight)
        {
            float flat = Mathf.Clamp01(1f - Mathf.Abs((localRotation * Vector3.forward).y) / 0.6f);
            return Quaternion.AngleAxis(trail * weight, Vector3.up) * localRotation * Quaternion.Euler(-SwingBladeLift * flat * weight, 0f, 0f);
        }

        public static float TrailFromVelocity(float baseVelocityX) => Mathf.Clamp(-baseVelocityX * SwingTrailGain, -SwingTrailMax, SwingTrailMax);

        public static Vector3 SwingHand(Vector3 localBase, float strike)
        {
            Vector3 hand = SwingCenter + Vector3.Scale(localBase - PatternRest, SwingScale);
            float away = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(strike));
            hand.x += Mathf.Clamp((hand.x - 0.08f) / 0.15f, -1f, 1f) * SwingOutward * away;
            float vertical = Mathf.Clamp((hand.y - 0.05f) / 0.15f, -1f, 1f);
            hand.y += (vertical > 0f ? vertical * SwingOffscreenUp : vertical * SwingOffscreenDown) * away;
            hand.z = Mathf.Max(hand.z, 0.25f);
            return hand;
        }

        public const float MinModelScale = 0.8f;
        public const float MaxModelScale = 0.92f;
        /// <summary>Fraction of the half field of view the hand may use before it is pulled back inside.</summary>
        public const float FrustumFill = 0.9f;

        /// <summary>Walk clip speed reference (kept for the controller).</summary>
        private const float WalkReferenceSpeed = 3.5f;

        [SerializeField] private Animator animator;
        [SerializeField] private Transform gripRight;
        [SerializeField] private Transform gripLeft;
        [SerializeField] private float supportGripRoll;
        [SerializeField] private bool alignWristToGrip;
        [SerializeField] private float modelScale = ModelScale;
        /// <summary>The arms scale the held weapons were authored against; a smaller arms model keeps the weapon the same world size.</summary>
        private const float ReferenceArmsScale = 1.4f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private float HeldScale => WeaponScale * (ReferenceArmsScale / modelScale);
#endif
        [SerializeField] private FpGripPose gripPoseOverride;
        [Tooltip("Where the arms root sits relative to the aim frame (camera pivot) when nothing is in front of the player.")]
        [SerializeField] private Vector3 restPosition = Vector3.zero;
        [Tooltip("Distance in front of the camera the weapon may reach before the arms are pushed back (a stand-in for a separate viewmodel camera).")]
        [SerializeField] private float wallReach = 1.1f;
        [SerializeField] private float maxWallPush = 0.45f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private WeaponViewModelSet _set;
        private IPreviewBody _preview;
        private IPreviewBody _rig => _preview?.Actor() != null ? _preview : null;
        private EquippedArmorView _gloves;
#endif
        [Tooltip("Draw an equipped Hands item over these arms. Off for arms whose gloves are part of the mesh (class arms).")]
        [SerializeField] private bool drawWornGloves = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Camera _camera;
        private Transform _frame;
        private WeaponVisualRig _visual;
        private IPreviewMelee _melee;
        private IPreviewHealth _health;
        private GameObject _mainHand;
        private GameObject _offHand;
        private GameObject _guardDirectionMarker;
        private IWeaponPose _mainData;
        private WeaponViewModelSet.Entry _mainEntry;
        private float _bladeLength;
        private Vector3 _lastRigPosition;
        private float _speed;
        private float _swingEnd;
        private float _push;
        private int _levelMask;
        private bool _blockHeld;
        private bool _hasWeaponModel;
        private float _guardBlend;
        private bool _hasPresentedPose;
        private Vector3 _presentedBase, _guardFromBase;
        private Quaternion _presentedRotation = Quaternion.identity, _guardFromRotation = Quaternion.identity;
        private float _guardChangedAt = float.NegativeInfinity;
        private const float GuardTransitionSeconds = 0.14f;
        private float _bobPhase;
        private Vector3 _joltRight;
        private Vector3 _joltLeft;
        private Transform _upperR, _lowerR, _handR, _upperL, _lowerL, _handL;
        // The shoulder girdle: collar bones (optional on a rig) and the turn of the whole upper body with a swing.
        private Transform _clavR, _clavL;
        private Quaternion _clavRestR, _clavRestL, _modelRestRotation;
        private bool _girdleRestKnown;
        private float _girdleYaw;

        public Animator Animator => animator;
        public Transform GripRight => gripRight;
        public Transform GripLeft => gripLeft;
        public Transform SupportGrip => _leftWeaponGrip;
        public GameObject MainHandModel => _mainHand;
        public GameObject OffHandModel => _offHand;
        public bool HasWeaponModel => _hasWeaponModel;
        public bool IsSwinging => Time.time < _swingEnd || (_visual != null && _visual.IsSwinging);
        public bool BlockHeld => _blockHeld;
        public float WallPush => _push;
        /// <summary>True while a shield model is in the left hand and the left arm is posed on it.</summary>
        public bool ShieldShown => _offHand != null && _offHand.activeInHierarchy;
        /// <summary>Scale applied to the main hand model so that its blade matches the damage segment (clamped).</summary>
        public float WeaponScale { get; private set; } = 1f;

        /// <summary>U5B: the second hand of a two-handed weapon sits this far (metres at model scale 1) behind the right grip, along the weapon's own long axis.</summary>
        public const float SecondGripOffset = 0.16f;

        /// <summary>
        /// Creates the arms for the local player under <paramref name="anchor"/> (the weapon anchor of the look pivot), or returns null
        /// when this rig is not the local, camera-carrying player (clones for other players, servers and tools get none) or the
        /// data asset / prefab is missing. Nothing is created outside play mode.
        /// </summary>
        public static FirstPersonArmsDriver Create(Transform anchor, IPreviewBody rig, Camera camera, WeaponViewModelSet set, string classId = null)
        {
            GameObject prefab = set != null ? set.ArmsFor(classId) : null;
            if (anchor == null || rig == null || prefab == null) return null;
            if (!Application.isPlaying || !rig.IsLocallyControlled) return null;
            if (camera == null || !camera.isActiveAndEnabled) return null;

            GameObject instance = Instantiate(prefab, anchor, false);
            instance.name = "FirstPersonArms";
            FirstPersonArmsDriver driver = instance.GetComponent<FirstPersonArmsDriver>();
            if (driver == null) { Destroy(instance); return null; }
            driver.Bind(rig, camera, set);
            return driver;
        }

        public void Bind(IPreviewBody rig, Camera camera, WeaponViewModelSet set)
        {
            _preview = rig;
            _drink = PotionDrinkPresentation.Ensure(rig);
            _camera = camera;
            _set = set;
            _levelMask = LayerMask.GetMask(Emberdelve.Components.LegacyLayers.Level);
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            if (drawWornGloves)
            {
                _gloves = GetComponent<EquippedArmorView>() ?? gameObject.AddComponent<EquippedArmorView>();
                _gloves.Bind(rig != null ? rig.Armor : null, handsOnly: true);
                _gloves.Refresh();
            }
            transform.localPosition = restPosition;
            transform.localRotation = Quaternion.identity;
            if (rig != null) _lastRigPosition = rig.Actor().transform.position;
            var aim = rig != null ? PreviewScene.AimTransform(rig) : null;
            _frame = aim != null ? aim : (camera != null ? camera.transform : transform.parent);

            if ((_health as Component) != null) _health.Damaged -= OnDamaged;
            _health = rig != null ? rig.Vitals : null;
            if ((_health as Component) != null) _health.Damaged += OnDamaged;
        }

        /// <summary>The weapon rig whose pose the right hand follows (rebuilt by the loadout whenever the weapon changes).</summary>
        public void SetVisual(WeaponVisualRig visual)
        {
            _visual = visual;
            if (_visual != null) _visual.ExternalTrail = true;
        }

        private SwingTrail _trail;
        private bool _trailOn;
        private float _swingWeight, _strikeBlend, _shieldLower, _swingTrail, _lastSwingBaseX;

        /// <summary>The swing ribbon follows the sword the player actually sees, not the far damage segment.</summary>
        private void UpdateViewTrail()
        {
            bool active = _visual != null && _visual.InActivePhase && _mainHand != null && gripRight != null && _mainEntry != null;
            if (active)
            {
                if (!_trailOn)
                {
                    if (_trail == null) _trail = SwingTrail.Create();
                    _trail.SetSpace(_camera != null ? _camera.transform : null);
                    _trail.Begin(_visual.ActiveTrailMaterial);
                    _trailOn = true;
                }
                float length = Mathf.Max(0.2f, _mainEntry.length * WeaponScale);
                Vector3 grip = gripRight.position, along = gripRight.up;
                _trail.Add(grip + along * (length * 0.82f), grip + along * length);
            }
            else if (_trailOn)
            {
                if (_trail != null) _trail.EndStroke();   // the ribbon lives under the camera and goes with it
                _trailOn = false;
            }
        }

        private void OnDestroy()
        {
            _fingerPoseHandler?.Dispose();
            if ((_health as Component) != null) _health.Damaged -= OnDamaged;
        }

        /// <summary>Puts the models of the held weapons into the hands. Returns true when the main hand weapon has a model.</summary>
        private IHeldItem _utilityItem;
        private PotionDrinkPresentation _drink;
        private float _drinkRaise;
        private PotionBottleVisual _bottle;
        private BandageVisual _bandage;
        public bool SetUtility(IHeldItem item)
        {
            SetWeapons(null, null);
            _utilityItem=item;
            if (item == null || gripRight == null) return false;
            _mainHand=HandheldUtilityVisual.Create(item,gripRight);
            _bottle = _mainHand != null ? _mainHand.GetComponent<PotionBottleVisual>() : null;
            _bandage = _mainHand != null ? _mainHand.GetComponent<BandageVisual>() : null;
            if (_bottle != null) _mainHand.transform.localPosition = new Vector3(0f, -.055f, 0f);
            _drinkRaise = 0f;
            if (_mainHand != null) SetLayerRecursive(_mainHand,LayerMask.NameToLayer("Ignore Raycast"));
            _hasWeaponModel=_mainHand != null;
            return _hasWeaponModel;
        }

        public bool SetWeapons(IWeaponPose main, IWeaponPose off)
        {
            _utilityItem=null;
            _bottle = null;
            _bandage = null;
            _drinkRaise = 0f;
            DestroyHeld(ref _mainHand);
            DestroyHeld(ref _offHand);
            DestroyHeld(ref _guardDirectionMarker);
            _hasWeaponModel = false;
            _weaponGripsCalibrated = false;
            _hasPresentedPose = false;
            _guardChangedAt = float.NegativeInfinity;
            _mainData = main;
            _mainEntry = null;
            _bladeLength = 0f;
            WeaponScale = 1f;

            if (_set != null && main != null && !main.IsRanged)
            {
                WeaponViewModelSet.Entry entry = _set.Find(main.weaponId);
                if (entry != null && gripRight != null)
                {
                    _mainHand = Hold(entry, gripRight, "Held_" + main.weaponId);
                    _hasWeaponModel = _mainHand != null;
                    _mainEntry = entry;
                    _bladeLength = DamageBladeLength(main);
                    WeaponScale = ModelScaleFor(_bladeLength, entry.length);
                    if (_mainHand != null) _mainHand.transform.localScale = Vector3.one * HeldScale;
                    if (_mainHand != null) _mainHand.transform.localPosition = new Vector3(HeldPalmCentre, -GuardHoldShift(main.weaponId) * HeldScale, 0f);
                    if (_mainHand != null && main.CanBlock) _guardDirectionMarker = CreateGuardDirectionMarker(_mainHand.transform);
                }
            }

            // A two-handed weapon is held with both hands: no shield, whatever the off hand slot says.
            bool twoHanded = main != null && main.twoHanded;
            WeaponViewModelSet.Entry shield = _set != null && off != null && off.IsShield && !twoHanded ? _set.Find(off.weaponId) : null;
            if (shield != null && gripLeft != null) _offHand = Hold(shield, gripLeft, "Held_" + off.weaponId);

            UpdateGuardDirectionMarker();
            ApplyBlockClip(_offHand != null);
            return _hasWeaponModel || (main != null && (main.weaponId == "hollow_bow" || main.CanCrossbowGuard));
        }

        /// <summary>The length of the damage segment of the weapon's first melee pattern (what the Sweep_Edge bar used to show).</summary>
        public static float DamageBladeLength(IWeaponPose weapon)
        {
            if (weapon == null) return 0f;
            ISwingPose[] patterns = weapon.swingPatterns;
            if (patterns != null)
            {
                for (int i = 0; i < patterns.Length; i++) if (patterns[i] != null) return patterns[i].BladeLength(weapon);
            }

            return 0f;
        }

        /// <summary>
        /// How far (prefab units, along the blade) the model is slid down through the grip so the fist sits where it belongs on the handle.
        /// Measured from each model's mesh (Meshy models, 25 Nov 2026). Short sword: pommel to -0.024, handle to 0.076, guard above;
        /// the fist (about 0.09 wide) is centred on the handle at 0.026. Rapier: handle -0.053..0.085 under the quillon block, centre 0.016.
        /// Two-hander: handle -0.13..0.18; the main hand stays 0.10 up, just under the guard, so the second hand also lands on the handle.
        /// </summary>
        public static float GuardHoldShift(string weaponId)
        {
            switch (weaponId)
            {
                case "ashen_short_sword": return 0.026f;
                case "ember_rapier": return 0.016f;
                case "two_handed_sword": return 0.10f;
                default: return 0f;
            }
        }

        public static float ModelScaleFor(float damageLength, float modelLength)
        {
            if (modelLength <= 0.01f || damageLength <= 0.01f) return 1f;
            return Mathf.Clamp(damageLength / modelLength, MinModelScale, MaxModelScale);
        }

        private GameObject Hold(WeaponViewModelSet.Entry entry, Transform grip, string name)
        {
            GameObject held = Instantiate(entry.prefab, grip, false);
            held.name = name;
            held.transform.localPosition = Vector3.zero;
            held.transform.localRotation = Quaternion.identity;
            Collider[] colliders = held.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (Application.isPlaying) Destroy(colliders[i]); else DestroyImmediate(colliders[i]);
            }
            SetLayerRecursive(held, LayerMask.NameToLayer("Ignore Raycast"));
            return held;
        }

        /// <summary>Small camera-visible arrow on block-capable blades; points along the same local blade axis as the guard pose.</summary>
        private static GameObject CreateGuardDirectionMarker(Transform weapon)
        {
            if (weapon == null) return null;
            if (_guardDirectionMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Color");
                if (shader == null) shader = Shader.Find("Standard");
                if (shader == null) return null;
                _guardDirectionMaterial = new Material(shader)
                {
                    name = "Emberdelve_GuardDirection",
                    hideFlags = HideFlags.HideAndDontSave,
                    color = new Color(1f, 0.68f, 0.18f, 1f)
                };
                if (_guardDirectionMaterial.HasProperty("_BaseColor")) _guardDirectionMaterial.SetColor("_BaseColor", _guardDirectionMaterial.color);
                if (_guardDirectionMaterial.HasProperty("_EmissionColor"))
                {
                    _guardDirectionMaterial.SetColor("_EmissionColor", _guardDirectionMaterial.color);
                    _guardDirectionMaterial.EnableKeyword("_EMISSION");
                }
            }

            GameObject marker = new GameObject("Guard_Direction_Marker");
            marker.transform.SetParent(weapon, false);
            MeshFilter filter = marker.AddComponent<MeshFilter>();
            MeshRenderer renderer = marker.AddComponent<MeshRenderer>();
            if (_guardDirectionMesh == null)
            {
                _guardDirectionMesh = new Mesh { name = "Emberdelve_GuardDirectionArrow", hideFlags = HideFlags.HideAndDontSave };
                _guardDirectionMesh.vertices = new[]
                {
                    new Vector3(0.032f, 0.16f, 0.045f), new Vector3(0.052f, 0.16f, 0.045f),
                    new Vector3(0.032f, 0.34f, 0.045f), new Vector3(0.052f, 0.34f, 0.045f),
                    new Vector3(0.012f, 0.32f, 0.045f), new Vector3(0.042f, 0.43f, 0.045f), new Vector3(0.072f, 0.32f, 0.045f)
                };
                _guardDirectionMesh.triangles = new[] { 0, 1, 2, 1, 3, 2, 4, 6, 5 };
                _guardDirectionMesh.RecalculateNormals();
                _guardDirectionMesh.RecalculateBounds();
            }
            filter.sharedMesh = _guardDirectionMesh;
            renderer.sharedMaterial = _guardDirectionMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            marker.SetActive(false);
            return marker;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (layer < 0) return;
            Transform[] all = go.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++) all[i].gameObject.layer = layer;
        }

        private void DestroyHeld(ref GameObject held)
        {
            if (held != null)
            {
                held.SetActive(false); // a Destroy is deferred to the end of the frame: the old model must not be seen or counted until then
                if (Application.isPlaying) Destroy(held); else DestroyImmediate(held);
            }
            held = null;
        }

        private void ApplyBlockClip(bool shieldHeld)
        {
            if (animator != null && animator.layerCount > OffHandLayer) animator.SetLayerWeight(OffHandLayer, shieldHeld ? 1f : 0f);
        }

        // ---- the state the client already has ----------------------------------------------------------

        /// <summary>A swing of this kind starts and lasts <paramref name="totalSeconds"/>: the hand follows the weapon rig, which has the same clock; this only marks the swing for IsSwinging.</summary>
        public void PlaySwing(SwingKind kind, float totalSeconds)
        {
            _swingEnd = Time.time + Mathf.Max(0.05f, totalSeconds);
        }

        /// <summary>The authority stopped the swing at a wall: the rig eases back to the guard pose and the hand follows.</summary>
        public void PlayRecoil()
        {
            _swingEnd = 0f;
        }

        public void SetBlock(bool held)
        {
            if (held != _blockHeld && _hasPresentedPose)
            {
                _guardFromBase = _presentedBase;
                _guardFromRotation = _presentedRotation;
                _guardChangedAt = Time.time;
            }
            _blockHeld = held;
            UpdateGuardDirectionMarker();
        }

        private void UpdateGuardDirectionMarker()
        {
            if (_guardDirectionMarker != null)
                _guardDirectionMarker.SetActive(_blockHeld && _offHand == null && (_rig == null || !_rig.GuardHasShield));
        }

        private void OnDamaged(DamageInfo damage)
        {
            Vector3 away = Vector3.zero;
            if (_frame != null && damage.SourcePosition != Vector3.zero)
            {
                Vector3 toSource = _frame.InverseTransformDirection(damage.SourcePosition - _frame.position);
                toSource.y = 0f;
                if (toSource.sqrMagnitude > 1e-4f) away = -toSource.normalized;
            }

            if (damage.Blocked)
            {
                PlayConfirmedBlockImpact(_rig != null && _rig.GuardHasShield);
                return;
            }

            if (damage.Amount <= 0f) return;
            AddJolt(new Vector3(away.x * 0.05f, -0.035f, -0.045f), false);
            AddJolt(new Vector3(away.x * 0.05f, -0.035f, -0.045f), true);
        }

        /// <summary>Presentation only: called from authoritative damage feedback, including the network hit report.</summary>
        public void PlayConfirmedBlockImpact(bool shieldBlock)
        {
            if (!shieldBlock && _visual != null) _visual.PlayBlockImpact();
            AddJolt(new Vector3(0f, 0.03f, -0.095f), shieldBlock);   // a held block never breaks: the shield/blade is only knocked back a little
        }

        /// <summary>A short camera-relative push of a hand (decays in a third of a second).</summary>
        public void AddJolt(Vector3 aimFrameImpulse, bool leftHand)
        {
            if (leftHand) _joltLeft += aimFrameImpulse; else _joltRight += aimFrameImpulse;
            _joltLeft = Vector3.ClampMagnitude(_joltLeft, 0.12f);
            _joltRight = Vector3.ClampMagnitude(_joltRight, 0.12f);
        }

        private void Update()
        {
            if (animator == null || _rig == null) return;
            if (!_rig.IsLocallyControlled) { Destroy(gameObject); return; }

            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            // A held attack button keeps the combo's end pose between steps; released, the weapon goes straight back to rest.
            if (_visual != null)
            {
                if ((_melee as Component) == null) _melee = _rig.Actor().GetComponentInChildren<IPreviewMelee>();
                bool input = _rig.GameplayInputEnabled && !_rig.IsDead;
                _visual.ChainInputHeld = input && (_rig.PrimaryHeld || _rig.PrimaryPressed || ((_melee as Component) != null && _melee.HasQueuedPress));
            }
            Vector3 delta = _rig.Actor().transform.position - _lastRigPosition;
            _lastRigPosition = _rig.Actor().transform.position;
            delta.y = 0f;
            float measured = Mathf.Min(12f, delta.magnitude / dt); // a teleport / respawn is not a sprint
            _speed = Mathf.Lerp(_speed, measured, 1f - Mathf.Exp(-12f * dt));
            animator.speed = 0f; // the base pose is frozen: no clip motion at all, the only idle motion is the slow procedural breathing below
            animator.SetFloat(SpeedParameter, 0f); // the base pose stays the calm idle: walking is the procedural bob below
            animator.SetFloat(WalkPlaybackParameter, Mathf.Clamp(_speed / WalkReferenceSpeed, 0.6f, 1.8f));
        }

        private float _bowDraw;
        private Transform _leftWeaponGrip;
        private bool _weaponGripsCalibrated;


        private void LateUpdate()
        {
            if (_camera == null) return;
            _gloves?.Refresh();
            float dt = Time.deltaTime;

            // Camera clipping: a ray along the view; when level geometry is closer than the weapon's reach the arms step back.
            Transform view = _camera.transform;
            float target = 0f;
            if (_levelMask != 0 && Physics.Raycast(view.position, view.forward, out RaycastHit hit, wallReach, _levelMask, QueryTriggerInteraction.Ignore))
                target = Mathf.Clamp(wallReach - hit.distance, 0f, maxWallPush);

            _push = Mathf.MoveTowards(_push, target, 3f * dt);
            transform.localPosition = restPosition;

            // Walk bob and idle breathing (procedural, aim frame).
            float walk = Mathf.Clamp01(_speed / WalkReferenceSpeed);
            _bobPhase += dt * (4.5f + 5f * walk);
            Vector3 bob = new Vector3(Mathf.Sin(_bobPhase * 0.5f) * 0.012f, -Mathf.Abs(Mathf.Sin(_bobPhase * 0.5f)) * 0.014f, 0f) * walk;
            float breath = Mathf.Sin(Time.time * 1.7f);
            bob += new Vector3(0f, breath * 0.005f, breath * 0.003f); // light breathing, the whole idle
            bob += new Vector3(0f, _push * 0.25f, -_push);

            float decay = Mathf.Exp(-9f * dt);
            _joltRight *= decay;
            _joltLeft *= decay;

            // The right hand follows the weapon rig (its pose is the true swing / guard pose); the guard raises the shield.
            Transform frame = _frame != null ? _frame : view;
            Vector3 localBase = PatternRest;
            Quaternion localRotation = WeaponVisualRig.ReadyRotation;
            if (_visual != null)
            {
                localBase = frame.InverseTransformPoint(_visual.transform.position);
                localRotation = Quaternion.Inverse(frame.rotation) * _visual.transform.rotation;
            }

            bool swinging = _visual != null && (_visual.IsSwinging || _visual.IsChainHolding);
            _swingWeight = Mathf.MoveTowards(_swingWeight, swinging ? 1f : 0f, (swinging ? 10f : 6f) * dt);
            float baseVelocityX = (localBase.x - _lastSwingBaseX) / dt;
            _lastSwingBaseX = localBase.x;
            float trailTarget = swinging ? TrailFromVelocity(baseVelocityX) : 0f;
            _swingTrail = Mathf.Lerp(_swingTrail, trailTarget, 1f - Mathf.Exp(-20f * dt));
            bool striking = _visual != null && _visual.InActivePhase;
            _strikeBlend = Mathf.MoveTowards(_strikeBlend, striking ? 1f : 0f, 14f * dt);
            bool dropShield = swinging && !_blockHeld;
            _shieldLower = Mathf.MoveTowards(_shieldLower, dropShield ? 1f : 0f, (dropShield ? ShieldDropRate : ShieldReturnRate) * dt);
            float guardTarget = _blockHeld ? 1f : 0f;
            _guardBlend = Mathf.MoveTowards(_guardBlend, guardTarget, (guardTarget > _guardBlend ? GuardRaiseRate : GuardLowerRate) * dt);
            // Ease only the rendered hands when entering/leaving guard. The weapon rig also
            // supplies the authority's guard volume, so its transform must remain immediate.
            if (_visual == null || !(_visual.IsSwinging || _visual.IsChainHolding))
            {
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.time - _guardChangedAt) / GuardTransitionSeconds));
                localBase = Vector3.Lerp(_guardFromBase, localBase, blend);
                localRotation = Quaternion.Slerp(_guardFromRotation, localRotation, blend);
            }
            else _guardChangedAt = float.NegativeInfinity;
            _presentedBase = localBase;
            _presentedRotation = localRotation;
            _hasPresentedPose = true;
            ISwingPose shownPattern = null; SwingTiming shownTiming = default; float shownTime = 0f;
            bool shown = _visual != null && _mainData != null && !_mainData.IsRanged && _visual.TryGetSwing(out shownPattern, out shownTiming, out shownTime);
            ReadyPoseFor(_mainData, _camera, out Vector3 readyHandNow, out Quaternion readyRotationNow);
            _cut.SetReady(readyHandNow, readyRotationNow);
            _swingView = _cut.Step(shown, shownPattern, shownTiming, shownTime, _mainData != null && _mainData.twoHanded, dt);
            // A combat reaction (held hit, parried attack, broken guard) knocks the shown hands out of their pose for its lockout.
            bool reactShield = _offHand != null || (_rig != null && _rig.GuardHasShield);
            CombatReactionState reactionState = _rig != null ? _rig.CombatReaction : CombatReactionState.None;
            _reaction = CombatReactionPose.Sample(reactionState, reactShield, _mainData != null && _mainData.IsRanged);
            // A block reaction still allows the riposte: the player's own swing takes the hands back from the push.
            if (reactionState.IsBlock) _reaction = CombatReactionPose.Scale(_reaction, 1f - _swingWeight);
            // The body carries the eye in combat (lean into a strike, drop into the guard, pushed by a reaction): the picture is
            // rendered from there and the arms go with it, so every pose keeps its place in the picture (CombatEyeMotion).
            Vector3 eye = StepCombatEye(shown, shownPattern, shownTiming, shownTime, reactionState, reactShield, dt);
            if (_bodyView == null && _rig != null) _rig.Actor().TryGetComponent(out _bodyView);
            if (_bodyView != null && _bodyView.Covers)
            {
                // The player's own body is drawn instead (BodyFirstPersonView). Nothing reads these arms' bones then, and solving
                // them cost half a millisecond a frame (22 Dec 2026). Only the push on a raised bow or crossbow reaches the weapon.
                if (_blockHeld && _mainData != null && (_mainData.CanCrossbowGuard || (_mainData.weaponId == "hollow_bow" && _mainData.CanBowGuard)))
                    KnockRangedGuard(frame);
                if (_trailOn && _trail != null) _trail.EndStroke();
                _trailOn = false;
                return;
            }
            Pose(frame, _camera, localBase, localRotation, _guardBlend, bob + eye + _joltRight + _reaction.Right, bob + eye + _joltLeft + _reaction.Left);
            UpdateViewTrail();
        }

        private BodyFirstPersonView _bodyView;

        // ---- the solver -----------------------------------------------------------------------------------

        /// <summary>
        /// Poses both arms for one frame. The Animator must already have posed the bones (the idle base pose): this only moves the shoulders'
        /// anchor, then solves the right arm onto the weapon grip target and the left arm onto the shield / second grip.
        /// <paramref name="localBase"/> / <paramref name="localRotation"/> are the weapon rig's pose in the aim frame.
        /// </summary>
#endif
        /// <summary>The shown motion of a cut for this frame (<see cref="SwingMotion"/>, first-person frame).</summary>
        public struct SwingView
        {
            public bool Valid; public Vector3 Hand; public Quaternion Rotation; public float Weight;
            public static SwingView Sample(ISwingPose pattern, in SwingTiming timing, float time, bool twoHanded = false)
            {
                if (!SwingMotion.TrySample(pattern, timing, time, SwingMotion.For(false, twoHanded), out Vector3 hand, out Vector3 blade, out Vector3 travel, out float weight))
                    return default;
                return new SwingView { Valid = true, Hand = hand, Rotation = SwingMotion.BladeRotation(blade, travel), Weight = weight };
            }
        }
        private SwingView _swingView;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private CutBlend _cut;
        private CombatReactionPose.Offset _reaction = CombatReactionPose.Offset.None;

        /// <summary>The reaction offset applied this frame (observability for gates; the review tools set it before posing a still).</summary>
        public CombatReactionPose.Offset ReactionOffset { get => _reaction; set => _reaction = value; }

        private CombatEyeMotion.Follower _eye;
        private CombatEyeView _eyeView;
        private Vector3 _eyeShift, _eyeSwing;
        /// <summary>The eye offset this frame (aim frame; observability for the review tools).</summary>
        public Vector3 CombatEye => _eye.Value;

        private Vector3 StepCombatEye(bool shown, ISwingPose pattern, in SwingTiming timing, float time, in CombatReactionState reaction, bool shield, float dt)
        {
            bool twoHanded = _mainData != null && _mainData.twoHanded;
            bool melee = _mainData != null && !_mainData.IsRanged && _utilityItem == null;
            // A combo waiting for its next step keeps the lean of the strike it ended on.
            if (shown) _eyeSwing = CombatEyeMotion.Swing(pattern, timing, time, twoHanded);
            else if (_visual == null || !_visual.IsChainHolding) _eyeSwing = Vector3.zero;
            Vector3 target = melee ? _eyeSwing + CombatEyeMotion.Guard(_guardBlend, shield, twoHanded) : Vector3.zero;
            target += CombatEyeMotion.Reaction(reaction);
            if (_rig != null && _rig.IsDead) target = Vector3.zero;
            _eyeShift = _eye.Step(target, dt);
            if (_eyeView == null && Application.isPlaying && _rig != null) _eyeView = CombatEyeView.For(_camera);
            if (_eyeView != null) _eyeView.Offset = _eyeShift;
            return _eyeShift;
        }

        private void OnDisable()
        {
            if (_eyeView != null) _eyeView.Offset = Vector3.zero;
        }
#endif

        /// <summary>The torch's own ready framing (aim frame): its long burning head needs it lower and further out than a sword.</summary>
        public static readonly Vector3 TorchReadyHand = new Vector3(.30f, -.40f, .60f);
        public static readonly Quaternion TorchReadyRotation = Quaternion.Euler(-56f, 20f, 0f);
        public static bool IsTorch(IWeaponPose weapon) => weapon != null && weapon.weaponId == HandheldTorchVisual.WeaponId;

        /// <summary>Where the weapon hand waits between swings for this weapon (aim frame).</summary>
        public static void ReadyPoseFor(IWeaponPose weapon, Camera camera, out Vector3 hand, out Quaternion rotation)
        {
            if (IsTorch(weapon)) { hand = ClampToView(camera, TorchReadyHand); rotation = TorchReadyRotation; }
            else { hand = SwordReadyHand; rotation = SwordReadyRotation; }
        }

        /// <summary>
        /// Carries the shown pose from one swing into the next. A swing starts from wherever the hand is shown at that moment
        /// (the ready pose for the first one, the end of the previous strike inside a combo), and the hand goes back to the
        /// ready pose only when no swing follows. Blending every swing out of and back into the ready pose made the sword
        /// flash in its idle pose between the steps of a combo (user recording of 25 Nov 2026, 14:29).
        /// </summary>
        public struct CutBlend
        {
            /// <summary>Seconds to take up a new swing, to wait after the last one before returning, and to return to the ready pose.</summary>
            public const float TakeUp = 0.20f, ReturnDelay = 0.06f, Return = 0.30f;
            /// <summary>Between two swings the hand goes round by the weapon side and below the picture, so the way from the end of one strike to the next wind-up stays outside it.</summary>
            public static readonly Vector3 ChainDetour = new Vector3(0.30f, -0.42f, -0.04f);
            /// <summary>The same for a weapon in both hands: a low arc, the arms stay in the picture.</summary>
            public static readonly Vector3 BothHandsChainDetour = new Vector3(0.04f, -0.14f, 0f);
            /// <summary>The blade on that way: point down and back towards the player, out of the picture wherever the hand is.</summary>
            public static readonly Quaternion Stowed = Quaternion.LookRotation(new Vector3(0.3f, -0.5f, -0.8f).normalized);
            private bool _has, _swinging, _chained, _ownReady;
            private Vector3 _readyHand;
            private Quaternion _readyRotation;
            private Vector3 ReadyHand => _ownReady ? _readyHand : SwordReadyHand;
            private Quaternion ReadyRotation => _ownReady ? _readyRotation : SwordReadyRotation;
            /// <summary>The ready pose swings start from and return to (the sword's unless a weapon has its own, like the torch).</summary>
            public void SetReady(Vector3 hand, Quaternion rotation) { _ownReady = true; _readyHand = hand; _readyRotation = rotation; }
            private ISwingPose _pattern;
            private float _lastTime, _in, _out;
            private Vector3 _fromHand, _hand, _lastHand;
            private Quaternion _fromRotation, _rotation, _lastRotation;

            public SwingView Step(bool swinging, ISwingPose pattern, in SwingTiming timing, float time, bool twoHanded, float dt)
            {
                bool begins = swinging && (!_swinging || pattern != _pattern || time < _lastTime - 0.02f);
                if (begins) _chained = _has;
                if (swinging && SwingMotion.TrySample(pattern, timing, time, SwingMotion.For(false, twoHanded), out Vector3 hand, out Vector3 blade, out Vector3 travel, out _, _chained))
                {
                    if (begins)
                    {
                        _fromHand = _has ? _hand : ReadyHand;
                        _fromRotation = _has ? _rotation : ReadyRotation;
                        _in = 0f;
                    }
                    _swinging = true; _pattern = pattern; _lastTime = time; _out = 0f; _has = true;
                    _in += dt;
                    float w = Mathf.SmoothStep(0f, 1f, _in / TakeUp);
                    _hand = Vector3.Lerp(_fromHand, hand, w);
                    if (_chained) _hand += (twoHanded ? BothHandsChainDetour : ChainDetour) * Mathf.Sin(Mathf.PI * w);
                    // Inside a combo the blade keeps pointing away until the hand is on its way up again. A weapon in both hands
                    // stays in the picture between its attacks (reference recording): it is simply carried to the next wind-up.
                    Quaternion target = SwingMotion.BladeRotation(blade, travel);
                    _rotation = !_chained || twoHanded ? Quaternion.Slerp(_fromRotation, target, w)
                        : w < 0.5f ? Quaternion.Slerp(_fromRotation, Stowed, Mathf.SmoothStep(0f, 1f, w * 2f))
                        : Quaternion.Slerp(Stowed, target, Mathf.SmoothStep(0f, 1f, w * 2f - 1f));
                    _lastHand = _hand; _lastRotation = _rotation;
                    return new SwingView { Valid = true, Hand = _hand, Rotation = _rotation, Weight = 1f };
                }
                _swinging = false;
                if (!_has) return default;
                _out += dt;
                float back = Mathf.SmoothStep(0f, 1f, (_out - ReturnDelay) / Return);
                if (back >= 1f) { _has = false; return default; }
                _hand = Vector3.Lerp(_lastHand, ReadyHand, back);
                _rotation = Quaternion.Slerp(_lastRotation, ReadyRotation, back);
                return new SwingView { Valid = true, Hand = _hand, Rotation = _rotation, Weight = 1f - back };
            }
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD

        /// <summary>
        /// A bow or crossbow held up as a guard takes the reaction's push on the weapon itself, and both hands follow it. The weapon rig
        /// poses itself again every frame (its LateUpdate runs before this one), and the authority's ranged guard shape comes from the
        /// aim, not from this model, so the shift is presentation only.
        /// </summary>
        private void KnockRangedGuard(Transform frame)
        {
            if (_visual == null || _reaction.Weight <= 0f) return;
            Transform t = _visual.transform;
            Quaternion turn = frame.rotation * _reaction.RightTurn * Quaternion.Inverse(frame.rotation);
            t.SetPositionAndRotation(t.position + frame.rotation * _reaction.Right, turn * t.rotation);
        }

        public void Pose(Transform frame, Camera camera, Vector3 localBase, Quaternion localRotation, float guardBlend, Vector3 offsetRight, Vector3 offsetLeft,
            float? swingBlend = null, float? strikeBlend = null, float? shieldLower = null, float? swingTrail = null, SwingView? swingView = null)
        {
            if (!ResolveBones() || frame == null) return;
            SwingView view = swingView ?? _swingView;
            CaptureRestHands();
            float poseSwingWeight = swingBlend ?? _swingWeight;
            float trail = swingTrail ?? _swingTrail;
            float strike = strikeBlend ?? _strikeBlend;
            float lowerShield = shieldLower ?? _shieldLower;
            // A held shield model is the shield defense (the rig's defense says the same in the game; edit-mode previews have no rig).
            bool shieldHeld = _offHand != null || (_rig != null && _rig.GuardHasShield);
            // With a shield up the sword stays in its natural ready pose: only a blade-only guard takes the high ward.
            float swordGuard = shieldHeld ? 0f : guardBlend;

            if (_utilityItem != null || (_mainData != null && !_mainData.IsRanged)) PoseFingers(false, 0f);

            // Scale the mannequin and hold the middle of the shoulders at its viewmodel anchor.
            Transform model = animator.transform;
            // The upper body turns with a swing (SwingMotion.GirdleYaw): the shoulders are not a fixed pair of points.
            if (!_girdleRestKnown)
            {
                _modelRestRotation = model.localRotation;
                if (_clavR != null) _clavRestR = _clavR.localRotation;
                if (_clavL != null) _clavRestL = _clavL.localRotation;
                _girdleRestKnown = true;
            }
            float girdleTarget = view.Valid && _mainData != null && !_mainData.IsRanged && _utilityItem == null
                ? SwingMotion.GirdleYaw(view.Hand) * view.Weight : 0f;
            _girdleYaw = Application.isPlaying ? Mathf.Lerp(_girdleYaw, girdleTarget, 1f - Mathf.Exp(-14f * Time.deltaTime)) : girdleTarget;
            model.localRotation = _modelRestRotation;
            model.rotation = Quaternion.AngleAxis(_girdleYaw, frame.up) * model.rotation;
            // The collar bones start every pose from their rest (an animator that is not running would not reset them).
            if (_clavR != null) _clavR.localRotation = _clavRestR;
            if (_clavL != null) _clavL.localRotation = _clavRestL;
            model.localScale = Vector3.one * modelScale;
            Vector3 mid = (_upperR.position + _upperL.position) * 0.5f;
            model.position += frame.TransformPoint(ShoulderCenter + _eyeShift) - mid;

            if (_mainData != null && _mainData.CanCrossbowGuard && _visual != null)
            {
                IPreviewRanged ranged = _rig != null ? _rig.Actor().GetComponent<IPreviewRanged>() : null;
                if (_blockHeld) KnockRangedGuard(frame);
                PoseCrossbow(frame, _visual.transform, !_blockHeld && ranged != null && ranged.IsReloading,
                    ranged != null ? ranged.ReloadProgress : 0f, _blockHeld || guardBlend > .5f);
                return;
            }

            if (_mainData != null && _mainData.weaponId == "hollow_bow" && _visual != null)
            {
                var bow = _visual.GetComponentInChildren<BowPresentation>();
                if (_blockHeld && _mainData.CanBowGuard && bow != null)
                {
                    KnockRangedGuard(frame);
                    PoseBowGuard(frame, bow);
                    return;
                }
                bool prepared = _rig != null && _rig.ShotPrepared;
                bool held = _rig != null && _rig.PrimaryHeld && !_rig.SuppressPrimary;
                bool draw = _rig != null && !_rig.IsDead && _rig.GameplayInputEnabled &&
                    PreviewScene.InventoryFocused?.Invoke() != true && (prepared || held);
                // Ordinary draw comes from the captured, stat-scaled clock. Never run a second authored-time clock.
                // Prepared skills have their own held pose and do not use the ordinary ranged draw state.
                _bowDraw = prepared
                    ? Mathf.MoveTowards(_bowDraw, draw ? 1f : 0f, Time.deltaTime * (draw ? 1f / Mathf.Max(.1f, _mainData.drawTime) : 16f))
                    : _visual.DrawProgress;
                if (bow != null)
                {
                    IPreviewRanged bowRanged = _rig != null ? _rig.Actor().GetComponent<IPreviewRanged>() : null;
                    PoseBow(frame, bow, _bowDraw, bowRanged != null && bowRanged.IsReloading ? Mathf.Clamp01(bowRanged.ReloadProgress) : -1f);
                }
                return;
            }

            EnsureWeaponGrips();

            // Right hand: the rig's pose, the base brought to arm's reach and into the frustum.
            Vector3 handLocal = ClampToView(camera, ViewHand(localBase) + offsetRight);
            // Keep the sword hilt mostly below frame; guard still raises it to its defensive pose.
            if (_mainData != null && (_mainData.weaponId.Contains("sword") || _mainData.weaponId.Contains("rapier")))
            {
                // Ready framing only: low and to the right with the forearm in view, blade leaning forward
                // instead of standing up through the whole screen. Swings and the blade guard keep the rig's pose.
                float swing = Mathf.SmoothStep(0f, 1f, poseSwingWeight);
                float ready = (1f - Mathf.SmoothStep(0f, 1f, swordGuard)) * (1f - swing);
                // Swings: a wide arc close to the camera that leaves the frame between strikes (not clamped into the view).
                float swingShown = swing * (1f - Mathf.SmoothStep(0f, 1f, swordGuard));
                if (view.Valid)
                {
                    // A swing or the way back from one (CutBlend): the shown pose is complete, only a raised blade guard overrides it.
                    float shownCut = 1f - Mathf.SmoothStep(0f, 1f, swordGuard);
                    handLocal = Vector3.Lerp(handLocal, view.Hand + offsetRight, shownCut);
                    localRotation = Quaternion.Slerp(localRotation, view.Rotation, shownCut);
                    ready = 0f;
                }
                else if (!_mainData.twoHanded)
                {
                    handLocal = Vector3.Lerp(handLocal, SwingHand(localBase, strike) + offsetRight, swingShown);
                    localRotation = SwingBladeRotation(localRotation, trail * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(strike)), swingShown);
                }
                else
                {
                    // Two-handed swords keep their framed swing: both hands must stay on the handle.
                    handLocal += Vector3.down * (TwoHandedSwingLowering * swingShown);
                    handLocal.y = Mathf.Max(handLocal.y, Mathf.Lerp(handLocal.y, TwoHandedSwingFloorY, swingShown));
                    handLocal.x = Mathf.Lerp(handLocal.x, Mathf.Clamp(handLocal.x, TwoHandedSwingMinX, TwoHandedSwingMaxX), swingShown);
                }
                // With a shield up the sword drops out of the frame; the plain ready pose otherwise.
                float shieldGuard = shieldHeld ? Mathf.SmoothStep(0f, 1f, guardBlend) : 0f;
                Vector3 readyHand = Vector3.Lerp(SwordReadyHand, SwordShieldGuardHand, shieldGuard);
                Quaternion readyRotation = Quaternion.Slerp(SwordReadyRotation, SwordShieldGuardRotation, shieldGuard);
                handLocal = Vector3.Lerp(handLocal, readyHand + offsetRight, ready);
                localRotation = Quaternion.Slerp(localRotation, readyRotation, ready);
            }
            // A raised blade guard puts the hand exactly where the authority's block volume is (the arm-reach compression above
            // would otherwise slide the visible sword away from it).
            if (_utilityItem == null && _mainData != null && !_mainData.IsRanged && _mainData.CanBlock && !shieldHeld)
            {
                float exact = Mathf.SmoothStep(0f, 1f, guardBlend) * (1f - Mathf.SmoothStep(0f, 1f, poseSwingWeight));
                handLocal = Vector3.Lerp(handLocal, localBase + offsetRight, exact);
            }
            // A long burning head needs its own ready framing: the sword's leftward yaw
            // sends it through the top edge. Keep this cosmetic offset out of swing/guard poses.
            // A swing of the torch, and the way back from it, is the same shown motion as a sword's (SwingMotion through
            // CutBlend). It used to follow the pattern's hand and snap to this ready pose whenever no swing was running, so the
            // idle torch flashed between two attacks in a row and the wrist was turned by the pattern's rotation (user, 25 Nov 2026).
            if (IsTorch(_mainData))
            {
                float ready = 1f - Mathf.SmoothStep(0f, 1f, guardBlend);
                if (view.Valid)
                {
                    handLocal = Vector3.Lerp(handLocal, view.Hand + offsetRight, ready);
                    localRotation = Quaternion.Slerp(localRotation, view.Rotation, ready);
                }
                else
                {
                    handLocal = Vector3.Lerp(handLocal, ClampToView(camera, TorchReadyHand + offsetRight), ready);
                    localRotation = Quaternion.Slerp(localRotation, TorchReadyRotation, ready);
                }
            }
            if (_utilityItem != null)
            {
                bool torch = _utilityItem.itemId == "pitch_torch";
                handLocal = ClampToView(camera, (torch ? new Vector3(.30f,-.40f,.60f) : new Vector3(.13f,-.22f,.45f)) + offsetRight);
                localRotation = Quaternion.Euler(torch ? -56f : -82f, torch ? 20f : 15f, 0f);
                if (_bottle != null)
                {
                    bool drinking = _drink != null && _drink.IsDrinking;
                    float progress = drinking ? _drink.Progress : 0f;
                    _drinkRaise = Mathf.MoveTowards(_drinkRaise, drinking ? PotionDrinkPresentation.Raise(progress) : 0f, Time.deltaTime * 7f);
                    handLocal = Vector3.Lerp(handLocal, new Vector3(.08f, -.12f, .34f) + offsetRight * .25f, _drinkRaise);
                    localRotation = Quaternion.Slerp(localRotation, Quaternion.Euler(-172f, 0f, -12f), _drinkRaise);
                    _bottle.SetDrinkProgress(progress, drinking);
                }
                if (_bandage != null)
                {
                    bool applying = _drink != null && _drink.IsDrinking;
                    float p = applying ? _drink.Progress : 0f;
                    _drinkRaise = Mathf.MoveTowards(_drinkRaise, applying ? PotionDrinkPresentation.Raise(p) : 0f, Time.deltaTime * 7f);
                    float turn = p * Mathf.PI * 12f;
                    Vector3 wrap = new Vector3(-.015f + .055f * Mathf.Sin(turn), -.19f + .035f * Mathf.Cos(turn), .43f);
                    handLocal = Vector3.Lerp(handLocal, wrap, _drinkRaise);
                    localRotation = Quaternion.Slerp(localRotation, Quaternion.Euler(-60f, 15f, Mathf.Sin(turn) * 30f), _drinkRaise);
                    _bandage.SetApplyProgress(p, applying);
                }
            }
            // The reaction's turn of the weapon hand, in the aim frame about the hand (its push already rides on offsetRight).
            if (_utilityItem == null && _reaction.Weight > 0f) localRotation = _reaction.RightTurn * localRotation;
            Quaternion gripRotation = frame.rotation * localRotation * GripFromRig;
            Vector3 gripPosition = frame.TransformPoint(handLocal);
            // In a cut the elbow hangs below the hand (the forearm stands upright in the view) instead of out to the side.
            float cutting = view.Valid && _mainData != null && !_mainData.IsRanged && _utilityItem == null ? view.Weight : 0f;
            Vector3 rightPole = Vector3.Lerp(RightPole, SwingPole, cutting);
            SwingMotion.SwingClavicle(_clavR, _upperR, gripPosition, cutting);
            if (gripRight != null)
            {
                SolveArmWithWrist(_upperR, _lowerR, _handR, gripRight, gripPosition, gripRotation, frame.rotation * rightPole);
                if (_bottle == null && _bandage == null)
                {
                    // A handle is free to turn in the fist. Roll the grip about the handle so the knuckles continue the
                    // forearm (a straight wrist) instead of keeping a fixed roll that bends the wrist sideways.
                    for (int pass = 0; pass < 3; pass++)
                    {
                        // A fist holds its handle across the palm: keep the handle roughly perpendicular to the forearm
                        // (25 degrees of wrist deviation allowed) instead of letting it run along the arm.
                        Vector3 forearm = (_handR.position - _lowerR.position).normalized;
                        Vector3 handle = gripRotation * Vector3.up;
                        Vector3 across = Vector3.ProjectOnPlane(handle, forearm);
                        if (across.sqrMagnitude < .04f) across = Vector3.ProjectOnPlane(frame.up, forearm);
                        if (across.sqrMagnitude > 1e-6f)
                        {
                            // Swings keep the blade exactly where the pattern sends it; only the ready pose is straightened.
                            float committed = Mathf.Max(poseSwingWeight, swordGuard);
                            Vector3 natural = Vector3.RotateTowards(across.normalized, handle,
                                Mathf.Lerp(25f, 180f, Mathf.SmoothStep(0f, 1f, committed)) * Mathf.Deg2Rad, 0f);
                            gripRotation = Quaternion.FromToRotation(handle, natural) * gripRotation;
                        }
                        gripRotation = RollToForearm(gripRotation, forearm, _handR, gripRight);
                        SolveArmWithWrist(_upperR, _lowerR, _handR, gripRight, gripPosition, gripRotation, frame.rotation * rightPole);
                    }
                }
                // Only the elbow may move to keep the wrist and the forearm in range: the held item is where the pattern and the
                // guard put it (the drawn blade is the damage blade and the block box), so the hand is not turned (before the
                // second hand takes the handle).
                KeepInRange(0);
                if (_mainHand != null) _mainHand.transform.localScale = Vector3.one * HeldScale;
            }

            if (_bottle != null && _drink != null && _drink.IsDrinking && gripLeft != null)
            {
                float p = _drink.Progress;
                float uncork = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .27f, p));
                Vector3 cork = gripRight.TransformPoint(new Vector3(0f, .145f, 0f));
                Vector3 leftRest = frame.TransformPoint(new Vector3(-.20f, -.28f, .35f));
                SolveArmWithWrist(_upperL, _lowerL, _handL, gripLeft, Vector3.Lerp(leftRest, cork, uncork),
                    frame.rotation * Quaternion.Euler(15f, 30f, -65f), frame.rotation * LeftPole);
            }

            if (_bandage != null && gripLeft != null && _drinkRaise > 0f)
            {
                Vector3 leftRest = new Vector3(-.20f, -.28f, .35f);
                Vector3 wrappedWrist = new Vector3(-.09f, -.18f, .43f);
                SolveArmWithWrist(_upperL, _lowerL, _handL, gripLeft,
                    frame.TransformPoint(Vector3.Lerp(leftRest, wrappedWrist, _drinkRaise)),
                    frame.rotation * Quaternion.Euler(10f, 65f, -75f), frame.rotation * LeftPole);
            }

            // Left hand: on the shield (rest / raised), or on the second grip of a two-handed weapon, otherwise left to the idle pose.
            if (_offHand != null && gripLeft != null)
            {
                // The shield itself is posed (rest / lowered for an attack / raised), then the fist is put on its strap: the hand follows
                // the shield instead of the shield hanging off a wrist angle. Fully raised it is exactly the authority's block surface.
                float raise = Mathf.SmoothStep(0f, 1f, guardBlend);
                float lower = Mathf.SmoothStep(0f, 1f, lowerShield) * (1f - raise);
                Vector3 restRoot = Vector3.Lerp(ShieldRestRoot, ShieldLoweredRoot, lower) + offsetLeft;
                Quaternion restRotation = Quaternion.Slerp(Quaternion.Euler(ShieldRestEuler), Quaternion.Euler(ShieldLoweredEuler), lower);
                GuardShieldShape raised = GuardShieldPose.Resolve(frame.position, frame.rotation);
                Vector3 shieldPosition = Vector3.Lerp(frame.TransformPoint(restRoot), raised.Position + frame.rotation * offsetLeft, raise);
                Quaternion shieldRotation = Quaternion.Slerp(frame.rotation * restRotation, raised.Rotation, raise);
                Vector3 strap = shieldPosition + shieldRotation * (ShieldHandBehind - GuardShieldPose.Mount);
                SolveArmWithWrist(_upperL, _lowerL, _handL, gripLeft, strap, shieldRotation * ShieldGripLocal, frame.rotation * LeftPole);
                GuardModel.ApplyShield(_offHand.transform, new GuardShieldShape(shieldPosition, shieldRotation, GuardShieldPose.Scale));
            }
            else if (_mainData != null && _mainData.twoHanded && gripRight != null && gripLeft != null)
            {
                Vector3 axis = _mainHand != null ? _mainHand.transform.up : gripRight.up;
                // The point on the HANDLE under the main fist. The model is shifted sideways in the main grip (HeldPalmCentre), so
                // the handle does not run through the grip's own origin: measured from that origin the second hand closed 5 cm
                // beside the handle (user, 26 Nov 2026, with a frame: "the hand is still off the handle").
                Vector3 onHandle = _mainHand != null
                    ? _mainHand.transform.position + axis * Vector3.Dot(gripRight.position - _mainHand.transform.position, axis)
                    : gripRight.position;
                Vector3 second = onHandle - axis * (SecondGripOffset * WeaponScale);
                SwingMotion.SwingClavicle(_clavL, _upperL, second, cutting);
                // Solve the palm's authored grip, not the wrist. Keep its grasp aligned with the
                // handle throughout the swing instead of preserving the idle wrist rotation.
                // The second hand holds the same handle from its own side. It used to be given the main hand's orientation, which
                // turned its palm away from the handle and wrung the wrist (user, 26 Nov 2026: "the left hand looks very bad").
                // The handle's direction is fixed by the weapon; around it the hand is rolled until its knuckles continue its
                // own forearm (a straight wrist), starting from the mirror image of the main hand (palms facing each other).
                Quaternion leftGrip = gripRight.rotation * Quaternion.AngleAxis(180f, Vector3.up);
                for (int pass = 0; pass < 3; pass++)
                {
                    SolveArmWithWrist(_upperL, _lowerL, _handL, _leftWeaponGrip, second, leftGrip, frame.rotation * LeftPole);
                    leftGrip = RollToForearm(leftGrip, (_handL.position - _lowerL.position).normalized, _handL, _leftWeaponGrip);
                }
                SolveArmWithWrist(_upperL, _lowerL, _handL, _leftWeaponGrip, second, leftGrip, frame.rotation * LeftPole);
                // Measured against the handle's own line, not against the target the hand was sent to.
                SecondGripMiss = Vector3.ProjectOnPlane(_leftWeaponGrip.position - onHandle, axis).magnitude;
                float leftArm = Vector3.Distance(_upperL.position, _lowerL.position) + Vector3.Distance(_lowerL.position, _handL.position);
                SecondGripStretch = leftArm > 1e-4f ? Vector3.Distance(_upperL.position, _handL.position) / leftArm : 0f;
            }

            // Spread the grip roll along each solved forearm so the wrist is not wrung (a held weapon or a utility item in the right hand).
            if (gripRight != null && (_mainData == null || !_mainData.IsRanged))
                ShareForearmTwist(_lowerR, _handR, _restHandInForearmR);
            if (gripLeft != null && (_offHand != null || (_mainData != null && _mainData.twoHanded)))
                ShareForearmTwist(_lowerL, _handL, _restHandInForearmL);
            // The left hand holds a handle, a strap or its own pose: only its elbow may move to keep the wrist in range.
            KeepInRange(1);
        }

        // Handle axis is the knuckle row (little -> index), not an arbitrary world axis
        // measured from a lantern/shield animation. +Z follows the fingers from the wrist.
        public static bool CalibrateWeaponGrip(Animator animator, Transform grip, bool left)
        {
            if (animator == null || grip == null) return false;
            var hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var index = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            var little = animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            var middle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var curl = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal);
            var bend = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleIntermediate : HumanBodyBones.RightMiddleIntermediate);
            if (hand == null || index == null || little == null || middle == null || curl == null) return false;
            Vector3 axis = (index.position - little.position).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(middle.position - hand.position, axis).normalized;
            if (axis.sqrMagnitude < .5f || forward.sqrMagnitude < .5f) return false;
            // The handle runs through the ring the closed middle finger makes: the centre of its joints.
            grip.position = bend != null ? (middle.position + bend.position + curl.position) / 3f
                : Vector3.Lerp(middle.position, curl.position, .5f);
            grip.rotation = Quaternion.LookRotation(forward, axis);
            return true;
        }

        private void EnsureWeaponGrips()
        {
            if (_weaponGripsCalibrated || animator == null || _handL == null) return;
            if (_leftWeaponGrip == null)
            {
                _leftWeaponGrip = new GameObject("WeaponGrip_L").transform;
                _leftWeaponGrip.SetParent(_handL, false);
                _leftWeaponGrip.localPosition = gripLeft.localPosition;
                _leftWeaponGrip.localRotation = gripLeft.localRotation;
            }
            CalibrateWeaponGrip(animator, gripRight, false);
            // Roll the palm around a forward sword handle so the forearm enters from the side,
            // instead of forcing the wrist over the top of the hilt. Bow grips stay upright.
            if (_mainData != null && !_mainData.IsRanged)
                gripRight.localRotation *= Quaternion.AngleAxis(90f, Vector3.up);
            CalibrateWeaponGrip(animator, _leftWeaponGrip, true);
            if (_mainData != null && !_mainData.IsRanged)
                _leftWeaponGrip.localRotation *= Quaternion.AngleAxis(supportGripRoll, Vector3.up);
            _weaponGripsCalibrated = true;
        }

        private HumanPoseHandler _fingerPoseHandler;
        private HumanPose _fingerPose;
        private Transform[] _poseBones;
        private Vector3[] _posePositions;
        private Quaternion[] _poseRotations;
        private static int[,,] FingerMuscles;
        private Transform _stringGrip;

        private static int[,,] FindFingerMuscles()
        {
            var result = new int[2, 5, 3];
            string[] fingers = { "Thumb", "Index", "Middle", "Ring", "Little" };
            for (int side = 0; side < 2; side++)
                for (int finger = 0; finger < 5; finger++)
                    for (int joint = 0; joint < 3; joint++)
                    {
                        result[side, finger, joint] = -1;
                        for (int muscle = 0; muscle < HumanTrait.MuscleCount; muscle++)
                        {
                            string name = HumanTrait.MuscleName[muscle].Replace('.', ' ');
                            if (name.StartsWith(side == 0 ? "Left" : "Right") && name.Contains(fingers[finger]) &&
                                name.Contains(" " + (joint + 1) + " Stretched"))
                                result[side, finger, joint] = muscle;
                        }
                    }
            return result;
        }

        // Apply normalized humanoid finger curls before arm IK; preserve the current body pose.
        private void PoseFingers(bool bow, float draw)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return;
            if (FingerMuscles == null) FingerMuscles = FindFingerMuscles();
            if (_fingerPoseHandler == null) _fingerPoseHandler = new HumanPoseHandler(animator.avatar, animator.transform);
            if (_poseBones == null)
            {
                int count = (int)HumanBodyBones.LastBone;
                _poseBones = new Transform[count]; _posePositions = new Vector3[count]; _poseRotations = new Quaternion[count];
                for (int i = 0; i < count; i++) _poseBones[i] = animator.GetBoneTransform((HumanBodyBones)i);
            }
            Vector3 rootPosition = animator.transform.localPosition;
            Quaternion rootRotation = animator.transform.localRotation;
            for (int i = 0; i < _poseBones.Length; i++) if (_poseBones[i] != null)
            {
                _posePositions[i] = _poseBones[i].localPosition;
                _poseRotations[i] = _poseBones[i].localRotation;
            }
            _fingerPoseHandler.GetHumanPose(ref _fingerPose);
            FpGripPose selectedGrip = null;
            if (!bow) selectedGrip = gripPoseOverride != null ? gripPoseOverride : FpGripPose.Load();
            for (int side = 0; side < 2; side++)
            {
                if (!bow && side == 0 && _offHand == null && !(_mainData != null && _mainData.twoHanded)) continue;
                for (int finger = 0; finger < 5; finger++)
                    for (int joint = 0; joint < 3; joint++)
                    {
                        int index = FingerMuscles[side, finger, joint];
                        if (index < 0) continue;
                        // Closed around a handle: every finger joint flexed, the thumb opposed over the index.
                        float curl = joint == 0 ? -.85f : joint == 1 ? -1f : -.9f;
                        if (finger == 0) curl = joint == 0 ? .35f : joint == 1 ? -.55f : -.6f;
                        if (bow && side == 1)
                        {
                            // Index above the arrow, middle/ring below; thumb stays clear of the string.
                            float hook = finger == 0 ? -.3f : joint == 0 ? .05f : joint == 1 ? -.9f : -.6f;
                            curl = Mathf.Lerp(finger == 0 ? .4f : .65f, hook, Mathf.Lerp(.85f, 1f, Mathf.Clamp01(draw)));
                        }
                        // An authored grip (baked from a free hand-pose clip) wins over the generic curl.
                        if (selectedGrip != null && selectedGrip.TryGet(index, out float authored)) curl = authored;
                        _fingerPose.muscles[index] = curl;
                    }
            }
            _fingerPoseHandler.SetHumanPose(ref _fingerPose);
            // HumanPose also retargets the body root. Keep the already-scaled viewmodel and
            // animated arms exactly where they were; retain only the requested finger rotations.
            animator.transform.SetLocalPositionAndRotation(rootPosition, rootRotation);
            for (int i = 0; i < _poseBones.Length; i++) if (_poseBones[i] != null)
            {
                _poseBones[i].localPosition = _posePositions[i];
                bool finger = i >= (int)HumanBodyBones.LeftThumbProximal && i <= (int)HumanBodyBones.RightLittleDistal;
                if (!finger) _poseBones[i].localRotation = _poseRotations[i];
            }
            if (gripPoseOverride != null)
                for (int i = 0; i < gripPoseOverride.nativeBones.Length; i++)
                {
                    int index = gripPoseOverride.nativeBones[i];
                    if (index < 0 || index >= _poseBones.Length || _poseBones[index] == null) continue;
                    bool left = index <= (int)HumanBodyBones.LeftLittleDistal;
                    if (!bow && left && _offHand == null && !(_mainData != null && _mainData.twoHanded)) continue;
                    if (i >= gripPoseOverride.nativeRotations.Length) continue;
                    Quaternion rotation = gripPoseOverride.nativeRotations[i];
                    if (bow && !left && i < gripPoseOverride.nativeBowRotations.Length)
                        rotation = gripPoseOverride.nativeBowRotations[i];
                    _poseBones[index].localRotation = rotation;
                }
            // Last: every finger joint back inside its anatomical range (owner, 7 Dec 2026: no finger bent inside out).
            _fingerLimits ??= FingerJointLimits.For(animator);
            _fingerLimits?.Apply();
        }

        private FingerJointLimits _fingerLimits;

#endif
        /// <summary>
        /// The right fist round the stock over the trigger lever, 18 cm behind the prod (owner, 7 Dec 2026: no pistol grip). That is
        /// where the bodies' right hand closes on the stock in the reference's hold (AM_Crossbow Stand_Idle key: wrist 25.5 cm behind
        /// the crossbow's origin; the fist about 18 cm, estimated from the hand's length).
        /// </summary>
        public static readonly Vector3 CrossbowRightGrip = new Vector3(0f, 0f, -.18f);
        /// <summary>
        /// How the right fist turns on the stock, held from below as a rifle's stock: the knuckles along it, index forward and a little
        /// up; the palm under it, turned 20 degrees towards it from the right; the fingers wrap up its left side, the thumb over it, so
        /// the forearm comes from below and behind (ours; the reference's palm faces the stock's side, which in first person put our
        /// wrist above the stock and the forearm across the view).
        /// </summary>
        public static readonly Quaternion CrossbowRightGripRotation = Quaternion.LookRotation(new Vector3(-.935f, -.338f, .107f), new Vector3(0f, .30f, .95f));
        /// <summary>
        /// Where the left hand holds the tiller (owner, 7 Dec 2026: fix the grip): its middle knuckle under the tiller's left half, a
        /// finger's thickness below it, 9 cm behind the prod's bridle. The fingers' first bones then take the tiller's underside, the
        /// next ones close up its right side and stop at the flight deck, and the thumb lies along its left side. The reference holds its fore-end about 15 cm further
        /// forward (AM_Crossbow Stand_Idle key: left wrist 5.8 cm left, 4.5 cm under and 11.2 cm ahead of the crossbow's origin); on
        /// our model that place is the stirrup's open loop, and the tiller ends 2.5 cm past the prod (fitted model cut every 2 cm,
        /// 7 Dec 2026), so the hand takes the tiller behind the prod instead.
        /// </summary>
        public static readonly Vector3 CrossbowSupportKnuckle = new Vector3(-.012f, -.039f, -.075f);
        /// <summary>Degrees the support hand's fingers are lifted from the reference's turn towards its palm (the key's fingers dip 12 degrees; ours dip 4, so the straight fingers pass under the tiller before they close).</summary>
        public const float CrossbowSupportLift = 8f;
        /// <summary>
        /// Degrees the support hand's fingers are turned from the reference's across the tiller, about the palm (ours: at the key's
        /// 44 degrees off the tiller the fingers bent over its upper edge instead of round it).
        /// </summary>
        public const float CrossbowSupportAcross = 50f;
        /// <summary>
        /// How the left hand turns under the tiller, in the crossbow's frame: the reference's ready hold (BodyRangedMotion.CrossbowReady,
        /// AM_Crossbow Stand_Idle) read in its weapon's frame - fingers forward and to the right, 44 degrees off the tiller, palm up -
        /// with <see cref="CrossbowSupportLift"/> and <see cref="CrossbowSupportAcross"/>. Grip frame: forward from the wrist to the
        /// middle knuckle, up the knuckle line (little to index).
        /// </summary>
        public static readonly Quaternion CrossbowSupportRotation = SupportTurnFromKey();
        /// <summary>Where the support thumb points (crossbow frame): forward along the tiller's lower left side and under the prod's left limb; higher, it meets the limb.</summary>
        public static readonly Vector3 CrossbowSupportThumbAim = new Vector3(-.065f, -.039f, .012f);
        /// <summary>
        /// The support grip in the crossbow's frame for the arms as built (the closed middle finger's ring centre with the knuckle at
        /// <see cref="CrossbowSupportKnuckle"/>); the pose computes it from each body's own hand, this is the class bodies' value within 1 cm.
        /// </summary>
        public static readonly Vector3 CrossbowSupportGrip = new Vector3(.019f, -.018f, -.063f);
        /// <summary>The left elbow's side for the crossbow's support hold: further out than <see cref="LeftPole"/>, so the forearm comes in under the tiller from the left.</summary>
        private static readonly Vector3 CrossbowLeftPole = new Vector3(-1f, -.45f, -.3f);

        private static Quaternion SupportTurnFromKey()
        {
            BodyRangedMotion.Pose key = BodyRangedMotion.CrossbowReady.Pose;
            Quaternion toCrossbow = Quaternion.Inverse(Quaternion.LookRotation(key.Ahead, key.Up));
            Vector3 fingers = toCrossbow * key.LeftFingers;
            // The key's palm direction is the back of the hand (fingers x knuckle line for a left hand, as body_keys.py measures it).
            Vector3 palm = -(toCrossbow * key.LeftPalm);
            Vector3 knuckles = Vector3.Cross(fingers, palm).normalized;   // little to index
            Quaternion turn = Quaternion.LookRotation(Vector3.ProjectOnPlane(fingers, knuckles), knuckles);
            // Turning about the knuckle line by a positive angle moves the fingers towards the palm; about the palm (up), to the right.
            turn = Quaternion.AngleAxis(CrossbowSupportLift, knuckles) * turn;
            Vector3 up = Vector3.Cross(turn * Vector3.up, turn * Vector3.forward);   // knuckles x fingers: out of the left palm
            return Quaternion.AngleAxis(CrossbowSupportAcross, up.normalized) * turn;
        }

        /// <summary>
        /// Signed distance (world units) from a point to the crossbow's tiller, prod mount, prod and bolt, rounded boxes measured on
        /// the fitted model (cm, crossbow frame): the tiller x -2.1..2.4, y -2.0..2.8 from the butt to z 3.5; the prod's mount and
        /// bridle x -3..3, y -3.1..3.4, z 3.5..10.5; the prod's limbs out to x +-12 (their recurve from there back to the tips is
        /// left out), y -2.7..3.2, z 6.4..8.8; the bolt x -0.6..0.6, y 4.4..5.6, z -22..28. The support hand's fingers close on it.
        /// </summary>
        public static float CrossbowStockDistance(Transform crossbow, Vector3 world)
        {
            Vector3 p = crossbow.InverseTransformPoint(world);
            float d = Mathf.Min(RoundedBox(p, new Vector3(.0015f, .004f, -.21f), new Vector3(.0225f, .024f, .245f), .006f),
                Mathf.Min(Mathf.Min(RoundedBox(p, new Vector3(0f, .0015f, .07f), new Vector3(.03f, .0325f, .035f), .006f),
                        RoundedBox(p, new Vector3(0f, .0025f, .076f), new Vector3(.12f, .0235f, .006f), .006f)),
                    RoundedBox(p, new Vector3(0f, .05f, .03f), new Vector3(.006f, .006f, .25f), .005f)));
            return d * crossbow.lossyScale.x;
        }

        /// <summary>
        /// <see cref="CrossbowStockDistance"/> with the flight deck kept clear: the string's and the bolt's path over the tiller (x -2.1..2.4,
        /// from the tiller's top to 2.5 cm over the bolt, the drawn string's latch to the prod) counts as solid, so the support fingers
        /// stop on the tiller's side rather than lie across the bolt.
        /// </summary>
        public static float CrossbowFingerDistance(Transform crossbow, Vector3 world)
        {
            Vector3 p = crossbow.InverseTransformPoint(world);
            float deck = RoundedBox(p, new Vector3(.0015f, .056f, -.095f), new Vector3(.0225f, .028f, .13f), .006f) * crossbow.lossyScale.x;
            return Mathf.Min(CrossbowStockDistance(crossbow, world), deck);
        }

        private static float RoundedBox(Vector3 p, Vector3 centre, Vector3 half, float radius)
        {
            Vector3 d = p - centre;
            Vector3 q = new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z)) - half + Vector3.one * radius;
            return Vector3.Max(q, Vector3.zero).magnitude + Mathf.Min(Mathf.Max(q.x, Mathf.Max(q.y, q.z)), 0f) - radius;
        }

        /// <summary>Original-authored support/string pull/bolt seating motion; no gameplay clock or ammunition changes.</summary>
        public static Vector3 CrossbowLeftGrip(bool reloading, float progress) => CrossbowLeftGrip(reloading, progress, CrossbowSupportGrip);

        private static Vector3 CrossbowLeftGrip(bool reloading, float progress, Vector3 support)
        {
            if (!reloading || float.IsNaN(progress) || float.IsInfinity(progress)) return support;
            float p = Mathf.Clamp01(progress);
            Vector3 stringGrip = new Vector3(0f, 0f, -.025f);
            Vector3 pulledString = new Vector3(0f, 0f, -.22f);
            Vector3 boltSeat = new Vector3(0f, .045f, .18f);
            if (p < .2f) return Vector3.Lerp(support, stringGrip, Mathf.SmoothStep(0f, 1f, p / .2f));
            if (p < .5f) return Vector3.Lerp(stringGrip, pulledString, Mathf.SmoothStep(0f, 1f, (p - .2f) / .3f));
            if (p < .75f) return Vector3.Lerp(pulledString, boltSeat, Mathf.SmoothStep(0f, 1f, (p - .5f) / .25f));
            return Vector3.Lerp(boltSeat, support, Mathf.SmoothStep(0f, 1f, (p - .75f) / .25f));
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void PoseCrossbow(Transform frame, Transform crossbow, bool reloading, float reloadProgress, bool guarding = false)
        {
            if (!ResolveBones() || frame == null || crossbow == null) return;
            PoseFingers(false, 0f);
            // Both palms as their mesh was bound: the humanoid pose leaves the knuckles about twice as far apart (BowHandFit.PalmRest).
            if (_crossbowPalms == null || _crossbowPalmsFrom != animator)
            {
                _crossbowPalms = new[] { BowHandFit.PalmRest(animator, true), BowHandFit.PalmRest(animator, false) };
                _crossbowPalmsFrom = animator;
            }
            foreach (BowHandFit.PalmBone[] palm in _crossbowPalms)
                foreach (BowHandFit.PalmBone bone in palm) bone.Apply();
            EnsureWeaponGrips();
            // The procedural weapon stays in its physical pose; only the mannequin follows it.
            SolveArmWithWrist(_upperR, _lowerR, _handR, gripRight, crossbow.TransformPoint(CrossbowRightGrip),
                crossbow.rotation * CrossbowRightGripRotation, frame.rotation * RightPole);
            float turn = 0f;
            if (reloading && !float.IsNaN(reloadProgress) && !float.IsInfinity(reloadProgress))
            {
                float p = Mathf.Clamp01(reloadProgress);
                // Turn over the stock to pull the string and seat the bolt from above.
                // Match the resting orientation at both ends, without moving the physical weapon.
                turn = Mathf.SmoothStep(0f, 1f, p / .2f)
                    * (1f - Mathf.SmoothStep(0f, 1f, (p - .75f) / .25f));
            }
            // At rest and in the guard the left palm cradles the tiller from below (the reference's turn); the reload turns the hand
            // over the stock (calibrated grip +Z runs wrist to fingers).
            Quaternion cradle = crossbow.rotation * CrossbowSupportRotation;
            Vector3 support = crossbow.InverseTransformPoint(SupportGripFor(crossbow.TransformPoint(CrossbowSupportKnuckle), cradle));
            SolveArmWithWrist(_upperL, _lowerL, _handL, _leftWeaponGrip, crossbow.TransformPoint(CrossbowLeftGrip(reloading, reloadProgress, support)),
                Quaternion.Slerp(cradle, crossbow.rotation * Quaternion.Euler(25f, 0f, 0f), turn),
                frame.rotation * Vector3.Lerp(CrossbowLeftPole, LeftPole, turn));
            // Then the thumb lies along the tiller's left side and the fingers close on it; the reload's fist takes over as the hand turns.
            Transform middle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            Transform thumb = animator.GetBoneTransform(HumanBodyBones.LeftThumbProximal), thumbNext = animator.GetBoneTransform(HumanBodyBones.LeftThumbIntermediate);
            if (thumb != null && thumbNext != null && turn < 1f)
                thumb.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(thumbNext.position - thumb.position,
                    crossbow.TransformPoint(CrossbowSupportThumbAim) - thumb.position), 1f - turn) * thumb.rotation;
            _fingerLimits ??= FingerJointLimits.For(animator);
            if (_fingerLimits != null && middle != null && turn < 1f)
                _fingerLimits.Wrap(false, point => CrossbowFingerDistance(crossbow, point),
                    SupportFingerRadius * Vector3.Distance(_handL.position, middle.position), 1f - turn);
        }

        private BowHandFit.PalmBone[][] _crossbowPalms;
        private Animator _crossbowPalmsFrom;

        /// <summary>A finger's half thickness as a share of the hand's length from the wrist to the middle knuckle (first-person hands: 9-10 mm on 95-115 mm).</summary>
        public const float SupportFingerRadius = .09f;

        /// <summary>Where the left grip goes so that the middle knuckle is at <paramref name="knuckle"/> with the grip turned <paramref name="grip"/>; both are rigid in the hand.</summary>
        private Vector3 SupportGripFor(Vector3 knuckle, Quaternion grip)
        {
            Transform middle = animator != null ? animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal) : null;
            if (middle == null || _leftWeaponGrip == null) return knuckle;
            Vector3 inGrip = Quaternion.Inverse(_leftWeaponGrip.rotation) * (middle.position - _leftWeaponGrip.position);
            return knuckle - grip * inGrip;
        }

        public void PoseBowGuard(Transform frame, BowPresentation bow)
        {
            if (!ResolveBones() || frame == null || bow == null) return;
            PoseFingers(false, 0f);
            EnsureWeaponGrips();
            _bowCant = 0f;
            bow.transform.localPosition = Vector3.zero;
            bow.transform.localRotation = Quaternion.identity;
            bow.SetDraw(0f);
            bow.ShowArrow(false);
            bow.PlaceBundle(default, default, false);
            SolveArmWithWrist(_upperL, _lowerL, _handL, _leftWeaponGrip, bow.transform.TransformPoint(BowGuardPose.LeftGrip),
                bow.transform.rotation, frame.rotation * LeftPole);
            SolveArmWithWrist(_upperR, _lowerR, _handR, gripRight, bow.transform.TransformPoint(BowGuardPose.RightGrip),
                bow.transform.rotation, frame.rotation * RightPole);
        }

        // First-person string hand (aim frame): where it waits when the bow is not drawn, how its grip is turned there and on
        // the string, and the draw fraction by which it has reached the string.
        public static readonly Vector3 BowStringHandRest = new Vector3(.24f, -.26f, .42f);
        public static readonly Vector3 BowStringHandRestEuler = new Vector3(-15f, 20f, 90f);
        public static readonly Vector3 BowStringHandEuler = new Vector3(0f, 25f, 90f);
        public const float BowHandOnStringAt = .18f;

        // ---- Nocking and reloading (aim frame; our own motion on the reference's timing) -------------------------------------
        /// <summary>The quiver on the right hip and the pack behind the right shoulder: both outside the picture.</summary>
        public static readonly Vector3 BowQuiver = new Vector3(.40f, -.62f, .18f), BowPack = new Vector3(.36f, .34f, -.02f);
        /// <summary>
        /// Which way an arrow points while it is carried by its nock end: forward and towards the bow, so the shaft is in the
        /// picture (hanging tip-down it was below it), and a handful of arrows on its way to the quiver: tips down.
        /// </summary>
        public static readonly Vector3 BowArrowCarry = new Vector3(-.34f, .12f, .93f), BowBundleCarry = new Vector3(-.12f, -.80f, .58f);
        /// <summary>A reload lowers and cants the bow (bow space) while the string hand works.</summary>
        public static readonly Vector3 BowReloadDrop = new Vector3(.02f, -.10f, -.03f), BowReloadCantEuler = new Vector3(8f, 0f, -26f);
        /// <summary>
        /// Reload, as fractions of its time: the hand has reached the pack, comes back with a handful of arrows, has put them
        /// into the hip quiver, is back at rest. The reference recurve reload lasts 2.5 s with sound cues at its start and at
        /// 1.08 s (0.43): the arrows appear at that cue. The reference keeps its spare arrows at the bow; with the quiver on the
        /// hip (user decision) a reload refills that quiver.
        /// </summary>
        public const float BowReloadReachBy = .30f, BowReloadBundleAt = .43f, BowReloadStowBy = .78f, BowReloadDoneBy = .90f;
        private Vector3 _bowHandLocal;
        private float _bowHandOn, _bowCant;
        private bool _bowHandSet;
        private Transform _bowHold;
        private BowHandFit.Grip _bowGrip;

        /// <summary>The bow hand's hold point (a child of the left hand, <see cref="BowHandFit.HoldPoint"/>), placed this frame; null before a bow pose.</summary>
        public Transform BowHold => _bowHold;

        // Puts the left hand's hold point on the hand and says where on the bow it goes; false on a rig without finger bones.
        private bool PlaceBowHold(out Vector3 onBow)
        {
            onBow = default;
            if (animator == null || _handL == null) return false;
            if (_bowGrip == null || _bowGrip.Hand != _handL) _bowGrip = BowHandFit.Grip.For(animator, true);
            if (_bowGrip == null) return false;
            // The knuckles where the glove's mesh has them (the avatar spreads them to twice as far apart).
            _bowGrip.RestPalm();
            if (!_bowGrip.HoldPoint(out Vector3 point, out Quaternion handFrame, out float indexAbove)) return false;
            if (_bowHold == null)
            {
                _bowHold = new GameObject("BowHold_L").transform;
                _bowHold.SetParent(_handL, false);
            }
            _bowHold.SetPositionAndRotation(point, handFrame);
            onBow = BowHandFit.GripOnBow(indexAbove);
            return true;
        }

        public void PoseBow(Transform frame, BowPresentation bow, float draw, float reload = -1f)
        {
            if (!ResolveBones() || frame == null || bow == null) return;
            bool reloading = reload >= 0f;
            float stringDraw = reloading ? 0f : BowPresentation.StringDraw(draw);
            PoseFingers(true, stringDraw);
            EnsureWeaponGrips();
            float cant = reloading ? Mathf.SmoothStep(0f, 1f, reload / .15f) * (1f - Mathf.SmoothStep(0f, 1f, (reload - .85f) / .15f)) : 0f;
            _bowCant = Application.isPlaying ? Mathf.MoveTowards(_bowCant, cant, Time.deltaTime * 6f) : cant;
            bow.transform.localPosition = BowReloadDrop * _bowCant;
            bow.transform.localRotation = Quaternion.Euler(BowReloadCantEuler * _bowCant);
            bow.SetDraw(stringDraw);
            // The bow hand on the riser's grip as other players' bodies hold it (BowHandFit): the riser through the palm, the index
            // under the shelf, the knuckles turned towards the target; then its fingers closed onto the leather.
            if (PlaceBowHold(out Vector3 holdOnBow))
            {
                SolveArmWithWrist(_upperL, _lowerL, _handL, _bowHold, bow.transform.TransformPoint(holdOnBow),
                    bow.transform.rotation * BowHandFit.FrameOnBow, frame.rotation * LeftPole);
                _bowGrip.Close(bow.transform);
            }
            // Bow handle and string are vertical; the sword's +90-degree mapping is wrong here.
            else SolveArmWithWrist(_upperL, _lowerL, _handL, _leftWeaponGrip, bow.transform.position,
                bow.transform.rotation, frame.rotation * LeftPole);
            if (_stringGrip == null)
            {
                _stringGrip = new GameObject("StringHook_R").transform;
                _stringGrip.SetParent(_handR, false);
            }
            var index = animator.GetBoneTransform(HumanBodyBones.RightIndexDistal);
            var middle = animator.GetBoneTransform(HumanBodyBones.RightMiddleDistal);
            _stringGrip.position = index != null && middle != null ? Vector3.Lerp(index.position, middle.position, .5f) : gripRight.position;
            _stringGrip.rotation = gripRight.rotation;
            // Not drawing: the string hand waits low on the right. A draw begins at the quiver on the right hip: the hand goes
            // down for an arrow, brings it up by its nock end and sets it on the string, then pulls. After the release the hand
            // eases back from where it let go. A reload fetches a handful of arrows from the pack and drops them into the quiver.
            Vector3 nockLocal = frame.InverseTransformPoint(bow.transform.TransformPoint(bow.Nock));
            Vector3 hand = BowStringHandRest;
            float onString = 0f, turn = 0f;
            bool arrowInHand = false, bundleInHand = false;
            if (reloading)
            {
                if (reload < BowReloadReachBy) hand = Vector3.Lerp(BowStringHandRest, BowPack, Mathf.SmoothStep(0f, 1f, reload / BowReloadReachBy));
                else if (reload < BowReloadBundleAt) hand = BowPack;
                else if (reload < BowReloadStowBy)
                {
                    float k = Mathf.SmoothStep(0f, 1f, (reload - BowReloadBundleAt) / (BowReloadStowBy - BowReloadBundleAt));
                    // Through the picture on the way down, so the arrows are seen.
                    hand = Vector3.Lerp(BowPack, BowQuiver, k) + new Vector3(-.16f, 0f, .30f) * Mathf.Sin(Mathf.PI * k);
                    bundleInHand = true;
                }
                else if (reload < BowReloadDoneBy) hand = BowQuiver;
                else hand = Vector3.Lerp(BowQuiver, BowStringHandRest, Mathf.SmoothStep(0f, 1f, (reload - BowReloadDoneBy) / (1f - BowReloadDoneBy)));
            }
            else if (draw > 0f)
            {
                if (draw < BowPresentation.ArrowTakenAt)
                    hand = Vector3.Lerp(BowStringHandRest, BowQuiver, Mathf.SmoothStep(0f, 1f, draw / BowPresentation.ArrowTakenAt));
                else if (draw < BowPresentation.ArrowNockedAt)
                {
                    float k = Mathf.SmoothStep(0f, 1f, (draw - BowPresentation.ArrowTakenAt) / (BowPresentation.ArrowNockedAt - BowPresentation.ArrowTakenAt));
                    hand = Vector3.Lerp(BowQuiver, nockLocal, k) + new Vector3(.05f, .04f, 0f) * Mathf.Sin(Mathf.PI * k);
                    onString = k; turn = k; arrowInHand = true;
                }
                else { hand = nockLocal; onString = 1f; }
            }
            if (reloading || draw > 0f || !Application.isPlaying || !_bowHandSet)
            {
                _bowHandLocal = hand; _bowHandOn = onString; _bowHandSet = true;
            }
            else
            {
                _bowHandLocal = Vector3.Lerp(_bowHandLocal, hand, 1f - Mathf.Exp(-9f * Time.deltaTime));
                _bowHandOn = Mathf.MoveTowards(_bowHandOn, 0f, Time.deltaTime * 4f);
            }
            // The drawing hand comes onto the string from the right, back of the hand up, fingers hooked over the string.
            Quaternion across = bow.transform.rotation * Quaternion.Euler(BowStringHandEuler);
            Quaternion rotation = Quaternion.Slerp(frame.rotation * Quaternion.Euler(BowStringHandRestEuler), across, _bowHandOn);
            SolveArmWithWrist(_upperR, _lowerR, _handR, _stringGrip, frame.TransformPoint(_bowHandLocal), rotation, frame.rotation * RightPole);

            Quaternion carried = frame.rotation * Quaternion.LookRotation(BowArrowCarry.normalized, Vector3.up);
            if (arrowInHand) bow.PlaceArrow(_stringGrip.position, Quaternion.Slerp(carried, bow.ArrowOnStringRotation, turn * turn));
            else bow.ShowArrow(!reloading && draw >= BowPresentation.ArrowNockedAt);
            bow.PlaceBundle(_stringGrip.position, frame.rotation * Quaternion.LookRotation(BowBundleCarry.normalized, Vector3.up), bundleInHand);
        }

#endif
        /// <summary>
        /// The pattern base (aim frame) brought to what an arm can reach: offsets from the guard base are compressed per axis around the
        /// viewmodel hand centre. The blade ROTATION is never changed, so the sweep direction stays the pattern's.
        /// </summary>
        public static Vector3 ViewHand(Vector3 localBase)
        {
            Vector3 d = localBase - PatternRest;
            return HandCenter + new Vector3(d.x * HandScale.x, d.y * HandScale.y, d.z * HandScale.z);
        }

        /// <summary>Pulls a point (aim frame, the camera's own frame) back inside the view cone, <see cref="FrustumFill"/> of the half field of view, and beyond the near plane.</summary>
        public static Vector3 ClampToView(Camera camera, Vector3 local)
        {
            float fov = camera != null ? camera.fieldOfView : 70f;
            float aspect = camera != null ? Mathf.Max(0.5f, camera.aspect) : 16f / 9f;
            float near = camera != null ? camera.nearClipPlane : 0.05f;
            float halfV = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * FrustumFill;
            float halfH = halfV * aspect;
            local.z = Mathf.Max(local.z, near + 0.15f);
            local.x = Mathf.Clamp(local.x, -local.z * halfH, local.z * halfH);
            local.y = Mathf.Clamp(local.y, -local.z * halfV, local.z * halfV);
            return local;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Vector3 _fingerLocalR;

        /// <summary>Turns <paramref name="target"/> about its handle axis (+Y) so the hand's finger direction follows the forearm.</summary>
        /// <summary>After a pose with a weapon in both hands: how far the second hand's grip is from the handle (m) and how far its arm is extended (1 = straight).</summary>
        public float SecondGripMiss { get; private set; }
        public float SecondGripStretch { get; private set; }
        private Vector3 _fingerLocalL;
        private Quaternion RollToForearm(Quaternion target, Vector3 forearm, Transform hand, Transform effector)
        {
            bool left = hand == _handL;
            Vector3 fingerLocal = left ? _fingerLocalL : _fingerLocalR;
            if (fingerLocal == Vector3.zero)
            {
                Transform middle = animator != null ? animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal) : null;
                if (middle == null) return target;
                fingerLocal = Quaternion.Inverse(hand.rotation) * (middle.position - hand.position);
                if (left) _fingerLocalL = fingerLocal; else _fingerLocalR = fingerLocal;
            }
            Quaternion effectorLocal = Quaternion.Inverse(hand.rotation) * effector.rotation;
            Quaternion handRotation = target * Quaternion.Inverse(effectorLocal);
            Vector3 axis = target * Vector3.up;
            Vector3 fingers = Vector3.ProjectOnPlane(handRotation * fingerLocal, axis);
            Vector3 wanted = Vector3.ProjectOnPlane(forearm, axis);
            if (fingers.sqrMagnitude < 1e-8f || wanted.sqrMagnitude < 1e-8f) return target;
            return Quaternion.AngleAxis(Vector3.SignedAngle(fingers, wanted, axis), axis) * target;
        }

        private bool ResolveBones()
        {
            if (_upperR != null && _upperL != null) return true;
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            if (animator == null) return false;
            _upperR = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _lowerR = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _handR = animator.GetBoneTransform(HumanBodyBones.RightHand);
            _upperL = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _lowerL = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _handL = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            _clavR = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
            _clavL = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
            return _upperR != null && _lowerR != null && _handR != null && _upperL != null && _lowerL != null && _handL != null;
        }

        /// <summary>
        /// Analytic two-bone solver: puts <paramref name="effector"/> (a child of <paramref name="hand"/>, or the hand itself) at
        /// <paramref name="targetPosition"/> with <paramref name="targetRotation"/>; the elbow bends towards <paramref name="poleDirection"/>.
        /// A target beyond the arm's reach is approached as far as the arm stretches.
        /// </summary>
        private void SolveArmWithWrist(Transform upper, Transform lower, Transform hand, Transform effector,
            Vector3 targetPosition, Quaternion targetRotation, Vector3 poleDirection)
        {
            Vector3 handForward = Vector3.zero;
            if (alignWristToGrip && animator != null && (_mainData == null || !_mainData.IsRanged))
            {
                var middle = animator.GetBoneTransform(hand == _handL
                    ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                if (middle != null)
                    handForward = Quaternion.Inverse(hand.rotation) * (middle.position - hand.position);
            }
            SolveArm(upper, lower, hand, effector, targetPosition, targetRotation, poleDirection, handForward);
        }

        public static void SolveArm(Transform upper, Transform lower, Transform hand, Transform effector, Vector3 targetPosition, Quaternion targetRotation, Vector3 poleDirection,
            Vector3 localHandForward = default)
        {
            // Rotation-only local offset retains the mannequin's scale. InverseTransformPoint
            // removes that scale and leaves the grip short of its target on scaled viewmodels.
            Vector3 effectorLocal = Quaternion.Inverse(hand.rotation) * (effector.position - hand.position);
            Quaternion effectorRotationLocal = Quaternion.Inverse(hand.rotation) * effector.rotation;
            Quaternion handRotation = targetRotation * Quaternion.Inverse(effectorRotationLocal);
            Vector3 wrist = targetPosition - handRotation * effectorLocal;

            Vector3 a = upper.position;
            float l1 = (lower.position - a).magnitude;
            float l2 = (hand.position - lower.position).magnitude;
            if (l1 < 1e-4f || l2 < 1e-4f) return;
            Vector3 toTarget = wrist - a;
            float distance = toTarget.magnitude;
            if (distance < 1e-4f) return;
            Vector3 direction = toTarget / distance;
            float reach = Mathf.Clamp(distance, Mathf.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-3f);
            wrist = a + direction * reach;

            float cos = Mathf.Clamp((l1 * l1 + reach * reach - l2 * l2) / (2f * l1 * reach), -1f, 1f);
            float sin = Mathf.Sqrt(1f - cos * cos);
            Vector3 pole = Vector3.ProjectOnPlane(poleDirection, direction);
            // Choose the elbow swivel that continues the forearm into the knuckles.
            // Wrist and grip targets retain their exact position and orientation.
            if (localHandForward.sqrMagnitude > 1e-8f)
            {
                Vector3 aligned = Vector3.ProjectOnPlane(-(handRotation * localHandForward), direction);
                if (aligned.sqrMagnitude > 1e-8f)
                    pole = Vector3.RotateTowards(pole.normalized, aligned.normalized, Mathf.PI / 3f, 0f);
            }
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.ProjectOnPlane(Vector3.down, direction);
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.ProjectOnPlane(Vector3.right, direction);
            pole.Normalize();
            Vector3 elbow = a + direction * (l1 * cos) + pole * (l1 * sin);

            upper.rotation = Quaternion.FromToRotation(lower.position - a, elbow - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, wrist - lower.position) * lower.rotation;

            hand.rotation = handRotation;
        }

        // ---- anatomical ranges (HumanJointRanges) -----------------------------------------------------------

        private HumanJointRanges.Body _anatomy;
        private readonly float[] _readings = new float[HumanJointRanges.MotionCount * 2];
        private readonly float[] _elbowSwing = new float[2];
        // The hand against the forearm. The shoulder's ranges are not read here: the arms hang from the camera, not from a chest.
        private static readonly HumanJointRanges.Motion[] HandMotions = { HumanJointRanges.Motion.Forearm, HumanJointRanges.Motion.WristBend, HumanJointRanges.Motion.WristSide };
        /// <summary>Price of an elbow swing (per degree), and of changing it from the last frame's, against a degree squared past a range.</summary>
        public const float ElbowSwingPrice = .02f, ElbowSwingChangePrice = .02f;

        private float HandOverflow(int side)
        {
            HumanJointRanges.Measure(_anatomy, _readings);
            float sum = 0f;
            foreach (HumanJointRanges.Motion motion in HandMotions)
            {
                float value = _readings[HumanJointRanges.Slot(motion, side)];
                if (float.IsNaN(value)) continue;
                float beyond = HumanJointRanges.For(motion).Beyond(value);
                sum += beyond * beyond;
            }
            return sum;
        }

        /// <summary>
        /// After an arm is solved: swings the elbow about the shoulder-wrist line (the hand stays where and how it is) to where the
        /// forearm and the wrist are inside their ranges, or nearest them. The hand is never turned: on 6 Dec 2026 turning the
        /// sword hand back into range turned the blade 3-41 degrees off the pattern's damage blade in 44 FirstPersonSwingTests
        /// cases. A wrist still past its range is the pattern's or the pose's to change (EmberdelveAnatomyAudit lists them).
        /// </summary>
        private void KeepInRange(int side)
        {
            if (_anatomy == null) _anatomy = HumanJointRanges.Body.From(animator);
            if (_anatomy == null) return;
            Transform upper = side == 0 ? _upperR : _upperL, lower = side == 0 ? _lowerR : _lowerL, hand = side == 0 ? _handR : _handL;
            if (upper == null || lower == null || hand == null || !_anatomy.HasHand(side)) return;
            float now = HandOverflow(side);
            if (now <= 0f) { _elbowSwing[side] = 0f; return; }
            Vector3 axis = hand.position - upper.position;
            if (axis.sqrMagnitude > 1e-8f)
            {
                axis.Normalize();
                Quaternion upperStart = upper.rotation, handStart = hand.rotation;
                float best = 0f, bestCost = now + ElbowSwingChangePrice * Mathf.Abs(_elbowSwing[side]);
                for (int i = -9; i <= 9; i++)
                {
                    if (i == 0) continue;
                    float swing = i * 10f;
                    upper.rotation = Quaternion.AngleAxis(swing, axis) * upperStart; hand.rotation = handStart;
                    float cost = HandOverflow(side) + ElbowSwingPrice * Mathf.Abs(swing) + ElbowSwingChangePrice * Mathf.Abs(swing - _elbowSwing[side]);
                    if (cost < bestCost) { bestCost = cost; best = swing; }
                }
                upper.rotation = Quaternion.AngleAxis(best, axis) * upperStart; hand.rotation = handStart;
                _elbowSwing[side] = best;
            }
        }

        // ---- forearm twist ---------------------------------------------------------------------------------

        private const float ForearmTwistShare = 0.6f;
        private Quaternion _restHandInForearmR = Quaternion.identity, _restHandInForearmL = Quaternion.identity;
        private bool _restHandsCaptured;

        /// <summary>Remembers each hand's natural orientation relative to its forearm, from the animator's idle pose (before any solve).</summary>
        private void CaptureRestHands()
        {
            if (_restHandsCaptured) return;
            _restHandInForearmR = Quaternion.Inverse(_lowerR.rotation) * _handR.rotation;
            _restHandInForearmL = Quaternion.Inverse(_lowerL.rotation) * _handL.rotation;
            _restHandsCaptured = true;
        }

        /// <summary>
        /// Run once per frame after an arm is solved. The solver puts the hand on its exact target rotation, but the forearm only swings, so the
        /// whole roll of the grip is wrung out at the wrist. Twisting the forearm about its own axis (which moves neither elbow nor hand) takes a
        /// share of that roll, and the hand keeps its target rotation.
        /// </summary>
        private static void ShareForearmTwist(Transform lower, Transform hand, Quaternion restInForearm)
        {
            Vector3 axis = Quaternion.Inverse(lower.rotation) * (hand.position - lower.position);
            if (axis.sqrMagnitude < 1e-8f) return;
            axis.Normalize();
            Quaternion handRotation = hand.rotation;
            Quaternion excess = Quaternion.Inverse(lower.rotation) * handRotation * Quaternion.Inverse(restInForearm);
            if (excess.w < 0f) excess = new Quaternion(-excess.x, -excess.y, -excess.z, -excess.w);
            float along = excess.x * axis.x + excess.y * axis.y + excess.z * axis.z;
            var twist = new Quaternion(axis.x * along, axis.y * along, axis.z * along, excess.w);
            float length = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            if (length < 1e-6f) return;
            twist = new Quaternion(twist.x / length, twist.y / length, twist.z / length, twist.w / length);
            lower.rotation = lower.rotation * Quaternion.Slerp(Quaternion.identity, twist, ForearmTwistShare);
            hand.rotation = handRotation;
        }
#endif
    }
}
