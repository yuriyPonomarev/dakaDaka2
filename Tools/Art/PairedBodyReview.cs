// Temporary review-mirror Editor script. Run PairedBodyReview.Run in a visible Editor with
// DAKADAKA_TESTKIT=off and --ember-profile-dir <mirror>/Logs/acceptance/<new-run>/profile.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using DakaDaka.CryptDemo;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.InputLayer;
using Emberdelve.Player;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class PairedBodyReview
{
    private const string Pending = "PairedBodyReview.Output";
    private const string ExitCode = "PairedBodyReview.Exit";
    internal const int MapSeed = 506272425;

    static PairedBodyReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            string output = SessionState.GetString(Pending, "");
            if (output.Length == 0) return;
            SessionState.EraseString(Pending);
            var root = new GameObject("PairedBodyReview");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<PairedBodyReviewRunner>().Output = output;
        };
        EditorApplication.update += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            int code = SessionState.GetInt(ExitCode, -1);
            if (code < 0) return;
            SessionState.EraseInt(ExitCode);
            EditorApplication.Exit(code);
        };
    }

    public static void Run()
    {
        if (Application.isBatchMode || Array.IndexOf(Environment.GetCommandLineArgs(), "-executeMethod") >= 0)
            throw new InvalidOperationException("Interactive GameView recording deferred. Use RunBatchRaidCameraReview.ps1 for background camera frames.");
        if (EditorWindow.focusedWindow == null || EditorWindow.focusedWindow.GetType().FullName != "UnityEditor.GameView")
            throw new InvalidOperationException("Interactive recording requires an already active GameView.");
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        if (!string.Equals(project.Replace('\\', '/'), "D:/DakaDaka_mirrors/review", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Paired recording is for the review mirror only.");
        if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Start an idle visible Editor for Game View and audio recording.");
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "--ember-profile-dir");
        if (i < 0 || i + 1 >= args.Length || Array.LastIndexOf(args, "--ember-profile-dir") != i)
            throw new InvalidOperationException("Pass one fresh --ember-profile-dir under Logs/acceptance/<run>/profile.");
        string profile = Path.GetFullPath(args[i + 1]).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string output = Path.GetDirectoryName(profile);
        string acceptance = Path.Combine(project, "Logs", "acceptance") + Path.DirectorySeparatorChar;
        if (output == null || !output.StartsWith(acceptance, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(profile).Equals("profile", StringComparison.OrdinalIgnoreCase) ||
            (Directory.Exists(profile) && Directory.EnumerateFileSystemEntries(profile).Any()) ||
            (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any(path =>
                !path.Equals(profile, StringComparison.OrdinalIgnoreCase))))
            throw new InvalidOperationException("The profile and its evidence directory must be fresh.");
        Directory.CreateDirectory(profile);
        EditorSceneManager.OpenScene("Assets/DakaDakaCryptDemo/CryptMiniMap.unity");
        var map = Object.FindFirstObjectByType<MiniMapAssembler>();
        if (map == null || map.raidHosted) throw new InvalidOperationException("The offline CryptMiniMap scene is required.");
        map.seed = MapSeed;
        EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        Application.runInBackground = true;
        SessionState.SetString(Pending, output);
        EditorApplication.EnterPlaymode();
    }

    internal static void Finish(bool ok)
    {
        if (Environment.GetCommandLineArgs().Contains("-executeMethod")) SessionState.SetInt(ExitCode, ok ? 0 : 1);
        EditorApplication.ExitPlaymode();
    }
}

// Preview events enter between the normal PlayerAvatar presenter (0) and the shared body solve (100).
[DefaultExecutionOrder(50)]
public sealed class PairedWarriorPeakInput : MonoBehaviour
{
    internal Action Apply;
    private void LateUpdate() => Apply?.Invoke();
}

[DefaultExecutionOrder(32000)]
public sealed class PairedBodyReviewRunner : MonoBehaviour
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly bool WarriorPeaks = Environment.GetCommandLineArgs().Contains("-warriorPosePeaks");
    private static readonly int Fps = WarriorPeaks ? 60 : 30;
    private string _peakLabel, _peakExpected;
    private float _peakSeconds;
    private bool _savePeak;
    private readonly HashSet<string> _peakPairs=new HashSet<string>();
    private PairedWarriorPeakInput _peakInput;
    private const int PanelWidth = 960;
    private const int PanelHeight = 540;
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static readonly MethodInfo ApplyView = typeof(BodyFirstPersonView).GetMethod("LateUpdate", Instance);
    private static readonly FieldInfo MainModel = typeof(RemoteWeaponPresentation).GetField("_mainObject", Instance);
    private static readonly MethodInfo IntersectMesh = typeof(HandleUtility).GetMethod("IntersectRayMesh",
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
        new[] { typeof(Ray), typeof(Mesh), typeof(Matrix4x4), typeof(RaycastHit).MakeByRefType() }, null);
    private static readonly HumanBodyBones[] Hands = { HumanBodyBones.LeftHand, HumanBodyBones.RightHand };
    private static readonly HumanBodyBones[] Thumbs = { HumanBodyBones.LeftThumbProximal, HumanBodyBones.RightThumbProximal };
    private static readonly string[] Digits = { "thumb", "index", "middle", "ring", "little" };
    private readonly HashSet<string> _stills = new HashSet<string>();
    private readonly HashSet<string> _occludedStills = new HashSet<string>();
    private readonly HashSet<string> _coverage = new HashSet<string>();
    private readonly Dictionary<string, int> _hits = new Dictionary<string, int>();
    private readonly HashSet<string> _reactions = new HashSet<string>();
    private readonly Dictionary<string, float> _walks = new Dictionary<string, float>();
    private RunDirector _director;
    private PlayerRig _rig;
    private BodyFirstPersonView _view;
    private RemoteWeaponPresentation _body;
    private Animator _animator;
    private Animator _reviewSkinRig;
    private readonly Dictionary<SkinnedMeshRenderer, (bool perRender, bool offscreen)> _skinSettings = new Dictionary<SkinnedMeshRenderer, (bool, bool)>();
    private EnemyAgent _target;
    private Pose _targetOrigin;
    private Animator _targetAnimator;
    private LocalCombatAuthority _authority;
    private RangedCombat _ranged;
    private MeleeCombat _melee;
    private Camera _eyes, _outside, _matched;
    private RenderTexture _originalEyeTarget, _eyesTexture, _outsideTexture, _matchedOutside, _matchedInside;
    private RecorderController _recorder;
    private StreamWriter _frames, _points, _events;
    private Exception _frameError;
    private string _segment = "", _weaponId = "", _still = "", _lastPhase = "";
    private int _recordFrame, _phaseFrame, _shotFrame = -1, _lastHitFrame = -1, _fullDrawFrame = -1;
    private int _shots, _samples, _unpaired;
    private float _wristMax, _jointMax, _angleMax, _eyeMax, _eyeAngleMax, _cameraMax;
    private bool _timingChanged, _modeFailed, _finished;
    private int _missingFingerSamples, _fallbackEyeFrames;
    private bool _restored;
    private PropertyInfo _pressed, _held, _released, _move, _secondary;

    internal string Output { get; set; }

    private IEnumerator Start()
    {
        var steps = new Stack<IEnumerator>();
        steps.Push(Review());
        while (steps.Count != 0 && _frameError == null)
        {
            IEnumerator step = steps.Peek();
            bool more;
            try { more = step.MoveNext(); }
            catch (Exception ex) { _frameError = ex; break; }
            if (!more) { steps.Pop(); continue; }
            if (step.Current is IEnumerator nested) { steps.Push(nested); continue; }
            yield return step.Current;
        }
        Finish();
    }

    private IEnumerator Review()
    {
        float timeout = Time.realtimeSinceStartup + 90f;
        while (Time.realtimeSinceStartup < timeout)
        {
            _director = Object.FindFirstObjectByType<RunDirector>();
            if (_director != null && _director.Player != null && _director.Player.IsInPlay && !_director.Player.IsDead) break;
            yield return null;
        }
        _rig = _director?.Player;
        if (_rig == null || !_rig.IsInPlay || _rig.IsDead || !BodyFirstPersonView.Enabled || ApplyView == null || MainModel == null)
            throw new InvalidOperationException("Living local player and actual body view required.");
        _pressed = InputOverride("PrimaryPressedOverride");
        _held = InputOverride("PrimaryHeldOverride");
        _released = InputOverride("PrimaryReleasedOverride");
        _secondary = InputOverride("SecondaryHeldOverride");
        _move = InputOverride("MoveOverride");
        _ranged = _rig.GetComponent<RangedCombat>();
        _melee = _rig.GetComponent<MeleeCombat>();
        if (_ranged == null || _melee == null || !Emberdelve.Combat.CombatRegistry.TryScene(out var authority) || !(authority is LocalCombatAuthority local))
            throw new InvalidOperationException("Offline combat authority and local weapon components required.");
        _authority = local;
        _authority.HitResolved += OnHit;
        _authority.ProjectileLaunched += OnShot;
        var assembler = Object.FindFirstObjectByType<MiniMapAssembler>();
        if (assembler == null || assembler.Nav == null || assembler.Plan == null || assembler.Layout == null || assembler.Plan.seed != PairedBodyReview.MapSeed)
            throw new InvalidOperationException("The pinned offline CryptMiniMap layout did not reach Play Mode.");
        FindReviewLane(assembler.Nav, _rig.transform.position, _director.Config.levelMask, out Vector3 first, out Vector3 lane);
        // Keep live mobs as authority targets. Hold their attack AI so the player remains available for all three weapons.
        EnemyAgent[] enemies = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None)
            .Where(enemy => enemy.isActiveAndEnabled && !enemy.IsDead && !enemy.IsDormant && !enemy.IsWaking)
            .OrderBy(enemy => enemy.IsArcher ? 0 : 1).ThenBy(enemy => enemy.CombatId).ToArray();
        if (enemies.Length == 0) throw new InvalidOperationException("No live standing targets in CryptMiniMap.");
        foreach (EnemyAgent enemy in Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None)) enemy.SetStunned(true);

        CharacterClassData archer = Asset<CharacterClassData>("Class_Archer");
        CharacterClassData warrior = Asset<CharacterClassData>("Class_Warrior");
        CharacterClassData fencer = Instantiate(archer);
        fencer.primaryWeapon = archer.secondaryWeapon != null && !archer.secondaryWeapon.IsRanged
            ? archer.secondaryWeapon : Asset<WeaponData>("Weapon_EmberRapier");
        string rapierId = fencer.primaryWeapon.weaponId;
        if (rapierId.IndexOf("rapier", StringComparison.OrdinalIgnoreCase) < 0 || warrior.primaryWeapon?.weaponId != "arming_sword" ||
            archer.primaryWeapon == null || !archer.primaryWeapon.IsRanged)
            throw new InvalidOperationException("The requested class weapon loadout is unavailable.");

        float yaw = Mathf.Atan2(lane.x, lane.z) * Mathf.Rad2Deg;
        _rig.Movement.TeleportTo(first);
        _rig.Look.ApplyAimPose(yaw, 0f);
        PrepareCameras();
        _frames = Writer("frames.csv", "frame,unity_frame,sim_time,segment,weapon,phase,phase_frames,bow_3p,bow_1p,sword_3p,sword_1p,draw_3p,draw_1p,swing_id_3p,swing_id_1p,swing_elapsed_3p,swing_elapsed_1p,left_wrist_deg,right_wrist_deg,max_joint_or_proxy_mm,max_bend_deg,weapon_from_eyes_delta_mm,weapon_from_eyes_delta_deg,camera_to_eye_anchor_mm,head_scale_3p,head_scale_1p,eye_bones,screen_w,screen_h,target_id,target_hp,target_state_hit");
        _points = Writer("hands.csv", "frame,weapon,phase,hand,joint,third_x_mm,third_y_mm,third_z_mm,first_x_mm,first_y_mm,first_z_mm,delta_mm,third_bend_deg,first_bend_deg,bend_delta_deg");
        _events = Writer("events.tsv", "frame\tunity_frame\tsim_time\tsegment\tweapon\tevent\tdetails");
        Event("scene", $"{_rig.gameObject.scene.name}; layout {assembler.Layout.name}; seed {assembler.Plan.seed}; AI held; live targets");
        Event("lane", $"player feet={first:F3} forward={lane:F3}");
        _rig.ApplyClass(archer, _director.Config);
        _weaponId = archer.primaryWeapon.weaponId;
        yield return Wait(0.5f, "equip-bow");
        StartRecording();
        _target = StageTarget(enemies, first + lane * 8f, -lane);
        yield return Wait(.8f, "bow-ready");
        yield return Walk(.55f, "archer-walk");
        yield return AimAndSettle("bow-aim");
        yield return Attack(1.9f, "bow-draw");
        yield return Wait(1.3f, "bow-release-recovery");
        _rig.Look.ApplyPitch(40f);
        yield return Wait(.6f, "bow-look-down");
        _rig.Look.ApplyPitch(0f);

        yield return ReviewMelee(fencer, rapierId, enemies, first, lane, yaw, walk: false);
        yield return ReviewMelee(warrior, "arming_sword", enemies, first, lane, yaw, walk: true);
        _rig.Look.ApplyPitch(Environment.GetCommandLineArgs().Contains("-kneeLimit") ? 85f : 75f);
        yield return Wait(1.0f, "warrior-look-down");
        _rig.Look.ApplyPitch(0f);
        yield return Wait(.6f, "complete");
        if (WarriorPeaks) yield return ReviewWarriorPeaks(warrior.primaryWeapon);
    }

    // The local rig and its normal head/eye cameras remain active. Only the displayed
    // combat state in these extra frames is supplied explicitly. Authority proof is separate.
    private IEnumerator ReviewWarriorPeaks(WeaponData weapon)
    {
        _peakInput = gameObject.AddComponent<PairedWarriorPeakInput>();
        var cut = weapon.swingPatterns.Single(p => p.patternId == "arming_cut_1");
        var thrust = weapon.swingPatterns.Single(p => p.patternId == "arming_thrust");
        if (!weapon.TryResolveRiposteStrike(0,out _,out var riposte))
            throw new InvalidOperationException("No first Warrior riposte");
        float deflected = new CombatFlowTuning().deflectedSeconds;
        try
        {
            yield return PeakSequence("first-cut",cut,cut.Timing.Total,false,false,37,38);
            yield return PeakSequence("rest",null,.5f,false,false);
            yield return PeakSequence("pre-parry",cut,cut.Timing.ActiveEnd,false,false);
            yield return PeakSequence("deflected",null,deflected,false,true,3,4,5);
            yield return PeakSequence("rest",null,.5f,false,false);
            yield return PeakSequence("guard",null,.5f,true,false);
            yield return PeakSequence("riposte",riposte,riposte.Timing.Total,false,false,19,20,21);
            yield return PeakSequence("rest",null,.5f,false,false);
            yield return PeakSequence("thrust",thrust,thrust.Timing.Total,false,false,46);
            if (_peakPairs.Count!=9) throw new InvalidOperationException("Expected 9 two-camera peak pairs; got "+_peakPairs.Count);
        }
        finally
        {
            _peakInput.Apply=null;
            Destroy(_peakInput);
            _peakLabel=_peakExpected=null;
            _savePeak=false;
        }
    }

    private IEnumerator PeakSequence(string name,SwingPatternData pattern,float duration,bool guard,bool deflect,params int[] captures)
    {
        _segment="presentation-only-"+name;
        _peakLabel="preview-"+name;
        _peakExpected=deflect ? CombatReactionKind.Deflected.ToString() : guard ? "guard" : pattern!=null ? pattern.patternId : null;
        for(int tick=0;tick<Mathf.CeilToInt(duration*60f);tick++)
        {
            float seconds=tick/60f;
            _peakSeconds=seconds;
            _savePeak=Array.IndexOf(captures,tick)>=0;
            _peakInput.Apply=() =>
            {
                var frame=new SwingFrame(_rig.AimOrigin,Quaternion.LookRotation(_rig.AimDirection));
                _body.Present("arming_sword","",pattern!=null ? pattern.patternId : "",guard,pattern!=null,seconds,
                              pattern!=null ? pattern.Timing : default,frame,bot:true);
                _body.PresentReaction(deflect ? new CombatReactionState(CombatReactionKind.Deflected,duration-seconds,duration) : default);
            };
            yield return null;
        }
    }

    private static void FindReviewLane(NavGridData nav, Vector3 near, int mask, out Vector3 root, out Vector3 heading)
    {
        VectorInt center = nav.CellFromWorld(near);
        const float span = 8.5f;
        for (int radius = 0; radius <= 7; radius++)
        for (int dz = -radius; dz <= radius; dz++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != radius || !nav.IsWalkable(center.x + dx, center.y + dz)) continue;
            Vector3 foot = nav.CellCenter(center.x + dx, center.y + dz);
            if (Mathf.Abs(foot.y - near.y) > 0.3f) continue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 direction = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                if (!NavGridSurface.TryStep(foot, foot + direction * span, mask, out Vector3 end) || Mathf.Abs(end.y - foot.y) > .05f ||
                    !HitScanner.HasLineOfSight(foot + Vector3.up * 1.65f, end + Vector3.up * 1.1f, mask)) continue;
                if (!NavGridSurface.TryStep(foot, foot + direction * 1.24f, mask, out Vector3 nearTarget) || Mathf.Abs(nearTarget.y - foot.y) > .05f ||
                    !NavGridSurface.TryStep(foot, foot + direction * 3f, mask, out Vector3 swordTarget) || Mathf.Abs(swordTarget.y - foot.y) > .05f) continue;
                root = foot + Vector3.up * .15f;
                heading = direction;
                return;
            }
        }
        throw new InvalidOperationException("No clear supported review lane near the CryptMiniMap start.");
    }

    private IEnumerator ReviewMelee(CharacterClassData data, string id, EnemyAgent[] enemies, Vector3 first, Vector3 lane, float yaw, bool walk)
    {
        _rig.ApplyClass(data, _director.Config);
        _weaponId = id;
        _rig.Movement.TeleportTo(first);
        _rig.Look.ApplyAimPose(yaw, 0f);
        _target = StageTarget(enemies, first + lane * (walk ? 3f : 1.24f), -lane);
        yield return Wait(.65f, "melee-ready");
        if (walk) yield return Walk(.45f, "warrior-walk");
        // Set the final distance independently from differences in class movement speed or frame pacing.
        _rig.Movement.TeleportTo(_target.transform.position - lane * 1.24f + Vector3.up * .15f);
        yield return AimAndSettle("melee-aim");
        yield return Attack(.1f, "melee-press");
        yield return Wait(1.55f, "melee-action-recovery");
        _secondary.SetValue(_rig.Input, (bool?)true);
        yield return Wait(.65f, "melee-guard");
        _secondary.SetValue(_rig.Input, null);
        yield return Wait(.4f, "melee-lower");
    }

    private EnemyAgent StageTarget(EnemyAgent[] enemies, Vector3 marked, Vector3 facing)
    {
        RestoreTarget();
        EnemyAgent target = enemies.FirstOrDefault(e => e != null && !e.IsDead && e.CurrentHealth >= Mathf.Min(32f, e.MaxHealth));
        if (target == null) throw new InvalidOperationException("No living target with health remaining for " + _weaponId);
        _targetOrigin = new Pose(target.transform.position, target.transform.rotation);
        target.transform.SetPositionAndRotation(marked - Vector3.up * .15f, Quaternion.LookRotation(facing));
        _targetAnimator = target.GetComponentInChildren<Animator>(true);
        _lastHitFrame = -1;
        Physics.SyncTransforms();
        Event("target-staged", $"id={target.CombatId} hp={F(target.CurrentHealth)} position={target.transform.position:F3}");
        return target;
    }

    private void RestoreTarget()
    {
        if (_target == null) return;
        _target.transform.SetPositionAndRotation(_targetOrigin.position, _targetOrigin.rotation);
        Event("target-restored", $"id={_target.CombatId} position={_targetOrigin.position:F3}");
        _target = null;
        _targetAnimator = null;
    }

    private IEnumerator AimAndSettle(string phase)
    {
        Vector3 direction = _target.CombatCenter - _rig.AimOrigin;
        float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;
        // Keep a normal horizontal melee strike; only the projectile needs to aim at the target's chest.
        _rig.Look.ApplyAimPose(yaw, _rig.ActiveWeapon?.IsRanged == true ? pitch : 0f);
        yield return Wait(.35f, phase);
    }

    private IEnumerator Walk(float seconds, string phase)
    {
        Vector3 start = _rig.transform.position;
        _move.SetValue(_rig.Input, (Vector2?)Vector2.up);
        yield return Wait(seconds, phase);
        _move.SetValue(_rig.Input, null);
        _walks[phase] = Vector3.Distance(start, _rig.transform.position);
        Event("walk", $"{phase} m={F(_walks[phase])}");
    }

    private IEnumerator Attack(float seconds, string phase)
    {
        _held.SetValue(_rig.Input, (bool?)true);
        _pressed.SetValue(_rig.Input, (bool?)true);
        Event("primary-press", phase);
        yield return null;
        _pressed.SetValue(_rig.Input, null);
        yield return Wait(seconds, phase);
        _held.SetValue(_rig.Input, (bool?)false);
        _released.SetValue(_rig.Input, (bool?)true);
        Event("primary-release", phase);
        yield return null;
        _released.SetValue(_rig.Input, null);
        _held.SetValue(_rig.Input, null);
    }

    private IEnumerator Wait(float seconds, string segment)
    {
        _segment = segment;
        for (float end = Time.time + seconds; Time.time < end;) yield return null;
    }

    private void PrepareCameras()
    {
        _view = _rig.GetComponent<BodyFirstPersonView>();
        _eyes = _rig.Look.AimTransform.GetComponent<Camera>();
        if (_eyes == null || _view == null) throw new InvalidOperationException("Real body eye camera missing.");
        _outside = CameraFor("Review outside");
        _matched = CameraFor("Review weapon-relative");
        var display = CameraFor("Review display");
        display.clearFlags = CameraClearFlags.SolidColor;
        display.backgroundColor = Color.black;
        display.cullingMask = 0;
        display.depth = -100f;
        display.enabled = true;
        _eyesTexture = TextureFor("Eye view");
        _outsideTexture = TextureFor("Exterior view");
        _matchedOutside = TextureFor("Matched third person");
        _matchedInside = TextureFor("Matched first person");
        _originalEyeTarget = _eyes.targetTexture;
        _eyes.targetTexture = _eyesTexture;
    }

    private Camera CameraFor(string label)
    {
        var item = new GameObject(label);
        item.transform.SetParent(transform);
        Camera camera = item.AddComponent<Camera>();
        camera.enabled = false;
        return camera;
    }

    private static RenderTexture TextureFor(string label) => new RenderTexture(PanelWidth, PanelHeight, 24) { name = label };

    private void StartRecording()
    {
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Paired live character review";
        movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
        movie.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High
        };
        movie.CaptureAudio = true;
        movie.OutputFile = Path.Combine(Output, "paired-body-review").Replace('\\', '/');
        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        settings.AddRecorderSettings(movie);
        settings.SetRecordModeToManual();
        settings.FrameRate = Fps;
        settings.CapFrameRate = true;
        _recorder = new RecorderController(settings);
        _recorder.PrepareRecording();
        if (!_recorder.StartRecording()) throw new InvalidOperationException("Game View Recorder could not start.");
    }

    private void LateUpdate()
    {
        if (_recorder == null || _frameError != null || _finished) return;
        try { CompareFrame(); }
        catch (Exception ex) { _frameError = ex; }
    }

    private void CompareFrame()
    {
        _recordFrame++;
        if (_rig.ActiveWeapon?.weaponId != _weaponId || !BindBody(out Transform weapon)) { _unpaired++; return; }
        if (!_ranged.IsDrawing || _ranged.Charge < .999f) _fullDrawFrame = -1;
        else if (_fullDrawFrame < 0) _fullDrawFrame = _recordFrame;
        var phase = Phase(out _, out _, out _);
        if (_peakExpected!=null && _body.SwordTracker.State!=_peakExpected)
            throw new InvalidOperationException(_segment+" expected "+_peakExpected+" got "+_body.SwordTracker.State);
        if (_lastPhase != _weaponId + "/" + phase) { _lastPhase = _weaponId + "/" + phase; _phaseFrame = _recordFrame; }
        if (_peakLabel==null) _coverage.Add(_lastPhase);
        bool save = false;
        bool reacted = _lastHitFrame >= 0 && _recordFrame - _lastHitFrame <= Fps && TargetInHitState();
        if (reacted) _reactions.Add(_weaponId);
        Transform player = _rig.transform;
        Vector3 chest = player.position + Vector3.up;
        SetCamera(_outside, chest + player.right * 2.45f + player.forward * 1.85f + Vector3.up * .42f, chest + player.forward * .42f, 47f);

        Sample third, first;
        _view.KeepHead = true;
        try
        {
            ApplyView.Invoke(_view, null);
            third = ReadSample(weapon);
            Render(_outside, _outsideTexture);
            // Choose with the head drawn, then use exactly the same camera and simulation frame for the folded head.
            if (_peakLabel==null && !_stills.Contains(_lastPhase))
            {
                save = TryPlaceMatchedCamera(weapon);
                if (save) _stills.Add(_lastPhase);
                else if (_occludedStills.Add(_lastPhase)) Event("matched-frame-occluded", _lastPhase);
            }
            if (save)
            {
                Render(_matched, _matchedOutside);
                WriteContactSurfaces(weapon, phase, "third");
            }
        }
        finally
        {
            _view.KeepHead = false;
            ApplyView.Invoke(_view, null);
        }
        first = ReadSample(weapon);
        if (_savePeak)
        {
            string folder=Path.Combine(Output,"presentation-only-peaks");
            Directory.CreateDirectory(folder);
            string tag=_peakLabel+"-"+Mathf.RoundToInt(_peakSeconds*60f);
            if (Mathf.Abs(Time.deltaTime-1f/60f)>.001f || !_peakPairs.Add(tag)) throw new InvalidOperationException("Unexpected peak step "+tag+" dt="+F(Time.deltaTime));
            Render(_eyes,_eyesTexture);
            SavePng(_eyesTexture,Path.Combine(folder,tag+"-eyes.png"));
            SavePng(_outsideTexture,Path.Combine(folder,tag+"-body.png"));
            Event("presentation-only-pair",tag+" source="+_body.SwordTracker.State+" time="+F(_peakSeconds));
        }
        if (save)
        {
            Render(_matched, _matchedInside);
            WriteContactSurfaces(weapon, phase, "first");
            _still = $"{_weaponId} / {phase} / frame {_recordFrame}";
            SaveStills(_weaponId + "-" + phase + "-" + _recordFrame);
        }
        LogFrame(third, first, phase, reacted);
    }

    private bool TryPlaceMatchedCamera(Transform weapon)
    {
        Vector3 left = _animator.GetBoneTransform(HumanBodyBones.LeftHand).position;
        Vector3 right = _animator.GetBoneTransform(HumanBodyBones.RightHand).position;
        Vector3 center = (left + right) * .5f;
        float distance = Mathf.Max(.9f, (Vector3.Distance(left, right) * .63f + .12f) / Mathf.Tan(22f * Mathf.Deg2Rad));
        Vector3 preferred = (weapon.rotation * new Vector3(.66f, .29f, -.34f)).normalized;
        _matched.aspect = (float)PanelWidth / PanelHeight;
        int level = _director.Config.levelMask.value | LayerMask.GetMask(GameConfig.InteractLayerName, GameConfig.LootLayerName);
        var baked = new List<Mesh>();
        var visibleMeshes = new List<(Mesh mesh, Matrix4x4 matrix, Bounds bounds, float wristSurface)>(48);
        void Collect(Renderer[] renderers, bool owner)
        {
            foreach (Renderer renderer in renderers)
            {
                if (!renderer.enabled || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                    (_eyes.cullingMask & (1 << renderer.gameObject.layer)) == 0) continue;
                Mesh mesh;
                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                {
                    mesh = new Mesh();
                    baked.Add(mesh);
                    skin.BakeMesh(mesh);
                }
                else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter)) mesh = filter.sharedMesh;
                else continue;
                if (mesh != null)
                    visibleMeshes.Add((mesh, renderer.localToWorldMatrix, renderer.bounds, owner && renderer is SkinnedMeshRenderer ? .1f : .03f));
            }
        }

        bool Clear(Vector3 origin, Vector3 point)
        {
            Vector3 delta = point - origin;
            float length = delta.magnitude;
            var ray = new Ray(origin, delta.normalized);
            if (Physics.Raycast(ray, length - .04f, level, QueryTriggerInteraction.Ignore)) return false;
            foreach (var mesh in visibleMeshes)
            {
                if (!mesh.bounds.IntersectRay(ray, out float first) || first >= length - mesh.wristSurface) continue;
                if (IntersectMesh == null) return false;
                object[] args = { ray, mesh.mesh, mesh.matrix, default(RaycastHit) };
                if ((bool)IntersectMesh.Invoke(null, args) && ((RaycastHit)args[3]).distance < length - mesh.wristSurface) return false;
            }
            return true;
        }

        if (IntersectMesh == null) throw new InvalidOperationException("Editor mesh visibility check is unavailable.");
        float best = float.NegativeInfinity;
        Vector3 bestFrom = default;
        try
        {
            Collect(_rig.GetComponentsInChildren<Renderer>(), true);
            foreach (EnemyAgent enemy in Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None))
                if ((enemy.transform.position - center).sqrMagnitude < 16f) Collect(enemy.GetComponentsInChildren<Renderer>(), false);

            void Consider(Vector3 direction, float radius)
            {
                Vector3 from = center + direction * radius;
                if (Physics.CheckSphere(from, .08f, level, QueryTriggerInteraction.Ignore)) return;
                SetCamera(_matched, from, center, 44f);
                Vector3 a = _matched.WorldToViewportPoint(left), b = _matched.WorldToViewportPoint(right);
                if (!InFrame(a) || !InFrame(b) || !Clear(from, left) || !Clear(from, right)) return;
                float score = new Vector2((a.x - b.x) * _matched.aspect, a.y - b.y).magnitude + .05f * Vector3.Dot(direction, preferred);
                if (score <= best) return;
                best = score;
                bestFrom = from;
            }

            Consider(preferred, distance);
            Vector3 ahead = _rig.transform.forward;
            foreach (float height in new[] { .12f, .55f, .85f })
            for (int step = 0; step < 12; step++)
            {
                Vector3 side = Quaternion.AngleAxis(step * 30f, Vector3.up) * ahead;
                Vector3 direction = (side + Vector3.up * height).normalized;
                Consider(direction, distance);
                Consider(direction, distance * .8f);
            }
        }
        finally { foreach (Mesh mesh in baked) Destroy(mesh); }
        if (float.IsNegativeInfinity(best)) return false;
        SetCamera(_matched, bestFrom, center, 44f);
        Event("matched-camera", $"phase={_lastPhase}; cameraInWeapon={InWeapon(weapon, bestFrom):F3}; " +
            $"leftViewport={_matched.WorldToViewportPoint(left):F3}; rightViewport={_matched.WorldToViewportPoint(right):F3}; clear approach to both wrist surfaces");
        return true;
    }

    private static bool InFrame(Vector3 point) => point.z > .1f && point.x > .08f && point.x < .92f && point.y > .08f && point.y < .92f;

    private bool BindBody(out Transform weapon)
    {
        weapon = null;
        if (_body == null || !_body.isActiveAndEnabled || _animator == null || !_animator.isActiveAndEnabled)
        {
            _body = _rig.GetComponentInChildren<RemoteWeaponPresentation>();
            Transform aim = _rig.Look.AimTransform;
            Transform arms = _rig.Loadout?.Arms != null ? _rig.Loadout.Arms.transform : null;
            Transform visual = _rig.Loadout?.Visual != null ? _rig.Loadout.Visual.transform : null;
            _animator = _rig.GetComponentsInChildren<Animator>().FirstOrDefault(a => a.isHuman && !a.transform.IsChildOf(aim) &&
                (arms == null || !a.transform.IsChildOf(arms)) && (visual == null || !a.transform.IsChildOf(visual)));
        }
        if (_body == null || _animator == null || _view.Head == null ||
            _animator.GetBoneTransform(HumanBodyBones.Head) != _view.Head) return false;
        if (_animator != _reviewSkinRig)
        {
            _reviewSkinRig = _animator;
            foreach (var skin in _animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!_skinSettings.ContainsKey(skin)) _skinSettings.Add(skin, (skin.forceMatrixRecalculationPerRender, skin.updateWhenOffscreen));
                skin.updateWhenOffscreen = true;
                skin.forceMatrixRecalculationPerRender = true;
            }
        }
        if (MainModel.GetValue(_body) is GameObject main && main != null && main.activeInHierarchy) weapon = main.transform;
        return weapon != null;
    }

    private string Phase(out bool drawing, out float value, out MeleeSwingStatus swing)
    {
        drawing = _ranged.IsDrawing;
        value = _ranged.Charge;
        swing = default;
        if (_peakLabel!=null) return _peakLabel;
        if (_rig.ActiveWeapon?.IsRanged == true)
        {
            if (drawing)
            {
                if (_fullDrawFrame >= 0) return _recordFrame - _fullDrawFrame >= 6 ? "hold" : "full-draw";
                return value < .45f ? "raise" : "draw";
            }
            if (_shotFrame >= 0 && _recordFrame - _shotFrame < 4) return "release";
            if (_shotFrame >= 0 && _recordFrame - _shotFrame < Fps) return "recovery";
        }
        else if (_melee.TryGetSwingPresentation(out swing)) return swing.Phase.ToString().ToLowerInvariant();
        else if (_segment == "melee-guard") return "guard";
        if (_segment.EndsWith("walk", StringComparison.Ordinal)) return "walk";
        if (_segment == "bow-look-down" || _segment == "warrior-look-down") return "look-down";
        return "idle";
    }

    private static void SetCamera(Camera camera, Vector3 from, Vector3 at, float angle, Vector3? up = null)
    {
        camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, up ?? Vector3.up));
        camera.fieldOfView = angle;
        camera.nearClipPlane = .025f;
    }

    private void Render(Camera camera, RenderTexture destination)
    {
        camera.cullingMask = _eyes.cullingMask;
        var request = new UniversalRenderPipeline.SingleCameraRequest { destination = destination };
        if (!RenderPipeline.SupportsRenderRequest(camera, request)) throw new InvalidOperationException("URP camera render request unavailable.");
        RenderPipeline.SubmitRenderRequest(camera, request);
    }

    private static void SavePng(RenderTexture texture, string file)
    {
        RenderTexture previous = RenderTexture.active;
        var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
        try
        {
            RenderTexture.active = texture;
            image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(file, image.EncodeToPNG());
        }
        finally { RenderTexture.active = previous; Destroy(image); }
    }

    private void SaveStills(string tag)
    {
        string folder = Path.Combine(Output, "weapon-relative");
        Directory.CreateDirectory(folder);
        SavePng(_matchedOutside, Path.Combine(folder, tag + "-third.png"));
        SavePng(_matchedInside, Path.Combine(folder, tag + "-first.png"));
        Event("matched-frame", tag);
    }

    // Store bind and posed vertices together so a one-joint trial can be reconstructed
    // and checked against the real BakeMesh without moving the live actor.
    private void SaveBowFitSkin(Transform weapon, SkinnedMeshRenderer skin, Mesh baked,
        Matrix4x4 bakedToWorld, byte[] labels, string phase)
    {
        Transform[] joints = { _animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal),
            _animator.GetBoneTransform(HumanBodyBones.RightMiddleIntermediate),
            _animator.GetBoneTransform(HumanBodyBones.RightMiddleDistal) };
        Transform index = _animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
        Transform little = _animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        if (joints.Any(j => j == null) || index == null || little == null)
            throw new InvalidOperationException("The bow fit capture needs the three middle joints and the knuckle line.");
        string folder = Path.Combine(Output, "bow-fit", phase);
        Directory.CreateDirectory(folder);
        using var stream = File.Create(Path.Combine(folder, skin.name + "-" + skin.GetInstanceID() + ".bin"));
        using var file = new BinaryWriter(stream);
        Matrix4x4 frame = Matrix4x4.TRS(weapon.position, weapon.rotation, Vector3.one).inverse;
        Vector3[] source = skin.sharedMesh.vertices, posed = baked.vertices;
        int[] tris = baked.triangles;
        Transform[] bones = skin.bones;
        Matrix4x4[] bind = skin.sharedMesh.bindposes;
        BoneWeight[] weights = skin.sharedMesh.boneWeights;
        void Vector(Vector3 v) { file.Write(v.x); file.Write(v.y); file.Write(v.z); }
        file.Write(1); file.Write(posed.Length); file.Write(tris.Length); file.Write(bones.Length);
        Vector(frame.MultiplyVector((little.position - index.position).normalized));
        foreach (Transform joint in joints) Vector(frame.MultiplyPoint3x4(joint.position));
        for (int i = 0; i < bones.Length; i++)
        {
            int chain = 0;
            for (int j = 0; j < joints.Length; j++)
                if (bones[i] != null && (bones[i] == joints[j] || bones[i].IsChildOf(joints[j]))) chain = j + 1;
            file.Write(chain); file.Write((int)labels[i]);
            Matrix4x4 matrix = bones[i] != null ? frame * bones[i].localToWorldMatrix * bind[i] : Matrix4x4.zero;
            for (int r = 0; r < 3; r++) for (int c = 0; c < 4; c++) file.Write(matrix[r, c]);
        }
        Matrix4x4 posedToWeapon = frame * bakedToWorld;
        for (int i = 0; i < posed.Length; i++)
        {
            Vector(source[i]); Vector(posedToWeapon.MultiplyPoint3x4(posed[i]));
            BoneWeight w = weights[i];
            file.Write(w.boneIndex0); file.Write(w.boneIndex1); file.Write(w.boneIndex2); file.Write(w.boneIndex3);
            file.Write(w.weight0); file.Write(w.weight1); file.Write(w.weight2); file.Write(w.weight3);
        }
        foreach (int i in tris) file.Write(i);
    }

    // Posed vertices in weapon coordinates, in metres. Keep the actual skinned digits and the drawn
    // weapon triangles so nearest surface points can be checked independently of the joint landmarks.
    private void WriteContactSurfaces(Transform weapon, string phase, string view)
    {
        string folder = Path.Combine(Output, "contact-surfaces");
        Directory.CreateDirectory(folder);
        using var stream = File.Create(Path.Combine(folder, $"{_weaponId}-{phase}-{_recordFrame}-{view}.bin"));
        using var file = new BinaryWriter(stream);
        file.Write(1); // format version
        Quaternion inverse = Quaternion.Inverse(weapon.rotation);
        void WriteVertex(Vector3 point)
        {
            Vector3 p = inverse * (point - weapon.position);
            file.Write(p.x); file.Write(p.y); file.Write(p.z);
        }
        bool Drawn(Renderer r) => r != null && r.enabled && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly;
        var digits = new Dictionary<Transform, byte>();
        for (int h = 0; h < Hands.Length; h++)
        {
            for (int i = 0; i < 15; i++)
            {
                Transform joint = _animator.GetBoneTransform(Thumbs[h] + i);
                if (joint != null) digits[joint] = (byte)(1 + h * 5 + i / 3);
            }
        }
        foreach (var skin in _animator.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!Drawn(skin) || skin.sharedMesh == null) continue;
            Transform[] bones = skin.bones;
            var labels = new byte[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                for (Transform t = bones[i]; t != null && t != _animator.transform; t = t.parent)
                    if (digits.TryGetValue(t, out labels[i])) break;
            if (!labels.Any(label => label != 0)) continue;
            var weights = skin.sharedMesh.boneWeights;
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh, true);
                Vector3[] vertices = mesh.vertices;
                var world = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                if (view == "third" && _weaponId == "hollow_bow" && (phase == "full-draw" || phase == "hold")
                    && labels.Contains((byte)8) && Environment.GetCommandLineArgs().Contains("-bowFingerFit"))
                    SaveBowFitSkin(weapon, skin, mesh, world, labels, phase);
                for (int i = 0; i < vertices.Length; i++)
                {
                    // Unity's legacy BoneWeight indices are sorted by descending influence.
                    byte label = labels[weights[i].boneIndex0];
                    if (label == 0) continue;
                    file.Write(label); file.Write(skin.GetInstanceID()); file.Write(i);
                    WriteVertex(world.MultiplyPoint3x4(vertices[i]));
                }
            }
            finally { DestroyImmediate(mesh); }
        }
        void WriteWeaponMesh(Renderer renderer, Mesh mesh, Matrix4x4 toWorld)
        {
            file.Write((byte)11); file.Write(renderer.GetInstanceID()); file.Write(mesh.vertexCount);
            foreach (Vector3 v in mesh.vertices) WriteVertex(toWorld.MultiplyPoint3x4(v));
            int[] indices = mesh.triangles;
            file.Write(indices.Length);
            foreach (int i in indices) file.Write(i);
        }
        foreach (var part in weapon.GetComponentsInChildren<MeshFilter>())
        {
            var renderer = part.GetComponent<MeshRenderer>();
            if (!Drawn(renderer) || part.sharedMesh == null) continue;
            WriteWeaponMesh(renderer, part.sharedMesh, part.transform.localToWorldMatrix);
            // BowPresentation.Segment poses the two visible string cubes along their local Y axes.
            if ((part.name == "UpperString" || part.name == "LowerString") && part.GetComponentInParent<BowPresentation>() != null)
            {
                file.Write((byte)12); file.Write(renderer.GetInstanceID()); file.Write(2);
                WriteVertex(part.transform.TransformPoint(Vector3.down * .5f));
                WriteVertex(part.transform.TransformPoint(Vector3.up * .5f));
            }
        }
        foreach (var skin in weapon.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!Drawn(skin) || skin.sharedMesh == null) continue;
            var baked = new Mesh();
            try
            {
                skin.BakeMesh(baked, true);
                WriteWeaponMesh(skin, baked, Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one));
            }
            finally { DestroyImmediate(baked); }
        }
        foreach (var line in weapon.GetComponentsInChildren<LineRenderer>())
        {
            if (!Drawn(line) || line.positionCount == 0) continue;
            file.Write((byte)12); file.Write(line.GetInstanceID()); file.Write(line.positionCount);
            for (int i = 0; i < line.positionCount; i++)
                WriteVertex(line.useWorldSpace ? line.GetPosition(i) : line.transform.TransformPoint(line.GetPosition(i)));
        }
        file.Write((byte)0);
    }

    private sealed class Sample
    {
        internal readonly Quaternion[] Wrist = new Quaternion[2];
        internal readonly Dictionary<string, (Vector3 point, float bend)> Hands = new Dictionary<string, (Vector3, float)>();
        internal Vector3 EyesInWeapon;
        internal Quaternion WeaponInHead;
        internal float CameraError, HeadScale, Charge, Elapsed;
        internal int Swing, Frame;
        internal string Bow, Sword, Phase;
    }

    private Sample ReadSample(Transform weapon)
    {
        if (!_view.TryEye(out Vector3 eye)) throw new InvalidOperationException("Body eye became unavailable.");
        string phase = Phase(out _, out float charge, out MeleeSwingStatus swing);
        var sample = new Sample
        {
            EyesInWeapon = InWeapon(weapon, eye), WeaponInHead = Quaternion.Inverse(_view.Head.rotation) * weapon.rotation,
            CameraError = Vector3.Distance(_eyes.transform.position, eye) * 1000f,
            HeadScale = _view.Head.localScale.magnitude, Frame = Time.frameCount,
            Charge = charge, Elapsed = _peakLabel!=null ? _peakSeconds : swing.Elapsed, Swing = swing.SwingId, Phase = phase,
            Bow = _body.RangedTracker.State, Sword = _body.SwordTracker.State
        };
        Quaternion inverse = Quaternion.Inverse(weapon.rotation);
        for (int h = 0; h < Hands.Length; h++) ReadHand(h, weapon, inverse, sample);
        var bow = weapon.GetComponentInChildren<BowPresentation>();
        if (bow != null) sample.Hands.Add("weapon/nock", (InWeapon(weapon, bow.transform.TransformPoint(bow.Nock)), float.NaN));
        return sample;
    }

    private void ReadHand(int h, Transform weapon, Quaternion inverse, Sample sample)
    {
        Transform wrist = _animator.GetBoneTransform(Hands[h]);
        if (wrist == null) throw new InvalidOperationException("Missing humanoid wrist " + Hands[h]);
        string hand = h == 0 ? "left/" : "right/";
        sample.Wrist[h] = inverse * wrist.rotation;
        sample.Hands.Add(hand + "wrist", (InWeapon(weapon, wrist.position), float.NaN));
        Transform index = _animator.GetBoneTransform(Thumbs[h] + 3);
        Transform little = _animator.GetBoneTransform(Thumbs[h] + 12);
        Vector3 across = index != null && little != null ? (index.position - little.position).normalized : wrist.right;
        for (int f = 0; f < Digits.Length; f++)
        {
            HumanBodyBones start = Thumbs[h] + f * 3;
            Transform proximal = _animator.GetBoneTransform(start), middle = _animator.GetBoneTransform(start + 1);
            Transform distal = _animator.GetBoneTransform(start + 2);
            if (proximal == null || middle == null || distal == null) continue;
            Vector3 one = middle.position - proximal.position, two = distal.position - middle.position;
            Transform tipBone = distal.childCount > 0 ? distal.GetChild(0) : null;
            Vector3 tip = tipBone != null ? tipBone.position : distal.position + distal.rotation * (Quaternion.Inverse(middle.rotation) * two);
            string digit = hand + Digits[f] + "-";
            AddPoint(sample, digit + "proximal", weapon, proximal.position, Bend(proximal.position - wrist.position, one, across));
            AddPoint(sample, digit + "middle", weapon, middle.position, Bend(one, two, across));
            AddPoint(sample, digit + "distal", weapon, distal.position, Bend(two, tip - distal.position, across));
            AddPoint(sample, digit + (tipBone != null ? "tip" : "tip-proxy"), weapon, tip, float.NaN);
        }
    }

    // Rotation-only coordinates are in real millimetres even when weapon rendering scales a model.
    private static Vector3 InWeapon(Transform weapon, Vector3 point) => Quaternion.Inverse(weapon.rotation) * (point - weapon.position);
    private static void AddPoint(Sample sample, string key, Transform weapon, Vector3 point, float bend) =>
        sample.Hands.Add(key, (InWeapon(weapon, point), bend));
    private static float Bend(Vector3 first, Vector3 second, Vector3 across) =>
        Vector3.SignedAngle(Vector3.ProjectOnPlane(first, across), Vector3.ProjectOnPlane(second, across), across);

    private void LogFrame(Sample third, Sample first, string phase, bool reacted)
    {
        _samples++;
        float left = Quaternion.Angle(third.Wrist[0], first.Wrist[0]), right = Quaternion.Angle(third.Wrist[1], first.Wrist[1]);
        float distance = 0f, bend = 0f;
        if (Math.Min(third.Hands.Count, first.Hands.Count) < 42) _missingFingerSamples++;
        foreach (var pair in third.Hands)
        {
            if (!first.Hands.TryGetValue(pair.Key, out var other)) { _missingFingerSamples++; continue; }
            var current = pair.Value;
            float delta = Vector3.Distance(current.point, other.point) * 1000f;
            float diffBend = float.IsNaN(current.bend) || float.IsNaN(other.bend) ? float.NaN : Mathf.Abs(Mathf.DeltaAngle(current.bend, other.bend));
            distance = Mathf.Max(distance, delta);
            if (!float.IsNaN(diffBend)) bend = Mathf.Max(bend, diffBend);
            _points.WriteLine(string.Join(",", _recordFrame, _weaponId, phase, pair.Key.Replace('/', ','), Mm(current.point), Mm(other.point),
                F(delta), F(current.bend), F(other.bend), F(diffBend)));
        }
        float eyeDelta = Vector3.Distance(third.EyesInWeapon, first.EyesInWeapon) * 1000f;
        float eyeAngle = Quaternion.Angle(third.WeaponInHead, first.WeaponInHead);
        _points.WriteLine(string.Join(",", _recordFrame, _weaponId, phase, "body,eyes", Mm(third.EyesInWeapon), Mm(first.EyesInWeapon), F(eyeDelta), ",,"));
        _wristMax = Mathf.Max(_wristMax, left, right);
        _jointMax = Mathf.Max(_jointMax, distance);
        _angleMax = Mathf.Max(_angleMax, bend);
        _eyeMax = Mathf.Max(_eyeMax, eyeDelta);
        _eyeAngleMax = Mathf.Max(_eyeAngleMax, eyeAngle);
        _cameraMax = Mathf.Max(_cameraMax, first.CameraError);
        _modeFailed |= third.HeadScale < .001f || first.HeadScale > third.HeadScale * .01f;
        _timingChanged |= third.Frame != first.Frame || third.Phase != first.Phase || third.Bow != first.Bow || third.Sword != first.Sword ||
            third.Swing != first.Swing || Mathf.Abs(third.Elapsed - first.Elapsed) > .0001f || Mathf.Abs(third.Charge - first.Charge) > .0001f;
        bool eyeBones = _view.BindNote.StartsWith("eye bones ", StringComparison.Ordinal);
        if (!eyeBones) _fallbackEyeFrames++;
        _frames.WriteLine(string.Join(",", _recordFrame, Time.frameCount, F(Time.time), _segment, _weaponId, phase, _recordFrame - _phaseFrame, third.Bow, first.Bow,
            third.Sword, first.Sword, F(third.Charge), F(first.Charge), third.Swing, first.Swing, F(third.Elapsed), F(first.Elapsed), F(left), F(right),
            F(distance), F(bend), F(eyeDelta), F(eyeAngle), F(first.CameraError), F(third.HeadScale), F(first.HeadScale), eyeBones ? 1 : 0,
            Screen.width, Screen.height, _target != null ? _target.CombatId : 0, _target != null ? F(_target.CurrentHealth) : "", reacted ? 1 : 0));
    }

    private bool TargetInHitState()
    {
        if (_targetAnimator == null || !_targetAnimator.isActiveAndEnabled || _targetAnimator.runtimeAnimatorController == null) return false;
        var state = _targetAnimator.GetCurrentAnimatorStateInfo(0);
        var next = _targetAnimator.GetNextAnimatorStateInfo(0);
        return state.shortNameHash == Animator.StringToHash("Hit") || next.shortNameHash == Animator.StringToHash("Hit");
    }

    private void OnHit(CombatHitReport hit)
    {
        if (_rig == null || hit.AttackerId != _rig.CombatId) return;
        Event("authority-hit", $"source={hit.Source} id={hit.TargetId} weapon={hit.WeaponId} hp-lost={F(hit.Amount)} part={hit.Location} killed={hit.Killed}");
        if (_target == null || hit.TargetId != _target.CombatId || hit.WeaponId != _weaponId || hit.Amount <= 0f) return;
        _hits.TryGetValue(hit.WeaponId, out int count);
        _hits[hit.WeaponId] = count + 1;
        _lastHitFrame = _recordFrame + 1;
    }

    private void OnShot(CombatLaunchReport shot)
    {
        if (_rig == null || shot.InstigatorId != _rig.CombatId) return;
        _shotFrame = _recordFrame + 1;
        _shots++;
        Event("authority-projectile", $"weapon={shot.WeaponId} serial={shot.Serial} charge={F(shot.Charge)}");
    }

    private void OnGUI()
    {
        if (_recorder == null || _finished || UnityEngine.Event.current.type != EventType.Repaint) return;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.blackTexture);
        float width = Screen.width * .5f, height = Screen.height * .5f;
        Panel(new Rect(0f, 0f, width, height), _eyesTexture, "First-person camera");
        Panel(new Rect(width, 0f, width, height), _outsideTexture, "Third person · same live frame");
        Panel(new Rect(0f, height, width, height), _matchedInside, "First person · " + _still);
        Panel(new Rect(width, height, width, height), _matchedOutside, "Third person · " + _still);
    }

    private static void Panel(Rect area, RenderTexture texture, string label)
    {
        GUI.DrawTexture(area, texture, ScaleMode.ScaleToFit, false);
        GUI.Box(new Rect(area.x + 8f, area.y + 8f, Mathf.Min(area.width - 16f, 430f), 25f), label);
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        try { _recorder?.StopRecording(); }
        catch (Exception ex) { if (_frameError == null) _frameError = ex; }
        var report = new List<string>
        {
            $"Game View: target 1920x1080 at {Fps} fps with Game Audio. Verify encoded frame size, both visible views and audio in the finished MP4.",
            "Same local body in both views: applied the actual BodyFirstPersonView in head-drawn and head-folded modes within one Unity frame.",
            "frames.csv and hands.csv track bone landmarks. Use paired_contact_surfaces.py on contact-surfaces for measured finger and weapon surfaces at the matched phases.",
            "The staged targets were live with their attack AI held. This is offline proof through the standard combat authority. Network parity and enemy attacks are outside this recording.",
            $"Paired frames {_samples}; unavailable/unpaired {_unpaired}; frames or landmarks with incomplete fingers {_missingFingerSamples}.",
            $"Max wrist frame {F(_wristMax)} deg (limit 2); joint/contact proxy {F(_jointMax)} mm (limit 3); bend {F(_angleMax)} deg.",
            $"Max weapon-to-eye-anchor difference between views {F(_eyeMax)} mm and {F(_eyeAngleMax)} deg. Max camera-to-anchor distance {F(_cameraMax)} mm.",
            $"Eye anchor source in frames.csv: eye_bones=1 uses the rig's eye bones; eye_bones=0 uses a head-relative anchor derived from class eye height. Fallback frames {_fallbackEyeFrames}.",
            "The eyes columns and body/eyes rows record that same anchor. A small camera-to-anchor distance confirms tracking of the selected anchor.",
            $"Head mode observed in both samples {!_modeFailed && _samples > 0}; same-frame timing agrees {!_timingChanged && _samples > 0}; paired still phases {_stills.Count}.",
            $"Projectile launches {_shots}; exact staged target hits {string.Join(", ", _hits.Select(item => item.Key + "=" + item.Value))}; sampled target Hit state {string.Join(", ", _reactions)}.",
            "Observed actual phases " + string.Join(", ", _coverage.OrderBy(phase => phase))
        };
        string[] weapons = _coverage.Select(value => value.Split('/')[0]).Distinct().ToArray();
        foreach (string id in weapons)
        {
            if (!_hits.ContainsKey(id)) report.Add("UNCONFIRMED live-target hit for " + id);
            if (!_reactions.Contains(id)) report.Add("UNCONFIRMED visible target Hit state for " + id);
        }
        bool phases = _coverage.Any(s => s.EndsWith("/hold")) && _coverage.Any(s => s.EndsWith("/release")) &&
            _coverage.Contains("arming_sword/windup") && _coverage.Contains("arming_sword/active") && _coverage.Contains("arming_sword/recovery") &&
            _coverage.Any(s => s.Contains("rapier/") && s.EndsWith("/windup")) &&
            _coverage.Any(s => s.Contains("rapier/") && s.EndsWith("/active")) && _coverage.Any(s => s.Contains("rapier/") && s.EndsWith("/recovery"));
        bool walks = _walks.TryGetValue("archer-walk", out float archerWalk) && archerWalk > .2f &&
            _walks.TryGetValue("warrior-walk", out float warriorWalk) && warriorWalk > .2f;
        report.Add((phases && walks && _shots > 0 ? "CONFIRMED" : "UNCONFIRMED") + " motion and action coverage. Movement distances in events.tsv.");
        foreach (string phase in _coverage.Except(_stills).OrderBy(value => value))
            report.Add("UNCONFIRMED matched still for " + phase + " because no camera showed both wrist approach rays.");
        if (_frameError != null) report.Add("FAILED " + _frameError);
        if (_fallbackEyeFrames > 0) report.Add("UNCONFIRMED camera placement relative to anatomical eyes on class-height fallback frames.");
        File.WriteAllLines(Path.Combine(Output, "review.txt"), report);
        bool hitsAndReactions = weapons.Length == 3 && weapons.All(id => _hits.ContainsKey(id) && _reactions.Contains(id));
        bool ok = _frameError == null && phases && walks && _shots > 0 && hitsAndReactions && _coverage.SetEquals(_stills) &&
            _fallbackEyeFrames == 0 && !_modeFailed && !_timingChanged && _samples > 0 &&
            _wristMax <= 2f && _jointMax <= 3f && _missingFingerSamples == 0;
        Restore();
        PairedBodyReview.Finish(ok);
    }

    private void OnDestroy() => Restore();

    private void Restore()
    {
        if (_peakInput!=null) _peakInput.Apply=null;
        if (_restored) return;
        _restored = true;
        RestoreTarget();
        if (_authority != null) { _authority.HitResolved -= OnHit; _authority.ProjectileLaunched -= OnShot; }
        _frames?.Dispose(); _frames = null;
        _points?.Dispose(); _points = null;
        _events?.Dispose(); _events = null;
        if (_eyes != null && _eyes.targetTexture == _eyesTexture) _eyes.targetTexture = _originalEyeTarget;
        if (_view != null) _view.KeepHead = false;
        foreach (var pair in _skinSettings)
            if (pair.Key != null)
            {
                pair.Key.forceMatrixRecalculationPerRender = pair.Value.perRender;
                pair.Key.updateWhenOffscreen = pair.Value.offscreen;
            }
        if (_rig != null)
            foreach (PropertyInfo input in new[] { _move, _held, _pressed, _released, _secondary }) input?.SetValue(_rig.Input, null);
        foreach (RenderTexture texture in new[] { _eyesTexture, _outsideTexture, _matchedOutside, _matchedInside })
            if (texture != null) { texture.Release(); Destroy(texture); }
    }

    private StreamWriter Writer(string filename, string header)
    {
        var file = new StreamWriter(Path.Combine(Output, filename));
        file.WriteLine(header);
        return file;
    }

    private void Event(string name, string detail) => _events?.WriteLine($"{_recordFrame}\t{Time.frameCount}\t{F(Time.time)}\t{_segment}\t{_weaponId}\t{name}\t{detail}");
    private static string F(float value) => float.IsNaN(value) ? "" : value.ToString("0.0000", Culture);
    private static string Mm(Vector3 value) => string.Join(",", F(value.x * 1000f), F(value.y * 1000f), F(value.z * 1000f));
    private static PropertyInfo InputOverride(string name) => typeof(EmberdelveInput).GetProperty(name, Instance) ?? throw new InvalidOperationException("Missing input override " + name);
    private static T Asset<T>(string name) where T : Object => AssetDatabase.LoadAssetAtPath<T>($"Assets/Emberdelve/Data/{name}.asset") ?? throw new InvalidOperationException("Missing " + name);
}
