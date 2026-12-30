using Emberdelve.Level;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    public static class CryptRaidLighting
    {
        // Shared by the editor's architecture bake and the raid's guide lights.
        // Zero normal means a foot on a rail, otherwise the anchor is the face of the masonry.
        public readonly struct Fixture
        {
            public readonly Vector3 anchor, normal;
            public readonly float power, reach;
            public bool Wall => normal != Vector3.zero;
            public Vector3 Wick => anchor + (Wall ? normal * .32f : Vector3.up * .136f);

            public Fixture(float x, float y, float z, float power, float reach, Vector3 normal = default)
            {
                anchor = new Vector3(x, y, z);
                this.normal = normal;
                this.power = power;
                this.reach = reach;
            }
        }

        public static System.Collections.Generic.IEnumerable<Fixture> Fixtures(string module)
        {
            switch (module)
            {
                case "Library":
                    // The stone end post, north gallery rail and solid cheek below the coping.
                    yield return new Fixture(5.4f, 5.434f, .48f, 2.15f, 3.9f);
                    yield return new Fixture(0, 6.07f, 7.14f, 2.65f, 4.25f);
                    yield return new Fixture(5.354f, 2.12f, -2.57f, 2.2f, 3.85f, Vector3.left);
                    break;
                case "Pyramid":
                    yield return new Fixture(-10.8f, 1.94f, 4.8f, 3.15f, 4.6f, Vector3.forward);
                    break;
                case "Urns":
                    yield return new Fixture(15.5f, 3.93f, -11.45f, 2.35f, 3.6f, Vector3.left);
                    yield return new Fixture(13.45f, 4.6f, 2.86f, 1.55f, 3.35f);
                    break;
                case "Torture":
                    yield return new Fixture(-6.65f, 5.005f, -7.16f, 2.25f, 3.9f);
                    break;
            }
        }

        public static void PrepareRoom(MiniMapModuleData room) => PrepareRoom(room.transform,room.moduleId);

        public static void PrepareRoom(Transform root, string moduleId)
        {
            Transform lights = root.Find("Lights"), fires = root.Find("Fire");
            if (lights != null && fires != null)
            {
                // Raid prefabs bake the emitters separately. Several nearby flames can share a
                // merged lamp. Parent only their anchors and preserve the lamp's network path.
                var sources = lights.GetComponentsInChildren<Light>(true);
                for (int i = fires.childCount - 1; i >= 0; --i)
                {
                    Transform fire = fires.GetChild(i);
                    Light best = null;
                    float distance = float.PositiveInfinity;
                    foreach (Light source in sources)
                    {
                        float d = (source.transform.position - fire.position).sqrMagnitude;
                        if (d >= distance) continue;
                        best = source;
                        distance = d;
                    }
                    if (best != null) fire.SetParent(best.transform, true);
                }
                foreach (Light source in sources)
                {
                    // Reserve detail in the brightest fire pools. Leave the cooler shafts alone.
                    var flicker = source.GetComponent<Emberdelve.Feedback.TorchFlicker>();
                    if (flicker != null && source.intensity > 7f)
                        flicker.SetSourceIntensity(7f + (source.intensity - 7f) * .32f);
                }
            }
            // Each carved sarcophagus carries eight small flames in its shared mesh.
            // Their reflected light is decorative like the gallery lanterns.
            Transform props = root.Find("Props");
            if (props != null)
                foreach (Transform prop in props)
                {
                    if (!prop.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null ||
                        filter.sharedMesh.subMeshCount <= 4 || !filter.sharedMesh.name.StartsWith("Sarcophagus_", System.StringComparison.Ordinal)) continue;
                    Vector3 centre = filter.sharedMesh.GetSubMesh(4).bounds.center;
                    Fill(prop, "Votive reflection", prop.TransformPoint(centre + Vector3.up * .16f),
                        new Color(1f, .63f, .30f), .48f, 2.45f);
                }
            GuideLights(root,moduleId);
        }

        // The ECS view owns a render-only transform with the same local coordinates.
        public static void GuideLights(Transform room, string moduleId)
        {
            MarkStairs(room,moduleId);
            foreach (var fixture in Fixtures(moduleId))
            {
                // Keep the emitter above the oil and clear of the reflector's backplate.
                Vector3 p = fixture.Wick + Vector3.up * .12f + fixture.normal * .12f;
                Fill(room, fixture.Wall ? "Votive bowl" : "Gallery lantern",
                    room.TransformPoint(p), new Color(1f, .63f, .30f), fixture.power, fixture.reach);
            }
        }

        public static void MarkOpening(Transform parent, PlannedSocket socket) =>
            MarkOpening(parent, socket.position, socket.intoA);

        public static void MarkOpening(Transform parent, Vector3 position, Vector3 inward)
        {
            foreach (int side in new[] { -1, 1 })
                Fill(parent, "Arch bounce", position + side * inward * 1.65f + Vector3.up * 1.85f,
                    new Color(1f, .65f, .38f), 1.15f, 4.4f);
        }

        internal static void Fill(Transform parent, string name, Vector3 position, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<CryptGuideLight>();
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        static void MarkStairs(Transform room, string moduleId)
        {
            // Local foot and landing positions from the ten authored room plans, before rotation.
            void Step(float x, float y, float z, float power=1.45f)
            {
                Fill(room, "Landing bounce", room.TransformPoint(x, y + 1.55f, z),
                    new Color(.64f, .77f, 1f), power, 4.8f);
            }
            switch (moduleId)
            {
                case "Library": Step(5.5f,0,-6.57f,2.7f); Step(6.65f,5,.06f,4.2f); Step(10.8f,0,-8.65f,2.4f); break;
                case "Chapel": Step(-7,0,-6.15f); Step(-6.93f,2,-10.83f,3.3f); Step(-11.8f,4,-10.4f,2.7f); break;
                case "Prison": Step(-3.6f,0,-9); Step(2.4f,4.5f,-9); break;
                case "PitHall": Step(1.7f,0,5); Step(-4.6f,-4.2f,5); Step(3,0,-13.8f); Step(3.64f,4,-8.4f,3.35f); break;
                case "Torture": Step(-7.3f,0,-1); Step(-12.4f,4,-1); Step(-3.2f,0,-13.8f); break;
                case "Urns": Step(14.3f,0,-13.6f); Step(14.3f,3.6f,-8.5f); break;
                case "Pyramid": Step(-.65f,.4f,7.1f,2.75f); Step(0,3.5f,2); Step(7.8f,0,0); Step(-7.8f,0,0); break;
                case "Corridors": Step(-7.5f,0,-7.5f); Step(7.5f,0,7.5f); break;
                case "Vault":
                    Step(0,0,-7); Step(0,-.6f,-4);
                    // The divider blocks the lower torch at the turn of the stair.
                    Fill(room, "Stair return", room.TransformPoint(14.25f,4.38f,10.18f),
                        new Color(.93f,.73f,.52f), 1.92f, 3.85f);
                    break;
                case "Cemetery": Step(4.5f,0,5.6f); Step(-4.5f,0,-5.6f); Step(3.6f,0,14); Step(-2,4.2f,14); break;
            }
        }
    }
}
