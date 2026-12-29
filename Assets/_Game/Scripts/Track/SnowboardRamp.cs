using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Marks a ramp wedge as a snowboard kicker. On foot it's just a ramp you run up and drop off.
    /// Riding the snowboard (Frostbite, E), leaving its lip launches you into big air (MapAbilities).
    /// The wedge mesh rises toward local +Z, so the lip is local z = 1.
    /// </summary>
    public class SnowboardRamp : MonoBehaviour
    {
        [Tooltip("Extra height of the jump off this ramp's lip (metres). 0 = the MapAbilities default.")]
        [SerializeField, Min(0f)] private float launchHeight = 0f;

        public float LaunchHeight => launchHeight;
        /// <summary>World z of the top edge (pure transform maths: works on freshly re-pooled chunks).</summary>
        public float LipZ => transform.TransformPoint(new Vector3(0f, 0f, 1f)).z;
    }
}
