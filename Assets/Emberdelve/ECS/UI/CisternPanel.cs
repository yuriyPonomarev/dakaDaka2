using System;
using Emberdelve.UI;
using UnityEngine;
using UnityEngine.Events;
using UI = UnityEngine.UI;

namespace DakaDaka.CryptDemo
{
    public sealed class CisternPanel : ISceneEffectsPanel
    {
        const float Width = 430, Height = 694;
        static readonly int EffectCount = Enum.GetValues(typeof(Effect)).Length;
        static readonly Color Ink = new Color32(15,21,26,247);
        static readonly Color Brass = new Color32(218,175,106,255);
        static readonly Color Paper = new Color32(241,234,216,255);
        static readonly Color Aqua = new Color32(116,212,204,255);
        static readonly Color Dim = new Color32(145,153,158,255);
        static readonly Color Track = new Color32(65,75,82,255);
        static readonly Color Button = new Color32(42,52,59,255);
        static readonly Vector2 TopLeft = new(0,1);

        readonly UI.Toggle[] toggles = new UI.Toggle[EffectCount];
        readonly UI.Slider[] sliders = new UI.Slider[EffectCount];
        readonly UI.Text[] values = new UI.Text[EffectCount];
        readonly UI.Text[] titles = new UI.Text[EffectCount];
        UI.Text allLabel, currentFloor, classicFloor;
        public bool ClassicFloor { get; private set; }
        readonly RectTransform window, hint;
        readonly bool raid;
        float hintScale;
        readonly Action apply;
        readonly string preferencePrefix = PreferencePrefix();
        bool dirty;

        static string PreferencePrefix()
        {
            const string prefix = "Emberdelve.SceneEffects.v1.";
#if UNITY_EDITOR || DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
            // Automated Release runs get their own keys too. Both interactive
            // routes keep the player's same graphics choices, independent of character.
            var args = Environment.GetCommandLineArgs();
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            if (!Application.isBatchMode || Array.IndexOf(args,"-ember-sample-raid") < 0) return prefix;
#endif
            int profile = Array.IndexOf(args, "--ember-profile-dir");
            if (profile >= 0 && profile + 1 < args.Length)
                return prefix + Hash128.Compute(args[profile + 1]) + ".";
            if (Application.isBatchMode) return null;
#endif
            return prefix;
        }

        public Canvas Canvas { get; }

        public CisternPanel(Transform parent, Action onChange, UnityAction close, EffectsPanelKind kind)
        {
            apply = onChange;
            Canvas = UiFactory.EnsureCanvas("CisternControls", 950);
            Canvas.transform.SetParent(parent,false);
            var scaler = Canvas.gameObject.AddComponent<UI.CanvasScaler>();
            scaler.uiScaleMode = UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(740, 760);
            scaler.screenMatchMode = UI.CanvasScaler.ScreenMatchMode.Expand;

            hint = Surface(Canvas.transform,"Shortcut",Ink,0,0,151,35);
            Dock(hint);
            raid = kind is EffectsPanelKind.Raid or EffectsPanelKind.RaidPreview or EffectsPanelKind.MistOnly;
            Surface(hint,"Edge",Brass,0,0,3,35);
            Text(hint,"Key","J",Brass,17,14,0,19,35,true);
            Text(hint,"Hint","Эффекты",Paper,16,42,0,103,35);

            window = Surface(Canvas.transform,"EffectsPanel",Ink,0,0,Width,Height);
            Dock(window);
            Surface(window,"Edge",Brass,0,0,Width,3);
            Text(window,"Title","Эффекты сцены",Paper,23,20,10,285,38,true);
            ActionButton("Close","Скрыть   J",close,310,14,101,32);
            window.sizeDelta = new Vector2(Width,kind == EffectsPanelKind.MistOnly ? BuildMistRow() : BuildScene(kind));
            Refresh();
            Show(false);
        }

        float BuildMistRow()
        {
            Row(Effect.FloorMist,"Туман по полу",58);
            return 104;
        }

