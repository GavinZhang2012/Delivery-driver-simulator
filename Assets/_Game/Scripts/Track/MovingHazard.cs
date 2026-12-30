using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// An oncoming hazard (a wrong-way delivery van): parked in its lane until the driver comes within
    /// <see cref="triggerDistance"/>, then drives toward them (-Z) for <see cref="travel"/> metres and
    /// stops. Deadly like any Obstacle; it never changes lanes, so its lane is simply closed for the
    /// whole stretch it sweeps.
    ///
    /// The reaction-spacing analysis and the passability bot both treat the full sweep
    /// (<see cref="AuthoredSweepBack"/> / <see cref="SweepBounds"/>) as a lane wall, so the escape lane
    /// is always readable. Pool-safe: <see cref="ResetHazard"/> runs every time the chunk is placed.
    /// </summary>
    public class MovingHazard : Obstacle
    {
        [Header("Oncoming")]
        [Tooltip("Starts driving when the player is this close (metres, along Z).")]
        [SerializeField, Min(5f)] private float triggerDistance = 45f;
        [Tooltip("Driving speed toward the player (m/s).")]
        [SerializeField, Min(0f)] private float driveSpeed = 7f;
        [Tooltip("How far it drives before stopping (metres). Keep the end inside the chunk's flat-zone rules.")]
        [SerializeField, Min(0f)] private float travel = 24f;
        [Tooltip("Low car (roof ~1.2 m): jump onto its roof and ride it / hop to the next one. The lane stays open (a jump row), not closed.")]
        [SerializeField] private bool hoppable;

        private static PlayerController player;   // Found once, not per frame.
        private float travelled;
        private bool driving;

        public float Travel => travel;
        /// <summary>A low car you can jump onto (its lane counts as a jump, not a wall).</summary>
        public bool Hoppable => hoppable;
        public float DriveSpeed => driveSpeed;
        public bool IsDriving => driving;

        /// <summary>World bounds covering where it is now AND everywhere it will still drive.</summary>
        public Bounds SweepBounds
        {
            get
            {
                var col = GetComponent<Collider>();
                Bounds b = col.bounds;
                float left = Mathf.Max(0f, travel - travelled);
                b.Encapsulate(new Vector3(b.center.x, b.center.y, b.min.z - left));
                return b;
            }
        }

        public void ResetHazard()
        {
            travelled = 0f;
            driving = false;
        }

        private void Update()
        {
            if (travelled >= travel) return;
            if (player == null)
            {
                player = FindAnyObjectByType<PlayerController>();
                if (player == null) return;
            }
            if (!driving)
            {
                float ahead = transform.position.z - player.transform.position.z;
                if (ahead > 0f && ahead < triggerDistance && !player.IsCrashed) driving = true;
                else return;
            }
            float step = Mathf.Min(driveSpeed * Time.deltaTime, travel - travelled);
            travelled += step;
            transform.localPosition += Vector3.back * step;   // Chunk-local: survives the floating-origin shift.
        }
    }
}
