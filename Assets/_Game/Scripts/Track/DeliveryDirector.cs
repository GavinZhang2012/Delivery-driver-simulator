using System;
using System.Collections.Generic;
using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Hands out deliveries. Every chunk laid on the track gets 7-10 packages, and every package is
    /// matched to its own house a few chunks further on, so several orders are open at once.
    ///   - Run through a package to pick it up.
    ///   - Pass its house in ANY lane and the carrier throws it to the porch automatically.
    ///   - Miss a package (or somehow get past its house still holding it) and the order fails. No score is lost.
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
        [SerializeField] private Vector2Int packagesPerChunk = new Vector2Int(7, 10);
        [Tooltip("Track length at the start of a run with no packages.")]
        [SerializeField, Min(0f)] private float firstDeliveryAfter = 40f;
        [Tooltip("A package's house appears this many chunks (min, max) after the package's chunk.")]
        [SerializeField] private Vector2Int houseAfterChunks = new Vector2Int(1, 3);
        [Tooltip("Never switch a package on closer than this ahead of the player.")]
        [SerializeField, Min(10f)] private float minLeadDistance = 30f;
        [Tooltip("Safety cap on orders open at the same time.")]
        [SerializeField, Min(1)] private int maxOpenOrders = 120;
        [Tooltip("Chance that a package spot holds a DOUBLE: two packages in one spot for one house, each worth more (DeliveryCarrier > Double Multiplier).")]
        [SerializeField, Range(0f, 1f)] private float doubleChance = 0.25f;

        [Header("Collectable Route")]
        [Tooltip("Lay each chunk's packages along ONE route you can follow and grab them all: lane changes only where " +
                 "there's room at the current speed, never through a wall, never sideways up onto a platform. " +
                 "The route carries on from the previous chunk's. Off = random spots.")]
        [SerializeField] private bool collectableRoute = true;
        [Tooltip("Road needed per lane change, in seconds at the current speed (x the map's lane-change multiplier, so more on ice).")]
        [SerializeField, Min(0.05f)] private float laneChangeSeconds = 0.3f;
        [Tooltip("Never plan a lane change in less road than this (metres).")]
        [SerializeField, Min(1f)] private float minLaneChangeDistance = 6f;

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

        /// <summary>
        /// The house the HUD's "Next house" names: the nearest address of a package you're carrying that
        /// hasn't been served. Null once it's delivered / missed and nothing else is waiting (read-only).
        /// </summary>
        public DeliveryTarget NextHouse => NextHouseJob()?.house;

        private Job NextHouseJob()
        {
            Job house = null;
            foreach (var j in jobs)
                if (j.collected && j.house != null && !j.house.Served && (house == null || j.house.transform.position.z < house.house.transform.position.z)) house = j;
            return house;
        }

        /// <summary>One-line hint for the HUD.</summary>
        public string Status
        {
            get
            {
                if (player == null) return "-";
                float pz = player.transform.position.z;
                var pkg = NextPackage();
                Job house = NextHouseJob();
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
            routeAnchor = null;
            recentSegs.Clear();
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
                    PackagesPickedUp++;
                    Trace($"package picked up (player z {pz:0}), {jobs.Count} order(s) open");
                }
                if (!j.collected)
                {
                    // Left behind: it just goes away. No banner, no miss, no penalty.
                    if (j.package.transform.position.z < pz - 1.5f) { PackagesLeftBehind++; Cancel(j); }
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
            metresLaid += seg.Length;
            recentSegs.Add(seg);
            if (recentSegs.Count > 3) recentSegs.RemoveAt(0);
            if (metresLaid < firstDeliveryAfter) return;
            int count = UnityEngine.Random.Range(packagesPerChunk.x, packagesPerChunk.y + 1);
            if (collectableRoute && player != null)
            {
                foreach (var slot in PlanRoute(seg, count))
                    if (jobs.Count >= maxOpenOrders || StartJob(seg, slot) == null) break;
                return;
            }
            for (int i = 0; i < count && jobs.Count < maxOpenOrders; i++)
                if (StartJob(seg) == null) break;
        }

        // =====================================================================
        // Collectable route
        // =====================================================================

        private struct Node { public Transform slot; public int lane; public float z, y; }

        private readonly List<TrackSegment> recentSegs = new List<TrackSegment>();   // Rows the route must respect (this chunk + the last ones).
        private readonly List<Node> cands = new List<Node>();
        private Transform routeAnchor;   // Last package spot on the route (null = start anywhere).
        private int routeLane;

        /// <summary>Packages left behind uncollected this run (no penalty, just a stat for tests).</summary>
        public int PackagesLeftBehind { get; private set; }
        /// <summary>Package spots picked up this run (a double counts once).</summary>
        public int PackagesPickedUp { get; private set; }
        public bool CollectableRoute { get => collectableRoute; set => collectableRoute = value; }

        /// <summary>
        /// Longest chain of this chunk's free package spots that one driver can collect in order, starting
        /// from where the previous chunk's route ended. Thinned evenly to `want` spots (every spot stays on
        /// the same followable path). Ties prefer fewer lane changes, then random.
        /// </summary>
        private List<Transform> PlanRoute(TrackSegment seg, int want)
        {
            var result = new List<Transform>();
            float lw = player.LaneWidth, minZ = player.transform.position.z + minLeadDistance;
            cands.Clear();
            FlightZones();
            foreach (var s in seg.PackageSlots)
            {
                if (s == null || s.gameObject.activeSelf) continue;
                var pkg = s.GetComponentInChildren<PackagePickup>(true);
                if (pkg == null) continue;
                Vector3 p = pkg.transform.position;   // The slot itself sits at the chunk origin; the package is offset inside it.
                if (p.z < minZ) continue;
                if (p.y < 1.8f && InFlight(p)) continue;   // A kicker just threw you over this one.
                cands.Add(new Node { slot = pkg.transform, lane = Mathf.Clamp(Mathf.RoundToInt(p.x / lw), -1, 1), z = p.z, y = p.y });
            }
            if (cands.Count == 0) return result;
            cands.Sort((a, b) => a.z.CompareTo(b.z));

            float speed = Mathf.Max(player.ForwardSpeed, player.BaseSpeed);
            float changeDist = Mathf.Max(minLaneChangeDistance, speed * laneChangeSeconds * player.Modifiers.laneChangeTimeMultiplier);

            bool anchored = routeAnchor != null && routeAnchor.gameObject.activeInHierarchy && seg.StartZ - routeAnchor.position.z < 80f;
            var start = anchored ? new Node { lane = routeLane, z = routeAnchor.position.z, y = routeAnchor.position.y } : default;

            int n = cands.Count;
            var score = new int[n];
            var changes = new int[n];
            var prev = new int[n];
            for (int i = 0; i < n; i++)
            {
                score[i] = 0; prev[i] = -1;
                if (!anchored) { score[i] = 1; changes[i] = 0; }
                else if (Reachable(start, cands[i], changeDist)) { score[i] = 1; changes[i] = Mathf.Abs(cands[i].lane - start.lane); }
                for (int j = 0; j < i; j++)
                {
                    if (score[j] == 0 || !Reachable(cands[j], cands[i], changeDist)) continue;
                    int s = score[j] + 1, c = changes[j] + Mathf.Abs(cands[i].lane - cands[j].lane);
                    if (s > score[i] || (s == score[i] && (c < changes[i] || (c == changes[i] && UnityEngine.Random.value < 0.5f))))
                    { score[i] = s; changes[i] = c; prev[i] = j; }
                }
            }
            int end = -1;
            for (int i = 0; i < n; i++)
                if (score[i] > 0 && (end < 0 || score[i] > score[end] || (score[i] == score[end] && changes[i] < changes[end]))) end = i;
            if (end < 0) return result;

            var chain = new List<int>();
            for (int k = end; k >= 0; k = prev[k]) chain.Add(k);
            chain.Reverse();
            routeAnchor = cands[end].slot;   // The next chunk's route starts from here.
            routeLane = cands[end].lane;

            int take = Mathf.Min(want, chain.Count);
            for (int k = 0; k < take; k++)
            {
                int idx = take == 1 ? chain.Count - 1 : Mathf.RoundToInt(k * (chain.Count - 1) / (float)(take - 1));
                var slot = cands[chain[idx]].slot.parent;   // Node.slot is the package; its parent is the spawn slot.
                if (!result.Contains(slot)) result.Add(slot);
            }
            return result;
        }

        // Kicker flights on maps where kickers launch you: (min x, max x, lip z, landing z) of every kicker on the track.
        private readonly List<Vector4> flights = new List<Vector4>();
        private MapAbilities gear;

        private void FlightZones()
        {
            flights.Clear();
            if (gear == null) gear = player.GetComponent<MapAbilities>();
            if (gear == null || !gear.MapLaunches) return;
            float speed = Mathf.Max(spawner.PlanningSpeed, player.BaseSpeed);
            foreach (var s in spawner.ActiveSegments)
                foreach (var k in s.GetComponentsInChildren<SnowboardRamp>())
                {
                    float h = k.LaunchHeight > 0f ? k.LaunchHeight : 5f;
                    float lip = k.LipZ;
                    flights.Add(new Vector4(k.MinX, k.MaxX, lip, lip + speed * (0.9f + 0.18f * h)));   // Generous flight time.
                }
        }

        private bool InFlight(Vector3 p)
        {
            foreach (var f in flights)
                if (p.x >= f.x && p.x <= f.y && p.z > f.z && p.z < f.w) return true;
            return false;
        }

        /// <summary>
        /// Can a driver at a (lane, z) reach b, collecting both? Somewhere between them there must be a stretch
        /// of `changeDist` per lane where every crossed lane is fully open; before it a's lane, and after it b's
        /// lane, must never be a wall (jump / slide / punch rows are fine). No sideways step up onto a platform.
        /// </summary>
        private bool Reachable(Node a, Node b, float changeDist)
        {
            float dz = b.z - a.z;
            if (dz < 1.5f) return false;
            int dl = Mathf.Abs(b.lane - a.lane);
            if (dl == 0) return LaneClearOf(a.lane, a.lane, a.z, b.z, wallOnly: true);
            if (b.y - a.y > 0.6f) return false;
            float need = dl * changeDist;
            if (dz < need) return false;
            int lo = Mathf.Min(a.lane, b.lane), hi = Mathf.Max(a.lane, b.lane);

            // Try switching right away, or right after each row that ends between them.
            if (TrySwitch(a, b, a.z, need, lo, hi)) return true;
            foreach (var seg in recentSegs)
            {
                if (seg == null || !seg.gameObject.activeInHierarchy) continue;
                foreach (var r in seg.GetRows(player.LaneWidth, spawner.RowMergeGap))
                {
                    float s = seg.RowBackZ(r) + 0.3f;
                    if (s > a.z && s + need <= b.z && TrySwitch(a, b, s, need, lo, hi)) return true;
                }
            }
            return false;
        }

        private bool TrySwitch(Node a, Node b, float s, float need, int lo, int hi) =>
            LaneClearOf(a.lane, a.lane, a.z, s, wallOnly: true)
            && LaneClearOf(lo, hi, s, s + need, wallOnly: false)
            && LaneClearOf(b.lane, b.lane, s + need, b.z, wallOnly: true);

        /// <summary>Lanes lo..hi between z0 and z1: no walls (wallOnly) or completely open (no rows at all).</summary>
        private bool LaneClearOf(int lo, int hi, float z0, float z1, bool wallOnly)
        {
            if (z1 <= z0) return true;
            foreach (var seg in recentSegs)
            {
                if (seg == null || !seg.gameObject.activeInHierarchy) continue;
                foreach (var r in seg.GetRows(player.LaneWidth, spawner.RowMergeGap))
                {
                    if (seg.RowBackZ(r) <= z0 || seg.RowFrontZ(r) >= z1) continue;
                    for (int l = lo; l <= hi; l++)
                    {
                        var c = r.lanes[l + 1];
                        if (wallOnly ? c == LaneClear.Dodge : c != LaneClear.Open) return false;
                    }
                }
            }
            return true;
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

        private Job StartJob(TrackSegment seg, Transform chosen = null)
        {
            if (player == null || seg.StartZ < player.transform.position.z + minLeadDistance) return null;
            Transform slot = chosen != null ? chosen : PickFree(seg.PackageSlots);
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
            if (routeAnchor != null && routeAnchor.IsChildOf(seg.transform)) routeAnchor = null;
            recentSegs.Remove(seg);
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
                carrier.RecordMiss();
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
