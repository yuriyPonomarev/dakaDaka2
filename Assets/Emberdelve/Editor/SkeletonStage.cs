#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.AI;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Emberdelve.Review
{
    // Two modes: gameplay deaths on the stairs, and the original flat clip viewer.
    public sealed class SkeletonStage : MonoBehaviour, IEnemyDropHost
    {
        const string Models = "Assets/Emberdelve/Art/Models/Original/";
        const string Prefabs = "Emberdelve/NetEnemyVisuals/EnemyVisual_";
        readonly List<(string role, string title, AnimationClip clip)> playlist = new();
        GameObject actor;
        Animator rig;
        MobClothSimulation[] cloth;
        [SerializeField] Camera lens;
        [SerializeField] GameObject staircase, wall;
        [SerializeField] BoxCollider landing;
        readonly List<int> falls = new();
        NavGridData grid;
        public EnemyAgent Enemy { get; private set; }
        public int FallIndex { get; private set; }
        public int FallCount => falls.Count;
        float clock;
        Scene debrisScene;
        SkeletonBreak debris;
        float impact;
        int physicsFrame;
        bool paused, repeat;
        float speed = 1;
        public int Index { get; private set; }
        public int Count => playlist.Count;
        public string Role => playlist[Index].role;
        public string Title => playlist[Index].title;
        public AnimationClip Clip => playlist[Index].clip;
        public float Duration => Mathf.Max(Clip.length, impact > 0 ? impact + 3.2f : .1f);
        public bool Manual { get; set; }
        public Camera Lens => lens;

        void Awake()
        {
            // The camera is scene-local even when a Solo raid already owns Camera.main.
            debrisScene = SceneManager.CreateScene("Skeleton Stage Physics", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var floor = new GameObject("Preview floor");
            SceneManager.MoveGameObjectToScene(floor, debrisScene);
            floor.transform.position = Vector3.down * .05f;
            floor.AddComponent<BoxCollider>().size = new Vector3(100, .1f, 100);
            Add("SkeletonAxeman", "Топорщик", "SkeletonAxeman", "Idle Walk Cleave Sweep RisingSweep Hit Death");
            Add("Archer", "Лучник", "SaltmarshArcher", "Idle Walk Run DrawArrow Aim AimHold Shoot Attack Hit Death");
            Add("BellKeeper", "Звонарь", "BellKeeperTailored", "Idle LookAround SlowWalk RingOverhead Alarm FleeRing Hit Death");
            Add("EmberKeeper", "Хранитель углей", "EmberKeeper", "Idle Walk Attack AttackUnderhand Death");
            Add("TempleWidow", "Храмовая вдова", "TempleWidow", "Guard Run HookUppercut SpinSlash LeapStrike EnemyVisual_TempleWidow_Attack EnemyVisual_TempleWidow_Overhead Hit Death");
            Add("OathbrokenKnight", "Рыцарь", "OathbrokenKnight", "Idle Advance Retreat Aggro Attack Spin Heavy Hit Death");
            for (int i = 0; i < playlist.Count; i++)
                if (playlist[i].clip.name == "Death") falls.Add(i);
        }

        void Start()
        {
            if (!Manual) BeginFall(0);
        }

        void Add(string role, string title, string model, string order)
        {
            string dir = Models + model + "/";
            string file = model == "OathbrokenKnight" ? model + "-GreatSword" : model;
            var clips = AssetDatabase.LoadAllAssetsAtPath(dir + file + ".fbx").OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToDictionary(c => c.name);
            if (role == "TempleWidow")
                foreach (string suffix in new[] { "Attack", "Overhead" })
                {
                    string key = "EnemyVisual_TempleWidow_" + suffix;
                    clips.Add(key, AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + key + ".anim"));
                }
            foreach (string key in order.Split(' '))
            {
                if (!clips.Remove(key, out AnimationClip clip) || !clip)
                    throw new InvalidOperationException($"Missing {role} / {key}");
                playlist.Add((role, title, clip));
            }
            foreach (AnimationClip extra in clips.Values.OrderBy(c => c.name))
                playlist.Add((role, title, extra));
        }

        // Real health and death drivers on a stationary floor spawn. Keep drops
        // out of the player's inventory and out of subsequent demonstrations.
        public void DropEnemyLoot(EnemyData enemy, string key, Vector3 position, Transform body = null) { }
        public bool CollectLoot(IInteractionActor who, ItemData item, int amount) => false;
        public void SpawnLoot(ItemData item, int amount, Vector3 position) { }

        public void BeginFall(int index)
        {
            ClearActor();
            staircase.SetActive(true);
            wall.SetActive(true);
            FallIndex = (index + falls.Count) % falls.Count;
            Index = falls[FallIndex];
            string path = Role switch
            {
                "Archer" => "Data/Enemy_HollowBowman",
                "OathbrokenKnight" => "Resources/Emberdelve/Developer/Enemy_OathbrokenKnight",
                _ => "Data/Enemy_" + Role
            };
            var data = AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/Emberdelve/" + path + ".asset");
            var prefab = Resources.Load<GameObject>(Prefabs + Role);
            Vector3 lip = landing.bounds.max;
            var position = new Vector3(lip.x - .24f, lip.y, lip.z - .78f);
            if (!grid)
            {
                grid = ScriptableObject.CreateInstance<NavGridData>();
                grid.width = grid.height = 1;
                grid.mask = ".";
            }
            grid.origin = position - new Vector3(1, 0, 1);
            Enemy = EnemyAgent.CreateForFloor(data, grid, null, this, transform, position, prefab, Role);
            if (!Enemy) throw new InvalidOperationException("Failed to spawn " + Role);
            actor = Enemy.gameObject;
            float yaw = Role switch
            {
                "Archer" => 214f, "BellKeeper" => 202f, "OathbrokenKnight" => 218f,
                "TempleWidow" => 147f, "EmberKeeper" => 154f, _ => 165f
            };
            actor.transform.rotation = Quaternion.Euler(0, yaw, 0);
            Enemy.EnsureRuntimeInitialized();
            // Start awake without waiting through an encounter or allowing a patrol
            // to walk off the landing before the test hit.
            if (Enemy.IsDormant)
            {
                Enemy.Brain.NotifyDamaged(Hit(0));
                Enemy.Brain.Tick(Mathf.Max(EnemyBrain.WakeSeconds, data.wakeDurationOverride),
                    Time.time, position, actor.transform.forward, null);
            }
            Enemy.SetStunned(true);
            rig = actor.GetComponentInChildren<Animator>();
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            impact = SkeletonBreak.Impact(rig);
            clock = 0;
            var rotation = Quaternion.Euler(23, -29, 0);
            lens.orthographic = true;
            lens.orthographicSize = Mathf.Max(2.26f, 3.65f / lens.aspect);
            var focus = position + new Vector3(.66f, .20f, -.34f);
            lens.transform.SetPositionAndRotation(focus + rotation * (Vector3.back * 10), rotation);
        }

        DamageInfo Hit(float amount)
        {
            var chest = actor.transform.position + Vector3.up * 1.28f;
            return new DamageInfo(amount, chest, -actor.transform.forward, chest + actor.transform.forward,
                0, EntityKind.Neutral, DamageType.Physical, false, false, 0, HitLocation.Body);
        }

        public void Strike()
        {
            if (!Enemy || Enemy.IsDead) return;
            Enemy.SetStunned(false);
            Enemy.ApplyDamage(Hit(Enemy.MaxHealth + 1));
        }

        void ClearActor()
        {
            if (debris) debris.Rewind();
            debris = null;
            if (Enemy)
            {
                foreach (var root in gameObject.scene.GetRootGameObjects())
                    if (root.activeSelf && root.TryGetComponent(out SkeletonBreak effect)) effect.Rewind();
                Enemy = null;
            }
            if (actor)
            {
                actor.SetActive(false);
                Destroy(actor);
            }
            impact = 0;
        }

        void UpdateFall(Keyboard keys)
        {
            if (keys != null)
            {
                if (keys.leftArrowKey.wasPressedThisFrame) BeginFall(FallIndex - 1);
                if (keys.rightArrowKey.wasPressedThisFrame) BeginFall(FallIndex + 1);
                if (keys.rKey.wasPressedThisFrame) BeginFall(FallIndex);
                if (keys.spaceKey.wasPressedThisFrame) Strike();
            }
            clock += Time.deltaTime;
            if (clock >= .75f && !Enemy.IsDead) Strike();
            if (clock > impact + 5.2f) BeginFall(FallIndex + 1);
        }

        void ToggleCourse()
        {
            if (Enemy) Select(Index);
            else BeginFall(falls.FindIndex(i => playlist[i].role == Role));
        }

        public void Select(int index)
        {
            ClearActor();
            staircase.SetActive(false);
            wall.SetActive(false);
            Index = (index + Count) % Count;
            actor = Instantiate(Resources.Load<GameObject>(Prefabs + Role), Vector3.zero, Quaternion.Euler(0, 180, 0));
            rig = actor.GetComponentInChildren<Animator>(true);
            rig.enabled = false;
            foreach (var behaviour in actor.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour) behaviour.enabled = false;
            foreach (var lamp in actor.GetComponentsInChildren<Light>(true)) lamp.enabled = false;
            foreach (var fx in actor.GetComponentsInChildren<ParticleSystem>(true))
                fx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            cloth = actor.GetComponentsInChildren<MobClothSimulation>(true);
            clock = 0;
            FrameClip();
            if (Clip.name == "Death")
            {
                impact = SkeletonBreak.Impact(rig);
                lens.orthographicSize = Mathf.Max(lens.orthographicSize, 1.83f);
            }
            Sample(0, 0);
        }

        // Fit a single camera to the complete motion, including the weapon.
        // Never follow the instantaneous bounds during a swing.
        void FrameClip()
        {
            float side = Clip.name switch
            {
                "Run" or "Walk" or "Advance" or "Retreat" or "SlowWalk" or "FleeRing" => -54,
                "Death" => 55,
                "Shoot" or "Aim" or "AimHold" or "DrawArrow" => 66,
                "Attack" when Role == "Archer" => 62,
                "Heavy" or "LeapStrike" or "Cleave" or "EnemyVisual_TempleWidow_Overhead" => -42,
                "Idle" or "Guard" => 18,
                _ => 28
            };
            var rotation = Quaternion.Euler(Clip.name == "Death" ? 22 : 11, side, 0);
            var view = Matrix4x4.Rotate(Quaternion.Inverse(rotation));
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            var skins = actor.GetComponentsInChildren<SkinnedMeshRenderer>();
            var sample = new Mesh();
            var verts = new List<Vector3>();
            int steps = Mathf.Clamp(Mathf.CeilToInt(Duration * 12), 10, 64);
            for (int i = 0; i <= steps; i++)
            {
                Sample(Duration * i / steps, 0);
                foreach (var skin in skins)
                {
                    if (!skin.enabled || !skin.sharedMesh || skin.forceRenderingOff) continue;
                    skin.BakeMesh(sample);
                    sample.GetVertices(verts);
                    var matrix = view * skin.localToWorldMatrix;
                    for (int v = 0; v < verts.Count; v += 5)
                        bounds.Encapsulate(matrix.MultiplyPoint3x4(verts[v]));
                }
            }
            Destroy(sample);
            lens.orthographic = true;
            lens.orthographicSize = Mathf.Max(1.05f, bounds.extents.y * 1.24f, bounds.extents.x * 1.14f / lens.aspect);
            lens.transform.SetPositionAndRotation(rotation * (bounds.center + Vector3.back * 9f), rotation);
        }

        public void Sample(float seconds, float delta)
        {
            int frame = Mathf.RoundToInt((seconds - impact) * 60f);
            if (debris && (seconds < impact || frame < physicsFrame))
            {
                debris.Rewind();
                debris = null;
            }
            if (!debris)
            {
                Pose(impact > 0 ? Mathf.Min(seconds, impact) : seconds, delta);
                if (impact <= 0 || seconds < impact) return;
                debris = SkeletonBreak.Preview(rig, debrisScene);
                physicsFrame = 0;
            }
            var physics = debrisScene.GetPhysicsScene();
            while (physicsFrame < frame)
            {
                physics.Simulate(1f / 60f);
                debris.StepFabric(1f / 60f);
                physicsFrame++;
            }
        }

        void OnDestroy()
        {
            if (grid) Destroy(grid);
            if (debrisScene.isLoaded) SceneManager.UnloadSceneAsync(debrisScene);
        }

        void Pose(float seconds, float delta)
        {
            Clip.SampleAnimation(rig.gameObject, Mathf.Clamp(seconds, 0, Clip.length));
            foreach (var fabric in cloth)
            {
                if (delta <= 0) fabric.ResetToRest();
                else fabric.Simulate(delta);
            }
        }

        void Update()
        {
            if (Manual) return;
            var keys = Keyboard.current;
            if (keys != null && keys.cKey.wasPressedThisFrame) { ToggleCourse(); return; }
            if (Enemy) { UpdateFall(keys); return; }
            if (keys != null)
            {
                if (keys.spaceKey.wasPressedThisFrame) paused = !paused;
                if (keys.leftArrowKey.wasPressedThisFrame) Select(Index - 1);
                if (keys.rightArrowKey.wasPressedThisFrame) Select(Index + 1);
                if (keys.rKey.wasPressedThisFrame) repeat = !repeat;
                if (keys.upArrowKey.wasPressedThisFrame || keys.downArrowKey.wasPressedThisFrame)
                {
                    int next = Index, step = keys.downArrowKey.wasPressedThisFrame ? 1 : -1;
                    do next = (next + step + Count) % Count; while (playlist[next].role == Role);
                    while (next > 0 && playlist[next - 1].role == playlist[next].role) next--;
                    Select(next);
                }
            }
            if (paused) return;
            float dt = Time.unscaledDeltaTime * speed;
            clock += dt;
            if (clock > Duration + .32f)
            {
                if (!repeat) Select(Index + 1);
                else { clock = 0; Sample(0, 0); }
            }
            else Sample(Mathf.Min(clock, Duration - .0001f), dt);
        }

        void OnGUI()
        {
            if (Manual || Count == 0) return;
            if (GUI.Button(new Rect(15, 87, 190, 28), Enemy ? "Все анимации  [C]" : "Лестница и стена  [C]"))
                ToggleCourse();
            if (Enemy)
            {
                GUI.Box(new Rect(15, 15, 340, 66), $"{Title}    {FallIndex + 1:00} / {FallCount}    Лестница");
                if (GUI.Button(new Rect(22, 43, 42, 27), "<")) BeginFall(FallIndex - 1);
                if (GUI.Button(new Rect(67, 43, 118, 27), "Удар  [Пробел]")) Strike();
                if (GUI.Button(new Rect(188, 43, 109, 27), "Ещё раз  [R]")) BeginFall(FallIndex);
                if (GUI.Button(new Rect(300, 43, 42, 27), ">")) BeginFall(FallIndex + 1);
                return;
            }
            GUI.Box(new Rect(15, 15, 340, 66), $"{Title}    {Index + 1:00} / {Count}     {Clip.name}");
            if (GUI.Button(new Rect(22, 43, 42, 27), "<")) Select(Index - 1);
            if (GUI.Button(new Rect(67, 43, 78, 27), paused ? "Пуск" : "Пауза")) paused = !paused;
            if (GUI.Button(new Rect(148, 43, 42, 27), ">")) Select(Index + 1);
            if (GUI.Button(new Rect(193, 43, 95, 27), repeat ? "Повтор" : "По очереди")) repeat = !repeat;
            if (GUI.Button(new Rect(291, 43, 57, 27), speed == 1 ? "1×" : "0.5×")) speed = speed == 1 ? .5f : 1;
            float time = GUI.HorizontalSlider(new Rect(22, Screen.height - 30, Screen.width - 44, 20),
                Mathf.Min(clock, Duration), 0, Duration);
            if (Mathf.Abs(time - Mathf.Min(clock, Duration)) > .0001f)
            {
                paused = true;
                clock = time;
                Sample(clock, 0);
            }
        }
    }
}
#endif
