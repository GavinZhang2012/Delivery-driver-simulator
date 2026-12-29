using System;
using System.Collections.Generic;
using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Hands out deliveries. Every chunk laid on the track gets 2-3 packages, and every package is
    /// matched to its own house a few chunks further on, so several orders are open at once.
    ///   - Run through a package to pick it up.
    ///   - Pass its house in ANY lane and the carrier throws it to the porch automatically.
    ///   - Miss a package (or somehow get past its house still holding it) = missPenalty points lost.
    /// Unused package spots stay hidden; houses line the whole road and are red unless addressed (purple).
    ///
    /// Sits next to the SegmentSpawner and listens to its events, so chunk pooling keeps working.
    /// </summary>
    public class DeliveryDirector : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private SegmentSpawner spawner;
        [SerializeField] private PlayerController player;
        [SerializeField] private DeliveryCarrier carrier;

        [Header("Density")]
        [Tooltip("Packages switched on in each chunk (min, max). Limited by the chunk's package spots.")]
        [SerializeField] private Vector2Int packagesPerChunk = new Vector2Int(2, 3);
        [Tooltip("Track length at the start of a run with no packages.")]
        [SerializeField, Min(0f)] private float firstDeliveryAfter = 40f;
        [Tooltip("A package's house appears this many chunks (min, max) after the package's chunk.")]
        [SerializeField] private Vector2Int houseAfterChunks = new Vector2Int(1, 3);
        [Tooltip("Never switch a package on closer than this ahead of the player.")]
        [SerializeField, Min(10f)] private float minLeadDistance = 30f;
        [Tooltip("Safety cap on orders open at the same time.")]
        [SerializeField, Min(1)] private int maxOpenOrders = 40;
        [Tooltip("Chance that a package spot holds a DOUBLE: two packages in one spot for one house, each worth more (DeliveryCarrier > Double Multiplier).")]
        [SerializeField, Range(0f, 1f)] private float doubleChance = 0.25f;

        [Header("Penalty")]
        [SerializeField, Min(0)] private int missPenalty = 50;

        private class Job
        {
            public Transform packageSlot;
            public PackagePickup package;
            public DeliveryTarget house;
            public int chunksUntilHouse;
            public int count = 1;   // 2 = double package
            // Latched once picked up: the pickup object goes back to the pool with its chunk and may
            // be reused further up the road, so it's never read again after this.
            public bool collected;
        }

        private readonly List<Job> jobs = new List<Job>();
        private float metresLaid;

        /// <summary>Raised with the reason when a delivery is missed.</summary>
        public event Action<string> DeliveryMissed;
        public event Action DeliveryCompleted;

        public int OpenOrders => jobs.Count;
        public int MissPenalty => missPenalty;
        /// <summary>Points the most recent miss cost (double for a missed double package).</summary>
        public int LastMissPenalty { get; private set; }
        public float DoubleChance { get => doubleChance; set => doubleChance = Mathf.Clamp01(value); }
        public float LastMissTime { get; private set; } = -100f;
        public string LastMissReason { get; private set; } = "";

        /// <summary>Lane of the nearest package still ahead (null = none). Used by test bots.</summary>
        public int? TargetLane
        {
            get
            {
                var next = NextPackage();
                return next == null ? (int?)null : Mathf.Clamp(Mathf.RoundToInt(next.package.transform.position.x / player.LaneWidth), -1, 1);
            }
        }

        /// <summary>One-line hint for the HUD.</summary>
        public string Status
        {
            get
            {
                if (player == null) return "-";
                float pz = player.transform.position.z;
                var pkg = NextPackage();
                Job house = null;
                foreach (var j in jobs)
                    if (j.collected && j.house != null && !j.house.Served && (house == null || j.house.transform.position.z < house.house.transform.position.z)) house = j;
                string a = pkg != null ? $"Next {(pkg.count > 1 ? "DOUBLE package" : "package")}: {LaneName(TargetLane ?? 0)} lane, {pkg.package.transform.position.z - pz:0} m" : "No package ahead";
                string b = house != null ? $"   |   Next house ({(house.house.Side < 0 ? "left" : "right")}{(house.count > 1 ? ", x2" : "")}): {house.house.transform.position.z - pz:0} m" : "";
                return a + b;
            }
        }

        private Job NextPackage()
        {
            if (player == null) return null;
            float pz = player.transform.position.z;
            Job best = null;
            foreach (var j in jobs)
            {
                if (j.collected) continue;
                float z = j.package.transform.position.z;
                if (z > pz - 1f && (best == null || z < best.package.transform.position.z)) best = j;
            }
            return best;
        }

        private static string LaneName(int lane) => lane < 0 ? "left" : lane > 0 ? "right" : "middle";

        private void OnEnable()
        {
            if (spawner != null)
            {
                spawner.SegmentPlaced += OnPlaced;
                spawner.SegmentRecycled += OnRecycled;
                spawner.Rebuilding += ResetRun;
            }
            if (carrier != null) carrier.PackageThrown += OnThrown;
            ResetRun();
        }

        private void OnDisable()
        {
            if (spawner != null)
            {
                spawner.SegmentPlaced -= OnPlaced;
                spawner.SegmentRecycled -= OnRecycled;
                spawner.Rebuilding -= ResetRun;
            }
            if (carrier != null) carrier.PackageThrown -= OnThrown;
        }

        private void ResetRun()
        {
            foreach (var j in jobs) if (j.collected && carrier != null) carrier.DropPackage(Remaining(j));   // Track re-laid: those addresses are gone.
            jobs.Clear();
            metresLaid = 0f;
        }

        private void Update()
        {
            if (player == null || player.IsCrashed) return;
            float pz = player.transform.position.z;
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                Job j = jobs[i];
                if (!j.collected && j.package.IsCollected)
                {
                    j.collected = true;
                    Trace($"package picked up (player z {pz:0}), {jobs.Count} order(s) open");
                }
                if (!j.collected)
                {
                    if (j.package.transform.position.z < pz - 1.5f) Miss(j, "Missed a package");
                }
                else if (j.house != null && !j.house.Served && j.house.ZoneEndZ < pz - 0.5f)
                {
                    Miss(j, "Drove past a delivery address");
                }
            }
        }

        // =====================================================================
        // Placing packages and houses
        // =====================================================================

        private void OnPlaced(TrackSegment seg)
        {
            // Address waiting orders first (oldest first), then hand out new packages in this chunk.
            AssignHouses(seg, null);
            metresLaid += seg.ChunkLength;
            if (metresLaid < firstDeliveryAfter) return;
            int count = UnityEngine.Random.Range(packagesPerChunk.x, packagesPerChunk.y + 1);
            for (int i = 0; i < count && jobs.Count < maxOpenOrders; i++)
                if (StartJob(seg) == null) break;
        }

        /// <summary>Dev/testing: start one extra order in the nearest chunk ahead with a free package spot.</summary>
        public bool StartDeliveryNow()
        {
            if (player == null || spawner == null) return false;
            Job job = null;
            foreach (var seg in spawner.ActiveSegments)   // Track order: package first, then the chunks after it.
            {
                if (job == null) job = StartJob(seg);
                else AssignHouses(seg, job);
            }
            return job != null;
        }

        private Job StartJob(TrackSegment seg)
        {
            if (player == null || seg.StartZ < player.transform.position.z + minLeadDistance) return null;
            Transform slot = PickFree(seg.PackageSlots);
            if (slot == null) return null;
            var package = slot.GetComponentInChildren<PackagePickup>(true);
            if (package == null) return null;
            slot.gameObject.SetActive(true);
            int count = UnityEngine.Random.value < doubleChance ? 2 : 1;
            package.SetCount(count);
            var job = new Job
            {
                packageSlot = slot,
                package = package,
                count = count,
                chunksUntilHouse = UnityEngine.Random.Range(houseAfterChunks.x, houseAfterChunks.y + 1),
            };
            jobs.Add(job);
            return job;
        }

        /// <summary>Counts this chunk toward each waiting order's house, and places the houses that are due.</summary>
        private void AssignHouses(TrackSegment seg, Job only)
        {
            if (player == null) return;
            bool ahead = seg.StartZ >= player.transform.position.z;
            foreach (var j in jobs)
            {
                if (j.house != null || (only != null && j != only)) continue;
                if (--j.chunksUntilHouse > 0 || !ahead) continue;
                DeliveryTarget house = PickFreeHouse(seg.HouseSlots);
                if (house == null) continue;   // Every house here already waits for something: try the next chunk.
                j.house = house;
                j.house.SetTarget(true, j.count);   // Red -> purple.
            }
        }

        /// <summary>A random spot in this list that isn't already in use.</summary>
        private static Transform PickFree(IReadOnlyList<Transform> slots)
        {
            int count = 0;
            foreach (var s in slots) if (s != null && !s.gameObject.activeSelf) count++;
            if (count == 0) return null;
            int pick = UnityEngine.Random.Range(0, count);
            foreach (var s in slots) if (s != null && !s.gameObject.activeSelf && pick-- == 0) return s;
            return null;
        }

        /// <summary>A random red house (not already waiting for a package) from this chunk.</summary>
        private static DeliveryTarget PickFreeHouse(IReadOnlyList<Transform> slots)
        {
            int count = 0;
            foreach (var s in slots) if (Free(s)) count++;
            if (count == 0) return null;
            int pick = UnityEngine.Random.Range(0, count);
            foreach (var s in slots) if (Free(s) && pick-- == 0) return s.GetComponent<DeliveryTarget>();
            return null;

            static bool Free(Transform s) => s != null && s.gameObject.activeInHierarchy && s.TryGetComponent<DeliveryTarget>(out var h) && h.IsAvailable;
        }

        private void OnRecycled(TrackSegment seg)
        {
            float pz = player != null ? player.transform.position.z : 0f;
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                Job j = jobs[i];
                if (!j.collected && j.packageSlot.IsChildOf(seg.transform)) { Cancel(j); continue; }   // Chunk swapped out ahead (e.g. a Choice Tunnel).
                if (j.house == null || j.house.Served || !j.house.transform.IsChildOf(seg.transform)) continue;
                if (j.collected && j.house.ZoneEndZ < pz) { Miss(j, "Drove past a delivery address"); continue; }
                j.count = Remaining(j);   // Half a double already delivered: only the rest is still owed.
                j.house.SetTarget(false);
                j.house = null;
                j.chunksUntilHouse = 0;   // Re-address it to the next chunk laid.
            }
        }

        // =====================================================================
        // Outcomes
        // =====================================================================

        private void OnThrown(DeliveryTarget target)
        {
            int i = jobs.FindIndex(j => j.house == target);
            if (i < 0 || !target.Served) return;   // A double stays open until its second package is thrown.
            jobs.RemoveAt(i);
            DeliveryCompleted?.Invoke();
        }

        private void Miss(Job j, string reason)
        {
            if (carrier != null)
            {
                int lost = Remaining(j);
                LastMissPenalty = missPenalty * Mathf.Max(1, lost);
                carrier.ApplyMissPenalty(LastMissPenalty);   // A missed double costs double.
                if (j.collected) carrier.DropPackage(lost);
            }
            HideHouse(j);
            jobs.Remove(j);
            LastMissTime = Time.time;
            LastMissReason = reason;
            Trace($"MISSED: {reason} (player z {(player != null ? player.transform.position.z : 0f):0})");
            DeliveryMissed?.Invoke(reason);
        }

        /// <summary>Drop an order without a penalty.</summary>
        private void Cancel(Job j)
        {
            if (!j.collected) j.packageSlot.gameObject.SetActive(false);
            else if (carrier != null) carrier.DropPackage(Remaining(j));
            HideHouse(j);
            jobs.Remove(j);
        }

        /// <summary>Packages of this order not yet thrown at its house.</summary>
        private static int Remaining(Job j) => Mathf.Max(0, j.count - (j.house != null ? j.house.PackagesThrown : 0));

        private static void HideHouse(Job j)
        {
            if (j.house == null || j.house.Served) return;
            j.house.SetTarget(false);   // Back to a plain red house.
        }

        private static void Trace(string s)
        {
            if (Debug.isDebugBuild) Debug.Log("[Deliveries] " + s);
        }
    }
}
