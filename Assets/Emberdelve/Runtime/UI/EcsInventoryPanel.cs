using System.Collections.Generic;
using Emberdelve.Components;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Stats;
using Unity.Entities;
using Object = UnityEngine.Object;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Emberdelve.UI
{
    // Presentation only. Inventory contents, item identity, search order and transfers belong to ECS.
    internal sealed class EcsInventoryPanel : IRaidInventoryPanel
    {
        private enum Area { Bag, Gear, Belt, Loot, Ground, Panel }
        private struct Hit
        {
            public Rect Rect;
            public Area Area;
            public int X, Y;
            public ulong Uid;
            public Image Icon;
            public string Tip;
        }

        private static readonly Vector2 Center = Vector2.one * .5f;
        private static readonly Color Cell = new(.13f,.12f,.11f);
        private const float EquipmentScale = .85f;
        private static readonly Color Paper = new(.92f,.86f,.72f);
        private const float Step = LootPanelStyle.Step;
        private readonly Camera camera;
        private readonly RectTransform canvas, hotbar;
        private readonly CharacterClassData hero;
        private readonly ItemCatalog catalog;
        private readonly List<Hit> hits = new();
        private readonly Dictionary<ulong,float> reveals = new();
        private readonly string[] gear = new string[14];
        private RectTransform root, content, tooltip;
        private CharacterSidebar sidebar;
        private RectTransform tabs, statsPane;
        private Image bagTab, characterTab;
        private Text header;
        private CharacterStatsView statsView;
        private int usedCells;
        private Text hint, details;
        private uint bag, number, revision;
        private int found, count;
        private bool dirty = true;
        private ulong selected;
        private Vector2 press;
        private Image drag;
        private float left, nextStats;
        private uint statsVersion;
        private bool hadShield;
        private int lastSet;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => HudBindSystem.CreatePanel = (parent,cam,items,hero) =>
            new EcsInventoryPanel((RectTransform)parent,cam,(ItemCatalog)items,(CharacterClassData)hero);

        private EcsInventoryPanel(RectTransform parent, Camera cam, ItemCatalog items, CharacterClassData character)
        {
            canvas = parent;
            camera = cam;
            catalog = items;
            hero = character;
            hotbar = Group(parent,"Quick slots");
        }

        private static RectTransform Group(Transform parent,string name)
        {
            var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private static Image Box(Transform parent,string name,Vector2 size,Vector2 at)
        {
            var box = UiFactory.CreateImage(parent,name,LootPanelStyle.Ink,size,at,Center,Center);
            box.raycastTarget = false;
            return box;
        }

        private static Text Label(Transform parent,string caption,Vector2 at,Vector2 size,int font = 15)
        {
            var label = UiFactory.CreateText(parent,"Label",caption,font,Paper,TextAnchor.MiddleCenter);
            label.rectTransform.anchoredPosition = at;
            label.rectTransform.sizeDelta = size;
            label.raycastTarget = false;
            return label;
        }

        private static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; --i)
            {
                var old = parent.GetChild(i).gameObject;
                old.SetActive(false);
                Object.Destroy(old);
            }
        }

        public void Hide()
        {
            if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            if (hotbar.gameObject.activeSelf) hotbar.gameObject.SetActive(false);
            selected = 0;
        }

        private void Build()
        {
            root = Group(canvas,"Inventory");
            sidebar = Group(root,"Character").gameObject.AddComponent<CharacterSidebar>();
            sidebar.BuildReplicated(hero);
            content = Group(root,"Contents");
            hint = Label(root,"",Vector2.zero,new Vector2(498,32),14);
            BuildCharacterTab();
            var tip = Box(root,"Tooltip",new Vector2(300,220),Vector2.zero);
            LootPanelStyle.Frame(tip,LootPanelStyle.Gold);
            tooltip = tip.rectTransform;
            details = Label(tooltip,"",Vector2.zero,new Vector2(274,204));
            details.supportRichText = true;
            details.alignment = TextAnchor.MiddleLeft;
            details.horizontalOverflow = HorizontalWrapMode.Wrap;
            details.resizeTextForBestFit = true;
            details.resizeTextMinSize = 10;
            details.resizeTextMaxSize = 15;
            drag = Box(root,"Held item",new Vector2(54,54),Vector2.zero);
            drag.preserveAspect = true;
            drag.color = Color.white;
        }

        private void BuildCharacterTab()
        {
            tabs = Group(root,"InventoryTabs");
            var size = new Vector2(92,26);
            bagTab = Box(tabs,"TabBag",size,new Vector2(-198,296));
            characterTab = Box(tabs,"TabCharacter",size,new Vector2(-96,296));
            Label(bagTab.transform,"BAG",Vector2.zero,size);
            Label(characterTab.transform,"CHARACTER",Vector2.zero,size);
            header = Label(tabs,"",new Vector2(100,296),new Vector2(278,26),18);
            header.alignment = TextAnchor.MiddleRight;
            var pane = Box(tabs,"StatsPane",new Vector2(488,580),new Vector2(0,-21));
            pane.color = new Color(.075f,.07f,.062f);
            statsPane = pane.rectTransform;
            var rows = Group(statsPane,"StatsGroup");
            rows.anchoredPosition = new Vector2(-228,268);
            rows.localScale = Vector3.one * 1.13f;
            statsView = new CharacterStatsView(rows,403);
            SelectTab(false);
        }

        private void SelectTab(bool character)
        {
            selected = 0;
            statsPane.gameObject.SetActive(character);
            hint.gameObject.SetActive(!character);
            var active = new Color(.3f,.23f,.12f);
            bagTab.color = character ? Cell : active;
            characterTab.color = character ? active : Cell;
            header.text = character ? string.Empty : $"INVENTORY   {usedCells}/50";
        }

        private static Vector2 Belt(int n) => new((n < 3 ? -184 : 80) + n%3*52,18);
        private static Vector2 Slot(int n) => LootPanelStyle.SlotPosition((EquipmentSlot)n)*EquipmentScale + Vector2.up*40;
        private static Vector2 Size(int w,int h) => new(w*Step-2,h*Step-2);
        private static Vector2 Grid(int x,int y,int w,int h,float top) =>
            new((x + w*.5f - 5)*Step,top - (y + h*.5f)*Step);

        private void Target(Area area,int x,int y,Vector2 at,Vector2 size,Image icon = null,ulong uid = 0,string tip = null)
        {
            hits.Add(new Hit { Area=area, X=x, Y=y, Uid=uid, Tip=tip, Icon=icon, Rect=new Rect(at-size*.5f,size) });
        }

        private void Panel(float x,string caption)
        {
            var panel = Box(content,caption,new Vector2(LootPanelStyle.Width,LootPanelStyle.Height),new Vector2(x,0));
            LootPanelStyle.Panel(panel);
            // Register the background first so empty margins never count as a floor drop.
            Target(Area.Panel,0,0,panel.rectTransform.anchoredPosition,panel.rectTransform.sizeDelta);
            if (caption != "Inventory")
                DungeonUiStyle.Heading(Label(panel.transform,caption,new Vector2(0,296),new Vector2(470,36),21));
        }

        private void GridCells(Area area,float origin,float top,int width,int height)
        {
            for (int y=0;y<height;y++)
            for (int x=0;x<width;x++)
            {
                var at = new Vector2(origin,0)+Grid(x,y,1,1,top);
                Box(content,"Cell",Size(1,1),at).color = Cell;
                Target(area,x,y,at,Vector2.one*Step);
            }
        }

        private Image Decorate(Transform parent,ItemData item,Vector2 at,Vector2 size,int amount,Color tier)
        {
            var image = Box(parent,item ? item.itemId : "Item",size,at);
            LootPanelStyle.Decorate(image,item);
            if (item && item.IsEquippable) LootPanelStyle.Frame(image,tier);
            if (amount > 1)
                Label(image.transform,amount.ToString(),new Vector2(0,2),size-Vector2.one*4,14).alignment = TextAnchor.LowerRight;
            return image;
        }

        private void Tile(ref ItemBook book,InventoryItem row,Area area,Vector2 at,Vector2 size,DynamicBuffer<ItemAffix> properties)
        {
            var spec = book.Lookup(row.Item);
            string id = spec.Key.ToString();
            catalog.TryResolveItem(id,out var item,out _);
            var tier = ItemTooltip.RarityColor((AffixRarity)row.Rarity);
            var icon = Decorate(content,item,at,size,row.Count,tier);
            var model = item ? ItemTooltip.ForDefinition(item) : null;
            if (model != null && item.IsEquippable)
            {
                model.HasRarity = true;
                model.Rarity = (AffixRarity)row.Rarity;
                model.RarityName = ItemTooltip.RarityName((AffixRarity)row.Rarity);
                model.RarityColor = tier;
                foreach (var affix in properties)
                    if (affix.Uid == row.Uid)
                        model.AddAffix(affix.Property, affix.Stat, affix.Value);
            }
            Target(area,row.X,row.Y,at,size,icon,row.Uid,model?.ToRichText(out _) ?? spec.Name.ToString());
            if (area == Area.Gear) gear[row.Y] = id;
            if (area != Area.Loot) return;
            if (!reveals.TryGetValue(row.Uid,out var start))
            {
                reveals[row.Uid] = start = Time.unscaledTime;
            }
            if (Time.unscaledTime-start < LootRevealPop.FlashSeconds) LootRevealPop.Play(icon.rectTransform,tier,start);
        }

        private void Rebuild(ref ItemBook book,ContainerAccess view,DynamicBuffer<InventoryItem> items,
            DynamicBuffer<SearchProgress> external,DynamicBuffer<ItemAffix> revealed,DynamicBuffer<ItemAffix> properties)
        {
            Clear(content);
            hits.Clear();
            System.Array.Clear(gear,0,gear.Length);
            left = view.Number == 0 ? 190 : -80;
            Vector2 origin = new(left,0);
            ((RectTransform)sidebar.transform).anchoredPosition = origin+Vector2.left*450;
            hint.rectTransform.anchoredPosition = origin+Vector2.down*297;
            Panel(left,"Inventory");
            GridCells(Area.Bag,left,-18,10,5);
            for (int n=1;n<=13;n++)
            {
                Vector2 pos = origin+Slot(n), size = LootPanelStyle.SlotSize((EquipmentSlot)n);
                var slot = Box(content,"Equipment",size,pos);
                slot.rectTransform.localScale = Vector3.one*EquipmentScale;
                LootPanelStyle.Decorate(slot,null);
                LootPanelStyle.EmptySlot(slot,(EquipmentSlot)n);
                size *= EquipmentScale;
                Target(Area.Gear,n,0,pos,size);
            }
            for (int n=0;n<6;n++)
            {
                var pos = origin+Belt(n);
                var tile = Box(content,"Belt",Size(1,1),pos);
                tile.color = Cell;
                LootPanelStyle.Frame(tile,LootPanelStyle.Gold);
                Label(tile.transform,(n/3+3) + "." + (n%3+1),Vector2.zero,Size(1,1));
                Target(Area.Belt,n,0,pos,Size(1,1));
            }
            Label(content,"DROP",origin+Vector2.up*18,new Vector2(90,40));
            Target(Area.Ground,0,0,origin+Vector2.up*18,new Vector2(90,40));
            foreach (var row in items)
            {
                if (row.X == -1 && row.Y >= 1 && row.Y <= 13)
                    Tile(ref book,row,Area.Gear,origin+Slot(row.Y),LootPanelStyle.SlotSize((EquipmentSlot)row.Y)*EquipmentScale,properties);
                else if (row.X >= 10)
                    Tile(ref book,row,Area.Belt,origin+Belt(row.X-10),Size(1,1),properties);
                else if (row.X >= 0)
                    Tile(ref book,row,Area.Bag,origin+Grid(row.X,row.Y,row.Width,row.Height,-18),Size(row.Width,row.Height),properties);
            }
            sidebar.SetAppearance(gear);
            tabs.anchoredPosition = origin;
            usedCells = 0;
            foreach (var item in items)
                if (item.X >= 0 && item.X < 10) usedCells += item.Width * item.Height;
            header.text = statsPane.gameObject.activeSelf ? string.Empty : $"INVENTORY   {usedCells}/50";
            if (view.Number == 0) return;
            float other = left+540;
            Panel(other,view.Kind == ContainerKind.Chest ? "Сундук" : view.Kind == ContainerKind.Corpse ? "Обыск" : "На земле");
            GridCells(Area.Loot,other,235,view.Width,Mathf.Min(view.Height,6));
            foreach (var entry in external)
            {
                var row = new InventoryItem { Uid=entry.Uid, X=entry.X, Y=entry.Y, Width=entry.Width,
                    Height=entry.Height, Count=entry.Count, Item=entry.Item, Rarity=entry.Rarity };
                // Corpse gear is serialized below the five backpack rows, spaced five rows per slot.
                bool slot = view.Kind == ContainerKind.Corpse && row.Y >= 5;
                int index = row.Y == 5 ? row.X : 6+(row.Y-6)/5;
                var pos = slot ? Grid(index%10,index/10,1,1,-82) : Grid(row.X,row.Y,row.Width,row.Height,235);
                Tile(ref book,row,Area.Loot,new Vector2(other,0)+pos,slot ? Size(1,1) : Size(row.Width,row.Height),revealed);
            }
            Label(content,"ЛКМ  ·  Забрать       Перетаскивание  ·  Выбрать место",new Vector2(other,-287),new Vector2(488,38));
        }

        public InventoryRequest Draw(ref ItemBook book,uint version,bool open,bool pending,string feedback,
            Health hp,Mana mana,StatBlock stats,WeaponState hands,CombatKitRef kit,
            float walk,DynamicBuffer<Components.SkillSlot> skills,ContainerAccess view,DynamicBuffer<InventoryItem> items,
            DynamicBuffer<SearchProgress> external,DynamicBuffer<ItemAffix> revealed,DynamicBuffer<ItemAffix> properties)
        {
            if (version != bag || count != items.Length || dirty)
            {
                Clear(hotbar);
                // Keep backgrounds, key numbers and icons in one layer, in draw order.
                for (int n=0;n<6;n++)
                {
                    var pos = new Vector2(-176+n*70,-302);
                    var slot = Box(hotbar,"Quick slot",new Vector2(66,68),pos);
                    slot.color = LootPanelStyle.Ink;
                    var numberLabel = Label(slot.transform,(n/3+3) + "." + (n%3+1),new Vector2(-21,22),new Vector2(18,19),14);
                    numberLabel.color = LootPanelStyle.Gold;
                }
                foreach (var row in items)
                {
                    if (row.X < 10) continue;
                    catalog.TryResolveItem(book.Lookup(row.Item).Key.ToString(),out var item,out _);
                    Decorate(hotbar,item,new Vector2(-176+(row.X-10)*70,-311),new Vector2(48,40),row.Count,LootPanelStyle.Gold);
                }
                bag = version;
                count = items.Length;
                dirty = false;
                selected = 0;
                revision = uint.MaxValue;
            }
            if (hotbar.gameObject.activeSelf == open) hotbar.gameObject.SetActive(!open);
            if (!open)
            {
                if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
                selected = 0;
                return default;
            }

            if (!root) Build();
            bool opening = !root.gameObject.activeSelf;
            if (opening) { root.gameObject.SetActive(true); SelectTab(false); }
            float scale = Mathf.Min(1,canvas.rect.width/(view.Number == 0 ? 920 : 1480),canvas.rect.height/680);
            root.localScale = Vector3.one*scale;
            if (number != view.Number || opening) { reveals.Clear(); selected = 0; }
            if (opening || number != view.Number || revision != view.Version || found != external.Length || hits.Count == 0)
            {
                number = view.Number;
                revision = view.Version;
                found = external.Length;
                Rebuild(ref book,view,items,external,revealed,properties);
            }
            hint.text = pending ? "Ожидание ответа" : !string.IsNullOrEmpty(feedback) ? feedback :
                "ПКМ  ·  перенести     Shift  ·  разделить     Q  ·  выбросить";
            if (!kit.Value.IsCreated) return default;
            ref var profile = ref kit.Value.Value;
            int set = hands.Set;
            bool ranged = hands.Weapon == profile.Bow;
            bool shield = !ranged && !hands.Unshielded && profile.HasShield;
            if (Time.unscaledTime >= nextStats || opening || version != statsVersion || shield != hadShield || set != lastSet)
            {
                nextStats = Time.unscaledTime+.2f;
                statsVersion = version;
                hadShield = shield;
                lastSet = set;
                var bonus = AttributeBonuses.None;
                string weaponName = "Fists";
                foreach (var row in items)
                {
                    if (row.X != -1 || (row.Y <= 2 && set != 0) || (row.Y >= 12 && set == 0) ||
                        ((row.Y == 2 || row.Y == 13) && !shield)) continue;
                    var worn = book.Lookup(row.Item);
                    if (row.Y == (set == 0 ? 1 : 12)) weaponName = worn.Name.ToString();
                    bonus = bonus.Plus(worn.Attributes);
                    foreach (var mod in properties)
                    {
                        if (mod.Uid != row.Uid || (uint)mod.Stat >= 6) continue;
                        int k = mod.Stat, n = (int)mod.Value;
                        bonus = bonus.Plus(new AttributeBonuses(k==0?n:0,k==1?n:0,k==2?n:0,k==3?n:0,k==4?n:0,k==5?n:0));
                    }
                }
                var attributes = new AttributeSnapshot(profile.BaseAttributes,bonus);
                sidebar.SetDetails(attributes.Effective,hp.Value,hp.Max,mana.Value,mana.Max,stats.Armor);
                sidebar.SetSkills(ref profile,skills,ranged);
                statsView.RefreshReplicated(attributes,hp,mana,stats,hands,ref profile,walk,weaponName);
            }
            tooltip.gameObject.SetActive(false);
            drag.enabled = false;
            var mouse = Mouse.current;
            if (mouse == null || scale <= 0f) return default;
            // Inventory is a centred screen canvas. With a target texture its plane
            // follows the camera at the near clip. A world-space ray through last
            // frame's canvas can miss a tab as the owner's eyes move between ticks.
            Rect pixels = camera ? camera.pixelRect : new Rect(0,0,Screen.width,Screen.height);
            if (pixels.width <= 0 || pixels.height <= 0) return default;
            Vector2 point = (mouse.position.ReadValue() - pixels.center) / pixels.size * canvas.rect.size / scale;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                var tabPoint = point - tabs.anchoredPosition;
                bool character = characterTab.rectTransform.rect.Contains(tabPoint - characterTab.rectTransform.anchoredPosition);
                if (character || bagTab.rectTransform.rect.Contains(tabPoint - bagTab.rectTransform.anchoredPosition))
                {
                    SelectTab(character);
                    return default;
                }
            }
            // The server serializes item transfers, not local page changes.
            if (pending) return default;
            Hit target = default, source = default;
            bool over = false;
            for (int i=hits.Count-1;i>=0;i--)
            {
                var cell = hits[i];
                if (statsPane.gameObject.activeSelf && cell.Area != Area.Loot) continue;
                if (selected != 0 && cell.Uid == selected) source = cell;
                if (!over && cell.Rect.Contains(point)) { target = cell; over = true; }
            }
            // Q always acts on the hovered personal slot, even after click-to-carry.
            if (target.Uid != 0 && target.Area != Area.Loot && Keyboard.current != null &&
                Keyboard.current.qKey.wasPressedThisFrame)
            {
                selected = 0;
                return Command(InventoryAction.Drop,target.Uid);
            }
            if (target.Uid != 0 && selected == 0)
            {
                var area = canvas.rect.size*.5f/scale;
                tooltip.anchoredPosition = new Vector2(Mathf.Clamp(point.x+(point.x > 0 ? -170 : 170),-area.x+155,area.x-155),
                    Mathf.Clamp(point.y,-area.y+115,area.y-115));
                details.text = target.Tip;
                tooltip.gameObject.SetActive(true);
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    if (target.Area == Area.Loot) return Command(InventoryAction.Take,target.Uid,-1,-1);
                    if (Keyboard.current != null && Keyboard.current.shiftKey.isPressed)
                        return Command(InventoryAction.Drop,target.Uid);
                    if (view.Kind == ContainerKind.Chest && target.Area == Area.Bag)
                        return Command(InventoryAction.Store,target.Uid,-1,-1);
                    int at = InventorySlots.Index(items,target.Uid);
                    if (at < 0) return default;
                    var spec = book.Lookup(items[at].Item);
                    if (target.Area == Area.Bag && spec.BeltLimit >= items[at].Count)
                    {
                        int occupied = 0;
                        foreach (var stack in items)
                        {
                            if (stack.X < 10) continue;
                            if (stack.Item == items[at].Item && stack.Count < spec.BeltLimit)
                                return Command(InventoryAction.Belt,target.Uid,stack.X-10);
                            occupied |= 1 << (stack.X-10);
                        }
                        for (int n=0;n<6;n++) if ((occupied & (1 << n)) == 0) return Command(InventoryAction.Belt,target.Uid,n);
                    }
                    if (target.Area == Area.Bag && spec.Heal > 0) return default;
                    if (target.Area == Area.Bag && spec.Slot > 0) return Command(InventoryAction.Equip,target.Uid);
                    if (target.Area == Area.Gear || target.Area == Area.Belt)
                        return Unequip(items,items[at]);
                }
            }
            if (selected == 0 && mouse.leftButton.wasPressedThisFrame)
            {
                selected = target.Uid;
                press = point;
                return default;
            }
            if (selected == 0) return default;
            if (source.Uid == 0 || mouse.rightButton.wasPressedThisFrame)
            {
                selected = 0;
                return default;
            }
            bool moved = (point-press).sqrMagnitude > 25;
            if (!mouse.leftButton.wasPressedThisFrame && !(mouse.leftButton.wasReleasedThisFrame && (moved || source.Area == Area.Loot)))
            {
                var art = source.Icon.transform.Find("ItemIcon");
                if (art)
                {
                    drag.enabled = true;
                    drag.sprite = art.GetComponent<Image>().sprite;
                    drag.rectTransform.anchoredPosition = point;
                }
                return default;
            }
            selected = 0;
            if (source.Area == Area.Loot)
            {
                if (!moved && target.Uid == source.Uid) return Command(InventoryAction.Take,source.Uid,-1,-1);
                if (over && target.Area == Area.Bag) return Command(InventoryAction.Take,source.Uid,target.X,target.Y);
                return default;
            }
            if (!over || target.Area == Area.Ground) return Command(InventoryAction.Drop,source.Uid);
            if (target.Area == Area.Panel || target.Uid == source.Uid) return default;
            if (target.Area == Area.Loot)
                return view.Kind == ContainerKind.Chest ? Command(InventoryAction.Store,source.Uid,target.X,target.Y) : default;
            if (target.Area == Area.Belt) return Command(InventoryAction.Belt,source.Uid,target.Uid == 0 ? target.X : target.X-10);
            if (target.Area == Area.Gear) return Command(InventoryAction.Equip,source.Uid,target.Uid == 0 ? target.X : target.Y);
            int index = InventorySlots.Index(items,source.Uid);
            if (index < 0) return default;
            var rowFrom = items[index];
            if (target.Uid != 0)
            {
                int to = InventorySlots.Index(items,target.Uid);
                if (to < 0) return default;
                bool merge = items[to].Item == rowFrom.Item && rowFrom.Limit > 1;
                var swap = Command(merge ? InventoryAction.Merge : InventoryAction.Swap,source.Uid,target.X,target.Y);
                swap.Target = target.Uid;
                return swap;
            }
            bool split = Keyboard.current != null && rowFrom.Count > 1 &&
                         (Keyboard.current.shiftKey.isPressed || Keyboard.current.ctrlKey.isPressed);
            var move = Command(split ? InventoryAction.Split : InventoryAction.Move,source.Uid,target.X,target.Y);
            if (split) move.Amount = rowFrom.Count/2;
            return move;
        }

        private static InventoryRequest Unequip(DynamicBuffer<InventoryItem> items, InventoryItem row)
        {
            for (int y=0;y<=5-row.Height;y++)
            for (int x=0;x<=10-row.Width;x++)
            {
                bool fits = true;
                var rect = new RectInt(x,y,row.Width,row.Height);
                foreach (var item in items)
                    if (item.X >= 0 && item.X < 10 && rect.Overlaps(new RectInt(item.X,item.Y,item.Width,item.Height)))
                    { fits = false; break; }
                if (fits) return Command(InventoryAction.Move,row.Uid,x,y);
            }
            return default;
        }

        private static InventoryRequest Command(InventoryAction action,ulong uid,int x=0,int y=0) =>
            new() { Action=action, Source=uid, X=x, Y=y };
    }
}
