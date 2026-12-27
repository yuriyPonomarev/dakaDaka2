using System;
using Emberdelve.Components;
using Emberdelve.Feedback;
using Unity.Entities;
using UnityEngine;

namespace Emberdelve.Audio
{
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
                Play(cues[i].Value);
            }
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
