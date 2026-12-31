using System.Collections.Generic;
using DeliveryDriver.Track;
using UnityEditor;
using UnityEngine;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Roadside decorations from Art/Props (made by Tools/prepare_props.py): street lights with wires, trees with
    /// grass at their base, fire hydrants, benches and parked bikes / motorbikes. Scenery ONLY: no colliders,
    /// Default layer, on the sidewalk (|x| 5.6..6.9), never in a lane.
    ///
    /// Two bands per side so nothing overlaps: the CURB band (|x| 5.65: street lights, hydrants, the
    /// mailboxes) and the INNER band (|x| 6.45: benches, bikes, trees, the shop porches).
    /// Street lights stand every 20 m (left at z 0 / 20, right at z 20 / 40, wire toward the other), so the
    /// wires run on unbroken from chunk to chunk. Missing models are simply skipped.
    /// </summary>
    public static partial class DevMapBuilder
    {
        private const string PropDir = Root + "/Art/Props";
        private const float CurbBandX = 5.65f, InnerBandX = 6.45f, TreeX = 6.5f;
        private static bool? propsFlipped;

        private static GameObject PropModel(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{PropDir}/Prop_{name}.glb");

        /// <summary>
        /// The models face the road from the LEFT sidewalk (+X) with the street light's wire running +Z, if the
        /// glTF importer maps axes the way prepare_props.py assumes. Checked once on the street light: if its wire
        /// runs -Z instead, every prop is turned 180 degrees.
        /// </summary>
        private static bool PropsFlipped
        {
            get
            {
                if (propsFlipped.HasValue) return propsFlipped.Value;
                var model = PropModel("StreetLight");
                if (model == null) return false;
                var tmp = (GameObject)Object.Instantiate(model);
                tmp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rs = tmp.GetComponentsInChildren<Renderer>();
                Bounds b = rs.Length > 0 ? rs[0].bounds : default;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                Object.DestroyImmediate(tmp);
                propsFlipped = b.center.z < 0f;
                Debug.Log($"[DevMapBuilder] Props: wire runs {(propsFlipped.Value ? "-Z (turning props 180)" : "+Z")}.");
                return propsFlipped.Value;
            }
        }

        /// <param name="yaw">0 = as authored for the LEFT sidewalk (facing +X, the road).</param>
        private static GameObject PlaceProp(Transform parent, string name, Vector3 localPos, float yaw, bool shadows)
        {
            var model = PropModel(name);
            if (model == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "Prop_" + name;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw + (PropsFlipped ? 180f : 0f), 0f);
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            foreach (var anim in go.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(anim);
            foreach (var anim in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(anim);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = true;
            }
            go.AddComponent<StreetProp>();
            return go;
        }

        /// <summary>Random free spot in a band (z, half-length), or NaN. Keeps 0.15 m between props.</summary>
        private static float FreeSpot(List<Vector2> band, float half, System.Random rng)
        {
            var spots = new List<float>();
            for (float z = 1f + half; z <= ChunkLength - 1f - half; z += 0.25f)
            {
                bool ok = true;
                foreach (var o in band) if (Mathf.Abs(z - o.x) < half + o.y + 0.15f) { ok = false; break; }
                if (ok) spots.Add(z);
            }
            if (spots.Count == 0) return float.NaN;
            float pick = spots[rng.Next(spots.Count)];
            band.Add(new Vector2(pick, half));
            return pick;
        }

        /// <summary>Decorations along both sidewalks. Called by Houses() with the same house positions.</summary>
        private static void StreetProps(Chunk c, float[] houseZ, bool dense)
        {
            if (PropModel("StreetLight") == null && PropModel("Hydrant") == null) return;
            var rng = new System.Random(StableHash(c.Name) ^ 0x5bd1e995);
            string[] trees = { "Tree_A", "Tree_B", "Tree_C" };
            foreach (int side in new[] { -1, 1 })
            {
                float s = side < 0 ? 1f : -1f;   // House-local +z -> world z (the right side is turned 180).
                float faceRoad = side < 0 ? 0f : 180f;
                var curb = new List<Vector2>();
                var inner = new List<Vector2>();
                foreach (float z in houseZ)
                {
                    curb.Add(new Vector2(z + s * 1.3f, 0.3f));   // Mailbox.
                    inner.Add(new Vector2(z, 1.0f));             // Porch / stoop.
                }

                // Street lights, every 20 m, the wire running toward the next pole.
                foreach (float z in side < 0 ? new[] { 0f, 20f } : new[] { 20f, 40f })
                {
                    PlaceProp(c.Geometry, "StreetLight", new Vector3(side * CurbBandX, CurbHeight, z), faceRoad, true);
                    curb.Add(new Vector2(z, 0.3f));
                }

                // Trees between the buildings (where the box trees used to be), grass round their base.
                if (!dense && PropModel(trees[0]) != null)
                    foreach (float hz in houseZ)
                    {
                        float z = hz + s * 4f;
                        if (z < 1f || z > ChunkLength - 1f) continue;   // The next chunk plants that one.
                        PlaceProp(c.Geometry, trees[rng.Next(trees.Length)], new Vector3(side * TreeX, CurbHeight, z), rng.Next(360), true);
                        PlaceProp(c.Geometry, "Grass", new Vector3(side * TreeX, CurbHeight - 0.05f, z), rng.Next(360), false);
                        inner.Add(new Vector2(z, 0.9f));
                    }

                // A fire hydrant on the curb most of the time.
                if (rng.NextDouble() < 0.75)
                {
                    float z = FreeSpot(curb, 0.25f, rng);
                    if (!float.IsNaN(z)) PlaceProp(c.Geometry, "Hydrant", new Vector3(side * CurbBandX, CurbHeight, z), rng.Next(360), false);
                }

                // Benches facing the road and parked bikes along it. The 60k-triangle bicycle is the rarest.
                int count = dense ? 1 : 2;
                for (int i = 0; i < count; i++)
                {
                    double roll = rng.NextDouble();
                    string kind = roll < 0.35 ? "Bench" : roll < 0.6 ? "RetroBike" : roll < 0.85 ? "Harley" : "Bike";
                    float half = kind == "Bench" ? 0.8f : kind == "Harley" ? 1.15f : 0.9f;
                    float z = FreeSpot(inner, half, rng);
                    if (float.IsNaN(z)) continue;
                    float yaw = kind == "Bench" ? faceRoad : rng.Next(2) * 180f + (rng.Next(2) == 0 ? -4f : 4f);   // Bikes along the curb.
                    PlaceProp(c.Geometry, kind, new Vector3(side * InnerBandX, CurbHeight, z), yaw, kind == "Bench");
                }

                // People out on the street: 1-2 per side (0-1 on busy shop rows), between the curb and the porches,
                // clear of the benches / bikes / porches. Rigged + Mixamo-animated (Art/People) when they're in the
                // project: some stroll up and down the sidewalk, the rest stand idling, chatting (facing up or down
                // the street) or waving at you from the curb. Else the static Prop_Person_* models.
                if (PropModel(People[0]) != null || AssetDatabase.LoadAssetAtPath<GameObject>($"{PeopleDir}/Person_{PeopleVariants[0]}_Rigged.fbx") != null)
                {
                    int n = dense ? rng.Next(2) : 1 + rng.Next(2);
                    for (int i = 0; i < n; i++)
                    {
                        float z = FreeSpot(inner, 0.35f, rng);
                        if (float.IsNaN(z)) continue;
                        int v = rng.Next(PeopleVariants.Length);
                        double roll = rng.NextDouble();
                        string state = roll < 0.3 ? "Walk" : roll < 0.6 ? "Idle" : roll < 0.82 ? "Talk" : "Wave";
                        float along = rng.Next(2) == 0 ? 90f : -90f;   // Up or down the street.
                        float yaw = state == "Walk" ? along
                            : state == "Wave" ? faceRoad + rng.Next(-20, 21)                                 // At you.
                            : state == "Talk" ? along + rng.Next(-25, 26)
                            : rng.NextDouble() < 0.6 ? faceRoad + rng.Next(-30, 31) : along + rng.Next(-15, 16);
                        // Walkers keep to the path between the curb things and the porches, a few metres each way.
                        float x = state == "Walk" ? side * (InnerBandX - 0.5f) : side * (InnerBandX - 0.35f);
                        float range = state == "Walk" ? Mathf.Min(4f, Mathf.Min(z - 2f, ChunkLength - 2f - z)) : 0f;
                        if (state == "Walk" && range < 1.5f) { state = "Idle"; range = 0f; x = side * (InnerBandX - 0.35f); }
                        var pos = new Vector3(x, CurbHeight, z);
                        if (PlacePerson(c.Geometry, PeopleVariants[v], pos, yaw, state, range) == null)
                            PlaceProp(c.Geometry, People[v], pos, state == "Walk" ? faceRoad : yaw, true);
                    }
                }
            }
        }

        /// <summary>Street extras: three men, two women, each in a different shirt colour.</summary>
        private static readonly string[] PeopleVariants = { "Man_A", "Man_B", "Man_C", "Woman_A", "Woman_B" };
        private static readonly string[] People = System.Array.ConvertAll(PeopleVariants, v => "Person_" + v);
    }
}
