using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

namespace Emberdelve.Feedback
{
    public enum WorldSound
    {
        // Preserve the original eight identifiers for existing serialized references.
        Swing, Impact, Metal, Step, Bow, Parry, DoorCreak, DoorThud,
        StepWood, StepDirt, Jump, Land, LandHeavy, Cloth, Equip, Draw, Reload, DryFire,
        Hurt, Death, EnemyHurt, EnemyDeath, Pickup, Coins, ChestOpen, ChestClose,
        Lever, SecretStone, Portal, Extract, Fail,
        UiHover, UiClick, UiOpen, UiClose, UiError, ItemMove,
        Potion, Bandage, SkillDash, SkillCry, SkillShot, SkillBuff, ZoneWarning,
        ArrowImpact, ShieldBreak, BluntSwing, BluntImpact, Stab,
        RatSqueak,
        // The Bell Keeper's hand bell (one strike per clapper hit while it raises the alarm).
        BellToll,
        // An item found while searching a loot container, by rarity (poor and common share the plain cue).
        LootFoundPlain, LootFoundUncommon, LootFoundRare, LootFoundEpic, LootFoundLegendary,
        LootFoundUnique,
        // Opening a chest, one cue per kind (owner, 30 Nov 2026). Appended so every earlier identifier keeps its value.
        ChestOpenSupply, ChestOpenEmber, ChestOpenSealed, ChestOpenJeweler,
        // The Ember Keeper's fireball (owner, 1 Dec 2026): fire drawn into the hand and thrown, the ball's flight, its burst.
        FireballCharge, FireballFlight, FireballBurst,
        BarrelBreak, PotBreak
    }
}

