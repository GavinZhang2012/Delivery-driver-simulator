using DeliveryDriver.Player;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// Code-only camera feel, layered on top of the ChaseCamera (runs after it each LateUpdate):
    ///   - FOV widens smoothly with the run's base speed, plus an extra punch while Espresso Overdrive is on.
    ///   - Short decaying shake ("trauma") on obstacle smashes, Bubble Wrap pops and the Game Over crash.
    /// Purely visual: the camera's offset and lens only. No physics, hitboxes or gameplay are touched.
    /// Camera Shake can be switched off in Settings (GameSettings.CameraShake).
    /// </summary>
    [DefaultExecutionOrder(100)]   // After ChaseCamera has placed the camera this frame.
    [RequireComponent(typeof(Camera))]
    public class CameraJuice : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerController player;

        [Header("Field of View")]
        [Tooltip("FOV at the start speed.")]
        [SerializeField, Range(40f, 110f)] private float minFov = 70f;
        [Tooltip("FOV at the speed cap.")]
        [SerializeField, Range(40f, 120f)] private float maxFov = 80f;
        [Tooltip("Base speed that counts as 'the cap' for the FOV (m/s).")]
        [SerializeField, Min(1f)] private float fovTopSpeed = 30f;
        [Tooltip("Extra FOV while Espresso Overdrive is active.")]
        [SerializeField, Range(0f, 30f)] private float espressoFovPunch = 9f;
        [Tooltip("Seconds for the FOV to catch up (smoothing).")]
        [SerializeField, Min(0.01f)] private float fovSmoothTime = 0.35f;

        [Header("Shake")]
        [Tooltip("Max positional shake (metres) at full trauma.")]
        [SerializeField, Min(0f)] private float shakeIntensity = 0.35f;
        [Tooltip("Max roll (degrees) at full trauma.")]
        [SerializeField, Min(0f)] private float shakeRoll = 2.5f;
        [Tooltip("Trauma lost per second (higher = shorter shakes).")]
        [SerializeField, Min(0.1f)] private float shakeDecay = 2.2f;
        [SerializeField, Min(1f)] private float shakeFrequency = 22f;
        [Tooltip("Trauma added (0..1) by each event.")]
        [SerializeField, Range(0f, 1f)] private float smashTrauma = 0.35f;
        [SerializeField, Range(0f, 1f)] private float shieldPopTrauma = 0.55f;
        [SerializeField, Range(0f, 1f)] private float crashTrauma = 0.9f;

        private Camera cam;
        private PowerUpManager powerUps;
        private float fov, fovVel, trauma, seed;

        public float Trauma => trauma;
        public float CurrentFov => fov;

        /// <summary>Add shake (0..1). Anything can call it.</summary>
        public void AddTrauma(float amount) => trauma = Mathf.Clamp01(trauma + amount);

        private ChaseCamera chase;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (player != null) powerUps = player.GetComponent<PowerUpManager>();
            fov = cam.fieldOfView;
            seed = Random.value * 100f;
        }

        private void OnEnable()
        {
            if (player != null) player.Crashed += OnCrashed;
            if (powerUps != null) { powerUps.ObstacleShattered += OnShattered; powerUps.ShieldPopped += OnShieldPopped; }
            BreakableBarrier.AnyBroken += OnBarrierBroken;
        }

        private void OnDisable()
        {
            if (player != null) player.Crashed -= OnCrashed;
            if (powerUps != null) { powerUps.ObstacleShattered -= OnShattered; powerUps.ShieldPopped -= OnShieldPopped; }
            BreakableBarrier.AnyBroken -= OnBarrierBroken;
        }

        private void OnCrashed(string _) => AddTrauma(crashTrauma);
        private void OnShattered(Obstacle _) => AddTrauma(smashTrauma);
        private void OnShieldPopped() => AddTrauma(shieldPopTrauma);
        private void OnBarrierBroken(BreakableBarrier _) => AddTrauma(smashTrauma);

        private void LateUpdate()
        {
            if (player == null) return;
            float dt = Time.deltaTime;   // Frozen while paused, like the run.

            // ---- FOV: base speed (not the Espresso-boosted speed), then the Espresso punch on top.
            float n = Mathf.InverseLerp(player.StartSpeed, fovTopSpeed, player.BaseSpeed);
            float target = Mathf.Lerp(minFov, maxFov, n);
            if (powerUps != null && powerUps.IsActive(PowerUpType.EspressoOverdrive)) target += espressoFovPunch;
            target += espressoFovPunch * Mathf.Clamp01(player.AbilitySpeedMultiplier - 1f);   // Rocket (x1.8): full punch; snowboard: a little.
            if (dt > 0f) fov = Mathf.SmoothDamp(fov, target, ref fovVel, fovSmoothTime, Mathf.Infinity, dt);
            if (chase == null) chase = GetComponent<ChaseCamera>();
            float show = chase != null ? Mathf.Clamp01(chase.Showcase) : 0f;
            cam.fieldOfView = show > 0f ? Mathf.Lerp(fov, chase.ShowcaseFov, show) : fov;   // The menu's front view.

            // ---- Shake: offset on top of where the ChaseCamera put us this frame (never accumulates).
            if (trauma <= 0f) return;
            if (dt > 0f) trauma = Mathf.Max(0f, trauma - shakeDecay * dt);
            if (!GameSettings.CameraShake) return;
            float s = trauma * trauma;   // Squared: big hits shake hard, small ones barely.
            float t = Time.time * shakeFrequency;
            Vector3 offset = new Vector3(Noise(t, 0f), Noise(t, 1f), 0f) * (shakeIntensity * s);
            transform.position += transform.rotation * offset;
            transform.rotation *= Quaternion.Euler(0f, 0f, Noise(t, 2f) * shakeRoll * s);
        }

        private float Noise(float t, float channel) => Mathf.PerlinNoise(seed + channel * 10f, t) * 2f - 1f;
    }
}
