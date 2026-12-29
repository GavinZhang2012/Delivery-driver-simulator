using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// A package lying on the road. Run through it to pick it up (+1 carriedPackages, or +2 for a
    /// DOUBLE package: two boxes stacked in one spot, each worth more).
    /// Lives inside a chunk prefab, so it's pooled with the chunk: TrackSegment.OnSpawned resets it.
    /// The root holds a generous trigger box (Pickup layer); only the child visual spins and bobs, so
    /// the physics collider itself never moves.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class PackagePickup : MonoBehaviour
    {
        [Header("Look")]
        [SerializeField] private Transform visual;
        [SerializeField] private float spinSpeed = 110f;
        [SerializeField, Min(0f)] private float bobHeight = 0.12f;
        [SerializeField, Min(0f)] private float bobSpeed = 3f;
        [Tooltip("Second box stacked on top, shown only for a DOUBLE package.")]
        [SerializeField] private GameObject doubleVisual;

        private Collider trigger;
        private Vector3 visualBase;
        private float phase;

        public bool IsCollected { get; private set; }
        /// <summary>Packages in this spot: 1, or 2 for a double (set by the DeliveryDirector).</summary>
        public int Count { get; private set; } = 1;
        public bool IsDouble => Count > 1;

        public void SetCount(int count)
        {
            Count = Mathf.Max(1, count);
            if (doubleVisual != null) doubleVisual.SetActive(IsDouble);
        }

        private void Awake()
        {
            trigger = GetComponent<Collider>();
            trigger.isTrigger = true;
            if (visual != null) visualBase = visual.localPosition;
            phase = Random.value * 10f;
        }

        public void ResetPickup()
        {
            if (trigger == null) Awake();
            IsCollected = false;
            trigger.enabled = true;
            if (visual != null) visual.gameObject.SetActive(true);
            SetCount(1);
        }

        private void Update()
        {
            if (IsCollected || visual == null) return;
            float t = Time.time + phase;
            visual.localRotation = Quaternion.Euler(0f, t * spinSpeed, 0f);
            visual.localPosition = visualBase + Vector3.up * (Mathf.Sin(t * bobSpeed) * bobHeight);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (IsCollected) return;
            var carrier = other.GetComponent<DeliveryCarrier>();
            if (carrier == null || !carrier.CollectPackage(Count)) return;
            IsCollected = true;
            trigger.enabled = false;
            if (visual != null) visual.gameObject.SetActive(false);
        }
    }
}
