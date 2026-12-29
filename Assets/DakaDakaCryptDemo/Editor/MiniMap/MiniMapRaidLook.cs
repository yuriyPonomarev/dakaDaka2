using System.Collections.Generic;
using Emberdelve.EditorTools;
using Emberdelve.Feedback;
using UnityEditor;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // RAID LOOK of the crypt mini-map (owner, 2 Dec 2026: "move the architecture, monsters, sounds and VFX of the crypt
        // mini-map into ModularCrypts; the visual style of ModularCrypts must stay"). The same ten modules, the same plan,
        // colliders, posts and chests, dressed the way the raid's rooms are:
        //  - stone in the raid's triplanar World_Stone_Wall / _Floor / _Ceiling (by the palette a stone was picked from),
        //    flat faces (no chamfers, no masonry blocks: the textures carry the coursing);
        //  - props in painted atlases or a tiled grain over the vertex dyes, candle flames glowing;
        //  - every lamp a URP point light in the raid's fire palette (DungeonLightPalette) with TorchFlicker; a few
        //    braziers per module cast the raid's small wall-occluded shadows;
        //  - brazier and torch fires are the raid's particle flames (DungeonFireVfx) instead of faceted tongues;
        //  - fog banks tinted to the raid's fog; the scene's fog, ambient and post volume are the raid's.
        // Output: CryptMiniMap_RaidLook.unity with its own prefabs (MiniMapModules_Raid) and generated asset.
        // ===================================================================================================================
        private static bool miniRaidLook;
        private const int RaidSlots = 5, RaidWall = 0, RaidFloor = 1, RaidCeiling = 2, RaidPropSlot = 3, RaidFlameSlot = 4;
        /// <summary>Flames at least this tall (torches, braziers, fire pits) become the raid's particle fire; candles stay.</summary>
        private const float RaidFlameMin = 0.25f;
        /// <summary>Braziers per module that cast shadows (the raid keeps a few shadowed lights per room).</summary>
        private const int RaidShadowedPerModule = 2;
        public const string MiniRaidScenePath = Root + "/CryptMiniMap_RaidLook.unity";

        private struct RaidFlameSpot { public Vector3 p; public float h; public bool cold; }
        private static readonly List<RaidFlameSpot> raidFlames = new List<RaidFlameSpot>();
        private static Material[] raidArchMats;
        /// <summary>Set by KitLight around m.Lamp: the fitting's light kind in the raid's palette (-1: by tint).</summary>
        private static int raidLampKind = -1;

        [MenuItem("DakaDaka/Crypt Demo/Build Mini Map (Raid Look)")]
        public static void BuildMiniMapRaidMenu() { Debug.Log(BuildMiniMapRaidLook(false)); }

        public static string BuildMiniMapRaidLook(bool keepOpen, int previewSeed = 1)
        {
            miniScenePath = MiniRaidScenePath;
            miniGeneratedPath = Root + "/CryptMiniMap_RaidLook_Generated.asset";
            miniModulesFolder = Root + "/MiniMapModules_Raid";
            miniRaidLook = true;
            mStoneLookOff = true;
            float wg = MiniWarmGain, wr = MiniWarmReach, cg = MiniCoolGain, hg = MiniHighGain, hr = MiniHighReach;
            MiniWarmGain = 1f; MiniWarmReach = 1f; MiniCoolGain = 1f; MiniHighGain = 1f; MiniHighReach = 1f;
            try { return BuildMiniMapAt(keepOpen, previewSeed, false); }
            finally
            {
                miniScenePath = MiniScenePath; miniGeneratedPath = MiniGeneratedPath; miniModulesFolder = MiniModulesFolder;
                miniRaidLook = false;
                mStoneLookOff = false;
                MiniWarmGain = wg; MiniWarmReach = wr; MiniCoolGain = cg; MiniHighGain = hg; MiniHighReach = hr;
                raidArchMats = null;
                raidFlames.Clear();
            }
        }

        // ------------------------------------------------------------------ materials

        /// <summary>Material slot of a triangle in the raid look: stone by the palette it was picked from, else props.</summary>
        private static int RaidSlot(Color32 col)
        {
            int kind = Mathf.RoundToInt(col.a / 25.5f);
            if (kind == 4) return RaidFlameSlot;
            if (kind != 0) return RaidPropSlot;
            if (lastPickPal != null && col.r == lastPickColor.r && col.g == lastPickColor.g && col.b == lastPickColor.b)
            {
                if (!MIsStonePalette(lastPickPal)) return RaidPropSlot;
                return ReferenceEquals(lastPickPal, Floor) ? RaidFloor : ReferenceEquals(lastPickPal, Web) ? RaidCeiling : RaidWall;
            }
            return RaidSlotOfColour(col);
        }

        /// <summary>
        /// Stone faces by their facing (owner, 2 Dec 2026: stairs and the like should not look flat): a wall stone's face
        /// looking up (stair treads, ledges, plinth tops) is paved like the floor; one looking down is the ceiling's rock.
        /// </summary>
        private static int RaidSlotFacing(int slot, Vector3 n)
        {
            if (slot == RaidWall && n.y > 0.7f) return RaidFloor;
            if (slot == RaidWall && n.y < -0.7f) return RaidCeiling;
            return slot;
        }

        /// <summary>A colour with no palette behind it: grey, mid-dark stone tones are stone, everything else a prop.</summary>
        private static int RaidSlotOfColour(Color32 col)
        {
            int kind = Mathf.RoundToInt(col.a / 25.5f);
            if (kind == 4) return RaidFlameSlot;
            if (kind != 0) return RaidPropSlot;
            int hi = Mathf.Max(col.r, Mathf.Max(col.g, col.b)), lo = Mathf.Min(col.r, Mathf.Min(col.g, col.b));
            return hi - lo <= 26 && hi >= 40 && hi <= 165 ? RaidWall : RaidPropSlot;
        }

        private static Material RaidVertexMaterial(string name, Texture atlas, bool flame = false)
        {
            var shader = Shader.Find("Emberdelve/Dungeon Vertex Colour");
            var m = new Material(shader) { name = name };
            if (atlas != null) m.SetTexture("_Standard", atlas);
            if (!flame)
            {
                m.SetTexture("_CraftGrain", AssetDatabase.LoadAssetAtPath<Texture>(Root + "/CryptGrain.png"));
                m.SetFloat("_CraftStrength", 1f);
                m.SetTexture("_Furnishings", AssetDatabase.LoadAssetAtPath<Texture>(Root + "/CryptFurnishings.png"));
                m.SetTexture("_CutStone", AssetDatabase.LoadAssetAtPath<Texture>(Root + "/CryptCutStone.png"));
                m.SetTexture("_Inscriptions", AssetDatabase.LoadAssetAtPath<Texture>(Root + "/CryptInscriptions.png"));
                m.SetTexture("_Bone", AssetDatabase.LoadAssetAtPath<Texture>(Root + "/CryptBone.png"));
                m.SetTexture("_Relics", AssetDatabase.LoadAssetAtPath<Texture>(Root + "/CryptRelics.png"));
                m.SetTexture("_Candlework", AssetDatabase.LoadAssetAtPath<Texture>(Root + "/CryptCandlework.png"));
            }
            if (flame)
            {
                m.SetFloat("_Flame", 1f);
                // Only small flames remain in the mesh. BendFlame displaces in metres
                // and KitCandleG authors a 5 cm tongue. Larger fires use particles.
                m.SetFloat("_FlameScale", .05f);
            }
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");   // no sky glints on chamfers in the raid scene
            return m;
        }

        /// <summary>The architecture's five materials: the raid's stone, then props and flames (added to the container).</summary>
        private static string RaidArchMaterials(Object container)
        {
            const string surfaces = "Assets/Emberdelve/Art/Generated/DungeonSurfaces/";
            var wall = AssetDatabase.LoadAssetAtPath<Material>(surfaces + "World_Stone_Wall.mat");
            var floor = AssetDatabase.LoadAssetAtPath<Material>(surfaces + "World_Stone_Floor.mat");
            var ceiling = AssetDatabase.LoadAssetAtPath<Material>(surfaces + "World_Stone_Ceiling.mat");
            if (wall == null || floor == null || ceiling == null) return "The raid's World_Stone materials are missing.";
            // the raid's textures with relief (owner, 2 Dec 2026: walls, floors, ceilings and stairs not so flat)
            wall = RaidRelief(wall, "CryptMiniMap_Raid_Wall", 0.045f, container);
            floor = RaidRelief(floor, "CryptMiniMap_Raid_Floor", 0.035f, container);
            ceiling = RaidRelief(ceiling, "CryptMiniMap_Raid_Ceiling", 0.05f, container);
            if (wall == null) return "The relief stone shader (Emberdelve/Dungeon World Stone Relief) is missing.";
            var flame = RaidVertexMaterial("CryptMiniMap_Raid_Flame", null, true);
            AssetDatabase.AddObjectToAsset(flame, container);
            raidArchMats = new[] { wall, floor, ceiling, stoneMat, flame };
            RaidAirMaterials(container);
            return null;
        }

        /// <summary>A copy of a raid stone material on the relief shader: deeper joints, darker joints, stronger normals.</summary>
        private static Material RaidRelief(Material source, string name, float depth, Object container)
        {
            var shader = Shader.Find("Emberdelve/Dungeon World Stone Relief");
            if (shader == null) return null;
            var m = new Material(source) { name = name, shader = shader };
            m.SetFloat("_ParallaxDepth", depth);
            m.SetFloat("_CavityDarken", 0.5f);
            m.SetFloat("_BumpScale", Mathf.Max(1.8f, source.GetFloat("_BumpScale") * 1.4f));
            m.SetFloat("_OcclusionStrength", 1f);
            // the raid scene reflects a blue sky: on these floors the risers between slabs lit up as blue strips (2 Dec)
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            AssetDatabase.AddObjectToAsset(m, container);
            return m;
        }

        /// <summary>Raid look on one renderer: builder meshes get the five slots, everything casts the raid's shadows.</summary>
        private static void RaidRenderer(MeshRenderer mr)
        {
            var mf = mr.GetComponent<MeshFilter>();
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            if (mesh != null && mesh.subMeshCount == RaidSlots && raidArchMats != null)
            {
                var mats = (Material[])raidArchMats.Clone();
                if (mr.sharedMaterial == castMat) mats[RaidPropSlot] = castMat;
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
            }
            else mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
        }

        // ------------------------------------------------------------------ fire and light

        /// <summary>Called by KitFlame in the raid look: a flame tall enough for the raid's particle fire.</summary>
        private static bool RaidTakesFlame(Vector3 b, float h, bool cold)
        {
            if (!miniRaidLook || mDry || h < RaidFlameMin) return false;
            raidFlames.Add(new RaidFlameSpot { p = b, h = h, cold = cold });
            return true;
        }

        /// <summary>Renderers, lamps and fires of a baked module in the raid look.</summary>
        private static void RaidModule(GameObject root, MiniModule m)
        {
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
                if (mr.GetComponent<ParticleSystem>() == null) RaidRenderer(mr);

            var lights = new GameObject("Lights").transform;
            lights.SetParent(root.transform, false);
            // the strongest braziers cast the raid's small wall-occluded shadows
            var fires = new List<int>();
            for (int i = 0; i < m.lamps.Count; i++) if (Peak(m.lamps[i].tint) >= 2.5f && !Cool(m.lamps[i].tint)) fires.Add(i);
            fires.Sort((a, b) => Peak(m.lamps[b].tint).CompareTo(Peak(m.lamps[a].tint)));
            var shadowed = new HashSet<int>();
            for (int i = 0; i < fires.Count && i < RaidShadowedPerModule; i++) shadowed.Add(fires[i]);
            for (int i = 0; i < m.lamps.Count; i++)
            {
                CryptLightingData.Lamp l = m.lamps[i];
                var go = new GameObject("Light_" + i);
                go.transform.SetParent(lights, false);
                go.transform.localPosition = l.position;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                if (Cool(l.tint))
                {
                    // moonlight through a broken roof or a window: the raid's cold fire colour, dim, no shadow
                    light.color = DungeonLightPalette.GhostFire;
                    light.intensity = 2.2f;
                    light.range = 9f;
                    light.shadows = LightShadows.None;
                    continue;
                }
                var flicker = go.AddComponent<TorchFlicker>();
                var so = new SerializedObject(flicker);
                so.FindProperty("lightSource").objectReferenceValue = light;
                so.ApplyModifiedPropertiesWithoutUndo();
                float peak = Peak(l.tint);
                int authored = i < m.lampKinds.Count ? m.lampKinds[i] : -1;
                DungeonLightPalette.Kind kind = authored >= 0 ? (DungeonLightPalette.Kind)authored
                    : peak >= 2.5f ? DungeonLightPalette.Kind.Brazier : peak >= 1.6f ? DungeonLightPalette.Kind.WallTorch : DungeonLightPalette.Kind.Candle;
                DungeonLightPalette.Configure(light, kind);
                // the mini-map's halls are larger and taller (walls 9-14 m) than the raid's rooms (8 m): the same
                // fittings burn brighter and reach further so the rooms come near the raid's levels
                light.intensity *= RaidLightGain * (m.lampGain.TryGetValue(i, out float own) ? own : 1f);
                light.range = Mathf.Min(14f, light.range * RaidReachGain);
                so = new SerializedObject(flicker);
                so.FindProperty("baseIntensity").floatValue = light.intensity;
                so.ApplyModifiedPropertiesWithoutUndo();
                // only the module's strongest braziers keep the raid's small shadows
                if (!shadowed.Contains(i)) light.shadows = LightShadows.None;
            }
            MergeRaidLights(lights, m.ownLamps);

            RaidShafts(root, m);

            var fireRoot = new GameObject("Fire").transform;
            fireRoot.SetParent(root.transform, false);
            for (int i = 0; i < raidFlames.Count; i++)
            {
                RaidFlameSpot f = raidFlames[i];
                var anchor = new GameObject("Fire_" + i).transform;
                anchor.SetParent(fireRoot, false);
                if (f.h >= 0.5f)
                {
                    // a brazier or fire pit: the raid brazier's flame (its own anchor sits 0.24 m above the coals)
                    float s = f.h / 0.75f;
                    anchor.localPosition = f.p + Vector3.up * (0.24f * s);
                    anchor.localScale = Vector3.one * s;
                    DungeonFireVfx.BrazierFlame(anchor, f.cold);
                }
                else
                {
                    anchor.localPosition = f.p;
                    anchor.localScale = Vector3.one * (f.h / 0.36f);
                    DungeonFireVfx.TorchFlame(anchor, Vector3.zero);
                }
            }
        }

        /// <summary>
        /// CryptRoomSight now budgets the visible rooms. Only co-located sources can share a lamp.
        /// Averaging across a wall left bright pools several metres from either torch.
        /// </summary>
        private const float SharedLampDistance = .05f;
        private const float RaidLightGain = 2.0f, RaidReachGain = 1.4f;

        private static void MergeRaidLights(Transform lights, HashSet<int> own)
        {
            var list = new List<Light>(lights.GetComponentsInChildren<Light>(true));
            list.RemoveAll(l => own.Contains(int.Parse(l.name.Substring("Light_".Length))));
            while (list.Count > 1)
            {
                int bi = -1, bj = -1;
                float best = SharedLampDistance * SharedLampDistance;
                for (int i = 0; i < list.Count; i++)
                    for (int j = i + 1; j < list.Count; j++)
                    {
                        bool coolI = list[i].GetComponent<TorchFlicker>() == null, coolJ = list[j].GetComponent<TorchFlicker>() == null;
                        if (coolI != coolJ) continue;
                        if (list[i].shadows != LightShadows.None && list[j].shadows != LightShadows.None) continue;
                        float d = (list[i].transform.localPosition - list[j].transform.localPosition).sqrMagnitude;
                        if (d < best) { best = d; bi = i; bj = j; }
                    }
                if (bi < 0) break;
                Light a = list[bi], b = list[bj];
                bool keepA = a.shadows != LightShadows.None || (b.shadows == LightShadows.None && a.intensity >= b.intensity);
                Light keep = keepA ? a : b, gone = keepA ? b : a;
                float wk = keep.intensity, wg = gone.intensity, dist = Mathf.Sqrt(best);
                if (keep.shadows == LightShadows.None)
                    keep.transform.localPosition = (keep.transform.localPosition * wk + gone.transform.localPosition * wg) / (wk + wg);
                keep.intensity = Mathf.Min(12f, wk + 0.5f * wg);
                keep.range = Mathf.Min(12f, Mathf.Max(keep.range, gone.range) + 0.35f * dist);
                var flicker = keep.GetComponent<TorchFlicker>();
                if (flicker != null)
                {
                    var so = new SerializedObject(flicker);
                    so.FindProperty("baseIntensity").floatValue = keep.intensity;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                list.Remove(gone);
                Object.DestroyImmediate(gone.gameObject);
            }
        }

        /// <summary>
        /// Moonlight shafts under broken roofs and windows (the mini-map's shader shafts) as the raid would draw them:
        /// an additive, eight-sided column that leans with the shaft's slope, fading at its top and foot.
        /// </summary>
        private static void RaidShafts(GameObject root, MiniModule m)
        {
            if (m.shafts.Count == 0 || raidShaftMat == null) return;
            var parent = new GameObject("Shafts").transform;
            parent.SetParent(root.transform, false);
            for (int i = 0; i < m.shafts.Count; i++)
            {
                CryptLightingData.Shaft sh = m.shafts[i];
                var mesh = new Mesh { name = "CryptMiniMap_Raid_Shaft_" + m.id + "_" + i };
                var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
                const int sides = 8, rings = 5;
                float a0 = Mathf.Clamp01(sh.strength * 1.6f);
                for (int r = 0; r < rings; r++)
                {
                    float f = r / (rings - 1f), y = -sh.radii.y + 2f * sh.radii.y * f;
                    float fade = Mathf.Sin(f * Mathf.PI);
                    for (int k = 0; k <= sides; k++)
                    {
                        float a = k * Mathf.PI * 2f / sides;
                        var o = new Vector3(Mathf.Cos(a) * sh.radii.x, y, Mathf.Sin(a) * sh.radii.z);
                        v.Add(sh.centre + o + new Vector3(sh.slope.x * y, 0f, sh.slope.y * y));
                        c.Add(new Color(0.45f, 0.62f, 0.85f, a0 * fade * 0.35f));
                    }
                }
                for (int r = 0; r < rings - 1; r++)
                    for (int k = 0; k < sides; k++)
                    {
                        int i0 = r * (sides + 1) + k, i1 = i0 + 1, i2 = i0 + sides + 1, i3 = i2 + 1;
                        t.Add(i0); t.Add(i2); t.Add(i1); t.Add(i1); t.Add(i2); t.Add(i3);
                    }
                mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0); mesh.RecalculateNormals();
                // Both copies of the +X meridian have the same tangent plane on the leaning elliptical column.
                var normals = mesh.normals;
                Vector3 seamNormal = new Vector3(1f, -sh.slope.x, 0f).normalized;
                for (int r = 0; r < rings; r++)
                {
                    int start = r * (sides + 1);
                    normals[start] = normals[start + sides] = seamNormal;
                }
                mesh.normals = normals;
                mesh.RecalculateBounds();
                PersistGenerated(mesh);
                var go = new GameObject("Shaft_" + i);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = raidShaftMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        private static Material raidShaftMat, raidDustMat;

        /// <summary>Additive shaft and lit dust materials of the raid look (in the generated asset).</summary>
        private static void RaidAirMaterials(Object container)
        {
            raidShaftMat = new Material(Shader.Find("Emberdelve/Dungeon Light Shaft")) { name = "CryptMiniMap_Raid_Shaft" };
            raidShaftMat.SetFloat("_Intensity", 0.6f);
            AssetDatabase.AddObjectToAsset(raidShaftMat, container);

            raidDustMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Simple Lit")) { name = "CryptMiniMap_Raid_Dust" };
            raidDustMat.SetFloat("_Surface", 1f);
            raidDustMat.SetFloat("_Blend", 0f);
            raidDustMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            raidDustMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            raidDustMat.SetFloat("_ZWrite", 0f);
            raidDustMat.SetOverrideTag("RenderType", "Transparent");
            raidDustMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            raidDustMat.SetColor("_BaseColor", new Color(0.82f, 0.76f, 0.66f, 1f));
            // a soft round mote (without a texture each particle drew as a square)
            var mote = DustMoteTexture();
            AssetDatabase.AddObjectToAsset(mote, container);
            raidDustMat.SetTexture("_BaseMap", mote);
            raidDustMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            AssetDatabase.AddObjectToAsset(raidDustMat, container);
        }

        /// <summary>32 x 32 white disc with a smooth falloff in alpha, for the dust motes.</summary>
        public static Texture2D DustMoteTexture()
        {
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, true) { name = "CryptMiniMap_Raid_DustMote", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float d = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f;
                    float a = Mathf.Clamp01(1f - d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                }
            tex.Apply(true);
            return tex;
        }

        private static float Peak(Vector3 t) { return Mathf.Max(t.x, Mathf.Max(t.y, t.z)); }
        private static bool Cool(Vector3 t) { return t.z > t.x; }

        /// <summary>The raid's fog, ambient and post volume for the review scene (as the raid-look twin of 28 Nov).</summary>
        private static void RaidEnvironment(Camera camera)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.055f, 0.064f, 0.09f, 1f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.075f, 0.067f, 0.075f, 1f);
            RenderSettings.fogDensity = 0.028f;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0f;
            if (camera != null)
            {
                var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(camera);
                data.renderShadows = true;
                data.requiresDepthTexture = true;
                data.dithering = true;
                data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = UnityEngine.Rendering.Universal.AntialiasingQuality.High;
                data.renderPostProcessing = true;
            }
            var profile = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>("Assets/Emberdelve/Settings/Emberdelve_Dungeon_Volume.asset");
            if (profile != null)
            {
                var volume = new GameObject("Post_Volume_Dungeon").AddComponent<UnityEngine.Rendering.Volume>();
                volume.isGlobal = true;
                volume.sharedProfile = profile;
            }
        }
    }
}
