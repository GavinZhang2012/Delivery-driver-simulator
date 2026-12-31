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
    /// Generates the greybox Dev Map from code:
    ///   - URP setup, physics layers, the 3 TrackTheme assets (only if missing, your tuning is kept)
    ///   - colour-coded dev materials (no textures)
    ///   - 9 handcrafted 40 m chunk prefabs in Prefabs/DevChunks
    ///   - Scenes/DevMap.unity with the player, chase camera, SegmentSpawner, run manager and HUD
    ///
    /// Menu: Delivery Driver > Build Dev Map.
    /// Headless: Unity.exe -batchmode -quit -projectPath ... -executeMethod DeliveryDriver.EditorTools.DevMapBuilder.BuildBatch
    /// Re-running overwrites the chunk prefabs and the scene, so copy any you hand-edit to a new name first.
    ///
    /// COLOUR GUIDE: grey = road, green = ramps/hills, blue = raised platforms, red = hazards,
    /// orange-red = punch walls, brown = packages, red = houses that need nothing, purple = houses waiting for a package. No gold/coin pickups:
    /// the only collectibles are deliveries, handed out one at a time by the DeliveryDirector.
    /// </summary>
    public static partial class DevMapBuilder
    {
        public const string Root = "Assets/_Game";
        public const string ScenePath = Root + "/Scenes/DevMap.unity";

        /// <summary>Bump when the generated content changes; the editor then regenerates it once (DevMapAutoOpen).</summary>
        public const int Version = 35;   // 35 = roadside props (Art/Props: street lights + wires, trees + grass, hydrants, benches, bikes). 34 = sharp skies: full 4K panorama skybox (no cubemap downsizing), small cubemap for reflections, less stretch + sharpen. 33 = 60 new chunks, 20 per map (DevMapBuilder.More.cs). 32 = skies remapped to their clear upper part (+ fog colours), solid sidewalks (0.35 m slab on a 3 m concrete base with a collider, out to x 20). 31 = denser: 0.55 s reaction spacing, Medium from 150 m / Hard from 500 m, breathers swapped 50%+ of the time, FillGaps puts a hurdle / duck sign in any 14 m+ empty stretch. 30 = linear EXR skies (the .hdr export was flattened), higher chase camera + lower blocks / duck signs / punch walls, 0.8 s reaction spacing, oncoming hop cars (taxis you jump onto) in 7 chunks + 3 intros. 29 = "Delivery Driver Simulator": How to Play screen, 2 gear upgrades in the shop (6 rows), rocket window 2 s, new controls text. 28 = HDRI skies per map (Art/Skies, matched fog / ambient / sun), snow + dark metal roads, gear timers (snowboard 3 s + 3 s cooldown, rocket = pad-only burst), parked cars to hop (5 chunks), random intros, slower speed ramp, wider reaction spacing. 27 = houses are the imported Tokyo shop buildings (Art/Buildings/TokyoBuildings.glb). 26 = house polish (shared meshes, recessed windows, foundations, eaves, street dressing), thinner fog, gear on E. 25 = 6 textured house styles (Houses.cs) + HouseVariant. 24 = more obstacles at the start (run intro chunks). 23 = Main Street PBR asphalt / sidewalk / curb strip, world-anchored ground UVs, force-field fix. 22 =golden-hour sun, Global Volume (ACES, contrast, bloom), LightingRig. 21 =gear always on, kicker walls/roofs, map intro chunks, fog, sun bias. 20 =narrow Frostbite kickers (+6 chunks), bolder +$. 19 =obstacle archetype colours, sidewalks, next-house beacon, rocket = speed only. 18 =HUD backings, packages on a collectable route, no miss banner. 17 =AudioManager. 16 =map abilities on E (snowboard, rocket) + cars + kickers. 15 =per-map chunk pools + 8 map-specific chunks (30 total). 14 =no lilac porch bands on the road + "+$N" side feed. 13 =slower speed ramp (0.3 m/s per 100 m, cap at ~6 km). 12 =~3x packages (auto package spots every 3 m per lane, 7-10 per chunk). 11 =13 pattern chunks (weave, rhythm, squeeze, oncoming van, breathers) + DifficultyRamp + Tip Shop + Settings + camera juice / tip popups. 10 =game loop UI (title, HUD, pause, Shift Terminated) + high scores. 9 = longer Espresso (7 s) + Drone (6 s). 8 = Mystery Parcels + power-ups. 7 = double packages. 2 = packages, houses, choice tunnel. 3 = no gold, matched deliveries. 4 = porch zone spans the whole road. 5 = dense packages. 6 = houses line the whole road (red = no package, purple = waiting).
        public const string VersionFile = "ProjectSettings/DeliveryDriver_DevMapVersion.txt";

        public static bool IsUpToDate =>
            File.Exists(ScenePath) && File.Exists(VersionFile) && File.ReadAllText(VersionFile).Trim() == Version.ToString();
        private const string LegacyScenePath = Root + "/Scenes/Greybox_Runner.unity";
        private const string ChunkFolder = Root + "/Prefabs/DevChunks";
        private const string ThemeFolder = Root + "/ScriptableObjects/Themes";

        private const float LaneWidth = 3f;
        private const float RoadWidth = 10.5f;
        private const float ChunkLength = 40f;
        private const float ObstacleWidth = 2.6f;

        private static int groundLayer, obstacleLayer, playerLayer, pickupLayer;
        private static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        [MenuItem("Delivery Driver/Build Dev Map", priority = 10)]
        public static void BuildMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Delivery Driver", "Stop Play mode first, then rebuild the Dev Map.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void BuildBatch()
        {
            Build();
            Debug.Log("[DeliveryDriver] Dev Map built OK.");
        }

        public static void Build()
        {
            mats.Clear();
            tinted.Clear();
            metalDecks.Clear();
            peopleControllerBuilt = false;
            buildings = null;
            foreach (var f in new[] { "Scenes", "Materials", "Prefabs/DevChunks", "Settings", "ScriptableObjects/Themes", "Art" })
                EnsureFolder($"{Root}/{f}");

            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.productName = "Delivery Driver Simulator";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            SetupUrp();
            SetupLayers();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (File.Exists(LegacyScenePath)) AssetDatabase.DeleteAsset(LegacyScenePath);
            foreach (var old in new[] { "DM_Tip", "DM_ItemBox" })   // Gold Tip / item-box markers were removed.
                if (File.Exists($"{Root}/Materials/{old}.mat")) AssetDatabase.DeleteAsset($"{Root}/Materials/{old}.mat");

            // Assets made AFTER NewScene: opening a scene unloads unreferenced fresh assets.
            var themes = BuildThemes();
            var chunks = BuildChunks();
            AssignChunkPools(themes, chunks);   // Each map gets its own chunks.
            var tunnel = BuildChoiceTunnel(themes);

            // ---- Light
            // Golden hour: a low warm sun (18 deg up) coming from behind-right, so eaves and obstacles throw long
            // shadows diagonally across the 3 lanes.
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.79f, 0.56f);   // warm late-afternoon light
            sun.intensity = 1.9f;                       // a low sun hits the road at a glancing angle: a bit stronger
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.transform.rotation = Quaternion.Euler(18f, -58f, 0f);
            // Shadow acne (thin stripes under the eaves): this light's own bias instead of the URP asset's 1 / 1.
            // URP bias is in shadow-map texels (not the Built-in 0.05 / 0.4 units), so "slightly more" = 1.25 depth, 1.6 normal.
            var sunData = sun.GetUniversalAdditionalLightData();
            sunData.usePipelineSettings = false;
            sun.shadowBias = SunDepthBias;
            sun.shadowNormalBias = SunNormalBias;
            EnableSoftShadows();   // The URP asset had soft shadows OFF, so "Soft" on the light was silently hard.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.8f);      // cool sky fill in the shadows...
            RenderSettings.ambientEquatorColor = new Color(0.6f, 0.52f, 0.46f);  // ...warm bounce from the horizon
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.25f, 0.23f);
            RenderSettings.skybox = themes[0].skybox;   // DevRunManager swaps sky, reflections, ambient and sun per map.
            if (themes[0].SkyCubemap != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = themes[0].SkyCubemap;
            }
            // Fog saved ON in the scene (DevRunManager recolours it per map at runtime). Saving it on also keeps
            // the build from stripping URP's fog shader variants.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = themes[0].FogColor;
            RenderSettings.fogDensity = themes[0].fogDensity;

            // ---- Player, camera, track, run
            var player = BuildPlayer(themes[0]);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = themes[0].skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = themes[0].skyColor;
            cam.farClipPlane = 450f;
            cam.nearClipPlane = 0.2f;
            camGo.transform.position = new Vector3(0f, 5f, -7.8f);
            Set(camGo.AddComponent<ChaseCamera>(), "player", player);
            Set(camGo.AddComponent<CameraJuice>(), "player", player);   // Speed FOV, Espresso punch, shake.
            cam.allowHDR = true;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            // ---- Global post-processing volume + one place to tweak the look (LightingRig)
            var profile = GoldenHourProfile();
            var volumeGo = new GameObject("Global Volume");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.sharedProfile = profile;
            var rig = new GameObject("Lighting Rig").AddComponent<LightingRig>();
            rig.sun = sun;
            rig.globalVolume = volume;
            rig.profile = profile;
            sun.transform.SetParent(rig.transform, true);
            volumeGo.transform.SetParent(rig.transform, false);

            var track = new GameObject("Track (SegmentSpawner)");
            var spawner = track.AddComponent<SegmentSpawner>();
            Set(spawner, "player", player);
            Set(spawner, "viewCamera", camGo.transform);
            SetArray(spawner, "segmentPrefabs", chunks.ToArray());
            Set(spawner, "startSegment", chunks[0]);
            Set(spawner, "startSegmentCount", 2);   // Behind + under the player; the map's intro chunk comes straight after.
            Set(spawner, "choiceTunnelPrefab", tunnel);
            var director = track.AddComponent<DeliveryDirector>();
            Set(director, "spawner", spawner);
            Set(director, "player", player);
            Set(director, "carrier", player.GetComponent<DeliveryCarrier>());
            Set(track.AddComponent<MysteryParcelDirector>(), "spawner", spawner);

            // Next-house beacon: a floating orange "!" over the porch of the next address (Art/Props/Marker_Exclaim.glb),
            // else a pulsing gold beam + ring. Hops house to house; visual only, no colliders.
            var beaconRoot = new GameObject("NextHouseBeacon");
            var beaconVisual = new GameObject("Visual").transform;
            beaconVisual.SetParent(beaconRoot.transform, false);
            var beacon = beaconRoot.AddComponent<NextHouseBeacon>();
            Set(beacon, "director", director);
            Set(beacon, "visual", beaconVisual);
            var markHolder = new GameObject("Mark").transform;
            markHolder.SetParent(beaconVisual, false);
            var markModel = PlaceModel(Root + "/Art/Props/Marker_Exclaim.glb", markHolder, "Exclaim", Vector3.zero, 1.3f);
            if (markModel != null)
            {
                foreach (var r in markModel.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var m = r.sharedMaterial;   // Keep it glowing: SolidMaterials' copies drop the emission.
                    if (m != null)
                    {
                        m.EnableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", new Color(1f, 0.45f, 0.05f) * 2.2f);
                        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    }
                }
                Set(beacon, "mark", markHolder);
            }
            else
            {
                Object.DestroyImmediate(markHolder.gameObject);
                var beam = Prim(PrimitiveType.Cylinder, "Beam", beaconVisual, new Vector3(0f, 4.5f, 0f), new Vector3(0.3f, 4.5f, 0.3f), "Beacon");   // 9 m tall.
                var ring = Prim(PrimitiveType.Cylinder, "Ring", beaconVisual, new Vector3(0f, 0.08f, 0f), new Vector3(1.8f, 0.04f, 1.8f), "Beacon");
                foreach (var r in new[] { beam, ring }) r.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Set(beacon, "beam", beam.transform);
                Set(beacon, "ring", ring.transform);
            }

            var run = new GameObject("DevRun");
            var manager = run.AddComponent<DevRunManager>();
            Set(manager, "player", player);
            Set(manager, "spawner", spawner);
            Set(manager, "viewCamera", cam);
            Set(manager, "sun", sun);
            SetArray(manager, "themes", themes);
            var ramp = run.AddComponent<DifficultyRamp>();
            Set(ramp, "player", player);
            Set(ramp, "spawner", spawner);
            Set(run.AddComponent<GreyboxDebugHud>(), "run", manager);
            var flow = run.AddComponent<GameFlow>();
            Set(flow, "run", manager);
            BuildGameUI(flow, director);   // DevMapBuilder.UI.cs: title, run HUD, pause, Shift Terminated.

            // Audio: music + SFX hooks (drop clips into the AudioManager's slots; empty slots stay silent).
            // It's a prefab made ONCE and never rebuilt, so clips you assign survive Dev Map regenerations.
            const string audioPrefabPath = "Assets/_Game/Prefabs/AudioManager.prefab";
            var audioPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(audioPrefabPath);
            if (audioPrefab == null || audioPrefab.GetComponent<AudioManager>() == null)   // Missing, or its script reference broke.
            {
                Directory.CreateDirectory("Assets/_Game/Prefabs");
                var audio = new GameObject("AudioManager");
                var music = audio.AddComponent<AudioSource>();
                music.loop = true; music.playOnAwake = false;
                var sfxSrc = audio.AddComponent<AudioSource>();
                sfxSrc.playOnAwake = false;
                var am = audio.AddComponent<AudioManager>();
                Set(am, "musicSource", music);
                Set(am, "sfxSource", sfxSrc);
                audioPrefab = PrefabUtility.SaveAsPrefabAsset(audio, audioPrefabPath);
                UnityEngine.Object.DestroyImmediate(audio);
            }
            PrefabUtility.InstantiatePrefab(audioPrefab, scene);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            File.WriteAllText(VersionFile, Version.ToString());
        }

        // =====================================================================
        // Chunks (each 40 m, entrance z 0 / exit z 40 at y 0, first and last 4 m flat)
        // Lanes: -1 / 0 / 1  =  x -3 / 0 / +3
        // =====================================================================

        private static List<TrackSegment> BuildChunks()
        {
            var list = new List<TrackSegment>();

            // 1. Start / breather chunk: open road and Tip markers.
            var c = new Chunk("Easy_OpenRoad", SegmentDifficulty.Easy);

            PackageRow(c, 1, 0f, 6f, 9f, 12f); PackageRow(c, -1, 0f, 22f, 25f, 28f);
            Mystery(c, 0, 0f, 18f);
            Houses(c);
            list.Add(c.Save());

            // 2. Jump practice.
            c = new Chunk("Easy_Hurdles", SegmentDifficulty.Easy);
            Low(c, 0, 12f);
            Low(c, -1, 26f); Low(c, 1, 26f);
            PackageRow(c, 1, 0f, 8f, 11f, 14f); PackageRow(c, 0, 0f, 29f, 32f);
            Mystery(c, -1, 0f, 18f);
            Houses(c);
            list.Add(c.Save());

            // 3. Slide practice.
            c = new Chunk("Easy_DuckSigns", SegmentDifficulty.Easy);
            High(c, -1, 12f); High(c, 0, 12f);
            High(c, 1, 26f); Low(c, 0, 26f);
            PackageRow(c, -1, 0f, 16f, 19f); PackageRow(c, 1, 0f, 30f, 33f);
            Mystery(c, 0, 0f, 20f);
            Houses(c);
            list.Add(c.Save());

            // 4. Weave between blocks.
            c = new Chunk("Medium_Slalom", SegmentDifficulty.Medium);
            Block(c, -1, 8f); Block(c, 0, 8f);
            Block(c, 0, 28f); Block(c, 1, 28f);
            Low(c, -1, 34f);
            PackageRow(c, 0, 0f, 15f, 18f, 21f); PackageRow(c, -1, 0f, 17f, 23f);
            Mystery(c, 1, 0f, 18f);
            Houses(c);
            list.Add(c.Save());

            // 5. Overpass: ramp up, raised platform with a block, ramp down.
            c = new Chunk("Medium_Overpass", SegmentDifficulty.Medium);
            Wedge(c, "RampUp", 4f, 12f, 2f, 0f, LaneWidth * 3f, "Ramp");
            Platform(c, 12f, 28f, 2f, 0f, LaneWidth * 3f);
            Wedge(c, "RampDown", 36f, 28f, 2f, 0f, LaneWidth * 3f, "Ramp");
            Block(c, 0, 20f, 2f);
            PackageRow(c, 0, 2f, 24f, 27f); PackageRow(c, -1, 2f, 15f, 22f); PackageRow(c, 1, 2f, 15f, 22f);
            Mystery(c, 1, 2f, 26f);
            Houses(c);
            list.Add(c.Save());

            // 6. Rolling hill with blocks on the crest: centre lane is the way through.
            c = new Chunk("Medium_Hill", SegmentDifficulty.Medium);
            Wedge(c, "HillUp", 4f, 20f, 1.5f, 0f, LaneWidth * 3f, "Ramp");
            Wedge(c, "HillDown", 36f, 20f, 1.5f, 0f, LaneWidth * 3f, "Ramp");
            Block(c, -1, 20f, 1f); Block(c, 1, 20f, 1f);

            PackageRow(c, -1, z => (z - 4f) / 16f * 1.5f, 8f, 11f, 14f);
            PackageRow(c, 1, z => (36f - z) / 16f * 1.5f, 26f, 29f, 32f);
            Mystery(c, 0, 1.5f, 20f);   // On the crest, between the blocks.
            Houses(c);
            list.Add(c.Save());

            // 7. Parked train carriage in the centre lane: skate-ramp up and ride its roof, or dodge the side lanes.
            //    3.2 m tall (train proportions; was a 2.2 m truck), so the ramp is longer to keep the slope gentle.
            c = new Chunk("Hard_Truck", SegmentDifficulty.Hard);
            const float TrainH = 3.2f;
            Wedge(c, "TruckRamp", 4f, 12f, TrainH, 0f, ObstacleWidth, "Ramp");
            var truck = Box("DeliveryTruck", c.Obstacles, new Vector3(0f, TrainH * 0.5f, 23f), new Vector3(ObstacleWidth, TrainH, 22f), "Block", obstacleLayer);
            Reason(truck.AddComponent<Obstacle>(), "Ran into a parked train. It was not going anywhere.");
            SkinVehicle(truck, "Train");   // Art/Vehicles/Vehicle_Train.glb (red box if missing).
            High(c, -1, 14f); Low(c, -1, 27f);
            Block(c, 1, 18f); High(c, 1, 30f);
            PackageRow(c, -1, 0f, 18f, 21f); PackageRow(c, 1, 0f, 22f, 25f);
            Mystery(c, 0, TrainH, 28f);   // On the train roof: ride it for the prize.
            Houses(c);
            list.Add(c.Save());

            // 8. Main Street punch wall (hidden on maps without Punch), then a mixed row.
            c = new Chunk("Hard_PunchWall", SegmentDifficulty.Hard);
            PunchWall(c, 14f);
            Block(c, -1, 28f); High(c, 0, 28f); Low(c, 1, 28f);
            PackageRow(c, -1, 0f, 18f, 21f, 24f); PackageRow(c, 1, 0f, 31f, 34f);
            Mystery(c, 0, 0f, 21f);
            Houses(c);
            list.Add(c.Save());

            // 9. Gauntlet: jump, slide, switch, jump.
            c = new Chunk("Hard_Gauntlet", SegmentDifficulty.Hard);
            // At top speed a jump carries ~20 m, so after row 1: fast-fall (S), switch lane, slide.
            Low(c, -1, 6f); Low(c, 0, 6f); Low(c, 1, 6f);
            High(c, -1, 21f); Block(c, 0, 21f); High(c, 1, 21f);
            Block(c, -1, 34f); Low(c, 0, 34f); Block(c, 1, 34f);
            PackageRow(c, -1, 0f, 12f, 15f); PackageRow(c, 1, 0f, 12f, 15f);
            Mystery(c, 0, 0f, 13f);
            Houses(c);
            list.Add(c.Save());

            BuildPatternChunks(list);   // DevMapBuilder.Patterns.cs: weaves, rhythms, squeezes, oncoming vans, breathers.
            BuildMapChunks(list);       // DevMapBuilder.Maps.cs: map-specific chunks.
            return list;
        }

        /// <summary>
        /// Special chunk (not in the random list): three coloured gates, one per lane, each switching
        /// to a different map. Lane -1 = map 0, lane 0 = map 1, lane 1 = map 2.
        /// </summary>
        private static TrackSegment BuildChoiceTunnel(TrackTheme[] themes)
        {
            var c = new Chunk("Special_ChoiceTunnel", SegmentDifficulty.Easy) { AutoFill = false };
            var tunnelGo = new GameObject("ChoiceTunnel");
            tunnelGo.transform.SetParent(c.Root.transform, false);
            tunnelGo.AddComponent<ChoiceTunnel>();

            const float gateZ = 20f;
            string[] mats = { "GateA", "GateB", "GateC" };
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (int lane = -1; lane <= 1; lane++)
            {
                int map = lane + 1;
                string label = new[] { "MAIN ST", "FROSTBITE", "ZERO-G" }[map];
                float x = LX(lane);

                // Coloured run-up strip, an arch (two posts + header) and the gate trigger.
                Prim(PrimitiveType.Cube, "RunUpStrip", tunnelGo.transform, new Vector3(x, 0.012f, gateZ - 8f), new Vector3(2.4f, 0.02f, 14f), mats[map]);
                foreach (float px in new[] { x - 1.4f, x + 1.4f })
                    Prim(PrimitiveType.Cube, "GatePost", tunnelGo.transform, new Vector3(px, 2.2f, gateZ), new Vector3(0.2f, 4.4f, 0.4f), mats[map]);
                Prim(PrimitiveType.Cube, "GateHeader", tunnelGo.transform, new Vector3(x, 4.9f, gateZ), new Vector3(3f, 1.2f, 0.5f), mats[map]);

                var gate = new GameObject($"Gate_Lane{lane}_Map{map}") { layer = pickupLayer };
                gate.transform.SetParent(tunnelGo.transform, false);
                gate.transform.localPosition = new Vector3(x, 4f, gateZ);
                var trigger = gate.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(2.9f, 8f, 1f);
                Set(gate.AddComponent<ChoiceGate>(), "mapIndex", map);

                if (font != null)
                {
                    var text = new GameObject("Label");
                    text.transform.SetParent(tunnelGo.transform, false);
                    text.transform.localPosition = new Vector3(x, 4.9f, gateZ - 0.3f);
                    var tm = text.AddComponent<TextMesh>();
                    tm.text = label;
                    tm.font = font;
                    tm.fontSize = 64;
                    tm.fontStyle = FontStyle.Bold;
                    tm.characterSize = 0.06f;
                    tm.anchor = TextAnchor.MiddleCenter;
                    tm.alignment = TextAlignment.Center;
                    tm.color = Color.white;
                    text.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                }
            }
            Houses(c);   // The street carries on past the tunnel.
            return c.Save();
        }

        /// <summary>One chunk under construction.</summary>
        private class Chunk
        {
            public readonly string Name;
            public readonly GameObject Root;
            public readonly TrackSegment Segment;
            public readonly Transform Geometry, Obstacles, Slots;
            public readonly List<Renderer> Road = new List<Renderer>();
            public readonly List<Transform> PackageSlots = new List<Transform>();
            public readonly List<Transform> HouseSlots = new List<Transform>();
            public readonly List<Transform> MysterySlots = new List<Transform>();

            public Chunk(string name, SegmentDifficulty difficulty)
            {
                Name = name;
                Root = new GameObject(name);
                Segment = Root.AddComponent<TrackSegment>();
                Set(Segment, "chunkLength", ChunkLength);
                Set(Segment, "difficulty", (int)difficulty);
                Geometry = Child("Geometry");
                Obstacles = Child("Obstacles");
                Slots = Child("SpawnSlots");

                Road.Add(Box("Road", Geometry, new Vector3(0f, -0.5f, ChunkLength * 0.5f), new Vector3(RoadWidth, 1f, ChunkLength), "Road", groundLayer).GetComponent<Renderer>());
                // Full chunk length, so the lines run unbroken across chunk joins.
                foreach (float x in new[] { -LaneWidth * 0.5f, LaneWidth * 0.5f })
                    Box("LaneLine", Geometry, new Vector3(x, 0.01f, ChunkLength * 0.5f), new Vector3(0.08f, 0.02f, ChunkLength), "LaneLine", 0, collider: false);
                // The original curb box stays exactly as it was for collision (same size, layer, collider), but is
                // now invisible: what you SEE is the curb strip + raised sidewalk below (visual only, no colliders).
                foreach (float x in new[] { -RoadWidth * 0.5f + 0.3f, RoadWidth * 0.5f - 0.3f })
                    Box("Curb", Geometry, new Vector3(x, 0.12f, ChunkLength * 0.5f), new Vector3(0.6f, 0.25f, ChunkLength), "Curb", groundLayer)
                        .GetComponent<Renderer>().enabled = false;
                // Sidewalk: from the road edge to past the back of the houses (x 5.25..13), so no sky shows between
                // the curb and the house foundations. Raised CurbHeight above the road (real street depth under
                // low-sun shadows), with a curb strip on its road edge. Chunk-length, so chunks join seamlessly.
                // Solid from every angle: a textured top slab (thin, so its edges don't stretch the texture) on a
                // plain concrete base that runs SidewalkDepth below the road. The top stays exactly at CurbHeight.
                // Out to x 20: well past the back of the deepest building. One collider (on the base) covers both,
                // its top flush with the walking surface.
                const float sidewalkOuter = 20f, curbWidth = 0.3f, slab = 0.35f, SidewalkDepth = 3f;
                float sw = sidewalkOuter - RoadWidth * 0.5f;
                foreach (int side in new[] { -1, 1 })
                {
                    float cx = side * (RoadWidth * 0.5f + sw * 0.5f);
                    Sidewalks.Add(Box("Sidewalk", Geometry, new Vector3(cx, CurbHeight - slab * 0.5f, ChunkLength * 0.5f),
                        new Vector3(sw, slab, ChunkLength), "Sidewalk", 0, collider: false).GetComponent<Renderer>());
                    float baseTop = CurbHeight - slab, baseH = baseTop + SidewalkDepth;
                    var baseGo = Box("SidewalkBase", Geometry, new Vector3(cx, baseTop - baseH * 0.5f, ChunkLength * 0.5f),
                        new Vector3(sw, baseH, ChunkLength), "SidewalkBase", groundLayer);
                    var bc = baseGo.GetComponent<BoxCollider>();
                    bc.size = new Vector3(1f, (baseH + slab) / baseH, 1f);       // Up through the slab...
                    bc.center = new Vector3(0f, slab / (2f * baseH), 0f);        // ...top = CurbHeight.
                    Curbs.Add(Box("CurbStrip", Geometry, new Vector3(side * (RoadWidth * 0.5f - curbWidth * 0.5f), CurbHeight * 0.5f, ChunkLength * 0.5f),
                        new Vector3(curbWidth, CurbHeight, ChunkLength), "Curb", 0, collider: false).GetComponent<Renderer>());
                }
            }

            public readonly List<Renderer> Sidewalks = new List<Renderer>();
            public readonly List<Renderer> Curbs = new List<Renderer>();

            private Transform Child(string n)
            {
                var t = new GameObject(n).transform;
                t.SetParent(Root.transform, false);
                return t;
            }

            /// <summary>Fill every clear 3 m spot in each lane with an extra package position (off for the Choice Tunnel).</summary>
            public bool AutoFill = true;

            public TrackSegment Save()
            {
                if (AutoFill) { FillGaps(this); AutoPackageSpots(this); }
                SetArray(Segment, "roadRenderers", Road.ToArray());
                SetArray(Segment, "sidewalkRenderers", Sidewalks.ToArray());
                SetArray(Segment, "curbRenderers", Curbs.ToArray());
                Segment.RecordTopFaceUV(Road[0].GetComponent<MeshFilter>().sharedMesh);
                SetArray(Segment, "packageSlots", PackageSlots.ToArray());
                SetArray(Segment, "houseSlots", HouseSlots.ToArray());
                SetArray(Segment, "mysterySlots", MysterySlots.ToArray());
                foreach (var p in Segment.Validate()) Debug.LogWarning($"[DevMapBuilder] {Name}: {p}");
                var prefab = PrefabUtility.SaveAsPrefabAsset(Root, $"{ChunkFolder}/{Name}.prefab");
                Object.DestroyImmediate(Root);
                return prefab.GetComponent<TrackSegment>();
            }
        }

        private static float LX(int lane) => lane * LaneWidth;

        private static void Low(Chunk c, int lane, float z)
        {
            var box = Box("LowBarrier", c.Obstacles, new Vector3(LX(lane), 0.45f, z), new Vector3(ObstacleWidth, 0.9f, 0.4f), "Low", obstacleLayer);
            Reason(box.AddComponent<Obstacle>(), "Tripped over a barrier rated for ankles");
            SkinLowBarrier(box);   // Two short jersey barriers (orange bar if the model is missing).
        }

        private static void High(Chunk c, int lane, float z)
        {
            float x = LX(lane);
            var sign = Box("DuckSign", c.Obstacles, new Vector3(x, 1.1f + 0.6f, z), new Vector3(ObstacleWidth, 1.2f, 0.3f), "High", obstacleLayer);
            Reason(sign.AddComponent<Obstacle>(), "Read the 'DUCK' sign with your face");
            if (SkinDuckSign(sign)) return;   // Height-limit gantry with its own posts (cyan sign on posts if the model is missing).
            foreach (float px in new[] { x - ObstacleWidth * 0.5f, x + ObstacleWidth * 0.5f })
                Box("SignPost", c.Obstacles, new Vector3(px, 0.55f, z), new Vector3(0.12f, 1.1f, 0.12f), "High", 0, collider: false);
        }

        private static void Block(Chunk c, int lane, float z, float baseY = 0f)
        {
            // 3.6 m: higher than any jump (Zero-G's is 3.4 m), so it's dodge-only everywhere and reads that way.
            const float h = 3.6f;
            var box = Box("Block", c.Obstacles, new Vector3(LX(lane), baseY + h * 0.5f, z), new Vector3(ObstacleWidth, h, 3f), "Block", obstacleLayer);
            Reason(box.AddComponent<Obstacle>(), "Attempted to deliver through a solid object");
            SkinBlock(box, Mathf.RoundToInt(z * 3f) + lane);   // Road-works pen of fenced barriers (red box if the models are missing).
        }

        private static void Platform(Chunk c, float z0, float z1, float height, float x, float width) =>
            MetalDeck(Box("Platform", c.Geometry, new Vector3(x, height * 0.5f, (z0 + z1) * 0.5f), new Vector3(width, height, z1 - z0), "Platform", groundLayer));

        /// <summary>
        /// Possible package positions in one lane, each its own spawn slot. They all start hidden;
        /// the DeliveryDirector switches on at most one at a time.
        /// </summary>
        private static void PackageRow(Chunk c, int lane, float groundY, params float[] zs) => PackageRow(c, lane, _ => groundY, zs);

        private static void PackageRow(Chunk c, int lane, System.Func<float, float> groundAt, params float[] zs)
        {
            foreach (float z in zs)
            {
                var slot = new GameObject($"PackageSpot_L{lane}_{z:0}").transform;
                slot.SetParent(c.Slots, false);
                c.PackageSlots.Add(slot);
                var root = new GameObject("Package") { layer = pickupLayer };
                root.transform.SetParent(slot, false);
                root.transform.localPosition = new Vector3(LX(lane), groundAt(z) + 0.6f, z);
                var trigger = root.AddComponent<BoxCollider>();   // Generous: catches running, sliding and small hops.
                trigger.isTrigger = true;
                trigger.center = new Vector3(0f, 0.2f, 0f);
                trigger.size = new Vector3(1.8f, 1.6f, 1.2f);
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                // The parcel model (Art/Props/Prop_Package.glb, ~0.7 x 0.3 m), else a taped greybox box.
                bool real = PlaceModel(PackageGlb, visual, "Box", Vector3.zero, 0.7f, 90f) != null;
                if (!real)
                {
                    Prim(PrimitiveType.Cube, "Box", visual, Vector3.zero, new Vector3(0.55f, 0.45f, 0.55f), "Package");
                    Prim(PrimitiveType.Cube, "Tape", visual, Vector3.zero, new Vector3(0.57f, 0.47f, 0.14f), "Tape");
                }
                // DOUBLE: a second box stacked on top (hidden unless the director makes this spot a double).
                var top = new GameObject("DoubleTop").transform;
                top.SetParent(visual, false);
                top.localPosition = new Vector3(0f, real ? 0.3f : 0.46f, 0f);
                top.localRotation = Quaternion.Euler(0f, 25f, 0f);
                if (real) PlaceModel(PackageGlb, top, "Box", Vector3.zero, 0.62f, 90f);
                else
                {
                    Prim(PrimitiveType.Cube, "Box", top, Vector3.zero, new Vector3(0.5f, 0.42f, 0.5f), "Package");
                    Prim(PrimitiveType.Cube, "Tape", top, Vector3.zero, new Vector3(0.14f, 0.44f, 0.52f), "Tape");
                }
                top.gameObject.SetActive(false);
                var pickup = root.AddComponent<PackagePickup>();
                Set(pickup, "visual", visual);
                Set(pickup, "doubleVisual", top.gameObject);
            }
        }

        /// <summary>
        /// A Priority Mystery Parcel spot: a yellow "?" box hovering over a lane (ground height
        /// groundY). Hidden until the MysteryParcelDirector picks it.
        /// </summary>
        private static void Mystery(Chunk c, int lane, float groundY, float z)
        {
            var slot = new GameObject($"MysterySpot_L{lane}_{z:0}").transform;
            slot.SetParent(c.Slots, false);
            c.MysterySlots.Add(slot);
            var root = new GameObject("MysteryParcel") { layer = pickupLayer };
            root.transform.SetParent(slot, false);
            root.transform.localPosition = new Vector3(LX(lane), groundY + 1.1f, z);
            var trigger = root.AddComponent<BoxCollider>();   // Generous, like packages: running, sliding or hopping.
            trigger.isTrigger = true;
            trigger.size = new Vector3(1.9f, 2.4f, 1.4f);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            // The purple PRIORITY crate (Art/Props/Pickup_Mystery.glb), else a yellow box with "?" on its sides.
            if (PlaceModel(MysteryGlb, visual, "Box", Vector3.zero, 0.9f) != null)
            {
                Set(root.AddComponent<MysteryParcel>(), "visual", visual);
                slot.gameObject.SetActive(false);
                return;
            }
            Prim(PrimitiveType.Cube, "Box", visual, Vector3.zero, new Vector3(0.8f, 0.8f, 0.8f), "Mystery");
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null)
                for (int i = 0; i < 4; i++)   // A "?" on each side face.
                {
                    var q = new GameObject("QuestionMark").transform;
                    q.SetParent(visual, false);
                    q.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
                    q.localPosition = q.localRotation * new Vector3(0f, 0f, -0.41f);
                    var tm = q.gameObject.AddComponent<TextMesh>();
                    tm.text = "?";
                    tm.font = font;
                    tm.fontSize = 64;
                    tm.fontStyle = FontStyle.Bold;
                    tm.characterSize = 0.034f;
                    tm.anchor = TextAnchor.MiddleCenter;
                    tm.alignment = TextAlignment.Center;
                    tm.color = new Color(0.15f, 0.1f, 0.02f);
                    q.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                }
            Set(root.AddComponent<MysteryParcel>(), "visual", visual);
            slot.gameObject.SetActive(false);
        }


        /// <summary>
        /// A solid triangular wedge (ramp) on the road: height 0 at zLow, full height at zHigh.
        /// zHigh before zLow = a downward ramp.
        /// </summary>
        private static GameObject Wedge(Chunk c, string name, float zLow, float zHigh, float height, float x, float width, string mat)
        {
            var go = WedgeObject(name, c.Geometry, new Vector3(x, 0f, zLow),
                zHigh >= zLow ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f),
                new Vector3(width, height, Mathf.Abs(zHigh - zLow)), mat);
            go.layer = groundLayer;
            var col = go.AddComponent<MeshCollider>();
            col.sharedMesh = WedgeMesh();
            col.convex = true;
            // Looks: stairs up to / down from platforms, a skate ramp for launch pads and the train ramp.
            // (Hills stay plain: a curved quarter-pipe over a 16 m straight slope would float you.)
            if (name == "RampUp" || name == "RampDown") SkinWedge(go, "Prop_Stairs");
            else if (name == "LaunchPad" || name == "TruckRamp") SkinWedge(go, "Prop_SkateRamp");
            return go;
        }

        private static GameObject WedgeObject(string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, string mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = WedgeMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = Mat(mat);
            return go;
        }

        /// <summary>Unit triangular prism: x -0.5..0.5, rises from y 0 at z 0 to y 1 at z 1.</summary>
        private static Mesh WedgeMesh()
        {
            const string path = Root + "/Art/GB_Wedge.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            Vector3 a = new Vector3(-0.5f, 0, 0), b = new Vector3(0.5f, 0, 0), cc = new Vector3(0.5f, 0, 1), d = new Vector3(-0.5f, 0, 1);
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

            Face(Vector3.down, a, b, cc, d);                 // bottom
            Face(Vector3.forward, d, cc, f, e);              // tall back face
            Face(new Vector3(0, 1, -1), a, b, f, e);         // slope (the driving surface)
            Face(Vector3.left, a, d, e);                     // left triangle
            Face(Vector3.right, b, cc, f);                   // right triangle

            var mesh = new Mesh { name = "GB_Wedge" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // =====================================================================
        // Player
        // =====================================================================

        private static PlayerController BuildPlayer(TrackTheme theme)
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

            // Visual root: boxes only. Its kinematic Rigidbody + disabled box collider become the
            // placeholder ragdoll on a crash.
            var visual = new GameObject("VisualRoot") { layer = playerLayer }.transform;
            visual.SetParent(go.transform, false);
            var rb = visual.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.mass = 70f;
            var body = visual.gameObject.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 0.95f, 0.1f);
            body.size = new Vector3(0.7f, 1.9f, 0.6f);
            body.enabled = false;

            if (!CharacterModel(visual))   // Art/Character/Character_Courier.glb; boxes if it's missing.
            {
                Prim(PrimitiveType.Cube, "Legs", visual, new Vector3(0f, 0.4f, 0f), new Vector3(0.55f, 0.8f, 0.35f), "Driver");
                Prim(PrimitiveType.Cube, "Torso", visual, new Vector3(0f, 1.15f, 0f), new Vector3(0.7f, 0.7f, 0.42f), "Driver");
                Prim(PrimitiveType.Cube, "Head", visual, new Vector3(0f, 1.65f, 0f), new Vector3(0.36f, 0.32f, 0.36f), "Head");
                Prim(PrimitiveType.Cube, "CapBrim", visual, new Vector3(0f, 1.82f, 0.1f), new Vector3(0.42f, 0.06f, 0.56f), "Head");
            }
            float k = CharacterHeight / 2.25f;   // The held boxes were placed for a 2.25 m courier: scale with him.
            var held = HeldPackage(visual, "Package", new Vector3(0f, 1.1f, 0.42f) * k, new Vector3(0.55f, 0.45f, 0.45f) * k);

            var pc = go.AddComponent<PlayerController>();
            Set(pc, "visualRoot", visual);
            Set(pc, "startingTheme", theme);
            Set(pc, "jumpHeight", 2.2f);   // Was 1.7. Zero-G multiplies it by 1.55 (3.4 m, still under the 3.6 m blocks).
            SetMask(pc, "groundMask", (1 << groundLayer) | (1 << obstacleLayer));
            SetMask(pc, "punchMask", 1 << obstacleLayer);

            var carrier = go.AddComponent<DeliveryCarrier>();
            Set(carrier, "projectileMaterial", Mat("Package"));
            var thrown = ThrownPackagePrefab();   // The parcel model when you throw one onto a porch (cubes if missing).
            if (thrown != null) Set(carrier, "projectilePrefab", thrown);
            Set(carrier, "carriedVisual", held);
            var heldTop = HeldPackage(visual, "Package2", new Vector3(0f, HasModel(PackageGlb) ? 1.42f : 1.52f, 0.42f) * k, new Vector3(0.5f, 0.4f, 0.42f) * k);
            Set(carrier, "carriedExtraVisual", heldTop);

            // Power-ups. Their visuals hang off the Player root (not VisualRoot), so a crash's
            // wipeout never flings them; the manager hides them all on a crash anyway.
            SetMask(pc, "liftGroundMask", 1 << groundLayer);
            var pu = go.AddComponent<PowerUpManager>();
            SetMask(pu, "obstacleMask", 1 << obstacleLayer);
            SetMask(pu, "pickupMask", 1 << pickupLayer);
            // The courier's body hides while he's the Espresso car or in the Zero-G plane.
            var bodyVis = go.AddComponent<BodyVisibility>();
            Set(bodyVis, "body", visual.gameObject);
            Set(pu, "espressoVisual", EspressoVisual(go.transform));
            Set(pu, "shieldVisual", ShieldVisual(go.transform, visual, bodyVis));
            Set(pu, "magnetVisual", MagnetVisual(go.transform));
            Set(pu, "droneVisual", DroneVisual(go.transform, visual));
            Set(pu, "doubleTipVisual", TipVisual(go.transform));

            // Map abilities on E: snowboard (Frostbite), rocket (Zero-G). Punch lives on the PlayerController.
            var ab = go.AddComponent<MapAbilities>();
            SetMask(ab, "groundMask", 1 << groundLayer);
            // The plane (Zero-G): faster, longer, quick to recharge; the courier disappears while it flies.
            Set(ab, "rocketSpeedMultiplier", 1.4f);
            Set(ab, "rocketDuration", 4f);
            Set(ab, "rocketCooldown", 0.5f);

            // Mixamo clips on the rigged courier (run / slide / jump / punch / board), if he's the rigged one.
            var animator = visual.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                var pa = go.AddComponent<PlayerAnimator>();
                Set(pa, "animator", animator);
                Set(pa, "player", pc);
                Set(pa, "abilities", ab);
                Set(pa, "powerUps", pu);   // Hangs from the drone during Express Drone Lift.
                // Kick / Idle / Jump / Hang etc. are Courier.controller states (DevMapBuilder.Models CourierStates).
            }
            // Real models (Art/Gear/Gear_Snowboard.glb, Gear_Rocket.glb) when they're in the project; greybox cubes otherwise.
            var board = FxRoot(go.transform, "FX_Snowboard");
            if (!GearModel("Snowboard", board, longAxis: 2, length: 1.8f, centre: new Vector3(0f, 0.05f, 0.05f)))
            {
                Prim(PrimitiveType.Cube, "Board", board, new Vector3(0f, 0.05f, 0.05f), new Vector3(0.55f, 0.08f, 1.8f), "Snowboard");
                Prim(PrimitiveType.Cube, "Nose", board, new Vector3(0f, 0.12f, 0.95f), new Vector3(0.55f, 0.08f, 0.25f), "Snowboard");
            }
            Set(ab, "snowboardVisual", board.gameObject);
            var rocket = FxRoot(go.transform, "FX_Rocket");
            // Zero-G's E gear: the plane (Art/Gear/Gear_Plane.glb, 4.5 m long, prepared with its origin at the cockpit),
            // the courier standing in the cockpit. Else the sit-in jet (Gear_Rocket.glb), else a backpack rocket.
            float tail, flameY;
            var plane = ModelInstance(PlaneGlb, rocket, "Model_Plane");
            if (plane != null)
            {
                SolidMaterials(plane);
                tail = BoundsIn(plane, rocket).min.z; flameY = 0.65f;   // Out of its twin engines at the back.
            }
            else if (GearModel("Rocket", rocket, longAxis: 2, length: 4.2f, centre: new Vector3(0f, 0.62f, 0.6f)))
            {
                tail = -1.5f; flameY = 0.45f;
            }
            else
            {
                Prim(PrimitiveType.Cube, "Body", rocket, new Vector3(0f, 1.15f, -0.45f), new Vector3(0.45f, 1.2f, 0.45f), "Rocket");
                Prim(PrimitiveType.Cube, "Nose", rocket, new Vector3(0f, 1.85f, -0.45f), new Vector3(0.28f, 0.25f, 0.28f), "Rocket");
                tail = -0.45f; flameY = 0.3f;
            }
            Prim(PrimitiveType.Cube, "Flame", rocket, new Vector3(0f, flameY, tail - 0.3f), new Vector3(0.35f, 0.35f, 0.55f), "Flame");
            Prim(PrimitiveType.Cube, "Trail", rocket, new Vector3(0f, flameY, tail - 1.45f), new Vector3(0.18f, 0.18f, 1.8f), "Flame");
            Set(ab, "rocketVisual", rocket.gameObject);
            return pc;
        }

        private const string GearDir = Root + "/Art/Gear";

        /// <summary>
        /// Puts Art/Gear/Gear_{name}.glb under parent, turned so its longest side runs along `longAxis`
        /// (1 = up, 2 = forward), scaled so that side is `length` m, centred on `centre`. Colliders and
        /// animators stripped, no shadows (it rides on the player). False (nothing added) if the model isn't there.
        /// </summary>
        private static bool GearModel(string name, Transform parent, int longAxis, float length, Vector3 centre)
        {
            var go = ModelInstance($"{GearDir}/Gear_{name}.glb", parent, "Model_" + name, shadows: false);
            if (go == null) return false;
            if (go.GetComponentsInChildren<Renderer>(true).Length == 0) { Object.DestroyImmediate(go); return false; }
            Bounds LocalBounds() => BoundsIn(go, parent);

            Vector3 s = LocalBounds().size;
            int longest = s.x >= s.y && s.x >= s.z ? 0 : s.y >= s.z ? 1 : 2;
            if (longest != longAxis)
            {
                // Swing the longest side onto the wanted axis (X->Z / Z->X: yaw; anything <-> Y: pitch or roll).
                Quaternion q = (longest, longAxis) switch
                {
                    (0, 2) or (2, 0) => Quaternion.Euler(0f, 90f, 0f),
                    (2, 1) or (1, 2) => Quaternion.Euler(90f, 0f, 0f),
                    _ => Quaternion.Euler(0f, 0f, 90f),
                };
                go.transform.localRotation = q * go.transform.localRotation;
            }
            float longSide = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            if (longSide > 1e-4f) go.transform.localScale = Vector3.one * (length / longSide);
            go.transform.localPosition += centre - LocalBounds().center;
            return true;
        }

        private static Transform FxRoot(Transform player, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(player, false);
            t.gameObject.SetActive(false);
            return t;
        }

        /// <summary>The car the courier turns into during Espresso Overdrive (Art/Vehicles/Vehicle_{EspressoCar}.glb).</summary>
        private const string EspressoCar = "Cubara";
        private const string ShieldGlb = GearDir + "/Gear_Shield.glb";

        /// <summary>
        /// Espresso Overdrive: the courier becomes a car (he's hidden by BodyVisibility while it's on), with white
        /// speed lines streaming behind it. Without the car model: the speed lines and a coffee cup over his head.
        /// </summary>
        private static GameObject EspressoVisual(Transform player)
        {
            var root = FxRoot(player, "FX_Espresso");
            var car = ModelInstance($"{VehicleDir}/Vehicle_{EspressoCar}.glb", root, "Model_" + EspressoCar);
            float back = -1.3f;
            if (car != null)
            {
                // Vehicles face the player (-Z): turn it to drive forward (+Z), 4 m long, wheels on the ground.
                car.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * car.transform.localRotation;
                var b = BoundsIn(car, root);
                car.transform.localScale *= 4f / Mathf.Max(b.size.z, 1e-4f);
                b = BoundsIn(car, root);
                car.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z - 0.3f);
                SolidMaterials(car);
                back = BoundsIn(car, root).min.z - 0.2f;
            }
            else Prim(PrimitiveType.Cube, "Cup", root, new Vector3(0f, 2.05f, 0f), new Vector3(0.22f, 0.2f, 0.22f), "Espresso");
            foreach (var (x, y, z) in new[] { (-0.55f, 0.5f, 0f), (0.55f, 0.5f, -0.4f), (-0.45f, 1.2f, -0.6f), (0.45f, 1.1f, -0.1f), (0f, 1.5f, -0.3f) })
                Prim(PrimitiveType.Cube, "SpeedLine", root, new Vector3(x, y, back + z - 0.9f), new Vector3(0.05f, 0.05f, 1.8f), "SpeedLine");
            return root.gameObject;
        }

        /// <summary>A FollowTarget on `go`: it sits at the average of `bones`, offset / turned in `reference`'s space.</summary>
        private static void Follow(GameObject go, Transform reference, Vector3 offset, Vector3 euler, BodyVisibility hideWith, params Transform[] bones)
        {
            var f = go.AddComponent<FollowTarget>();
            var so = new SerializedObject(f);
            var arr = so.FindProperty("targets");
            arr.arraySize = bones.Length;
            for (int i = 0; i < bones.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = bones[i];
            so.FindProperty("reference").objectReferenceValue = reference;
            so.FindProperty("offset").vector3Value = offset;
            so.FindProperty("euler").vector3Value = euler;
            so.FindProperty("hideWith").objectReferenceValue = hideWith;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Bubble Wrap Shield: the round shield (Art/Gear/Gear_Shield.glb) strapped to the courier's back, its face
        /// toward the chase camera, riding his upper spine; hidden while he's the car / in the plane. Without the
        /// model or the rig: a pale-blue wire frame around him.
        /// </summary>
        private static GameObject ShieldVisual(Transform player, Transform visual, BodyVisibility bodyVis)
        {
            var spine = FindBone(visual, "mixamorig:Spine2");
            if (spine != null && HasModel(ShieldGlb))
            {
                var fx = FxRoot(player, "FX_Shield");
                var holder = new GameObject("ShieldOnBack");
                holder.transform.SetParent(fx, false);
                var model = ModelInstance(ShieldGlb, holder.transform, "Model_Shield", shadows: false);
                if (model != null)
                {
                    SolidMaterials(model);
                    var b = BoundsIn(model, holder.transform);
                    model.transform.localScale *= 0.85f * CharacterHeight / 2.25f / Mathf.Max(b.size.x, b.size.y, 1e-4f);
                    b = BoundsIn(model, holder.transform);
                    model.transform.localPosition -= b.center;   // Centred on the holder.
                    // On his back: behind the upper spine (he faces +Z), a little low so it covers the backpack area.
                    Follow(holder, visual, new Vector3(0f, -0.05f, -0.3f) * (CharacterHeight / 2.25f), Vector3.zero, bodyVis, spine);
                    return fx.gameObject;
                }
                Object.DestroyImmediate(fx.gameObject);
            }
            return WireShield(player);
        }

        private static GameObject WireShield(Transform player)
        {
            var root = FxRoot(player, "FX_BubbleWrap");
            Vector3 size = new Vector3(1.4f, 2.3f, 1.4f), c = new Vector3(0f, 1.05f, 0.05f);
            const float bar = 0.06f;
            for (int axis = 0; axis < 3; axis++)
                for (int a = -1; a <= 1; a += 2)
                    for (int b = -1; b <= 1; b += 2)
                    {
                        Vector3 pos = c, scale = Vector3.one * bar;
                        scale[axis] = size[axis];
                        int u = (axis + 1) % 3, v = (axis + 2) % 3;
                        pos[u] += a * size[u] * 0.5f;
                        pos[v] += b * size[v] * 0.5f;
                        Prim(PrimitiveType.Cube, "Edge", root, pos, scale, "Shield");
                    }
            return root.gameObject;
        }

        /// <summary>Package Magnet: a red horseshoe (upside-down U) over the driver's head.</summary>
        private static GameObject MagnetVisual(Transform player)
        {
            var root = FxRoot(player, "FX_Magnet");
            Prim(PrimitiveType.Cube, "Bar", root, new Vector3(0f, 2.55f, 0.1f), new Vector3(0.66f, 0.14f, 0.14f), "Magnet");
            foreach (float x in new[] { -0.26f, 0.26f })
            {
                Prim(PrimitiveType.Cube, "Leg", root, new Vector3(x, 2.33f, 0.1f), new Vector3(0.14f, 0.32f, 0.14f), "Magnet");
                Prim(PrimitiveType.Cube, "Tip", root, new Vector3(x, 2.12f, 0.1f), new Vector3(0.15f, 0.12f, 0.15f), "MagnetTip");
            }
            return root.gameObject;
        }

        /// <summary>
        /// Express Drone Lift: the delivery drone (Art/Hazards/Hazard_Drone.glb) the courier hangs from, following his
        /// hands (PlayerAnimator plays Jump To Hang while it's on). Without the model or the rig: a greybox quad-rotor
        /// over his head with two tether lines.
        /// </summary>
        private static GameObject DroneVisual(Transform player, Transform visual)
        {
            var left = FindBone(visual, "mixamorig:LeftHand");
            var right = FindBone(visual, "mixamorig:RightHand");
            if (left != null && right != null && HasModel(DroneGlb))
            {
                var fx = FxRoot(player, "FX_Drone");
                var holder = new GameObject("DroneOverHands");
                holder.transform.SetParent(fx, false);
                var model = ModelInstance(DroneGlb, holder.transform, "Model_Drone", shadows: true);
                if (model != null)
                {
                    var b = BoundsIn(model, holder.transform);
                    model.transform.localScale *= 1.3f / Mathf.Max(b.size.x, 1e-4f);   // 1.3 m across.
                    b = BoundsIn(model, holder.transform);
                    // Its underside (the grab bar / landing legs) at the holder: right in his hands.
                    model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
                    Follow(holder, visual, new Vector3(0f, 0.02f, 0f), Vector3.zero, null, left, right);
                    return fx.gameObject;
                }
                Object.DestroyImmediate(fx.gameObject);
            }
            return GreyboxDrone(player);
        }

        private static GameObject GreyboxDrone(Transform player)
        {
            var root = FxRoot(player, "FX_Drone");
            Prim(PrimitiveType.Cube, "Body", root, new Vector3(0f, 2.9f, 0f), new Vector3(0.7f, 0.18f, 0.7f), "Drone");
            foreach (var (x, z) in new[] { (-0.55f, -0.55f), (0.55f, -0.55f), (-0.55f, 0.55f), (0.55f, 0.55f) })
            {
                Prim(PrimitiveType.Cube, "Arm", root, new Vector3(x * 0.6f, 2.92f, z * 0.6f), new Vector3(0.08f, 0.06f, 0.08f) + new Vector3(Mathf.Abs(x), 0f, 0f), "Drone");
                Prim(PrimitiveType.Cube, "Rotor", root, new Vector3(x, 3.03f, z), new Vector3(0.62f, 0.03f, 0.12f), "Rotor");
            }
            foreach (float x in new[] { -0.3f, 0.3f })
                Prim(PrimitiveType.Cube, "Tether", root, new Vector3(x, 2.3f, 0f), new Vector3(0.03f, 1.1f, 0.03f), "Rotor");
            return root.gameObject;
        }

        /// <summary>Double Tip Multiplier: a floating "2x TIPS" sign.</summary>
        private static GameObject TipVisual(Transform player)
        {
            var root = FxRoot(player, "FX_DoubleTips");
            root.localPosition = new Vector3(0f, 3.45f, 0f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return root.gameObject;
            var tm = root.gameObject.AddComponent<TextMesh>();
            tm.text = "2x TIPS";
            tm.font = font;
            tm.fontSize = 64;
            tm.fontStyle = FontStyle.Bold;
            tm.characterSize = 0.03f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.35f, 0.95f, 0.45f);
            root.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            return root.gameObject;
        }

        // =====================================================================
        // Themes (created once; edit the assets freely afterwards)
        // =====================================================================

        /// <summary>Sun shadow bias (URP units: shadow-map texels). Raise a little more if eave stripes remain.</summary>
        public const float SunDepthBias = 1.25f, SunNormalBias = 1.6f;

        /// <summary>Raised curb / sidewalk height above the road (visual only).</summary>
        private const float CurbHeight = 0.14f;

        // ------------------------------------------------------------------ Main Street PBR ground
        private const string MainStreetTex = Root + "/Art/Textures/MainStreet";
        private const string MainStreetMat = Root + "/Art/Materials/MainStreet";

        /// <summary>
        /// Mat_Asphalt_MainStreet and Mat_Sidewalk_MainStreet (URP/Lit) from the Poly Haven maps in
        /// Art/Textures/MainStreet: diffuse (sRGB), OpenGL normal (EXR), roughness (EXR). URP/Lit has no roughness
        /// slot, so roughness becomes a Metallic/Smoothness map (alpha = 1 - roughness, metallic 0), and Smoothness
        /// is scaled so the average lands on the target. Returns nulls (greybox stays) if the textures are missing.
        /// </summary>
        private static (Material asphalt, Material sidewalk, Material curb) MainStreetMaterials()
        {
            var asphalt = PbrMaterial("Mat_Asphalt_MainStreet", "asphalt_04", new Color(0.78f, 0.78f, 0.8f), 0.35f, normalStrength: 1f);
            // The concrete's own colour is warm and fairly dark; tint it up and cooler so the sidewalk reads lighter than the asphalt.
            var sidewalk = PbrMaterial("Mat_Sidewalk_MainStreet", "cracked_concrete_02", new Color(1.45f, 1.55f, 1.7f), 0.15f, normalStrength: 0.8f);
            // The curb strip: the same concrete, a touch lighter so the edge catches the low sun.
            Material curb = null;
            if (sidewalk != null)
            {
                string path = $"{MainStreetMat}/Mat_Curb_MainStreet.mat";
                curb = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (curb == null) { curb = new Material(sidewalk); AssetDatabase.CreateAsset(curb, path); }
                curb.CopyPropertiesFromMaterial(sidewalk);
                curb.SetColor("_BaseColor", new Color(1.7f, 1.78f, 1.9f));   // Lighter still: the edge catches the low sun.
                EditorUtility.SetDirty(curb);
            }
            AssetDatabase.SaveAssets();
            return (asphalt, sidewalk, curb);
        }

        /// <summary>
        /// Road surface for Frostbite (Poly Haven snow_02) and Zero-G (ambientCG Metal063, darkened through the tint
        /// and kept metallic so it mirrors the night sky). Main Street's asphalt is MainStreetMaterials. Null = greybox.
        /// </summary>
        private static Material RoadMaterial(int map) => map switch
        {
            // Cool, slightly dimmed snow so the white lane lines still read on it.
            1 => PbrMaterial("Mat_Road_Frostbite", "snow_02", new Color(0.82f, 0.87f, 0.95f), 0.25f, 0.8f,
                Root + "/Art/Textures/Frostbite", "2k", Root + "/Art/Materials/Frostbite"),
            2 => PbrMaterial("Mat_Road_ZeroG", "Metal063", new Color(0.4f, 0.4f, 0.44f), 0.55f, 1f,
                Root + "/Art/Textures/ZeroG", "2k", Root + "/Art/Materials/ZeroG", metallic: 0.85f),
            _ => null,
        };

        // ------------------------------------------------------------------ HDRI skies
        private const string SkyTex = Root + "/Art/Skies";
        private const string SkyMat = Root + "/Art/Materials/Skies";
        private static readonly string[] SkyNames = { "Sky_MainStreet", "Sky_Frostbite", "Sky_ZeroG" };

        /// <summary>
        /// Art/Skies/{name}.exr (equirectangular, made by Tools/prepare_skies.py) imported as a 2048 HDR cubemap with
        /// glossy-reflection mips, on a Skybox/Cubemap material in Art/Materials/Skies. Exposure / rotation are set only
        /// when the material is first made, so Inspector tweaks are kept. Null if the .hdr is missing.
        /// </summary>
        private static Material SkyMaterial(string name)
        {
            string hdr = $"{SkyTex}/{name}.exr";   // Linear half-float EXR (Tools/prepare_skies.py).
            if (!File.Exists(hdr)) { Debug.LogWarning($"[DevMapBuilder] {hdr} missing (flat sky colour)."); return null; }
            // The SKYBOX is the full 4096 x 2048 panorama drawn directly (Skybox/Panoramic): converting it to a
            // cubemap resampled it to 1024 px faces and blurred it. No mipmaps (they leave a seam where the
            // panorama wraps; the sky is ~1 texel per pixel anyway). Reflections use a small cubemap instead.
            var ti = (TextureImporter)AssetImporter.GetAtPath(hdr);
            if (ti == null) { AssetDatabase.ImportAsset(hdr); ti = (TextureImporter)AssetImporter.GetAtPath(hdr); }
            if (ti == null) return null;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            if (s.textureShape != TextureImporterShape.Texture2D || s.mipmapEnabled || ti.maxTextureSize != 4096
                || ti.textureCompression != TextureImporterCompression.CompressedHQ || s.wrapModeV != TextureWrapMode.Clamp
                || s.wrapModeU != TextureWrapMode.Repeat || s.filterMode != FilterMode.Bilinear || ti.npotScale != TextureImporterNPOTScale.None)
            {
                s.textureShape = TextureImporterShape.Texture2D;
                s.mipmapEnabled = false;
                s.wrapModeU = TextureWrapMode.Repeat;
                s.wrapModeV = TextureWrapMode.Clamp;
                s.filterMode = FilterMode.Bilinear;
                s.aniso = 0;
                ti.SetTextureSettings(s);
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.maxTextureSize = 4096;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;   // BC6H on desktop.
                ti.SaveAndReimport();
            }
            var pano = AssetDatabase.LoadAssetAtPath<Texture2D>(hdr);
            if (pano == null) { Debug.LogWarning($"[DevMapBuilder] {hdr} did not import as a 2D texture."); return null; }

            Directory.CreateDirectory(SkyMat);
            string path = $"{SkyMat}/Mat_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Skybox/Panoramic");
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != shader) m.shader = shader;
            m.SetTexture("_MainTex", pano);
            m.SetFloat("_Mapping", 1f);          // Latitude-longitude layout...
            m.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
            m.DisableKeyword("_MAPPING_6_FRAMES_LAYOUT");
            m.SetFloat("_ImageType", 0f);        // ...360 degrees, not mirrored on the back.
            m.SetFloat("_MirrorOnBack", 0f);
            m.SetFloat("_Layout", 0f);
            m.SetFloat("_Exposure", 1f);         // Exposure is baked into the .exr.
            m.SetFloat("_Rotation", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The small sky copy (Sky_*_Reflect.exr) as a convolved cubemap for reflections, or null.</summary>
        private static Cubemap SkyReflection(string name)
        {
            string p = $"{SkyTex}/{name}_Reflect.exr";
            if (!File.Exists(p)) return null;
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            if (ti == null) { AssetDatabase.ImportAsset(p); ti = (TextureImporter)AssetImporter.GetAtPath(p); }
            if (ti == null) return null;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            if (s.textureShape != TextureImporterShape.TextureCube || s.generateCubemap != TextureImporterGenerateCubemap.AutoCubemap
                || s.cubemapConvolution != TextureImporterCubemapConvolution.Specular || !s.seamlessCubemap || !s.mipmapEnabled
                || ti.maxTextureSize != 256 || ti.textureCompression != TextureImporterCompression.CompressedHQ)
            {
                s.textureShape = TextureImporterShape.TextureCube;
                s.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                s.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
                s.seamlessCubemap = true;
                s.mipmapEnabled = true;
                ti.SetTextureSettings(s);
                ti.maxTextureSize = 256;   // Face size: plenty for glossy reflections, fast to convolve.
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Cubemap>(p);
        }

        /// <summary>{dir}/{tex}_{map}_{res} with whichever of .exr / .jpg / .png exists, or null.</summary>
        private static string FindMap(string dir, string tex, string map, string res)
        {
            foreach (var ext in new[] { "exr", "jpg", "png" })
            {
                string p = $"{dir}/{tex}_{map}_{res}.{ext}";
                if (File.Exists(p)) return p;
            }
            return null;
        }

        /// <param name="metallic">0 = dielectric. Above 0: a {tex}_metal_{res} map is required and goes into the
        /// Metallic/Smoothness map's red channel, scaled by this.</param>
        private static Material PbrMaterial(string name, string tex, Color tint, float smoothness, float normalStrength, string texDir = MainStreetTex, string res = "2k", string matDir = MainStreetMat, float metallic = 0f)
        {
            string diff = FindMap(texDir, tex, "diff", res), nor = FindMap(texDir, tex, "nor_gl", res), rough = FindMap(texDir, tex, "rough", res);
            string metal = metallic > 0f ? FindMap(texDir, tex, "metal", res) : null;
            if (diff == null || nor == null || rough == null || (metallic > 0f && metal == null))
            {
                Debug.LogWarning($"[DevMapBuilder] {name}: textures missing in {texDir} (keeping the greybox look).");
                return null;
            }
            ImportTexture(diff, srgb: true, normal: false, readable: false);
            ImportTexture(nor, srgb: false, normal: true, readable: false);
            ImportTexture(rough, srgb: false, normal: false, readable: true);
            if (metal != null) ImportTexture(metal, srgb: false, normal: false, readable: true);
            var (ms, meanSmooth) = SmoothnessMap(rough, $"{texDir}/{tex}_metallicSmoothness.png", metal, metallic);

            Directory.CreateDirectory(matDir);
            string path = $"{matDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(diff));
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(nor));
            m.SetFloat("_BumpScale", normalStrength);
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", ms);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SmoothnessTextureChannel", 0f);   // Metallic map alpha.
            m.SetFloat("_Smoothness", Mathf.Clamp01(smoothness / Mathf.Max(0.05f, meanSmooth)));   // Scales the map: average = target.
            m.SetTextureScale("_BaseMap", Vector2.one);    // Tiling is world-anchored per renderer (TrackSegment.ApplySurfaces).
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void ImportTexture(string path, bool srgb, bool normal, bool readable)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) { AssetDatabase.ImportAsset(path); ti = (TextureImporter)AssetImporter.GetAtPath(path); }
            if (ti == null) return;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = srgb;
            ti.isReadable = readable;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;                    // The road is seen at a glancing angle.
            ti.maxTextureSize = 2048;
            ti.textureCompression = readable ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;   // Readable = we read its pixels (editor only).
            ti.SaveAndReimport();
        }

        /// <summary>Roughness -> RGBA PNG with R = metalness x metalScale (0 without a metal map) and alpha = smoothness.
        /// Built once (delete the PNG to rebuild); returns it and its mean smoothness.</summary>
        private static (Texture2D tex, float mean) SmoothnessMap(string roughPath, string outPath, string metalPath = null, float metalScale = 0f)
        {
            var rough = AssetDatabase.LoadAssetAtPath<Texture2D>(roughPath);
            var px = rough.GetPixels();
            double sum = 0;
            foreach (var c in px) sum += 1f - Mathf.Clamp01(c.r);
            float mean = (float)(sum / Mathf.Max(1, px.Length));
            if (!File.Exists(outPath))
            {
                Color[] metal = null;
                if (metalPath != null)
                {
                    var mt = AssetDatabase.LoadAssetAtPath<Texture2D>(metalPath);
                    if (mt != null && mt.width == rough.width && mt.height == rough.height) metal = mt.GetPixels();
                    else Debug.LogWarning($"[DevMapBuilder] {metalPath}: missing or not the roughness map's size (metallic = 0).");
                }
                var outTex = new Texture2D(rough.width, rough.height, TextureFormat.RGBA32, false, true);
                var o = new Color[px.Length];
                for (int i = 0; i < px.Length; i++)
                {
                    float m = metal != null ? Mathf.Clamp01(metal[i].r * metalScale) : 0f;
                    o[i] = new Color(m, m, m, 1f - Mathf.Clamp01(px[i].r));
                }
                outTex.SetPixels(o);
                File.WriteAllBytes(outPath, outTex.EncodeToPNG());
                Object.DestroyImmediate(outTex);
                AssetDatabase.ImportAsset(outPath);
            }
            ImportTexture(outPath, srgb: false, normal: false, readable: false);
            var ti = (TextureImporter)AssetImporter.GetAtPath(outPath);
            if (ti != null && ti.alphaSource != TextureImporterAlphaSource.FromInput) { ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = false; ti.SaveAndReimport(); }
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(outPath), mean);
        }

        /// <summary>
        /// Settings/DM_GoldenHour.asset: ACES tonemapping, +12 contrast / +5 saturation, subtle bloom (threshold 1.1,
        /// intensity 0.25: only HDR-bright things like the beacon glow). Created with those values once; later builds
        /// only add a missing override, so your Inspector tweaks are kept.
        /// </summary>
        private static VolumeProfile GoldenHourProfile()
        {
            const string path = Root + "/Settings/DM_GoldenHour.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            if (!profile.Has<Tonemapping>())
            {
                var tm = profile.Add<Tonemapping>(true);
                tm.mode.Override(TonemappingMode.ACES);
                AssetDatabase.AddObjectToAsset(tm, profile);
            }
            if (!profile.Has<ColorAdjustments>())
            {
                var ca = profile.Add<ColorAdjustments>(true);
                ca.contrast.Override(12f);
                ca.saturation.Override(5f);
                AssetDatabase.AddObjectToAsset(ca, profile);
            }
            if (!profile.Has<Bloom>())
            {
                var bloom = profile.Add<Bloom>(true);
                bloom.threshold.Override(1.1f);
                bloom.intensity.Override(0.25f);
                AssetDatabase.AddObjectToAsset(bloom, profile);
            }
            foreach (var c in profile.components) c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            // ACES looks best graded in HDR (the URP asset was on LDR grading).
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset rp)
            {
                var so = new SerializedObject(rp);
                var p = so.FindProperty("m_ColorGradingMode");
                if (p != null && p.intValue != (int)ColorGradingMode.HighDynamicRange) { p.intValue = (int)ColorGradingMode.HighDynamicRange; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(rp); }
            }
            return profile;
        }

        /// <summary>Turns on Soft Shadows in the project's URP asset (the light's "Soft" setting needs it).</summary>
        private static void EnableSoftShadows()
        {
            var rp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (rp == null) return;
            var so = new SerializedObject(rp);
            var p = so.FindProperty("m_SoftShadowsSupported");
            if (p != null && !p.boolValue) { p.boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(rp); }
        }

        private static TrackTheme[] BuildThemes()
        {
            Theme("MainStreet", t =>
            {
                t.themeId = "main_street"; t.displayName = "Main Street"; t.subtitle = "Cape & Collaterals";
                t.mechanicName = "Punch Through";
                t.mechanicDescription = "Hero-grade barriers block every lane. They can't be jumped, slid under or dodged: punch through them (E).";
                t.unlockedByDefault = true; t.unlockCost = 0;
                t.movement.abilities = ThemeAbility.Punch;
                t.groundColor = new Color(0.27f, 0.27f, 0.3f); t.skyColor = new Color(0.58f, 0.74f, 0.92f);
                t.fogColor = new Color(0.7f, 0.8f, 0.92f); t.fogDensity = 0.006f;
            });
            Theme("FrostbiteBoulevard", t =>
            {
                t.themeId = "frostbite_boulevard"; t.displayName = "Frostbite Boulevard"; t.subtitle = "Perma-Waxed";
                t.mechanicName = "Slippery Momentum";
                t.mechanicDescription = "Lane changes are slower and slide past the lane before settling. Steer early.";
                t.unlockCost = 500;
                t.movement.laneChangeTimeMultiplier = 1.9f; t.movement.overrideLaneDamping = true; t.movement.laneDamping = 0.5f;
                t.groundColor = new Color(0.78f, 0.9f, 0.97f); t.skyColor = new Color(0.82f, 0.9f, 0.97f);
                t.fogColor = new Color(0.9f, 0.95f, 1f); t.fogDensity = 0.012f;
            });
            Theme("ZeroGStripMall", t =>
            {
                t.themeId = "zero_g_strip_mall"; t.displayName = "Zero-G Strip Mall"; t.subtitle = "Orbit & Overcharge";
                t.mechanicName = "High-Float Leap";
                t.mechanicDescription = "Much higher jumps, long hang time, slow descent.";
                t.unlockCost = 1000;
                t.movement.jumpHeightMultiplier = 1.55f; t.movement.airtimeMultiplier = 1.7f;   // 2.2 m x 1.55 = 3.4 m: still under the 3.6 m blocks.
                t.movement.fallGravityMultiplier = 0.45f; t.movement.maxFallSpeedMultiplier = 0.5f;
                t.groundColor = new Color(0.35f, 0.3f, 0.45f); t.skyColor = new Color(0.04f, 0.03f, 0.1f);
                t.fogColor = new Color(0.08f, 0.05f, 0.18f); t.fogDensity = 0.004f;
            });
            var list = new[]
            {
                AssetDatabase.LoadAssetAtPath<TrackTheme>($"{ThemeFolder}/MainStreet.asset"),
                AssetDatabase.LoadAssetAtPath<TrackTheme>($"{ThemeFolder}/FrostbiteBoulevard.asset"),
                AssetDatabase.LoadAssetAtPath<TrackTheme>($"{ThemeFolder}/ZeroGStripMall.asset"),
            };
            // One-time move to sky-matched ExponentialSquared fog (fogVersion 1). Your later Inspector tweaks are kept.
            float[] fog = { 0.012f, 0.015f, 0.012f };
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == null || list[i].fogVersion >= 1) continue;
                list[i].fogMatchesSky = true;
                list[i].fogDensity = fog[i];
                list[i].fogVersion = 1;
                EditorUtility.SetDirty(list[i]);
            }
            // fogVersion 2: ~20% thinner, so the fog starts further back and midground houses stay crisp.
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == null || list[i].fogVersion >= 2) continue;
                list[i].fogDensity *= 0.8f;
                list[i].fogVersion = 2;
                EditorUtility.SetDirty(list[i]);
            }
            // HDRI skies. skyVersion 1 (once): fog = the sky's horizon colour (measured from the HDRI), and Frostbite
            // (overcast: soft cool light, weak shadows) / Zero-G (night: dim moonlight) get their own ambient + sun.
            // Main Street keeps the golden-hour sun and ambient. Later Inspector tweaks are kept.
            for (int i = 0; i < list.Length; i++)
            {
                var t = list[i];
                if (t == null) continue;
                var sky = SkyMaterial(SkyNames[i]);
                if (sky == null) continue;
                if (t.skybox == null || t.skyVersion < 1) t.skybox = sky;
                var refl = SkyReflection(SkyNames[i]);
                if (refl != null) t.reflectionCubemap = refl;
                if (t.skyVersion < 1)
                {
                    t.fogMatchesSky = true;
                    switch (i)
                    {
                        case 0:
                            t.skyColor = new Color(0.70f, 0.72f, 0.78f);
                            break;
                        case 1:
                            t.skyColor = new Color(0.84f, 0.87f, 0.91f);
                            t.overrideAmbient = true;
                            t.ambientSky = new Color(0.77f, 0.82f, 0.91f); t.ambientEquator = new Color(0.67f, 0.69f, 0.72f); t.ambientGround = new Color(0.48f, 0.5f, 0.53f);
                            t.overrideSun = true;
                            t.sunColor = new Color(0.86f, 0.9f, 1f); t.sunIntensity = 0.9f; t.sunShadowStrength = 0.4f;
                            break;
                        case 2:
                            t.skyColor = new Color(0.45f, 0.47f, 0.52f);
                            t.overrideAmbient = true;
                            t.ambientSky = new Color(0.42f, 0.43f, 0.54f); t.ambientEquator = new Color(0.45f, 0.47f, 0.52f); t.ambientGround = new Color(0.29f, 0.32f, 0.33f);
                            t.overrideSun = true;
                            t.sunColor = new Color(0.62f, 0.72f, 1f); t.sunIntensity = 0.6f; t.sunShadowStrength = 0.75f;
                            break;
                    }
                    t.skyVersion = 1;
                }
                // skyVersion 2: the skies were remapped to their clear upper part (Tools/prepare_skies.py), so the
                // horizon is now real blue sky / cloud instead of haze: fog follows the new horizon colour.
                if (t.skyVersion < 2)
                {
                    t.skyColor = i switch
                    {
                        0 => new Color(0.60f, 0.66f, 0.80f),
                        1 => new Color(0.88f, 0.90f, 0.94f),
                        _ => new Color(0.48f, 0.49f, 0.56f),
                    };
                    t.skyVersion = 2;
                }
                EditorUtility.SetDirty(t);
            }
            AssetDatabase.SaveAssets();
            return list;
        }

        private static void Theme(string file, System.Action<TrackTheme> init)
        {
            string path = $"{ThemeFolder}/{file}.asset";
            if (AssetDatabase.LoadAssetAtPath<TrackTheme>(path) != null) return;
            var t = ScriptableObject.CreateInstance<TrackTheme>();
            init(t);
            AssetDatabase.CreateAsset(t, path);
        }

        // =====================================================================
        // Geometry + material helpers
        // =====================================================================

        private static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, string mat, int layer, bool collider = true)
        {
            var go = Prim(PrimitiveType.Cube, name, parent, pos, size, mat, collider);
            go.layer = layer;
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

        /// <summary>Dev colour guide. Plain URP Lit colours, no textures.</summary>
        private static Material Mat(string name)
        {
            if (mats.TryGetValue(name, out var m)) return m;
            string path = $"{Root}/Materials/DM_{name}.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            Color c = name switch
            {
                "Road" => new Color(0.5f, 0.5f, 0.5f),          // grey (tinted per map, stays neutral)
                "LaneLine" => new Color(0.92f, 0.92f, 0.92f),
                "Curb" => new Color(0.35f, 0.35f, 0.35f),
                "Sidewalk" => new Color(0.68f, 0.71f, 0.76f),   // lighter, cooler grey than the road: fills curb -> houses
                "SidewalkBase" => new Color(0.42f, 0.43f, 0.45f), // plain concrete under the sidewalk slab (side faces only)
                // Walkable geometry: muted so it never reads as a hazard colour.
                "Ramp" => new Color(0.36f, 0.56f, 0.5f),        // sage teal: ramps / hills
                "Platform" => new Color(0.45f, 0.42f, 0.62f),   // slate violet: raised platforms
                "ParkedCar" => new Color(0.16f, 0.62f, 0.72f),  // teal: parked cars you run up onto and hop between (safe)
                "Tyre" => new Color(0.07f, 0.07f, 0.08f),
                // Obstacle archetypes (one shared material each, so pooled chunks batch):
                "Low" => new Color(1f, 0.6f, 0.02f),            // ORANGE-YELLOW: jump over
                "High" => new Color(0.05f, 0.8f, 1f),           // CYAN: slide under
                "Block" => new Color(0.85f, 0.08f, 0.08f),      // RED: lane switch (dodge)
                "Breakable" => new Color(0.2f, 1f, 0.25f),      // BRIGHT GREEN: punch through (E)
                "Driver" => new Color(0.22f, 0.22f, 0.24f),
                "Head" => new Color(0.5f, 0.5f, 0.52f),
                "Package" => new Color(0.6f, 0.4f, 0.2f),       // cardboard brown: packages
                "Tape" => new Color(0.9f, 0.86f, 0.76f),        // pale parcel tape (no gold anywhere)
                "House" => new Color(0.52f, 0.34f, 0.78f),      // purple: a house waiting for one of your packages
                "HouseRed" => new Color(0.72f, 0.2f, 0.17f),    // red: houses that don't need anything
                "RoofRed" => new Color(0.42f, 0.11f, 0.09f),
                "PorchRed" => new Color(0.88f, 0.6f, 0.55f),
                "Roof" => new Color(0.32f, 0.2f, 0.5f),
                "Door" => new Color(0.2f, 0.12f, 0.3f),
                "Porch" => new Color(0.78f, 0.68f, 0.9f),
                "DropZone" => new Color(0.72f, 0.6f, 0.92f),    // lilac strip: the porch's delivery zone
                // Houses (DevMapBuilder.Houses.cs): the walls / roofs / wood are textured PBR; these are the small solid bits.
                "WindowGlass" => new Color(1f, 0.8f, 0.55f),    // soft warm lit glass
                "WindowGlassTarget" => new Color(1f, 0.82f, 0.25f),  // brighter gold: this house is waiting for a package
                "PorchLight" => new Color(1f, 0.86f, 0.62f),
                "PorchTarget" => new Color(1f, 0.82f, 0.2f),    // gold porch pad: waiting for a package
                "DoorTarget" => new Color(1f, 0.76f, 0.16f),
                "Frame" => new Color(0.9f, 0.88f, 0.82f),       // off-white window frames
                "Rail" => new Color(0.13f, 0.13f, 0.14f),       // black metal balcony rail
                "Plants" => new Color(0.3f, 0.44f, 0.24f),
                "Hedge" => new Color(0.2f, 0.32f, 0.17f),
                "Foliage" => new Color(0.27f, 0.4f, 0.2f),
                "Mailbox" => new Color(0.2f, 0.25f, 0.33f),     // muted navy
                "GateA" => new Color(0.95f, 0.55f, 0.15f),      // choice gate: Main Street (orange)
                "GateB" => new Color(0.55f, 0.88f, 1f),         // choice gate: Frostbite (ice cyan)
                "GateC" => new Color(0.2f, 0.15f, 0.45f),       // choice gate: Zero-G (deep indigo)
                "Mystery" => new Color(1f, 0.84f, 0.1f),        // yellow: Priority Mystery Parcel (?)
                "Shield" => new Color(0.72f, 0.9f, 1f),         // bubble wrap frame
                "Drone" => new Color(0.24f, 0.24f, 0.27f),
                "Rotor" => new Color(0.82f, 0.82f, 0.85f),
                "Magnet" => new Color(0.86f, 0.14f, 0.14f),
                "MagnetTip" => new Color(0.85f, 0.86f, 0.9f),
                "SpeedLine" => new Color(0.96f, 0.96f, 0.96f),  // espresso speed lines
                "Espresso" => new Color(0.36f, 0.2f, 0.1f),
                "Oncoming" => new Color(1f, 0.08f, 0.85f),      // MAGENTA: a hazard that MOVES toward you
                "Headlight" => new Color(1f, 0.97f, 0.75f),
                "Wall" => new Color(0.7f, 0.04f, 0.06f),        // RED (deeper): tall wall, lane switch only
                "Car" => new Color(1f, 0.08f, 0.85f),           // MAGENTA: Main Street traffic driving at you
                "HopCar" => new Color(1f, 0.8f, 0.12f),         // TAXI YELLOW: low oncoming cars you jump ONTO and ride
                "SnowRamp" => new Color(0.93f, 0.97f, 1f),      // snow white: kicker (big air on the snowboard / rocket)
                "KickerWall" => new Color(0.62f, 0.45f, 1f),    // VIOLET (glow): only a kicker gets you over / onto it
                "Beacon" => new Color(1f, 0.85f, 0.25f),        // warm gold beam: the next house to deliver to
                "Snowboard" => new Color(0.1f, 0.75f, 0.35f),
                "Rocket" => new Color(0.85f, 0.87f, 0.92f),
                "Flame" => new Color(1f, 0.55f, 0.1f),
                _ => new Color(0.5f, 0.5f, 0.5f),
            };
            m.SetColor("_BaseColor", c);
            m.SetTexture("_BaseMap", null);
            m.SetFloat("_Smoothness", 0.15f);
            m.enableInstancing = true;   // Shared by every pooled chunk.
            // Hazards glow a little so they read at speed and in Zero-G's dark sky; the beacon glows a lot.
            float glow = name switch { "Low" => 0.35f, "High" => 0.35f, "Breakable" => 0.45f, "Oncoming" => 0.4f, "Car" => 0.4f, "HopCar" => 0.3f, "KickerWall" => 0.45f, "Beacon" => 1.6f,
                "WindowGlass" => 0.7f, "WindowGlassTarget" => 1.0f, "PorchLight" => 2.2f, "PorchTarget" => 0.9f, "DoorTarget" => 0.6f, _ => 0f };
            if (glow > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * glow); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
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
            groundLayer = 8; obstacleLayer = 9; playerLayer = 10; pickupLayer = 11;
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

        private static void Reason(Obstacle o, string reason) => Set(o, "crashReason", reason);

        private static void Set(Object target, string prop, object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(prop);
            if (p == null) { Debug.LogError($"[DeliveryDriver] {target.GetType().Name}.{prop} not found"); return; }
            switch (value)
            {
                case Object o: p.objectReferenceValue = o; break;
                case float f: p.floatValue = f; break;
                case int i: if (p.propertyType == SerializedPropertyType.Enum) p.enumValueIndex = i; else p.intValue = i; break;
                case bool b: p.boolValue = b; break;
                case string s: p.stringValue = s; break;
                case Vector3 v: p.vector3Value = v; break;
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
    }
}
