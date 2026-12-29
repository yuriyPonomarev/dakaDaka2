using UnityEngine;

namespace Emberdelve.Core
{
    // Environmental effects need only the feet and life state of the bodies on this floor.
    public interface IFloorBody
    {
        Vector3 Feet { get; }
        bool IsDead { get; }
    }
}
