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
            public int X, Y, Width, Height;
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
            // Cover the equipment up to the tab strip, including the weapon slot borders.
            float top = bagTab.rectTransform.anchoredPosition.y - size.y * .5f;
            const float bottom = -311;
            var pane = Box(tabs,"StatsPane",new Vector2(488,top-bottom),new Vector2(0,(top+bottom)*.5f));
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

        private void Target(Area area,int x,int y,Vector2 at,Vector2 size,Image icon = null,ulong uid = 0,string tip = null,
            int width = 1,int height = 1)
        {
            hits.Add(new Hit { Area=area, X=x, Y=y, Width=width, Height=height, Uid=uid, Tip=tip,
                Icon=icon, Rect=new Rect(at-size*.5f,size) });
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
            bool grid = area == Area.Bag || (area == Area.Loot && row.X >= 0 && row.X < 10);
            Target(area,row.X,row.Y,at,grid ? size+Vector2.one*2 : size,icon,row.Uid,
                model?.ToRichText(out _) ?? spec.Name.ToString(),row.Width,row.Height);
            if (area == Area.Gear) gear[row.Y] = id;
            if (area != Area.Loot) return;
            if (!reveals.TryGetValue(row.Uid,out var start))
            {
                reveals[row.Uid] = start = Time.unscaledTime;
            }
            if (Time.unscaledTime-start < LootRevealPop.FlashSeconds) LootRevealPop.Play(icon.rectTransform,tier,start);
        }

        // A fallen player or rival keeps the same silhouette and pockets as the owner.
        // Only revealed items are targets on the right, never the empty equipment frames.
        private void Loadout(Vector2 origin,bool loot)
        {
            GridCells(loot ? Area.Loot : Area.Bag,origin.x,-18,10,5);
            for (int n=1;n<=13;n++)
            {
                Vector2 pos = origin+Slot(n), size = LootPanelStyle.SlotSize((EquipmentSlot)n);
                var slot = Box(content,"Equipment",size,pos);
                slot.rectTransform.localScale = Vector3.one*EquipmentScale;
                LootPanelStyle.Decorate(slot,null);
                LootPanelStyle.EmptySlot(slot,(EquipmentSlot)n);
                size *= EquipmentScale;
                if (!loot) Target(Area.Gear,-1,n,pos,size);
            }
            for (int n=0;n<6;n++)
            {
                var pos = origin+Belt(n);
                var tile = Box(content,"Belt",Size(1,1),pos);
                tile.color = Cell;
                LootPanelStyle.Frame(tile,LootPanelStyle.Gold);
                Label(tile.transform,(n/3+3) + "." + (n%3+1),Vector2.zero,Size(1,1));
                if (!loot) Target(Area.Belt,10+n,0,pos,Size(1,1));
            }
            Label(content,loot ? "ПОЯС" : "DROP",origin+Vector2.up*18,new Vector2(90,40));
            if (!loot) Target(Area.Ground,0,0,origin+Vector2.up*18,new Vector2(90,40));
        }

        private void LoadoutItem(ref ItemBook book,InventoryItem row,Vector2 origin,bool loot,DynamicBuffer<ItemAffix> properties)
        {
            if (row.X == -1 && row.Y >= 1 && row.Y <= 13)
                Tile(ref book,row,loot ? Area.Loot : Area.Gear,origin+Slot(row.Y),
                    LootPanelStyle.SlotSize((EquipmentSlot)row.Y)*EquipmentScale,properties);
            else if (row.X >= 10)
                Tile(ref book,row,loot ? Area.Loot : Area.Belt,origin+Belt(row.X-10),Size(1,1),properties);
            else if (row.X >= 0)
                Tile(ref book,row,loot ? Area.Loot : Area.Bag,origin+Grid(row.X,row.Y,row.Width,row.Height,-18),
                    Size(row.Width,row.Height),properties);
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
            Loadout(origin,false);
            foreach (var row in items) LoadoutItem(ref book,row,origin,false,properties);
            sidebar.SetAppearance(gear);
            tabs.anchoredPosition = origin;
            usedCells = 0;
            foreach (var item in items)
                if (item.X >= 0 && item.X < 10) usedCells += item.Width * item.Height;
            header.text = statsPane.gameObject.activeSelf ? string.Empty : $"INVENTORY   {usedCells}/50";
            if (view.Number == 0) return;
            float other = left+540;
            Panel(other,view.Kind == ContainerKind.Chest ? "Сундук" : view.Kind == ContainerKind.Corpse ? "Обыск" : "На земле");
            Vector2 otherOrigin = new(other,0);
            if (view.HasLoadout) Loadout(otherOrigin,true);
            else GridCells(Area.Loot,other,235,view.Width,Mathf.Min(view.Height,6));
            foreach (var entry in external)
            {
                var row = new InventoryItem { Uid=entry.Uid, X=entry.X, Y=entry.Y, Width=entry.Width,
                    Height=entry.Height, Count=entry.Count, Item=entry.Item, Rarity=entry.Rarity };
                if (view.HasLoadout) LoadoutItem(ref book,row,otherOrigin,true,revealed);
                else Tile(ref book,row,Area.Loot,otherOrigin+Grid(row.X,row.Y,row.Width,row.Height,235),
                    Size(row.Width,row.Height),revealed);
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
                view.Kind == ContainerKind.Ground && external.Length == 1 && book.IsAmmo(external[0].Item) ?
                "Освободите место для боеприпасов" :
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
                sidebar.SetDetails(new CharacterDetails(attributes.Effective, hp.Value, hp.Max, mana.Value, mana.Max, stats.Armor));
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
            bool drop = Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame;
            bool right = mouse.rightButton.wasPressedThisFrame;
            for (int i=hits.Count-1;i>=0;i--)
            {
                var cell = hits[i];
                if (statsPane.gameObject.activeSelf && cell.Area != Area.Loot) continue;
                if (selected != 0 && cell.Uid == selected)
                {
                    source = cell;
                    if (cell.Area == Area.Bag && !drop && !right) continue; // Allow overlapping the original footprint.
                }
                if (!over && cell.Rect.Contains(point)) { target = cell; over = true; }
            }
            // Q always acts on the hovered personal slot, even after click-to-carry.
            if (drop && target.Uid != 0 && target.Area != Area.Loot)
            {
                selected = 0;
                return Command(InventoryAction.Drop,target.Uid);
            }
            if (right && target.Uid != 0)
            {
                bool carrying = selected != 0;
                selected = 0;
                if (target.Area == Area.Loot)
                {
                    if (carrying) return default;
                    foreach (var entry in external)
                        if (entry.Uid == target.Uid)
                            return InventoryShortcut.FromLoot(entry.Uid,book.Lookup(entry.Item).Slot,items);
                    return default;
                }
                if (Keyboard.current != null && Keyboard.current.shiftKey.isPressed)
                    return carrying ? default : Command(InventoryAction.Drop,target.Uid);
                int at = InventorySlots.Index(items,target.Uid);
                if (at < 0) return default;
                if (target.Area != Area.Bag) return carrying ? default : Unequip(items,items[at]);
                var quick = InventoryShortcut.FromBag(items[at],book.Lookup(items[at].Item),view.Kind,items);
                // Classic also permits equipping a selected bag item. All other right-clicks cancel the drag.
                return carrying && quick.Action != InventoryAction.Equip ? default : quick;
            }
            if (target.Uid != 0 && selected == 0)
            {
                var area = canvas.rect.size*.5f/scale;
                tooltip.anchoredPosition = new Vector2(Mathf.Clamp(point.x+(point.x > 0 ? -170 : 170),-area.x+155,area.x-155),
                    Mathf.Clamp(point.y,-area.y+115,area.y-115));
                details.text = target.Tip;
                tooltip.gameObject.SetActive(true);
            }
            if (selected == 0 && mouse.leftButton.wasPressedThisFrame)
            {
                selected = target.Uid;
                press = point;
                return default;
            }
            if (selected == 0) return default;
            if (source.Uid == 0 || right)
            {
                selected = 0;
                return default;
            }
            bool moved = (point-press).sqrMagnitude > 25;
            // Keep the grabbed cell under the cursor. The server expects the top-left corner.
            bool bagCell = over && target.Area == Area.Bag && target.Uid == 0;
            bool chestCell = over && target.Area == Area.Loot && target.Uid == 0 &&
                view.Kind == ContainerKind.Chest && source.Area != Area.Loot;
            var preview = point;
            if (bagCell || chestCell)
            {
                var origin = InventoryDrag.Origin(source.Rect,press,source.Width,source.Height,target.X,target.Y,
                    bagCell ? 10 : view.Width,bagCell ? 5 : view.Height);
                preview = target.Rect.center + new Vector2(origin.x-target.X + (source.Width-1)*.5f,
                    target.Y-origin.y - (source.Height-1)*.5f)*Step;
                target.X = origin.x;
                target.Y = origin.y;
            }
            if (!mouse.leftButton.wasPressedThisFrame && !(mouse.leftButton.wasReleasedThisFrame && (moved || source.Area == Area.Loot)))
            {
                var art = source.Icon.transform.Find("ItemIcon");
                if (art)
                {
                    drag.enabled = true;
                    drag.sprite = art.GetComponent<Image>().sprite;
                    drag.rectTransform.sizeDelta = bagCell || chestCell ? Size(source.Width,source.Height) : new Vector2(54,54);
                    drag.rectTransform.anchoredPosition = preview;
                }
                return default;
            }
            selected = 0;
            if (source.Area == Area.Loot)
            {
                if (!moved && target.Uid == source.Uid) return Command(InventoryAction.Take,source.Uid,-1,-1);
                if (over && (target.Area == Area.Bag || target.Area == Area.Gear || target.Area == Area.Belt))
                    return Command(InventoryAction.Take,source.Uid,target.X,target.Y);
                return default;
            }
            if (!over || target.Area == Area.Ground) return Command(InventoryAction.Drop,source.Uid);
            if (target.Area == Area.Panel || target.Uid == source.Uid) return default;
            if (target.Area == Area.Loot)
                return view.Kind == ContainerKind.Chest ? Command(InventoryAction.Store,source.Uid,target.X,target.Y) : default;
            if (target.Area == Area.Belt) return Command(InventoryAction.Belt,source.Uid,target.X-10);
            if (target.Area == Area.Gear) return Command(InventoryAction.Equip,source.Uid,target.Y);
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
            if (rowFrom.X == target.X && rowFrom.Y == target.Y) return default;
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
