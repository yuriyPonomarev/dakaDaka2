using System.Collections.Generic;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;

namespace Emberdelve.Feedback
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class EnemyAudioSystem : SystemBase
    {
        private readonly Dictionary<Entity,(NetworkTick swing, NetworkTick hurt, bool dead)> heard = new();

        protected override void OnUpdate()
        {
            if (SystemAPI.HasSingleton<ObserverClient>()) return;
            foreach (var (pose,attack,hp,actor) in SystemAPI.Query<RefRO<LocalTransform>,RefRO<AttackChoice>,
                RefRO<Health>>().WithEntityAccess())
            {
                bool known = heard.TryGetValue(actor,out var old);
                bool dead = hp.ValueRO.Value <= 0;
                var hurt = hp.ValueRO.Hurt;
                var swing = attack.ValueRO.Swing;
                Vector3 point = (Vector3)pose.ValueRO.Position+Vector3.up;
                if (known && !old.dead && dead) WorldAudio.Play(WorldSound.EnemyDeath,point,.65f);
                else if (known && !dead && hurt.IsValid && hurt != old.hurt) WorldAudio.Play(WorldSound.EnemyHurt,point,.5f);
                if (SystemAPI.GetComponent<ViewPrefabId>(actor).Value == 2 && !dead && swing.IsValid && swing != old.swing && attack.ValueRO.Windup > 0)
                    WorldAudio.Play(WorldSound.Swing,point,.8f);
                heard[actor] = (swing,hurt,dead);
            }
        }
    }
}
