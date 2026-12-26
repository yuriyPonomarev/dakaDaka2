using System.Reflection;
using DakaDaka.CryptDemo;
using Emberdelve.Core;
using Emberdelve.Interaction;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.Level.Tests
{
    /// <summary>Three rooms in a row, west to east: an archway joins the first two, brickwork parts the last two.</summary>
    public sealed class CryptRoomSightTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject _root;
        private CryptRoomSight _sight;
        private Camera _camera;
        private MiniMapModuleData[] _rooms;

        [SetUp]
        public void Build()
        {
            _root = new GameObject("Sight test");
            var plan = new MiniMapPlan { width = 3, height = 1, cellModule = new int[3], cellTurns = new int[3] };
            plan.sockets.Add(new PlannedSocket { position = new Vector3(16f, 0f, 8f), intoA = Vector3.left, cellA = 0, cellB = 1, fill = SocketFill.Open });
            plan.sockets.Add(new PlannedSocket { position = new Vector3(48f, 0f, 8f), intoA = Vector3.left, cellA = 1, cellB = 2, fill = SocketFill.Wall });
            _rooms = new MiniMapModuleData[3];
            for (int i = 0; i < 3; i++)
            {
                var room = new GameObject("Room " + i);
                room.transform.SetParent(_root.transform, false);
                room.transform.position = plan.CellCentre(i);
                _rooms[i] = room.AddComponent<MiniMapModuleData>();
                _rooms[i].wallHeight = 8f;
            }
            _camera = new GameObject("Eye").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform, false);
            _camera.fieldOfView = 68f;
            _camera.aspect = 16f / 9f;
            _camera.cullingMask = LayerMask.GetMask(GameConfig.LevelLayerName);
            _sight = _root.AddComponent<CryptRoomSight>();
            typeof(CryptRoomSight).GetMethod("Bind", Hidden).Invoke(_sight, new object[] { plan, _rooms, null });
        }

        [TearDown]
        public void Clear()
        {
            CryptRoomSight.Enabled = true;
            Object.DestroyImmediate(_root);
        }

        [Test]
        public void OnlyWhatTheArchwayShowsOfTheNextRoomIsDrawn()
        {
            Renderer own = Block(0, new Vector3(-12f, 1f, -12f)), inLine = Block(1, new Vector3(24f, 1f, 8f)),
                aside = Block(1, new Vector3(24f, 1f, -12f)), walled = Block(2, new Vector3(64f, 1f, 8f));
            Look(new Vector3(4f, 1.6f, 8f), Vector3.right);
            Assert.True(Drawn(own));
            Assert.True(Drawn(inLine));
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, aside.shadowCastingMode, "a thing beside the view may still throw a shadow into it");
            Assert.True(walled.forceRenderingOff, "no doorway leads to the last room");

            Look(new Vector3(4f, 1.6f, 8f), Vector3.left);
            Assert.True(Drawn(own));
            Assert.True(inLine.forceRenderingOff, "the archway is behind the camera");
            Assert.True(aside.forceRenderingOff);
            Assert.AreEqual(ShadowCastingMode.On, aside.shadowCastingMode);

            Look(new Vector3(15.8f, 1.6f, 8f), Vector3.back);
            Assert.True(Drawn(inLine) && Drawn(aside), "in the archway the camera stands in both rooms");

            Look(new Vector3(60f, 1.6f, 8f), Vector3.left);
            Assert.True(Drawn(walled));
            Assert.True(own.forceRenderingOff && inLine.forceRenderingOff);
        }

        [Test]
        public void MasonryKeepsItsShadowAndACameraOutsideSeesEverything()
        {
            RenderSettings.sun = new GameObject("Moon").AddComponent<Light>();
            RenderSettings.sun.transform.SetParent(_root.transform, false);
            RenderSettings.sun.type = LightType.Directional;
            RenderSettings.sun.shadows = LightShadows.Soft;
            RenderSettings.sun.transform.rotation = Quaternion.LookRotation(new Vector3(-1f, -1f, 0f));
            Renderer wall = Block(1, new Vector3(17f, 4f, 0f)), prop = Block(1, new Vector3(20f, 1f, -8f)), mist = Block(1, new Vector3(20f, 1f, -9f));
            wall.transform.localScale = new Vector3(1f, 10f, 30f);
            mist.shadowCastingMode = ShadowCastingMode.Off;
            Look(new Vector3(4f, 1.6f, 8f), Vector3.left);
            Assert.False(wall.forceRenderingOff);
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, wall.shadowCastingMode, "the moon would shine through the missing wall");
            Assert.True(prop.forceRenderingOff && mist.forceRenderingOff);

            Look(new Vector3(4f, 40f, 8f), Vector3.down);
            Assert.True(Drawn(wall) && Drawn(prop));
            Assert.False(mist.forceRenderingOff);
            Assert.AreEqual(ShadowCastingMode.Off, mist.shadowCastingMode);

            Look(new Vector3(4f, 1.6f, 8f), Vector3.left);
            Assert.True(prop.forceRenderingOff);
            CryptRoomSight.Enabled = false;
            Look(new Vector3(4f, 1.6f, 8f), Vector3.left);
            Assert.True(Drawn(wall) && Drawn(prop));
        }

        [Test]
        public void MasonryKeepsTheLampsBehindItOutOfTheNextRoom()
        {
            Light lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(_rooms[2].transform, false);
            lamp.transform.position = new Vector3(52f, 3f, 0f);
            lamp.type = LightType.Point;
            lamp.shadows = LightShadows.Soft;
            lamp.range = 10f;
            Renderer near = Block(2, new Vector3(49f, 4f, 0f)), far = Block(0, new Vector3(-15f, 4f, 0f)), prop = Block(2, new Vector3(50f, 1f, 0f));
            near.transform.localScale = far.transform.localScale = new Vector3(1f, 10f, 30f);
            Look(new Vector3(32f, 1.6f, 0f), Vector3.right);
            Assert.False(near.forceRenderingOff);
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, near.shadowCastingMode, "the lamp behind it would light this room");
            Assert.True(prop.forceRenderingOff, "the wall already stops the light that would throw its shadow here");
            Assert.True(far.forceRenderingOff, "no lamp of its own reaches out of the first room");
        }

        [Test]
        public void ASkinThatStopsLightFromBothSidesIsNotTurnedIntoAOneSidedShadow()
        {
            Renderer skin = Block(1, new Vector3(24f, 1f, -12f));
            skin.shadowCastingMode = ShadowCastingMode.TwoSided;
            Look(new Vector3(4f, 1.6f, 8f), Vector3.right);
            Assert.False(skin.forceRenderingOff);
            Assert.AreEqual(ShadowCastingMode.TwoSided, skin.shadowCastingMode);
            Look(new Vector3(4f, 1.6f, 8f), Vector3.left);
            Assert.True(skin.forceRenderingOff);
        }

        /// <summary>The model stands beside the chest's own cubes, so the search under the chest missed it.</summary>
        [Test]
        public void AChestBehindTheWallIsNotDrawnAndItsLiningWaitsForTheLid()
        {
            var chest = new GameObject("Chest").AddComponent<ChestInteractable>();
            chest.transform.SetParent(_root.transform, false);
            chest.transform.position = new Vector3(64f, 0f, 8f);
            var model = new GameObject("Chest_Visual").AddComponent<ChestVisualDriver>();
            model.transform.SetParent(_root.transform, false);
            model.transform.position = chest.transform.position;
            Renderer box = Block(2, new Vector3(64f, .3f, 8f)), lid = Block(2, new Vector3(64f, .8f, 8f)), lining = Block(2, new Vector3(64f, .4f, 8f));
            lining.name = "Inside_Floor";
            foreach (Renderer part in new[] { box, lid, lining }) part.transform.SetParent(model.transform, true);
            model.Configure(chest, lid.transform, 1f, 60f);
            Assert.True(box.enabled && lid.enabled);
            Assert.False(lining.enabled, "nobody can see the boards under a closed lid");

            Look(new Vector3(4f, 1.6f, 8f), Vector3.right);
            Assert.True(box.forceRenderingOff && lid.forceRenderingOff, "a chest two rooms away is drawn");
            Look(new Vector3(56f, 1.6f, 8f), Vector3.right);
            Assert.True(Drawn(box) && Drawn(lid));

            model.PreviewOpen();
            typeof(ChestVisualDriver).GetMethod("Update", Hidden).Invoke(model, null);
            Assert.True(lining.enabled, "the open chest has no inside");
        }

        [Test]
        public void EveryLampWhoseLightTouchesThePictureShines()
        {
            Budget();
            var own = new Light[5];
            for (int i = 0; i < own.Length; i++) own[i] = Lamp(1, new Vector3(18f, 2f, -12f + i * 5f), 6f);
            Light nextRoom = Lamp(0, new Vector3(4f, 2f, 8f), 6f), walled = Lamp(2, new Vector3(49.5f, 2f, 0f), 6f),
                walledInLine = Lamp(2, new Vector3(49.5f, 2f, 8f), 6f),
                walledAside = Lamp(2, new Vector3(49.5f, 2f, -12f), 6f), farWalled = Lamp(2, new Vector3(76f, 2f, 0f), 6f);

            Look(new Vector3(46.5f, 1.6f, 0f), Vector3.left);
            foreach (Light lamp in own) Assert.True(lamp.enabled, "a lamp at the far end of the camera's room is out");
            Assert.True(nextRoom.enabled, "its room is seen through the archway");
            Assert.False(farWalled.enabled);

            Look(new Vector3(46.5f, 1.6f, 0f), Vector3.right);
            foreach (Light lamp in own) Assert.True(lamp.enabled, "the camera only turned round");
            Assert.True(walled.enabled, "it shines in through the wall");
            Assert.False(nextRoom.enabled || farWalled.enabled);

            Look(new Vector3(4f, 1.6f, 8f), Vector3.right);
            Assert.True(walledInLine.enabled, "through the wall it lights the room seen through the archway");
            Assert.False(walledAside.enabled || farWalled.enabled, "their light falls beside what the archway shows");
        }

        /// <summary>The owner, 23 Dec 2026: the player must never see a light that is off, or one that switches on.</summary>
        [Test]
        public void NoLampSwitchesInFrontOfTheCameraOnTheWayIntoTheNextRoom()
        {
            Budget();
            var lamps = new System.Collections.Generic.List<Light>();
            for (int i = 0; i < 45; i++)
            {
                lamps.Add(Lamp(0, new Vector3(-14f + i % 9 * 3.5f, 2f, -14f + i / 9 * 7f), 9f));
                lamps.Add(Lamp(1, new Vector3(18f + i % 9 * 3.5f, 2f, -14f + i / 9 * 7f), 9f));
                lamps.Add(Lamp(2, new Vector3(50f + i % 9 * 3.5f, 2f, -14f + i / 9 * 7f), 9f));
            }
            int switched = 0;
            for (float x = 0f; x < 40f; x += .25f)
            {
                Vector3 eye = new Vector3(x, 1.6f, 8f);
                Look(eye, Vector3.right);
                foreach (Light lamp in lamps)
                {
                    if (!lamp.enabled) { switched++; lamp.name = "Out"; }
                    else if (lamp.name == "Out") lamp.name = "Lamp";
                    if (lamp.enabled) continue;
                    // whatever this lamp could light, seen from here: the middle of its light and points round it
                    for (int k = 0; k < 64; k++)
                    {
                        Vector3 lit = lamp.transform.position + Quaternion.Euler(k % 8 * 45f, k / 8 * 45f, 0f) * Vector3.forward * (k % 4 * 3f);
                        Assert.False(Visible(eye, lit), "a lamp at " + lamp.transform.position + " is out, seen from " + eye);
                    }
                }
            }
            Assert.Greater(switched, 0, "the last room's far lamps never touch the picture");
        }

        [Test]
        public void TheLampsOfTheNextFloorBurnInItsFirstPicture()
        {
            Budget();
            Light below = Lamp(0, new Vector3(505f, 2f, 0f), 9f);
            Look(new Vector3(4f, 1.6f, 8f), Vector3.right);
            Assert.False(below.enabled);
            Look(new Vector3(500f, 1.6f, 0f), Vector3.right);
            Assert.True(below.enabled, "the player arrived on a dark floor");
        }

        [Test]
        public void OnTheLowerFloorsAllLampsShineAndTheNearestThrowShadows()
        {
            var budget = _root.AddComponent<CryptLightBudget>();
            var lamps = new Light[40];
            for (int i = 0; i < lamps.Length; i++)
            {
                lamps[i] = new GameObject("Lamp").AddComponent<Light>();
                lamps[i].transform.SetParent(_root.transform, false);
                lamps[i].transform.position = new Vector3(200f + i * 2f, 2f, 0f);
                lamps[i].type = LightType.Point;
                lamps[i].shadows = LightShadows.Soft;
            }
            Light crypt = Lamp(0, new Vector3(0f, 2f, 0f), 6f);
            crypt.shadows = LightShadows.Soft;

            for (int turn = 0; turn < 2; turn++)
            {
                budget.Refresh(new Vector3(turn == 0 ? 199f : 279f, 1.6f, 0f));
                for (int i = 0; i < lamps.Length; i++)
                {
                    Assert.True(lamps[i].enabled);
                    int away = turn == 0 ? i : lamps.Length - 1 - i;
                    Assert.AreEqual(away < budget.shadowed ? LightShadows.Soft : LightShadows.None, lamps[i].shadows, "lamp " + i);
                }
                Assert.AreEqual(LightShadows.Soft, crypt.shadows, "the crypt's few keep theirs");
            }

            budget.around = 1;
            budget.Refresh(new Vector3(199f, 1.6f, 0f));
            Assert.True(lamps[0].enabled);
            Assert.False(lamps[1].enabled);
        }

        [Test]
        public void TheLampsCountOnAsManyPlacesAsThePipelineHas()
        {
            System.Type options = System.Type.GetType("UnityEngine.Rendering.Universal.ShaderOptions, Unity.RenderPipelines.Universal.Config.Runtime", true);
            Assert.AreEqual(options.GetField("k_MaxVisibleLightCountDesktop").GetValue(null), CryptLightBudget.Drawn);
        }

        private CryptLightBudget Budget()
        {
            var budget = _root.AddComponent<CryptLightBudget>();
            typeof(CryptRoomSight).GetField("_lamps", Hidden).SetValue(_sight, budget);
            _camera.tag = "MainCamera";
            return budget;
        }

        /// <summary>In the picture, and no wall of the three rooms between: only the archway leads through one.</summary>
        private bool Visible(Vector3 eye, Vector3 point)
        {
            Vector3 view = _camera.WorldToViewportPoint(point);
            if (view.z <= 0f || view.x < 0f || view.x > 1f || view.y < 0f || view.y > 1f) return false;
            if (Mathf.Abs(point.z) > 16f || point.y < 0f || point.y > 8f || point.x > 48f && eye.x < 48f) return false;
            if (point.x < 16f == eye.x < 16f) return true;
            Vector3 through = Vector3.Lerp(eye, point, (16f - eye.x) / (point.x - eye.x));
            return Mathf.Abs(through.z - 8f) < 1f && through.y < 2.7f;
        }

        private Light Lamp(int room, Vector3 at, float range)
        {
            Light lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(_rooms[room].transform, false);
            lamp.transform.position = at;
            lamp.type = LightType.Point;
            lamp.range = range;
            return lamp;
        }

        private static bool Drawn(Renderer renderer) => !renderer.forceRenderingOff && renderer.shadowCastingMode == ShadowCastingMode.On;

        private Renderer Block(int room, Vector3 at)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.transform.SetParent(_rooms[room].transform, false);
            block.transform.position = at;
            return block.GetComponent<Renderer>();
        }

        private void Look(Vector3 from, Vector3 along)
        {
            _camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(along, along == Vector3.down ? Vector3.forward : Vector3.up));
            typeof(CryptRoomSight).GetMethod("Look", Hidden).Invoke(_sight, new object[] { default(ScriptableRenderContext), _camera });
        }
    }
}
