using System;
using Emberdelve.Components;
using Emberdelve.Feedback;
using Unity.Entities;
using UnityEngine;
using Unity.NetCode;
using Unity.Transforms;

namespace Emberdelve.Audio
{
    // Only react to transitions observed on this client. Entering a room with an open door
    // or a broken barrel must not replay all of its previous interactions.
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class RaidSoundSystem : SystemBase
    {
        private readonly System.Collections.Generic.Dictionary<Entity,bool> props = new();
        private readonly System.Collections.Generic.Dictionary<uint,bool> chests = new();
        private uint layout, sequence, container;
        private readonly System.Collections.Generic.HashSet<ulong> revealed = new();
        private bool inventory;

        protected override void OnCreate() => RequireForUpdate<SliceControl>();

        protected override void OnUpdate()
        {
            if (SystemAPI.HasSingleton<ObserverClient>()) return;
            if (SystemAPI.TryGetSingleton<FloorBuilt>(out var floor) && layout != floor.Fingerprint)
            {
                layout = floor.Fingerprint;
                props.Clear();
                chests.Clear();
            }
            foreach (var (prop,state,pose,entity) in SystemAPI.Query<RefRO<FloorProp>,RefRO<PropState>,
                         RefRO<LocalTransform>>().WithEntityAccess())
            {
                var kind = prop.ValueRO.Kind;
                if (kind != PropKind.Barrel && kind != PropKind.Door && kind != PropKind.Lever && kind != PropKind.Passage) continue;
                bool changed = state.ValueRO.Changed;
                if (props.TryGetValue(entity,out bool was))
                {
                    if (changed == was) continue;
                    if (kind == PropKind.Door || changed)
                        WorldAudio.AtPoint(kind switch
                        {
                            PropKind.Lever => WorldSound.Lever,
                            PropKind.Passage => WorldSound.SecretStone,
                            PropKind.Barrel => prop.ValueRO.Pottery ? WorldSound.PotBreak : WorldSound.BarrelBreak,
                            _ => changed ? WorldSound.DoorCreak : WorldSound.DoorThud
                        },pose.ValueRO.Position,.8f,1);
                }
                props[entity] = changed;
            }
            foreach (var (position, markers) in SystemAPI.Query<RefRO<LocalTransform>, DynamicBuffer<NearbyLoot>>().WithAll<GhostOwnerIsLocal>())
            foreach (var marker in markers)
            {
                if (marker.Kind != ContainerKind.Chest) continue;
                if (chests.TryGetValue(marker.Number, out bool opened) && !opened && marker.Open &&
                    ((Vector3)(marker.Position - position.ValueRO.Position)).sqrMagnitude <= 144f)
                    WorldAudio.AtPoint(WorldSound.ChestOpen,marker.Position,.85f,1);
                chests[marker.Number] = marker.Open;
            }
            var controls = SystemAPI.GetSingleton<SliceControl>();
            bool open = controls.BagOpen;
            if (open != inventory) LocalGameAudio.Play(open ? WorldSound.UiOpen : WorldSound.UiClose,.55f,1);
            inventory = open;
            if (open && controls.LootOpen)
            {
                foreach (var (access,items) in SystemAPI.Query<RefRO<ContainerAccess>,DynamicBuffer<SearchProgress>>()
                             .WithAll<GhostOwnerIsLocal>())
                {
                    if (container != access.ValueRO.Number) revealed.Clear();
                    container = access.ValueRO.Number;
                    foreach (var row in items)
                        if (revealed.Add(row.Uid)) LocalGameAudio.Play(GameSoundBank.LootFoundCue(row.Rarity),.8f,1);
                }
            }
            else revealed.Clear();
            if (!SystemAPI.TryGetSingletonBuffer<InventoryReply>(out var replies,true) || replies.IsEmpty) return;
            var response = replies[replies.Length-1].Result;
            if (response.Sequence == sequence) return;
            sequence = response.Sequence;
            LocalGameAudio.Play(response.Code == InventoryCode.Applied ? WorldSound.ItemMove : WorldSound.UiError,.65f,1);
        }
    }

    // One mixer per world. The three producers write by original index so stealing a
    // voice or stopping an attached loop keeps the same ordering across categories.
    [WorldSystemFilter(WorldSystemFilterFlags.LocalSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(WorldPropAudioSystem))]
    public partial class AudioPlaySystem : SystemBase
    {
        internal enum Lane : byte { None, Combat, Owner, Prop }
        private Lane[] _lanes = Array.Empty<Lane>();

