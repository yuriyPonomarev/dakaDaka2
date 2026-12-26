using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UndeadMotion
{
    // One source of geometry for the baked pose and the physics handoff.
    [DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    public sealed class UndeadBreak : MonoBehaviour
    {
        [Serializable]
        public struct Part
        {
            public string label;
            public Mesh mesh;
            public Vector3 centre, velocity, spin;
            public float mass;
        }

        [SerializeField, HideInInspector] Part[] parts;
        [SerializeField, HideInInspector] SkinnedMeshRenderer skin;
        [SerializeField, HideInInspector] PhysicsMaterial surface;
        [SerializeField, HideInInspector] float impactTime;
        [Tooltip("World geometry that debris may hit. Ignore Raycast is used for the fragments themselves.")]
        public LayerMask environment = ~0;
        [Range(.25f,2f)] public float scatter = 1f;
        [Min(0), Tooltip("Seconds to retain the debris. Zero keeps it until the actor is reset or removed.")]
        public float lifetime;
        const int Layer = Physics.IgnoreRaycastLayer; // Layer mask, not a layer index.
        const int DebrisIndex = 2;
        static readonly int Death = Animator.StringToHash("Death");
        [SerializeField, HideInInspector] Transform sword;
        [SerializeField, HideInInspector] Vector3 swordPivot;
        [SerializeField, HideInInspector] Quaternion swordOrientation;
        [SerializeField, HideInInspector] float swordTime;
        Transform bladeBody;
        Animator animator;
        GameObject remains;
        float age;
        bool released;
        readonly List<(Collider a, Collider b)> separating = new List<(Collider, Collider)>();
        public Transform Remains => remains ? remains.transform : null;
        public bool Released => released;

        public void Configure(SkinnedMeshRenderer renderer, Part[] shapes, PhysicsMaterial material, float normalizedImpact)
        {
            skin=renderer;
            parts=shapes;
            surface=material;
            impactTime=normalizedImpact;
        }

        public void SetBlade(Transform bone,Vector3 pivot,Quaternion orientation,float releaseTime)
        {
            sword=bone;
            swordPivot=pivot;
            swordOrientation=orientation;
            swordTime=releaseTime;
        }

        void LateUpdate() => SampleAnimator();
        void FixedUpdate() => RefreshContacts();
        void OnDisable() => ResetDebris();

        public void SampleAnimator()
        {
            if(!animator)animator=GetComponent<Animator>();
            if(!animator || !animator.isInitialized || !skin)return;
            var state=animator.GetCurrentAnimatorStateInfo(0);
            float t=state.normalizedTime+.00001f;
            if(state.shortNameHash!=Death || (released && t<impactTime) || (bladeBody && t<swordTime))
            {
                if(released || remains)ResetDebris();
                return;
            }
            if(!released && sword && t>=swordTime)
            {
                if(!bladeBody)Release(true);
                // Before the armour breaks, the original skinned blade follows its live collider.
                sword.SetPositionAndRotation(bladeBody.TransformPoint(swordPivot),
                    bladeBody.rotation*swordOrientation);
            }
            if(t<impactTime)return;
            if(!released)Release(false);
            if(lifetime>0 && remains && (age+=Time.deltaTime)>=lifetime)Clear();
        }

        void Clear()
        {
            separating.Clear();
            bladeBody=null;
            if(!remains)return;
            remains.SetActive(false);
            if(Application.isPlaying)Destroy(remains);
            else DestroyImmediate(remains);
            remains=null;
        }

        public void ResetDebris()
        {
            Clear();
            if(released && skin)skin.forceRenderingOff=false;
            released=false;
            age=0;
        }

        void Release(bool bladeOnly)
        {
            if(parts==null || parts.Length==0)return;
            if(!remains)
            {
                remains=new GameObject(name+" Debris");
                SceneManager.MoveGameObjectToScene(remains,gameObject.scene);
                remains.transform.SetPositionAndRotation(transform.position,transform.rotation);
                remains.transform.localScale=transform.lossyScale;
            }
            var shapes=new Collider[parts.Length];
            var own=GetComponentsInChildren<Collider>();
            int ignore=LayerMask.GetMask("Emv_Player","Emv_Enemy","Emv_Loot","Emv_Interact","Emv_Projectile");
            float scale=Mathf.Abs(transform.lossyScale.x);
            for(int i=0;i<parts.Length;i++)
            {
                var part=parts[i];
                bool blade=part.label=="Greatsword";
                if(blade!=bladeOnly)
                {
                    if(blade)shapes[i]=bladeBody.GetComponent<Collider>();
                    continue;
                }
                var obj=new GameObject(part.label);
                obj.layer=DebrisIndex;
                obj.transform.SetParent(remains.transform,false);
                obj.transform.localPosition=part.centre;
                obj.AddComponent<MeshFilter>().sharedMesh=part.mesh;
                var visual=obj.AddComponent<MeshRenderer>();
                if(blade)
                {
                    bladeBody=obj.transform;
                    visual.enabled=false;
                }
                visual.sharedMaterial=skin.sharedMaterial;
                visual.shadowCastingMode=skin.shadowCastingMode;
                visual.receiveShadows=skin.receiveShadows;
                var body=obj.AddComponent<Rigidbody>();
                body.mass=part.mass;
                body.solverVelocityIterations=3;
                body.linearDamping=.16f;
                body.angularDamping=.40f;
                body.maxAngularVelocity=16;
                body.maxDepenetrationVelocity=2.5f;
                body.interpolation=RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
                var hull=obj.AddComponent<MeshCollider>();
                hull.convex=true;
                hull.sharedMesh=part.mesh;
                hull.sharedMaterial=surface;
                hull.contactOffset=.002f;
                hull.excludeLayers=ignore | ~(environment.value | Layer);
                shapes[i]=hull;
                foreach(var c in own)if(c.enabled)Physics.IgnoreCollision(hull,c);
                body.linearVelocity=transform.rotation*part.velocity*(scale*scatter);
                body.angularVelocity=transform.rotation*part.spin*scatter;
            }
            if(bladeOnly)return;
            if(bladeBody)bladeBody.GetComponent<MeshRenderer>().enabled=true;
            // Only overlapping shells are exempt, and only until they separate.
            // Floor, steps and walls respond from the first fixed step.
            Physics.SyncTransforms();
            for(int i=0;i<shapes.Length;i++)
                for(int j=0;j<i;j++)
                {
                    var a=shapes[i];
                    var b=shapes[j];
                    if(!Intersect(a,b))continue;
                    Physics.IgnoreCollision(a,b);
                    separating.Add((a,b));
                }
            released=true;
            skin.forceRenderingOff=true;
        }

        static bool Intersect(Collider a, Collider b) =>
            a && b && a.bounds.Intersects(b.bounds) &&
            Physics.ComputePenetration(a,a.transform.position,a.transform.rotation,
                b,b.transform.position,b.transform.rotation,out _,out _);

        public void RefreshContacts()
        {
            for(int i=separating.Count-1;i>=0;i--)
            {
                var pair=separating[i];
                if(Intersect(pair.a,pair.b))continue;
                if(pair.a && pair.b)Physics.IgnoreCollision(pair.a,pair.b,false);
                separating.RemoveAt(i);
            }
        }
    }
}

