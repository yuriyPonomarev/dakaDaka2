using Emberdelve.Core;
using Emberdelve.Combat;
using Emberdelve.Data;
using UnityEngine;

namespace IronExecutionerMotion
{
    // DakaDaka variant. Use the scene authority for teams, stats, cooldown, armour and guard.
    [RequireComponent(typeof(IronExecutionerDash),typeof(HealthComponent))]
    public sealed class IronExecutionerCombat : MonoBehaviour, IDashAuthority, ICombatEntity, IActiveWeaponProvider
    {
        public WeaponData weapon;
        LocalCombatAuthority resolver;
        HealthComponent hp;
        public int CombatId { get; private set; }
        public EntityKind Kind => EntityKind.Enemy;
        public int TeamId => CombatTeams.MonsterTeam;
        public Vector3 CombatCenter => transform.position+Vector3.up*1.12f;
        public Collider HeadCollider => null;
        public WeaponData ActiveWeapon => weapon;
        public bool IsDead => !hp || hp.IsDead;
        public float CurrentHealth => hp ? hp.CurrentHealth : 0;
        public float MaxHealth => hp ? hp.MaxHealth : 0;
        public bool CanAct => isActiveAndEnabled && !NetRole.IsClientOnly && !IsDead && weapon && resolver;

        void OnEnable()
        {
            ObserveHealth();
            if(!NetRole.IsClientOnly)Bind(FindFirstObjectByType<LocalCombatAuthority>());
        }
        void ObserveHealth()
        {
            hp=GetComponent<HealthComponent>();
            hp.Died-=OnDeath;
            hp.Died+=OnDeath;
        }
        void OnDeath()
        {
            GetComponent<IronExecutionerDash>().Cancel();
            GetComponent<Animator>().SetTrigger("Death");
        }
        public void Bind(LocalCombatAuthority sceneAuthority)
        {
            if(NetRole.IsClientOnly)return;
            ObserveHealth();
            resolver=sceneAuthority;
            if(CombatId==0) CombatId=CombatRegistry.AllocateId();
            CombatRegistry.Register(CombatId,this);
        }
        void OnDisable()
        {
            if(hp)hp.Died-=OnDeath;
            if(CombatId!=0)CombatRegistry.Unregister(CombatId,this);
            CombatId=0;
        }
        public void ApplyDamage(DamageInfo damage)
        {
            if(!NetRole.IsClientOnly && hp)hp.ApplyDamage(damage);
        }
        public void Strike(Collider other,Vector3 contact,Vector3 direction)
        {
            if(!CanAct)return;
            var target=other.GetComponentInParent<ICombatEntity>();
            if(target==null || target.IsDead || !CombatTeams.AreHostile(this,target))return;
            var attack=new AttackIntent(CombatId,Kind,weapon,1f,CombatCenter,direction,weapon.reach,
                CombatRegistry.NextSequence(CombatId),resolver.Now);
            resolver.SubmitAttack(attack,new HitCandidate(target.CombatId,contact,false));
        }
    }
}
