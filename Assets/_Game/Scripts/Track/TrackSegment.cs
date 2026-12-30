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
        [Tooltip("Reward chunk: its ? spot always gets a Mystery Parcel (ignores the director's chance and gap).")]
        [SerializeField] private bool bonusMystery = false;

        [Header("Delivery Spots (packages hidden until the DeliveryDirector uses them; houses always shown)")]
        [Tooltip("Possible package positions (each slot holds one PackagePickup).")]
        [SerializeField] private Transform[] packageSlots = new Transform[0];
        [Tooltip("Possible House/Porch positions (each slot is a DeliveryTarget).")]
        [SerializeField] private Transform[] houseSlots = new Transform[0];
        [Tooltip("Possible Priority Mystery Parcel (?) positions. Hidden until the MysteryParcelDirector picks one.")]
        [SerializeField] private Transform[] mysterySlots = new Transform[0];

        [Header("Ground surfaces (re-materialed per map: TrackTheme > Ground Materials)")]
        [Tooltip("Road surfaces: the map's road material, or greybox tinted per map.")]
        [SerializeField] private Renderer[] roadRenderers = new Renderer[0];
        [Tooltip("Sidewalk slabs (visual only).")]
        [SerializeField] private Renderer[] sidewalkRenderers = new Renderer[0];
        [Tooltip("Raised curb strips between road and sidewalk (visual only).")]
        [SerializeField] private Renderer[] curbRenderers = new Renderer[0];

        /// <summary>Authored length (the prefab's).</summary>
        public float ChunkLength => chunkLength;
        /// <summary>Length on the track right now: authored length + any reaction-spacing stretch.</summary>
        public float Length => chunkLength + StretchTotal;
        /// <summary>Metres the spawner inserted between rows on this placement (0 = authored layout).</summary>
        public float StretchTotal { get; private set; }
        public SegmentDifficulty Difficulty => difficulty;
        public bool BonusMystery => bonusMystery;
        public IReadOnlyList<Transform> PackageSlots => packageSlots;
        public IReadOnlyList<Transform> HouseSlots => houseSlots;
        public IReadOnlyList<Transform> MysterySlots => mysterySlots;
        /// <summary>The prefab this instance came from (the pool key). Set by the spawner.</summary>
        public TrackSegment SourcePrefab { get; set; }
        public float StartZ => transform.position.z;
        public float EndZ => transform.position.z + Length;

        private Obstacle[] obstacles;
        private BreakableBarrier[] barriers;
        private PackagePickup[] pickups;
        private DeliveryTarget[] houses;
        private MysteryParcel[] parcels;

        public IReadOnlyList<Obstacle> Obstacles { get { Cache(); return obstacles; } }
        public IReadOnlyList<DeliveryTarget> Houses { get { Cache(); return houses; } }

        private void Cache()
        {
            if (obstacles != null) return;
            obstacles = GetComponentsInChildren<Obstacle>(true);
            barriers = GetComponentsInChildren<BreakableBarrier>(true);
            pickups = GetComponentsInChildren<PackagePickup>(true);
            houses = GetComponentsInChildren<DeliveryTarget>(true);
            parcels = GetComponentsInChildren<MysteryParcel>(true);

            // Obstacle archetype colours: remember each obstacle renderer's authored (shared) material once.
            var list = new List<Renderer>();
            foreach (var o in obstacles) list.AddRange(o.GetComponentsInChildren<Renderer>(true));
            obstacleRenderers = list.ToArray();
            obstacleMaterials = new Material[obstacleRenderers.Length];
            for (int i = 0; i < obstacleRenderers.Length; i++) obstacleMaterials[i] = obstacleRenderers[i].sharedMaterial;
        }

        private Renderer[] obstacleRenderers;
        private Material[] obstacleMaterials;

        /// <summary>
        /// Every recycle: obstacle renderers go back to their authored shared archetype material with no
        /// per-renderer overrides, so a tint/flash from a previous trip down the road never leaks into
        /// the next placement (and shared materials keep batching).
        /// </summary>
        private void ResetObstacleLooks()
        {
            for (int i = 0; i < obstacleRenderers.Length; i++)
            {
                var r = obstacleRenderers[i];
                if (r == null) continue;
                if (r.sharedMaterial != obstacleMaterials[i]) r.sharedMaterial = obstacleMaterials[i];
                if (r.HasPropertyBlock()) r.SetPropertyBlock(null);
            }
        }

        private static void HideAll(Transform[] slots)
        {
            foreach (var s in slots) if (s != null) s.gameObject.SetActive(false);
        }

        /// <summary>Called by the spawner every time this chunk is placed on the track.</summary>
        public void OnSpawned(MovementModifiers mods)
        {
            Cache();
            foreach (var b in barriers) b.ResetBarrier();
            ResetObstacleLooks();
            // Plain hazards a power-up shattered last time round come back (gated ones: ApplyGating).
            foreach (var o in obstacles)
            {
                if (o.RequiredAbility == ThemeAbility.None) o.gameObject.SetActive(true);
                if (o is MovingHazard mh) mh.ResetHazard();   // Back to its parked spot (ApplyStretch restores the position).
            }
            ApplyGating(mods, float.NegativeInfinity, 0f);
            // (Ground surfaces: the spawner calls ApplySurfaces once the chunk is placed AND stretched.)
            foreach (var p in pickups) p.ResetPickup();
            foreach (var h in houses) h.ResetTarget();
            foreach (var m in parcels) m.ResetParcel();
            HideAll(packageSlots);
            HideAll(mysterySlots);
            foreach (var s in houseSlots) if (s != null) s.gameObject.SetActive(true);   // Houses line the whole road (red until addressed).
        }

        // =====================================================================
        // Obstacle rows + reaction-spacing stretch (driven by the SegmentSpawner)
        // =====================================================================

        /// <summary>Anything with a mesh, collider or gameplay script, recorded in its authored pose.</summary>
        private struct StretchItem
        {
            public Transform t;
            public Vector3 pos, scale;
            public float a, b;        // Chunk-local Z extent (authored).
            public bool extended;     // Road, curbs, ramps, platforms, long trucks: stretch. Everything else: move.
        }

        private List<StretchItem> items;
        private List<ObstacleRow> rows;
        private readonly List<Vector2> splits = new List<Vector2>();   // x = split Z (authored), y = metres inserted there.

        /// <summary>Obstacles deeper than this are lane walls (the truck), not rows.</summary>
        public const float LaneWallDepth = 6f;

        /// <summary>
        /// The chunk's obstacle rows (authored chunk-local Z, nearest first). Computed once per instance.
        /// Includes gated obstacles (punch walls) even when hidden, so spacing never depends on the map.
        /// </summary>
        public IReadOnlyList<ObstacleRow> GetRows(float laneWidth, float mergeGap)
        {
            if (rows == null) AnalyzeRows(laneWidth, mergeGap);
            return rows;
        }

        /// <summary>Where authored chunk-local Z <paramref name="z"/> sits after the current stretch (still chunk-local).</summary>
        public float Stretched(float z)
        {
            float shift = 0f;
            foreach (var s in splits) if (s.x < z) shift += s.y;
            return z + shift;
        }

        /// <summary>World Z of a row's near / far edge as currently placed.</summary>
        public float RowFrontZ(ObstacleRow r) => StartZ + Stretched(r.front);
        public float RowBackZ(ObstacleRow r) => StartZ + Stretched(r.front) + (r.back - r.front);

        /// <summary>
        /// Lays the chunk out with extra road inserted at the given authored Z positions (x = Z, y = metres).
        /// Points (obstacles, houses, packages, ? boxes) move; road, curbs, ramps and platforms stretch
        /// so everything stays connected. An empty list restores the authored layout.
        /// </summary>
        public void ApplyStretch(List<Vector2> inserts)
        {
            CacheItems();
            splits.Clear();
            StretchTotal = 0f;
            if (inserts != null)
                foreach (var s in inserts) if (s.y > 0.001f) { splits.Add(s); StretchTotal += s.y; }

            foreach (var it in items)
            {
                if (it.t == null) continue;
                if (!it.extended || StretchTotal <= 0f)
                {
                    it.t.localPosition = new Vector3(it.pos.x, it.pos.y, it.pos.z + (StretchTotal > 0f ? Stretched(it.pos.z) - it.pos.z : 0f));
                    it.t.localScale = it.scale;
                    continue;
                }
                float a2 = Stretched(it.a), b2 = it.b <= chunkLength - 0.001f ? Stretched(it.b) : it.b + StretchTotal;
                float k = it.b - it.a > 0.001f ? (b2 - a2) / (it.b - it.a) : 1f;
                it.t.localScale = new Vector3(it.scale.x, it.scale.y, it.scale.z * k);
                it.t.localPosition = new Vector3(it.pos.x, it.pos.y, a2 + (it.pos.z - it.a) * k);
            }
        }

        private void CacheItems()
        {
            if (items != null) return;
            items = new List<StretchItem>();
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            for (int i = 0; i < transform.childCount; i++) CollectItems(transform.GetChild(i), toLocal);
        }

        private void CollectItems(Transform t, Matrix4x4 toLocal)
        {
            bool qualifies = t.GetComponent<Renderer>() != null || t.GetComponent<Collider>() != null || t.GetComponent<MonoBehaviour>() != null;
            if (!qualifies)
            {
                for (int i = 0; i < t.childCount; i++) CollectItems(t.GetChild(i), toLocal);
                return;
            }
            Bounds b = LocalBounds(t, toLocal, includeTriggers: false);
            bool pointLike = t.GetComponent<PackagePickup>() != null || t.GetComponent<DeliveryTarget>() != null ||
                             t.GetComponent<MysteryParcel>() != null || t.GetComponent<ChoiceGate>() != null;
            var obstacle = t.GetComponent<Obstacle>();
            bool extended = !pointLike && b.size.z > (obstacle != null ? LaneWallDepth : 1f);
            items.Add(new StretchItem { t = t, pos = t.localPosition, scale = t.localScale, a = b.min.z, b = b.max.z, extended = extended });
        }

        /// <summary>Chunk-local bounds of everything under t (meshes + solid box/mesh colliders). Works while inactive.</summary>
        private static Bounds LocalBounds(Transform t, Matrix4x4 toLocal, bool includeTriggers)
        {
            bool any = false;
            var result = new Bounds(toLocal.MultiplyPoint3x4(t.position), Vector3.zero);
            void Add(Matrix4x4 m, Bounds lb)
            {
                Vector3 c = lb.center, e = lb.extents;
                for (int i = 0; i < 8; i++)
                {
                    var p = m.MultiplyPoint3x4(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
                    if (!any) { result = new Bounds(p, Vector3.zero); any = true; } else result.Encapsulate(p);
                }
            }
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null) Add(toLocal * mf.transform.localToWorldMatrix, mf.sharedMesh.bounds);
            foreach (var col in t.GetComponentsInChildren<Collider>(true))
            {
                if (col.isTrigger && !includeTriggers) continue;
                if (col is BoxCollider bc) Add(toLocal * bc.transform.localToWorldMatrix, new Bounds(bc.center, bc.size));
                else if (col is MeshCollider mc && mc.sharedMesh != null) Add(toLocal * mc.transform.localToWorldMatrix, mc.sharedMesh.bounds);
            }
            return result;
        }

        /// <summary>Solid bounds of one collider only (an obstacle's hit box), chunk-local.</summary>
        private static bool ColliderBounds(Collider col, Matrix4x4 toLocal, out Bounds b)
        {
            b = default;
            if (col is BoxCollider bc) b = new Bounds(bc.center, bc.size);
            else if (col is MeshCollider mc && mc.sharedMesh != null) b = mc.sharedMesh.bounds;
            else return false;
            Matrix4x4 m = toLocal * col.transform.localToWorldMatrix;
            Vector3 c = b.center, e = b.extents;
            var r = new Bounds(m.MultiplyPoint3x4(c - e), Vector3.zero);
            for (int i = 1; i < 8; i++)
                r.Encapsulate(m.MultiplyPoint3x4(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z)));
            b = r;
            return true;
        }

        private void AnalyzeRows(float laneWidth, float mergeGap)
        {
            Cache();
            rows = new List<ObstacleRow>();
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            int groundLayer = LayerMask.NameToLayer("Ground");

            // Ground tops (platforms, ramps, hills) so a block standing ON a platform isn't read as a slide sign.
            var ground = new List<Bounds>();
            foreach (var col in GetComponentsInChildren<Collider>(true))
                if (!col.isTrigger && col.gameObject.layer == groundLayer && col.GetComponent<Obstacle>() == null && ColliderBounds(col, toLocal, out var gb))
                    ground.Add(gb);
            float GroundAt(float x, float z)
            {
                float top = 0f;
                foreach (var g in ground)
                    if (x >= g.min.x && x <= g.max.x && z >= g.min.z && z <= g.max.z && g.size.z < chunkLength - 0.5f) top = Mathf.Max(top, g.max.y);
                return top;
            }

            // Kickers: a KickerObstacle is passable (forced action, like a punch) only in lanes with a kicker in front.
            var kickers = new List<Bounds>();
            var pieces = new List<(Bounds b, LaneClear kind)>();
            var walls = new List<Bounds>();
            var airRows = new List<(float z, float seconds)>();
            var lipRows = new List<float>();
            var targetRows = new List<float>();
            foreach (var k in GetComponentsInChildren<SnowboardRamp>(true))
            {
                if (!k.TryGetComponent(out Collider kc) || !ColliderBounds(kc, toLocal, out var kb)) continue;
                kickers.Add(kb);
                // Its lip is a row of its own (all lanes open): you're in the air after it, so the next row waits
                // for the landing (flight ~1 s + 0.2 s per metre of launch, generous for floaty Zero-G).
                var lip = new Bounds(new Vector3(kb.center.x, kb.max.y * 0.5f, kb.max.z - 0.1f), new Vector3(kb.size.x, kb.max.y, 0.2f));
                pieces.Add((lip, LaneClear.Open));
                float h = k.LaunchHeight > 0f ? k.LaunchHeight : 5f;
                airRows.Add((lip.center.z, 1f + 0.2f * h));
                lipRows.Add(lip.center.z);
            }
            foreach (var o in obstacles)
            {
                var col = o.GetComponent<Collider>();
                if (col == null || col.isTrigger || !ColliderBounds(col, toLocal, out var b)) continue;
                if (o is KickerObstacle)
                {
                    // One row at its front face: kicker lanes = Punch (fly over / onto it), other lanes it covers = wall.
                    var face = new Bounds(new Vector3(b.center.x, b.center.y, b.min.z + 0.3f), new Vector3(b.size.x, b.size.y, 0.6f));
                    for (int lane = -1; lane <= 1; lane++)
                    {
                        float cx = lane * laneWidth;
                        if (b.max.x <= cx - 0.9f || b.min.x >= cx + 0.9f) continue;
                        bool kicked = false;
                        foreach (var kb in kickers)
                            if (kb.min.x <= cx && kb.max.x >= cx && kb.max.z <= b.min.z && kb.max.z > b.min.z - 20f) kicked = true;
                        var laneFace = new Bounds(new Vector3(cx, face.center.y, face.center.z), new Vector3(0.2f, face.size.y, face.size.z));
                        pieces.Add((laneFace, kicked ? LaneClear.Punch : LaneClear.Dodge));
                    }
                    airRows.Add((face.center.z, ((KickerObstacle)o).IsRoof ? 1.5f : 2.1f));   // Landing room after it.
                    targetRows.Add(face.center.z);
                    continue;
                }
                if (o is MovingHazard hop && hop.Hoppable)
                {
                    // Low oncoming car: a jump (onto its roof) anywhere along its drive. The earliest you can meet it
                    // is where it stops, so the row starts there and runs back to where it set off.
                    var sweepJ = b;
                    sweepJ.Encapsulate(new Vector3(b.center.x, b.center.y, b.min.z - hop.Travel));
                    pieces.Add((sweepJ, LaneClear.Jump));
                    continue;
                }
                if (o is MovingHazard mh)
                {
                    // Oncoming: its lane is closed for everything it will sweep, and where it stops is a row.
                    var sweep = b;
                    sweep.Encapsulate(new Vector3(b.center.x, b.center.y, b.min.z - mh.Travel));
                    walls.Add(sweep);
                    var parked = b;
                    parked.center -= new Vector3(0f, 0f, mh.Travel);
                    pieces.Add((parked, LaneClear.Dodge));
                    continue;
                }
                if (b.size.z > LaneWallDepth) { walls.Add(b); continue; }
                float g = GroundAt(b.center.x, b.center.z);
                LaneClear kind = o.RequiredAbility != ThemeAbility.None ? LaneClear.Punch
                    : b.min.y - g >= 1.0f ? LaneClear.Slide
                    : b.max.y - g <= 1.25f ? LaneClear.Jump
                    : LaneClear.Dodge;
                pieces.Add((b, kind));
            }
            pieces.Sort((p, q) => p.b.min.z.CompareTo(q.b.min.z));

            ObstacleRow row = null;
            foreach (var (b, kind) in pieces)
            {
                if (row == null || b.min.z > row.back + mergeGap)
                {
                    row = new ObstacleRow { front = b.min.z, back = b.max.z };
                    rows.Add(row);
                }
                row.back = Mathf.Max(row.back, b.max.z);
                MarkLanes(row, b, kind, laneWidth);
            }
            // Lane walls (the parked truck) block their lane in every row they run alongside.
            foreach (var w in walls)
                foreach (var r in rows)
                    if (w.max.z > r.front && w.min.z < r.back) MarkLanes(r, w, LaneClear.Dodge, laneWidth);
            foreach (var (z, s) in airRows)
                foreach (var r in rows)
                    if (z >= r.front - 0.01f && z <= r.back + 0.01f) r.airSeconds = Mathf.Max(r.airSeconds, s);
            foreach (var r in rows)
            {
                foreach (float z in lipRows) if (z >= r.front - 0.01f && z <= r.back + 0.01f) r.launches = true;
                foreach (float z in targetRows) if (z >= r.front - 0.01f && z <= r.back + 0.01f) r.kickerTarget = true;
            }
        }

        private static void MarkLanes(ObstacleRow row, Bounds b, LaneClear kind, float laneWidth)
        {
            const float halfPath = 0.9f;   // The player's capsule plus a little margin around each lane centre.
            for (int lane = -1; lane <= 1; lane++)
            {
                float cx = lane * laneWidth;
                if (b.max.x > cx - halfPath && b.min.x < cx + halfPath) row.Combine(lane + 1, kind);
            }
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

        // ---------------------------------------------------------------- ground surfaces
        private Material[] roadDefault, sidewalkDefault, curbDefault;
        private static MaterialPropertyBlock surfaceBlock;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");

        /// <summary>
        /// Puts the map's ground materials on (or back to greybox) and sets texture tiling per renderer from its
        /// WORLD position and size: one texture tile = `tile` metres, anchored to world X/Z. So a stretched chunk
        /// never stretches its texture, and the next chunk carries straight on across the seam. Call after the
        /// chunk is placed and stretched (and again after a floating-origin shift).
        /// </summary>
        public void ApplySurfaces(SurfaceSet s)
        {
            if (s == null) return;
            surfaceBlock ??= new MaterialPropertyBlock();
            Apply(roadRenderers, ref roadDefault, s.road, s.roadTile, s.roadTint, true);
            Apply(sidewalkRenderers, ref sidewalkDefault, s.sidewalk, s.sidewalkTile, default, false);
            Apply(curbRenderers, ref curbDefault, s.curb, s.curbTile, default, false);
        }

        private void Apply(Renderer[] rs, ref Material[] defaults, Material themed, float tile, Color tint, bool tintGreybox)
        {
            if (defaults == null)
            {
                defaults = new Material[rs.Length];
                for (int i = 0; i < rs.Length; i++) defaults[i] = rs[i] != null ? rs[i].sharedMaterial : null;
            }
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null) continue;
                Material want = themed != null ? themed : defaults[i];
                if (r.sharedMaterial != want) r.sharedMaterial = want;
                if (themed == null)
                {
                    if (tintGreybox) { surfaceBlock.Clear(); surfaceBlock.SetColor(BaseColorId, tint); r.SetPropertyBlock(surfaceBlock); }
                    else if (r.HasPropertyBlock()) r.SetPropertyBlock(null);
                    continue;
                }
                surfaceBlock.Clear();
                surfaceBlock.SetVector(BaseMapStId, WorldTiling(r, Mathf.Max(0.1f, tile)));
                r.SetPropertyBlock(surfaceBlock);
            }
        }

        // Unity's cube top face: uv = (au*x + bu*z + cu, av*x + bv*z + cv) in local units (-0.5..0.5). Read once from the mesh.
        private static bool uvMapped;
        private static float au, bu, cu, av, bv, cv;

        [SerializeField, HideInInspector] private float[] topFaceUV;   // au, bu, cu, av, bv, cv (written by the builder: meshes aren't readable in builds)

        /// <summary>Editor/builder: record how the ground boxes' mesh maps UVs on its top face.</summary>
        public void RecordTopFaceUV(Mesh m)
        {
            uvMapped = false;
            MapTopFaceUVs(m);
            topFaceUV = new[] { au, bu, cu, av, bv, cv };
            uvMapped = false;   // Re-read from the serialized values at play time.
        }

        private Vector4 WorldTiling(Renderer r, float tile)
        {
            if (!uvMapped)
            {
                if (topFaceUV != null && topFaceUV.Length == 6) { au = topFaceUV[0]; bu = topFaceUV[1]; cu = topFaceUV[2]; av = topFaceUV[3]; bv = topFaceUV[4]; cv = topFaceUV[5]; uvMapped = true; }
                else if (r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null && mf.sharedMesh.isReadable) MapTopFaceUVs(mf.sharedMesh);
                else { au = 1; bu = 0; cu = 0.5f; av = 0; bv = 1; cv = 0.5f; uvMapped = true; }
            }
            Bounds b = r.bounds;   // Axis-aligned boxes: world size + centre.
            // u depends on x (au) or z (bu); tiling = size / tile, offset makes it line up with world coordinates.
            float su = Mathf.Abs(au) > Mathf.Abs(bu) ? b.size.x : b.size.z, cu0 = Mathf.Abs(au) > Mathf.Abs(bu) ? b.center.x : b.center.z, ku = Mathf.Abs(au) > Mathf.Abs(bu) ? Mathf.Sign(au) : Mathf.Sign(bu);
            float sv = Mathf.Abs(av) > Mathf.Abs(bv) ? b.size.x : b.size.z, cv0 = Mathf.Abs(av) > Mathf.Abs(bv) ? b.center.x : b.center.z, kv = Mathf.Abs(av) > Mathf.Abs(bv) ? Mathf.Sign(av) : Mathf.Sign(bv);
            float tu = su / tile, tv = sv / tile;
            float ou = ku * cu0 / tile - cu * tu, ov = kv * cv0 / tile - cv * tv;
            return new Vector4(tu, tv, ou - Mathf.Floor(ou), ov - Mathf.Floor(ov));
        }

        private static void MapTopFaceUVs(Mesh m)
        {
            var verts = m.vertices; var norms = m.normals; var uvs = m.uv;
            float sumU = 0, sumV = 0, uxp = 0, uxn = 0, uzp = 0, uzn = 0, vxp = 0, vxn = 0, vzp = 0, vzn = 0;
            int n = 0, nxp = 0, nxn = 0, nzp = 0, nzn = 0;
            for (int i = 0; i < verts.Length && i < norms.Length && i < uvs.Length; i++)
            {
                if (norms[i].y < 0.9f) continue;
                var p = verts[i]; var uv = uvs[i];
                n++; sumU += uv.x; sumV += uv.y;
                if (p.x > 0) { uxp += uv.x; vxp += uv.y; nxp++; } else { uxn += uv.x; vxn += uv.y; nxn++; }
                if (p.z > 0) { uzp += uv.x; vzp += uv.y; nzp++; } else { uzn += uv.x; vzn += uv.y; nzn++; }
            }
            if (n == 0 || nxp == 0 || nxn == 0 || nzp == 0 || nzn == 0) { au = 1; bu = 0; cu = 0.5f; av = 0; bv = 1; cv = 0.5f; uvMapped = true; return; }
            au = uxp / nxp - uxn / nxn; bu = uzp / nzp - uzn / nzn; cu = sumU / n;
            av = vxp / nxp - vxn / nxn; bv = vzp / nzp - vzn / nzn; cv = sumV / n;
            uvMapped = true;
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
                if (col.gameObject == gameObject || col.isTrigger) continue;   // Triggers (porch zones, pickups) can't be hit.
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
