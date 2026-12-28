using Emberdelve.Components;
using Emberdelve.Feedback;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.Audio
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class MusicMixSystem : SystemBase
    {
        private readonly CombatMusicBlend mix = new();
        private GameObject root;
        private AudioSource explore, battle;
        private NetworkTick lastHit;

        protected override void OnCreate() => RequireForUpdate<RaidSettings>();
        protected override void OnDestroy() { if (root) Object.Destroy(root); }

        private AudioSource Loop(string path)
        {
            var voice = root.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = true;
            voice.volume = 0;
            voice.clip = Resources.Load<AudioClip>(path);
            return voice;
        }

        protected override void OnUpdate()
        {
            if (Application.isBatchMode || SystemAPI.HasSingleton<ObserverClient>()) return;
            bool playing = false, combat = false;
            foreach (var (raid,hp) in SystemAPI.Query<RefRO<RaidSnapshot>,RefRO<Health>>().WithAll<GhostOwnerIsLocal>())
            {
                playing = raid.ValueRO.Phase == RaidPhase.Running && hp.ValueRO.Value > 0;
                combat = hp.ValueRO.Hurt.IsValid && !hp.ValueRO.Hurt.Equals(lastHit);
                lastHit = hp.ValueRO.Hurt;
            }
            if (!root)
            {
                if (!playing) return;
                root = new GameObject("Raid ambience");
                explore = Loop("Emberdelve/Audio/DungeonSynthExplore");
                battle = Loop("Emberdelve/Audio/DungeonSynthCombat");
                double at = AudioSettings.dspTime+.1;
                if (explore.clip) explore.PlayScheduled(at);
                if (battle.clip) battle.PlayScheduled(at);
            }
            mix.Advance(SystemAPI.Time.DeltaTime,combat);
            explore.volume = playing ? .294f*mix.ExplorationGain : 0;
            battle.volume = playing ? .294f*mix.CombatGain : 0;
        }
    }
}