namespace Emberdelve.Components
{
    // Audio types share the stable WorldSound numbers. Append new sounds, never reorder them.
    public enum CueKind : int
    {
        Swing = (int)Feedback.WorldSound.Swing,
        Impact = (int)Feedback.WorldSound.Impact,
        Metal = (int)Feedback.WorldSound.Metal,
        Step = (int)Feedback.WorldSound.Step,
        Bow = (int)Feedback.WorldSound.Bow,
        Parry = (int)Feedback.WorldSound.Parry,
        DoorCreak = (int)Feedback.WorldSound.DoorCreak,
        DoorThud = (int)Feedback.WorldSound.DoorThud,
        StepWood = (int)Feedback.WorldSound.StepWood,
        StepDirt = (int)Feedback.WorldSound.StepDirt,
        Jump = (int)Feedback.WorldSound.Jump,
        Land = (int)Feedback.WorldSound.Land,
        LandHeavy = (int)Feedback.WorldSound.LandHeavy,
        Cloth = (int)Feedback.WorldSound.Cloth,
        Equip = (int)Feedback.WorldSound.Equip,
        Draw = (int)Feedback.WorldSound.Draw,
        Reload = (int)Feedback.WorldSound.Reload,
        DryFire = (int)Feedback.WorldSound.DryFire,
        Hurt = (int)Feedback.WorldSound.Hurt,
        Death = (int)Feedback.WorldSound.Death,
        EnemyHurt = (int)Feedback.WorldSound.EnemyHurt,
        EnemyDeath = (int)Feedback.WorldSound.EnemyDeath,
        Pickup = (int)Feedback.WorldSound.Pickup,
        Coins = (int)Feedback.WorldSound.Coins,
        ChestOpen = (int)Feedback.WorldSound.ChestOpen,
        ChestClose = (int)Feedback.WorldSound.ChestClose,
        Lever = (int)Feedback.WorldSound.Lever,
        SecretStone = (int)Feedback.WorldSound.SecretStone,
        Portal = (int)Feedback.WorldSound.Portal,
        Extract = (int)Feedback.WorldSound.Extract,
        Fail = (int)Feedback.WorldSound.Fail,
        UiHover = (int)Feedback.WorldSound.UiHover,
        UiClick = (int)Feedback.WorldSound.UiClick,
        UiOpen = (int)Feedback.WorldSound.UiOpen,
        UiClose = (int)Feedback.WorldSound.UiClose,
        UiError = (int)Feedback.WorldSound.UiError,
        ItemMove = (int)Feedback.WorldSound.ItemMove,
        Potion = (int)Feedback.WorldSound.Potion,
        Bandage = (int)Feedback.WorldSound.Bandage,
        SkillDash = (int)Feedback.WorldSound.SkillDash,
        SkillCry = (int)Feedback.WorldSound.SkillCry,
        SkillShot = (int)Feedback.WorldSound.SkillShot,
        SkillBuff = (int)Feedback.WorldSound.SkillBuff,
        ZoneWarning = (int)Feedback.WorldSound.ZoneWarning,
        ArrowImpact = (int)Feedback.WorldSound.ArrowImpact,
        ShieldBreak = (int)Feedback.WorldSound.ShieldBreak,
        BluntSwing = (int)Feedback.WorldSound.BluntSwing,
        BluntImpact = (int)Feedback.WorldSound.BluntImpact,
        Stab = (int)Feedback.WorldSound.Stab,
        RatSqueak = (int)Feedback.WorldSound.RatSqueak,
        BellToll = (int)Feedback.WorldSound.BellToll,
        LootFoundPlain = (int)Feedback.WorldSound.LootFoundPlain,
        LootFoundUncommon = (int)Feedback.WorldSound.LootFoundUncommon,
        LootFoundRare = (int)Feedback.WorldSound.LootFoundRare,
        LootFoundEpic = (int)Feedback.WorldSound.LootFoundEpic,
        LootFoundLegendary = (int)Feedback.WorldSound.LootFoundLegendary,
        LootFoundUnique = (int)Feedback.WorldSound.LootFoundUnique,
        ChestOpenSupply = (int)Feedback.WorldSound.ChestOpenSupply,
        ChestOpenEmber = (int)Feedback.WorldSound.ChestOpenEmber,
        ChestOpenSealed = (int)Feedback.WorldSound.ChestOpenSealed,
        ChestOpenJeweler = (int)Feedback.WorldSound.ChestOpenJeweler,
        FireballCharge = (int)Feedback.WorldSound.FireballCharge,
        FireballFlight = (int)Feedback.WorldSound.FireballFlight,
        FireballBurst = (int)Feedback.WorldSound.FireballBurst,
        BarrelBreak = (int)Feedback.WorldSound.BarrelBreak,
        PotBreak = (int)Feedback.WorldSound.PotBreak,
        ImpactFlash = 1024, ParrySparks, Blood, StopAttached
    }

    [System.Flags]
    public enum CueFlags : byte { None = 0, Local = 1, Attached = 2 }

    [InternalBufferCapacity(2)]
    public struct CueEvent : IBufferElementData
    {
        [GhostField] public CueKind Type;
        [GhostField] public NetworkTick Tick;
        [GhostField] public int Source;
        [GhostField] public float3 Point;
        // Sound gain, flash radius, or particle count, depending on Type.
        [GhostField] public float Strength;
        [GhostField] public float Pitch;
        [GhostField] public CueFlags Flags;
        [GhostField] public float3 Offset;
        [GhostField] public float4 Tint;
        [GhostField] public float Duration;
        // Unity object identity is meaningful only to the local, transitional GameObject producer.
        [GhostField(SendData = false)] public int LocalEmitter;
    }

    public struct FreshCue : IBufferElementData
    {
        public CueEvent Value;
        public Entity Owner;
    }

    // Only the old, entirely local game uses this inbox. Ghosts own their individual buffers.
    public struct CueInbox : IComponentData
    {
        public Entity Owner;
    }