        float BuildScene(EffectsPanelKind kind)
        {
            bool hasWater = kind == EffectsPanelKind.WaterStudy;
            bool raidStone = kind is EffectsPanelKind.Raid or EffectsPanelKind.RaidPreview;
            float stoneRow = raidStone ? 72 : 0;
            float gap = (hasWater ? 0 : 72) - stoneRow;
            Group("КАМЕНЬ",54);
            Row(Effect.Noise,"Процедурный шум",78);
            Row(Effect.Normals,"Карта нормалей",114);
            Row(Effect.Roughness,"Шероховатость",150);
            Row(Effect.AO,"Затенение (AO)",186);
            if (raidStone)
            {
                Row(Effect.WorldStone,"Камень 2-го этажа",222);
                ClassicFloor = preferencePrefix != null && PlayerPrefs.GetInt(preferencePrefix+"ClassicFloor",0) == 1;
                Text(window,"FloorStyle","Пол",Paper,15,19,258,94,34,true);
                currentFloor = ActionButton("CurrentFloor","Текущий",()=>SelectFloor(false),116,260,134,30);
                classicFloor = ActionButton("ClassicFloor","Классический",()=>SelectFloor(true),254,260,158,30);
            }
            Group(hasWater ? "СВЕТ И ВОДА" : "СВЕТ",230+stoneRow);
            Row(Effect.Shadows,"Мягкие тени",254+stoneRow);
            Row(Effect.Scatter,"Рассеивание (SSS)",290+stoneRow);
            if (hasWater)
            {
                Row(Effect.Reflection,"Отражение воды",326+stoneRow);
                Row(Effect.Caustics,"Каустика",362+stoneRow);
            }
            Row(Effect.Fresnel,"Эффект Френеля",398-gap);
            Group("АТМОСФЕРА И ЦВЕТ",442-gap);
            if (kind == EffectsPanelKind.Raid) Row(Effect.FloorMist,"Туман по полу",466-gap);
            else if (!raidStone) Row(Effect.Fog,"Объёмный туман",466-gap);
            else gap += 36; // a preview has no FloorMist
            Row(Effect.Bloom,"Свечение (Bloom)",502-gap);
            Row(Effect.ACES,"Тональная кривая ACES",538-gap);
            Row(Effect.Brightness,"Общая яркость",574-gap);
            Row(Effect.Contrast,"Контраст света и тени",610-gap);
            allLabel = ActionButton("SwitchAll","",()=>SetAll(false),18,650-gap,192,33);
            ActionButton("Reset","Сбросить",()=>SetAll(true),220,650-gap,192,33);
            return Height-gap;
        }

        static int DefaultValue(Effect effect) => effect switch
        {
            Effect.Brightness => 90,
            Effect.Contrast => 0,
            _ => 100
        };

        public float Value(Effect effect)
        {
            int i = (int)effect;
            if (toggles[i] && toggles[i].isOn) return sliders[i].value;
            return effect == Effect.Brightness ? 100f : 0f;
        }

        public void SetAvailable(bool available)
        {
            Canvas.enabled = available;
            // The raid clock and zone occupy the top 104 screen pixels.
            // Our own CanvasScaler uses a different reference resolution.
            if (!available || !raid || hintScale == Canvas.scaleFactor || Canvas.scaleFactor <= 0) return;
            hintScale = Canvas.scaleFactor;
            hint.anchoredPosition = new Vector2(-14,-14-104/hintScale);
        }

        public void Show(bool visible)
        {
            hint.gameObject.SetActive(!visible);
            window.gameObject.SetActive(visible);
            if (!visible) Save();
        }

        void SelectFloor(bool classic)
        {
            if (ClassicFloor == classic) return;
            ClassicFloor = classic;
            Changed();
        }

        void SetAll(bool reset)
        {
            if (reset) ClassicFloor = false;
            bool enable = reset || !Array.Exists(toggles,t=>t && t.isOn);
            for (int i=0;i<toggles.Length;i++)
            {
                if (!toggles[i]) continue;
                toggles[i].SetIsOnWithoutNotify(enable);
                if (reset) sliders[i].SetValueWithoutNotify(DefaultValue((Effect)i));
            }
            Changed();
        }

        static void Highlight(UI.Text label, bool selected)
        {
            label.color = selected ? Ink : Paper;
            label.transform.parent.GetComponent<UI.Image>().color = selected ? Brass : Button;
        }

        void Refresh()
        {
            if (currentFloor)
            {
                Highlight(currentFloor,!ClassicFloor);
                Highlight(classicFloor,ClassicFloor);
            }
            for (int i=0;i<toggles.Length;i++)
            {
                if (!toggles[i]) continue;
                bool on = toggles[i].isOn;
                sliders[i].interactable = on;
                titles[i].color = on ? Paper : Dim;
                string format = (Effect)i == Effect.Contrast ? "+0;-0;0" : "0";
                values[i].text = on ? sliders[i].value.ToString(format)+"%" : "выкл";
                values[i].color = on ? Aqua : Dim;
                sliders[i].fillRect.GetComponent<UI.Image>().color = on ? Aqua : Track;
            }
            if (allLabel) allLabel.text = Array.Exists(toggles,t=>t && t.isOn) ? "Выключить все" : "Включить все";
        }

        void Changed()
        {
            dirty = true;
            Refresh();
            apply();
        }

