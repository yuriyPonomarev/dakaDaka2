using System.Reflection;
using DakaDaka.CryptDemo;
using Emberdelve.Core;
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
