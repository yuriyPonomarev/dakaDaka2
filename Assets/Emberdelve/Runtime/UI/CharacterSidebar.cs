using System.Collections.Generic;
using System.Text;
using Emberdelve.Data;
using Emberdelve.Core;
using Emberdelve.Stats;
using UnityEngine;

namespace Emberdelve.UI
{
    // Read-only character summary. Preview is a separate cosmetic actor, never a copy of the live rig.
    public sealed class CharacterSidebar : MonoBehaviour
    {
        private UnityEngine.UI.Text _title, _stats;
        private readonly UnityEngine.UI.Text[] _skills = new UnityEngine.UI.Text[4];
        private readonly StringBuilder _text = new StringBuilder(512);
        private Components.ICharacterPortrait _preview;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private ICharacterSheetSource _source;
        private float _refreshAt;
        private bool _replicated;
#endif
        private CharacterClassData _previewClass;
        private UnityEngine.UI.RawImage _portrait;
        private readonly UnityEngine.UI.Image[] _icons = new UnityEngine.UI.Image[4];
        private static readonly string[] AttributeNames={"Strength","Dexterity","Constitution","Intelligence","Wisdom","Charisma"};

        private List<SkillData> _activeOptions, _passiveOptions;
        private readonly SkillData[] _chosenActive = new SkillData[2], _chosenPassive = new SkillData[2];

        internal void BuildReplicated(CharacterClassData hero)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _replicated = true;
#endif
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
            _preview?.SetAppearance(gear[(int)EquipmentSlot.Head], gear[(int)EquipmentSlot.Chest],
                gear[(int)EquipmentSlot.Legs], gear[(int)EquipmentSlot.Hands], gear[(int)EquipmentSlot.Feet],
                gear[(int)EquipmentSlot.Back]);
        }

        internal void SetDetails(in Components.CharacterDetails details)
        {
            _text.Clear();
            for (int i = 0; i < AttributeRules.AttributeCount; i++)
            {
                _text.Append(AttributeNames[i]).Append("    ");
                if (details.HasScores) _text.Append(details.Scores.Get((SixAttribute)i));
                else _text.Append("-");
                _text.Append('\n');
            }
            _text.Append("Health   ").Append(details.Health.ToString("0")).Append(" / ").Append(details.MaxHealth.ToString("0"));
            if (details.HasMana)
                _text.Append("     Mana   ").Append(details.Mana.ToString("0")).Append(" / ").Append(details.MaxMana.ToString("0"));
            else _text.Append("-");
            _text.Append("\nArmour   ").Append(details.Armor.ToString("0.#"));
            _stats.text = _text.ToString();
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
        public void Bind(ICharacterSheetSource source) { _source = source; Refresh(); }
        private void Update()
        {
            if (!_replicated && Time.unscaledTime >= _refreshAt)
            {
                _refreshAt = Time.unscaledTime + .2f;
                Refresh();
            }
        }

        private void Refresh()
        {
            if (_replicated || !_title) return;
            if (_source is Object owner && !owner) _source = null;
            var hero = _source?.Class;
            _title.text = hero ? hero.displayName : "CHARACTER";
            if (hero && hero != _previewClass && hero.characterVisual)
            {
                _previewClass = hero;
                BuildPreview(_portrait);
            }
            _preview?.Refresh(_source?.Worn);
            if (_source == null)
            {
                DisplaySkills(null, null);
                _stats.text = "";
                return;
            }
            _source.ReadSkills(out var active, out var passive);
            DisplaySkills(active, passive);
            SetDetails(_source.ReadDetails());
        }
#endif
        private void OnEnable() => _preview?.SetVisible(true);
        private void OnDisable() => _preview?.SetVisible(false);

        private void BuildPreview(UnityEngine.UI.RawImage image)
        {
            var prefab = _previewClass != null ? _previewClass.characterVisual : Resources.Load<GameObject>("Emberdelve/UI/CharacterPreview");
            if (!prefab) { Label("PreviewUnavailable","Preview unavailable",14,new Vector2(0,160),new Vector2(300,40)); return; }
            _preview?.Dispose();
            Components.IArmorSource worn = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            worn = _source?.Worn;
#endif
            _preview = Emberdelve.Interaction.ItemPresentation.Portrait(prefab, worn, out var texture);
            image.texture = texture;
            _preview.SetVisible(gameObject.activeInHierarchy);
        }

        private void OnDestroy() => _preview?.Dispose();
    }
}
