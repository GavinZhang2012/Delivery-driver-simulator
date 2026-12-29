using System.Collections.Generic;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Every map gets its own chunk pool (TrackTheme.chunkPool), so each track has a different layout:
    ///
    ///   Main Street   city traffic: punch walls, the parked truck, oncoming vans, overpasses, delivery stretches
    ///   Frostbite     ice: straight-line jump / slide rhythms and squeezes, few lane changes (steering is slippery)
    ///   Zero-G        low gravity: weaves, launch-pad ramps, a high sky bridge, hills and asteroid fields
    ///
    /// No chunk is shared between maps (only the safe start road). Every chunk is still passable on every
    /// map, because switching maps mid-run keeps the ~260 m of track already laid (the -ddplay bot checks
    /// every chunk on every map).
    /// </summary>
    public static partial class DevMapBuilder
    {
        private static readonly string[][] MapPools =
        {
            new[] {   // Main Street
                "Easy_OpenRoad", "Easy_Hurdles", "Easy_DuckSigns", "Easy_DeliveryStretch",
                "Medium_Slalom", "Medium_Overpass", "Medium_OncomingAlley", "Medium_PunchAlley",
                "Hard_PunchWall", "Hard_Truck", "Hard_OncomingDouble", "Hard_RushHour",
                "Easy_Traffic", "Medium_TwoWayTraffic", "Hard_Gridlock",
            },
            new[] {   // Frostbite Boulevard
                "Easy_IceRink", "Easy_JumpSlide", "Easy_PorchParade", "Easy_Squeeze",
                "Medium_JumpSlideRhythm", "Medium_SnowDrifts", "Medium_Squeeze",
                "Hard_RhythmMix", "Hard_SqueezeGauntlet", "Hard_Icefall",
                "Easy_Kicker", "Medium_DoubleKicker", "Hard_BigAir",
            },
            new[] {   // Zero-G Strip Mall
                "Easy_Weave", "Easy_LaunchPads", "Easy_Moonwalk",
                "Medium_SlalomWeave", "Medium_SkyBridge", "Medium_Hill",
                "Hard_SlalomZigzag", "Hard_Asteroids", "Hard_Gauntlet",
            },
        };

        private static readonly Core.ThemeAbility[] MapAbility =
            { Core.ThemeAbility.Punch, Core.ThemeAbility.Snowboard, Core.ThemeAbility.Rocket };

        private static void BuildMapChunks(List<TrackSegment> list)
        {
            // ================= Main Street
            var c = new Chunk("Medium_PunchAlley", SegmentDifficulty.Medium);
            PunchWall(c, 10f);                                  // Punch it (hidden on maps without Punch).
            Block(c, -1, 22f); Block(c, 1, 22f);                // [X . X]
            Low(c, 0, 32f);                                     // [. J .]
            Mystery(c, 1, 0f, 16f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_RushHour", SegmentDifficulty.Hard);
            PunchWall(c, 10f);
            Oncoming(c, 1, 32f, 14f);                           // Right lane closed from z 16 on.
            High(c, -1, 24f); High(c, 0, 24f);                  // [S S X]
            Low(c, -1, 31f);                                    // [J . X]
            Houses(c);
            list.Add(c.Save());

            // ================= Frostbite (straight lines: you barely have to steer)
            c = new Chunk("Easy_IceRink", SegmentDifficulty.Easy);
            Low(c, -1, 20f); Low(c, 0, 20f); Low(c, 1, 20f);    // One hop, then glide.
            Mystery(c, 0, 0f, 12f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_SnowDrifts", SegmentDifficulty.Medium);
            foreach (float z in new[] { 8f, 20f, 32f }) { Low(c, -1, z); Low(c, 0, z); Low(c, 1, z); }   // Hop, hop, hop.
            Mystery(c, -1, 0f, 14f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_Icefall", SegmentDifficulty.Hard);
            High(c, -1, 8f); High(c, 0, 8f); High(c, 1, 8f);    // [S S S]
            Low(c, -1, 18f); Low(c, 0, 18f); Low(c, 1, 18f);    // [J J J]
            High(c, -1, 30f); Wall(c, 0, 30f); High(c, 1, 30f); // [S X S]
            Mystery(c, 0, 0f, 24f);
            Houses(c);
            list.Add(c.Save());

            // ================= Zero-G (air time)
            c = new Chunk("Easy_LaunchPads", SegmentDifficulty.Easy);
            Wedge(c, "LaunchPad", 6f, 12f, 1.2f, LX(-1), ObstacleWidth, "Ramp");
            Wedge(c, "LaunchPad", 16f, 22f, 1.2f, LX(1), ObstacleWidth, "Ramp");
            Wedge(c, "LaunchPad", 25f, 31f, 1.5f, LX(0), ObstacleWidth, "Ramp");
            Mystery(c, 0, 0f, 18f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Easy_Moonwalk", SegmentDifficulty.Easy);
            Low(c, 0, 12f);                                     // [. J .]
            Low(c, -1, 26f); Low(c, 1, 26f);                    // [J . J]
            Mystery(c, 1, 0f, 19f);
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Medium_SkyBridge", SegmentDifficulty.Medium);
            Wedge(c, "RampUp", 4f, 14f, 3f, 0f, LaneWidth * 3f, "Ramp");
            Platform(c, 14f, 26f, 3f, 0f, LaneWidth * 3f);
            Wedge(c, "RampDown", 36f, 26f, 3f, 0f, LaneWidth * 3f, "Ramp");
            Block(c, -1, 20f, 3f); Block(c, 1, 20f, 3f);        // [X . X] up on the bridge
            Mystery(c, 0, 3f, 24f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_Asteroids", SegmentDifficulty.Hard);
            Block(c, 0, 7f);                                    // [. X .]
            Block(c, -1, 16f); Block(c, 1, 16f);                // [X . X]
            Block(c, -1, 25f); Block(c, 0, 25f);                // [X X .]
            Block(c, 0, 33f); Low(c, -1, 33f);                  // [J X .]
            Mystery(c, 0, 0f, 20f);
            Houses(c);
            list.Add(c.Save());

            // ================= Main Street traffic: cars (big orange boxes) driving at you
            c = new Chunk("Easy_Traffic", SegmentDifficulty.Easy);
            Car(c, 0, 32f, 12f);                                // Middle lane closed from z ~18.
            Mystery(c, -1, 0f, 16f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_TwoWayTraffic", SegmentDifficulty.Medium);
            Car(c, -1, 24f, 10f);                               // Left closed z ~12-26.
            Car(c, 1, 33.5f, 10f);                              // Right closed z ~21-36.
            Low(c, 0, 32f);                                     // [. J X]
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_Gridlock", SegmentDifficulty.Hard);
            Car(c, -1, 20f, 10f); Car(c, 1, 20f, 10f);          // [X . X] z ~8-22: middle only
            Car(c, 0, 33.6f, 6f);                               // then the middle closes (z ~25-36)
            Low(c, -1, 34f);                                    // [J X .]
            Mystery(c, 0, 0f, 4f);
            Houses(c);
            list.Add(c.Save());

            // ================= Frostbite kickers: ramps; ride them on the snowboard (E) for big air
            c = new Chunk("Easy_Kicker", SegmentDifficulty.Easy);
            SnowRamp(c, 6f, 14f, 1.4f);
            Low(c, -1, 30f); Low(c, 0, 30f); Low(c, 1, 30f);    // [J J J] (or fly over it)
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_DoubleKicker", SegmentDifficulty.Medium);
            SnowRamp(c, 4f, 10f, 1.2f);
            Block(c, -1, 20f); Block(c, 1, 20f);                // [X . X]
            SnowRamp(c, 27f, 33f, 1.2f);
            Mystery(c, 0, 0f, 14f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_BigAir", SegmentDifficulty.Hard);
            SnowRamp(c, 4f, 12f, 1.8f, 6.5f);                   // The big one.
            Low(c, -1, 23f); Block(c, 0, 23f); Low(c, 1, 23f);  // [J X J]
            Block(c, -1, 33f); Block(c, 1, 33f);                // [X . X]
            Houses(c);
            list.Add(c.Save());
        }

        /// <summary>A car: a big orange box parked at z that drives `travel` metres at you when you get close.</summary>
        private static void Car(Chunk c, int lane, float z, float travel)
        {
            var car = Box("Car", c.Obstacles, new Vector3(LX(lane), 0.85f, z), new Vector3(ObstacleWidth, 1.7f, 4.6f), "Car", obstacleLayer);
            var hazard = car.AddComponent<MovingHazard>();
            Reason(hazard, "Rear-ended a sedan from the front somehow");
            Set(hazard, "travel", travel);
            Set(hazard, "driveSpeed", 10f);
            foreach (float x in new[] { -0.8f, 0.8f })
                Prim(PrimitiveType.Cube, "Headlight", car.transform, new Vector3(x / ObstacleWidth, 0.1f, -0.51f), new Vector3(0.45f / ObstacleWidth, 0.2f / 1.7f, 0.04f), "Headlight");
        }

        /// <summary>A full-width snowboard kicker (a ramp on foot; big air on the snowboard).</summary>
        private static void SnowRamp(Chunk c, float zLow, float zHigh, float height, float launchHeight = 0f)
        {
            var go = WedgeObject("SnowboardRamp", c.Geometry, new Vector3(0f, 0f, zLow), Quaternion.identity,
                new Vector3(LaneWidth * 3f, height, zHigh - zLow), "SnowRamp");
            go.layer = groundLayer;
            var col = go.AddComponent<MeshCollider>();
            col.sharedMesh = WedgeMesh();
            col.convex = true;
            var kicker = go.AddComponent<SnowboardRamp>();
            if (launchHeight > 0f) Set(kicker, "launchHeight", launchHeight);
        }

        /// <summary>Main Street's full-width breakable barrier (hidden on maps without Punch).</summary>
        private static void PunchWall(Chunk c, float z)
        {
            var wall = Box("BreakableBarrier", c.Obstacles, new Vector3(0f, 2.5f, z), new Vector3(LaneWidth * 3f + 0.6f, 5f, 0.6f), "Breakable", obstacleLayer);
            Reason(wall.AddComponent<BreakableBarrier>(), "Failed to punch through a load-bearing plot device");
        }

        /// <summary>Gives each TrackTheme its own chunks (by name). Chunks not listed stay Dev-Map only.</summary>
        private static void AssignChunkPools(TrackTheme[] themes, List<TrackSegment> chunks)
        {
            for (int i = 0; i < themes.Length && i < MapPools.Length; i++)
            {
                var pool = new List<TrackSegment>();
                foreach (string name in MapPools[i])
                {
                    var seg = chunks.Find(s => s != null && s.name == name);
                    if (seg != null) pool.Add(seg); else Debug.LogWarning($"[DevMapBuilder] Map pool {themes[i].name}: no chunk '{name}'.");
                }
                SetArray(themes[i], "chunkPool", pool.ToArray());
                themes[i].movement.abilities = MapAbility[i];   // E: Punch / Snowboard / Rocket.
                if (i == 1) themes[i].mechanicDescription = "Lane changes are slower and slide past the lane. E summons a snowboard: faster, and the cyan kickers launch you into big air.";
                if (i == 2) themes[i].mechanicDescription = "About twice the jump height, long hang time. E fires up a rocket: really fast, flying over everything until you press E again.";
                UnityEditor.EditorUtility.SetDirty(themes[i]);
            }
            UnityEditor.AssetDatabase.SaveAssets();
        }
    }
}
