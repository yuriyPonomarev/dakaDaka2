using LaunchMode = Emberdelve.Components.LaunchMode;
using System.Collections.Generic;
using System.Text;
using Emberdelve.Data;
using Emberdelve.Core;
using Emberdelve.Skills;
using Emberdelve.Player;
using Emberdelve.Stats;
using UnityEngine;

namespace Emberdelve.UI
{
    public interface ICharacterManaView
    {
        bool HasCharacterMana { get; }
        float CharacterMana { get; }
        float CharacterMaxMana { get; }
    }

    // Read-only character summary. Preview is a separate cosmetic actor, never a copy of the live rig.
    public sealed class CharacterSidebar : MonoBehaviour
    {
        private UnityEngine.UI.Text _title, _stats;
        private readonly UnityEngine.UI.Text[] _skills = new UnityEngine.UI.Text[4];
        private readonly StringBuilder _text = new StringBuilder(512);
        private GameObject _stage;
        private RenderTexture _texture;
        private Material _material;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private PlayerRig _rig;
#endif
        private EquippedArmorView _armor;
        private CharacterClassData _previewClass;
        private UnityEngine.UI.RawImage _portrait;
        private readonly UnityEngine.UI.Image[] _icons = new UnityEngine.UI.Image[4];
        private float _refreshAt;
        private readonly StatsComponent _displayAttributes = new StatsComponent();
        private CharacterClassData _displayClass;
        private static readonly string[] AttributeNames={"Strength","Dexterity","Constitution","Intelligence","Wisdom","Charisma"};

        private bool _replicated;
        private List<SkillData> _activeOptions, _passiveOptions;
        private readonly SkillData[] _chosenActive = new SkillData[2], _chosenPassive = new SkillData[2];

        internal void BuildReplicated(CharacterClassData hero)
        {
            _replicated = true;
            _previewClass = hero;
            Build();
            _title.text = hero.displayName;
            _activeOptions = SkillPool.Options(hero,SkillSlot.Active);
            _passiveOptions = SkillPool.Options(hero,SkillSlot.Passive);
        }

        internal void SetSkills(ref Components.CombatProfile kit,
            Unity.Entities.DynamicBuffer<Components.SkillSlot> slots, bool ranged)
        {
            bool changed = false;
            for (int i = 0; i < 2; ++i)
            {
                // Both default class pairs precede the shared abilities in the combat profile.
                int index = Components.AbilitySpec.IndexForSlot(ref kit,slots,i,ranged);
                int active = index < 2 ? index : index - 2;
                int passive = i;
                if (slots.Length == 4)
                {
                    passive = 0;
                    while (passive < kit.PassiveIds.Length && kit.PassiveIds[passive] != slots[i+2].Skill) ++passive;
                }
                var attack = index < kit.Abilities.Length && active < _activeOptions.Count ? _activeOptions[active] : null;
                var perk = passive < _passiveOptions.Count ? _passiveOptions[passive] : null;
                changed |= _chosenActive[i] != attack || _chosenPassive[i] != perk;
                _chosenActive[i] = attack;
                _chosenPassive[i] = perk;
            }
            if (changed) DisplaySkills(_chosenActive,_chosenPassive);
        }

        internal void SetAppearance(string[] gear)
        {
            if (_armor != null) _armor.BindVisualIds(gear[3],gear[4],gear[5],gear[7],gear[8],gear[6]);
        }

        internal void SetDetails(AttributeScores scores,float hp,float maxHp,float mana,float maxMana,float armor)
        {
            _text.Clear();
            for(int i=0;i<AttributeRules.AttributeCount;i++)
                _text.Append(AttributeNames[i]).Append("    ").Append(scores.Get((SixAttribute)i)).Append('\n');
            _text.Append("Health   ").Append(hp.ToString("0")).Append(" / ").Append(maxHp.ToString("0"));
            _text.Append("     Mana   ").Append(mana.ToString("0")).Append(" / ").Append(maxMana.ToString("0"));
            _text.Append("\nArmour   ").Append(armor.ToString("0.#"));
            _stats.text=_text.ToString();
        }

        private void DisplaySkills(IReadOnlyList<SkillData> active, IReadOnlyList<SkillData> passive)
        {
            for(int i=0;i<4;i++)
            {
                var list=i<2 ? active : passive; int index=i%2;
                SkillData skill=list!=null && index<list.Count ? list[index] : null;
                _icons[i].sprite=skill!=null ? SkillIconAtlas.Get(skill.skillId) : null;
                _icons[i].enabled=_icons[i].sprite!=null;
                _skills[i].text=skill==null ? "Empty slot" : skill.displayName+"\n"+(i<2 ? skill.EffectiveManaCost+" MP  /  "+skill.EffectiveCooldown.ToString("0.#")+"s" : skill.ShortSummary);
            }
        }

