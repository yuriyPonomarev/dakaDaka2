using UnityEngine;

namespace Emberdelve.AI
{
    // Only installed on the pelvis, torso and skull. A brush against a wall
    // or a planted foot must not disassemble a standing skeleton.
    public sealed class SkeletonImpact : MonoBehaviour
    {
        internal SkeletonBreak Owner;

        void OnCollisionEnter(Collision collision)
        {
            for (int i = 0; i < collision.contactCount; i++)
                if (collision.GetContact(i).normal.y > .45f)
                {
                    Owner.Land();
                    return;
                }
        }
    }
}
