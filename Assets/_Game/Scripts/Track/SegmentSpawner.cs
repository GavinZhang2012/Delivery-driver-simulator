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
        [SerializeField, Min(0f)] private float mediumFromDistance = 400f;
        [SerializeField, Min(0f)] private float hardFromDistance = 1200f;
        [Tooltip("Chance weights (Easy, Medium, Hard) once Medium chunks are unlocked.")]
        [SerializeField] private Vector3 mediumPhaseWeights = new Vector3(0.4f, 0.6f, 0f);
        [Tooltip("Chance weights (Easy, Medium, Hard) once Hard chunks are unlocked.")]
        [SerializeField] private Vector3 hardPhaseWeights = new Vector3(0.2f, 0.4f, 0.4f);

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
        private MaterialPropertyBlock roadTint;
        private TrackSegment debugForced;
        private bool debugCycle;
        private int debugCycleIndex;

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
            }
        }

        private void Start() => Rebuild();

        private void Update()
        {
            if (player == null) return;

            // Recycle chunks fully behind the camera.
            float behindZ = (viewCamera != null ? viewCamera.position.z : player.transform.position.z - 10f) - despawnBehindCamera;
            for (int i = active.Count - 1; i >= 0; i--)
                if (active[i].EndZ < behindZ) Recycle(i);

            // Keep the road built ahead.
            while (nextStartZ < player.transform.position.z + spawnAheadDistance) SpawnNext();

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
            float pz = player != null ? player.transform.position.z : 0f;
            float len = startSegment != null ? startSegment.ChunkLength : 40f;
            nextStartZ = Mathf.Floor(pz / len) * len - len;   // One chunk behind the player.
            for (int i = 0; i < startSegmentCount && startSegment != null; i++) Place(startSegment);
            while (nextStartZ < pz + spawnAheadDistance) SpawnNext();
        }

        /// <summary>New map rules + road colour for every chunk on the track and every future one.</summary>
        public void SetTheme(MovementModifiers modifiers, Color roadColor)
        {
            mods = modifiers ?? MovementModifiers.Identity;
            roadTint ??= new MaterialPropertyBlock();
            roadTint.SetColor("_BaseColor", roadColor);
            float pz = player.transform.position.z;
            foreach (var s in active)
            {
                s.ApplyGating(mods, pz, popInSafeDistance);
                s.Tint(roadTint);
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
            Place(prefab);
            while (nextStartZ < player.transform.position.z + spawnAheadDistance) SpawnNext();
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

            float d = player != null ? player.Distance : 0f;
            Vector3 w = d >= hardFromDistance ? hardPhaseWeights : d >= mediumFromDistance ? mediumPhaseWeights : new Vector3(1f, 0f, 0f);
            CurrentDifficultyCap = d >= hardFromDistance ? SegmentDifficulty.Hard : d >= mediumFromDistance ? SegmentDifficulty.Medium : SegmentDifficulty.Easy;

            // Roll a difficulty, then pick a chunk of it (falling back to easier ones if none exist).
            float roll = Random.value * Mathf.Max(0.0001f, w.x + w.y + w.z);
            SegmentDifficulty want = roll < w.x ? SegmentDifficulty.Easy : roll < w.x + w.y ? SegmentDifficulty.Medium : SegmentDifficulty.Hard;
            for (int diff = (int)want; diff >= 0; diff--)
            {
                candidates.Clear();
                foreach (var p in segmentPrefabs)
                    if (p != null && (int)p.Difficulty == diff && p != lastPrefab) candidates.Add(p);
                if (candidates.Count > 0) return candidates[Random.Range(0, candidates.Count)];
            }

            // Nothing matched: any chunk that isn't a repeat.
            candidates.Clear();
            foreach (var p in segmentPrefabs) if (p != null && p != lastPrefab) candidates.Add(p);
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
            seg.OnSpawned(mods, roadTint);
            active.Add(seg);
            nextStartZ += seg.ChunkLength;
            lastPrefab = prefab;
            SegmentPlaced?.Invoke(seg);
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
            nextStartZ -= amount;
            player.Teleport(player.transform.position + shift);
            if (viewCamera != null) viewCamera.position += shift;   // ChaseCamera re-locks next LateUpdate anyway.
        }
    }
}