        // Write once on close, pause or teardown, never on every drag event.
        public void Save()
        {
            if (!dirty || preferencePrefix == null) return;
            for (int i = 0; i < toggles.Length; i++)
            {
                if (!toggles[i]) continue; // Dry rooms must preserve the water controls.
                string key = preferencePrefix + (Effect)i;
                PlayerPrefs.SetInt(key + ".on", toggles[i].isOn ? 1 : 0);
                PlayerPrefs.SetInt(key + ".value", Mathf.RoundToInt(sliders[i].value));
            }
            if (currentFloor) PlayerPrefs.SetInt(preferencePrefix+"ClassicFloor",ClassicFloor ? 1 : 0);
            PlayerPrefs.Save();
            dirty = false;
        }

        void Group(string label,float y)
        {
            Text(window,"Section",label,Brass,13,19,y,184,22,true);
            Surface(window,"Divider",Track,199,y+11,212,1);
        }

        void Row(Effect effect,string label,float y)
        {
            int index=(int)effect;
            var row=Surface(window,effect.ToString(),Color.clear,15,y,400,34);
            var hit=Surface(row,"Toggle",Color.clear,0,0,210,34);
            Surface(hit,"Border",Dim,4,8,18,18);
            Surface(hit,"Inset",Ink,5,9,16,16);
            var mark=Surface(hit,"On",Brass,8,12,10,10);
            var toggle=toggles[index]=hit.gameObject.AddComponent<UI.Toggle>();
            toggle.targetGraphic=hit.GetComponent<UI.Image>();
            toggle.graphic=mark.GetComponent<UI.Image>();
            toggle.toggleTransition=UI.Toggle.ToggleTransition.None;
            string key = preferencePrefix + effect;
            toggle.SetIsOnWithoutNotify(preferencePrefix == null || PlayerPrefs.GetInt(key + ".on", 1) != 0);
            toggle.onValueChanged.AddListener(_=>Changed());
            titles[index]=Text(hit,"Name",label,Paper,15,31,0,179,34);

            var host=Surface(row,"Intensity",Color.clear,214,1,128,32);
            Surface(host,"Track",Track,0,14,128,4);
            var fill=Surface(host,"Fill",Aqua,0,14,128,4);
            var handle=Surface(host,"Handle",Paper,0,7,10,18);
            // Slider drives anchors. Keep offsets symmetric around the thumb centre.
            fill.pivot=handle.pivot=Vector2.one*.5f;
            fill.sizeDelta=new Vector2(0,-28);
            handle.sizeDelta=new Vector2(10,-14);
            fill.anchoredPosition=handle.anchoredPosition=Vector2.zero;
            var slider=sliders[index]=host.gameObject.AddComponent<UI.Slider>();
            slider.targetGraphic=handle.GetComponent<UI.Image>();
            slider.fillRect=fill;
            slider.handleRect=handle;
            slider.wholeNumbers=true;
            (float min, float max) = effect switch
            {
                Effect.Contrast => (-50f, 50f),
                Effect.Brightness => (25f, 175f),
                _ => (0f, 100f)
            };
            slider.minValue=min;
            slider.maxValue=max;
            int value=DefaultValue(effect);
            slider.SetValueWithoutNotify(preferencePrefix == null ? value : PlayerPrefs.GetInt(key + ".value", value));
            slider.onValueChanged.AddListener(_=>Changed());
            values[index]=Text(row,"Value","",Aqua,14,345,0,51,34,true);
            values[index].alignment=TextAnchor.MiddleRight;
        }

        UI.Text ActionButton(string name,string label,UnityAction action,float x,float y,float w,float h)
        {
            var face=Surface(window,name,Button,x,y,w,h);
            var button=face.gameObject.AddComponent<UI.Button>();
            button.targetGraphic=face.GetComponent<UI.Image>();
            button.onClick.AddListener(action);
            var text=Text(face,"Label",label,Paper,15,0,0,w,h,true);
            text.alignment=TextAnchor.MiddleCenter;
            return text;
        }

        static void Dock(RectTransform rect)
        {
            rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one;
            rect.anchoredPosition=new Vector2(-14,-14);
        }

        static void Place(RectTransform rect,float x,float y,float w,float h)
        {
            rect.anchorMin=rect.anchorMax=rect.pivot=TopLeft;
            rect.sizeDelta=new Vector2(w,h);
            rect.anchoredPosition=new Vector2(x,-y);
        }

        static RectTransform Surface(Transform parent,string name,Color color,float x,float y,float w,float h)
        {
            var rect=UiFactory.CreatePanel(parent,name,color);
            Place(rect,x,y,w,h);
            return rect;
        }

        static UI.Text Text(Transform parent,string name,string content,Color color,int size,
            float x,float y,float w,float h,bool bold=false)
        {
            var label=UiFactory.CreateText(parent,name,content,size,color,TextAnchor.MiddleLeft,
                bold ? FontStyle.Bold : FontStyle.Normal);
            label.raycastTarget=false;
            Place(label.rectTransform,x,y,w,h);
            return label;
        }
    }
}
