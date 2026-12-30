#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Player;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Video frames (30 per second, stepped at 60 Hz) of a sword duel seen by the opponent. The camera is the opponent's eye with
    /// its own first-person arms (<see cref="FirstPersonArmsDriver"/> through its CutBlend, the combat eye, its reactions); in front
    /// of it stands the player's body as other players see it (<see cref="RemoteWeaponPresentation"/> on the class body, the idle
    /// and sword arm clips, the attack telegraph a body shows in a wind-up). Series:
    /// 1. the player's combo; 2. the player's guard taking a light, a mid and a heavy hit; 3. the player parrying the opponent and
    /// striking back, twice; 4. the opponent parrying the player and striking back; 5. the player striking into the opponent's guard.
    /// The order of events follows the authority (LocalCombatAuthority): a hit on a guard stops the attacker's sweep and ends its
    /// combo, the defender reacts by the hit's strength, a parry deflects the attacker for CombatFlowTuning.deflectedSeconds, and
    /// the riposte starts with the next block press inside the window. Edit-mode reconstruction, not a network duel: the bodies
    /// are rebuilt every frame, each keeping its sword table's memory (<see cref="BodySwordMotion.Tracker"/>: the way back to
    /// ready, the guard's clocks, crossfades) between frames; the opponent's stopped sweep returns through CutBlend.
    /// Outside: the same duel with the opponent as a bot's body (the archer class body with the same sword, through the same
    /// presentation the game gives any body), seen from the side of the duel line and over the bot's left shoulder, the way a mob
    /// or another player standing by sees it; no first-person arms. The opponent's strike stopped on the player's guard recoils.
    /// Batch: -executeMethod Emberdelve.EditorTools.EmberdelveOpponentView.RenderBatch, or RenderOutsideBatch (test mirror only);
    /// Tools/Art/assemble_combo_video.py turns the frames into MP4.
    /// </summary>
    public static class EmberdelveOpponentView
    {
        public const string Folder = "Logs/review/opponent-view";
        public const string OutsideFolder = "Logs/review/duel-outside";
        private const string SwordId = "arming_sword";

        public static void RenderBatch()
        {
            OpenFirstScene();
            Render();
        }

        public static void RenderOutsideBatch()
        {
            OpenFirstScene();
            RenderOutside();
        }

        private static void OpenFirstScene()
        {
            if (EditorBuildSettings.scenes.Length > 0)
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, UnityEditor.SceneManagement.OpenSceneMode.Single);
        }

        [MenuItem("Emberdelve/Debug/Render Duel Seen By The Opponent (Edit Mode)")]
        public static void Render() => Run(false);

        [MenuItem("Emberdelve/Debug/Render Duel With A Bot Seen From Outside (Edit Mode)")]
        public static void RenderOutside() => Run(true);

        private static void Run(bool outside)
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[OpponentView] leave Play mode first"); return; }
            WeaponData sword = EmberdelveViewmodelPreview.FindWeapon(SwordId);
            CharacterClassData warrior = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
            CharacterClassData archer = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Archer.asset");
            if (sword == null || warrior == null || warrior.characterVisual == null) { Debug.LogError("[OpponentView] no arming_sword or warrior body"); return; }
            if (outside && (archer == null || archer.characterVisual == null)) { Debug.LogError("[OpponentView] no archer body for the bot"); return; }
            string folder = outside ? OutsideFolder : Folder + "/" + SwordId;
            var duel = new Duel(sword, warrior.characterVisual, outside ? archer.characterVisual : null, folder);
            duel.Play();
            Debug.Log("[OpponentView] " + duel.Frames + " frames in " + folder);
        }

        private sealed class Duel
        {
            private const int Width = 960, Height = 540;
            private const float Dt = 1f / 60f;
            /// <summary>Time between two rendered frames (a frame on every second step).</summary>
            private const float FrameDt = 2f * Dt;
            /// <summary>Opponent's eye height, distance between the two eyes, and how far the opponent looks down at the body (deg).</summary>
            private const float EyeHeight = 1.66f, Distance = 1.9f, LookDown = 6f;
            /// <summary>Share of the active phase used when a strike's path never meets the other's guard (logged; not expected).</summary>
            private const float ContactAt = 0.45f;
            /// <summary>From the parry to the riposte press (s); the window is the weapon's riposteWindow.</summary>
            private const float RiposteDelay = 0.3f;

            /// <summary>Outside views: the side camera's distance from the duel line, its height and pitch, its field of view.</summary>
            private const float SideDistance = 3.6f, SideHeight = 1.45f, SidePitch = 4f, OutsideFov = 50f;

            private readonly WeaponData _sword;
            private readonly GameObject _bodyPrefab, _botPrefab;
            private readonly string _folder;
            private bool Outside => _botPrefab != null;
            private readonly float _fov;
            private readonly CombatFlowTuning _tuning = new CombatFlowTuning();
            private readonly SwingPatternData _riposte;
            private readonly List<string> _segments = new List<string>();

            // The player's body.
            private SwingPatternData _bPattern; private SwingTiming _bTiming; private float _bElapsed;
            private bool _bSwing, _bGuard, _bRecoil; private float _bStop, _bRecoilProgress;
            private CombatReactionState _bReaction;
            // What each body's sword showed last (the way back to ready, guard clocks, crossfades): the bodies are rebuilt every frame.
            private readonly BodySwordMotion.Tracker _bTable = new BodySwordMotion.Tracker(), _aTable = new BodySwordMotion.Tracker();
            private readonly List<string> _states = new List<string>();
            // The opponent: the camera and its first-person arms.
            private readonly FirstPersonArmsDriver.CutBlend _aCut = new FirstPersonArmsDriver.CutBlend();
            private SwingPatternData _aPattern; private SwingTiming _aTiming; private float _aTime;
            private bool _aSwinging, _aGuard; private float _aGuardBlend, _aSwingWeight;
            private CombatReactionState _aReaction;
            private CombatEyeMotion.Follower _aEye;
            // The opponent's strike stopped on the player's guard: the recoil its body shows (outside views).
            private bool _aRecoil; private float _aRecoilElapsed, _aRecoilProgress, _aStop; private SwingTiming _aRecoilTiming; private SwingPatternData _aRecoilPattern;
            private readonly Vector3 _restBase = FirstPersonArmsDriver.PatternRest, _guardBase;
            private readonly Quaternion _restRotation = WeaponVisualRig.ReadyRotation, _guardRotation;

            private int _tick;
            private float _clock;
            private string _caption = "";
            public int Frames { get; private set; }

            public Duel(WeaponData sword, GameObject bodyPrefab, GameObject botPrefab, string folder)
            {
                _sword = sword; _bodyPrefab = bodyPrefab; _botPrefab = botPrefab; _folder = folder;
                GameConfig config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
                _fov = config != null ? config.fieldOfView : 68f;
                GuardBladePose.ResolveRoot(Vector3.zero, Quaternion.identity, true, out _guardBase, out _guardRotation, sword.twoHanded);
                FirstPersonArmsDriver.ReadyPoseFor(sword, null, out Vector3 readyHand, out Quaternion readyRotation);
                _aCut.SetReady(readyHand, readyRotation);
                if (sword.riposteSwingPatterns != null && sword.riposteSwingPatterns.Length > 0) _riposte = sword.swingPatterns[sword.riposteSwingPatterns[0]];
            }

            public void Play()
            {
                if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
                Directory.CreateDirectory(_folder);
                SwingPatternData first = Step(0, out SwingTiming firstTiming);

                Segment("Готовность");
                Wait(0.6f);

                Segment("1. Серия атак персонажа (комбо из трёх ударов)", "1. Игрок: серия из трёх ударов");
                for (int step = 0; step < _sword.comboSteps.Length; step++)
                {
                    SwingPatternData pattern = Step(step, out SwingTiming timing);
                    for (float t = 0f; t < timing.Total; t += Dt) { BodySwing(pattern, timing, t); Tick(); }
                }
                _bSwing = false;
                Wait(0.8f);

                Segment("2. Персонаж в блоке: лёгкий, средний и тяжёлый удар", "2. Игрок в блоке: бот бьёт лёгким, средним, тяжёлым");
                _bGuard = true;
                Wait(0.4f);
                foreach (CombatReactionKind kind in new[] { CombatReactionKind.BlockWeak, CombatReactionKind.BlockMid, CombatReactionKind.BlockHeavy })
                {
                    OpponentStrike(first, firstTiming);
                    float length = CombatReactionRules.BlockSeconds(kind, _tuning);
                    _bReaction = new CombatReactionState(kind, length, length);
                    Wait(length + 0.35f);
                }
                _bGuard = false;
                Wait(0.6f);

                for (int round = 0; round < 2 && _riposte != null; round++)
                {
                    Segment("3. Персонаж парирует и бьёт в ответ" + (round == 0 ? "" : " (ещё раз)"), "3. Игрок парирует бота и бьёт в ответ" + (round == 0 ? "" : " (ещё раз)"));
                    _bGuard = true;
                    Wait(0.4f);
                    OpponentStrike(first, firstTiming);
                    _aReaction = new CombatReactionState(CombatReactionKind.Deflected, _tuning.deflectedSeconds, _tuning.deflectedSeconds);
                    float weak = CombatReactionRules.BlockSeconds(CombatReactionKind.BlockWeak, _tuning);
                    _bReaction = new CombatReactionState(CombatReactionKind.BlockWeak, weak, weak);
                    Wait(RiposteDelay);
                    _bGuard = false;
                    SwingTiming rt = _riposte.Timing;
                    for (float t = 0f; t < rt.Total; t += Dt) { BodySwing(_riposte, rt, t); Tick(); }
                    _bSwing = false;
                    Wait(0.7f);
                }

                if (_riposte != null)
                {
                    Segment("4. Ты парируешь удар персонажа и бьёшь в ответ", "4. Бот парирует игрока и бьёт в ответ");
                    _aGuard = true;
                    Wait(0.5f);
                    BodyStrikeIntoGuard(first, firstTiming, CombatReactionKind.BlockWeak, parried: true, after: RiposteDelay);
                    _aGuard = false;
                    SwingTiming rt = _riposte.Timing;
                    for (float t = 0f; t < rt.Total; t += Dt)
                    {
                        _aSwinging = true; _aPattern = _riposte; _aTiming = rt; _aTime = t;
                        BodyRecoilGoesOn(firstTiming);
                        Tick();
                    }
                    _aSwinging = false; _bRecoil = false;
                    Wait(0.8f);
                }

                Segment("5. Персонаж бьёт в твой блок: средний и тяжёлый удар", "5. Игрок бьёт в блок бота: средний и тяжёлый удар");
                _aGuard = true;
                Wait(0.5f);
                BodyStrikeIntoGuard(first, firstTiming, CombatReactionKind.BlockMid, parried: false, after: 1.0f);
                BodyStrikeIntoGuard(first, firstTiming, CombatReactionKind.BlockHeavy, parried: false, after: 1.4f);
                _aGuard = false; _bRecoil = false;
                Wait(0.8f);

                var info = new StringBuilder();
                info.Append("{\"weapon\":\"").Append(_sword.weaponId).Append("\",\"fps\":30,\"frames\":").Append(Frames).Append(",\"segments\":[");
                info.Append(string.Join(",", _segments)).Append("],\"states\":[").Append(string.Join(",", _states)).Append("]}");
                File.WriteAllText(_folder + "/info.json", info.ToString());
            }

            private SwingPatternData Step(int step, out SwingTiming timing)
            {
                ComboStep cs = _sword.comboSteps[step];
                SwingPatternData pattern = _sword.swingPatterns[cs.patternIndex];
                timing = pattern.TimingFor(cs.windupScale, cs.recoveryScale, step == _sword.comboSteps.Length - 1 ? _sword.comboFinisherRecovery : 0f, cs.activeScale);
                return pattern;
            }

            private void Segment(string caption, string outsideCaption = null)
            {
                if (Outside && outsideCaption != null) caption = outsideCaption;
                _caption = caption;
                _segments.Add("{\"frame\":" + Frames + ",\"seconds\":" + (Frames / 30f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ",\"caption\":\"" + caption + "\"}");
            }

            private void Wait(float seconds)
            {
                for (float t = 0f; t < seconds; t += Dt) Tick();
            }

            private void BodySwing(SwingPatternData pattern, in SwingTiming timing, float t)
            {
                _bSwing = true; _bRecoil = false; _bPattern = pattern; _bTiming = timing; _bElapsed = t;
            }

            /// <summary>The opponent's first combo step up to the contact with the player's guard; the sweep stops there.</summary>
            private void OpponentStrike(SwingPatternData pattern, in SwingTiming timing)
            {
                _aStop = ContactShare(pattern, BotEye, BotFacing, PlayerEye, Quaternion.identity);
                float contact = timing.Windup + timing.Active * _aStop;
                _aRecoil = false;
                for (float t = 0f; t < contact; t += Dt)
                {
                    _aSwinging = true; _aPattern = pattern; _aTiming = timing; _aTime = t;
                    Tick();
                }
                _aSwinging = false;
                // Its body recoils off the guard the way the player's body does (outside views; the arms return through CutBlend).
                _aRecoil = true; _aRecoilElapsed = contact; _aRecoilProgress = 0f; _aRecoilTiming = timing; _aRecoilPattern = pattern;
            }

            private static readonly Vector3 PlayerEye = new Vector3(0f, EyeHeight, 0f), BotEye = new Vector3(0f, EyeHeight, Distance);
            private static readonly Quaternion BotFacing = Quaternion.Euler(0f, 180f, 0f);

            /// <summary>
            /// First share of the active phase at which the attacker's swept blade, on the authority's own path
            /// (<see cref="SwingGeometry.PathSegment"/> with the pattern's sweep radius), meets the defender's raised guard volume
            /// (<see cref="GuardBladePose.Resolve"/>): the moment the authority stops the strike. Eyes are relative to the origin.
            /// </summary>
            private float ContactShare(SwingPatternData pattern, Vector3 attackerEye, Quaternion attackerFacing, Vector3 defenderEye, Quaternion defenderFacing)
            {
                var frame = new SwingFrame(attackerEye, attackerFacing);
                GuardBladeBox guard = GuardBladePose.Resolve(defenderEye, defenderFacing, true, _sword.twoHanded);
                float length = pattern.BladeLength(_sword);
                const int Samples = 400;
                for (int i = 0; i <= Samples; i++)
                {
                    float u = i / (float)Samples;
                    SwingGeometry.PathSegment(frame, pattern, length, u, out Vector3 bladeBase, out Vector3 tip);
                    if (guard.TrySweep(bladeBase, tip, pattern.sweepRadius, out _))
                    {
                        Debug.Log("[OpponentView] " + pattern.patternId + " meets the guard at " + u.ToString("0.000") + " of its active phase");
                        return u;
                    }
                }
                Debug.LogWarning("[OpponentView] " + pattern.patternId + " never meets the guard; stopped at " + ContactAt);
                return ContactAt;
            }

            private void OpponentRecoilGoesOn()
            {
                if (!_aRecoil) return;
                _aRecoilElapsed += Dt;
                _aRecoilProgress = _aRecoilTiming.WallRecoil > 0f
                    ? Mathf.Clamp01((_aRecoilElapsed - _aRecoilTiming.Windup - _aRecoilTiming.Active * _aStop) / _aRecoilTiming.WallRecoil) : 1f;
                if (_aRecoilProgress >= 1f) _aRecoil = false;
            }

            /// <summary>The player's first combo step into the opponent's raised guard: stopped at the contact, then the recoil.</summary>
            private void BodyStrikeIntoGuard(SwingPatternData pattern, in SwingTiming timing, CombatReactionKind kind, bool parried, float after)
            {
                float stop = ContactShare(pattern, PlayerEye, Quaternion.identity, BotEye, BotFacing);
                float contact = timing.Windup + timing.Active * stop;
                for (float t = 0f; t < contact; t += Dt) { BodySwing(pattern, timing, t); Tick(); }
                _bSwing = false; _bRecoil = true; _bStop = stop; _bRecoilProgress = 0f; _bElapsed = contact;
                float length = CombatReactionRules.BlockSeconds(kind, _tuning);
                _aReaction = new CombatReactionState(kind, length, length);
                if (parried) _bReaction = new CombatReactionState(CombatReactionKind.Deflected, _tuning.deflectedSeconds, _tuning.deflectedSeconds);
                for (float t = 0f; t < after; t += Dt) { BodyRecoilGoesOn(timing); Tick(); }
            }

            private void BodyRecoilGoesOn(in SwingTiming timing)
            {
                if (!_bRecoil) return;
                _bElapsed += Dt;
                _bRecoilProgress = timing.WallRecoil > 0f
                    ? Mathf.Clamp01((_bElapsed - timing.Windup - timing.Active * _bStop) / timing.WallRecoil) : 1f;
                if (_bRecoilProgress >= 1f) _bRecoil = false;
            }

            /// <summary>One 60 Hz step: the opponent's guard, cut and eye at the game's rates, a frame on every second step.</summary>
            private void Tick()
            {
                _aGuardBlend = Mathf.MoveTowards(_aGuardBlend, _aGuard ? 1f : 0f, (_aGuard ? FirstPersonArmsDriver.GuardRaiseRate : FirstPersonArmsDriver.GuardLowerRate) * Dt);
                FirstPersonArmsDriver.SwingView view = _aCut.Step(_aSwinging, _aPattern, _aTiming, _aTime, _sword.twoHanded, Dt);
                _aSwingWeight = Mathf.MoveTowards(_aSwingWeight, _aSwinging ? 1f : 0f, (_aSwinging ? 10f : 6f) * Dt);
                Vector3 eye = _aEye.Step((_aSwinging ? CombatEyeMotion.Swing(_aPattern, _aTiming, _aTime, _sword.twoHanded) : Vector3.zero)
                    + CombatEyeMotion.Guard(_aGuardBlend, false, _sword.twoHanded) + CombatEyeMotion.Reaction(_aReaction), Dt);
                if (_tick % 2 == 0) { if (Outside) ShootOutside(); else Shoot(view, eye); }
                _tick++;
                _clock += Dt;
                OpponentRecoilGoesOn();
                _aReaction = _aReaction.Advanced(Dt);
                _bReaction = _bReaction.Advanced(Dt);
            }

            private void Shoot(FirstPersonArmsDriver.SwingView view, Vector3 eye)
            {
                // Everything the frame needs, copied: the capture runs the callback at once, but keep it independent of later steps.
                float guardBlend = _aGuardBlend, swingWeight = _aSwingWeight, clock = _clock;
                bool aGuard = _aGuard;
                CombatReactionState aReaction = _aReaction, bReaction = _bReaction;
                string caption = _caption;
                string pattern = _bSwing || _bRecoil ? _bPattern.patternId : "";
                bool bGuard = _bGuard && !_bSwing && !_bRecoil, bSwing = _bSwing, bRecoil = _bRecoil;
                float bElapsed = _bElapsed, bStop = _bStop, bRecoilProgress = _bRecoilProgress;
                SwingTiming bTiming = _bSwing || _bRecoil ? _bTiming : default;
                SwingPatternData bPattern = _bPattern;

                EmberdelveViewmodelPreview.Capture(_folder + "/f" + Frames.ToString("0000") + ".png", Width, Height, _fov, true, (root, camera) =>
                {
                    Vector3 origin = EmberdelveViewmodelPreview.Origin;
                    Quaternion look = Quaternion.Euler(LookDown, 180f, 0f);
                    camera.transform.SetPositionAndRotation(origin + new Vector3(0f, EyeHeight, Distance) + look * eye, look);

                    GameObject back = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    back.transform.SetParent(root, false);
                    back.transform.localPosition = new Vector3(0f, 1.5f, -3.2f);
                    back.transform.localScale = new Vector3(9f, 3f, 0.3f);
                    Collider collider = back.GetComponent<Collider>();
                    if (collider != null) Object.DestroyImmediate(collider);
                    Material wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Stone_Wall.mat");
                    if (wall != null) back.GetComponent<Renderer>().sharedMaterial = wall;

                    Caption(camera, caption);
                    PoseBody(root, _bodyPrefab, "PlayerBody", Vector3.zero, 0f, bPattern, pattern, bGuard, bSwing, bRecoil, bElapsed, bTiming, bStop, bRecoilProgress, bReaction, clock, _bTable, FrameDt);
                    PoseOpponentArms(camera, view, aGuard, guardBlend, swingWeight, aReaction);
                }, 0.05f);
                Frames++;
            }

            /// <summary>Both bodies, seen from the side of the duel line and over the bot's left shoulder (two folders, same frame number).</summary>
            private void ShootOutside()
            {
                float clock = _clock;
                string caption = _caption;
                CombatReactionState aReaction = _aReaction, bReaction = _bReaction;
                string bPatternId = _bSwing || _bRecoil ? _bPattern.patternId : "";
                bool bGuard = _bGuard && !_bSwing && !_bRecoil, bSwing = _bSwing, bRecoil = _bRecoil;
                float bElapsed = _bElapsed, bStop = _bStop, bRecoilProgress = _bRecoilProgress;
                SwingTiming bTiming = _bSwing || _bRecoil ? _bTiming : default;
                SwingPatternData bPattern = _bPattern;
                bool aSwing = _aSwinging, aRecoil = _aRecoil && !_aSwinging, aGuard = _aGuard && !aSwing && !aRecoil;
                SwingPatternData aPattern = aSwing ? _aPattern : aRecoil ? _aRecoilPattern : null;
                string aPatternId = aPattern != null ? aPattern.patternId : "";
                SwingTiming aTiming = aSwing ? _aTiming : aRecoil ? _aRecoilTiming : default;
                float aElapsed = aSwing ? _aTime : _aRecoilElapsed, aRecoilProgress = _aRecoilProgress, aStop = _aStop;
                Vector3 bot = new Vector3(0f, 0f, Distance);
                Vector3 middle = new Vector3(0f, 0f, Distance * 0.5f);

                for (int shot = 0; shot < 2; shot++)
                {
                    bool side = shot == 0;
                    string folder = _folder + (side ? "/side/" : "/bot_shoulder/") + SwordId;
                    if (Frames == 0) Directory.CreateDirectory(folder);
                    EmberdelveViewmodelPreview.Capture(folder + "/f" + Frames.ToString("0000") + ".png", Width, Height, OutsideFov, true, (root, camera) =>
                    {
                        Vector3 origin = EmberdelveViewmodelPreview.Origin;
                        if (side)
                        {
                            // From the player's right, square to the duel line: the player on the left, the bot on the right.
                            camera.transform.SetPositionAndRotation(origin + middle + new Vector3(SideDistance, SideHeight, 0f), Quaternion.Euler(SidePitch, -90f, 0f));
                            Wall(root, new Vector3(-3f, 2.5f, Distance * 0.5f), new Vector3(0.3f, 5f, 11f));
                            // The scene's key light falls on the player's front; a soft light from the camera's side shows the bot's.
                            var fill = new GameObject("SideFill");
                            fill.transform.SetParent(root, false);
                            Light light = fill.AddComponent<Light>();
                            light.type = LightType.Directional;
                            light.color = new Color(1f, 0.86f, 0.7f);
                            light.intensity = 0.6f;
                            fill.transform.rotation = Quaternion.Euler(30f, -120f, 0f);
                        }
                        else
                        {
                            // Behind and beside the bot's left shoulder, looking at the player: the bot on the right, the player in the middle.
                            Vector3 eye = origin + bot + new Vector3(1.3f, 1.9f, 1.6f);
                            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(origin + new Vector3(0.1f, 1.15f, 0.4f) - eye));
                            Wall(root, new Vector3(0f, 2.5f, -3.2f), new Vector3(18f, 5f, 0.3f));
                        }
                        Caption(camera, caption + "\n" + (side ? "Сбоку: слева игрок (воин), справа бот (лучник)" : "Из-за плеча бота: перед ним игрок"), OutsideFov);
                        // The second view of the same frame repeats it (no time passes for the bodies' sword clocks).
                        float dt = side ? FrameDt : 0f;
                        PoseBody(root, _bodyPrefab, "PlayerBody", Vector3.zero, 0f, bPattern, bPatternId, bGuard, bSwing, bRecoil, bElapsed, bTiming, bStop, bRecoilProgress, bReaction, clock, _bTable, dt);
                        PoseBody(root, _botPrefab, "BotBody", bot, 180f, aPattern, aPatternId, aGuard, aSwing, aRecoil, aElapsed, aTiming, aStop, aRecoilProgress, aReaction, clock + 0.37f, _aTable, dt);
                        if (side) _states.Add("{\"frame\":" + Frames + ",\"player\":\"" + _bTable.State + "\",\"bot\":\"" + _aTable.State + "\"}");
                    }, 0.05f);
                }
                Frames++;
            }

            private static void Wall(Transform root, Vector3 position, Vector3 size)
            {
                GameObject back = GameObject.CreatePrimitive(PrimitiveType.Cube);
                back.transform.SetParent(root, false);
                back.transform.localPosition = position;
                back.transform.localScale = size;
                Collider collider = back.GetComponent<Collider>();
                if (collider != null) Object.DestroyImmediate(collider);
                Material wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Stone_Wall.mat");
                if (wall != null) back.GetComponent<Renderer>().sharedMaterial = wall;
            }

            private static void Caption(Camera camera, string text, float fov = 68f)
            {
                if (string.IsNullOrEmpty(text)) return;
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null) return;
                var go = new GameObject("Caption");
                go.transform.SetParent(camera.transform, false);
                // Laid out for the game's 68 degrees; a narrower view brings it closer to keep its place and size on screen.
                float near = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(34f * Mathf.Deg2Rad);
                go.transform.localPosition = new Vector3(-1.15f * near, 0.64f * near, 1f);
                go.transform.localScale = Vector3.one * near;
                TextMesh mesh = go.AddComponent<TextMesh>();
                mesh.font = font;
                mesh.text = text;
                mesh.fontSize = 48;
                mesh.characterSize = 0.0105f;
                mesh.anchor = TextAnchor.UpperLeft;
                mesh.color = new Color(1f, 0.93f, 0.78f, 1f);
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }

            /// <summary>A body standing at <paramref name="offset"/> from the origin, turned <paramref name="yaw"/> degrees (0 faces +z).</summary>
            private void PoseBody(Transform root, GameObject prefab, string name, Vector3 offset, float yaw, SwingPatternData pattern, string patternId,
                bool guard, bool swing, bool recoil, float elapsed, SwingTiming timing, float stop, float recoilProgress, CombatReactionState reaction, float clock,
                BodySwordMotion.Tracker table, float dt)
            {
                Vector3 origin = EmberdelveViewmodelPreview.Origin + offset;
                Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
                var body = new GameObject(name);
                body.transform.SetParent(root, false);
                body.transform.SetPositionAndRotation(origin, facing);
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                model.transform.SetParent(body.transform, false);
                Animator animator = model.GetComponentInChildren<Animator>(true);
                AnimationClip idle = EmberdelveAvatarReview.FindClip(animator, "Idle");
                float idleAt = idle != null && idle.length > 0f ? Mathf.Repeat(clock / idle.length, 1f) : 0f;
                if (idle != null) EmberdelveFirstPersonArms.Evaluate(animator, idle, idleAt * idle.length);
                EmberdelveAvatarReview.OverlayArms(animator, EmberdelveEnemyVisualFactory.FindClip("Sword_Idle"), idle, idleAt);

                var frame = new SwingFrame(origin + new Vector3(0f, EyeHeight, 0f), facing);
                RemoteWeaponPresentation presentation = body.AddComponent<RemoteWeaponPresentation>();
                presentation.BindBody(body.transform, model);
                presentation.SwordTracker = table;
                presentation.Present(SwordId, "", patternId, guard, swing, elapsed, timing, frame, recoil, stop, recoilProgress, bot: true);
                presentation.PresentReaction(reaction);
                presentation.PoseNow(dt);

                // The red attack telegraph a body shows through its wind-up (RemoteWeaponPresentation.UpdateBotSwing).
                if (swing && pattern != null && elapsed < timing.Windup)
                {
                    pattern.YawRange(out float minYaw, out float maxYaw);
                    AttackTelegraphVisual tell = AttackTelegraphVisual.Create(body.transform, minYaw, maxYaw, new Color(1f, .32f, .18f));
                    if (tell != null) tell.SetState(true, elapsed / Mathf.Max(0.01f, timing.Windup), frame.Rotation * Vector3.forward, pattern.EffectiveReach(_sword), false);
                }
            }

            private void PoseOpponentArms(Camera camera, FirstPersonArmsDriver.SwingView view, bool guard, float guardBlend, float swingWeight, CombatReactionState reaction)
            {
                WeaponViewModelSet set = WeaponViewModelSet.Load();
                GameObject arms = (GameObject)PrefabUtility.InstantiatePrefab(set.armsPrefab);
                arms.transform.SetParent(camera.transform, false);
                FirstPersonArmsDriver driver = arms.GetComponent<FirstPersonArmsDriver>();
                driver.Bind(null, camera, set);
                driver.SetWeapons(_sword, null);
                EmberdelveFirstPersonArms.PoseInstance(arms, AssetDatabase.LoadAssetAtPath<AnimationClip>(EmberdelveFirstPersonArms.ClipPath(FirstPersonArmsDriver.IdleState)), 0.3f);
                driver.SetBlock(guard);
                CombatReactionPose.Offset push = CombatReactionPose.Sample(reaction, false);
                driver.ReactionOffset = push;
                float g = Mathf.SmoothStep(0f, 1f, guardBlend);
                driver.Pose(camera.transform, camera, Vector3.Lerp(_restBase, _guardBase, g), Quaternion.Slerp(_restRotation, _guardRotation, g), guardBlend,
                    push.Right, push.Left, swingBlend: swingWeight, strikeBlend: 0f, shieldLower: 0f, swingTrail: 0f, swingView: view);
            }
        }
    }
}
#endif
