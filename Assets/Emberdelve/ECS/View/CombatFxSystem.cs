using Emberdelve.Components;
using Emberdelve.Feedback;
using Unity.Entities;
using UnityEngine;

namespace Emberdelve.View
{
    [WorldSystemFilter(WorldSystemFilterFlags.LocalSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class CombatFxSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            if (SystemAPI.HasSingleton<ObserverClient>() || !SystemAPI.TryGetSingletonBuffer<FreshCue>(out var cues, true)) return;
            for (int i = 0; i < cues.Length; i++)
            {
                var cue = cues[i].Value;
                switch (cue.Type)
                {
                    case CueKind.ImpactFlash:
                        ImpactFlash.Show(cue.Point, (Color)(Vector4)cue.Tint, cue.Strength, cue.Duration);
                        break;
                    case CueKind.ParrySparks:
                        ImpactFlash.ShowParry(cue.Point, cue.Strength);
                        break;
                    case CueKind.Blood:
                        ShowBlood(cue.Point, (int)cue.Strength);
                        break;
                }
            }
        }

        public static void ShowBlood(Vector3 point, int amount)
        {
            var prefab = Resources.Load<GameObject>("Emberdelve/NetBloodHit");
            if (!prefab) return;
            var effect = Object.Instantiate(prefab, point, Quaternion.identity);
            var particles = effect.GetComponentInChildren<ParticleSystem>();
            if (particles != null)
            {
                particles.Play();
                particles.Emit(amount);
            }
            Object.Destroy(effect, 2f);
        }
    }
}
