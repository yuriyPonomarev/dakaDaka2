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

        protected override void OnCreate() => RequireForUpdate<SliceControl>();
        protected override void OnDestroy() { if (root) Object.Destroy(root); }

        private AudioSource Loop(string path)
        {
            var voice = root.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = true;
            voice.volume = 0;
            voice.spatialBlend = 0;
            voice.priority = 16;
            voice.clip = Resources.Load<AudioClip>(path);
            if (!voice.clip) Debug.LogError("Missing raid track " + path);
            return voice;
        }

        protected override void OnUpdate()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                SystemAPI.HasSingleton<ObserverClient>()) return;
            bool playing = false, combat = false;
            foreach (var (raid,hp) in SystemAPI.Query<RefRO<RaidSnapshot>,RefRO<Health>>().WithAll<GhostOwnerIsLocal>())
            {
                playing = raid.ValueRO.Phase == RaidPhase.Running && hp.ValueRO.Value > 0;
                combat = hp.ValueRO.Hurt.IsValid && !hp.ValueRO.Hurt.Equals(lastHit);
                if (combat && playing) LocalGameAudio.Play(WorldSound.Hurt,.55f,1);
                lastHit = hp.ValueRO.Hurt;
            }
            if (playing && SystemAPI.TryGetSingletonBuffer<FreshCue>(out var cues,true))
                foreach (var entry in cues)
                {
                    var cue = entry.Value;
                    if ((cue.Type == CueKind.Impact || cue.Type == CueKind.Parry || cue.Type == CueKind.Metal) &&
                        WorldAudio.CanHear(cue.Point,6)) combat = true;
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
            mix.Advance(UnityEngine.Time.unscaledDeltaTime,playing && combat);
            explore.volume = playing ? .294f*mix.ExplorationGain : 0;
            battle.volume = playing ? .294f*mix.CombatGain : 0;
        }
    }
}
