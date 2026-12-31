using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// A floating, bobbing orange "!" (or, without the model, a pulsing gold beam + ring) over the porch of the NEXT house to deliver to (the same one the HUD's
    /// "Next house (left/right): X m" names). One shared object that hops between houses: it reads
    /// DeliveryDirector.NextHouse every frame, so the moment a package is thrown (house Served) or an order
    /// is missed it switches off or jumps straight to the next address. Visual only: it never touches the
    /// delivery maths or the porch triggers. No collider, no per-frame allocation.
    /// </summary>
    public class NextHouseBeacon : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private DeliveryDirector director;
        [Tooltip("Child holding the beam + ring (shown / hidden; this component stays enabled).")]
        [SerializeField] private Transform visual;
        [Tooltip("The floating \"!\" over the porch (Art/Props/Marker_Exclaim.glb). When set, it replaces the beam + ring.")]
        [SerializeField] private Transform mark;
        [SerializeField] private Transform beam;
        [SerializeField] private Transform ring;

        [Header("\"!\" mark")]
        [Tooltip("Height of the mark's centre above the porch landing point (m).")]
        [SerializeField] private float hoverHeight = 3.2f;
        [SerializeField, Min(0f)] private float bobHeight = 0.25f;
        [SerializeField, Min(0f)] private float bobSpeed = 2.5f;
        [Tooltip("Degrees per second it turns.")]
        [SerializeField] private float spinSpeed = 90f;
        [Tooltip("It swells by this fraction at the top of each pulse.")]
        [SerializeField, Range(0f, 1f)] private float markPulse = 0.12f;

        [Header("Pulse")]
        [SerializeField, Min(0.1f)] private float pulseSpeed = 4f;
        [Tooltip("Ring grows to this x its size at the top of each pulse.")]
        [SerializeField, Min(1f)] private float ringPulseScale = 1.35f;
        [Tooltip("Beam width swells by this fraction.")]
        [SerializeField, Range(0f, 1f)] private float beamPulse = 0.3f;

        private Vector3 beamScale, ringScale, markScale;

        /// <summary>The house the beacon is on (null = hidden). For tests.</summary>
        public DeliveryTarget Current { get; private set; }

        private void Awake()
        {
            if (beam != null) beamScale = beam.localScale;
            if (ring != null) ringScale = ring.localScale;
            if (mark != null) markScale = mark.localScale;
            if (visual != null) visual.gameObject.SetActive(false);
        }

        private void LateUpdate()   // After the director's Update, so a delivery this frame already shows.
        {
            DeliveryTarget house = director != null ? director.NextHouse : null;
            if (house != null && !house.isActiveAndEnabled) house = null;
            Current = house;
            bool show = house != null;
            if (visual != null && visual.gameObject.activeSelf != show) visual.gameObject.SetActive(show);
            if (!show) return;

            transform.position = house.LandingPoint;   // Follows floating-origin shifts too.
            float p = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
            if (mark != null)
            {
                mark.localPosition = Vector3.up * (hoverHeight + bobHeight * Mathf.Sin(Time.time * bobSpeed));
                mark.localRotation = Quaternion.Euler(0f, Time.time * spinSpeed, 0f);
                mark.localScale = markScale * (1f + markPulse * p);
            }
            if (ring != null) ring.localScale = Vector3.Scale(ringScale, new Vector3(Mathf.Lerp(1f, ringPulseScale, p), 1f, Mathf.Lerp(1f, ringPulseScale, p)));
            if (beam != null) beam.localScale = new Vector3(beamScale.x * (1f + beamPulse * p), beamScale.y, beamScale.z * (1f + beamPulse * p));
        }
    }
}
