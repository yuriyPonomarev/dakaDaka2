// Isolated import test fixture only, excluded from both packages.
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Combat;
public sealed class DashTestPlayer : MonoBehaviour, ICombatEntity
{
    public HealthComponent hp;
    public int CombatId {get;set;}
    public int TeamId => CombatTeams.PlayerTeam;
    public EntityKind Kind => EntityKind.LocalPlayer;
    public Vector3 CombatCenter => transform.position;
    public Collider HeadCollider => null;
    public bool IsDead => hp.IsDead;
    public float CurrentHealth => hp.CurrentHealth;
    public float MaxHealth => hp.MaxHealth;
    public void ApplyDamage(DamageInfo info) => hp.ApplyDamage(info);
}
