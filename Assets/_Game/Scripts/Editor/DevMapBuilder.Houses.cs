using System.Collections.Generic;
using System.IO;
using DeliveryDriver.Track;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// The street's houses: 6 semi-realistic styles, textured with the Poly Haven PBR sets (white stucco walls in 5
    /// muted tints, dark-wood roofs in 3 tints and trim, oak planks, olive-veneer doors, cracked-concrete
    /// foundations). Normal maps at 0.45, textures tiled in real metres (no stretching on big walls).
    ///
    /// Lightweight: each style is generated ONCE per build as 4 shared meshes (walls, trim + roof with one sub-mesh
    /// per material, glass, door) in Art/Houses, so a house is 4 renderers plus its porch pad, mailbox and (between
    /// houses) a tree and hedge. Each slot gets a random style when the chunk is built (no two neighbours on a side
    /// the same); HouseVariant re-rolls setback (±0.3 m), height (±6%), wall and roof colour each time the pooled
    /// chunk comes back.
    ///
    /// Unchanged from the old box houses: the root position (x ±8.6, local +x facing the road), the delivery
    /// trigger zone and the landing point the gold beacon sits on. Only the "Visual" child moves. A house waiting
    /// for a package lights its porch pad, door and windows gold.
    ///
    ///   A  Suburban Gable     1 storey, gable roof, chimney, covered porch on 2 posts, recessed door, 2 windows
    ///   B  Colonial           2 storeys, pitched roof, 2 + 3 windows, sloped awning, dark base band
    ///   C  Modern Flat-Roof   stepped boxes, overhanging flat fascias, big corner window, wood slats, porch light
    ///   D  Bungalow           wide and low, deep porch roof on posts, shuttered windows, planter box
    ///   E  Split-Level        garage with stepped door panels on one side, raised entry up 2 steps on the other
    ///   F  Townhouse          tall and narrow, recessed entry, Juliet balcony, parapet, warm wood window frames
    /// </summary>
    public static partial class DevMapBuilder
    {
        private const string HouseTex = Root + "/Art/Textures/Houses";
        private const string HouseMatDir = Root + "/Art/Materials/Houses";
        private const string HouseMeshDir = Root + "/Art/Houses";
        private const float NormalGrain = 0.45f;
        private static readonly string[] WallKeys = { "H_WallCream", "H_WallSage", "H_WallBlue", "H_WallTerracotta", "H_WallTaupe" };
        private static readonly string[] RoofKeys = { "H_Roof", "H_RoofSlate", "H_RoofBrown" };
        private static Material[] wallOptions, roofOptions;
        private static Dictionary<string, StyleMeshes> styleCache;

        // ------------------------------------------------------------------ materials

        /// <summary>Makes (once per build) the house materials and registers them under H_* names.</summary>
        private static void HouseMaterials()
        {
            if (wallOptions != null && styleCache != null && mats.ContainsKey("H_Roof") && mats["H_Roof"] != null) return;
            styleCache = new Dictionary<string, StyleMeshes>();
            Color[] tints =
            {
                new Color(0.95f, 0.89f, 0.76f),   // warm cream
                new Color(0.70f, 0.77f, 0.64f),   // sage green
                new Color(0.63f, 0.71f, 0.80f),   // dusty blue
                new Color(0.82f, 0.66f, 0.58f),   // soft terracotta
                new Color(0.74f, 0.68f, 0.61f),   // taupe
            };
            string[] names = { "Cream", "Sage", "Blue", "Terracotta", "Taupe" };
            wallOptions = new Material[WallKeys.Length];
            for (int i = 0; i < WallKeys.Length; i++)
                wallOptions[i] = Register(WallKeys[i], PbrMaterial($"Mat_HouseWall_{names[i]}", "white_stucco", tints[i], 0.12f, NormalGrain, HouseTex, "2k", HouseMatDir), tints[i], 0.5f);
            // The dark-wood diffuse is dark and reddish, so the tints lift it (>1) and pull the red down: charcoal / slate / weathered brown.
            Color[] roofTints = { new Color(0.95f, 1.2f, 1.45f), new Color(0.9f, 1.28f, 1.75f), new Color(1.3f, 1.3f, 1.2f) };
            Color[] roofFallback = { new Color(0.3f, 0.3f, 0.32f), new Color(0.33f, 0.38f, 0.44f), new Color(0.42f, 0.33f, 0.25f) };
            string[] roofNames = { "Charcoal", "Slate", "Brown" };
            roofOptions = new Material[RoofKeys.Length];
            for (int i = 0; i < RoofKeys.Length; i++)
                roofOptions[i] = Register(RoofKeys[i], PbrMaterial($"Mat_HouseRoof_{roofNames[i]}", "dark_wood", roofTints[i], 0.2f, NormalGrain, HouseTex, "1k", HouseMatDir), roofFallback[i], 0.6f);
            Register("H_Trim", PbrMaterial("Mat_HouseTrim", "dark_wood", new Color(0.85f, 0.9f, 0.95f), 0.25f, NormalGrain, HouseTex, "1k", HouseMatDir), new Color(0.24f, 0.17f, 0.12f), 1f);
            Register("H_Wood", PbrMaterial("Mat_HouseWood", "oak_wood_planks", Color.white, 0.25f, NormalGrain, HouseTex, "1k", HouseMatDir), new Color(0.62f, 0.46f, 0.3f), 0.6f);
            Register("H_Door", PbrMaterial("Mat_HouseDoor", "olive_veneer", new Color(0.8f, 0.8f, 0.8f), 0.35f, NormalGrain, HouseTex, "2k", HouseMatDir), new Color(0.35f, 0.27f, 0.18f), 0.8f);
            Register("H_Found", PbrMaterial("Mat_HouseFoundation", "cracked_concrete_02", new Color(0.7f, 0.69f, 0.67f), 0.1f, NormalGrain, MainStreetTex, "2k", HouseMatDir), new Color(0.45f, 0.44f, 0.42f), 0.5f);

            // Glass: dark reflective slate-blue with a faint warm glow from inside (gold when waiting for a package).
            Glass(Mat("WindowGlass"), new Color(0.14f, 0.18f, 0.24f), new Color(1f, 0.72f, 0.42f) * 0.12f);
            Glass(Mat("WindowGlassTarget"), new Color(0.36f, 0.28f, 0.1f), new Color(1f, 0.8f, 0.25f) * 0.9f);
            AssetDatabase.SaveAssets();
        }

        private static void Glass(Material m, Color baseColor, Color emission)
        {
            m.SetColor("_BaseColor", baseColor);
            m.SetFloat("_Smoothness", 0.85f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
        }

        /// <summary>Puts a PBR material under a builder name (tiles per metre = tiling); if its textures are missing, a plain stand-in.</summary>
        private static Material Register(string key, Material pbr, Color fallback, float tilesPerMetre)
        {
            if (pbr == null)
            {
                pbr = Mat(key);
                pbr.SetColor("_BaseColor", fallback);
            }
            else pbr.SetTextureScale("_BaseMap", new Vector2(tilesPerMetre, tilesPerMetre));   // House meshes have UVs in metres.
            EditorUtility.SetDirty(pbr);
            mats[key] = pbr;
            return pbr;
        }

        // ------------------------------------------------------------------ the street

        /// <summary>
        /// A full street: a house every 8 m on both sides (z 4, 12, 20, 28, 36), so the spacing carries on seamlessly
        /// into the next chunk, with a curb tree and a low hedge between houses. Dense (breather chunks): every 4 m,
        /// no trees (every style is at most 3.9 m wide, so houses never overlap).
        /// </summary>
        private static void Houses(Chunk c, bool dense = false)
        {
            HouseMaterials();
            var rng = new System.Random(StableHash(c.Name));
            int lastLeft = -1, lastRight = -1;
            var houseZ = dense ? new[] { 4f, 8f, 12f, 16f, 20f, 24f, 28f, 32f, 36f } : new[] { 4f, 12f, 20f, 28f, 36f };
            foreach (float z in houseZ)
            {
                House(c, -1, z, rng, ref lastLeft, dense);
                House(c, 1, z, rng, ref lastRight, dense);
            }
            StreetProps(c, houseZ, dense);   // DevMapBuilder.Props.cs: street lights, trees, hydrants, benches, bikes.
        }

        private static int StableHash(string s)
        {
            unchecked { int h = 23; foreach (char ch in s) h = h * 31 + ch; return h; }
        }

        private static void House(Chunk c, int side, float z, System.Random rng, ref int lastStyle, bool dense)
        {
            var root = new GameObject(side < 0 ? $"House_Left_{z:0}" : $"House_Right_{z:0}") { layer = pickupLayer }.transform;
            root.SetParent(c.Slots, false);
            root.localPosition = new Vector3(side * 8.6f, 0f, z);
            root.localRotation = side < 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);   // Local +x faces the road.

            // Unchanged: trigger zone from the porch across the whole road, and the landing point (beacon).
            var zone = root.gameObject.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.center = new Vector3(7.725f, 3.5f, 0f);
            zone.size = new Vector3(12.25f, 7f, 8f);
            zone.enabled = false;
            var landing = new GameObject("LandingPoint").transform;
            landing.SetParent(root, false);
            landing.localPosition = new Vector3(1.95f, 0.45f, 0f);
            // Concrete stoop under the landing point, reaching back to the wall at any setback (no floating slab).
            var pool = Buildings();
            if (pool.Count > 0)
            {
                TokyoHouse(c, root, landing, pool, rng, ref lastStyle, dense);
                return;
            }
            var porch = Prim(PrimitiveType.Cube, "Porch", root, new Vector3(1.75f, 0.1f, 0f), new Vector3(1.3f, 0.2f, 1.8f), "H_Found");

            int style;
            do style = rng.Next(6); while (style == lastStyle);
            lastStyle = style;
            var sm = Style(style);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root, false);
            var walls = MeshPart("Walls", visual, sm.Walls, new[] { wallOptions[rng.Next(wallOptions.Length)] });
            var trimMats = (Material[])sm.TrimMats.Clone();
            if (sm.RoofSlot >= 0) trimMats[sm.RoofSlot] = roofOptions[rng.Next(roofOptions.Length)];
            var trim = MeshPart("Trim", visual, sm.Trim, trimMats);
            var glass = MeshPart("Glass", visual, sm.Glass, new[] { Mat("WindowGlass") }, shadows: false);
            var door = MeshPart("Door", visual, sm.Door, new[] { Mat("H_Door") });
            root.name += "_" + "ABCDEF"[style];

            var variant = visual.gameObject.AddComponent<HouseVariant>();
            Set(variant, "walls", walls);
            SetArray(variant, "wallOptions", wallOptions);
            Set(variant, "trim", trim);
            Set(variant, "roofSlot", sm.RoofSlot);
            SetArray(variant, "roofOptions", roofOptions);

            // Street dressing (sidewalk only, well outside the lanes; no colliders).
            var mail = Dressing("Mailbox", m => { m.Box("Frame", new Vector3(0f, 0.6f, 0f), new Vector3(0.07f, 0.92f, 0.07f)); m.Box("Mailbox", new Vector3(0f, 1.16f, 0f), new Vector3(0.42f, 0.22f, 0.24f)); });
            MeshPart("Mailbox", root, mail.mesh, mail.mats).transform.localPosition = new Vector3(2.85f, 0f, 1.3f);
            if (!dense)
            {
                var street = Dressing("TreeHedge", m =>
                {
                    m.Box("H_Trim", new Vector3(2.4f, 0.94f, 0f), new Vector3(0.18f, 1.6f, 0.18f));            // Trunk.
                    m.Box("Foliage", new Vector3(2.4f, 2.3f, 0f), new Vector3(1.1f, 1f, 1.1f));
                    m.Box("Foliage", new Vector3(2.4f, 2.3f, 0f), new Vector3(1.1f, 1f, 1.1f), 45f);
                    m.Box("Foliage", new Vector3(2.4f, 2.95f, 0f), new Vector3(0.7f, 0.5f, 0.7f), 22f);
                    m.Box("Hedge", new Vector3(0.9f, 0.46f, 0f), new Vector3(0.6f, 0.64f, 2.4f));             // Low hedge between the houses.
                });
                MeshPart("TreeHedge", root, street.mesh, street.mats).transform.localPosition = new Vector3(0f, 0f, 4f);   // Halfway to the next house.
            }

            // Waiting for a package: porch pad, door and windows light up gold (the beacon marks the NEXT one).
            var dt = root.gameObject.AddComponent<DeliveryTarget>();
            Set(dt, "landingPoint", landing);
            SetArray(dt, "flashRenderers", new[] { porch.GetComponent<Renderer>(), door, glass });
            SetArray(dt, "targetMaterials", new[] { Mat("PorchTarget"), Mat("DoorTarget"), Mat("WindowGlassTarget") });
            SetArray(dt, "plainMaterials", new[] { Mat("H_Found"), Mat("H_Door"), Mat("WindowGlass") });
            c.HouseSlots.Add(root);
        }

        // ------------------------------------------------------------------ imported Tokyo buildings

        /// <summary>
        /// The Sketchfab "Tokyo scene" shop buildings (Art/Buildings/TokyoBuildings.glb, split out by
        /// Tools/split_buildings.py): 48 root nodes B00_..B47_, each a Body mesh (all its own materials) and a Glass
        /// mesh, shopfront facing +x, front face at x 0, centred on z, bottom at y 0.
        /// </summary>
        private const string TokyoGlb = Root + "/Art/Buildings/TokyoBuildings.glb";
        private const float TokyoFrontX = 0.8f;   // Shopfront line (local x): just behind the porch stoop, ±0.3 setback.
        private const float MinBuildingScale = 0.75f;

        private class Building
        {
            public string Name;
            public Mesh Body, Glass;
            public Material[] BodyMats;
            public Vector3 Anchor;   // Front-bottom-centre in mesh space.
            public float Frontage;
        }

        private static List<Building> buildings;

        private static List<Building> Buildings()
        {
            if (buildings != null && (buildings.Count == 0 || buildings[0].Body != null)) return buildings;
            buildings = new List<Building>();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(TokyoGlb);
            if (model == null)
            {
                Debug.LogWarning($"[DevMapBuilder] {TokyoGlb} missing or not imported (needs com.unity.cloud.gltfast): using the generated house styles.");
                return buildings;
            }
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(t.name, @"^B\d\d_") || t.name.EndsWith("_Body") || t.name.EndsWith("_Glass")) continue;
                var b = new Building { Name = t.name };
                foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    if (mf.name.EndsWith("_Glass")) b.Glass = mf.sharedMesh;
                    else { b.Body = mf.sharedMesh; b.BodyMats = mf.GetComponent<MeshRenderer>().sharedMaterials; }
                }
                if (b.Body == null) continue;
                var bounds = b.Body.bounds;
                if (b.Glass != null) bounds.Encapsulate(b.Glass.bounds);
                b.Anchor = new Vector3(bounds.max.x, bounds.min.y, bounds.center.z);
                b.Frontage = bounds.size.z;
                buildings.Add(b);
            }
            Debug.Log($"[DevMapBuilder] Tokyo buildings: {buildings.Count}");
            return buildings;
        }

        /// <summary>Scale that fits the building's frontage into a slot (8 m apart, or 4 m on dense breather chunks).</summary>
        private static float BuildingScale(Building b, bool dense) => Mathf.Min(1f, (dense ? 3.9f : 7.8f) / Mathf.Max(0.1f, b.Frontage));

        private static void TokyoHouse(Chunk c, Transform root, Transform landing, List<Building> pool, System.Random rng, ref int last, bool dense)
        {
            // Thin pad under the landing point in the sidewalk's own pale concrete (invisible-ish until it turns gold).
            if (!mats.ContainsKey("H_Stoop"))
                Register("H_Stoop", PbrMaterial("Mat_HouseStoop", "cracked_concrete_02", new Color(1.45f, 1.55f, 1.7f), 0.15f, NormalGrain, MainStreetTex, "2k", HouseMatDir), new Color(0.7f, 0.72f, 0.75f), 0.5f);
            var porch = Prim(PrimitiveType.Cube, "Porch", root, new Vector3(1.5f, CurbHeight + 0.02f, 0f), new Vector3(1.8f, 0.04f, 1.8f), "H_Stoop");

            var fits = new List<int>();
            for (int i = 0; i < pool.Count; i++) if (i != last && BuildingScale(pool[i], dense) >= MinBuildingScale) fits.Add(i);
            if (fits.Count == 0) for (int i = 0; i < pool.Count; i++) if (i != last) fits.Add(i);
            int pick = fits[rng.Next(fits.Count)];
            last = pick;
            var b = pool[pick];

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root, false);
            visual.localPosition = new Vector3(TokyoFrontX, CurbHeight - 0.02f, 0f);   // Stands on the raised sidewalk.
            visual.localScale = Vector3.one * BuildingScale(b, dense);
            var body = MeshPart("Body", visual, b.Body, b.BodyMats);
            body.transform.localPosition = -b.Anchor;
            Renderer glass = null;
            if (b.Glass != null)
            {
                glass = MeshPart("Glass", visual, b.Glass, new[] { Mat("WindowGlass") }, shadows: false);
                glass.transform.localPosition = -b.Anchor;
            }
            root.name += "_" + b.Name.Substring(0, 3);
            visual.gameObject.AddComponent<HouseVariant>();   // Setback ±0.3 m, height ±6%.

            var mail = Dressing("Mailbox", m => { m.Box("Frame", new Vector3(0f, 0.6f, 0f), new Vector3(0.07f, 0.92f, 0.07f)); m.Box("Mailbox", new Vector3(0f, 1.16f, 0f), new Vector3(0.42f, 0.22f, 0.24f)); });
            MeshPart("Mailbox", root, mail.mesh, mail.mats).transform.localPosition = new Vector3(2.85f, 0f, 1.3f);
            if (!dense && PropModel("Tree_A") == null)   // Box tree only if the real trees (Art/Props) are missing.
            {
                var tree = Dressing("Tree", m =>
                {
                    m.Box("H_Trim", new Vector3(2.4f, 0.94f, 0f), new Vector3(0.18f, 1.6f, 0.18f));
                    m.Box("Foliage", new Vector3(2.4f, 2.3f, 0f), new Vector3(1.1f, 1f, 1.1f));
                    m.Box("Foliage", new Vector3(2.4f, 2.3f, 0f), new Vector3(1.1f, 1f, 1.1f), 45f);
                    m.Box("Foliage", new Vector3(2.4f, 2.95f, 0f), new Vector3(0.7f, 0.5f, 0.7f), 22f);
                });
                MeshPart("Tree", root, tree.mesh, tree.mats).transform.localPosition = new Vector3(0f, 0f, 4f);   // Between two buildings.
            }

            // Waiting for a package: the stoop and the shop windows light up gold (the beacon marks the NEXT one).
            var dt = root.gameObject.AddComponent<DeliveryTarget>();
            Set(dt, "landingPoint", landing);
            var flash = new List<Renderer> { porch.GetComponent<Renderer>() };
            var target = new List<Material> { Mat("PorchTarget") };
            var plain = new List<Material> { mats["H_Stoop"] };
            if (glass != null) { flash.Add(glass); target.Add(Mat("WindowGlassTarget")); plain.Add(Mat("WindowGlass")); }
            SetArray(dt, "flashRenderers", flash.ToArray());
            SetArray(dt, "targetMaterials", target.ToArray());
            SetArray(dt, "plainMaterials", plain.ToArray());
            c.HouseSlots.Add(root);
        }

        private static Renderer MeshPart(string name, Transform parent, Mesh mesh, Material[] materials, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
            return r;
        }

        private static (Mesh mesh, Material[] mats) Dressing(string name, System.Action<MeshBuilder> build)
        {
            string key = "dress_" + name;
            if (!styleCache.TryGetValue(key, out var sm))
            {
                var b = new MeshBuilder();
                build(b);
                sm = new StyleMeshes { Trim = b.Build($"{HouseMeshDir}/HD_{name}.asset", b.Order) };
                sm.TrimMats = b.Order.ConvertAll(Mat).ToArray();
                styleCache[key] = sm;
            }
            return (sm.Trim, sm.TrimMats);
        }

        // ------------------------------------------------------------------ shared style meshes

        private class StyleMeshes
        {
            public Mesh Walls, Glass, Door, Trim;
            public Material[] TrimMats;
            public int RoofSlot = -1;
        }

        private const string WallG = "WALL", GlassG = "GLASS", DoorG = "DOOR";

        private static StyleMeshes Style(int style)
        {
            string key = "style_" + style;
            if (styleCache.TryGetValue(key, out var sm)) return sm;
            var b = new MeshBuilder();
            switch (style)
            {
                case 0: SuburbanGable(b); break;
                case 1: Colonial(b); break;
                case 2: ModernFlat(b); break;
                case 3: Bungalow(b); break;
                case 4: SplitLevel(b); break;
                default: Townhouse(b); break;
            }
            string n = "ABCDEF"[style].ToString();
            var trimKeys = b.Order.FindAll(k => k != WallG && k != GlassG && k != DoorG);
            sm = new StyleMeshes
            {
                Walls = b.Build($"{HouseMeshDir}/HS_{n}_Walls.asset", new[] { WallG }),
                Glass = b.Build($"{HouseMeshDir}/HS_{n}_Glass.asset", new[] { GlassG }),
                Door = b.Build($"{HouseMeshDir}/HS_{n}_Door.asset", new[] { DoorG }),
                Trim = b.Build($"{HouseMeshDir}/HS_{n}_Trim.asset", trimKeys),
                TrimMats = trimKeys.ConvertAll(Mat).ToArray(),
                RoofSlot = trimKeys.IndexOf("H_Roof"),
            };
            styleCache[key] = sm;
            return sm;
        }

        /// <summary>
        /// Collects boxes and wedges per material into one mesh (a sub-mesh per material). Flat normals; UVs are
        /// planar in metres (so the material's tiling = tiles per metre, the same on every face and every house).
        /// </summary>
        private class MeshBuilder
        {
            private class G { public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(); public readonly List<Vector2> UV = new List<Vector2>(); public readonly List<int> T = new List<int>(); }
            private readonly Dictionary<string, G> groups = new Dictionary<string, G>();
            public readonly List<string> Order = new List<string>();

            private G Get(string k)
            {
                if (!groups.TryGetValue(k, out var g)) { g = new G(); groups[k] = g; Order.Add(k); }
                return g;
            }

            private static void Face(G g, Vector3[] p, Vector3 outward)
            {
                if (Vector3.Dot(Vector3.Cross(p[1] - p[0], p[2] - p[0]), outward) < 0f) System.Array.Reverse(p);
                Vector3 n = outward.normalized;
                int s = g.V.Count;
                foreach (var v in p) { g.V.Add(v); g.N.Add(n); g.UV.Add(Planar(v, n)); }
                for (int i = 1; i < p.Length - 1; i++) { g.T.Add(s); g.T.Add(s + i); g.T.Add(s + i + 1); }
            }

            private static Vector2 Planar(Vector3 v, Vector3 n)
            {
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                if (ax >= ay && ax >= az) return new Vector2(v.z, v.y);
                if (ay >= az) return new Vector2(v.x, v.z);
                return new Vector2(v.x, v.y);
            }

            /// <summary>A box at centre c, optionally turned about y.</summary>
            public void Box(string mat, Vector3 c, Vector3 size, float yaw = 0f)
            {
                var g = Get(mat);
                var r = Quaternion.Euler(0f, yaw, 0f);
                Vector3 h = size * 0.5f;
                Vector3 P(float x, float y, float z) => c + r * new Vector3(x * h.x, y * h.y, z * h.z);
                Face(g, new[] { P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1) }, r * Vector3.right);
                Face(g, new[] { P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1) }, r * Vector3.left);
                Face(g, new[] { P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1) }, r * Vector3.up);
                Face(g, new[] { P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1) }, r * Vector3.down);
                Face(g, new[] { P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1) }, r * Vector3.forward);
                Face(g, new[] { P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1) }, r * Vector3.back);
            }

            /// <summary>The unit wedge (x -0.5..0.5, rising from y 0 at z 0 to y 1 at z 1), placed by pos / yaw / scale.</summary>
            public void Wedge(string mat, Vector3 pos, float yaw, Vector3 scale)
            {
                var g = Get(mat);
                var m = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), scale);
                var nm = m.inverse.transpose;
                Vector3 T(float x, float y, float z) => m.MultiplyPoint3x4(new Vector3(x, y, z));
                Vector3 N(Vector3 n) => nm.MultiplyVector(n);
                Face(g, new[] { T(-0.5f, 0, 0), T(0.5f, 0, 0), T(0.5f, 0, 1), T(-0.5f, 0, 1) }, N(Vector3.down));
                Face(g, new[] { T(-0.5f, 0, 1), T(0.5f, 0, 1), T(0.5f, 1, 1), T(-0.5f, 1, 1) }, N(Vector3.forward));
                Face(g, new[] { T(-0.5f, 0, 0), T(0.5f, 0, 0), T(0.5f, 1, 1), T(-0.5f, 1, 1) }, N(new Vector3(0, 1, -1)));
                Face(g, new[] { T(-0.5f, 0, 0), T(-0.5f, 0, 1), T(-0.5f, 1, 1) }, N(Vector3.left));
                Face(g, new[] { T(0.5f, 0, 0), T(0.5f, 0, 1), T(0.5f, 1, 1) }, N(Vector3.right));
            }

            /// <summary>Writes the given groups (one sub-mesh each, in order) into a mesh asset, reusing it if it exists.</summary>
            public Mesh Build(string path, IList<string> keys)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool isNew = mesh == null;
                if (isNew) mesh = new Mesh();
                mesh.Clear();
                mesh.name = Path.GetFileNameWithoutExtension(path);
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var subs = new List<List<int>>();
                foreach (var k in keys)
                {
                    var sub = new List<int>();
                    if (groups.TryGetValue(k, out var g))
                    {
                        int off = v.Count;
                        v.AddRange(g.V); n.AddRange(g.N); uv.AddRange(g.UV);
                        foreach (int t in g.T) sub.Add(t + off);
                    }
                    subs.Add(sub);
                }
                mesh.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
                mesh.subMeshCount = subs.Count;
                for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
                mesh.RecalculateTangents();   // Normal maps.
                mesh.RecalculateBounds();
                if (isNew) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
                return mesh;
            }
        }

        // ------------------------------------------------------------------ parts (local: +x = toward the road, z = along it)
        // Ground (sidewalk top) is y 0.14, porch pad top 0.2; walls start at y -0.5 (sunk).

        /// <summary>A wall block plus its darker concrete foundation band (0.3 m showing above the sidewalk).</summary>
        private static void Wall(MeshBuilder b, Vector3 c, Vector3 size)
        {
            b.Box(WallG, c, size);
            b.Box("H_Found", new Vector3(c.x, -0.03f, c.z), new Vector3(size.x + 0.06f, 0.94f, size.z + 0.06f));   // y -0.5 .. 0.44
        }

        /// <summary>A framed window on a road-facing wall whose front is at x = fx: glass 0.06 m inside the frame, cross mullions, sill.</summary>
        private static void Window(MeshBuilder b, float fx, float y, float z, float w, float h, string frame = "Frame")
        {
            const float d = 0.09f;   // Frame depth off the wall.
            b.Box(frame, new Vector3(fx + d * 0.5f, y + h * 0.5f + 0.04f, z), new Vector3(d, 0.08f, w + 0.16f));
            b.Box(frame, new Vector3(fx + d * 0.5f, y - h * 0.5f - 0.04f, z), new Vector3(d, 0.08f, w + 0.16f));
            foreach (float s in new[] { -1f, 1f }) b.Box(frame, new Vector3(fx + d * 0.5f, y, z + s * (w * 0.5f + 0.04f)), new Vector3(d, h, 0.08f));
            b.Box(GlassG, new Vector3(fx + 0.02f, y, z), new Vector3(0.02f, h, w));                  // Front at fx + 0.03 = 0.06 behind the frame.
            b.Box(frame, new Vector3(fx + 0.045f, y, z), new Vector3(0.03f, h, 0.035f));              // Cross mullions.
            b.Box(frame, new Vector3(fx + 0.045f, y, z), new Vector3(0.03f, 0.035f, w));
            b.Box(frame, new Vector3(fx + 0.1f, y - h * 0.5f - 0.1f, z), new Vector3(0.16f, 0.05f, w + 0.26f));   // Sill.
        }

        /// <summary>The same on a side wall facing +z whose face is at z = fz.</summary>
        private static void SideWindow(MeshBuilder b, float x, float y, float fz, float w, float h, string frame)
        {
            const float d = 0.09f;
            b.Box(frame, new Vector3(x, y + h * 0.5f + 0.04f, fz + d * 0.5f), new Vector3(w + 0.16f, 0.08f, d));
            b.Box(frame, new Vector3(x, y - h * 0.5f - 0.04f, fz + d * 0.5f), new Vector3(w + 0.16f, 0.08f, d));
            foreach (float s in new[] { -1f, 1f }) b.Box(frame, new Vector3(x + s * (w * 0.5f + 0.04f), y, fz + d * 0.5f), new Vector3(0.08f, h, d));
            b.Box(GlassG, new Vector3(x, y, fz + 0.02f), new Vector3(w, h, 0.02f));
            b.Box(frame, new Vector3(x, y, fz + 0.045f), new Vector3(0.035f, h, 0.03f));
            b.Box(frame, new Vector3(x, y, fz + 0.045f), new Vector3(w, 0.035f, 0.03f));
        }

        /// <summary>A door set back between jambs and a lintel (reads as recessed), on a wall whose front is at x = fx.</summary>
        private static void Door(MeshBuilder b, float fx, float z, float y0, float w, float h, float recess = 0.18f, string trim = "Frame")
        {
            foreach (float s in new[] { -1f, 1f })
                b.Box(trim, new Vector3(fx + recess * 0.5f, y0 + h * 0.5f, z + s * (w * 0.5f + 0.06f)), new Vector3(recess, h + 0.02f, 0.12f));
            b.Box(trim, new Vector3(fx + recess * 0.5f, y0 + h + 0.07f, z), new Vector3(recess, 0.14f, w + 0.24f));
            b.Box(DoorG, new Vector3(fx + 0.02f, y0 + h * 0.5f, z), new Vector3(0.04f, h, w));
        }

        /// <summary>Pitched roof, ridge along z, meeting at x = cx (depth / width include the overhang), with off-white eave strips.</summary>
        private static void Gable(MeshBuilder b, float cx, float cz, float baseY, float depth, float width, float height)
        {
            b.Wedge("H_Roof", new Vector3(cx - depth * 0.5f, baseY, cz), 90f, new Vector3(width, height, depth * 0.5f));
            b.Wedge("H_Roof", new Vector3(cx + depth * 0.5f, baseY, cz), -90f, new Vector3(width, height, depth * 0.5f));
            foreach (float s in new[] { -1f, 1f }) Eave(b, cx + s * depth * 0.5f, baseY, cz, width);
        }

        /// <summary>A thin off-white fascia strip along a roof edge at x, height y, running along z.</summary>
        private static void Eave(MeshBuilder b, float x, float y, float cz, float length) =>
            b.Box("Frame", new Vector3(x, y - 0.05f, cz), new Vector3(0.08f, 0.16f, length + 0.02f));

        // ------------------------------------------------------------------ the 6 styles (front wall at x 1.5)

        private static void SuburbanGable(MeshBuilder b)   // A
        {
            Wall(b, new Vector3(0f, 1.2f, 0f), new Vector3(3f, 3.4f, 3.6f));
            Gable(b, 0f, 0f, 2.9f, 3.6f, 4f, 1.4f);
            b.Box("H_Found", new Vector3(-0.6f, 3.9f, 1.2f), new Vector3(0.5f, 1.4f, 0.5f));          // Chimney.
            b.Box("H_Roof", new Vector3(2f, 2.4f, 0f), new Vector3(1.1f, 0.1f, 2.4f));                // Porch roof...
            Eave(b, 2.55f, 2.42f, 0f, 2.4f);
            foreach (float s in new[] { -1.1f, 1.1f }) b.Box("Frame", new Vector3(2.45f, 1.25f, s), new Vector3(0.12f, 2.3f, 0.12f));   // ...on 2 posts.
            Door(b, 1.5f, 0f, 0.2f, 0.95f, 1.95f);
            Window(b, 1.5f, 1.55f, -1.28f, 0.62f, 0.9f);
            Window(b, 1.5f, 1.55f, 1.28f, 0.62f, 0.9f);
        }

        private static void Colonial(MeshBuilder b)   // B
        {
            Wall(b, new Vector3(-0.1f, 2.45f, 0f), new Vector3(3.2f, 5.9f, 3.6f));
            b.Box("H_Trim", new Vector3(-0.1f, 0.62f, 0f), new Vector3(3.28f, 0.36f, 3.68f));        // Dark base band above the foundation.
            b.Box("Frame", new Vector3(-0.1f, 2.85f, 0f), new Vector3(3.26f, 0.12f, 3.66f));         // Floor band.
            Gable(b, -0.1f, 0f, 5.4f, 3.7f, 4f, 1.2f);
            Door(b, 1.55f, 0f, 0.2f, 0.95f, 2f);
            b.Wedge("H_Roof", new Vector3(2.3f, 2.3f, 0f), -90f, new Vector3(1.5f, 0.35f, 0.75f));    // Sloped awning.
            Eave(b, 2.3f, 2.3f, 0f, 1.5f);
            foreach (float s in new[] { -1.2f, 1.2f }) Window(b, 1.5f, 1.7f, s, 0.62f, 0.95f);
            foreach (float s in new[] { -1.2f, 0f, 1.2f }) Window(b, 1.5f, 4.1f, s, 0.62f, 1f);
        }

        private static void ModernFlat(MeshBuilder b)   // C
        {
            Wall(b, new Vector3(-0.1f, 1.2f, 0f), new Vector3(3.2f, 3.4f, 3.6f));
            Wall(b, new Vector3(-0.6f, 3.75f, -0.4f), new Vector3(2.4f, 1.7f, 2.8f));   // Stepped-back upper box.
            b.Box("H_Roof", new Vector3(0.05f, 2.97f, 0f), new Vector3(3.5f, 0.16f, 3.9f));          // Overhanging flat roofs...
            b.Box("H_Roof", new Vector3(-0.6f, 4.68f, -0.4f), new Vector3(2.7f, 0.16f, 3.1f));
            Eave(b, 1.8f, 3.02f, 0f, 3.9f);                                                          // ...with off-white fascias.
            Eave(b, 0.75f, 4.73f, -0.4f, 3.1f);
            Window(b, 1.5f, 1.55f, 1.15f, 1.1f, 1.6f, "Rail");             // Big corner window: front...
            SideWindow(b, 0.9f, 1.55f, 1.8f, 1f, 1.6f, "Rail");            // ...wrapping round the side.
            Window(b, 0.6f, 3.75f, -0.4f, 1.6f, 0.8f, "Rail");
            for (int i = 0; i < 5; i++)                                     // Vertical wood slats beside the door.
                b.Box("H_Wood", new Vector3(1.53f, 1.35f, -0.7f - i * 0.18f), new Vector3(0.06f, 2.3f, 0.1f));
            Door(b, 1.5f, 0f, 0.2f, 0.95f, 2.1f, trim: "Rail");
            b.Box("PorchLight", new Vector3(1.56f, 2.25f, 0.62f), new Vector3(0.08f, 0.2f, 0.12f));
        }

        private static void Bungalow(MeshBuilder b)   // D
        {
            Wall(b, new Vector3(-0.2f, 0.95f, 0f), new Vector3(3.4f, 2.9f, 3.9f));
            b.Wedge("H_Roof", new Vector3(-2.2f, 2.4f, 0f), 90f, new Vector3(4.3f, 0.9f, 2f));      // Back slope...
            b.Wedge("H_Roof", new Vector3(2.6f, 2.4f, 0f), -90f, new Vector3(4.3f, 0.9f, 2.8f));    // ...and the long front one over a deep porch.
            Eave(b, -2.2f, 2.4f, 0f, 4.3f);
            Eave(b, 2.6f, 2.4f, 0f, 4.3f);
            foreach (float s in new[] { -1.65f, 1.65f }) b.Box("Frame", new Vector3(2.45f, 1.25f, s), new Vector3(0.2f, 2.3f, 0.2f));
            Door(b, 1.5f, 0f, 0.2f, 0.95f, 1.9f);
            foreach (float s in new[] { -1.2f, 1.2f })
            {
                Window(b, 1.5f, 1.4f, s, 0.6f, 0.9f);
                foreach (float o in new[] { -0.47f, 0.47f }) b.Box("H_Trim", new Vector3(1.53f, 1.4f, s + o), new Vector3(0.05f, 1f, 0.26f));   // Shutters.
            }
            b.Box("H_Trim", new Vector3(2f, 0.35f, -1.45f), new Vector3(0.5f, 0.42f, 0.85f));      // Planter box...
            b.Box("Plants", new Vector3(2f, 0.66f, -1.45f), new Vector3(0.42f, 0.22f, 0.75f));     // ...and what's in it.
        }

        private static void SplitLevel(MeshBuilder b)   // E
        {
            Wall(b, new Vector3(0.1f, 0.9f, -1.125f), new Vector3(3f, 2.8f, 1.55f));     // Garage, a step forward...
            Wall(b, new Vector3(-0.15f, 1.55f, 0.775f), new Vector3(3.2f, 4.1f, 2.25f)); // ...and the taller main part.
            Gable(b, 0.1f, -1.125f, 2.3f, 3.4f, 1.85f, 0.55f);
            Gable(b, -0.15f, 0.775f, 3.6f, 3.6f, 2.55f, 0.75f);
            for (int i = 0; i < 3; i++)   // Stepped garage door panels (the lowest sticks out most).
                b.Box("Frame", new Vector3(1.69f - i * 0.03f, 0.74f + i * 0.45f, -1.125f), new Vector3(0.05f, 0.42f, 1.25f));
            b.Box("H_Trim", new Vector3(1.65f, 2.08f, -1.125f), new Vector3(0.1f, 0.12f, 1.45f));
            b.Box("H_Found", new Vector3(1.85f, 0.3f, 0.5f), new Vector3(0.3f, 0.2f, 1f));   // 2 concrete steps...
            b.Box("H_Found", new Vector3(1.6f, 0.4f, 0.5f), new Vector3(0.25f, 0.4f, 1f));
            Door(b, 1.45f, 0.5f, 0.6f, 0.9f, 1.9f);                                          // ...up to the raised entry.
            Window(b, 1.45f, 2.8f, 1.35f, 0.7f, 0.8f);
            Window(b, 1.45f, 1.5f, 1.45f, 0.55f, 0.9f);
        }

        private static void Townhouse(MeshBuilder b)   // F
        {
            Wall(b, new Vector3(-0.3f, 2.55f, 0f), new Vector3(3.6f, 6.1f, 3f));
            b.Box("H_Trim", new Vector3(-0.3f, 5.72f, 0f), new Vector3(3.7f, 0.24f, 3.1f));         // Parapet...
            Eave(b, 1.56f, 5.6f, 0f, 3.1f);                                                         // ...with a pale cornice.
            Door(b, 1.5f, 0f, 0.2f, 0.95f, 2.2f, recess: 0.35f, trim: "H_Wood");
            b.Box("H_Trim", new Vector3(1.72f, 2.62f, 0f), new Vector3(0.45f, 0.08f, 1.3f));        // Canopy.
            foreach (float s in new[] { -1f, 1f })
            {
                Window(b, 1.5f, 1.35f, s, 0.42f, 1.5f, "H_Wood");
                Window(b, 1.5f, 4.05f, s, 0.42f, 1.4f, "H_Wood");
            }
            Window(b, 1.5f, 4.05f, 0f, 0.8f, 1.6f, "H_Wood");                                       // French window behind...
            b.Box("Rail", new Vector3(1.68f, 3.2f, 0f), new Vector3(0.36f, 0.07f, 1.2f));           // ...a Juliet balcony.
            b.Box("Rail", new Vector3(1.84f, 3.85f, 0f), new Vector3(0.04f, 0.04f, 1.2f));
            for (int i = -2; i <= 2; i++) b.Box("Rail", new Vector3(1.84f, 3.52f, i * 0.28f), new Vector3(0.03f, 0.62f, 0.03f));
        }
    }
}
