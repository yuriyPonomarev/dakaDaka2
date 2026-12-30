#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Data;

namespace Emberdelve.Combat
{
    /// <summary>
    /// Anything that can carry a temporary status. The combat authority is the only thing that calls
    /// <see cref="ApplyStatus"/>, so a skill never writes state onto its own target the way a hack
    /// would: it asks the authority, and the authority decides whether that target may have it.
    /// </summary>
    public interface IStatusTarget
    {
        void ApplyStatus(StatusSpec spec, int sourceCombatId);
        void ClearStatuses();
        bool HasStatus(StatusKind kind);
    }

    public interface IStatusModifiers : IMovementStatus
    {
        float OutgoingDamageMultiplier { get; }
        int Version { get; }
    }

    public interface ITrainingStatus : IStatusTarget, IStatusModifiers
    {
        int ActiveCount { get; }
        float RemainingOf(StatusKind kind);
        float DamageOverTimeDealt { get; }
        int DamageOverTimeTicks { get; }
        bool enabled { get; set; }
        void Tick(float deltaTime);
    }
}
#endif
