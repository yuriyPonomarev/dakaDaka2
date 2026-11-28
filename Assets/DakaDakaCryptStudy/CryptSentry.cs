using Emberdelve.AI;
using Emberdelve.Data;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace DakaDaka.CryptStudy
{
    public sealed class CryptSentry : MonoBehaviour
    {
        [SerializeField] private EnemyData servitor;
        [SerializeField] private Transform visitor;
        [SerializeField] private AnimationClip idle, diagonal, overhead;

        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private readonly AnimationClipPlayable[] motions = new AnimationClipPlayable[3];
        private SwingTiming timing;
        private int variant, nextVariant;
        private float age, cooldown;
        private bool swinging;

        void OnEnable()
        {
            var rig = GetComponentInChildren<Animator>();
            if (!rig || !servitor || !servitor.attackWeapon || !idle || !diagonal || !overhead) return;
            graph = PlayableGraph.Create("Crypt sentry");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, motions.Length);
            var clips = new[] { idle, diagonal, overhead };
            for (int i = 0; i < clips.Length; i++)
            {
                motions[i] = AnimationClipPlayable.Create(graph, clips[i]);
                graph.Connect(motions[i], 0, mixer, i);
                if (i > 0) motions[i].SetSpeed(0);
            }
            mixer.SetInputWeight(0, 1);
            AnimationPlayableOutput.Create(graph, "Body", rig).SetSourcePlayable(mixer);
            graph.Play();
            graph.Evaluate(0);
        }

        void Update()
        {
            if (visitor) Advance(Time.deltaTime, visitor.position);
        }

        // The same clock can be stepped for asset motion review.
        public void Advance(float dt, Vector3 visitorPosition)
        {
            if (!graph.IsValid()) return;
            cooldown = Mathf.Max(0, cooldown - dt);
            Vector3 toward = visitorPosition - transform.position;
            bool sameFloor = Mathf.Abs(toward.y) < 1.1f;
            toward.y = 0;
            if (!swinging && sameFloor && toward.sqrMagnitude < servitor.sightRange * servitor.sightRange && toward.sqrMagnitude > .0001f)
            {
                var facing = Quaternion.LookRotation(toward);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, servitor.turnRate * dt);
                if (cooldown <= 0 && toward.sqrMagnitude <= servitor.attackRange * servitor.attackRange &&
                    Quaternion.Angle(transform.rotation, facing) < 12 && servitor.attackWeapon.TryResolveComboStep(0, nextVariant, out _, out var pattern, out _))
                {
                    variant = nextVariant;
                    nextVariant = 1 - variant;
                    timing = servitor.attackWeapon.ComboTiming(0, pattern);
                    age = 0;
                    cooldown = servitor.attackCooldown;
                    swinging = true;
                }
            }
            if (swinging)
            {
                age += dt;
                float windup = servitor.attackWindup + timing.Windup;
                float recovery = age - windup - timing.Active;
                EnemyAttackPhase phase = age < windup ? new EnemyAttackPhase(1, age, windup) :
                    recovery < 0 ? new EnemyAttackPhase(2, age - windup, timing.Active) :
                    new EnemyAttackPhase(3, recovery, timing.Recovery);
                int slot = 1 + variant;
                float time = phase.NormalizedTime(variant: variant);
                motions[slot].SetTime(time * motions[slot].GetAnimationClip().length);
                float weight = Mathf.SmoothStep(0, 1, age / .12f) *
                    (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f * timing.Recovery, timing.Recovery, recovery)));
                mixer.SetInputWeight(slot, weight);
                mixer.SetInputWeight(0, 1 - weight);
                swinging = recovery < timing.Recovery;
            }
            graph.Evaluate(dt);
        }

        void OnDisable()
        {
            if (graph.IsValid()) graph.Destroy();
            swinging = false;
            cooldown = 0;
            nextVariant = 0;
        }
    }
}
