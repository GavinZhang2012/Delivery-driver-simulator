using DeliveryDriver.Core;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Marks a collider as "hitting this head-on ends the run". Clipping it from the side
    /// only knocks the player back to the lane they came from. Its top is walkable.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class Obstacle : MonoBehaviour
    {
        [Header("Obstacle")]
        [Tooltip("Shown on the delivery-failure screen. Make it funny.")]
        [SerializeField] private string crashReason = "Collided with municipal infrastructure";

        public string CrashReason => crashReason;

        /// <summary>
        /// The ability needed to get past this. The track must only place it on maps that grant it,
        /// otherwise it's an impossible wall. None = passable with the base moveset.
        /// </summary>
        public virtual ThemeAbility RequiredAbility => ThemeAbility.None;

        public bool IsPassableWith(MovementModifiers mods) =>
            RequiredAbility == ThemeAbility.None || (mods != null && mods.Has(RequiredAbility));
    }
}
