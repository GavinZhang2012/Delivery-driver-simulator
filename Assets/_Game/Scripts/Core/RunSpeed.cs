using UnityEngine;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// The run's forward speed: starts moderate, eases up along a curve, never passes a hard cap.
    /// It lives on the run, not on a track or theme, so switching maps through a choice tunnel
    /// keeps the speed you've built up.
    /// </summary>
    public class RunSpeed : MonoBehaviour
    {
        [Header("Speed Curve")]
        [Tooltip("Metres per second at the start of a run.")]
        [SerializeField, Min(0f)] private float startSpeed = 12f;

        [Tooltip("Hard cap. Speed never goes above this.")]
        [SerializeField, Min(0f)] private float maxSpeed = 30f;

        [Tooltip("Seconds of running to go from start speed to the cap.")]
        [SerializeField, Min(1f)] private float rampDuration = 150f;

        [Tooltip("Shape of the ramp. X = 0..1 of ramp time, Y = 0..1 from start to max speed.")]
        [SerializeField] private AnimationCurve rampCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 1.7f),
            new Keyframe(1f, 1f, 0f, 0f));

        public float CurrentSpeed { get; private set; }
        public float Elapsed { get; private set; }
        public float Distance { get; private set; }
        public bool IsRunning { get; private set; }
        public float MaxSpeed => maxSpeed;

        /// <summary>0 at start speed, 1 at the cap. Handy for FOV kicks, music, spawn density.</summary>
        public float Normalized => Mathf.InverseLerp(startSpeed, maxSpeed, CurrentSpeed);

        private void Awake() => CurrentSpeed = startSpeed;

        public void Begin()
        {
            Elapsed = 0f;
            Distance = 0f;
            CurrentSpeed = startSpeed;
            IsRunning = true;
        }

        public void Stop() => IsRunning = false;

        /// <summary>Jump to a point on the speed curve (resume a run, debug/testing).</summary>
        public void SetElapsed(float seconds)
        {
            Elapsed = Mathf.Max(0f, seconds);
            CurrentSpeed = Mathf.Min(maxSpeed, Mathf.LerpUnclamped(startSpeed, maxSpeed, rampCurve.Evaluate(Mathf.Clamp01(Elapsed / rampDuration))));
        }

        public float RampDuration => rampDuration;

        private void Update()
        {
            if (!IsRunning) return;
            Elapsed += Time.deltaTime;
            float t = rampCurve.Evaluate(Mathf.Clamp01(Elapsed / rampDuration));
            CurrentSpeed = Mathf.Min(maxSpeed, Mathf.LerpUnclamped(startSpeed, maxSpeed, t));
            Distance += CurrentSpeed * Time.deltaTime;
        }
    }
}
