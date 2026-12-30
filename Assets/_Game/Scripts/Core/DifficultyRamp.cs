using DeliveryDriver.Player;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// Distance-based difficulty. As the run's distance grows it:
    ///   - raises the player's BASE forward speed (start speed + speedRampRate per 100 m, capped at maxForwardSpeed),
    ///   - tightens the spawner's minReactionTime toward minReactionTimeFloor (never below it),
    ///   - raises the chance a breather chunk is swapped for one with obstacles, in step with the speed.
    /// Speed is the ONLY difficulty: every chunk is equally likely all run (SegmentSpawner ignores Easy/Medium/Hard).
    ///
    /// It only drives neutral hooks (PlayerController.BaseSpeedOverride, SegmentSpawner.SetReactionTightening
    /// and ObstacleDensityBias), so movement maths, power-ups and the reaction-spacing rule are untouched.
    /// Espresso multiplies on top of the ramped speed and eases back to it, not to the start speed.
    ///
    /// Everything is derived from distance, so a fresh run (BeginRun / Retry Shift reloads the scene)
    /// starts from zero again. A TrackTheme can override each value (0 = use the one here).
    /// </summary>
    public class DifficultyRamp : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerController player;
        [SerializeField] private SegmentSpawner spawner;

        [Header("Speed")]
        [Tooltip("Untick to fall back to the player's original time-based speed curve.")]
        [SerializeField] private bool rampEnabled = true;
        [Tooltip("Forward speed added per 100 m travelled (m/s). 0.15 = start 12 -> 15 at 2 km -> cap 24 at 8 km.")]
        [SerializeField, Min(0f)] private float speedRampRate = 0.15f;
        [Tooltip("Hard cap so runs stay playable (m/s).")]
        [SerializeField, Min(1f)] private float maxForwardSpeed = 24f;
        [Tooltip("Most the base speed may change per second (smooths map switches and test jumps).")]
        [SerializeField, Min(0.1f)] private float maxSpeedChangePerSecond = 4f;

        [Header("Reaction Time")]
        [Tooltip("minReactionTime tightens toward this as speed approaches the cap (seconds). Never tighter.")]
        [SerializeField, Min(0.05f)] private float minReactionTimeFloor = 0.45f;

        [Header("Obstacle Density")]
        [Tooltip("Chance a breather chunk (no obstacles) is swapped for one with obstacles from the very start of a run.")]
        [SerializeField, Range(0f, 1f)] private float obstacleDensityBase = 0.5f;
        [Tooltip("Unused: the swap chance now follows the speed (base -> cap). Kept so TrackTheme overrides still load.")]
        [SerializeField, Min(0f)] private float obstacleDensityRamp = 0.015f;
        [Tooltip("Swap chance at the top speed.")]
        [SerializeField, Range(0f, 1f)] private float obstacleDensityCap = 0.85f;

        private TrackTheme theme;
        private float distanceOffset, lastDistance, currentSpeed;

        public float SpeedRampRate => theme != null && theme.speedRampRate > 0f ? theme.speedRampRate : speedRampRate;
        public float MaxForwardSpeed => theme != null && theme.maxForwardSpeed > 0f ? theme.maxForwardSpeed : maxForwardSpeed;
        public float MinReactionTimeFloor => theme != null && theme.minReactionTimeFloor > 0f ? theme.minReactionTimeFloor : minReactionTimeFloor;
        public float ObstacleDensityRamp => theme != null && theme.obstacleDensityRamp > 0f ? theme.obstacleDensityRamp : obstacleDensityRamp;

        public bool RampEnabled { get => rampEnabled; set { rampEnabled = value; if (!value && player != null) player.BaseSpeedOverride = 0f; } }
        /// <summary>Distance the ramp is reading (run distance + any test skip).</summary>
        public float RampDistance => player != null ? player.Distance + distanceOffset : 0f;
        /// <summary>Ramped base speed the player is running at (before power-ups).</summary>
        public float CurrentBaseSpeed => currentSpeed;
        /// <summary>0 at the start speed, 1 at the cap.</summary>
        public float Difficulty01 => player == null ? 0f : Mathf.InverseLerp(player.StartSpeed, MaxForwardSpeed, currentSpeed);
        /// <summary>Base speed / start speed (1.0 at the start of a run).</summary>
        public float SpeedMultiplier => player != null && player.StartSpeed > 0f ? currentSpeed / player.StartSpeed : 1f;
        /// <summary>Breather swap chance: follows the SPEED (base at the start speed, cap at the top speed).</summary>
        public float ObstacleDensityBias => Mathf.Lerp(obstacleDensityBase, Mathf.Max(obstacleDensityBase, obstacleDensityCap), Difficulty01);

        public float TargetSpeedAt(float distance)
        {
            float start = player != null ? player.StartSpeed : 12f;
            return Mathf.Min(MaxForwardSpeed, start + SpeedRampRate * Mathf.Max(0f, distance) / 100f);
        }

        public void SetTheme(TrackTheme t) => theme = t;

        /// <summary>Back to the start of the ramp (start speed, base reaction time, no density bias).</summary>
        public void ResetRamp()
        {
            distanceOffset = 0f;
            lastDistance = player != null ? player.Distance : 0f;
            currentSpeed = TargetSpeedAt(lastDistance);
            Push();
        }

        /// <summary>Dev/testing: pretend the run has already covered this distance (jumps straight there).</summary>
        public void SkipTo(float distance)
        {
            if (player == null) return;
            distanceOffset = Mathf.Max(0f, distance) - player.Distance;
            lastDistance = player.Distance;
            currentSpeed = TargetSpeedAt(RampDistance);
            Push();
        }

        /// <summary>Dev/testing: jump to the distance where the speed cap is reached.</summary>
        public void SkipToMax()
        {
            float rate = Mathf.Max(0.0001f, SpeedRampRate);
            SkipTo((MaxForwardSpeed - (player != null ? player.StartSpeed : 12f)) / rate * 100f);
        }

        private void Awake()
        {
            if (player == null) { var run = GetComponent<DevRunManager>(); if (run != null) { player = run.Player; spawner = run.Spawner; } }
        }

        private void Start() => ResetRamp();

        private void Update()
        {
            if (player == null) return;
            if (!rampEnabled) { player.BaseSpeedOverride = 0f; if (spawner != null) { spawner.SetReactionTightening(0f, 0f); spawner.ObstacleDensityBias = 0f; } return; }

            // A new run (BeginRun zeroes Distance): start the ramp over.
            if (player.Distance < lastDistance - 1f) ResetRamp();
            lastDistance = player.Distance;

            float target = TargetSpeedAt(RampDistance);
            float dt = Time.deltaTime;
            currentSpeed = dt > 0f ? Mathf.MoveTowards(currentSpeed, target, maxSpeedChangePerSecond * dt) : currentSpeed;
            Push();
        }

        private void Push()
        {
            if (player == null || !rampEnabled) return;
            player.BaseSpeedOverride = Mathf.Max(0.01f, currentSpeed);
            if (spawner == null) return;
            spawner.SetReactionTightening(Difficulty01, MinReactionTimeFloor);
            spawner.ObstacleDensityBias = ObstacleDensityBias;
        }
    }
}
