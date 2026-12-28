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
        [SerializeField] private RunSpeed runSpeed;

        [Header("Framing")]
        [SerializeField] private Vector3 offset = new Vector3(0f, 3.4f, -6.8f);
        [SerializeField] private float lookAheadDistance = 9f;
        [SerializeField] private float lookHeight = 1.0f;
        [Tooltip("0 = camera stays centred on the road, 1 = fully follows the player's lane.")]
        [SerializeField, Range(0f, 1f)] private float lateralFollow = 0.55f;
        [SerializeField, Min(0f)] private float lateralSmoothTime = 0.12f;
        [Tooltip("How much of a jump the camera rises with (0 = ignores jumps).")]
        [SerializeField, Range(0f, 1f)] private float airFollow = 0.35f;
        [SerializeField, Min(0f)] private float heightSmoothTime = 0.2f;

        [Header("Lens")]
        [SerializeField, Range(40f, 110f)] private float baseFov = 72f;
        [Tooltip("Extra FOV at top speed.")]
        [SerializeField, Range(0f, 30f)] private float speedFovBoost = 8f;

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
            float targetY = Mathf.Lerp(player.LastGroundY, p.y, player.IsGrounded ? 1f : airFollow);
            x = Mathf.SmoothDamp(x, targetX, ref xVel, lateralSmoothTime);
            y = Mathf.SmoothDamp(y, targetY, ref yVel, heightSmoothTime);

            transform.position = new Vector3(x + offset.x, y + offset.y, p.z + offset.z);   // Z is rigid: fixed chase distance.
            transform.LookAt(new Vector3(x, y + lookHeight, p.z + lookAheadDistance));

            float speed01 = runSpeed != null ? runSpeed.Normalized : 0f;
            cam.fieldOfView = baseFov + speedFovBoost * speed01;
        }

        /// <summary>Call after teleporting the player so the camera doesn't swoop.</summary>
        public void SnapNow()
        {
            if (player == null) return;
            x = player.transform.position.x * lateralFollow;
            y = player.LastGroundY;
            xVel = yVel = 0f;
            LateUpdate();
        }
    }
}
