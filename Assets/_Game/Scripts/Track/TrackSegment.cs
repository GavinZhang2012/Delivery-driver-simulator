using System.Collections.Generic;
using DeliveryDriver.Core;
using UnityEngine;

namespace DeliveryDriver.Track
{
    public enum SegmentDifficulty { Easy, Medium, Hard }

    /// <summary>
    /// Put this on the ROOT of every handcrafted chunk prefab.
    ///
    /// Authoring rules (so any chunk snaps cleanly to any other):
    ///   - The root's pivot is the ENTRANCE: local z = 0, road surface at y = 0.
    ///   - The chunk runs along +Z to the EXIT at z = chunkLength, also at y = 0.
    ///   - The first and last 4 m (FlatZone) are plain flat road: no obstacles, no ramps.
    ///   - Lane centres are x = -laneWidth, 0, +laneWidth (3 m by default).
    /// Right-click the component > Validate Chunk to check a prefab.
    ///
    /// The SegmentSpawner pools these, so they're never destroyed: OnSpawned() resets them each reuse.
    /// (Godot: a PackedScene you instance once and recycle instead of queue_free().)
    /// </summary>
    public class TrackSegment : MonoBehaviour
    {
        public const float FlatZone = 4f;

        [Header("Segment")]
        [SerializeField, Min(FlatZone * 2f)] private float chunkLength = 40f;
        [SerializeField] private SegmentDifficulty difficulty = SegmentDifficulty.Easy;

        [Header("Spawn Slots (randomly toggled each spawn)")]
        [Tooltip("Tip / Delivery Star spawn markers.")]
        [SerializeField] private Transform[] tipSlots = new Transform[0];
        [SerializeField, Range(0f, 1f)] private float tipSlotChance = 0.6f;
        [Tooltip("Priority Mystery Parcel (item box) spawn markers.")]
        [SerializeField] private Transform[] itemBoxSlots = new Transform[0];
        [SerializeField, Range(0f, 1f)] private float itemBoxSlotChance = 0.25f;
        [Tooltip("Rows of PackagePickups.")]
        [SerializeField] private Transform[] packageSlots = new Transform[0];
        [SerializeField, Range(0f, 1f)] private float packageSlotChance = 0.8f;
        [Tooltip("House/Porch DeliveryTargets beside the road.")]
        [SerializeField] private Transform[] houseSlots = new Transform[0];
        [SerializeField, Range(0f, 1f)] private float houseSlotChance = 0.65f;

        [Header("Theme Tint")]
        [Tooltip("Road surfaces recoloured per map.")]
        [SerializeField] private Renderer[] roadRenderers = new Renderer[0];

        public float ChunkLength => chunkLength;
        public SegmentDifficulty Difficulty => difficulty;
        public Transform[] TipSlots => tipSlots;
        public Transform[] ItemBoxSlots => itemBoxSlots;
        /// <summary>The prefab this instance came from (the pool key). Set by the spawner.</summary>
        public TrackSegment SourcePrefab { get; set; }
        public float StartZ => transform.position.z;
        public float EndZ => transform.position.z + chunkLength;

        /// <summary>Dev/testing: when true every spawn slot is switched on instead of rolled.</summary>
        public static bool DebugAllSlotsOn;

        private Obstacle[] obstacles;
        private BreakableBarrier[] barriers;
        private PackagePickup[] pickups;
        private DeliveryTarget[] houses;

        public IReadOnlyList<Obstacle> Obstacles { get { Cache(); return obstacles; } }
        public IReadOnlyList<DeliveryTarget> Houses { get { Cache(); return houses; } }

        private void Cache()
        {
            if (obstacles != null) return;
            obstacles = GetComponentsInChildren<Obstacle>(true);
            barriers = GetComponentsInChildren<BreakableBarrier>(true);
            pickups = GetComponentsInChildren<PackagePickup>(true);
            houses = GetComponentsInChildren<DeliveryTarget>(true);
        }

