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
    /// Chunks are map-specific except the parked-car hops (BuildCarHopChunks) and the safe start road. Every chunk is still passable on every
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
                "Easy_CarHop", "Medium_CarHopWeave", "Hard_TrafficJam", "Medium_CarHopSplit", "Easy_CarPark",
                "Easy_TaxiRank", "Easy_HopCar", "Medium_HopConvoy", "Medium_ParkAndRide", "Hard_RoofRelay", "Hard_Stampede", "Medium_StraightTraffic",
            },
            new[] {   // Frostbite Boulevard
                "Easy_IceRink", "Easy_JumpSlide", "Easy_PorchParade", "Easy_Squeeze",
                "Medium_JumpSlideRhythm", "Medium_SnowDrifts", "Medium_Squeeze",
                "Hard_RhythmMix", "Hard_SqueezeGauntlet", "Hard_Icefall",
                "Easy_Kicker", "Medium_DoubleKicker", "Hard_BigAir",
                "Easy_SideKickers", "Easy_KickerAlley", "Medium_KickerSlalom", "Medium_SplitKickers", "Hard_TwinKickers", "Hard_KickerGauntlet",
                "Medium_IceWallLeft", "Medium_IceWallSplit", "Hard_IceWallMiddle", "Medium_TruckJump", "Hard_TruckJump",
                "Easy_CarHop", "Medium_CarHopSplit", "Easy_CarPark",   // Straight lines of cars: little steering on ice.
                "Easy_HopCar", "Medium_StraightTraffic", "Medium_HopConvoy",
            },
            new[] {   // Zero-G Strip Mall
                "Easy_Weave", "Easy_LaunchPads", "Easy_Moonwalk",
                "Medium_SlalomWeave", "Medium_SkyBridge", "Medium_Hill",
                "Hard_SlalomZigzag", "Hard_Asteroids", "Hard_Gauntlet",
                "Medium_ForceFieldRight", "Medium_ForceFieldTwin", "Hard_ForceFieldMiddle",
                "Medium_CarHopWeave", "Hard_TrafficJam", "Easy_CarPark",
                "Easy_TaxiRank", "Hard_RoofRelay", "Hard_Stampede", "Medium_ParkAndRide",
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
            Block(c, -1, 24f); Block(c, 0, 24f);                // [X X .]
            Block(c, 0, 33f); Low(c, -1, 33f);                  // [J X .]
            Mystery(c, 0, 0f, 20f);
            Houses(c);
            list.Add(c.Save());

            // ================= Main Street traffic: cars (big magenta boxes) driving at you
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

            // ---- Narrow kickers (1-2 lanes): pick your lane to catch air.
            c = new Chunk("Easy_SideKickers", SegmentDifficulty.Easy);
            SnowRamp(c, -1, -1, 6f, 12f, 1.2f);                 // left lane
            SnowRamp(c, 1, 1, 18f, 24f, 1.2f);                  // right lane
            SnowRamp(c, 0, 1, 29f, 35f, 1.3f);                  // middle + right
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Easy_KickerAlley", SegmentDifficulty.Easy);
            SnowRamp(c, -1, 0, 6f, 13f, 1.3f);                  // left + middle
            Low(c, 1, 20f);                                     // [. . J]
            SnowRamp(c, 0, 0, 26f, 32f, 1.2f);                  // middle
            Mystery(c, 1, 0f, 30f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_KickerSlalom", SegmentDifficulty.Medium);
            SnowRamp(c, -1, -1, 4f, 10f, 1.2f);
            Block(c, 0, 17f); Block(c, 1, 17f);                 // [. X X]
            SnowRamp(c, 1, 1, 24f, 30f, 1.2f);
            Block(c, -1, 32f); Block(c, 0, 32f);                // [X X .]
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_SplitKickers", SegmentDifficulty.Medium);
            SnowRamp(c, 0, 1, 5f, 12f, 1.4f);                   // middle + right
            Low(c, -1, 9f);                                     // [J . .] beside it
            Low(c, 0, 22f); Low(c, 1, 22f);                     // [. J J]
            SnowRamp(c, -1, -1, 27f, 33f, 1.2f);                // left
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_TwinKickers", SegmentDifficulty.Hard);
            SnowRamp(c, -1, -1, 4f, 10f, 1.4f);
            SnowRamp(c, 1, 1, 4f, 10f, 1.4f);
            Block(c, 0, 8.5f);                                  // [. X .] between the two kickers
            Low(c, -1, 21f); Low(c, 0, 21f); Low(c, 1, 21f);    // [J J J]
            SnowRamp(c, 0, 0, 27f, 34f, 1.6f, 6f);              // middle: the big one
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_KickerGauntlet", SegmentDifficulty.Hard);
            SnowRamp(c, 0, 0, 4f, 9f, 1.2f);
            Block(c, -1, 14f); Block(c, 1, 14f);                // [X . X]
            SnowRamp(c, -1, 0, 19f, 25f, 1.3f);                 // left + middle
            Block(c, 1, 23f);                                   // [. . X] beside it
            Block(c, -1, 33f); Block(c, 1, 33f);                // [X . X]
            Mystery(c, 0, 0f, 29f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_BigAir", SegmentDifficulty.Hard);
            SnowRamp(c, 4f, 12f, 1.8f, 6.5f);                   // The big one.
            Low(c, -1, 23f); Block(c, 0, 23f); Low(c, 1, 23f);  // [J X J]
            Block(c, -1, 33f); Block(c, 1, 33f);                // [X . X]
            Houses(c);
            list.Add(c.Save());

            BuildKickerChunks(list);
            BuildCarHopChunks(list);
            BuildTrafficChunks(list);
            BuildMoreChunks(list);
            BuildMoverChunks(list);   // After BuildMoreChunks: it clears MorePools, which these add to.
        }

        // ---- Oncoming traffic you jump ONTO ---------------------------------------------------------
        // A hop car (taxi yellow) is a low car (roof 1.15 m, under the 1.7 m jump) driving at you: run into its
        // bumper and the shift's over, but jump and you land on its roof and ride it. Convoys (1 m between
        // bumpers) all set off together, so their roofs make one moving road you run along; with bigger gaps
        // you jump from roof to roof. Air packages hang 2.6 m up over where they stop: only roof riders and
        // jumpers get them. The row analysis treats a hop car's whole drive as a JUMP (its lane stays open),
        // so keep deadly walls out of the lane it drives down.
        private const float HopRoof = 1.15f, HopLen = 4.4f, HopSpeed = 8f;

        /// <param name="z">Where it's parked (it drives `travel` m toward you). Keep z + 2.2 &lt;= 36 and z - travel - 2.2 &gt;= 4.</param>
        /// <param name="leadZ">Cars sharing a leadZ set off at the same moment (their trigger distances line up).</param>
        private static void HopCar(Chunk c, int lane, float z, float travel, float leadZ = -1f, float speed = HopSpeed)
        {
            var car = Box("HopCar", c.Obstacles, new Vector3(LX(lane), HopRoof * 0.5f, z), new Vector3(ObstacleWidth, HopRoof, HopLen), "HopCar", obstacleLayer);
            var hazard = car.AddComponent<MovingHazard>();
            Reason(hazard, "Was supposed to jump ON the taxi, not into it");
            Set(hazard, "travel", travel);
            Set(hazard, "driveSpeed", speed);
            Set(hazard, "hoppable", true);
            Set(hazard, "triggerDistance", 50f + (z - (leadZ < 0f ? z : leadZ)));
            foreach (float x in new[] { -0.8f, 0.8f })
                Prim(PrimitiveType.Cube, "Headlight", car.transform, new Vector3(x / ObstacleWidth, 0.1f, -0.51f), new Vector3(0.45f / ObstacleWidth, 0.2f / HopRoof, 0.04f), "Headlight");
            // Dark windscreen strip flush with the roof, so the roof still reads as flat and walkable.
            Prim(PrimitiveType.Cube, "Windscreen", car.transform, new Vector3(0f, 0.5f, -0.28f), new Vector3(0.86f, 0.02f, 0.18f), "Tyre");
            Prim(PrimitiveType.Cube, "RoofSign", car.transform, new Vector3(0f, 0.5f, 0.05f), new Vector3(0.3f, 0.02f, 0.1f), "Headlight");
            SkinVehicle(car, TaxiModel, TaxiYellow);                            // A low coupe painted taxi yellow.
        }

        /// <summary>count hop cars nose to tail (gap m between bumpers) in one lane, all setting off together.</summary>
        private static void Convoy(Chunk c, int lane, float leadZ, int count, float travel, float gap = 1f, float speed = HopSpeed, float syncZ = -1f)
        {
            for (int i = 0; i < count; i++)
                HopCar(c, lane, leadZ + i * (HopLen + gap), travel, syncZ < 0f ? leadZ : syncZ, speed);
        }

        /// <summary>Packages hanging over a lane at roof-rider height.</summary>
        private static void AirPackages(Chunk c, int lane, params float[] zs) => PackageRow(c, lane, HopRoof + 0.9f, zs);

        private static void BuildTrafficChunks(List<TrackSegment> list)
        {
            // One taxi per lane, staggered: learn to jump on (or dodge round) them.
            var c = new Chunk("Easy_TaxiRank", SegmentDifficulty.Easy);
            HopCar(c, -1, 16f, 8f);                             // stops at z 8
            HopCar(c, 1, 25f, 9f);                              // stops at z 16
            HopCar(c, 0, 33f, 9f);                              // stops at z 24
            AirPackages(c, -1, 9f); AirPackages(c, 1, 17f); AirPackages(c, 0, 25f);
            Houses(c);
            list.Add(c.Save());

            // Blocks either side: the only way is up and over the taxi.
            c = new Chunk("Easy_HopCar", SegmentDifficulty.Easy);
            HopCar(c, 0, 30f, 14f);                             // stops at z 16
            Block(c, -1, 10f); Block(c, 1, 10f);                // [X taxi X]
            AirPackages(c, 0, 17f, 21f);
            Houses(c);
            list.Add(c.Save());

            // A convoy down the middle, a magenta car and a van filling the side lanes: ride the convoy's roofs.
            c = new Chunk("Medium_HopConvoy", SegmentDifficulty.Medium);
            Convoy(c, 0, 22f, 3, 12f);                          // z 22 / 27.4 / 32.8 -> stop at 10 / 15.4 / 20.8
            Car(c, -1, 30f, 14f);
            Oncoming(c, 1, 33f, 18f);
            AirPackages(c, 0, 12f, 17f, 22f);
            Houses(c);
            list.Add(c.Save());

            // Up the parked car, then onto the oncoming convoy, while the side lanes drive at you.
            c = new Chunk("Medium_ParkAndRide", SegmentDifficulty.Medium);
            ParkedCar(c, 0, 5f);                                // ramp up: roof z 7.6-10
            Convoy(c, 0, 23f, 2, 9f);                           // stop at 14 / 19.4 (clear of the parked car)
            Car(c, -1, 31f, 16f);
            Car(c, 1, 26f, 12f);
            PackageRow(c, 0, CarRoof, 9f);
            AirPackages(c, 0, 15f, 20f);
            Houses(c);
            list.Add(c.Save());

            // Three convoys, one per lane, set off together in a staircase: relay across the roofs.
            c = new Chunk("Hard_RoofRelay", SegmentDifficulty.Hard);
            Convoy(c, -1, 16f, 2, 9f, syncZ: 16f);              // stop at 7 / 12.4
            Convoy(c, 0, 22f, 2, 9f, syncZ: 16f);               // stop at 13 / 18.4
            Convoy(c, 1, 28f, 2, 9f, syncZ: 16f);               // stop at 19 / 24.4
            AirPackages(c, -1, 10f); AirPackages(c, 0, 16f); AirPackages(c, 1, 22f);
            Mystery(c, 1, HopRoof, 25f);
            Houses(c);
            list.Add(c.Save());

            // Rush hour: taxis everywhere at different speeds. Hop on, hop across, keep moving.
            c = new Chunk("Hard_Stampede", SegmentDifficulty.Hard);
            ParkedCar(c, 0, 4f);                                // a launch onto the traffic (roof z 6.6-9)
            HopCar(c, -1, 14f, 7f, speed: 6f);
            HopCar(c, 1, 18f, 9f, speed: 8f);
            HopCar(c, 0, 22f, 9f, speed: 10f);                  // stops at 13: clear of the parked car
            HopCar(c, -1, 30f, 12f, speed: 9f);
            HopCar(c, 1, 33f, 10f, speed: 7f);
            HopCar(c, 0, 33.5f, 8f, speed: 6f);
            AirPackages(c, 0, 14f); AirPackages(c, -1, 19f); AirPackages(c, 1, 24f);
            Houses(c);
            list.Add(c.Save());

            // Straight lines for the ice: taxis down the middle, hurdles beside them.
            c = new Chunk("Medium_StraightTraffic", SegmentDifficulty.Medium);
            HopCar(c, 0, 20f, 10f);                             // stops at 10
            HopCar(c, 0, 33f, 12f);                             // stops at 21
            Low(c, -1, 12f); Low(c, 1, 12f);
            Low(c, -1, 30f); Low(c, 1, 30f);
            AirPackages(c, 0, 11f, 22f);
            Houses(c);
            list.Add(c.Save());

            // ---- Traffic openers (each run picks 2 intros at random)
            c = new Chunk("Intro_MainStreetTraffic", SegmentDifficulty.Easy);
            HopCar(c, 0, 24f, 12f);                             // stops at 12
            HopCar(c, -1, 33f, 10f);                            // stops at 23
            AirPackages(c, 0, 13f); AirPackages(c, -1, 24f);
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_FrostbiteTraffic", SegmentDifficulty.Easy);
            HopCar(c, 0, 26f, 14f);                             // straight down the middle
            Low(c, -1, 20f); Low(c, 1, 20f);
            AirPackages(c, 0, 13f, 17f);
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_ZeroGTraffic", SegmentDifficulty.Easy);
            Convoy(c, 1, 20f, 2, 10f);                          // floaty hops onto a convoy
            HopCar(c, -1, 32f, 12f);
            AirPackages(c, 1, 11f, 16f); AirPackages(c, -1, 21f);
            Houses(c, dense: true);
            list.Add(c.Save());
        }

        // ---- Parked cars you can run over -----------------------------------------------------------
        // A parked car is walkable geometry (Ground layer, never a crash): a sloped bonnet + windscreen (27 deg,
        // under the 50 deg slope limit) up to a flat 1.3 m roof. Run straight up onto it, jump roof to roof,
        // and if you drop into a gap the next car's front just carries you up again. Packages sit on the roofs
        // and hang in the air over the gaps, so hopping is the best line. Teal = rideable, like the ramps.
        private const float CarRoof = 1.3f, CarSlope = 2.6f;

        private static void ParkedCar(Chunk c, int lane, float z, float length = 5f)
        {
            float x = LX(lane), w = ObstacleWidth;
            var front = Wedge(c, "ParkedCar_Front", z, z + CarSlope, CarRoof, x, w, "ParkedCar");
            var roof = Box("ParkedCar_Roof", c.Geometry, new Vector3(x, CarRoof * 0.5f, z + CarSlope + (length - CarSlope) * 0.5f),
                new Vector3(w, CarRoof, length - CarSlope), "ParkedCar", groundLayer);
            if (ParkedCarModel(c, x, z, length, CarRoof, w))
            {
                // A real car on top: the ramp + roof stay as the (now invisible) ground you run on.
                Object.DestroyImmediate(front.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(roof.GetComponent<MeshRenderer>());
                return;
            }
            foreach (float wz in new[] { z + 0.9f, z + length - 0.9f })
                foreach (float sx in new[] { -1f, 1f })
                {
                    var wheel = Prim(PrimitiveType.Cylinder, "Wheel", c.Geometry, new Vector3(x + sx * (w * 0.5f - 0.05f), 0.36f, wz), new Vector3(0.72f, 0.12f, 0.72f), "Tyre");
                    wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    wheel.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
        }

        /// <summary>A line of parked cars in one lane (gap metres between bumpers), packages on each roof and over each gap.</summary>
        private static float CarLine(Chunk c, int lane, float z, int count, float gap = 3f, float length = 5f, bool packages = true)
        {
            for (int i = 0; i < count; i++)
            {
                ParkedCar(c, lane, z, length);
                if (packages)
                {
                    PackageRow(c, lane, CarRoof, z + CarSlope + 1f);                            // On the roof...
                    if (i < count - 1) PackageRow(c, lane, CarRoof + 1.2f, z + length + gap * 0.5f);   // ...and up over the gap.
                }
                z += length + gap;
            }
            return z;
        }

        private static void BuildCarHopChunks(List<TrackSegment> list)
        {
            // Straight line of cars down the middle; hurdles either side.
            var c = new Chunk("Easy_CarHop", SegmentDifficulty.Easy);
            CarLine(c, 0, 6f, 4);                               // z 6-38, hop hop hop
            Low(c, -1, 18f); Low(c, 1, 18f);                    // [J car J]
            Mystery(c, 0, CarRoof, 33.5f);                      // On the last roof.
            Houses(c);
            list.Add(c.Save());

            // Cars stepping across the lanes: hop across the roofs while the road weaves round blocks.
            c = new Chunk("Medium_CarHopWeave", SegmentDifficulty.Medium);
            CarLine(c, -1, 5f, 2);                              // left z 5-18
            CarLine(c, 0, 14f, 2);                              // middle z 14-27 (overlaps: step across)
            CarLine(c, 1, 23f, 2);                              // right z 23-36
            Block(c, 1, 10f);                                   // road line: [car . X]
            Block(c, -1, 30f);                                  //            [X . car]
            Houses(c);
            list.Add(c.Save());

            // Gridlock: parked cars staggered in all three lanes. You're on a roof or about to be.
            c = new Chunk("Hard_TrafficJam", SegmentDifficulty.Hard);
            CarLine(c, -1, 4f, 3, 7f, packages: false);         // z 4, 16, 28
            CarLine(c, 0, 8f, 3, 6.5f);                         // z 8, 19.5, 31
            CarLine(c, 1, 6f, 3, 7f, packages: false);          // z 6, 18, 30
            Mystery(c, 0, CarRoof, 23.5f);                      // On the middle car's roof.
            Houses(c);
            list.Add(c.Save());

            // Two car lines with a duck-sign lane between: roofs either side, or slide down the middle.
            c = new Chunk("Medium_CarHopSplit", SegmentDifficulty.Medium);
            CarLine(c, -1, 6f, 3, 4f);
            CarLine(c, 1, 8f, 3, 4f);
            High(c, 0, 16f); High(c, 0, 30f);                   // [car S car]
            Houses(c);
            list.Add(c.Save());

            // Breather: a short car park, no hazards. Hop for the packages.
            c = new Chunk("Easy_CarPark", SegmentDifficulty.Easy);
            CarLine(c, -1, 8f, 2, 6f);
            CarLine(c, 1, 12f, 2, 6f);
            CarLine(c, 0, 24f, 2, 2f);
            Houses(c, dense: true);
            list.Add(c.Save());

            // ---- Extra openers (each run picks 2 of its map's intros at random)
            c = new Chunk("Intro_MainStreetCars", SegmentDifficulty.Easy);
            CarLine(c, 0, 6f, 3);                               // Straight onto the cars...
            Low(c, -1, 14f); Low(c, 1, 14f);
            Car(c, 1, 33f, 8f);                                 // ...while a car drives down the right lane.
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_MainStreetEasy", SegmentDifficulty.Easy);
            Low(c, 0, 10f);                                     // [. J .]
            High(c, -1, 22f); High(c, 1, 22f);                  // [S . S]
            CarLine(c, -1, 28f, 1); CarLine(c, 1, 28f, 1);      // two cars to hop
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_FrostbiteCars", SegmentDifficulty.Easy);
            CarLine(c, 0, 6f, 2, 4f);                           // Snowed-in cars down the middle (no steering needed).
            Low(c, -1, 26f); Low(c, 0, 26f); Low(c, 1, 26f);    // [J J J]
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_FrostbiteEasy", SegmentDifficulty.Easy);
            Low(c, -1, 10f); Low(c, 0, 10f); Low(c, 1, 10f);    // [J J J]
            High(c, -1, 26f); High(c, 0, 26f); High(c, 1, 26f); // [S S S]
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_ZeroGCars", SegmentDifficulty.Easy);
            CarLine(c, -1, 6f, 2); CarLine(c, 1, 10f, 2);       // Floaty hops between roofs.
            Low(c, 0, 20f);
            Houses(c, dense: true);
            list.Add(c.Save());
        }

        private static readonly string[][] MapIntros =
        {
            // A run opens with 2 of these, picked at random (SegmentSpawner.introLength).
            new[] { "Intro_MainStreet", "Intro_MainStreetRun", "Intro_MainStreetCars", "Intro_MainStreetEasy", "Intro_MainStreetTraffic" },
            new[] { "Intro_Frostbite", "Intro_FrostbiteRun", "Intro_Frostbite2", "Intro_FrostbiteCars", "Intro_FrostbiteEasy", "Intro_FrostbiteTraffic" },
            new[] { "Intro_ZeroG", "Intro_ZeroGRun", "Intro_ZeroG2", "Intro_ZeroGCars", "Intro_ZeroGTraffic" },
        };

        // ---- Kicker-built levels -----------------------------------------------------------------
        // Launch numbers (PlayerController: rise g 26.2 / fall x1.5 on Frostbite; Zero-G floatier), checked at
        // the slowest (Frostbite 20 m/s on the board, Zero-G 25 m/s on the rocket) and fastest (36 m/s) speeds:
        //   wall kicker: lip 1.3 m, launch 6.5 m (Zero-G 4.5 m); wall front 13 m past the lip, 4.5 m tall
        //   (Zero-G 4.0 m: its normal jump peaks at 3.4 m). Feet are >= 0.3 m over it at every speed.
        //   Air packages: 6 m past the lip at 5.3 m, and right over the wall at 7.2 m (6.6 m Zero-G).
        //   roof kicker: lip 1.3 m, launch 2.5 m; truck roof 2.2 m tall from 6 to 26 m past the lip.
        private const float KickLip = 1.3f, KickLen = 6f, WallGap = 13f;

        /// <summary>
        /// A wall you can only fly over: kicker(s) in lanes fromLane..toLane, then a full-width wall that the
        /// map's gear launches you over. Lanes without a kicker are closed. Packages ride the arc (optimal line).
        /// Keep it the chunk's FIRST row (so spacing never pulls the wall away from its kicker).
        /// </summary>
        private static float KickerWall(Chunk c, float kickerStart, int fromLane, int toLane, Core.ThemeAbility needs, int packageLane = 99)
        {
            bool zeroG = needs == Core.ThemeAbility.Rocket;
            float lip = kickerStart + KickLen;
            SnowRamp(c, fromLane, toLane, kickerStart, lip, KickLip, zeroG ? 4.5f : 6.5f);
            float h = zeroG ? 4f : 4.5f, wallZ = lip + WallGap;
            var wall = Box("KickerWall", c.Obstacles, new Vector3(0f, h * 0.5f, wallZ + 0.3f), new Vector3(LaneWidth * 3f + 0.6f, h, 0.6f), "KickerWall", obstacleLayer);
            var ko = wall.AddComponent<KickerObstacle>();
            Reason(ko, zeroG ? "Forgot that rockets work better off a ramp" : "Tried to snowboard through a wall of ice");
            SetMask(ko, "needs", (int)needs);   // Flags enum: by VALUE (Set() would use the list position).
            int pl = packageLane != 99 ? packageLane : fromLane == toLane ? fromLane : 0;
            PackageRow(c, pl, 0f, kickerStart - 2.5f);               // Line up...
            PackageRow(c, pl, 4.7f, lip + 6f);                        // ...catch the rising one...
            PackageRow(c, pl, zeroG ? 6.0f : 6.6f, wallZ);            // ...and the one over the wall.
            return wallZ;
        }

        /// <summary>
        /// A truck you can only land on: a kicker in `lane`, then a long truck whose roof you ride. On foot it's a
        /// truck to dodge (its face is an obstacle). Packages on the roof. Snowboard only (hidden elsewhere).
        /// </summary>
        private static void KickerRoof(Chunk c, int lane, float kickerStart)
        {
            float lip = kickerStart + KickLen;
            SnowRamp(c, lane, lane, kickerStart, lip, KickLip, 2.5f);
            float z0 = lip + 6f, z1 = lip + 26f;
            var roof = Box("KickerRoof", c.Obstacles, new Vector3(LX(lane), 1.1f, (z0 + z1) * 0.5f), new Vector3(ObstacleWidth, 2.2f, z1 - z0), "KickerWall", obstacleLayer);
            var ko = roof.AddComponent<KickerObstacle>();
            Reason(ko, "Missed the jump onto the ice-cream truck");
            SetMask(ko, "needs", (int)Core.ThemeAbility.Snowboard);
            Set(ko, "roof", true);
            PackageRow(c, lane, 0f, kickerStart - 2.5f);
            PackageRow(c, lane, 2.2f, z0 + 9f, z0 + 13f, z0 + 17f);   // Ride the roof.
        }

        private static void BuildKickerChunks(List<TrackSegment> list)
        {
            const Core.ThemeAbility Board = Core.ThemeAbility.Snowboard, Rocket = Core.ThemeAbility.Rocket;

            // ================= Intros: each map opens with its signature move straight away.
            var c = new Chunk("Intro_MainStreet", SegmentDifficulty.Easy);
            Block(c, -1, 6f); Block(c, 1, 6f);                  // [X . X] straight away
            PackageRow(c, 0, 0f, 5f, 8f);
            Low(c, -1, 12f); Low(c, 1, 12f);                    // [J . J]
            PunchWall(c, 22f);                                  // E: punch (hidden on other maps)
            PackageRow(c, 0, 0f, 27f, 30f);
            Car(c, -1, 33.5f, 8f);                              // A car rolls at you down the left lane.
            Houses(c, dense: true);
            list.Add(c.Save());

            // Run chunks: a dense mix of jump / slide / dodge rows right after each map's signature move.
            c = new Chunk("Intro_MainStreetRun", SegmentDifficulty.Easy);
            // Each row's way through is in the same lane as the last one or next to it (never a two-lane
            // dash straight after a jump or slide); the spawner spaces rows further apart as speed rises.
            Low(c, -1, 7f); High(c, 0, 7f);                     // [J S .]
            Block(c, -1, 17f); Low(c, 1, 17f);                  // [X . J]
            High(c, -1, 26f); High(c, 0, 26f); High(c, 1, 26f); // [S S S] everyone slides
            Low(c, 0, 34f); Block(c, 1, 34f);                   // [. J X]
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_FrostbiteRun", SegmentDifficulty.Easy);
            Low(c, -1, 7f); Low(c, 1, 7f);                      // [J . J]
            Block(c, -1, 17f); High(c, 1, 17f);                 // [X . S]
            Low(c, -1, 26f); Low(c, 0, 26f); Low(c, 1, 26f);    // [J J J]
            High(c, 0, 34f); Block(c, 1, 34f);                  // [. S X]
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_ZeroGRun", SegmentDifficulty.Easy);
            High(c, -1, 7f); Block(c, 1, 7f);                   // [S . X]
            Block(c, -1, 18f); Low(c, 1, 18f);                  // [X . J]
            High(c, -1, 30f); High(c, 0, 30f); High(c, 1, 30f); // [S S S] (no floaty hops back to back)
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_Frostbite", SegmentDifficulty.Easy);
            KickerWall(c, 5f, -1, 1, Board);                    // Full-width kicker -> ice wall: hit the kicker!
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_Frostbite2", SegmentDifficulty.Easy);
            KickerRoof(c, 0, 4f);                               // Middle kicker -> land on the truck roof.
            Mystery(c, 1, 0f, 20f);
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_ZeroG", SegmentDifficulty.Easy);
            KickerWall(c, 5f, -1, 1, Rocket);                   // Rocket off the pad over the force field.
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Intro_ZeroG2", SegmentDifficulty.Easy);
            Low(c, -1, 8f); Low(c, 0, 8f); Low(c, 1, 8f);       // [J J J] floaty hop...
            PackageRow(c, 0, 2.6f, 8f);                         // ...with a package at the top of it
            Wedge(c, "LaunchPad", 18f, 24f, 1.2f, LX(1), ObstacleWidth, "Ramp");
            Block(c, -1, 20f);                                  // Pad or middle.
            PackageRow(c, 1, 2.4f, 28f, 32f);
            High(c, -1, 33f); Block(c, 0, 33f);                 // [S X .]
            Houses(c, dense: true);
            list.Add(c.Save());

            // ================= Frostbite: the kicker is the way through
            c = new Chunk("Medium_IceWallLeft", SegmentDifficulty.Medium);
            KickerWall(c, 4f, -1, -1, Board);                   // Only the LEFT lane has a kicker.
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_IceWallSplit", SegmentDifficulty.Medium);
            SnowRamp(c, 1, 1, 4f, 10f, KickLip, 6.5f);          // A second kicker on the right...
            KickerWall(c, 4f, -1, -1, Board);                   // ...and one on the left: pick either.
            Houses(c);
            list.Add(c.Save());

            // (No obstacles BEFORE a kicker wall: row spacing would insert road between the kicker and its wall.)
            c = new Chunk("Hard_IceWallMiddle", SegmentDifficulty.Hard);
            KickerWall(c, 4f, 0, 0, Board);                     // Middle only, then a mixed row after landing.
            Low(c, -1, 34f); High(c, 1, 34f);                   // [J . S] (spacing pushes it past the landing)
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_TruckJump", SegmentDifficulty.Medium);
            KickerRoof(c, -1, 4f);                              // Left kicker onto the truck.
            Low(c, 1, 20f);                                     // Right lane: a hurdle if you skip it.
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_TruckJump", SegmentDifficulty.Hard);
            KickerRoof(c, 1, 4f);                               // Right kicker onto the truck...
            Block(c, -1, 22f); High(c, 0, 22f);                 // [X S roof]: the roof is the easy line.
            Houses(c);
            list.Add(c.Save());

            // ================= Zero-G: rocket pads over force fields
            c = new Chunk("Medium_ForceFieldRight", SegmentDifficulty.Medium);
            KickerWall(c, 4f, 1, 1, Rocket);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_ForceFieldTwin", SegmentDifficulty.Medium);
            KickerWall(c, 4f, -1, 0, Rocket, packageLane: -1);  // Left two lanes have the pad.
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_ForceFieldMiddle", SegmentDifficulty.Hard);
            KickerWall(c, 4f, 0, 0, Rocket);                    // Middle pad only...
            Block(c, -1, 32f); Block(c, 1, 32f);                // ...then [X . X] after landing (spacing pushes it clear).
            Houses(c);
            list.Add(c.Save());
        }

        /// <summary>A car: a big magenta box parked at z that drives `travel` metres at you when you get close.</summary>
        private static void Car(Chunk c, int lane, float z, float travel)
        {
            var car = Box("Car", c.Obstacles, new Vector3(LX(lane), 0.85f, z), new Vector3(ObstacleWidth, 1.7f, 4.6f), "Car", obstacleLayer);
            var hazard = car.AddComponent<MovingHazard>();
            Reason(hazard, "Rear-ended a sedan from the front somehow");
            Set(hazard, "travel", travel);
            Set(hazard, "driveSpeed", 10f);
            foreach (float x in new[] { -0.8f, 0.8f })
                Prim(PrimitiveType.Cube, "Headlight", car.transform, new Vector3(x / ObstacleWidth, 0.1f, -0.51f), new Vector3(0.45f / ObstacleWidth, 0.2f / 1.7f, 0.04f), "Headlight");
            SkinVehicle(car, Pick(CarModels, car.transform.localPosition));   // Sedan / police car / SUV from the vehicle pack.
        }

        /// <summary>A full-width snowboard kicker (a ramp on foot; big air on the snowboard).</summary>
        private static void SnowRamp(Chunk c, float zLow, float zHigh, float height, float launchHeight = 0f) =>
            SnowRamp(c, -1, 1, zLow, zHigh, height, launchHeight);

        /// <summary>A snowboard kicker covering lanes fromLane..toLane only (1, 2 or 3 lanes wide).</summary>
        private static void SnowRamp(Chunk c, int fromLane, int toLane, float zLow, float zHigh, float height, float launchHeight = 0f)
        {
            int lanes = toLane - fromLane + 1;
            float x = LaneWidth * (fromLane + toLane) * 0.5f;
            float width = lanes == 3 ? LaneWidth * 3f : lanes * LaneWidth - 0.2f;   // A hair narrower than its lanes.
            var go = WedgeObject(lanes == 3 ? "SnowboardRamp" : $"SnowboardRamp_{lanes}Lane", c.Geometry, new Vector3(x, 0f, zLow), Quaternion.identity,
                new Vector3(width, height, zHigh - zLow), "SnowRamp");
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
            var wall = Box("BreakableBarrier", c.Obstacles, new Vector3(0f, 2.1f, z), new Vector3(LaneWidth * 3f + 0.6f, 4.2f, 0.6f), "Breakable", obstacleLayer);   // 4.2 m: too tall to jump, punch it.
            Reason(wall.AddComponent<BreakableBarrier>(), "Failed to punch through a load-bearing plot device");
            SkinPunchWall(wall);   // A row of concrete T-wall slabs (green box if the models are missing).
        }

        /// <summary>Gives each TrackTheme its own chunks (by name). Chunks not listed stay Dev-Map only.</summary>
        private static void AssignChunkPools(TrackTheme[] themes, List<TrackSegment> chunks)
        {
            for (int i = 0; i < themes.Length && i < MapPools.Length; i++)
            {
                var pool = new List<TrackSegment>();
                foreach (string name in PoolNames(i))
                {
                    var seg = chunks.Find(s => s != null && s.name == name);
                    if (seg != null) pool.Add(seg); else Debug.LogWarning($"[DevMapBuilder] Map pool {themes[i].name}: no chunk '{name}'.");
                }
                SetArray(themes[i], "chunkPool", pool.ToArray());
                var intro = new List<TrackSegment>();
                foreach (string name in MapIntros[i])
                {
                    var seg = chunks.Find(s => s != null && s.name == name);
                    if (seg != null) intro.Add(seg); else Debug.LogWarning($"[DevMapBuilder] Map intro {themes[i].name}: no chunk '{name}'.");
                }
                SetArray(themes[i], "introChunks", intro.ToArray());
                if (i == 0)
                {
                    // Main Street gets the PBR asphalt + concrete (Art/Materials/MainStreet); other maps stay greybox.
                    var (asphalt, sidewalk, curb) = MainStreetMaterials();
                    if (asphalt != null) themes[i].roadMaterial = asphalt;
                    if (sidewalk != null) themes[i].sidewalkMaterial = sidewalk;
                    if (curb != null) themes[i].curbMaterial = curb;
                }
                else
                {
                    // Frostbite: snow road. Zero-G: dark metal road. Their sidewalks / curbs stay greybox.
                    var road = RoadMaterial(i);
                    if (road != null) themes[i].roadMaterial = road;
                }
                themes[i].movement.abilities = MapAbility[i];   // Punch (E) / Snowboard (E, 3 s) / Rocket (E, off the pads).
                if (i == 1)
                {
                    themes[i].mechanicDescription = "Slippery steering. Press E for 3 s on the snowboard (then 3 s cooldown): the white kickers launch you over ice walls and onto truck roofs.";
                    // Lane changes take 1.9x as long on ice: more road between rows.
                    themes[i].minReactionTime = 0.75f;
                    themes[i].postActionRecoveryTime = 0.95f;
                }
                if (i == 2)
                {
                    themes[i].mechanicDescription = "Floaty jumps. Like the punch, the rocket is for one thing: press E just before a white pad to fire over the force field.";
                    themes[i].maxForwardSpeed = 22f;   // No more rocket speed boost; low gravity keeps it a touch slower.
                }
                UnityEditor.EditorUtility.SetDirty(themes[i]);
            }
            UnityEditor.AssetDatabase.SaveAssets();
        }
    }
}
