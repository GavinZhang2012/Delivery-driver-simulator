using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// Fixed chase camera: locked behind the player on Z, eases toward their lane on X,
    /// follows terrain height (ramps/hills) but only partly follows jumps, so the road
    /// doesn't bounce. Wide FOV that kicks wider with speed.
    /// LateUpdate = runs after every Update, so the player has already moved this frame.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class ChaseCamera : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private PlayerController player;

        [Header("Framing")]
        [SerializeField] private Vector3 offset = new Vector3(0f, 5f, -7.8f);   // High enough to see over a block to the row behind it.
        [SerializeField] private float lookAheadDistance = 14f;
        [SerializeField] private float lookHeight = 0.6f;
        [Tooltip("0 = camera stays centred on the road, 1 = fully follows the player's lane.")]
        [SerializeField, Range(0f, 1f)] private float lateralFollow = 0.55f;
        [SerializeField, Min(0f)] private float lateralSmoothTime = 0.12f;
        [Tooltip("How much of a jump the camera rises with (0 = ignores jumps).")]
        [SerializeField, Range(0f, 1f)] private float airFollow = 0.35f;
        [SerializeField, Min(0f)] private float heightSmoothTime = 0.2f;
        [Tooltip("How much of a drone lift the camera rises with (keeps the hovering driver in frame).")]
        [SerializeField, Range(0f, 1f)] private float liftFollow = 0.75f;

        [Header("Lens")]
        [SerializeField, Range(40f, 110f)] private float baseFov = 72f;
        [Tooltip("Extra FOV at top speed.")]
        [SerializeField, Range(0f, 30f)] private float speedFovBoost = 8f;

        [Header("Menu showcase (front view)")]
        [Tooltip("Front view used by the menu: camera this far in front of the courier, looking back at them.")]
        [SerializeField] private float showcaseDistance = 4.4f;
        [SerializeField] private float showcaseHeight = 1.8f;
        [SerializeField] private float showcaseLookHeight = 1.25f;
        [SerializeField, Range(30f, 90f)] private float showcaseFov = 48f;

        /// <summary>0 = normal chase view, 1 = the menu's front view. In between, the camera orbits round the courier.</summary>
        public float Showcase { get; set; }
        /// <summary>Front view only: shifts the courier sideways on screen (+ = to the right), to make room for a menu.</summary>
        public float ShowcaseShift { get; set; }
        public float ShowcaseFov => showcaseFov;

        private Camera cam;
        private float x, y, xVel, yVel;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            if (player != null) { x = player.transform.position.x * lateralFollow; y = player.transform.position.y; }
        }

        private void LateUpdate()
        {
            if (player == null) return;
            Vector3 p = player.transform.position;

            float targetX = p.x * lateralFollow;
            float targetY = Mathf.Lerp(player.LastGroundY, p.y, player.IsGrounded ? 1f : player.IsLifted ? liftFollow : airFollow);
            x = Mathf.SmoothDamp(x, targetX, ref xVel, lateralSmoothTime);
            y = Mathf.SmoothDamp(y, targetY, ref yVel, heightSmoothTime);

            var chasePos = new Vector3(x + offset.x, y + offset.y, p.z + offset.z);   // Z is rigid: fixed chase distance.
            var chaseLook = new Vector3(x, y + lookHeight, p.z + lookAheadDistance);
            float chaseFov = baseFov + speedFovBoost * player.SpeedNormalized;
            float s = Mathf.Clamp01(Showcase);
            if (s <= 0f)
            {
                transform.position = chasePos;
                transform.LookAt(chaseLook);
                cam.fieldOfView = chaseFov;
                return;
            }

            // Orbit (round the courier's right-hand side) between the chase view behind and the front view, in
            // polar coordinates about the courier, so the camera never passes through them.
            Vector3 a = chasePos - p, b = new Vector3(0f, showcaseHeight, showcaseDistance);
            float angA = Mathf.Atan2(a.x, a.z); if (angA < 0f) angA += 2f * Mathf.PI;   // Behind: ~180 deg.
            float angB = Mathf.Atan2(b.x, b.z);                                         // In front: 0.
            float ang = Mathf.Lerp(angA, angB, s);
            float r = Mathf.Lerp(new Vector2(a.x, a.z).magnitude, new Vector2(b.x, b.z).magnitude, s);
            transform.position = p + new Vector3(Mathf.Sin(ang) * r, Mathf.Lerp(a.y, b.y, s), Mathf.Cos(ang) * r);
            // The front view faces -Z, so screen-right is world -X: looking toward +X pushes the courier right.
            var frontLook = p + new Vector3(ShowcaseShift, showcaseLookHeight, 0f);
            transform.LookAt(Vector3.Lerp(chaseLook, frontLook, s));
            cam.fieldOfView = Mathf.Lerp(chaseFov, showcaseFov, s);
        }
    }
}
