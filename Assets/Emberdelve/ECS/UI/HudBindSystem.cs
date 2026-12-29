using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberdelve.UI
{
    // The client owns the widgets, ECS owns their values. Buffers are read only
    // for the duration of Present and must never be retained by the canvas.
    public struct RaidHudFrame
    {
        public Health Health;
        public Mana Mana;
        public WeaponState Weapon;
        public ActiveWeapon Gear;
        public AmmoState Ammo;
        public ComboState Combo;
        public CombatKitRef Kit;
        public NetworkTick Now;
        public RaidSnapshot Raid;
        public int Remaining, FirstSkill, SecondSkill;
        public NetworkTick DrawReady;
        public uint Inventory, HeldItem;
        public int Wheel, Sector;
        public float Progress;
        public string Room, Prompt, Notice;
    }

    public interface IRaidHud
    {
        void Present(in RaidHudFrame frame, ref ItemBook book, DynamicBuffer<InventoryItem> items,
            DynamicBuffer<BeltSlot> belt, DynamicBuffer<Cooldown> timers);
        void Hide();
        void Dispose();
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class HudBindSystem : SystemBase
    {
        public Camera Camera;
        public ScriptableObject Catalog, Hero;
        public static System.Func<Transform,Camera,ScriptableObject,ScriptableObject,IRaidInventoryPanel> CreatePanel;
        public static System.Func<Camera,ScriptableObject,ScriptableObject,IRaidHud> CreateHud;
        public System.Func<int,int,string> ModuleName;
        private int cachedRoom = -1, cachedFloor, cachedModule;
        private string roomName;
        private int promptDistance;
        private string promptAction, promptSide, promptText;
        private IRaidHud hud;
        private InventoryWindow window;
        private uint sequence;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // A packaged review may request a single ordinary take from the first
        // revealed container. It shares the owner's sequence and pending reply.
        public bool TakeFirstRevealed;
#endif
        private string feedback = "";
        private float until;

        protected override void OnCreate()
        {
            RequireForUpdate<SliceControl>();
            RequireForUpdate<ItemRecipes>();
            RequireForUpdate<InventoryReply>();
        }

        protected override void OnUpdate()
        {
            if (!Camera) return;
            window ??= new InventoryWindow(Camera,Catalog,Hero);
            if (Catalog && Hero && ModuleName != null)
                hud ??= CreateHud?.Invoke(Camera,Catalog,Hero);
            var recipes = SystemAPI.GetSingleton<ItemRecipes>();
            var replies = SystemAPI.GetSingletonBuffer<InventoryReply>(true);
            if (!replies.IsEmpty && sequence > 0)
            {
                var response = replies[replies.Length - 1].Result;
                if (response.Sequence == sequence && window.Pending)
                {
                    window.Pending = false;
                    feedback = Message(response.Code);
                    until = UnityEngine.Time.unscaledTime + 1.8f;
                }
            }
            var controls = SystemAPI.GetSingleton<SliceControl>();
            InventoryRequest request = default;
            foreach (var (hp, mana, access, revision, actor) in SystemAPI.Query<RefRO<Health>, RefRO<Mana>,
                         RefRO<ContainerAccess>, RefRO<InventoryVersion>>().WithAll<GhostOwnerIsLocal>().WithEntityAccess())
            {
                var view = controls.LootOpen || controls.Automated ? access.ValueRO : default;
                var items = SystemAPI.GetBuffer<InventoryItem>(actor);
                var belt = SystemAPI.GetBuffer<BeltSlot>(actor);
                var raid = SystemAPI.GetComponent<RaidSnapshot>(actor);
                Vector3 goal = default;
                if (raid.Gates > 0 && SystemAPI.TryGetSingleton<GateSites>(out var sites))
                {
                    var grid = SystemAPI.GetSingleton<NavGrid>();
                    goal = grid.Center(sites.A);
                    for (int i = 1; i < raid.Gates; ++i)
                    {
                        Vector3 candidate = grid.Center(sites.Cell(i));
                        if ((candidate-Camera.transform.position).sqrMagnitude < (goal-Camera.transform.position).sqrMagnitude)
                            goal = candidate;
                    }
                }
                InventoryRequest intent = default;
                if (hud != null && !controls.BagOpen && !raid.Finished && raid.Phase != RaidPhase.Transit)
                {
                    window.Hide();
                    if (controls.EffectsOpen) { hud.Hide(); return; }
                    var tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
                    var use = SystemAPI.GetComponent<ConsumableUse>(actor);
                    var hold = SystemAPI.GetComponent<HoldProgress>(actor);
                    var frame = new RaidHudFrame {
                        Health = hp.ValueRO, Mana = mana.ValueRO, Raid = raid, Now = tick,
                        Wheel = controls.Wheel, Sector = controls.Wheel > 0 ? controls.Sectors[controls.Wheel-1] : 0,
                        HeldItem = controls.HeldItem,
                        Remaining = raid.SecondsLeft(tick), Inventory = revision.ValueRO.Value,
                        Weapon = SystemAPI.GetComponent<WeaponState>(actor), Gear = SystemAPI.GetComponent<ActiveWeapon>(actor),
                        Ammo = SystemAPI.GetComponent<AmmoState>(actor), Combo = SystemAPI.GetComponent<ComboState>(actor),
                        Kit = SystemAPI.GetComponent<CombatKitRef>(actor),
                        Progress = raid.Held > 0 ? raid.Held/(float)Mathf.Max(1,raid.Required) :
                            hold.Ticks/36f,
                        Room = RoomName(), Prompt = Prompt(raid,goal,ref recipes.Book.Value,SystemAPI.GetBufferLookup<NearbyLoot>(true)[actor],
                            SystemAPI.IsComponentEnabled<InputLocked>(actor) ? 0u : hold.FocusNumber),
                        Notice = use.Uid != 0 ? $"Healing  {use.Remaining/(float)SliceRoom.Hz:0.0} s" :
                            window.Pending ? "Waiting for server" : UnityEngine.Time.unscaledTime < until ? feedback : ""
                    };
                    if (frame.Kit.Value.IsCreated)
                    {
                        ref var kit = ref frame.Kit.Value.Value;
                        var selected = SystemAPI.GetBufferLookup<SkillSlot>(true)[actor];
                        bool ranged = frame.Weapon.Weapon == kit.Bow;
                        frame.FirstSkill = AbilitySpec.IndexForSlot(ref kit,selected,0,ranged);
                        frame.SecondSkill = AbilitySpec.IndexForSlot(ref kit,selected,1,ranged);
                        var draw = SystemAPI.GetComponent<DrawState>(actor);
                        frame.DrawReady = draw.Ready;
                        if (draw.PreparedSkill != 0 && frame.Progress <= 0f)
                            frame.Prompt = draw.ReleaseQueued ? "Drawing...   [RMB] cancel" : "[LMB] fire   [RMB] cancel";
                    }
                    hud.Present(frame,ref recipes.Book.Value,items,belt,SystemAPI.GetBuffer<Cooldown>(actor));
                }
                else
                {
                    hud?.Hide();
                    intent = window.Draw(ref recipes.Book.Value, controls.BagOpen, controls.EffectsOpen, hp.ValueRO, mana.ValueRO,
                        raid,goal,raid.SecondsLeft(SystemAPI.GetSingleton<NetworkTime>().ServerTick),
                        SystemAPI.GetComponent<ActiveWeapon>(actor), SystemAPI.GetComponent<ConsumableUse>(actor),
                        SystemAPI.GetComponent<HoldProgress>(actor), view, items, belt, SystemAPI.GetBuffer<SearchProgress>(actor),
                        SystemAPI.GetBufferLookup<RevealedAffix>(true)[actor].Reinterpret<ItemAffix>(),
                        SystemAPI.GetBuffer<NearbyLoot>(actor), SystemAPI.GetBuffer<ItemAffix>(actor),
                        UnityEngine.Time.unscaledTime < until ? feedback : "",revision.ValueRO.Value,
                        SystemAPI.GetComponent<StatBlock>(actor),
                        SystemAPI.GetComponent<WeaponState>(actor), SystemAPI.GetComponent<CombatKitRef>(actor),
                        SystemAPI.GetComponent<MovementStats>(actor).Walk, SystemAPI.GetBufferLookup<SkillSlot>(true)[actor]);
                }
                if (!raid.Finished && !controls.BagOpen && !controls.EffectsOpen && !controls.Locked && controls.UseHeld &&
                    recipes.Book.Value.Lookup(controls.HeldItem).Heal > 0)
                    intent = new InventoryRequest { Action = InventoryAction.Use, Source = controls.HeldUid };
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (TakeFirstRevealed && !window.Pending && intent.Source == 0 && !raid.Finished &&
                    raid.Phase == RaidPhase.Running && view.Number != 0 && controls.BagOpen)
                {
                    foreach (var row in SystemAPI.GetBuffer<SearchProgress>(actor))
                    {
                        if (row.Uid == 0 || row.Count <= 0) continue;
                        intent = new InventoryRequest { Action = InventoryAction.Take, Source = row.Uid, X = -1, Y = -1 };
                        TakeFirstRevealed = false;
                        break;
                    }
                }
#endif
                if (window.Pending || intent.Source == 0) return;
                intent.Sequence = ++sequence;
                intent.BagVersion = revision.ValueRO.Value;
                if (intent.Action == InventoryAction.Take || intent.Action == InventoryAction.Store)
                {
                    intent.Container = view.Number;
                    intent.OtherVersion = view.Version;
                }
                request = intent;
                break;
            }
            if (request.Source == 0) { hud?.Hide(); window.Hide(); return; }
            var rpc = EntityManager.CreateEntity();
            EntityManager.AddComponentData(rpc, request);
            EntityManager.AddComponentData(rpc, new SendRpcCommandRequest());
            window.Pending = true;
        }

        private static string Message(InventoryCode code) => code switch
        {
            InventoryCode.Applied => "Готово",
            InventoryCode.Occupied => "Ячейка занята",
            InventoryCode.Stale => "Содержимое изменилось",
            InventoryCode.Throttled => "Подождите немного",
            InventoryCode.Missing => "Предмет уже забрали",
            InventoryCode.Unauthorized => "Нет доступа",
            InventoryCode.Unavailable => "Сейчас недоступно",
            _ => "Действие отклонено"
        };

        private string RoomName()
        {
            if (ModuleName == null || !SystemAPI.TryGetSingleton<NavGrid>(out var grid) ||
                !SystemAPI.TryGetSingleton<FloorMap>(out var floor)) return "";
            int cell = grid.Index(Camera.transform.position);
            if (cell < 0) return "";
            int room = grid.Room(cell);
            if (room != cachedRoom || floor.Plan.Value.Message.Floor != cachedFloor ||
                cachedModule != floor.Plan.Value.Cells[room].Module)
            {
                cachedRoom = room;
                cachedFloor = floor.Plan.Value.Message.Floor;
                cachedModule = floor.Plan.Value.Cells[room].Module;
                roomName = ModuleName(cachedFloor,cachedModule);
            }
            return roomName;
        }

        private string Prompt(in RaidSnapshot raid, Vector3 goal, ref ItemBook book, DynamicBuffer<NearbyLoot> markers, uint focusNumber)
        {
            if (raid.Held > 0 && raid.Held >= raid.Required && raid.Waiting > 0)
                return "Hold [G]  ·  Waiting for party";
            string prompt = "";
            foreach (var marker in markers)
            {
                if (marker.Number != focusNumber) continue;
                prompt = marker.Kind == ContainerKind.Chest ? (marker.Open ? "[G]  Search chest" : "[G]  Open chest")
                    : marker.Kind == ContainerKind.Corpse ? "[G]  Search"
                    : book.IsAmmo(marker.GroundModel) ? "[G]  Pick up" : "[G]  Inspect item";
                break;
            }
            if (raid.Gates <= 0) return prompt;
            var delta = goal-Camera.transform.position;
            int distance = Mathf.RoundToInt(new Vector2(delta.x,delta.z).magnitude);
            string action = raid.Floor == 3 ? "Escape" : "Descend";
            if (distance <= 2 || raid.Held > 0)
                return raid.Floor == 3 ? "Hold [G]  ·  Escape" : "Hold [G]  ·  Descend";
            if (prompt.Length > 0) return prompt;
            var dir = Camera.transform.InverseTransformDirection(delta);
            string side = dir.z < 0 ? "behind" : Mathf.Abs(dir.x) < dir.z*.25f ? "ahead" : dir.x < 0 ? "left" : "right";
            if (distance != promptDistance || action != promptAction || side != promptSide)
            {
                promptDistance = distance;
                promptAction = action;
                promptSide = side;
                promptText = $"{action}  ·  {side}  ·  {distance} m";
            }
            return promptText;
        }

        protected override void OnDestroy()
        {
            hud?.Dispose();
            window?.Dispose();
        }
    }
}
