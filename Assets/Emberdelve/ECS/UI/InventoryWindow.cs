using System.Collections.Generic;
using Emberdelve.Components;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Emberdelve.UI
{
    // The full game supplies the original artwork. Standalone simulation fixtures have no catalog.
    public interface IRaidInventoryPanel
    {
        void Hide();
        InventoryRequest Draw(ref ItemBook book, uint version, bool open, bool pending, string feedback,
            Health hp, Mana mana, StatBlock stats, WeaponState hands, CombatKitRef kit,
            float walk, DynamicBuffer<SkillSlot> skills, ContainerAccess view, DynamicBuffer<InventoryItem> items,
            DynamicBuffer<SearchProgress> external, DynamicBuffer<ItemAffix> revealed, DynamicBuffer<ItemAffix> properties);
    }

    public static class InventoryDrag
    {
        // The panel's Y axis points up, but bag rows run down from the top.
        // Keep the grabbed cell under the pointer, sliding the footprint in at the edges.
        public static Vector2Int Origin(Rect tile, Vector2 press, int width, int height,
            int x, int y, int columns, int rows)
        {
            var grab = Rect.PointToNormalized(tile, press);
            int dx = Mathf.Min(width - 1, Mathf.FloorToInt(grab.x * width));
            int dy = Mathf.Max(0, height - 1 - Mathf.FloorToInt(grab.y * height));
            return new Vector2Int(Mathf.Clamp(x - dx, 0, Mathf.Max(0, columns - width)),
                Mathf.Clamp(y - dy, 0, Mathf.Max(0, rows - height)));
        }
    }

    // A quick equip is always one request. The server validates the target and
    // finds room for displaced gear before it releases the original stack.
    public static class InventoryShortcut
    {
        public static InventoryRequest FromLoot(ulong uid,int slot,DynamicBuffer<InventoryItem> owner)
        {
            // Armour and jewellery use their worn slots. Weapons and loose loot go into the bag.
            int target = slot >= 3 && slot <= 11 ? slot : -1;
            if (target == 10 || target == 11)
            {
                bool left = false, right = false;
                foreach (var row in owner)
                {
                    if (row.X != -1) continue;
                    left |= row.Y == 10;
                    right |= row.Y == 11;
                }
                // With both rings worn, replacing one needs an explicit drag.
                target = !left ? 10 : !right ? 11 : -1;
            }
            return new InventoryRequest { Action = InventoryAction.Take, Source = uid, X = -1, Y = target };
        }

        public static InventoryRequest FromBag(in InventoryItem row,in ItemSpec spec,ContainerKind open,
            DynamicBuffer<InventoryItem> owner)
        {
            if (spec.Slot > 0 && spec.BeltLimit == 0)
                return new InventoryRequest { Action = InventoryAction.Equip, Source = row.Uid };
            if (open == ContainerKind.Chest)
                return new InventoryRequest { Action = InventoryAction.Store, Source = row.Uid, X = -1, Y = -1 };
            if (spec.BeltLimit >= row.Count)
            {
                int occupied = 0;
                foreach (var stack in owner)
                {
                    if (stack.X < 10) continue;
                    if (stack.Item == row.Item && stack.Count < spec.BeltLimit)
                        return new InventoryRequest { Action = InventoryAction.Belt, Source = row.Uid, X = stack.X-10 };
                    occupied |= 1 << (stack.X-10);
                }
                for (int n=0;n<6;n++)
                    if ((occupied & (1 << n)) == 0)
                        return new InventoryRequest { Action = InventoryAction.Belt, Source = row.Uid, X = n };
            }
            return spec.Heal <= 0 && spec.Slot > 0
                ? new InventoryRequest { Action = InventoryAction.Equip, Source = row.Uid } : default;
        }
    }

    // One retained canvas for the local owner. All hit testing uses the same reference space as the grid.
    internal sealed class InventoryWindow
    {
        private const int Cell = 57, Left = 80, Top = 188;
        private static readonly Color Ink = new(.055f,.065f,.075f,.96f);
        private static readonly Color Tile = new(.15f,.17f,.19f,.99f);
        private static readonly Color Gold = new(.94f,.77f,.48f);
        private static readonly Color Paper = new(.92f,.9f,.83f);
        private static readonly Color Muted = new(.69f,.72f,.73f);
        private static readonly Color[] Tiers = { new(.76f,.76f,.73f), new(.54f,.85f,.48f),
            new(.38f,.71f,1), new(.81f,.58f,1), new(1,.68f,.24f), new(1,.36f,.25f) };
        private static readonly string[] Ranks = { "Обычное", "Необычное", "Редкое", "Эпическое", "Легендарное", "Уникальное" };
        private readonly Camera camera;
        private readonly Canvas canvas;
        private readonly Font font;
        private readonly List<Image> boxes = new();
        private readonly List<Text> labels = new();
        private int images, texts, page;
        private ulong selected;
        private uint container;
        private Vector2 mouse;
        private bool click, right;
        public bool Pending;

        private readonly IRaidInventoryPanel panel;

        public InventoryWindow(Camera owner, ScriptableObject catalog, ScriptableObject hero)
        {
            camera = owner;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = new GameObject("Raid inventory", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas = root.GetComponent<Canvas>();
            // An overlay keeps the menu out of world depth testing and dungeon post-processing.
            // A capture targeting a RenderTexture needs its UI in that same camera pass.
            bool offscreen = camera.targetTexture || Application.isBatchMode;
            canvas.renderMode = offscreen ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = offscreen ? camera : null;
            canvas.planeDistance = camera.nearClipPlane + .001f;
            canvas.sortingOrder = 20;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280,720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            if (catalog) panel = HudBindSystem.CreatePanel?.Invoke(root.transform,canvas.worldCamera,catalog,hero);
        }

        public void Dispose() { if (canvas) Object.Destroy(canvas.gameObject); }
        public void Hide() { if (canvas) canvas.enabled = false; panel?.Hide(); }

        private T Element<T>(List<T> pool, ref int index, float x, float y, float w, float h, Color color) where T : Graphic
        {
            if (index == pool.Count)
            {
                var obj = new GameObject(typeof(T).Name, typeof(RectTransform), typeof(CanvasRenderer));
                obj.transform.SetParent(canvas.transform, false);
                var created = obj.AddComponent<T>();
                created.raycastTarget = false;
                var rect = created.rectTransform;
                rect.anchorMax = rect.anchorMin = new Vector2(.5f,.5f);
                rect.pivot = new Vector2(0,1);
                pool.Add(created);
            }
            var value = pool[index++];
            if (!value.enabled) value.enabled = true;
            value.rectTransform.anchoredPosition = new Vector2(x - 640,360 - y);
            value.rectTransform.sizeDelta = new Vector2(w,h);
            value.color = color;
            return value;
        }

        private void Box(float x, float y, float w, float h, Color color) => Element(boxes,ref images,x,y,w,h,color);
        private void Label(float x, float y, float w, float h, string title, int size, Color color, bool centered = false)
        {
            var label = Element(labels,ref texts,x,y,w,h,color);
            label.font = font;
            label.fontSize = size;
            label.alignment = centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 9;
            label.resizeTextMaxSize = size;
            label.text = title;
        }

        private bool Over(int x,int y,int w,int h) => new Rect(x,y,w,h).Contains(mouse);
        private bool Button(int x, int y, int w, string text)
        {
            bool over = Over(x,y,w,34);
            Box(x,y,w,34,over ? Gold : Tile);
            Label(x+4,y,w-8,34,text,15,over ? Ink : Paper,true);
            return over && click;
        }
        private void Finish()
        {
            for (int i = images; i < boxes.Count && boxes[i].enabled; ++i) boxes[i].enabled = false;
            for (int i = texts; i < labels.Count && labels[i].enabled; ++i) labels[i].enabled = false;
            // Pooled backgrounds always sit below text, including after the first time a panel grows.
            if (images > 0 && texts > 0 && boxes[images-1].transform.GetSiblingIndex() >= labels[0].transform.GetSiblingIndex())
                foreach (var label in labels) label.transform.SetAsLastSibling();
        }

        private static InventoryRequest Action(InventoryAction action, ulong uid, int x = 0, int y = 0) =>
            new() { Action = action, Source = uid, X = x, Y = y };

        public InventoryRequest Draw(ref ItemBook book, bool open, bool effectsOpen, Health hp, Mana mana,
            RaidSnapshot raid, Vector3 goal, int remaining, ActiveWeapon weapon, ConsumableUse use,
            HoldProgress hold, ContainerAccess view, DynamicBuffer<InventoryItem> items, DynamicBuffer<BeltSlot> belt,
            DynamicBuffer<SearchProgress> external, DynamicBuffer<ItemAffix> revealed, DynamicBuffer<NearbyLoot> markers, DynamicBuffer<ItemAffix> properties, string result, uint version, StatBlock stats,
            WeaponState hands, CombatKitRef kit, float walk, DynamicBuffer<SkillSlot> skills)
        {
            canvas.enabled = true;
            images = texts = 0;
            if (panel != null)
            {
                if (effectsOpen || raid.Finished || raid.Phase == RaidPhase.Transit) panel.Hide();
                else
                {
                    var input = panel.Draw(ref book,version,open,Pending,result,hp,mana,stats,hands,kit,
                        walk,skills,view,items,external,revealed,properties);
                    if (open) { Finish(); return input; }
                }
            }
            var pointer = Mouse.current;
            click = pointer != null && pointer.leftButton.wasPressedThisFrame;
            right = pointer != null && pointer.rightButton.wasPressedThisFrame;
            if (pointer != null && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform,
                    pointer.position.ReadValue(), canvas.worldCamera, out var local)) mouse = new Vector2(local.x+640,360-local.y);
            InventoryRequest request = default;
            if (view.Number != container) { page = 0; container = view.Number; }
            Box(48,628,275,68,Ink);
            Label(62,631,246,27,$"Здоровье  {Mathf.CeilToInt(hp.Value)} / {hp.Max:0}",16,Paper);
            Box(62,662,246,8,Tile);
            Box(62,662,246*Mathf.Clamp01(hp.Value/Mathf.Max(1,hp.Max)),8,new Color(.79f,.24f,.2f));
            Box(62,677,246*Mathf.Clamp01(mana.Value/Mathf.Max(1,mana.Max)),5,new Color(.22f,.62f,.85f));
            if (!open)
            {
                selected = 0;
                if (raid.Floor > 0)
                {
                    string clock = raid.Phase switch
                    {
                        RaidPhase.Transit => "Спуск…",
                        RaidPhase.Extracted => "Выход",
                        RaidPhase.Expired => "Время вышло",
                        RaidPhase.Defeated => "Отряд погиб",
                        RaidPhase.Running => raid.DurationTicks > 0 ? $"{remaining/60:00}:{remaining%60:00}" : "Без таймера",
                        _ => "Ожидание"
                    };
                    Box(48,24,268,42,Ink);
                    Box(48,24,3,42,Gold);
                    Label(64,29,79,31,$"Этаж {raid.Floor}",16,Gold);
                    Label(139,29,108,31,clock,19,Paper,true);
                    Label(246,29,58,31,$"{raid.Alive}/{raid.Members}",15,Muted,true);
                }
                // The effects panel owns the right edge. Keep only vitals and raid time.
                if (effectsOpen) { Finish(); return request; }
                if (raid.Finished || raid.Phase == RaidPhase.Transit)
                {
                    string outcome = raid.Phase switch
                    {
                        RaidPhase.Transit => "Переход на следующий этаж",
                        RaidPhase.Extracted => "Эвакуация завершена",
                        RaidPhase.Expired => "Время вышло",
                        _ => "Отряд погиб"
                    };
                    Box(437,298,406,62,Ink);
                    Label(445,305,390,48,outcome,22,Gold,true);
                    Finish();
                    return request;
                }
                if (raid.Outside)
                {
                    Box(488,26,304,38,Ink);
                    Label(488,26,304,38,"Вне зоны · идёт урон",17,Gold,true);
                }
                if (raid.Phase == RaidPhase.Running && raid.Gates > 0)
                {
                    var offset = goal-camera.transform.position;
                    float distance = new Vector2(offset.x,offset.z).magnitude;
                    string verb = raid.Floor == 3 ? "Эвакуация" : "Спуск";
                    var direction = camera.transform.InverseTransformDirection(offset);
                    string turn = direction.z < 0 ? "позади" : Mathf.Abs(direction.x) < direction.z*.25f
                        ? "впереди" : direction.x < 0 ? "слева" : "справа";
                    string prompt = raid.Held >= raid.Required && raid.Waiting > 0 ? "Удерживайте G · ждём отряд" :
                        distance <= 2.45f ? verb+" · удерживайте G" : $"{verb} {turn} · {distance:0} м";
                    Box(458,548,364,38,Ink);
                    Label(458,548,364,34,prompt,17,Gold,true);
                    if (raid.Held > 0) Box(458,583,364f*raid.Held/raid.Required,3,Gold);
                }
                foreach (var marker in markers)
                {
                    Vector3 pos = camera.WorldToViewportPoint((Vector3)marker.Position + Vector3.up * .5f);
                    if (pos.z <= 0 || pos.x < 0 || pos.x > 1 || pos.y < .1f || pos.y > .95f) continue;
                    string kind = marker.Kind == ContainerKind.Chest ? (marker.Open ? "Открытый сундук" : "Сундук")
                        : marker.Kind == ContainerKind.Corpse ? "Обыскать" : "Подобрать";
                    var area = ((RectTransform)canvas.transform).rect;
                    float x = 640 + (pos.x-.5f)*area.width, y = 360 - (pos.y-.5f)*area.height;
                    Box(x-95,y-15,190,30,Ink);
                    Label(x-95,y-15,190,30,"G   " + kind,16,Gold,true);
                }
                Label(630,350,20,20,"+",19,Paper,true);
                if (hold.Ticks > 0 && view.Number == 0) Box(575,383,130*Mathf.Clamp01(hold.Ticks/36f),4,Gold);
            }
            Box(935,628,297,68,Ink);
            Label(950,635,261,23,weapon.Set == 0 ? "Оружие I" : "Оружие II",17,Gold);
            Label(950,660,261,25,"Tab   Сумка     G   Взаимодействие",15,Paper);
            for (int n = 0; panel == null && n < 6; n++)
            {
                int x = 431 + n * 70;
                ulong uid = 0;
                foreach (var slot in belt) if (slot.Slot == n) uid = slot.Uid;
                Box(x,628,66,68,Over(x,628,66,68) && open ? Tile : Ink);
                Label(x+6,630,56,19,(n/3+3) + "." + (n%3+1),14,Gold);
                foreach (var row in items)
                    if (row.Uid == uid) Label(x+4,649,58,43,book.Lookup(row.Item).Name.ToString(),13,Paper,true);
                if (!open || !Over(x,628,66,68)) continue;
                if (click && uid != 0) selected = uid;
                if (right && uid != 0) request = Action(InventoryAction.Use,uid);
                if (click && uid == 0 && selected != 0) request = Action(InventoryAction.Belt,selected,n);
            }
            string message = use.Uid != 0 ? $"Лечение   {use.Remaining/(float)SliceRoom.Hz:0.0} с" : Pending ? "Ожидание ответа" : result;
            if (!string.IsNullOrEmpty(message))
            {
                Box(491,588,298,30,Ink);
                Label(495,588,290,30,message,16,Gold,true);
            }
            if (!open) { Finish(); return request; }

            Box(50,84,630,496,Ink);
            Box(50,84,630,3,Gold);
            Label(Left,100,390,40,"Походная сумка",29,Paper);
            Label(550,105,98,28,"10 × 5",16,Gold,true);
            Label(Left,141,558,34,"Выберите предмет и ячейку. Для пояса нажмите пустой слот внизу.",15,Muted);
            for (int y = 0; y < 5; y++)
            for (int x = 0; x < 10; x++) Box(Left+x*Cell,Top+y*Cell,Cell-3,Cell-3,Tile);

            int slotCount = 0;
            InventoryItem current = default;
            bool hit = false;
            foreach (var item in items)
            {
                if (item.X == -1) { ++slotCount; continue; }
                if (item.X >= 10) continue;
                int x = Left+item.X*Cell, y = Top+item.Y*Cell, w = item.Width*Cell-3, h = item.Height*Cell-3;
                var color = Tiers[Mathf.Clamp(item.Rarity,0,5)];
                bool over = Over(x,y,w,h);
                Box(x,y,w,h,selected == item.Uid ? new Color(.36f,.29f,.19f) : Color.Lerp(Tile,color,over ? .35f : .11f));
                Box(x,y,w,3,color);
                string name = book.Lookup(item.Item).Name.ToString();
                Label(x+4,y+4,w-8,h-8,name+(item.Count > 1 ? " ×"+item.Count : ""),15,Paper,true);
                if (over && (click || right))
                {
                    hit = true;
                    if (right) request = Action(InventoryAction.Use,item.Uid);
                    else if (selected == 0 || selected == item.Uid) selected = selected == item.Uid ? 0 : item.Uid;
                    else
                    {
                        bool merge = false;
                        foreach (var src in items) if (src.Uid == selected && src.Item == item.Item && item.Limit > 1) merge = true;
                        request = Action(merge ? InventoryAction.Merge : InventoryAction.Swap,selected,item.X,item.Y);
                        request.Target = item.Uid;
                    }
                }
            }
            foreach (var row in items) if (row.Uid == selected) current = row;
            if (current.Uid == 0) selected = 0;
            if (!hit && click && selected != 0 && Over(Left,Top,10*Cell,5*Cell))
            {
                bool split = Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed && current.Count > 1;
                request = Action(split ? InventoryAction.Split : InventoryAction.Move,selected,
                    (int)(mouse.x-Left)/Cell,(int)(mouse.y-Top)/Cell);
                if (split) request.Amount = current.Count/2;
            }
            if (current.Uid != 0)
            {
                var spec = book.Lookup(current.Item);
                int count = 0;
                foreach (var prop in properties) if (prop.Uid == current.Uid) ++count;
                Label(Left,480,555,32,$"{spec.Name}   ×{current.Count}     {Ranks[current.Rarity]}     Свойств  {count}",17,Gold);
                if (spec.Slot > 0 && current.X >= 0 && Button(Left,522,148,"Экипировать"))
                    request = Action(InventoryAction.Equip,selected);
                if (spec.Heal > 0 && Button(Left,522,148,"Использовать")) request = Action(InventoryAction.Use,selected);
                if (current.X >= 0 && Button(240,522,136,"Выбросить")) request = Action(InventoryAction.Drop,selected);
                if (current.X >= 0 && view.Kind == ContainerKind.Chest && Button(390,522,160,"В сундук"))
                    request = Action(InventoryAction.Store,selected,-1,-1);
            }
            else Label(Left,490,562,48,"Shift + ячейка   Разделить стопку      ПКМ   Применить",16,Muted);
            Box(702,84,525,496,Ink);
            Box(702,84,525,3,Gold);
            string title = view.Number == 0 ? "Снаряжение" : view.Kind == ContainerKind.Chest ? "Сундук"
                : view.Kind == ContainerKind.Ground ? "На земле" : "Обыск";
            Label(730,100,350,40,title,29,Paper);
            int length = view.Number == 0 ? slotCount : external.Length;
            page = Mathf.Clamp(page,0,Mathf.Max(0,(length-1)/7));
            Label(730,143,450,28,view.Number == 0 ? "Выберите вещь, затем место в сумке" : "Нажмите на найденную вещь, чтобы забрать",15,Muted);
            int index = 0;
            if (view.Number == 0)
            {
                foreach (var row in items)
                    if (row.X == -1 && Row(index++,book.Lookup(row.Item),row.Rarity,row.Count)) selected = row.Uid;
                if (length == 0) Label(730,192,455,42,"Нет надетых вещей из сумки",17,Muted);
            }
            else
            {
                foreach (var row in external)
                    if (Row(index++,book.Lookup(row.Item),row.Rarity,row.Count)) request = Action(InventoryAction.Take,row.Uid,-1,-1);
                if (length == 0) Label(730,192,455,42,"Пока ничего не найдено",17,Muted);
            }
            if (page > 0 && Button(730,530,99,"Назад")) --page;
            if (length > (page+1)*7 && Button(1085,530,110,"Далее")) ++page;
            if (request.Source != 0) selected = 0;
            Finish();
            return request;
        }

        private bool Row(int index, ItemSpec spec, int rarity, int count)
        {
            int row = index - page * 7;
            if (row < 0 || row >= 7) return false;
            int y = 185 + row*48;
            bool over = Over(730,y,466,43);
            Box(730,y,466,43,over ? new Color(.27f,.26f,.23f) : Tile);
            Box(730,y,4,43,Tiers[rarity]);
            Label(745,y,254,43,spec.Name.ToString(),17,Paper);
            Label(1001,y,139,43,Ranks[rarity],15,Tiers[rarity]);
            Label(1146,y,44,43,"×"+count,15,Gold);
            return click && over;
        }
    }
}
