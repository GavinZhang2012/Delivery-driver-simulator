using DeliveryDriver.Core;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// An obstacle the level expects you to clear with a kicker (SnowboardRamp) and the map's gear:
    ///
    ///   Wall   too tall to jump, can't be punched or dodged where it stands: the only way past is to fly
    ///          off the kicker in front of it (lanes without a kicker are closed).
    ///   Roof   a long raised roof (parked truck / snow bank) you can only land on by flying off the
    ///          kicker in front of it. Riding it collects the packages on top; hitting its face crashes.
    ///
    /// Needs Snowboard (Frostbite) or Rocket (Zero-G), so like punch walls it's hidden on maps without it
    /// (TrackSegment.ApplyGating). TrackSegment.GetRows marks the lanes with a kicker in front as "Punch"
    /// (forced action, passable) and the rest as walls, so row spacing and the package route plan around it.
    /// </summary>
    public class KickerObstacle : Obstacle
    {
        [Tooltip("The map gear that launches you over / onto it.")]
        [SerializeField] private ThemeAbility needs = ThemeAbility.Snowboard;
        [Tooltip("Roof you land on (true) or wall you fly over (false).")]
        [SerializeField] private bool roof;

        public override ThemeAbility RequiredAbility => needs;
        public bool IsRoof => roof;
    }
}