        public void Build()
        {
            var panel = UiFactory.CreateImage(transform, "CharacterPanel", LootPanelStyle.Ink,
                new Vector2(360,650),Vector2.zero,Vector2.one*.5f,Vector2.one*.5f);
            panel.color = new Color(.08f,.073f,.061f); DungeonUiStyle.Surface(panel);
            _title=Label("Class", "CHARACTER", 20, new Vector2(0,296),new Vector2(330,30));
            var portrait = new GameObject("CharacterPreview",typeof(RectTransform),typeof(UnityEngine.UI.RawImage)).GetComponent<UnityEngine.UI.RawImage>();
            portrait.transform.SetParent(transform,false);
            portrait.rectTransform.sizeDelta=new Vector2(220,250);
            portrait.rectTransform.anchoredPosition=new Vector2(0,153);
            portrait.raycastTarget=false;
            _portrait=portrait;
            BuildPreview(portrait);
            Label("ActiveHeading","ACTIVE",12,new Vector2(0,12),new Vector2(320,20));
            Label("PassiveHeading","PASSIVE",12,new Vector2(0,-77),new Vector2(320,20));
            for(int i=0;i<4;i++)
            {
                float x=i%2==0 ? -84 : 84, y=i<2 ? -31 : -120;
                _icons[i]=UiFactory.CreateImage(transform,"SkillIcon"+i,Color.white,new Vector2(56,56),new Vector2(x-50,y),Vector2.one*.5f,Vector2.one*.5f);
                _icons[i].raycastTarget=false;
                _skills[i]=Label("Skill"+i,"",11,new Vector2(x+26,y),new Vector2(99,56));
            }
            _stats=Label("LiveAttributes","",15,new Vector2(0,-233),new Vector2(324,158));
            _stats.alignment=TextAnchor.UpperLeft;
        }