        internal static Lane Route(CueKind type)
        {
            if (type == CueKind.StopAttached) return Lane.Combat;
            if ((uint)type > (uint)CueKind.PotBreak) return Lane.None;
            switch (type)
            {
                case CueKind.ChestOpen: case CueKind.ChestClose:
                case CueKind.ChestOpenSupply: case CueKind.ChestOpenEmber:
                case CueKind.ChestOpenSealed: case CueKind.ChestOpenJeweler:
                case CueKind.BarrelBreak: case CueKind.PotBreak: case CueKind.RatSqueak:
                case CueKind.DoorCreak: case CueKind.DoorThud: case CueKind.Lever:
                case CueKind.SecretStone: case CueKind.BellToll:
                    return Lane.Prop;
                case CueKind.Swing: case CueKind.BluntSwing: case CueKind.Bow:
                case CueKind.Impact: case CueKind.BluntImpact: case CueKind.Stab:
                case CueKind.Metal: case CueKind.ArrowImpact: case CueKind.ShieldBreak:
                case CueKind.Hurt: case CueKind.Death: case CueKind.EnemyHurt: case CueKind.EnemyDeath:
                case CueKind.Parry: case CueKind.SkillDash: case CueKind.SkillCry:
                case CueKind.SkillShot: case CueKind.SkillBuff: case CueKind.FireballCharge:
                case CueKind.FireballFlight: case CueKind.FireballBurst:
                    return Lane.Combat;
                default: return Lane.Owner;
            }
        }

#if EMBER_RAID_SAMPLE
        private static readonly bool traceCosts =
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-ember-sample-phases") >= 0;
#endif
        internal void Schedule(DynamicBuffer<FreshCue> cues, Lane lane)
        {
            if (_lanes.Length < cues.Length) Array.Resize(ref _lanes, Math.Max(16, cues.Length * 2));
            for (int i = 0; i < cues.Length; ++i)
                if (Route(cues[i].Value.Type) == lane) _lanes[i] = lane;
        }

        protected override void OnUpdate()
        {
            if (SystemAPI.HasSingleton<ObserverClient>() || !SystemAPI.TryGetSingletonBuffer<FreshCue>(out var cues, true)) return;
            for (int i = 0; i < cues.Length && i < _lanes.Length; ++i)
            {
                if (_lanes[i] == Lane.None) continue;
                _lanes[i] = Lane.None;
#if EMBER_RAID_SAMPLE
                double start = traceCosts ? UnityEngine.Time.realtimeSinceStartupAsDouble : 0;
#endif
                Play(cues[i].Value);
#if EMBER_RAID_SAMPLE
                double ms = traceCosts ? (UnityEngine.Time.realtimeSinceStartupAsDouble-start)*1000 : 0;
                if (ms > 6) Debug.Log($"[RaidPhase] cue={cues[i].Value.Type} frame={UnityEngine.Time.frameCount} ms={ms:F2}");
#endif
            }
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallFallback()
        {
            LocalCues.UnqueuedSound -= Play;
            LocalCues.UnqueuedSound += Play;
        }

        private static void Play(CueEvent cue)
        {
            var sound = (WorldSound)cue.Type;
            if ((cue.Flags & CueFlags.Local) != 0)
            {
                LocalGameAudio.Play(sound, cue.Strength, cue.Pitch);
                return;
            }
            var emitter = cue.LocalEmitter == 0 ? null : Resources.InstanceIDToObject(cue.LocalEmitter) as Transform;
            if (cue.Type == CueKind.StopAttached) WorldAudio.StopEmitter(emitter);
            else if ((cue.Flags & CueFlags.Attached) != 0 && emitter)
                WorldAudio.OnEmitter(sound, emitter, cue.Offset, cue.Strength, cue.Pitch);
            else
                WorldAudio.AtPoint(sound, cue.Point, cue.Strength, cue.Pitch);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.LocalSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class CombatAudioSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            if (SystemAPI.TryGetSingletonBuffer<FreshCue>(out var cues, true) && cues.Length > 0)
                World.GetExistingSystemManaged<AudioPlaySystem>().Schedule(cues, AudioPlaySystem.Lane.Combat);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.LocalSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(CombatAudioSystem))]
    public partial class OwnerActionAudioSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            if (SystemAPI.TryGetSingletonBuffer<FreshCue>(out var cues, true) && cues.Length > 0)
                World.GetExistingSystemManaged<AudioPlaySystem>().Schedule(cues, AudioPlaySystem.Lane.Owner);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.LocalSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(OwnerActionAudioSystem))]
    public partial class WorldPropAudioSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            if (SystemAPI.TryGetSingletonBuffer<FreshCue>(out var cues, true) && cues.Length > 0)
                World.GetExistingSystemManaged<AudioPlaySystem>().Schedule(cues, AudioPlaySystem.Lane.Prop);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.LocalSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(AudioPlaySystem))]
    public partial class AttachedAudioSystem : SystemBase
    {
        protected override void OnUpdate() => WorldAudio.FollowEmitters();
    }
}