        private static void Roll(Transform[] slots, float chance)
        {
            foreach (var s in slots) if (s != null) s.gameObject.SetActive(DebugAllSlotsOn || Random.value < chance);
        }

        /// <summary>Called by the spawner every time this chunk is placed on the track.</summary>
        public void OnSpawned(MovementModifiers mods, MaterialPropertyBlock roadTint)
        {
            Cache();
            foreach (var b in barriers) b.ResetBarrier();
            ApplyGating(mods, float.NegativeInfinity, 0f);
            Tint(roadTint);
            foreach (var p in pickups) p.ResetPickup();
            foreach (var h in houses) h.ResetTarget();
            Roll(tipSlots, tipSlotChance);
            Roll(itemBoxSlots, itemBoxSlotChance);
            Roll(packageSlots, packageSlotChance);
            Roll(houseSlots, houseSlotChance);
        }

        /// <summary>
        /// Hide obstacles this map can't pass (punch walls without Punch). Gated obstacles within
        /// popInSafeDistance ahead of playerZ stay hidden instead of appearing in the player's face.
        /// </summary>
        public void ApplyGating(MovementModifiers mods, float playerZ, float popInSafeDistance)
        {
            Cache();
            foreach (var o in obstacles)
            {
                if (o.RequiredAbility == ThemeAbility.None) continue;
                bool allowed = o.IsPassableWith(mods);
                float z = o.transform.position.z;
                bool tooClose = z > playerZ && z - playerZ < popInSafeDistance;
                if (allowed && tooClose && !o.gameObject.activeSelf) continue;
                o.gameObject.SetActive(allowed);
            }
        }

        public void Tint(MaterialPropertyBlock block)
        {
            if (block == null) return;
            foreach (var r in roadRenderers) if (r != null) r.SetPropertyBlock(block);
        }

        // =====================================================================
        // Authoring help
        // =====================================================================

        /// <summary>Checks the authoring rules. Returns the problems found (empty = OK).</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            Physics.SyncTransforms();   // In edit mode collider bounds aren't updated until physics syncs.
            foreach (var col in GetComponentsInChildren<Collider>(true))
            {
                if (col.gameObject == gameObject) continue;
                bool isRoad = System.Array.Exists(roadRenderers, r => r != null && r.gameObject == col.gameObject);
                if (isRoad || col.name.StartsWith("Curb")) continue;
                Bounds b = col.bounds;
                float zMin = b.min.z - transform.position.z, zMax = b.max.z - transform.position.z;
                if (zMin < FlatZone - 0.01f || zMax > chunkLength - FlatZone + 0.01f)
                    problems.Add($"'{col.name}' reaches into a flat entrance/exit zone (z {zMin:0.0}..{zMax:0.0}, keep inside {FlatZone}..{chunkLength - FlatZone}).");
            }
            return problems;
        }

        [ContextMenu("Validate Chunk")]
        private void ValidateFromMenu()
        {
            var p = Validate();
            if (p.Count == 0) Debug.Log($"[TrackSegment] {name}: OK", this);
            else foreach (var s in p) Debug.LogWarning($"[TrackSegment] {name}: {s}", this);
        }

        private void OnDrawGizmos()
        {
            Matrix4x4 old = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.25f);
            Gizmos.DrawCube(new Vector3(0f, 0.05f, FlatZone * 0.5f), new Vector3(10f, 0.1f, FlatZone));
            Gizmos.DrawCube(new Vector3(0f, 0.05f, chunkLength - FlatZone * 0.5f), new Vector3(10f, 0.1f, FlatZone));
            Gizmos.color = Color.white;
            Gizmos.DrawWireCube(new Vector3(0f, 2.5f, chunkLength * 0.5f), new Vector3(10f, 5f, chunkLength));
            Gizmos.matrix = old;
        }
    }
}
