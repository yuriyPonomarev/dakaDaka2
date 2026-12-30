#if UNITY_EDITOR
using System;
using System.Linq;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Emberdelve.EditorTools
{
    /// <summary>Idempotent, bounded content authoring; no scene or other weapon/material rebuild.</summary>
    public static class EmberdelveTorchContent
    {
        public const string DataRoot = "Assets/Emberdelve/Data/";
        public const string PrefabPath = "Assets/Emberdelve/Prefabs/Weapons/Viewmodel_PitchTorch.prefab";
        public const string ItemPath = DataRoot + "Item_PitchTorch.asset";
        public const string WeaponPath = DataRoot + "Weapon_PitchTorch.asset";
        public const float Length = .70f;

        [MenuItem("Emberdelve/Visual/Build Inventory Torch")]
        public static void Ensure()
        {
            var wood = Material("Torch_Wood", new Color(.14f,.075f,.035f));
            var cloth = Material("Torch_PitchCloth", new Color(.11f,.08f,.055f));
            var iron = Material("Torch_Iron", new Color(.12f,.11f,.09f));
            var root = new GameObject("PitchTorch");
            try
            {
                EmberdelveHandTorchModel.Build(root.transform);
                var flame = new GameObject("Visible flame"); flame.transform.SetParent(root.transform,false);
                flame.transform.localPosition = new Vector3(0,.55f,0);
                EmberdelveTorchFactory.BuildHandheldFlame(flame.transform, Vector3.zero);
                var lightObject = new GameObject("Flame light"); lightObject.transform.SetParent(root.transform,false);
                lightObject.transform.localPosition = new Vector3(0,.67f,0);
                var light = lightObject.AddComponent<Light>(); light.type = LightType.Point;
                light.color = new Color(1f,.66f,.34f); light.intensity=HandheldTorchVisual.LightIntensity; light.range=HandheldTorchVisual.LightRange;
                light.shadows=LightShadows.Soft; light.shadowBias=.035f; light.shadowNormalBias=.12f; light.shadowNearPlane=.08f;
                ConfigureShadowResolution(light);
                var visual=root.AddComponent<HandheldTorchVisual>(); visual.source=light; visual.flame=flame.transform;
                Folder("Assets/Emberdelve/Prefabs/Weapons");
                PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }

            // Collision, transition and combo-close notifies from AM_Torch_Attack and
            // AM_Torch_Stand_Attack_02. The return cut has its full recovery in its pattern.
            var opening = Asset<SwingPatternData>(DataRoot + "Swing_PitchTorch.asset");
            ConfigureStrike(opening, "pitch_torch_swing", SwingKind.Overhead, 0.58448f, 0.18219f, 0.34892f,
                new SwingKey(0f, new Vector3(-0.02f, 0.04f, 0.28f), -46f, -66f),
                new SwingKey(0.25f, new Vector3(0.04f, -0.04f, 0.34f), -30f, -44f),
                new SwingKey(0.5f, new Vector3(0.13f, -0.19f, 0.4f), -12f, -17f),
                new SwingKey(0.75f, new Vector3(0.21f, -0.37f, 0.37f), 4f, 4f),
                new SwingKey(1f, new Vector3(0.28f, -0.48f, 0.29f), 20f, 20f));
            var backhand = Asset<SwingPatternData>(DataRoot + "Swing_PitchTorchReturn.asset");
            ConfigureStrike(backhand, "pitch_torch_return", SwingKind.HorizontalRightToLeft, 0.72569f, 0.18728f, 0.72f,
                new SwingKey(0f, new Vector3(0.42f, -0.08f, 0.24f), 60f, -34f),
                new SwingKey(0.25f, new Vector3(0.31f, -0.13f, 0.34f), 31f, -24f),
                new SwingKey(0.5f, new Vector3(0.15f, -0.21f, 0.4f), -10f, -11f),
                new SwingKey(0.75f, new Vector3(0.02f, -0.31f, 0.34f), -43f, 1f),
                new SwingKey(1f, new Vector3(-0.07f, -0.38f, 0.26f), -67f, 12f));
            var weapon=Asset<WeaponData>(WeaponPath);
            weapon.weaponId=HandheldTorchVisual.WeaponId; weapon.displayName="Pitch Torch";
            weapon.kind=WeaponKind.Melee; weapon.baseDamage=8; weapon.reach=.98f; weapon.hitSphereRadius=.1f;
            weapon.damageType = Emberdelve.Core.DamageType.Fire;
            weapon.windupTime = opening.windupTime;
            weapon.activeWindow = opening.activeTime;
            weapon.recoveryTime = opening.recoveryTime;
            weapon.cooldown = opening.TotalTime;
            weapon.swingPatterns = new[] { opening, backhand };
            weapon.comboSteps = new[] { new ComboStep(0, 1f), new ComboStep(1, 1f) };
            weapon.comboWindow = .57333f; // 1.340 - 0.76667, measured from recovery start
            weapon.comboFinisherRecovery = 0f;
            weapon.capabilities=DefenseCapability.None; weapon.canRiposte=false;
            weapon.twoHanded=false; weapon.isUnarmed=false;
            weapon.impactPower=4; weapon.heldMoveSpeedPenalty=5;
            weapon.shaftMaterial=wood; weapon.gripMaterial=wood; weapon.edgeMaterial=cloth;
            EditorUtility.SetDirty(weapon);
            var item=Asset<ItemData>(ItemPath);
            item.itemId="pitch_torch"; item.displayName="Pitch Torch";
            item.description="A wrapped pitch torch. Equip in a weapon slot to light your path; stow it to go dark.";
            item.kind=ItemKind.Weapon; item.equipSlot=EquipmentSlot.Weapon; item.grantedWeapon=weapon;
            item.maxStack=1; item.gridFootprint=new Vector2Int(1,2); item.value=3;
            item.iconColor=new Color(.85f,.48f,.12f); item.worldMaterial=wood; item.worldSize=new Vector3(.08f,.65f,.08f);
            EditorUtility.SetDirty(item);
            foreach(string className in new[]{"Warrior","Archer"})
            {
                var data=AssetDatabase.LoadAssetAtPath<CharacterClassData>(DataRoot+"Class_"+className+".asset");
                if(data==null) throw new InvalidOperationException("Missing class "+className);
                data.startingItems=WithStarterTorch(data.startingItems); EditorUtility.SetDirty(data);
            }
            var catalog=AssetDatabase.LoadAssetAtPath<ItemCatalog>(DataRoot+"EmberdelveItemCatalog.asset");
            if(catalog==null) throw new InvalidOperationException("Missing item catalog");
            catalog.EditorSetContents(catalog.Items.Concat(new[]{item}).Distinct().OrderBy(x=>x.itemId,StringComparer.Ordinal).ToArray(),catalog.Affixes.ToArray());
            EditorUtility.SetDirty(catalog);
            var set=AssetDatabase.LoadAssetAtPath<WeaponViewModelSet>("Assets/Emberdelve/Resources/Emberdelve/WeaponViewModelSet.asset");
            if(set==null) throw new InvalidOperationException("Missing weapon model set");
            set.entries=set.entries.Where(e=>e.weaponId!=HandheldTorchVisual.WeaponId).Concat(new[]{Entry()}).ToArray();
            EditorUtility.SetDirty(set); AssetDatabase.SaveAssets();
            Debug.Log("[Emberdelve] Inventory torch authored: catalog, starter bags, weapon and held model.");
        }
        private static void ConfigureStrike(SwingPatternData pattern, string id, SwingKind kind,
            float windup, float active, float recovery, params SwingKey[] keys)
        {
            pattern.patternId = id;
            pattern.kind = kind;
            pattern.windupTime = windup;
            pattern.activeTime = active;
            pattern.recoveryTime = recovery;
            pattern.wallRecoilTime = .7f;
            pattern.maxTargets = 1;
            pattern.sweepRadius = .08f;
            pattern.reachInset = .3f;
            pattern.restBase = new Vector3(.26f, -.2f, .3f);
            pattern.restPitch = -55f;
            pattern.keys = keys;
            EditorUtility.SetDirty(pattern);
        }

        public static void UpdateSavedTorchFlame()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run this migration on the batch test mirror");
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var visual = root.GetComponent<HandheldTorchVisual>();
                if (visual == null || visual.flame == null) throw new InvalidOperationException("Saved torch flame root missing");
                // Keep the serialized flame root and light/grip/model intact; only replace its old visuals.
                for (int i = visual.flame.childCount - 1; i >= 0; i--)
                    UnityEngine.Object.DestroyImmediate(visual.flame.GetChild(i).gameObject);
                visual.flame.localPosition = new Vector3(0f,.55f,0f);
                EmberdelveTorchFactory.BuildHandheldFlame(visual.flame, Vector3.zero);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("[Emberdelve][HeldTorchFlame] replaced opaque flame with authored particles");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void ConfigureShadowResolution(Light light)
        {
            var data = light.GetComponent<UniversalAdditionalLightData>();
            if (data == null) data = light.gameObject.AddComponent<UniversalAdditionalLightData>();
            var serialized = new SerializedObject(data);
            var tier = serialized.FindProperty("m_AdditionalLightsShadowResolutionTier");
            if (tier == null) throw new InvalidOperationException("URP shadow resolution tier missing");
            // Six point-light faces at 512 match the previous 1024 -> 512 automatic reduction.
            // Two visible held torches also fit the current 2048 atlas without global quality changes.
            tier.intValue = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void UpdateSavedTorchShadowResolution()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run this migration on the batch test mirror");
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var visual = root.GetComponent<HandheldTorchVisual>();
                if (visual == null || visual.source == null) throw new InvalidOperationException("Saved torch light missing");
                ConfigureShadowResolution(visual.source);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("[Emberdelve][HeldTorchShadows] configured Medium-tier point light");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static ItemData[] WithStarterTorch(ItemData[] items)
        {
            var torch=AssetDatabase.LoadAssetAtPath<ItemData>(ItemPath);
            return torch==null ? items : (items??Array.Empty<ItemData>()).Concat(new[]{torch}).Distinct().ToArray();
        }
        public static WeaponViewModelSet.Entry Entry()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            return prefab==null ? null : new WeaponViewModelSet.Entry {weaponId=HandheldTorchVisual.WeaponId,prefab=prefab,length=Length,sourceId="original_pitch_torch"};
        }
        private static T Asset<T>(string path) where T:ScriptableObject
        {
            var asset=AssetDatabase.LoadAssetAtPath<T>(path);
            if(asset!=null) return asset;
            asset=ScriptableObject.CreateInstance<T>(); AssetDatabase.CreateAsset(asset,path); return asset;
        }
        private static void Folder(string path)
        {
            if(AssetDatabase.IsValidFolder(path)) return;
            int slash=path.LastIndexOf('/'); Folder(path.Substring(0,slash)); AssetDatabase.CreateFolder(path.Substring(0,slash),path.Substring(slash+1));
        }
        private static Material Material(string name, Color color, bool emissive=false)
        {
            const string folder="Assets/Emberdelve/Art/Materials/HandheldTorch"; Folder(folder);
            string path=folder+"/"+name+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material==null) { material=new Material(Shader.Find("Emberdelve/Lit Speckle")); AssetDatabase.CreateAsset(material,path); }
            material.SetColor("_BaseColor",color); material.SetFloat("_Smoothness",.15f);
            if(emissive) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor",color*2f); }
            EditorUtility.SetDirty(material); return material;
        }
        private static void Part(Transform parent,string name,PrimitiveType type,Vector3 pos,Vector3 scale,Material mat)
        {
            var part=GameObject.CreatePrimitive(type); part.name=name; part.transform.SetParent(parent,false);
            part.transform.localPosition=pos; part.transform.localScale=scale;
            UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
            var renderer=part.GetComponent<Renderer>(); renderer.sharedMaterial=mat;
            renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=true;
        }
    }
}
#endif
