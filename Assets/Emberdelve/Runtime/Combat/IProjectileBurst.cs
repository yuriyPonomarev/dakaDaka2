using UnityEngine;

namespace Emberdelve.Combat
{
    /// <summary>
    /// A projectile model (<see cref="Emberdelve.Data.WeaponData.projectilePrefab"/>) that ends with an effect of its own, such as a
    /// fireball's burst, instead of vanishing where the flight ends. Presentation only: the authority has already decided every hit.
    /// The model owns its lifetime once <see cref="Burst"/> is called.
    /// </summary>
    public interface IProjectileBurst
    {
        /// <param name="point">Where the authority ended the flight.</param>
        /// <param name="onBody">True when the flight ended in a body, a guard or a shield; false on a wall, the floor or out of range.</param>
        void Burst(Vector3 point, bool onBody);
    }
}
