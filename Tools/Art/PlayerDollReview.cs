// Mirror-only batch review of a player body prefab in motion: builds the doll, then plays every clip of its controller and every
// weapon of the project on it, posed by the game's own presentation (RemoteWeaponPresentation, as EmberdelveAnatomyAudit does).
// Copy into a synchronized mirror's Assets/Emberdelve/Editor, then launch Unity on that mirror hidden:
//   -batchmode -disableaudio -projectPath <mirror> -executeMethod Emberdelve.EditorTools.PlayerDollReview.Run
//   -dollOut <folder under the mirror's Logs/acceptance> -dollMode build,stills,motion,audit
// build:  EmberdelveLowPolyClassVisuals.BuildPlayerDoll.
// stills: the idle pose from three quarters and orthographic from the front, side and back, on one baseline and scale.
// motion: 30 frames a second from two sides (frames/*.jpg, frames.tsv), and for every frame how far and over what area the skin
//         comes out of the cloth that covers it at rest, and the trousers out of the shirt (cloth.tsv). poses.bin holds every bone's
//         deform matrix in body space (3 x 4 floats, bones as in poses.txt): doll.py fits the cloth to those poses.
// poses:  the same without pictures.
// audit:  EmberdelveAnatomyAudit.AuditBody for the doll and for the current Archer body (audit.tsv); -dollBodies Doll takes one.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    public static class PlayerDollReview
    {
        private const string Prefab = "Assets/Emberdelve/Art/Models/LowPolyPlayers/PlayerDoll.prefab";
        private const string Baseline = "Assets/Emberdelve/Data/Class_Archer.asset";
        private const float Dt = 1f / 60f, EyeHeight = 1.66f;
        private const int Width = 560, Height = 720;
        private static readonly Vector3 O = new Vector3(500f, 0f, 500f);     // far enough from everything, near enough for float precision
        private static string _out;

        public static void Run()
        {
            string data = Application.dataPath.Replace('\\', '/');
            if (!data.EndsWith("/DakaDaka_ci/Assets", StringComparison.OrdinalIgnoreCase) && !data.StartsWith("D:/DakaDaka_mirrors/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The review runs only on a test mirror.");
            string evidence = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/acceptance")) + Path.DirectorySeparatorChar;
            _out = Path.GetFullPath(Argument("-dollOut", ""));
            if (!_out.StartsWith(evidence, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("-dollOut must lie under the mirror's Logs/acceptance.");
            Directory.CreateDirectory(_out);
            int code = 1;
            try
            {
                foreach (string mode in Argument("-dollMode", "build,stills,motion").Split(','))
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    if (mode == "build") EmberdelveLowPolyClassVisuals.BuildPlayerDoll();
                    else if (mode == "stills") Stills();
                    else if (mode == "motion") Motion(true);
                    else if (mode == "poses") Motion(false);
                    else if (mode == "audit") Audit();
                    else throw new ArgumentException("Unknown -dollMode " + mode);
                    Debug.Log("[PlayerDoll] " + mode + " done in " + clock.Elapsed.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
                }
                File.WriteAllText(Path.Combine(_out, "result.txt"), "DONE");
                code = 0;
            }
            catch (Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(code);
        }

        private static string Argument(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        private static string N(float v, string f = "0.0") => v.ToString(f, CultureInfo.InvariantCulture);

        // ---- The body, posed as the game poses another player ---------------------------------------------------------------

        private sealed class Body : IDisposable
        {
            public readonly GameObject Root;
            public GameObject Model;
            public Animator Animator;
            public List<SkinnedMeshRenderer> Skins;
            private readonly GameObject _prefab;
            private AnimationClip _idle, _arms;
            private RemoteWeaponPresentation _p;
            private WeaponData _weapon;
            private float _clock;

            public Body(GameObject prefab)
            {
                Root = new GameObject("ReviewBody");
                Root.transform.SetPositionAndRotation(O, Quaternion.identity);
                _prefab = prefab;
                Fresh();
            }

            /// <summary>A new copy of the model: nothing of the last weapon stays in its hands or on its bones.</summary>
            private void Fresh()
            {
                if (_p != null) Object.DestroyImmediate(_p);
                while (Root.transform.childCount > 0) Object.DestroyImmediate(Root.transform.GetChild(0).gameObject);
                Model = (GameObject)PrefabUtility.InstantiatePrefab(_prefab);
                Model.transform.SetParent(Root.transform, false);
                Animator = Model.GetComponentInChildren<Animator>(true);
                Skins = Model.GetComponentsInChildren<SkinnedMeshRenderer>(false).ToList();
                foreach (SkinnedMeshRenderer s in Skins) s.forceMatrixRecalculationPerRender = true;
                _idle = EmberdelveAvatarReview.FindClip(Animator, "Idle");
                _arms = EmberdelveEnemyVisualFactory.FindClip("Sword_Idle");
            }

            public void Dispose() => Object.DestroyImmediate(Root);

            public void Clip(AnimationClip clip, float time) => EmberdelveFirstPersonArms.Evaluate(Animator, clip, time);

            public void Take(WeaponData weapon)
            {
                Fresh();
                _weapon = weapon;
                _p = Root.AddComponent<RemoteWeaponPresentation>();
                _p.BindBody(Root.transform, Model);
                _p.SwordTracker = new BodySwordMotion.Tracker();
                Step(0f);
            }

            public void Step(float dt, SwingPatternData pattern = null, SwingTiming timing = default, bool guard = false, bool swing = false, float elapsed = 0f,
                CombatReactionState reaction = default, bool drawing = false, float charge = 0f, bool reloading = false, float progress = 0f, bool loaded = true,
                AnimationClip legs = null, float pitch = 0f)
            {
                _clock += dt;
                AnimationClip clip = legs != null ? legs : _idle;
                float at = clip.length > 0f ? Mathf.Repeat(_clock / clip.length, 1f) : 0f;
                EmberdelveFirstPersonArms.Evaluate(Animator, clip, at * clip.length);
                EmberdelveAvatarReview.OverlayArms(Animator, _arms, clip, at);
                var frame = new SwingFrame(O + new Vector3(0f, EyeHeight, 0f), Quaternion.Euler(-pitch, 0f, 0f));
                _p.Present(_weapon.weaponId, "", pattern != null ? pattern.patternId : "", guard, swing, elapsed, timing, frame, bot: true);
                if (_weapon.IsRanged)
                {
                    _p.PresentCrossbowLoaded(_weapon.weaponId, loaded);
                    _p.PresentDraw(_weapon.weaponId, drawing, charge);
                    _p.PresentReload(_weapon.weaponId, reloading, progress);
                }
                _p.PresentReaction(reaction);
                _p.PoseNow(dt);
            }
        }

        // ---- Everything the body plays --------------------------------------------------------------------------------------

        /// <summary>Plays the whole programme; <paramref name="shown"/> gets (segment, label) after every pose, 60 a second.</summary>
        private static void Programme(Body body, Action<string, string> shown)
        {
            foreach (AnimationClip clip in body.Animator.runtimeAnimatorController.animationClips.Where(c => c != null).Distinct().OrderBy(c => c.name, StringComparer.Ordinal))
            {
                float length = Mathf.Min(clip.length, 3f);
                for (float t = 0f; t <= length; t += Dt) { body.Clip(clip, t); shown("clip " + clip.name, N(t, "0.00")); }
            }
            var tuning = new CombatFlowTuning();
            AnimationClip walk = EmberdelveAvatarReview.FindClip(body.Animator, "Walk"), run = EmberdelveAvatarReview.FindClip(body.Animator, "Run");
            foreach (WeaponData weapon in EmberdelveAnatomyAudit.Melee())
            {
                body.Take(weapon);
                void Go(string label, float seconds, Action<float> step)
                { for (float t = 0f; t < seconds; t += Dt) { step(t); shown(weapon.weaponId, label + " " + N(t, "0.00")); } }
                Go("ready", .3f, t => body.Step(Dt));
                Go("walk", .8f, t => body.Step(Dt, legs: walk));
                Go("run", .6f, t => body.Step(Dt, legs: run));
                Go("guard", .5f, t => body.Step(Dt, guard: true));
                Go("block", CombatReactionRules.BlockSeconds(CombatReactionKind.BlockHeavy, tuning), t => body.Step(Dt, guard: true,
                    reaction: new CombatReactionState(CombatReactionKind.BlockHeavy, CombatReactionRules.BlockSeconds(CombatReactionKind.BlockHeavy, tuning) - t, CombatReactionRules.BlockSeconds(CombatReactionKind.BlockHeavy, tuning))));
                Go("lower", .3f, t => body.Step(Dt));
                for (int i = 0; i < weapon.comboSteps.Length; i++)
                {
                    ComboStep cs = weapon.comboSteps[i];
                    if (cs.patternIndex < 0 || cs.patternIndex >= weapon.swingPatterns.Length) continue;
                    SwingPatternData pattern = weapon.swingPatterns[cs.patternIndex];
                    SwingTiming timing = pattern.TimingFor(cs.windupScale, cs.recoveryScale, i == weapon.comboSteps.Length - 1 ? weapon.comboFinisherRecovery : 0f, cs.activeScale);
                    Go("strike " + (i + 1), timing.Total, t => body.Step(Dt, pattern, timing, swing: true, elapsed: t));
                }
                Go("after", .3f, t => body.Step(Dt));
                if (weapon.riposteSwingPatterns != null && weapon.riposteSwingPatterns.Length > 0)
                {
                    SwingPatternData riposte = weapon.swingPatterns[weapon.riposteSwingPatterns[0]];
                    SwingTiming timing = riposte.Timing;
                    Go("riposte", timing.Total, t => body.Step(Dt, riposte, timing, swing: true, elapsed: t));
                }
                Go("look", 1.2f, t => body.Step(Dt, pitch: 70f * Mathf.Sin(t / 1.2f * Mathf.PI * 2f)));
            }
            foreach (WeaponData weapon in EmberdelveAnatomyAudit.Ranged())
            {
                body.Take(weapon);
                bool crossbow = BodyRangedMotion.IsCrossbow(weapon);
                void Go(string label, float seconds, Action<float> step)
                { for (float t = 0f; t < seconds; t += Dt) { step(t); shown(weapon.weaponId, label + " " + N(t, "0.00")); } }
                Go("ready", .3f, t => body.Step(Dt));
                Go("walk", .8f, t => body.Step(Dt, legs: walk));
                if (!crossbow) Go("draw", weapon.drawTime + .5f, t => body.Step(Dt, drawing: true, charge: Mathf.Clamp01(t / Mathf.Max(weapon.drawTime, .01f))));
                Go("shot", .5f, t => body.Step(Dt, loaded: false));
                float reload = Mathf.Max(weapon.reloadTime, .1f);
                Go("reload", reload, t => body.Step(Dt, reloading: true, progress: Mathf.Clamp01(t / reload), loaded: false));
                Go("after", .3f, t => body.Step(Dt));
                if (weapon.CanRangedGuard) Go("guard", .5f, t => body.Step(Dt, guard: true));
                Go("look", 1.2f, t => body.Step(Dt, pitch: 70f * Mathf.Sin(t / 1.2f * Mathf.PI * 2f)));
            }
        }

        // ---- Skin against the cloth over it ---------------------------------------------------------------------------------

        /// <summary>
        /// Triangles of one part that lie under cloth at rest. Posed, a triangle is seen when no cloth lies within 60 mm over it;
        /// it has come through when, besides, its cloth lies within 40 mm behind it. Otherwise the cloth has only moved off it (a hem).
        /// </summary>
        private sealed class Cover
        {
            public readonly string Name;
            private readonly string _under; private readonly string[] _over;
            private readonly Mesh _baked = new Mesh();
            private readonly List<Vector3> _u = new List<Vector3>();
            private readonly List<Vector3>[] _o;
            private struct Sample { public int A, B, C; public int[] Near; }          // Near: part * 3 numbers, then corners of the cloth nearby
            private readonly List<Sample> _samples = new List<Sample>();
            public int Count => _samples.Count;
            public Vector3 WorstAt;
            public float Bared, Through;                                              // cm2

            public Cover(Body body, string under, params string[] over)
            {
                _under = under; _over = over; Name = under + " through " + string.Join(" or ", over);
                _o = over.Select(_ => new List<Vector3>()).ToArray();
                Mesh um = Part(body, under).sharedMesh; um.GetVertices(_u); int[] ut = um.triangles;
                int[][] ot = new int[over.Length][];
                for (int k = 0; k < over.Length; k++) { Mesh m = Part(body, over[k]).sharedMesh; m.GetVertices(_o[k]); ot[k] = m.triangles; }
                for (int i = 0; i < ut.Length; i += 3)
                {
                    Vector3 p = (_u[ut[i]] + _u[ut[i + 1]] + _u[ut[i + 2]]) / 3f;
                    var near = new List<int>();
                    for (int k = 0; k < over.Length; k++)
                        for (int t = 0; t < ot[k].Length; t += 3)
                            if (((_o[k][ot[k][t]] + _o[k][ot[k][t + 1]] + _o[k][ot[k][t + 2]]) / 3f - p).sqrMagnitude < .0196f) { near.Add(k); near.Add(ot[k][t]); near.Add(ot[k][t + 1]); near.Add(ot[k][t + 2]); }
                    var s = new Sample { A = ut[i], B = ut[i + 1], C = ut[i + 2], Near = near.ToArray() };
                    if (Look(s, out _, out _) == 0) _samples.Add(s);
                }
            }

            private static SkinnedMeshRenderer Part(Body body, string name) => body.Skins.First(x => x.name == name);

            /// <summary>0 covered, 1 bared, 2 through (and by how much).</summary>
            private int Look(Sample s, out float depth, out float area)
            {
                Vector3 a = _u[s.A], b = _u[s.B], c = _u[s.C], n = Vector3.Cross(b - a, c - a), p = (a + b + c) / 3f; area = n.magnitude * .5f; depth = 0f;
                if (area < 1e-8f) return 0;
                n /= area * 2f; float back = -.04f;
                for (int i = 0; i < s.Near.Length; i += 4)
                {
                    List<Vector3> o = _o[s.Near[i]]; Vector3 x = o[s.Near[i + 1]], y = o[s.Near[i + 2]], z = o[s.Near[i + 3]];
                    Vector3 m = Vector3.Cross(y - x, z - x); float d = Vector3.Dot(m, n);
                    if (Mathf.Abs(d) < 1e-9f) continue;
                    float t = Vector3.Dot(m, x - p) / d;
                    if (t > .06f || t < back || (t < 0f && d < 0f)) continue;
                    Vector3 h = p + n * t;
                    if (Vector3.Dot(Vector3.Cross(y - x, h - x), m) < 0f || Vector3.Dot(Vector3.Cross(z - y, h - y), m) < 0f || Vector3.Dot(Vector3.Cross(x - z, h - z), m) < 0f) continue;
                    if (t >= -.0005f) return 0;
                    back = t;
                }
                depth = -back;
                return back > -.04f ? 2 : 1;
            }

            /// <summary>Deepest skin standing out of its cloth now (m).</summary>
            public float Measure(Body body)
            {
                Part(body, _under).BakeMesh(_baked, true); _baked.GetVertices(_u);
                for (int k = 0; k < _over.Length; k++) { Part(body, _over[k]).BakeMesh(_baked, true); _baked.GetVertices(_o[k]); }
                float worst = 0f; Bared = Through = 0f;
                foreach (Sample s in _samples)
                {
                    int seen = Look(s, out float d, out float area);
                    if (seen == 1) Bared += area * 1e4f;
                    if (seen != 2) continue;
                    Through += area * 1e4f;
                    if (d > worst) { worst = d; WorstAt = (_u[s.A] + _u[s.B] + _u[s.C]) / 3f; }
                }
                return worst;
            }
        }

        private sealed class Tally { public int Frames, Bad; public float Worst, Through, Bared; public string At = ""; public Vector3 Where; }

        // ---- Pictures -------------------------------------------------------------------------------------------------------

        private sealed class Stage : IDisposable
        {
            private readonly List<ScriptableRendererFeature> _off = new List<ScriptableRendererFeature>();
            private readonly RenderTexture _rt; private readonly Texture2D _page; private readonly int _w, _h;
            public readonly Camera Camera;

            public Stage(int w, int h, int views)
            {
                _w = w; _h = h;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.30f, .31f, .35f);
                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.transform.position = O; floor.transform.localScale = Vector3.one * 4f;
                var matte = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.17f, .165f, .16f) };
                matte.SetFloat("_Smoothness", 0f); matte.SetFloat("_SpecularHighlights", 0f); matte.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                floor.GetComponent<Renderer>().sharedMaterial = matte;
                Sun(new Color(1f, .84f, .66f), 1.9f, new Vector3(38f, 205f, 0f), true);
                Sun(new Color(.6f, .68f, .9f), .7f, new Vector3(25f, 20f, 0f), false);
                Camera = new GameObject("Camera").AddComponent<Camera>();
                Camera.clearFlags = CameraClearFlags.SolidColor; Camera.backgroundColor = new Color(.10f, .105f, .12f); Camera.nearClipPlane = .05f; Camera.farClipPlane = 60f;
                _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                _page = new Texture2D(w * views, h, TextureFormat.RGB24, false);
                EmberdelveViewmodelPreview.SwitchOffRetro(_off);
            }

            private static void Sun(Color colour, float power, Vector3 euler, bool shadows)
            {
                Light l = new GameObject("Light").AddComponent<Light>();
                l.type = LightType.Directional; l.color = colour; l.intensity = power; l.transform.rotation = Quaternion.Euler(euler);
                l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            }

            public void View(int column, Vector3 from, Vector3 to, float fov, float ortho = 0f)
            {
                Camera.orthographic = ortho > 0f; Camera.orthographicSize = ortho; Camera.fieldOfView = fov;
                Camera.transform.position = O + from; Camera.transform.rotation = Quaternion.LookRotation(to - from);
                Camera.targetTexture = _rt; Camera.Render();
                RenderTexture.active = _rt; _page.ReadPixels(new Rect(0, 0, _w, _h), column * _w, 0); RenderTexture.active = null;
            }

            public void Save(string path) { _page.Apply(); File.WriteAllBytes(path, path.EndsWith("png") ? _page.EncodeToPNG() : _page.EncodeToJPG(90)); }

            public void Dispose()
            {
                foreach (ScriptableRendererFeature f in _off) if (f != null) f.SetActive(true);
                Camera.targetTexture = null; Object.DestroyImmediate(_rt); Object.DestroyImmediate(_page);
            }
        }

        private static void Stills()
        {
            using (var stage = new Stage(1000, 1400, 1))
            using (var body = new Body(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab)))
            {
                body.Clip(EmberdelveAvatarReview.FindClip(body.Animator, "Idle"), .3f);
                var mid = new Vector3(0f, .93f, 0f);
                void One(string name, Vector3 from, Vector3 to, float fov, float ortho) { stage.View(0, from, to, fov, ortho); stage.Save(Path.Combine(_out, "still-" + name + ".png")); }
                One("main", new Vector3(-1.75f, 1.35f, 3.4f), new Vector3(0f, .92f, .05f), 31f, 0f);
                One("front", mid + Vector3.forward * 5f, mid, 30f, 1f);
                One("side", mid + Vector3.right * 5f, mid, 30f, 1f);
                One("back", mid + Vector3.back * 5f, mid, 30f, 1f);
                One("face", new Vector3(-.35f, 1.70f, 1.15f), new Vector3(0f, 1.64f, .07f), 24f, 0f);
                One("hand", new Vector3(-.95f, 1.05f, .95f), new Vector3(-.28f, .88f, .1f), 24f, 0f);
                One("knee", new Vector3(-.9f, .75f, 1.5f), new Vector3(-.05f, .42f, .05f), 32f, 0f);
                One("behind", new Vector3(1.2f, 1.7f, -2f), new Vector3(0f, 1.2f, 0f), 34f, 0f);
            }
        }

        private static void Motion(bool pictures)
        {
            string frames = Path.Combine(_out, "frames"); Directory.CreateDirectory(frames);
            var list = new StringBuilder("frame\tsegment\tlabel\tworst_mm\tthrough_cm2\n");
            var tallies = new Dictionary<string, Tally>(); int samples = 0, saved = 0;
            using (var poses = new BinaryWriter(File.Create(Path.Combine(_out, "poses.bin"))))
            using (var stage = new Stage(Width, Height, 2))
            using (var body = new Body(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab)))
            {
                var covers = new[] { new Cover(body, "Body", "CuirassShirt", "TrouserRags"), new Cover(body, "TrouserRags", "CuirassShirt") };
                foreach (Cover c in covers) Debug.Log("[PlayerDoll] " + c.Name + ": " + c.Count + " covered samples");
                SkinnedMeshRenderer skin = body.Skins.First(x => x.name == "Body");
                Matrix4x4 rest = skin.transform.worldToLocalMatrix * body.Root.transform.localToWorldMatrix, toBody = body.Root.transform.worldToLocalMatrix;
                Matrix4x4[] bind = skin.sharedMesh.bindposes;
                File.WriteAllLines(Path.Combine(_out, "poses.txt"), skin.bones.Select(b => b.name));
                Programme(body, (segment, label) =>
                {
                    if (samples++ % 2 != 0) return;
                    float worst = 0f, area = 0f;
                    foreach (Cover c in covers)
                    {
                        float d = c.Measure(body); worst = Mathf.Max(worst, d);
                        string key = segment + "\t" + c.Name;
                        if (!tallies.TryGetValue(key, out Tally t)) tallies[key] = t = new Tally();
                        t.Frames++; if (d > .002f) t.Bad++; t.Bared = Mathf.Max(t.Bared, c.Bared);
                        if (c.Through > t.Through) { t.Through = c.Through; t.At = label; t.Where = c.WorstAt; }
                        t.Worst = Mathf.Max(t.Worst, d); area += c.Through;
                    }
                    Transform[] bones = body.Skins.First(x => x.name == "Body").bones;
                    for (int i = 0; i < bones.Length; i++)
                    { Matrix4x4 m = toBody * bones[i].localToWorldMatrix * bind[i] * rest; for (int row = 0; row < 3; row++) for (int col = 0; col < 4; col++) poses.Write(m[row, col]); }
                    if (pictures)
                    {
                        stage.View(0, new Vector3(-1.5f, 1.35f, 3.6f), new Vector3(0f, .95f, .1f), 34f);
                        stage.View(1, new Vector3(2.2f, 1.6f, -2.9f), new Vector3(0f, .95f, .1f), 34f);
                        stage.Save(Path.Combine(frames, saved.ToString("00000") + ".jpg"));
                    }
                    list.Append(saved++).Append('\t').Append(segment).Append('\t').Append(label).Append('\t').Append(N(worst * 1000f)).Append('\t').Append(N(area)).Append('\n');
                });
            }
            File.WriteAllText(Path.Combine(_out, "frames.tsv"), list.ToString());
            var table = new StringBuilder("segment\tpair\tframes\tframes_over_2mm\tworst_mm\tthrough_cm2\tbared_cm2\tat\twhere\n");
            foreach (var kv in tallies) table.Append(kv.Key).Append('\t').Append(kv.Value.Frames).Append('\t').Append(kv.Value.Bad).Append('\t')
                .Append(N(kv.Value.Worst * 1000f)).Append('\t').Append(N(kv.Value.Through)).Append('\t').Append(N(kv.Value.Bared)).Append('\t').Append(kv.Value.At).Append('\t').Append(kv.Value.Where.ToString("0.00", CultureInfo.InvariantCulture)).Append('\n');
            File.WriteAllText(Path.Combine(_out, "cloth.tsv"), table.ToString());
        }

        private static void Audit()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var bodies = new[] { ("Doll", AssetDatabase.LoadAssetAtPath<GameObject>(Prefab)), ("Archer", AssetDatabase.LoadAssetAtPath<CharacterClassData>(Baseline).characterVisual) };
            var table = new StringBuilder("body\tweapon\tframes\tframes_with_fault\tstretch_mm\tjoints\tcontacts\n");
            string only = Argument("-dollWeapons", ""), who = Argument("-dollBodies", "");
            foreach (WeaponData weapon in EmberdelveAnatomyAudit.Melee().Concat(EmberdelveAnatomyAudit.Ranged()))
            {
                if (only != "" && !only.Split('+').Contains(weapon.weaponId)) continue;
                foreach ((string name, GameObject prefab) in bodies)
                {
                    if (who != "" && !who.Split('+').Contains(name)) continue;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    EmberdelveAnatomyAudit.Subject s = EmberdelveAnatomyAudit.AuditBody(prefab, name, weapon);
                    table.Append(name).Append('\t').Append(weapon.weaponId).Append('\t').Append(s.Frames).Append('\t').Append(s.FramesWithFault).Append('\t').Append(N(s.Stretch * 1000f)).Append('\t')
                        .Append(string.Join("; ", EmberdelveAnatomyAudit.JointFaults(s))).Append('\t')
                        .Append(string.Join("; ", s.Contacts.OrderByDescending(c => c.Value.Depth).Select(c => c.Key + " " + N(c.Value.Depth * 1000f) + " mm x" + c.Value.Frames + " at " + c.Value.At))).Append('\n');
                    File.WriteAllText(Path.Combine(_out, "audit.tsv"), table.ToString());
                    Debug.Log("[PlayerDoll] audit " + name + ", " + weapon.weaponId + ": " + s.Frames + " frames, " + s.FramesWithFault + " with a fault, " + clock.Elapsed.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
                }
            }
        }
    }
}
