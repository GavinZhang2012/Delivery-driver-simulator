using System.Collections.Generic;
using DeliveryDriver.Core;
using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Endless track: keeps chunks laid out ahead of the player, recycles them once they're behind
    /// the camera, and picks the next one randomly by difficulty (never the same chunk twice in a row).
    ///
    /// Object pooling: every chunk prefab is instantiated a few times at load (prewarm) and then
    /// only enabled/disabled, so there are no Instantiate/Destroy spikes mid-run.
    /// (Godot: a pool of pre-instanced scenes you show/hide instead of queue_free().)
    ///
    /// Floating origin: once the player is far from (0,0,0) everything is shifted back toward it,
    /// so float precision never degrades on long runs.
    /// </summary>
    public class SegmentSpawner : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerController player;
        [Tooltip("Chunks are recycled once they're fully behind this camera.")]
        [SerializeField] private Transform viewCamera;

        [Header("Chunks")]
        [Tooltip("Every chunk prefab the random picker can use.")]
        [SerializeField] private TrackSegment[] segmentPrefabs = new TrackSegment[0];
        [Tooltip("Safe flat chunk laid at the start of a run.")]
        [SerializeField] private TrackSegment startSegment;
        [SerializeField, Min(1)] private int startSegmentCount = 3;
        [Tooltip("Special chunk with one gate per map. Never picked randomly; spawned on request.")]
        [SerializeField] private TrackSegment choiceTunnelPrefab;

        [Header("Layout")]
        [Tooltip("Keep track built this far ahead of the player.")]
        [SerializeField, Min(40f)] private float spawnAheadDistance = 260f;
        [Tooltip("Extra distance behind the camera before a chunk is recycled.")]
        [SerializeField, Min(0f)] private float despawnBehindCamera = 10f;

        [Header("Pooling")]
        [SerializeField, Min(1)] private int prewarmPerPrefab = 2;

        [Header("Difficulty (by distance travelled)")]
        [SerializeField, Min(0f)] private float mediumFromDistance = 150f;
        [SerializeField, Min(0f)] private float hardFromDistance = 500f;
        [Tooltip("Chance weights (Easy, Medium, Hard) once Medium chunks are unlocked.")]
        [SerializeField] private Vector3 mediumPhaseWeights = new Vector3(0.3f, 0.7f, 0f);
        [Tooltip("Chance weights (Easy, Medium, Hard) once Hard chunks are unlocked.")]
        [SerializeField] private Vector3 hardPhaseWeights = new Vector3(0.1f, 0.45f, 0.45f);

        [Header("Reaction Spacing (Z-gap between obstacle rows)")]
        [Tooltip("Push obstacle rows apart so the player always has time to react. Lane-blocking is never changed: only the gaps grow.")]
        [SerializeField] private bool enforceRowSpacing = true;
        [Tooltip("Seconds of road between one row and the next (gap = forward speed x this). A TrackTheme can override it.")]
        [SerializeField, Min(0f)] private float minReactionTime = 0.55f;
        [Tooltip("Used instead after a row with NO open lane (it forced a jump, slide or punch), unless the next row's open lane lines up with that row's jump/slide lane. A TrackTheme can override it.")]
        [SerializeField, Min(0f)] private float postActionRecoveryTime = 0.75f;
        [Tooltip("Obstacles closer than this along Z count as one row (staggered formations).")]
        [SerializeField, Min(0f)] private float rowMergeGap = 3f;

        [Header("Floating Origin")]
        [Tooltip("When the player passes this Z, the whole world shifts back by that much.")]
        [SerializeField, Min(200f)] private float originShiftThreshold = 1000f;

        [Header("Theme")]
        [Tooltip("Gated obstacles (punch walls) closer than this don't pop in when you switch maps.")]
        [SerializeField, Min(0f)] private float popInSafeDistance = 25f;

        // ------------------------------------------------------------- runtime
        private readonly Dictionary<TrackSegment, Queue<TrackSegment>> pools = new Dictionary<TrackSegment, Queue<TrackSegment>>();
        private readonly List<TrackSegment> active = new List<TrackSegment>();
        private readonly List<TrackSegment> candidates = new List<TrackSegment>();
        private TrackSegment lastPrefab;
        private float nextStartZ;
        private MovementModifiers mods = MovementModifiers.Identity;
        private SurfaceSet surfaces = new SurfaceSet();
        private TrackSegment debugForced;
        private bool debugCycle;
        private int debugCycleIndex;
        private float themeReactionTime, themeRecoveryTime;   // <= 0 = use the fields above.
        private TrackSegment lastRowSegment;                  // Chunk holding the last row laid (its row + position give lastRowZ).
        private ObstacleRow lastRow;
        private readonly List<Vector2> inserts = new List<Vector2>();

        private float reactionTightening, reactionFloor;      // DifficultyRamp: 0..1 toward the floor.
        private readonly HashSet<TrackSegment> breathers = new HashSet<TrackSegment>();   // Prefabs with no obstacle rows.

        /// <summary>Reaction time before difficulty tightening: the theme's override, else the inspector value.</summary>
        public float BaseMinReactionTime => themeReactionTime > 0f ? themeReactionTime : minReactionTime;
        /// <summary>
        /// Reaction time in use (seconds): the base value, tightened toward the DifficultyRamp's floor as the
        /// run goes on. Never below the floor, and never looser than the base.
        /// </summary>
        public float MinReactionTime => reactionFloor > 0f && reactionFloor < BaseMinReactionTime
            ? Mathf.Lerp(BaseMinReactionTime, reactionFloor, reactionTightening)
            : BaseMinReactionTime;
        /// <summary>0..1: chance a breather chunk (no obstacles) is re-rolled into one with obstacles.</summary>
        public float ObstacleDensityBias { get; set; }

        private TrackSegment[] activePool;   // The current map's chunks (null = segmentPrefabs).

        /// <summary>Chunks the random picker uses from now on (the map's pool). Null/empty = every chunk prefab.</summary>
        public void SetChunkPool(TrackSegment[] pool) => activePool = pool != null && pool.Length > 0 ? pool : null;
        public IReadOnlyList<TrackSegment> ActivePool => activePool ?? segmentPrefabs;

        private DeliveryDriver.Player.MapAbilities gear;

        /// <summary>
        /// Forward speed to space rows for: the current speed, scaled up to where the map's gear (snowboard / rocket)
        /// is heading, so a track laid the moment a map starts isn't spaced for the speed before the gear eased in.
        /// </summary>
        public float PlanningSpeed
        {
            get
            {
                if (player == null) return 0f;
                if (gear == null) gear = player.GetComponent<DeliveryDriver.Player.MapAbilities>();
                float speed = player.ForwardSpeed;
                if (gear != null) speed *= Mathf.Max(1f, gear.TargetSpeedMultiplier / Mathf.Max(0.01f, player.AbilitySpeedMultiplier));
                return speed;
            }
        }

        private TrackSegment[] introChunks;
        private readonly Queue<TrackSegment> introQueue = new Queue<TrackSegment>();
        private readonly List<TrackSegment> introPick = new List<TrackSegment>();
        [Tooltip("How many of the map's intro chunks open a run, picked at random and in random order (so no two starts are the same).")]
        [SerializeField, Min(0)] private int introLength = 2;

        /// <summary>
        /// The map's opening chunks (TrackTheme.introChunks): introLength of them, shuffled, laid right after the
        /// start road on a Rebuild, or next in line when you switch to this map mid-run. Null = none.
        /// </summary>
        public void SetIntroChunks(TrackSegment[] chunks)
        {
            introChunks = chunks;
            QueueIntro();
        }

        private void QueueIntro()
        {
            introQueue.Clear();
            introPick.Clear();
            if (introChunks != null) foreach (var c in introChunks) if (c != null) introPick.Add(c);
            for (int i = introPick.Count - 1; i > 0; i--)   // Fisher-Yates.
            {
                int j = Random.Range(0, i + 1);
                (introPick[i], introPick[j]) = (introPick[j], introPick[i]);
            }
            for (int i = 0; i < introPick.Count && i < introLength; i++) introQueue.Enqueue(introPick[i]);
        }

        /// <summary>DifficultyRamp hook: t = 0 (no tightening) .. 1 (reaction time at the floor).</summary>
        public void SetReactionTightening(float t, float floorSeconds)
        {
            reactionTightening = Mathf.Clamp01(t);
            reactionFloor = Mathf.Max(0f, floorSeconds);
        }
        /// <summary>Post-action recovery time in use (seconds): the theme's override, else the inspector value.</summary>
        public float PostActionRecoveryTime => themeRecoveryTime > 0f ? themeRecoveryTime : postActionRecoveryTime;
        public bool EnforceRowSpacing { get => enforceRowSpacing; set => enforceRowSpacing = value; }
        public float RowMergeGap => rowMergeGap;
        /// <summary>Stats since the last Rebuild: rows checked, rows pushed back, metres of road inserted.</summary>
        public int RowsChecked { get; private set; }
        public int RowsPushed { get; private set; }
        public float MetresInserted { get; private set; }

        /// <summary>Per-map override from the TrackTheme (values <= 0 fall back to the inspector).</summary>
        public void SetSpacingOverrides(float reactionTime, float recoveryTime)
        {
            themeReactionTime = reactionTime;
            themeRecoveryTime = recoveryTime;
        }

        /// <summary>Gap the player needs after row <paramref name="prev"/> before row <paramref name="next"/>, at this speed.</summary>
        public float RequiredGap(ObstacleRow prev, ObstacleRow next, float speed)
        {
            if (prev == null || next == null) return 0f;
            if (prev.launches && next.kickerTarget) return 0f;   // Never pull a wall / roof away from its kicker.
            bool recovery = prev.IsForcedAction && !next.IsAlignedAfter(prev);
            return Mathf.Max(0f, speed) * Mathf.Max(prev.airSeconds, recovery ? PostActionRecoveryTime : MinReactionTime);
        }

        /// <summary>A chunk was laid on the track (after its OnSpawned reset).</summary>
        public event System.Action<TrackSegment> SegmentPlaced;
        /// <summary>A chunk is about to go back to its pool.</summary>
        public event System.Action<TrackSegment> SegmentRecycled;
        /// <summary>The whole track is about to be cleared and re-laid.</summary>
        public event System.Action Rebuilding;

        /// <summary>Active chunks in track order (nearest first).</summary>
        public IReadOnlyList<TrackSegment> ActiveSegments => active;
        public IReadOnlyList<TrackSegment> SegmentPrefabs => segmentPrefabs;
        public SegmentDifficulty CurrentDifficultyCap { get; private set; }
        /// <summary>The chunk the player is currently on (null between chunks).</summary>
        public TrackSegment CurrentSegment
        {
            get
            {
                float z = player.transform.position.z;
                foreach (var s in active) if (z >= s.StartZ && z < s.EndZ) return s;
                return null;
            }
        }

        private void Awake()
        {
            var all = new List<TrackSegment>(segmentPrefabs);
            if (startSegment != null && !all.Contains(startSegment)) all.Add(startSegment);
            if (choiceTunnelPrefab != null && !all.Contains(choiceTunnelPrefab)) all.Add(choiceTunnelPrefab);
            foreach (var prefab in all)
            {
                if (prefab == null) continue;
                var q = new Queue<TrackSegment>();
                int count = prefab == startSegment ? Mathf.Max(prewarmPerPrefab, startSegmentCount + 1) : prewarmPerPrefab;
                for (int i = 0; i < count; i++) q.Enqueue(CreateInstance(prefab));
                pools[prefab] = q;
                if (q.Count > 0 && q.Peek().GetRows(player != null ? player.LaneWidth : 3f, rowMergeGap).Count == 0) breathers.Add(prefab);
            }
        }

        /// <summary>True for chunks with no obstacles at all (breathers / delivery stretches).</summary>
        public bool IsBreather(TrackSegment prefab) => prefab != null && breathers.Contains(prefab);

        private void Start() => Rebuild();

        private void Update()
        {
            if (player == null) return;

            // Recycle chunks fully behind the camera.
            float behindZ = (viewCamera != null ? viewCamera.position.z : player.transform.position.z - 10f) - despawnBehindCamera;
            for (int i = active.Count - 1; i >= 0; i--)
                if (active[i].EndZ < behindZ) Recycle(i);

            // Keep the road built ahead.
            FillAhead(player.transform.position.z);

            if (player.transform.position.z > originShiftThreshold) ShiftOrigin(player.transform.position.z);
        }

        // =====================================================================
        // Public API
        // =====================================================================

        /// <summary>Clears the track and lays a fresh one from just behind the player.</summary>
        public void Rebuild()
        {
            Rebuilding?.Invoke();
            for (int i = active.Count - 1; i >= 0; i--) Recycle(i);
            lastPrefab = null;
            lastRow = null;
            lastRowSegment = null;
            RowsChecked = RowsPushed = 0;
            MetresInserted = 0f;
            float pz = player != null ? player.transform.position.z : 0f;
            float len = startSegment != null ? startSegment.ChunkLength : 40f;
            nextStartZ = Mathf.Floor(pz / len) * len - len;   // One chunk behind the player.
            for (int i = 0; i < startSegmentCount && startSegment != null; i++) Place(startSegment);
            QueueIntro();   // A fresh track opens with the map's intro chunks.
            FillAhead(pz);
        }

        /// <summary>
        /// Lays chunks until the road reaches spawnAheadDistance past z. Capped, so a chunk that somehow
        /// adds no length (or a bad position) can never freeze the game: it logs the state instead.
        /// </summary>
        private void FillAhead(float z)
        {
            for (int guard = 0; nextStartZ < z + spawnAheadDistance; guard++)
            {
                if (guard >= 64 || float.IsNaN(nextStartZ) || float.IsInfinity(z))
                {
                    var last = active.Count > 0 ? active[active.Count - 1] : null;
                    Debug.LogError($"[SegmentSpawner] FillAhead stopped after {guard} chunks: nextStartZ {nextStartZ}, player z {z}, " +
                                   $"last chunk {(last != null ? $"{last.name} start {last.StartZ} length {last.Length}" : "-")}");
                    if (!float.IsNaN(z) && !float.IsInfinity(z)) nextStartZ = z + spawnAheadDistance;   // Skip ahead; never spin.
                    return;
                }
                float before = nextStartZ;
                SpawnNext();
                if (nextStartZ <= before) nextStartZ = before + 40f;   // A zero-length chunk still moves the road on.
            }
        }

        /// <summary>New map rules + road colour for every chunk on the track and every future one.</summary>
        public void SetTheme(MovementModifiers modifiers, Color roadColor) => SetTheme(modifiers, new SurfaceSet { roadTint = roadColor });

        /// <summary>New map rules + ground materials (road / sidewalk / curb) for every chunk on the track and every future one.</summary>
        public void SetTheme(MovementModifiers modifiers, SurfaceSet ground)
        {
            mods = modifiers ?? MovementModifiers.Identity;
            surfaces = ground ?? new SurfaceSet();
            float pz = player.transform.position.z;
            foreach (var s in active)
            {
                s.ApplyGating(mods, pz, popInSafeDistance);
                s.ApplySurfaces(surfaces);
            }
        }

        public TrackSegment ChoiceTunnelPrefab => choiceTunnelPrefab;

        /// <summary>
        /// Puts a Choice Tunnel on the track as soon as possible (the first chunk boundary at least
        /// minLead metres ahead). Chunks already laid beyond that point are recycled. False if no
        /// tunnel prefab is assigned.
        /// </summary>
        public bool SpawnChoiceTunnelNow(float minLead = 25f) => InsertNext(choiceTunnelPrefab, minLead);

        /// <summary>Lays this chunk at the first boundary at least minLead ahead of the player.</summary>
        public bool InsertNext(TrackSegment prefab, float minLead = 25f)
        {
            if (prefab == null || player == null) return false;
            float limit = player.transform.position.z + minLead;
            // active is in track order: drop chunks from the far end until the next free slot is close enough.
            while (active.Count > 0 && active[active.Count - 1].StartZ >= limit)
            {
                nextStartZ = active[active.Count - 1].StartZ;
                Recycle(active.Count - 1);
            }
            RecomputeLastRow();
            Place(prefab);
            FillAhead(player.transform.position.z);
            return true;
        }

        /// <summary>Dev/testing: spawn only this chunk from now on (null = back to random).</summary>
        public void DebugForce(TrackSegment prefab) { debugForced = prefab; debugCycle = false; }

        /// <summary>Dev/testing: cycle through every chunk prefab in order.</summary>
        public void DebugCycleAll() { debugForced = null; debugCycle = true; debugCycleIndex = 0; }

        // =====================================================================
        // Spawning
        // =====================================================================

        private void SpawnNext() => Place(PickNext());

        private TrackSegment PickNext()
        {
            if (debugForced != null) return debugForced;
            if (debugCycle && segmentPrefabs.Length > 0) return segmentPrefabs[debugCycleIndex++ % segmentPrefabs.Length];
            if (introQueue.Count > 0) return introQueue.Dequeue();   // The map's opening chunks first.

            float d = player != null ? player.Distance : 0f;
            Vector3 w = d >= hardFromDistance ? hardPhaseWeights : d >= mediumFromDistance ? mediumPhaseWeights : new Vector3(1f, 0f, 0f);
            CurrentDifficultyCap = d >= hardFromDistance ? SegmentDifficulty.Hard : d >= mediumFromDistance ? SegmentDifficulty.Medium : SegmentDifficulty.Easy;

            // Roll a difficulty, then pick a chunk of it (falling back to easier ones if none exist).
            float roll = Random.value * Mathf.Max(0.0001f, w.x + w.y + w.z);
            SegmentDifficulty want = roll < w.x ? SegmentDifficulty.Easy : roll < w.x + w.y ? SegmentDifficulty.Medium : SegmentDifficulty.Hard;
            var pool = ActivePool;
            for (int diff = (int)want; diff >= 0; diff--)
            {
                candidates.Clear();
                foreach (var p in pool)
                    if (p != null && (int)p.Difficulty == diff && p != lastPrefab) candidates.Add(p);
                if (candidates.Count == 0) continue;
                var pick = candidates[Random.Range(0, candidates.Count)];
                // Obstacle density ramp: sometimes swap a breather for a chunk of the same difficulty with obstacles.
                if (IsBreather(pick) && ObstacleDensityBias > 0f && Random.value < ObstacleDensityBias)
                {
                    candidates.RemoveAll(IsBreather);
                    if (candidates.Count > 0) pick = candidates[Random.Range(0, candidates.Count)];
                }
                return pick;
            }

            // Nothing matched: any chunk of this map that isn't a repeat.
            candidates.Clear();
            foreach (var p in pool) if (p != null && p != lastPrefab) candidates.Add(p);
            return candidates.Count > 0 ? candidates[Random.Range(0, candidates.Count)] : (lastPrefab ?? startSegment);
        }

        private void Place(TrackSegment prefab)
        {
            if (prefab == null) { nextStartZ += 40f; return; }
            if (!pools.TryGetValue(prefab, out var q)) { q = new Queue<TrackSegment>(); pools[prefab] = q; }
            TrackSegment seg;
            if (q.Count > 0) seg = q.Dequeue();
            else
            {
                Debug.LogWarning($"[SegmentSpawner] Pool for '{prefab.name}' ran dry, instantiating one more. Raise Prewarm Per Prefab.");
                seg = CreateInstance(prefab);
            }

            seg.transform.position = new Vector3(0f, 0f, nextStartZ);   // Snap the entrance to the previous exit.
            seg.gameObject.SetActive(true);
            seg.OnSpawned(mods);
            SpaceRows(seg);
            seg.ApplySurfaces(surfaces);   // After the stretch: texture tiling follows the final size.
            active.Add(seg);
            nextStartZ += seg.Length;
            lastPrefab = prefab;
            SegmentPlaced?.Invoke(seg);
        }

        /// <summary>
        /// Reaction spacing. Walks the new chunk's rows in order; for each one:
        ///   minRowSpacing = forwardSpeed * minReactionTime
        ///   (forwardSpeed * postActionRecoveryTime after a row with no open lane, unless this row's
        ///    open lane lines up with that row's jump/slide lane)
        /// and clamps its Z to at least lastRowZ + that spacing. The difference is inserted as extra road
        /// in the gap before the row (or in the chunk's flat entrance for its first row), so the
        /// chunk stretches and everything after shifts with it. The first row compares against the
        /// previous chunk's last row.
        /// </summary>
        private void SpaceRows(TrackSegment seg)
        {
            inserts.Clear();
            seg.ApplyStretch(null);   // Authored layout first (a pooled chunk may still be stretched from last time).
            var rows = seg.GetRows(player != null ? player.LaneWidth : 3f, rowMergeGap);
            if (rows.Count == 0) return;
            if (!enforceRowSpacing)
            {
                lastRow = rows[rows.Count - 1];
                lastRowSegment = seg;
                return;
            }

            float speed = PlanningSpeed;
            float shift = 0f;                       // Metres inserted so far in this chunk.
            ObstacleRow prev = lastRowSegment != null && lastRowSegment.gameObject.activeInHierarchy ? lastRow : null;
            float prevBack = prev != null ? lastRowSegment.RowBackZ(prev) - seg.StartZ : float.NegativeInfinity;   // Chunk-local.
            bool prevInThisChunk = false;

            foreach (var row in rows)
            {
                RowsChecked++;
                if (prev != null)
                {
                    float need = RequiredGap(prev, row, speed);
                    float gap = row.front + shift - prevBack;
                    if (gap < need)
                    {
                        float add = need - gap;
                        // Insert in the middle of the gap, or in the flat entrance for a chunk's first row.
                        float splitZ = prevInThisChunk ? (prev.back + row.front) * 0.5f : Mathf.Min(TrackSegment.FlatZone * 0.5f, row.front * 0.5f);
                        inserts.Add(new Vector2(splitZ, add));
                        shift += add;
                        RowsPushed++;
                        MetresInserted += add;
                    }
                }
                prev = row;
                prevBack = row.back + shift;
                prevInThisChunk = true;
            }

            if (inserts.Count > 0) seg.ApplyStretch(inserts);
            lastRow = rows[rows.Count - 1];
            lastRowSegment = seg;
        }

        /// <summary>After chunks are removed from the far end: the last row is in the last chunk that has one.</summary>
        private void RecomputeLastRow()
        {
            lastRow = null;
            lastRowSegment = null;
            float lw = player != null ? player.LaneWidth : 3f;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var r = active[i].GetRows(lw, rowMergeGap);
                if (r.Count == 0) continue;
                lastRow = r[r.Count - 1];
                lastRowSegment = active[i];
                return;
            }
        }

        private void Recycle(int index)
        {
            TrackSegment seg = active[index];
            SegmentRecycled?.Invoke(seg);
            active.RemoveAt(index);
            seg.gameObject.SetActive(false);
            pools[seg.SourcePrefab].Enqueue(seg);
        }

        private TrackSegment CreateInstance(TrackSegment prefab)
        {
            TrackSegment seg = Instantiate(prefab, transform);
            seg.name = prefab.name;
            seg.SourcePrefab = prefab;
            seg.gameObject.SetActive(false);
            return seg;
        }

        private void ShiftOrigin(float amount)
        {
            Vector3 shift = new Vector3(0f, 0f, -amount);
            foreach (var s in active) s.transform.position += shift;
            foreach (var s in active) s.ApplySurfaces(surfaces);   // Re-anchor texture tiling to the new world coordinates.
            nextStartZ -= amount;
            player.Teleport(player.transform.position + shift);
            if (viewCamera != null) viewCamera.position += shift;   // ChaseCamera re-locks next LateUpdate anyway.
        }
    }
}
