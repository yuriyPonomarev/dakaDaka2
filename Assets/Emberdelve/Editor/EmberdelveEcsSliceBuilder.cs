using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.App;
using Emberdelve.Authoring;
using Emberdelve.Components;
using Emberdelve.Data;
using Emberdelve.Feedback;
using Emberdelve.Player;
using Emberdelve.Stats;
using Unity.NetCode;
using Unity.Physics.Authoring;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Box = Emberdelve.Authoring.SliceRoomAuthoring.Box;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    public static class EmberdelveEcsSliceBuilder
    {
        private const string Root = "Assets/Emberdelve/ECS/Scenes/";
        public const string MainScene = Root + "NetworkSlice.unity";
        public const string RoomScene = Root + "SliceRoom.unity";
        public const string Warrior = "Assets/Emberdelve/Data/Class_Warrior.asset";

        [MenuItem("Emberdelve/ECS/Create network slice")]
        public static void Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("The Editor must be idle.");
            var hero = AssetDatabase.LoadAssetAtPath<CharacterClassData>(Warrior);
            var mob = AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/Emberdelve/Data/Enemy_SkeletonAxeman.asset");
            var boxes = Geometry();
            if (!File.Exists(RoomScene))
                WriteScene(RoomScene, () =>
                {
                    var config = new GameObject("Predicted physics");
                    var physics = config.AddComponent<NetCodePhysicsConfig>();
                    physics.EnableLagCompensation = true;
                    physics.ServerHistorySize = SliceRoom.History;
                    physics.ClientHistorySize = 1;
                    config.AddComponent<PhysicsStepAuthoring>().SimulationType = Unity.Physics.SimulationType.NoPhysics;
                    var room = config.AddComponent<SliceRoomAuthoring>();
                    room.Player = Actor(hero, null);
                    room.Enemy = Actor(hero, mob);
                    room.Geometry = boxes;
                });
            if (!File.Exists(MainScene))
                WriteScene(MainScene, () =>
                {
                    var content = new GameObject("Slice physics and ghosts");
                    content.SetActive(false);
                    var sub = content.AddComponent<SubScene>();
                    sub.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(RoomScene);
                    sub.AutoLoadScene = false;
                    content.SetActive(true);
                    var game = new GameObject("Two players · UDP").AddComponent<SliceLauncher>();
                    game.Content = sub;
                    game.PlayerView = View("Warrior", hero.characterVisual);
                    var avatar = game.PlayerView.GetComponent<PlayerAvatar>();
                    avatar.SliceWeapon = hero.primaryWeapon;
                    avatar.SliceShield = hero.offhandShield;
                    avatar.SliceBow = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_HollowBow.asset");
                    game.EnemyView = View("Axeman", AssetDatabase.LoadAssetAtPath<GameObject>(
                        "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_SkeletonAxeman.prefab"));
                    var camera = new GameObject("Player camera") { tag = "MainCamera" };
                    game.Camera = camera.AddComponent<Camera>();
                    game.Camera.nearClipPlane = .05f;
                    camera.AddComponent<AudioListener>();
                    camera.AddComponent<WorldAudio>();
                    camera.transform.SetPositionAndRotation(new Vector3(0, 5, -6), Quaternion.Euler(32, 0, 0));
                    var key = new GameObject("Vault light").AddComponent<Light>();
                    key.type = LightType.Directional;
                    key.color = new Color(1f, .9f, .74f);
                    key.intensity = 1.5f;
                    key.shadows = LightShadows.Soft;
                    key.transform.rotation = Quaternion.Euler(48, -32, 0);
                    var stone = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Lobby_StoneFloor.mat");
                    var wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Generated/WallRelief/WallRelief_DressedBasalt.mat");
                    var shell = new GameObject("Practice hall");
                    foreach (var box in boxes)
                    {
                        if (box.Door) continue;
                        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        go.name = box.Size.y < .8f ? "Tread" : "Masonry";
                        go.transform.SetParent(shell.transform);
                        go.transform.localScale = box.Size;
                        go.transform.SetPositionAndRotation(box.Center, box.Rotation);
                        go.GetComponent<Renderer>().sharedMaterial = box.Size.y < .8f ? stone : wall;
                        // The legacy gate uses this exact geometry as a PhysX reference only.
                        go.GetComponent<BoxCollider>().enabled = false;
                    }
                });
        }

        private static GameObject View(string label, GameObject model)
        {
            var root = new GameObject(label + " · view");
            root.SetActive(false);
            root.AddComponent<PlayerAvatar>();
            var child = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            child.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var collider in child.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            return root;
        }

        private static uint Id(Object obj) => obj == null ? 0u : AssetIdentity.Number(AssetIdentity.Key(obj));

        private static GameObject Actor(CharacterClassData hero, EnemyData mob)
        {
            bool enemy = mob != null;
            string name = enemy ? "SliceAxeman" : "SliceWarrior";
            string path = Root + name + ".prefab";
            if (File.Exists(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var go = new GameObject(name);
            try
            {
                var ghost = go.AddComponent<GhostAuthoringComponent>();
                ghost.HasOwner = ghost.SupportAutoCommandTarget = ghost.TrackInterpolationDelay = !enemy;
                ghost.DefaultGhostMode = enemy ? GhostMode.Interpolated : GhostMode.OwnerPredicted;
                ghost.SupportedGhostModes = enemy ? GhostModeMask.Interpolated : GhostModeMask.All;
                var actor = go.AddComponent<SliceActorAuthoring>();
                actor.Enemy = enemy;
                actor.ClassId = Id(enemy ? (Object)mob : hero);
                actor.Weapon = Id(enemy ? mob.attackWeapon : hero.primaryWeapon);
                if (!enemy)
                {
                    var strike = hero.primaryWeapon.swingPatterns[0].Timing;
                    actor.Windup = strike.Windup;
                    actor.Cycle = strike.Total;
                }
                actor.Skills = enemy ? Array.Empty<uint>() : hero.activeSkills.Select(x => Id(x)).ToArray();
                actor.Walk = enemy ? mob.patrolSpeed : hero.moveSpeed;
                actor.Sprint = enemy ? mob.chaseSpeed : hero.sprintSpeed;
                actor.Crouch = actor.Walk * MovementModifierRules.Crouch;
                actor.Jump = hero.jumpHeight;
                actor.Standing = hero.standHeight;
                actor.Low = hero.crouchHeight;
                actor.Hp = enemy ? mob.maxHealth : hero.maxHealth;
                return PrefabUtility.SaveAsPrefabAsset(go, path);
            }
            finally { Object.DestroyImmediate(go); }
        }

        // Lanes run from z=-2 towards positive z. All floor segments share a world origin.
        private static Box[] Geometry()
        {
            var boxes = new List<Box>();
            void Add(float x, float y, float z, float w, float h, float d, float pitch = 0, bool door = false) =>
                boxes.Add(new Box { Center = new Vector3(x,y,z), Size = new Vector3(w,h,d),
                    Rotation = Quaternion.Euler(pitch,0,0), Door = door });
            Add(0,-.25f,1,28,.5f,18);
            Add(-14,2,1,.4f,4,18);
            Add(14,2,1,.4f,4,18);
            Add(0,2,10,28,4,.4f);
            Add(0,2,-8,28,4,.4f);
            for (int i = 0; i < 4; i++) Add(-9,.07f*(i+1),.35f+.7f*i,2,.14f*(i+1),.7f);
            Add(-9,.28f,4.8f,2,.56f,4);
            Add(-6,.28f,2,2,.24f,4.08f,-11.31f);
            Add(-6,.4f,5.5f,2,.8f,3);
            Add(5,1.5f,1,.35f,3,7);
            Add(8.35f,1.5f,0,2,3,.4f);
            Add(11.65f,1.5f,0,2,3,.4f);
            Add(10,2.7f,0,1.3f,.6f,.4f);
            Add(10,1.2f,0,1.3f,2.4f,.12f,door:true);
            return boxes.ToArray();
        }

        private static void WriteScene(string path, Action populate)
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                if (SceneManager.GetActiveScene() != scene && !SceneManager.SetActiveScene(scene))
                    throw new InvalidOperationException(path);
                populate();
                if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException(path);
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
