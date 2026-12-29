using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Decides where Priority Mystery Parcels (?) appear. Sits next to the SegmentSpawner and
    /// listens to SegmentPlaced: every chunk's ? spots start hidden (TrackSegment.OnSpawned), and
    /// this switches on at most one per chunk, with a minimum gap between parcels so they stay a treat.
    /// </summary>
    public class MysteryParcelDirector : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private SegmentSpawner spawner;

        [Header("Placement")]
        [Tooltip("Chance a chunk with a ? spot gets a parcel (once the gap below has passed).")]
        [SerializeField, Range(0f, 1f)] private float chancePerChunk = 0.5f;
        [Tooltip("Track at the start of a run with no parcels.")]
        [SerializeField, Min(0f)] private float firstParcelAfter = 120f;
        [Tooltip("At least this much track between two parcels.")]
        [SerializeField, Min(0f)] private float minGap = 160f;

        private float metresLaid, lastParcelAt;

        public float ChancePerChunk { get => chancePerChunk; set => chancePerChunk = Mathf.Clamp01(value); }
        public float MinGap { get => minGap; set => minGap = Mathf.Max(0f, value); }
        public int ParcelsPlaced { get; private set; }

        private void OnEnable()
        {
            if (spawner == null) return;
            spawner.SegmentPlaced += OnPlaced;
            spawner.Rebuilding += ResetRun;
            ResetRun();
        }

        private void OnDisable()
        {
            if (spawner == null) return;
            spawner.SegmentPlaced -= OnPlaced;
            spawner.Rebuilding -= ResetRun;
        }

        private void ResetRun()
        {
            metresLaid = 0f;
            lastParcelAt = float.NegativeInfinity;
        }

        private void OnPlaced(TrackSegment seg)
        {
            float here = metresLaid;
            metresLaid += seg.Length;
            var slots = seg.MysterySlots;
            if (slots.Count == 0 || here < firstParcelAfter || chancePerChunk <= 0f) return;   // 0 = parcels off entirely (bots).
            if (!seg.BonusMystery)   // Reward chunks (Double-Lane Squeeze) always pay out.
            {
                if (here - lastParcelAt < minGap) return;
                if (Random.value > chancePerChunk) return;
            }
            var slot = slots[Random.Range(0, slots.Count)];
            if (slot == null) return;
            slot.gameObject.SetActive(true);
            lastParcelAt = here;
            ParcelsPlaced++;
        }
    }
}
