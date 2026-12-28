using System.Collections.Generic;
using System.IO;
using DeliveryDriver.Core;
using DeliveryDriver.Player;
using DeliveryDriver.Track;
using DeliveryDriver.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Generates the greybox test scene from code: URP setup, physics layers, the 3 TrackTheme
    /// assets (only if missing, so your Inspector tuning is never overwritten), and a 1.2 km
    /// 3-lane test track with obstacles, ramps, a hill and a rideable truck.
    ///
    /// Menu: Delivery Driver > Build Greybox Scene.
    /// Headless: Unity.exe -batchmode -quit -projectPath ... -executeMethod DeliveryDriver.EditorTools.GreyboxBuilder.BuildBatch
    /// Re-running replaces the scene, so hand edits to Greybox_Runner.unity get lost (copy it first).
    /// </summary>
    public static class GreyboxBuilder
    {
        private const string Root = "Assets/_Game";
        private const string ScenePath = Root + "/Scenes/Greybox_Runner.unity";
        private const string ThemeFolder = Root + "/ScriptableObjects/Themes";

        private const float LaneWidth = 2.5f;
        private const float RoadWidth = 9f;
        private const float LoopLength = 1200f;

        private static int groundLayer, obstacleLayer, playerLayer;
        private static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        private static readonly List<Renderer> groundRenderers = new List<Renderer>();
        private static readonly List<Renderer> lineRenderers = new List<Renderer>();

        [MenuItem("Delivery Driver/Build Greybox Scene")]
        public static void BuildMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Delivery Driver", "Stop Play mode first, then rebuild the greybox scene.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void BuildBatch()
        {
            Build();
            Debug.Log("[DeliveryDriver] Greybox scene built OK.");
        }

        private static void Build()
        {
            mats.Clear(); groundRenderers.Clear(); lineRenderers.Clear();
            foreach (var f in new[] { "Scenes", "Materials", "Prefabs", "Settings", "ScriptableObjects/Themes", "Art" })
                EnsureFolder($"{Root}/{f}");

            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.productName = "Delivery Driver";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            SetupUrp();
            SetupLayers();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Made AFTER NewScene: opening a scene unloads unreferenced fresh assets, which nulled the references.
            MainStreet(); Frostbite(); ZeroG();
            AssetDatabase.SaveAssets();
            var themes = new[]
            {
                AssetDatabase.LoadAssetAtPath<TrackTheme>($"{ThemeFolder}/MainStreet.asset"),
                AssetDatabase.LoadAssetAtPath<TrackTheme>($"{ThemeFolder}/FrostbiteBoulevard.asset"),
                AssetDatabase.LoadAssetAtPath<TrackTheme>($"{ThemeFolder}/ZeroGStripMall.asset"),
            };

            // ---- Light
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.8f, 0.8f, 0.8f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.55f, 0.55f);
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.3f, 0.3f);
            RenderSettings.skybox = null;

            // ---- Track
            var track = new GameObject("Track").transform;
            var obstacles = new GameObject("Obstacles").transform;
            BuildRoad(track);
            BuildSetPieces(track, obstacles);
            BuildObstacleRows(obstacles, 80f, 280f, 24f, 1234);
            BuildObstacleRows(obstacles, 640f, 1150f, 22f, 5678);

            // ---- Run (speed + test harness)
            var run = new GameObject("Run");
            var speed = run.AddComponent<RunSpeed>();

            // ---- Player
            var player = BuildPlayer(speed, themes[0]);

            // ---- Camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            float sky = themes[0].skyColor.grayscale;
            cam.backgroundColor = new Color(sky, sky, sky);
            cam.farClipPlane = 450f;
            cam.nearClipPlane = 0.2f;
            camGo.transform.position = new Vector3(0f, 3.4f, -6.8f);
            var chase = camGo.AddComponent<ChaseCamera>();
            Set(chase, "player", player);
            Set(chase, "runSpeed", speed);

            var tester = run.AddComponent<GreyboxRunTester>();
            Set(tester, "player", player);
            Set(tester, "runSpeed", speed);
            Set(tester, "viewCamera", cam);
            Set(tester, "obstaclesRoot", obstacles);
            SetArray(tester, "groundRenderers", groundRenderers.ToArray());
            SetArray(tester, "laneLineRenderers", lineRenderers.ToArray());
            SetArray(tester, "themes", themes);
            Set(tester, "loopLength", LoopLength);

            var hud = run.AddComponent<GreyboxDebugHud>();
            Set(hud, "tester", tester);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
        }

        // =====================================================================
        // Themes (created once; edit the assets freely afterwards)
        // =====================================================================

        private static TrackTheme MainStreet() => LoadOrCreateTheme("MainStreet", t =>
        {
            t.themeId = "main_street";
            t.displayName = "Main Street";
            t.subtitle = "Cape & Collaterals";
            t.mechanicName = "Punch Through";
            t.mechanicDescription = "Hero-grade barriers block every lane. They can't be jumped, slid under or dodged: punch through them (E).";
            t.unlockedByDefault = true;
            t.unlockCost = 0;
            t.movement.abilities = ThemeAbility.Punch;
            t.groundColor = new Color(0.27f, 0.27f, 0.3f);
            t.laneLineColor = new Color(1f, 0.92f, 0.6f);
            t.skyColor = new Color(0.58f, 0.74f, 0.92f);
            t.fogColor = new Color(0.7f, 0.8f, 0.92f);
            t.fogDensity = 0.006f;
        });

        private static TrackTheme Frostbite() => LoadOrCreateTheme("FrostbiteBoulevard", t =>
        {
            t.themeId = "frostbite_boulevard";
            t.displayName = "Frostbite Boulevard";
            t.subtitle = "Perma-Waxed";
            t.mechanicName = "Slippery Momentum";
            t.mechanicDescription = "Lane changes are slower and slide past the lane before settling. Steer early.";
            t.unlockCost = 500;
            t.movement.laneChangeTimeMultiplier = 1.9f;
            t.movement.overrideLaneDamping = true;
            t.movement.laneDamping = 0.5f;
            t.groundColor = new Color(0.78f, 0.9f, 0.97f);
            t.laneLineColor = new Color(0.35f, 0.6f, 0.85f);
            t.skyColor = new Color(0.82f, 0.9f, 0.97f);
            t.fogColor = new Color(0.9f, 0.95f, 1f);
            t.fogDensity = 0.012f;
        });

        private static TrackTheme ZeroG() => LoadOrCreateTheme("ZeroGStripMall", t =>
        {
            t.themeId = "zero_g_strip_mall";
            t.displayName = "Zero-G Strip Mall";
            t.subtitle = "Orbit & Overcharge";
            t.mechanicName = "High-Float Leap";
            t.mechanicDescription = "About twice the jump height, long hang time, slow descent.";
            t.unlockCost = 1000;
            t.movement.jumpHeightMultiplier = 2f;
            t.movement.airtimeMultiplier = 1.7f;
            t.movement.fallGravityMultiplier = 0.45f;
            t.movement.maxFallSpeedMultiplier = 0.5f;
            t.groundColor = new Color(0.35f, 0.3f, 0.45f);
            t.laneLineColor = new Color(0.4f, 1f, 0.9f);
            t.skyColor = new Color(0.04f, 0.03f, 0.1f);
            t.fogColor = new Color(0.08f, 0.05f, 0.18f);
            t.fogDensity = 0.004f;
        });

        private static TrackTheme LoadOrCreateTheme(string file, System.Action<TrackTheme> init)
        {
            string path = $"{ThemeFolder}/{file}.asset";
            var t = AssetDatabase.LoadAssetAtPath<TrackTheme>(path);
            if (t != null) return t;
            t = ScriptableObject.CreateInstance<TrackTheme>();
            init(t);
            AssetDatabase.CreateAsset(t, path);
            return t;
        }

        // =====================================================================
        // Track pieces
        // =====================================================================

        private static void BuildRoad(Transform parent)
        {
            var road = new GameObject("Road").transform;
            road.SetParent(parent);
            const float seg = 50f;
            for (float z = -50f; z < LoopLength + 150f; z += seg)
            {
                // Under the plateau the road still exists; the plateau just sits on it.
                var g = Box($"Road_{z:0}", road, new Vector3(0f, -0.5f, z + seg * 0.5f), new Vector3(RoadWidth, 1f, seg), "Road", groundLayer);
                groundRenderers.Add(g.GetComponent<Renderer>());
                foreach (float x in new[] { -LaneWidth * 0.5f, LaneWidth * 0.5f })
                {
                    var line = Box("LaneLine", road, new Vector3(x, 0.01f, z + seg * 0.5f), new Vector3(0.08f, 0.02f, seg - 1.5f), "LaneLine", 0, collider: false);
                    lineRenderers.Add(line.GetComponent<Renderer>());
                }
                foreach (float x in new[] { -RoadWidth * 0.5f + 0.3f, RoadWidth * 0.5f - 0.3f })
                    Box("Curb", road, new Vector3(x, 0.12f, z + seg * 0.5f), new Vector3(0.6f, 0.25f, seg), "Curb", groundLayer);
            }
        }

        private static void BuildSetPieces(Transform track, Transform obstacles)
        {
            var pieces = new GameObject("SetPieces").transform;
            pieces.SetParent(track);
            float w = LaneWidth * 3f;

            // Overpass: ramp up, plateau, ramp down. Ramps are solid triangular wedges.
            Wedge("RampUp", pieces, 300f, 315f, 2.5f, 0f, w);
            Box("Plateau", pieces, new Vector3(0f, 1.25f, 347.5f), new Vector3(w, 2.5f, 65f), "Ramp", groundLayer);
            Wedge("RampDown", pieces, 395f, 380f, 2.5f, 0f, w);

            // Rolling hill: two wedges back to back.
            Wedge("HillUp", pieces, 450f, 475f, 1.8f, 0f, w);
            Wedge("HillDown", pieces, 500f, 475f, 1.8f, 0f, w);

            // Parked delivery truck in the centre lane with a loading ramp: ride it or dodge it.
            Wedge("TruckRamp", pieces, 560f, 572f, 2.2f, 0f, LaneWidth * 0.92f);
            var truck = Box("DeliveryTruck", obstacles, new Vector3(0f, 1.1f, 586f), new Vector3(LaneWidth * 0.92f, 2.2f, 28f), "Block", obstacleLayer);
            SetReason(truck.AddComponent<Obstacle>(), "Rear-ended a fellow courier");
        }

        private static void BuildObstacleRows(Transform parent, float from, float to, float spacing, int seed)
        {
            var rng = new System.Random(seed);
            int row = 0;
            for (float z = from; z <= to; z += spacing, row++)
            {
                if (row % 5 == 4)
                {
                    // Full-width hero barrier: the Punch Through check.
                    var wall = Box($"BreakableBarrier_{z:0}", parent, new Vector3(0f, 2.5f, z), new Vector3(LaneWidth * 3f + 0.6f, 5f, 0.6f), "Breakable", obstacleLayer);
                    SetReason(wall.AddComponent<BreakableBarrier>(), "Failed to punch through a load-bearing plot device");
                    continue;
                }

                int[] kinds = new int[3];   // 0 empty, 1 low (jump), 2 high (slide), 3 block (dodge)
                for (int lane = 0; lane < 3; lane++)
                {
                    double r = rng.NextDouble();
                    kinds[lane] = r < 0.35 ? 0 : r < 0.55 ? 1 : r < 0.75 ? 2 : 3;
                }
                if (kinds[0] == 3 && kinds[1] == 3 && kinds[2] == 3) kinds[rng.Next(3)] = 0;

                for (int lane = 0; lane < 3; lane++)
                {
                    float x = (lane - 1) * LaneWidth;
                    float bw = LaneWidth * 0.88f;
                    switch (kinds[lane])
                    {
                        case 1:
                            SetReason(Box("LowBarrier", parent, new Vector3(x, 0.45f, z), new Vector3(bw, 0.9f, 0.4f), "Low", obstacleLayer).AddComponent<Obstacle>(),
                                "Tripped over a barrier rated for ankles");
                            break;
                        case 2:
                            SetReason(Box("HighSign", parent, new Vector3(x, 1.1f + 1.45f, z), new Vector3(bw, 2.9f, 0.3f), "High", obstacleLayer).AddComponent<Obstacle>(),
                                "Read the 'DUCK' sign with your face");
                            foreach (float px in new[] { x - bw * 0.5f, x + bw * 0.5f })
                                Box("SignPost", parent, new Vector3(px, 0.55f, z), new Vector3(0.12f, 1.1f, 0.12f), "High", 0, collider: false);
                            break;
                        case 3:
                            SetReason(Box("Block", parent, new Vector3(x, 1.5f, z), new Vector3(bw, 3f, 4f), "Block", obstacleLayer).AddComponent<Obstacle>(),
                                "Attempted to deliver through a solid object");
                            break;
                    }
                }
            }
        }

        private static PlayerController BuildPlayer(RunSpeed speed, TrackTheme theme)
        {
            var go = new GameObject("Player") { layer = playerLayer };
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.slopeLimit = 50f;
            cc.stepOffset = 0.35f;
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;
            go.transform.position = new Vector3(0f, 0.05f, 0f);

            var visual = new GameObject("VisualRoot").transform;
            visual.SetParent(go.transform, false);
            // Greybox driver: boxes only.
            Prim(PrimitiveType.Cube, "Legs", visual, new Vector3(0f, 0.4f, 0f), new Vector3(0.55f, 0.8f, 0.35f), "Driver");
            Prim(PrimitiveType.Cube, "Torso", visual, new Vector3(0f, 1.15f, 0f), new Vector3(0.7f, 0.7f, 0.42f), "Driver");
            Prim(PrimitiveType.Cube, "Head", visual, new Vector3(0f, 1.65f, 0f), new Vector3(0.36f, 0.32f, 0.36f), "Cap");
            Prim(PrimitiveType.Cube, "CapBrim", visual, new Vector3(0f, 1.82f, 0.1f), new Vector3(0.42f, 0.06f, 0.56f), "Cap");
            Prim(PrimitiveType.Cube, "Package", visual, new Vector3(0f, 1.1f, 0.42f), new Vector3(0.55f, 0.45f, 0.45f), "Package");

            var pc = go.AddComponent<PlayerController>();
            Set(pc, "runSpeed", speed);
            Set(pc, "visualRoot", visual);
            Set(pc, "startingTheme", theme);
            SetMask(pc, "groundMask", (1 << groundLayer) | (1 << obstacleLayer));
            SetMask(pc, "punchMask", 1 << obstacleLayer);
            return pc;
        }

        // =====================================================================
        // Geometry helpers
        // =====================================================================

        private static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, string mat, int layer, bool collider = true)
        {
            var go = Prim(PrimitiveType.Cube, name, parent, pos, size, mat, collider);
            go.layer = layer;   // Not marked static: the road gets per-theme tints via property blocks.
            return go;
        }

        private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, string mat, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = Mat(mat);
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>
        /// A solid triangular wedge (ramp) sitting on the road: height 0 at zLow, full height at zHigh.
        /// zHigh can be before zLow for a downward ramp.
        /// </summary>
        private static void Wedge(string name, Transform parent, float zLow, float zHigh, float height, float x, float width)
        {
            var go = new GameObject(name) { layer = groundLayer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(x, 0f, zLow);
            go.transform.localRotation = zHigh >= zLow ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            go.transform.localScale = new Vector3(width, height, Mathf.Abs(zHigh - zLow));
            Mesh mesh = WedgeMesh();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Mat("Ramp");
            var col = go.AddComponent<MeshCollider>();
            col.sharedMesh = mesh;
            col.convex = true;
        }

        /// <summary>Unit triangular prism: x -0.5..0.5, rises from y 0 at z 0 to y 1 at z 1. Saved as an asset.</summary>
        private static Mesh WedgeMesh()
        {
            const string path = Root + "/Art/GB_Wedge.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            Vector3 a = new Vector3(-0.5f, 0, 0), b = new Vector3(0.5f, 0, 0), c = new Vector3(0.5f, 0, 1), d = new Vector3(-0.5f, 0, 1);
            Vector3 e = new Vector3(-0.5f, 1, 1), f = new Vector3(0.5f, 1, 1);
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();

            // Each face gets its own vertices so the shading stays flat and crisp.
            void Face(Vector3 outward, params Vector3[] p)
            {
                Vector3 n = Vector3.Cross(p[1] - p[0], p[2] - p[0]).normalized;
                if (Vector3.Dot(n, outward) < 0f) { System.Array.Reverse(p); n = -n; }
                int start = verts.Count;
                foreach (var v in p) { verts.Add(v); norms.Add(n); }
                for (int i = 1; i < p.Length - 1; i++) { tris.Add(start); tris.Add(start + i); tris.Add(start + i + 1); }
            }

            Face(Vector3.down, a, b, c, d);                          // bottom
            Face(Vector3.forward, d, c, f, e);                       // tall back face
            Face(new Vector3(0, 1, -1), a, b, f, e);                 // slope (the driving surface)
            Face(Vector3.left, a, d, e);                             // left triangle
            Face(Vector3.right, b, c, f);                            // right triangle

            var mesh = new Mesh { name = "GB_Wedge" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static Material Mat(string name)
        {
            if (mats.TryGetValue(name, out var m)) return m;
            string path = $"{Root}/Materials/GB_{name}.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            // Greybox palette: white and greys only, no textures. Shades still tell obstacles apart.
            float g = name switch
            {
                "Road" => 0.85f,        // Tinted (grey) per theme at runtime.
                "LaneLine" => 1f,
                "Curb" => 0.6f,
                "Ramp" => 0.7f,
                "Low" => 0.95f,         // jump over: near-white, low
                "High" => 1f,           // slide under: white sign on posts
                "Block" => 0.22f,       // dodge: dark grey
                "Breakable" => 0.8f,    // punch: light grey full-width wall
                "Driver" => 0.2f,
                "Cap" => 0.45f,
                "Package" => 0.8f,
                _ => 0.5f,
            };
            m.SetColor("_BaseColor", new Color(g, g, g));
            m.SetTexture("_BaseMap", null);
            m.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(m);
            mats[name] = m;
            return m;
        }

        // =====================================================================
        // Project setup
        // =====================================================================

        private static void SetupUrp()
        {
            string rendererPath = $"{Root}/Settings/DeliveryDriver_URP_Renderer.asset";
            string assetPath = $"{Root}/Settings/DeliveryDriver_URP.asset";
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (asset == null)
            {
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
                if (renderer == null)
                {
                    renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                    AssetDatabase.CreateAsset(renderer, rendererPath);
                    var post = AssetDatabase.LoadAssetAtPath<Object>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                    if (post != null)
                    {
                        var so = new SerializedObject(renderer);
                        var p = so.FindProperty("postProcessData");
                        if (p != null) { p.objectReferenceValue = post; so.ApplyModifiedPropertiesWithoutUndo(); }
                    }
                }
                asset = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(asset, assetPath);
                var aso = new SerializedObject(asset);
                SetIfExists(aso, "m_ShadowDistance", 60f);
                SetIfExists(aso, "m_ShadowCascadeCount", 1);
                SetIfExists(aso, "m_MSAA", 2);
                aso.ApplyModifiedPropertiesWithoutUndo();
            }
            GraphicsSettings.defaultRenderPipeline = asset;
            QualitySettings.renderPipeline = null;
            AssetDatabase.SaveAssets();
        }

        private static void SetupLayers()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            string[] wanted = { "Ground", "Obstacle", "Player", "Pickup" };
            for (int i = 0; i < wanted.Length; i++) layers.GetArrayElementAtIndex(8 + i).stringValue = wanted[i];
            tm.ApplyModifiedPropertiesWithoutUndo();
            groundLayer = 8; obstacleLayer = 9; playerLayer = 10;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // =====================================================================
        // Inspector-field helpers (private [SerializeField]s are set through SerializedObject)
        // =====================================================================

        private static void SetReason(Obstacle o, string reason) => Set(o, "crashReason", reason);

        private static void Set(Object target, string prop, object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(prop);
            if (p == null) { Debug.LogError($"[DeliveryDriver] {target.GetType().Name}.{prop} not found"); return; }
            switch (value)
            {
                case Object o: p.objectReferenceValue = o; break;
                case float f: p.floatValue = f; break;
                case int i: p.intValue = i; break;
                case bool b: p.boolValue = b; break;
                case string s: p.stringValue = s; break;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetMask(Object target, string prop, int mask)
        {
            var so = new SerializedObject(target);
            so.FindProperty(prop).intValue = mask;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray<T>(Object target, string prop, T[] values) where T : Object
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(prop);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetIfExists(SerializedObject so, string prop, float v)
        {
            var p = so.FindProperty(prop);
            if (p == null) return;
            if (p.propertyType == SerializedPropertyType.Integer || p.propertyType == SerializedPropertyType.Enum) p.intValue = (int)v;
            else p.floatValue = v;
        }
    }
}
