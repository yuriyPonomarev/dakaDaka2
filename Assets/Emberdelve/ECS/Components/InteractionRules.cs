using UnityEngine;

namespace Emberdelve.Interaction
{
    /// <summary>R2: a host that tells interactables how far an interaction may reach (the authority range from the game config).</summary>
    public interface IInteractionRulesSource
    {
        float InteractionReach { get; }
    }

    /// <summary>Shared distance test. Scene probes keep the minimum reach of the old colliders.</summary>
    public static class InteractionRange
    {
        public const float DefaultReach = 3f;
        public const float LineOfSightSlack = .12f;

        public static bool WithinReach(float distance, float reach) =>
            IsFinite(distance) && IsFinite(reach) && distance >= 0f && distance <= reach;

        public static float ReachOf(object host)
        {
            if (!(host is IInteractionRulesSource source)) return DefaultReach;
            float reach = source.InteractionReach;
            return IsFinite(reach) && reach > 0f ? reach : DefaultReach;
        }

        public static bool CanStart(bool hasActor, bool alive, bool hasTarget, float reach, out string reason)
        {
            reason = null;
            if (!hasActor)
            {
                reason = "No one is interacting";
                return false;
            }

            if (!alive)
            {
                reason = "The dead cannot interact";
                return false;
            }

            if (!hasTarget)
            {
                reason = "Nothing to interact with";
                return false;
            }

            if (!IsFinite(reach))
            {
                reason = "Invalid interaction reach";
                return false;
            }
            return true;
        }

        public static bool TryMeasure(Vector3 origin, Vector3 point, float reach, out float distance, out string reason)
        {
            reason = null;
            distance = 0f;
            if (!IsFinite(point))
            {
                reason = "Invalid interaction target point";
                return false;
            }

            distance = Vector3.Distance(origin, point);
            if (!WithinReach(distance, Mathf.Max(0.5f, reach)))
            {
                reason = "Too far away";
                return false;
            }

            return true;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public static bool IsFinite(Vector3 value) =>
            IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }
}
