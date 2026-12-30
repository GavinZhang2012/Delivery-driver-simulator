using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// A hazard that moves: parked until the driver comes within <see cref="triggerDistance"/>, then
    /// travels <see cref="travel"/> metres along <see cref="direction"/> (chunk-local) and stops.
    ///
    ///   Oncoming (direction -Z, PassBy.Dodge)       vans, sedans: the lane is closed for the whole sweep
    ///   Hop car  (hoppable)                          low taxis: jump ONTO the roof and ride
    ///   Roller   (direction -Z, PassBy.JumpOver)     bins, snowballs, moon rocks rolling at you: jump them
    ///   Flyer    (direction -Z, PassBy.SlideUnder)   drones / space junk at head height: slide under
    ///   Crosser  (direction ±X, PassBy.JumpOver)     trolleys, sleds rolling ACROSS the road: jump them
    ///
    /// The row analysis and the passability bot use the full sweep (<see cref="SweepOf"/> /
    /// <see cref="SweepBounds"/>), so every lane the hazard can reach is marked with what it takes to
    /// pass (a wall, a jump or a slide). Pool-safe: <see cref="ResetHazard"/> runs every time the chunk
    /// is placed (and the spawner's ApplyStretch puts it back on its parked spot).
    /// </summary>
    public class MovingHazard : Obstacle
    {
        public enum PassBy { Dodge, JumpOver, SlideUnder }

        [Header("Movement")]
        [Tooltip("Starts moving when the player is this close (metres, along Z).")]
        [SerializeField, Min(5f)] private float triggerDistance = 45f;
        [Tooltip("Speed (m/s).")]
        [SerializeField, Min(0f)] private float driveSpeed = 7f;
        [Tooltip("How far it moves before stopping (metres). Keep the whole sweep inside the chunk's flat-zone rules.")]
        [SerializeField, Min(0f)] private float travel = 24f;
        [Tooltip("Chunk-local direction it moves in: (0,0,-1) = toward the player, (±1,0,0) = across the road.")]
        [SerializeField] private Vector3 direction = Vector3.back;
        [Tooltip("How the player gets past it in its lane(s). Dodge = lane switch only.")]
        [SerializeField] private PassBy passBy = PassBy.Dodge;
        [Tooltip("Low car (roof ~1.2 m): jump onto its roof and ride it / hop to the next one. The lane stays open (a jump row), not closed.")]
        [SerializeField] private bool hoppable;
        [Tooltip("Optional visual that spins as it moves (a rolling bin / snowball / rock). Purely cosmetic.")]
        [SerializeField] private Transform spinner;
        [SerializeField, Min(0.05f)] private float spinRadius = 0.45f;

        private static PlayerController player;   // Found once, not per frame.
        private float travelled;
        private bool driving;

        public float Travel => travel;
        /// <summary>A low car you can jump onto (its lane counts as a jump, not a wall).</summary>
        public bool Hoppable => hoppable;
        public PassBy Pass => hoppable ? PassBy.JumpOver : passBy;
        /// <summary>Moves across the road (X) rather than toward the player.</summary>
        public bool Crossing => Mathf.Abs(Dir.x) > 0.5f;
        public float DriveSpeed => driveSpeed;
        public bool IsDriving => driving;
        private Vector3 Dir => direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.back;

        /// <summary>
        /// Bounds <paramref name="b"/> (its collider where it's parked, any space) grown to cover everywhere it
        /// will go over <paramref name="distance"/> metres. Chunks are never rotated, so local == world axes.
        /// </summary>
        public Bounds SweepOf(Bounds b, float distance)
        {
            var end = b;
            end.center += Dir * Mathf.Max(0f, distance);
            b.Encapsulate(end);
            return b;
        }

        /// <summary>Its authored (parked) bounds plus its whole path.</summary>
        public Bounds SweepOf(Bounds parked) => SweepOf(parked, travel);

        /// <summary>World bounds covering where it is now AND everywhere it will still go.</summary>
        public Bounds SweepBounds => SweepOf(GetComponent<Collider>().bounds, travel - travelled);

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
            Vector3 dir = Dir;
            transform.localPosition += dir * step;   // Chunk-local: survives the floating-origin shift.
            if (spinner != null)
            {
                // Roll: spin about the horizontal axis at right angles to the motion.
                Vector3 axis = Vector3.Cross(Vector3.up, dir);
                spinner.Rotate(axis, step / spinRadius * Mathf.Rad2Deg, Space.World);
            }
        }
    }
}
