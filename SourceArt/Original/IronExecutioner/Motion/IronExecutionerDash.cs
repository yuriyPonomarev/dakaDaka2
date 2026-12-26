using UnityEngine;
using UnityEngine.SceneManagement;

namespace IronExecutionerMotion
{
    // An authority can replace the standalone practice target with the game's combat resolver.
    public interface IDashAuthority
    {
        bool CanAct { get; }
        void Strike(Collider other, Vector3 contact, Vector3 direction);
    }

    [RequireComponent(typeof(Animator))]
    [DisallowMultipleComponent]
    public sealed class IronExecutionerDash : MonoBehaviour
    {
        public const int StartHit = 30, EndHit = 48, LastTick = 100;
        static readonly int Dash = Animator.StringToHash("DashThrust");
        [Min(1)] public int damage = 30;
        public LayerMask collisionMask = Physics.DefaultRaycastLayers;
        [SerializeField, HideInInspector] Vector3[] displacement, bladeBase, tip;
        [SerializeField, HideInInspector] MonoBehaviour authority;
        readonly RaycastHit[] hits = new RaycastHit[48];
        Animator animator;
        Quaternion facing;
        int previous = -1;
        bool stopped, spent;
        public Vector3 Travel => displacement[LastTick];
        public bool Active => previous >= 0;
        bool Allowed => !authority || (authority is IDashAuthority a && a.CanAct);

        public void SetAuthority(MonoBehaviour resolver) => authority = resolver;
        public void SetSamples(Vector3[] offsets, Vector3[] guards, Vector3[] tips)
        {
            displacement=offsets; bladeBase=guards; tip=tips;
        }
        void Awake() { animator=GetComponent<Animator>(); }
        public bool TryDash()
        {
            if (!animator) animator=GetComponent<Animator>();
            if (!Allowed || Active || !animator || !animator.isActiveAndEnabled || animator.IsInTransition(0)) return false;
            var state=animator.GetCurrentAnimatorStateInfo(0);
            if (!state.IsName("Base Layer.Idle") && !state.IsName("Base Layer.Run")) return false;
            animator.SetTrigger(Dash);
            return true;
        }

        void LateUpdate() => SampleAnimator();
        public void SampleAnimator()
        {
            if(!animator)animator=GetComponent<Animator>();
            if (!animator || !animator.isActiveAndEnabled || !Allowed) { Cancel(); return; }
            var state=animator.GetCurrentAnimatorStateInfo(0);
            if (animator.IsInTransition(0)) state=animator.GetNextAnimatorStateInfo(0);
            if (state.shortNameHash!=Dash) { Cancel(); return; }
            Advance(state.normalizedTime);
        }

        void OnDisable() => Cancel();
        public void Cancel() { previous=-1; stopped=spent=false; }

        // Every crossed 60 Hz sample is processed, including on slow render frames.
        public void Advance(float normalizedTime)
        {
            if (!Allowed || displacement==null || displacement.Length!=LastTick+1) return;
            int tick=Mathf.Clamp(Mathf.FloorToInt(normalizedTime*LastTick+.0001f),0,LastTick);
            if (!Active) facing=transform.rotation;
            float scale=Mathf.Abs(transform.lossyScale.x);
            var physics=gameObject.scene.GetPhysicsScene();
            while(previous<tick)
            {
                int i=++previous;
                if(i==0)continue;
                Vector3 step=facing*(displacement[i]-displacement[i-1])*scale;
                if(!stopped && step.sqrMagnitude>1e-10f)
                {
                    float length=step.magnitude;
                    Vector3 feet=transform.position, dir=step/length;
                    int count=physics.CapsuleCast(feet+Vector3.up*(.37f*scale),feet+Vector3.up*(1.59f*scale),
                        .32f*scale,dir,hits,length+.02f*scale,collisionMask,QueryTriggerInteraction.Ignore);
                    float move=length;
                    if(count==hits.Length)move=0;
                    for(int j=0;j<count;j++)
                    {
                        if(hits[j].collider.transform.IsChildOf(transform))continue;
                        move=Mathf.Min(move,Mathf.Max(0,hits[j].distance-.02f*scale));
                    }
                    transform.position+=dir*move;
                    stopped=move<length;
                }
                if(spent || i<StartHit || i>EndHit)continue;
                Vector3 start=transform.position+facing*bladeBase[i]*scale;
                Vector3 end=transform.position+facing*tip[i]*scale;
                // Check the whole line from the chest. A wall behind the guard also blocks a thrust.
                Vector3 origin=transform.position+Vector3.up*(start.y-transform.position.y);
                float radius=.065f*scale;
                Vector3 line=end-origin;
                int n=physics.SphereCast(origin,radius,line.normalized,hits,line.magnitude,collisionMask,QueryTriggerInteraction.Ignore);
                if(n==hits.Length) { spent=true;continue; }
                int nearest=-1;
                for(int j=0;j<n;j++)
                {
                    if(hits[j].collider.transform.IsChildOf(transform))continue;
                    if(nearest<0 || hits[j].distance<hits[nearest].distance)nearest=j;
                }
                if(nearest<0)continue;
                var hit=hits[nearest];
                spent=true;
                if(Vector3.Dot(hit.point-start,end-start)<0)continue;
                if(authority is IDashAuthority combat) combat.Strike(hit.collider,hit.point,(end-start).normalized);
                else hit.collider.GetComponentInParent<IronDashTarget>()?.Receive(damage);
            }
        }
    }
}