        private UnityEngine.UI.Text Label(string name,string value,int size,Vector2 position,Vector2 extent)
        {
            var label=UiFactory.CreateText(transform,name,value,size,new Color(.85f,.81f,.69f),TextAnchor.MiddleCenter);
            label.rectTransform.anchoredPosition=position; label.rectTransform.sizeDelta=extent;
            if(size>=20) DungeonUiStyle.Heading(label);
            label.raycastTarget=false; label.horizontalOverflow=HorizontalWrapMode.Wrap; return label;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void Bind(PlayerRig rig) { _rig=rig; Refresh(); }
        private void Update() { if(Time.unscaledTime>=_refreshAt) { _refreshAt=Time.unscaledTime+.2f; Refresh(); } }
#endif
        private void OnEnable() { if(_stage!=null) _stage.SetActive(true); }
        private void OnDisable() { if(_stage!=null) _stage.SetActive(false); }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void Refresh()
        {
            if(_replicated || _title==null) return;
            _title.text=_rig!=null && _rig.Class!=null ? _rig.Class.displayName : "CHARACTER";
            if(_rig!=null && _rig.Class!=_previewClass && _rig.Class!=null && _rig.Class.characterVisual!=null)
            {
                _previewClass=_rig.Class;
                if(_stage!=null) Destroy(_stage);
                if(_texture!=null) { _texture.Release(); Destroy(_texture); }
                BuildPreview(_portrait);
            }
            if(_armor!=null) { _armor.Bind(_rig!=null ? _rig.Equipment : null); _armor.Refresh(); }
            IReadOnlyList<SkillData> active=_rig!=null && _rig.Skills!=null ? _rig.Skills.ActiveSkills : null;
            IReadOnlyList<SkillData> passive=_rig!=null && _rig.Skills!=null ? _rig.Skills.PassiveSkills : null;
            if (PlayerView.SceneMode == LaunchMode.Client && _rig!=null && _rig.Class!=null)
            {
                active=_rig.Class.activeSkills;
                passive=_rig.Class.passiveSkills;
            }
            DisplaySkills(active,passive);
            _text.Clear();
            if(_rig!=null)
            {
                var snapshot=_rig.EffectiveStats;
                var attributes=snapshot.Attributes;
                bool ready=snapshot.AttributesReady;
                if(PlayerView.SceneMode == LaunchMode.Client && _rig.Class!=null)
                {
                    // A separate read model uses replicated worn instances. Never initialize the simulation for UI.
                    if(_displayClass!=_rig.Class) { _displayClass=_rig.Class; _displayAttributes.Initialize(_displayClass); }
                    _displayAttributes.RebuildFromInstances(_rig.Equipment!=null ? _rig.Equipment.WornInstances : null);
                    attributes=_displayAttributes.Snapshot; ready=_displayAttributes.IsReady;
                }
                for(int i=0;i<AttributeRules.AttributeCount;i++)
                    _text.Append(AttributeNames[i]).Append("    ").Append(ready ? attributes.Effective.Get((SixAttribute)i).ToString() : "-").Append('\n');
                _text.Append("Health   ").Append(_rig.CurrentHealth.ToString("0")).Append(" / ").Append(_rig.MaxHealth.ToString("0"));
                var remoteSkills=PlayerView.SceneMode == LaunchMode.Client ? _rig.GetComponent<ICharacterManaView>() : null;
                if(remoteSkills!=null && remoteSkills.HasCharacterMana)
                    _text.Append("     Mana   ").Append(remoteSkills.CharacterMana.ToString("0")).Append(" / ").Append(remoteSkills.CharacterMaxMana.ToString("0"));
                else if(PlayerView.SceneMode != LaunchMode.Client && _rig.Mana!=null)
                    _text.Append("     Mana   ").Append(_rig.Mana.CurrentMana.ToString("0")).Append(" / ").Append(_rig.Mana.MaxMana);
                else _text.Append("-");
                _text.Append("\nArmour   ").Append(_rig.GetArmorRating().ToString("0.#"));
            }
            _stats.text=_text.ToString();
        }
#endif

        private void BuildPreview(UnityEngine.UI.RawImage image)
        {
            var prefab=_previewClass!=null ? _previewClass.characterVisual : Resources.Load<GameObject>("Emberdelve/UI/CharacterPreview");
            if(prefab==null) { Label("PreviewUnavailable","Preview unavailable",14,new Vector2(0,160),new Vector2(300,40)); return; }
            _stage=new GameObject("InventoryPreviewStage"); _stage.transform.position=new Vector3(0,-10000,0);
            var model=Instantiate(prefab,_stage.transform); model.transform.localPosition=Vector3.zero; model.transform.localRotation=Quaternion.Euler(0,15,0);
            foreach(var child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer=31;
            _armor=model.GetComponent<EquippedArmorView>() ?? model.AddComponent<EquippedArmorView>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_rig != null) _armor.Bind(_rig.Equipment);
            else
#endif
                _armor.BindModel();
            _armor.Refresh();

            var renderers=model.GetComponentsInChildren<Renderer>();
            Bounds bounds=new Bounds(model.transform.position+Vector3.up*.9f,new Vector3(1,1.8f,1));

            var cameraObject=new GameObject("PortraitCamera",typeof(Camera)); cameraObject.transform.SetParent(_stage.transform,false);
            var camera=cameraObject.GetComponent<Camera>(); camera.cullingMask=1<<31; camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.035f,.036f,.033f,1); camera.orthographic=true;
            camera.orthographicSize=Mathf.Max(.5f,bounds.extents.y*1.12f); camera.nearClipPlane=.01f; camera.farClipPlane=20;
            camera.transform.position=bounds.center+new Vector3(0,0,4); camera.transform.LookAt(bounds.center);
            _texture=new RenderTexture(352,400,24); _texture.name="InventoryPortrait"; camera.targetTexture=_texture; image.texture=_texture;
            var lamp=new GameObject("PortraitLight",typeof(Light)); lamp.transform.SetParent(_stage.transform,false);
            lamp.transform.localPosition=new Vector3(1,3,2); lamp.transform.LookAt(bounds.center);
            var light=lamp.GetComponent<Light>(); light.type=LightType.Spot; light.range=8; light.spotAngle=85; light.intensity=16; light.cullingMask=1<<31;
            var fill=new GameObject("PortraitFill",typeof(Light)); fill.transform.SetParent(_stage.transform,false);
            fill.transform.localPosition=new Vector3(-1,1.8f,1.5f);
            var fillLight=fill.GetComponent<Light>(); fillLight.type=LightType.Point; fillLight.range=5;
            fillLight.intensity=4; fillLight.color=new Color(.68f,.76f,1f); fillLight.cullingMask=1<<31;
            _stage.SetActive(gameObject.activeInHierarchy);
        }
        private void OnDestroy()
        {
            if(_stage!=null) Destroy(_stage);
            if(_texture!=null) { _texture.Release(); Destroy(_texture); }
            if(_material!=null) Destroy(_material);
        }
    }
}