    public static class LocalCues
    {
        public static void Bind(World world)
        {
            // Groups have no system entity. Anchor the inbox on the first presentation system.
            var anchor = world.GetExistingSystem<BeginPresentationEntityCommandBufferSystem>();
            if (anchor == SystemHandle.Null) return;
            var manager = world.EntityManager;
            if (!manager.AddComponent<CueInbox>(anchor)) return;
            var owner = manager.CreateEntity();
            manager.AddBuffer<CueEvent>(owner);
            manager.SetComponentData(anchor, new CueInbox { Owner = owner });
        }

        // Milliseconds for the variable-rate local world. Network worlds use actual server ticks.
        public const int TicksPerSecond = 1000;
        public static NetworkTick LocalTick(double seconds) => new NetworkTick((uint)(seconds * TicksPerSecond));

        public static bool TryPost(CueEvent cue)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            var anchor = world.GetExistingSystem<BeginPresentationEntityCommandBufferSystem>();
            var manager = world.EntityManager;
            if (anchor == SystemHandle.Null || !manager.HasComponent<CueInbox>(anchor)) return false;
            var owner = manager.GetComponentData<CueInbox>(anchor).Owner;
            cue.Tick = LocalTick(world.Time.ElapsedTime);
            manager.GetBuffer<CueEvent>(owner).Add(cue);
            return true;
        }

        // A preview or the lobby may have no presentation world. Audio registers one immediate
        // consumer for that case. Queued sounds must never also play through the fallback.
        public static event System.Action<CueEvent> UnqueuedSound;

        private static void Emit(CueEvent cue)
        {
            if (!TryPost(cue)) UnqueuedSound?.Invoke(cue);
        }

        public static void Play(Feedback.WorldSound sound, float3 position, float gain = 1f, float pitch = 1f, int source = 0)
            => Emit(SoundEvent(sound, position, gain, pitch, source));

        public static void PlayLocal(Feedback.WorldSound sound, float gain = 1f, float pitch = 1f)
            => Emit(SoundEvent(sound, default, gain, pitch, flags: CueFlags.Local));

        public static void PlayAttached(Feedback.WorldSound sound, int emitter, float3 position, float3 offset, float gain, float pitch)
            => Emit(SoundEvent(sound, position, gain, pitch, emitter, CueFlags.Attached, emitter, offset));

        public static void StopAttached(int emitter)
            => Emit(new CueEvent { Type = CueKind.StopAttached, Source = emitter, LocalEmitter = emitter });

        public static Feedback.WorldSound SwingFor(string weaponId) =>
            ImpactFor(weaponId) == Feedback.WorldSound.BluntImpact ? Feedback.WorldSound.BluntSwing : Feedback.WorldSound.Swing;

        public static Feedback.WorldSound ImpactFor(string weaponId)
        {
            string id = weaponId ?? "";
            return id.IndexOf("club", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("mace", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("hammer", System.StringComparison.OrdinalIgnoreCase) >= 0 ? Feedback.WorldSound.BluntImpact :
                id.IndexOf("dagger", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("rapier", System.StringComparison.OrdinalIgnoreCase) >= 0 ? Feedback.WorldSound.Stab : Feedback.WorldSound.Impact;
        }

        public static bool Sound(Feedback.WorldSound sound, float3 point, float gain = 1f, float pitch = 1f,
            int source = 0, CueFlags flags = CueFlags.None, int emitter = 0, float3 offset = default)
            => TryPost(SoundEvent(sound, point, gain, pitch, source, flags, emitter, offset));

        private static CueEvent SoundEvent(Feedback.WorldSound sound, float3 point, float gain = 1f, float pitch = 1f,
            int source = 0, CueFlags flags = CueFlags.None, int emitter = 0, float3 offset = default)
        {
            return new CueEvent
            {
                Type = (CueKind)sound, Source = source, Point = point, Strength = gain,
                Pitch = pitch, Flags = flags, LocalEmitter = emitter, Offset = offset
            };
        }
    }
}
