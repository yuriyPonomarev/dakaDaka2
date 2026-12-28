using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberdelve.UI
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class HudBindSystem : SystemBase
    {
        public Camera Camera;
        public ScriptableObject Catalog, Hero;
        public static System.Func<Transform,Camera,ScriptableObject,ScriptableObject,IRaidInventoryPanel> CreatePanel;
        private InventoryWindow window;
        private uint sequence;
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
                var view = access.ValueRO;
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
                var intent = window.Draw(ref recipes.Book.Value, controls.BagOpen, controls.EffectsOpen, hp.ValueRO, mana.ValueRO,
                    raid,goal,raid.SecondsLeft(SystemAPI.GetSingleton<NetworkTime>().ServerTick),
                    SystemAPI.GetComponent<ActiveWeapon>(actor), SystemAPI.GetComponent<ConsumableUse>(actor),
                    SystemAPI.GetComponent<HoldProgress>(actor), view, items, belt, SystemAPI.GetBuffer<SearchProgress>(actor),
                    SystemAPI.GetBuffer<NearbyLoot>(actor), SystemAPI.GetBuffer<ItemAffix>(actor),
                    UnityEngine.Time.unscaledTime < until ? feedback : "",revision.ValueRO.Value,
                    SystemAPI.GetComponent<StatBlock>(actor),
                    controls.BagOpen && !SystemAPI.GetComponent<WeaponState>(actor).Unshielded &&
                    SystemAPI.GetComponent<CombatKitRef>(actor).Value.Value.HasShield);
                if (!raid.Finished && !controls.BagOpen && !controls.EffectsOpen && !controls.Locked && !controls.Automated && Keyboard.current != null)
                    foreach (var entry in belt)
                        if (Keyboard.current[(Key)((int)Key.Digit1 + entry.Slot)].wasPressedThisFrame)
                            intent = new InventoryRequest { Action = InventoryAction.Use, Source = entry.Uid };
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
            if (request.Source == 0) { window.Hide(); return; }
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

        protected override void OnDestroy() => window?.Dispose();
    }
}
