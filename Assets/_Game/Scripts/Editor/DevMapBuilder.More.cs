using System.Collections.Generic;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// 20 more chunks per map (6 Easy / 8 Medium / 6 Hard each), built from the same parts as the rest, with
    /// the same rules: the open lane moves at most ONE lane per row, everything (hazard sweeps included)
    /// stays inside z 4..36, nothing before a kicker wall, deadly walls never in a hop car's lane, Frostbite
    /// keeps to straight lines and Zero-G never puts two full-width jump rows back to back.
    /// Each chunk goes straight into its map's pool (MorePools, read by AssignChunkPools).
    /// Lanes in the comments: [left middle right]; J = jump, S = slide, X = blocked, . = open.
    /// </summary>
    public static partial class DevMapBuilder
    {
        private static readonly List<string>[] MorePools = { new List<string>(), new List<string>(), new List<string>() };

        /// <summary>The hand-listed pool for a map plus its extra chunks.</summary>
        private static IEnumerable<string> PoolNames(int map)
        {
            foreach (var n in MapPools[map]) yield return n;
            if (map < MorePools.Length) foreach (var n in MorePools[map]) yield return n;
        }

        private static void BuildMoreChunks(List<TrackSegment> list)
        {
            foreach (var p in MorePools) p.Clear();
            const Core.ThemeAbility Board = Core.ThemeAbility.Snowboard, Rocket = Core.ThemeAbility.Rocket;
            const int MS = 0, FB = 1, ZG = 2;
            Chunk c;
            void Add(int map, bool dense = false)
            {
                Houses(c, dense);
                list.Add(c.Save());
                MorePools[map].Add(c.Name);
            }
            void Pad(float z0, float z1, float h, int lane) => Wedge(c, "LaunchPad", z0, z1, h, LX(lane), ObstacleWidth, "Ramp");

            // =========================================================== MAIN STREET
            c = new Chunk("Easy_MS_Crosswalk", SegmentDifficulty.Easy);
            Low(c, -1, 8f); Low(c, 0, 8f); Low(c, 1, 8f);       // [J J J]
            High(c, -1, 20f); High(c, 1, 20f);                  // [S . S]
            Low(c, 0, 30f);                                     // [. J .]
            PackageRow(c, 0, 0f, 14f, 20f); PackageRow(c, 1, 0f, 30f);
            Add(MS);

            c = new Chunk("Easy_MS_BinDay", SegmentDifficulty.Easy);
            Block(c, -1, 8f); Block(c, 1, 16f); Block(c, -1, 24f); Block(c, 1, 32f);   // Wheelie bins, alternating sides.
            PackageRow(c, 0, 0f, 8f, 16f, 24f, 32f);
            Mystery(c, -1, 0f, 16f);
            Add(MS);

            c = new Chunk("Easy_MS_PorchHop", SegmentDifficulty.Easy);
            ParkedCar(c, 0, 5f);                                // Up and over...
            Low(c, -1, 13f); Low(c, 1, 13f);                    // [J car J]
            ParkedCar(c, 0, 19f);
            High(c, -1, 30f); High(c, 1, 30f);                  // [S . S]
            PackageRow(c, 0, CarRoof, 8.5f, 22.5f);
            Add(MS);

            c = new Chunk("Easy_MS_TaxiLane", SegmentDifficulty.Easy);
            Low(c, -1, 10f);                                    // [J . .]
            HopCar(c, 1, 30f, 14f);                             // Right lane: taxi, stops at 16.
            Block(c, 0, 24f);                                   // [. X taxi]
            AirPackages(c, 1, 17f, 22f);
            Add(MS);

            c = new Chunk("Easy_MS_SlowVan", SegmentDifficulty.Easy);
            Low(c, 0, 10f); Low(c, 1, 10f);                     // [. J J]
            Oncoming(c, -1, 32f, 12f);                          // Left lane closed z 18..34.
            High(c, 0, 26f);                                    // [X S .]
            PackageRow(c, -1, 0f, 10f); PackageRow(c, 1, 0f, 20f, 28f);
            Add(MS);

            c = new Chunk("Easy_MS_KnockKnock", SegmentDifficulty.Easy);
            Low(c, 0, 8f);                                      // [. J .]
            PunchWall(c, 18f);                                  // E: punch
            High(c, -1, 30f); High(c, 1, 30f);                  // [S . S]
            PackageRow(c, 0, 0f, 22f, 26f);
            Mystery(c, 0, 0f, 12f);
            Add(MS);

            c = new Chunk("Medium_MS_DoubleParked", SegmentDifficulty.Medium);
            CarLine(c, -1, 5f, 3, 2f);                          // Left: 3 cars to run along (5..24).
            Block(c, 0, 10f); Block(c, 0, 22f);                 // Middle: bins.
            Low(c, 1, 16f);                                     // Right: a hurdle.
            Low(c, 0, 31f); Block(c, 1, 31f);                   // [. J X]
            Add(MS);

            c = new Chunk("Medium_MS_PunchAndDuck", SegmentDifficulty.Medium);
            High(c, -1, 7f); High(c, 0, 7f);                    // [S S .]
            PunchWall(c, 18f);
            Block(c, -1, 28f); Block(c, 1, 28f);                // [X . X]
            PackageRow(c, 1, 0f, 7f); PackageRow(c, 0, 0f, 23f, 28f);
            Add(MS);

            c = new Chunk("Medium_MS_TaxiChain", SegmentDifficulty.Medium);
            Convoy(c, 0, 20f, 3, 10f);                          // Middle: a 3-taxi convoy (stops at 10 / 15.4 / 20.8).
            Block(c, -1, 14f); Block(c, 1, 14f);                // [X taxi X]: only up and over.
            Low(c, -1, 30f); High(c, 1, 30f);                   // [J taxi S]
            AirPackages(c, 0, 11f, 16f, 21f);
            Add(MS);

            c = new Chunk("Medium_MS_SedanSlalom", SegmentDifficulty.Medium);
            Car(c, -1, 20f, 10f);                               // Left closed ~8..22.
            Car(c, 1, 33f, 10f);                                // Right closed ~21..35.
            Low(c, 0, 14f);                                     // [X J .]
            High(c, 0, 28f);                                    // [. S X]
            PackageRow(c, 0, 0f, 21f); PackageRow(c, -1, 0f, 30f);
            Add(MS);

            c = new Chunk("Medium_MS_RoofRun", SegmentDifficulty.Medium);
            CarLine(c, 0, 4f, 4, 2.5f);                         // Middle: 4 parked cars, 4..31.5.
            Block(c, -1, 12f); Block(c, 1, 20f); Block(c, -1, 28f);
            Mystery(c, 0, CarRoof, 22.5f);
            Add(MS);

            c = new Chunk("Medium_MS_WrongWay", SegmentDifficulty.Medium);
            Oncoming(c, 0, 33f, 20f);                           // Middle closed ~11..35.
            Low(c, -1, 16f);                                    // [J X .]
            High(c, 1, 25f);                                    // [. X S]
            PackageRow(c, -1, 0f, 22f); PackageRow(c, 1, 0f, 14f, 31f);
            Add(MS);

            c = new Chunk("Medium_MS_TaxiCross", SegmentDifficulty.Medium);
            HopCar(c, -1, 18f, 9f);                             // stops at 9
            HopCar(c, 1, 26f, 9f);                              // stops at 17
            HopCar(c, 0, 33.5f, 10f);                           // stops at 23.5
            Block(c, -1, 30f);                                  // [X taxi .] after the left taxi's drive
            AirPackages(c, -1, 10f); AirPackages(c, 1, 18f); AirPackages(c, 0, 25f);
            Add(MS);

            c = new Chunk("Medium_MS_ShopFronts", SegmentDifficulty.Medium);
            Wall(c, -1, 8f); Wall(c, 1, 8f);                    // [X . X]
            ParkedCar(c, 0, 13f);                               // Up onto the car...
            High(c, -1, 25f); High(c, 0, 25f);                  // [S S .]
            Block(c, 0, 33f); Low(c, 1, 33f);                   // [. X J]
            PackageRow(c, 0, CarRoof, 16.5f); PackageRow(c, 1, 0f, 25f);
            Add(MS);

            c = new Chunk("Hard_MS_PunchTraffic", SegmentDifficulty.Hard);
            PunchWall(c, 8f);
            Car(c, -1, 30f, 10f); Car(c, 1, 30f, 10f);          // [X . X] ~18..32: middle only...
            Low(c, 0, 25f);                                     // ...with a hurdle in it.
            PackageRow(c, 0, 0f, 14f, 32f);
            Add(MS);

            c = new Chunk("Hard_MS_TaxiWave", SegmentDifficulty.Hard);
            Convoy(c, -1, 18f, 3, 8f);                          // Left: 3 taxis (stop at 10 / 15.4 / 20.8).
            Convoy(c, 1, 22f, 2, 10f);                          // Right: 2 taxis (stop at 12 / 17.4).
            Block(c, 0, 14f); Block(c, 0, 27f);                 // Middle: blocked twice. Ride the roofs.
            AirPackages(c, -1, 12f, 17f); AirPackages(c, 1, 14f, 19f);
            Add(MS);

            c = new Chunk("Hard_MS_Gauntlet", SegmentDifficulty.Hard);
            Block(c, -1, 6f); Block(c, 0, 6f);                  // [X X .]
            Block(c, 0, 14f); Low(c, 1, 14f);                   // [. X J]
            High(c, -1, 22f); High(c, 0, 22f); Block(c, 1, 22f); // [S S X]
            Wall(c, -1, 31f); Low(c, 0, 31f); Wall(c, 1, 31f);  // [X J X]
            PackageRow(c, 1, 0f, 6f); PackageRow(c, 0, 0f, 26f);
            Mystery(c, 1, 0f, 18f);
            Add(MS);

            c = new Chunk("Hard_MS_ParkingGarage", SegmentDifficulty.Hard);
            CarLine(c, -1, 4f, 3, 3f);                          // Left cars 4..25.
            CarLine(c, 1, 8f, 3, 3f);                           // Right cars 8..29.
            Wall(c, 0, 10f); Wall(c, 0, 22f);                   // Middle: walls. Stay on the cars.
            Low(c, -1, 32f); High(c, 1, 33f);
            Mystery(c, 1, CarRoof, 19f);
            Add(MS);

            c = new Chunk("Hard_MS_DoubleDecker", SegmentDifficulty.Hard);
            Oncoming(c, -1, 33f, 22f);                          // Left closed ~9..35.
            HopCar(c, 0, 30f, 14f);                             // Middle: a taxi to jump onto (stops at 16).
            Low(c, 1, 12f); High(c, 1, 24f);                    // Right: hop, then duck.
            AirPackages(c, 0, 17f, 22f); PackageRow(c, 1, 0f, 18f, 30f);
            Add(MS);

            c = new Chunk("Hard_MS_FinalMile", SegmentDifficulty.Hard);
            PunchWall(c, 6f);
            HopCar(c, -1, 26f, 10f); HopCar(c, 1, 26f, 10f);    // Taxis both sides (stop at 16)...
            Block(c, 0, 20f);                                   // ...[taxi X taxi]: jump on one.
            High(c, -1, 32f); High(c, 0, 32f);                  // [S S .]
            AirPackages(c, -1, 17f); AirPackages(c, 1, 22f);
            Add(MS);

            // =========================================================== FROSTBITE (straight lines)
            c = new Chunk("Easy_FB_Sledding", SegmentDifficulty.Easy);
            Low(c, -1, 10f); Low(c, 0, 10f); Low(c, 1, 10f);    // [J J J]
            High(c, -1, 24f); High(c, 0, 24f); High(c, 1, 24f); // [S S S]
            PackageRow(c, 0, 0f, 17f, 30f);
            Add(FB);

            c = new Chunk("Easy_FB_SnowmanRow", SegmentDifficulty.Easy);
            Block(c, -1, 10f); Block(c, 1, 10f);                // [X . X]
            Block(c, -1, 26f); Block(c, 1, 26f);                // [X . X]: just hold the middle.
            PackageRow(c, 0, 0f, 10f, 18f, 26f);
            Mystery(c, 0, 0f, 32f);
            Add(FB);

            c = new Chunk("Easy_FB_KickerLine", SegmentDifficulty.Easy);
            SnowRamp(c, 0, 0, 6f, 12f, 1.2f);                   // Middle kicker...
            Block(c, -1, 9f); Block(c, 1, 9f);                  // ...[X kick X]
            Low(c, -1, 28f); Low(c, 0, 28f); Low(c, 1, 28f);    // [J J J]
            PackageRow(c, 0, 0f, 3.5f); PackageRow(c, 0, 3f, 17f);
            Add(FB);

            c = new Chunk("Easy_FB_Drifts", SegmentDifficulty.Easy);
            Low(c, 0, 8f); Low(c, 0, 19f); Low(c, 0, 30f);      // Hop, hop, hop down the middle (or go round).
            PackageRow(c, 0, 1.8f, 8f, 19f, 30f);
            Add(FB);

            c = new Chunk("Easy_FB_Icicles", SegmentDifficulty.Easy);
            High(c, -1, 12f); High(c, 0, 12f); High(c, 1, 12f); // [S S S]
            Low(c, -1, 26f); Low(c, 1, 26f);                    // [J . J]
            PackageRow(c, 0, 0f, 12f, 26f);
            Add(FB);

            c = new Chunk("Easy_FB_BigKicker", SegmentDifficulty.Easy);
            SnowRamp(c, 6f, 14f, 1.4f);                         // Full width.
            High(c, -1, 30f); High(c, 0, 30f); High(c, 1, 30f); // [S S S]
            PackageRow(c, 0, 3.5f, 19f);
            Mystery(c, 1, 0f, 24f);
            Add(FB);

            c = new Chunk("Medium_FB_IceWallRight", SegmentDifficulty.Medium);
            KickerWall(c, 4f, 1, 1, Board);                     // Right lane kicker only.
            Low(c, 0, 34f);                                     // After landing.
            Add(FB);

            c = new Chunk("Medium_FB_TruckMiddle", SegmentDifficulty.Medium);
            KickerRoof(c, 0, 4f);                               // Middle kicker -> truck roof (16..36).
            Low(c, -1, 22f); High(c, 1, 28f);                   // Side lanes if you skip it.
            Add(FB);

            c = new Chunk("Medium_FB_FrozenLanes", SegmentDifficulty.Medium);
            Squeeze(c, -1, 6f, 18f); Squeeze(c, 1, 6f, 18f);    // Ice walls both sides...
            Low(c, 0, 12f);                                     // ...[X J X]
            Squeeze(c, 0, 24f, 34f);                            // Then the middle freezes over.
            High(c, -1, 29f);                                   // [S X .]
            PackageRow(c, 0, 0f, 8f, 16f); PackageRow(c, 1, 0f, 29f);
            Add(FB);

            c = new Chunk("Medium_FB_SlideStack", SegmentDifficulty.Medium);
            High(c, -1, 8f); High(c, 0, 8f); High(c, 1, 8f);    // [S S S]
            High(c, -1, 18f); High(c, 0, 18f); High(c, 1, 18f); // [S S S] stay low...
            Low(c, -1, 30f); Low(c, 0, 30f); Low(c, 1, 30f);    // [J J J] ...then up.
            PackageRow(c, 0, 0f, 13f, 24f);
            Add(FB);

            c = new Chunk("Medium_FB_SnowCars", SegmentDifficulty.Medium);
            CarLine(c, 0, 5f, 3, 3f);                           // Snowed-in cars down the middle (5..26).
            Low(c, -1, 14f); Low(c, 1, 14f);                    // [J car J]
            Block(c, -1, 31f); Block(c, 1, 31f);                // [X . X]
            Add(FB);

            c = new Chunk("Medium_FB_KickerChain", SegmentDifficulty.Medium);
            SnowRamp(c, 0, 0, 4f, 10f, 1.3f);
            Block(c, -1, 14f); Block(c, 1, 14f);                // [X . X]
            SnowRamp(c, 0, 0, 20f, 26f, 1.3f);
            Low(c, -1, 33f); Low(c, 0, 33f); Low(c, 1, 33f);    // [J J J]
            PackageRow(c, 0, 3f, 14f); PackageRow(c, 0, 3f, 29f);
            Add(FB);

            c = new Chunk("Medium_FB_TaxiGlide", SegmentDifficulty.Medium);
            Low(c, -1, 10f); Low(c, 1, 10f);                    // [J . J]
            HopCar(c, 0, 30f, 16f);                             // A taxi sliding down the middle (stops at 14).
            Block(c, -1, 22f); Block(c, 1, 22f);                // [X taxi X]
            AirPackages(c, 0, 15f, 20f, 25f);
            Add(FB);

            c = new Chunk("Medium_FB_WhiteOut", SegmentDifficulty.Medium);
            Wall(c, -1, 8f); Wall(c, 1, 8f);                    // [X . X]
            High(c, 0, 18f);                                    // [. S .]
            Wall(c, -1, 28f); Low(c, 0, 28f); Wall(c, 1, 28f);  // [X J X]
            PackageRow(c, 0, 0f, 8f, 23f);
            Mystery(c, 0, 0f, 33f);
            Add(FB);

            c = new Chunk("Hard_FB_IceWallTwin", SegmentDifficulty.Hard);
            KickerWall(c, 4f, -1, 0, Board, packageLane: -1);   // Left two lanes have the kicker.
            Block(c, 1, 34f);                                   // After landing.
            Add(FB);

            c = new Chunk("Hard_FB_Avalanche", SegmentDifficulty.Hard);
            High(c, -1, 7f); High(c, 0, 7f); High(c, 1, 7f);    // [S S S]
            Low(c, -1, 15f); Low(c, 0, 15f); Low(c, 1, 15f);    // [J J J]
            High(c, -1, 24f); Wall(c, 0, 24f); High(c, 1, 24f); // [S X S]
            Low(c, -1, 33f); Low(c, 0, 33f); Low(c, 1, 33f);    // [J J J]
            PackageRow(c, 0, 0f, 11f); PackageRow(c, 1, 0f, 28f);
            Add(FB);

            c = new Chunk("Hard_FB_TruckSide", SegmentDifficulty.Hard);
            KickerRoof(c, -1, 4f);                              // Left kicker -> truck roof (16..36).
            Block(c, 0, 22f); Low(c, 1, 22f);                   // [roof X J]
            Block(c, 0, 32f); High(c, 1, 32f);                  // [roof X S]
            Add(FB);

            c = new Chunk("Hard_FB_SnowConvoy", SegmentDifficulty.Hard);
            Convoy(c, 0, 18f, 3, 10f);                          // Middle convoy (stops at 8 / 13.4 / 18.8).
            Squeeze(c, -1, 6f, 18f); Squeeze(c, 1, 6f, 18f);    // Ice walls both sides: onto the roofs.
            Low(c, -1, 30f); Low(c, 1, 30f);                    // [J taxi J]
            AirPackages(c, 0, 10f, 15f, 20f);
            Add(FB);

            c = new Chunk("Hard_FB_Bobsled", SegmentDifficulty.Hard);
            Squeeze(c, -1, 5f, 35f); Squeeze(c, 1, 5f, 35f);    // A 30 m ice channel down the middle...
            Low(c, 0, 12f); High(c, 0, 26f);                    // ...hop, then duck.
            PackageRow(c, 0, 0f, 7f, 19f, 32f);
            Bonus(c);
            Add(FB);

            c = new Chunk("Hard_FB_BigAirTaxis", SegmentDifficulty.Hard);
            SnowRamp(c, 4f, 12f, 1.8f, 6.5f);                   // The big one...
            HopCar(c, -1, 30f, 10f); HopCar(c, 1, 30f, 10f);    // ...then taxis both sides (stop at 20).
            Block(c, 0, 28f);                                   // [taxi X taxi]
            AirPackages(c, -1, 21f); AirPackages(c, 1, 26f);
            Add(FB);

            // =========================================================== ZERO-G (air time)
            c = new Chunk("Easy_ZG_Craters", SegmentDifficulty.Easy);
            Low(c, -1, 10f); Low(c, 1, 20f); Low(c, 0, 30f);    // One crater lip per row.
            PackageRow(c, -1, 2.6f, 10f); PackageRow(c, 1, 2.6f, 20f); PackageRow(c, 0, 2.6f, 30f);
            Add(ZG);

            c = new Chunk("Easy_ZG_PadHop", SegmentDifficulty.Easy);
            Pad(6f, 12f, 1.2f, 0);                              // Middle pad...
            Block(c, -1, 9f); Block(c, 1, 9f);                  // ...[X pad X]
            High(c, -1, 30f); High(c, 0, 30f); High(c, 1, 30f); // [S S S]
            PackageRow(c, 0, 2.4f, 15f, 19f);
            Add(ZG);

            c = new Chunk("Easy_ZG_Satellites", SegmentDifficulty.Easy);
            Block(c, 0, 10f);                                   // [. X .]
            Block(c, -1, 22f);                                  // [X . .]
            Block(c, 1, 32f);                                   // [. . X]
            PackageRow(c, 0, 0f, 22f); PackageRow(c, -1, 0f, 32f);
            Mystery(c, 1, 0f, 16f);
            Add(ZG);

            c = new Chunk("Easy_ZG_LowOrbit", SegmentDifficulty.Easy);
            High(c, -1, 12f); High(c, 0, 12f); High(c, 1, 12f); // [S S S]
            Low(c, -1, 26f); Low(c, 1, 26f);                    // [J . J]
            PackageRow(c, -1, 2.6f, 26f); PackageRow(c, 1, 2.6f, 26f);
            Add(ZG);

            c = new Chunk("Easy_ZG_Bridge", SegmentDifficulty.Easy);
            Wedge(c, "RampUp", 4f, 12f, 2f, 0f, LaneWidth * 3f, "Ramp");
            Platform(c, 12f, 24f, 2f, 0f, LaneWidth * 3f);
            Wedge(c, "RampDown", 32f, 24f, 2f, 0f, LaneWidth * 3f, "Ramp");
            Block(c, -1, 18f, 2f); Block(c, 1, 18f, 2f);        // [X . X] up on the bridge
            Mystery(c, 0, 2f, 22f);
            Add(ZG);

            c = new Chunk("Easy_ZG_TaxiFloat", SegmentDifficulty.Easy);
            Low(c, -1, 10f); Low(c, 1, 10f);                    // [J . J]
            HopCar(c, 0, 28f, 14f);                             // Floaty hop onto a taxi (stops at 14).
            AirPackages(c, 0, 15f, 20f);
            Add(ZG);

            c = new Chunk("Medium_ZG_ForceFieldLeft", SegmentDifficulty.Medium);
            KickerWall(c, 4f, -1, -1, Rocket);                  // Left pad only.
            Add(ZG);

            c = new Chunk("Medium_ZG_ForceFieldOuter", SegmentDifficulty.Medium);
            SnowRamp(c, 1, 1, 4f, 10f, KickLip, 4.5f);          // A pad on the right...
            KickerWall(c, 4f, -1, -1, Rocket);                  // ...and on the left: pick either.
            Add(ZG);

            c = new Chunk("Medium_ZG_PadSlalom", SegmentDifficulty.Medium);
            Pad(5f, 11f, 1.2f, -1);                             // Left pad...
            Block(c, 0, 8f); Block(c, 1, 8f);                   // [pad X X]
            Pad(20f, 26f, 1.3f, 0);                             // ...then the middle one.
            Block(c, -1, 23f); Block(c, 1, 23f);                // [X pad X]
            PackageRow(c, -1, 2.4f, 14f); PackageRow(c, 0, 2.4f, 29f);
            Add(ZG);

            c = new Chunk("Medium_ZG_AsteroidBelt", SegmentDifficulty.Medium);
            Block(c, -1, 7f); Block(c, 0, 7f);                  // [X X .]
            Block(c, -1, 16f); Block(c, 1, 16f);                // [X . X]
            Block(c, 0, 25f); Block(c, 1, 25f);                 // [. X X]
            Low(c, -1, 33f); Block(c, 0, 33f);                  // [J X .]
            PackageRow(c, 1, 0f, 7f); PackageRow(c, 0, 0f, 16f); PackageRow(c, -1, 2.6f, 33f);
            Add(ZG);

            c = new Chunk("Medium_ZG_Moonbridge", SegmentDifficulty.Medium);
            Wedge(c, "RampUp", 4f, 12f, 2.5f, 0f, ObstacleWidth, "Ramp");   // A one-lane bridge down the middle.
            Platform(c, 12f, 28f, 2.5f, 0f, ObstacleWidth);
            Wedge(c, "RampDown", 34f, 28f, 2.5f, 0f, ObstacleWidth, "Ramp");
            Wall(c, -1, 16f); Wall(c, 1, 24f);                  // The side lanes get walls.
            PackageRow(c, 0, 2.5f, 15f, 20f, 25f);
            Add(ZG);

            c = new Chunk("Medium_ZG_TaxiRelay", SegmentDifficulty.Medium);
            Convoy(c, -1, 14f, 2, 7f);                          // Left convoy (stops at 7 / 12.4).
            Convoy(c, 1, 26f, 2, 8f);                           // Right convoy (stops at 18 / 23.4).
            Block(c, 0, 12f); Block(c, 0, 28f);                 // Middle blocked twice.
            AirPackages(c, -1, 9f, 14f); AirPackages(c, 1, 20f, 25f);
            Add(ZG);

            c = new Chunk("Medium_ZG_Spacewalk", SegmentDifficulty.Medium);
            Low(c, -1, 8f); Low(c, 0, 8f); Low(c, 1, 8f);       // [J J J] floaty...
            High(c, -1, 20f); High(c, 0, 20f); High(c, 1, 20f); // [S S S] ...duck...
            Low(c, -1, 32f); Low(c, 0, 32f);                    // [J J .]
            PackageRow(c, 0, 2.6f, 8f); PackageRow(c, 1, 0f, 32f);
            Add(ZG);

            c = new Chunk("Medium_ZG_PadStairs", SegmentDifficulty.Medium);
            Pad(4f, 10f, 1.2f, -1); Block(c, 0, 7f); Block(c, 1, 7f);       // [pad X X]
            Pad(14f, 20f, 1.4f, 0); Block(c, -1, 17f); Block(c, 1, 17f);    // [X pad X]
            Pad(24f, 30f, 1.6f, 1); Block(c, -1, 27f); Block(c, 0, 27f);    // [X X pad]
            PackageRow(c, -1, 2.4f, 12f); PackageRow(c, 0, 2.6f, 22f); PackageRow(c, 1, 2.8f, 33f);
            Add(ZG);

            c = new Chunk("Hard_ZG_ForceFieldDuo", SegmentDifficulty.Hard);
            KickerWall(c, 4f, 0, 1, Rocket, packageLane: 0);    // Middle + right pads.
            Block(c, -1, 33f); Block(c, 1, 33f);                // [X . X] after landing.
            Add(ZG);

            c = new Chunk("Hard_ZG_MeteorShower", SegmentDifficulty.Hard);
            Block(c, 0, 6f);                                    // [. X .]
            Block(c, -1, 13f); Block(c, 1, 13f);                // [X . X]
            Block(c, -1, 20f); Block(c, 0, 20f);                // [X X .]
            Block(c, -1, 27f); Block(c, 0, 27f); Low(c, 1, 27f); // [X X J]
            Block(c, -1, 34f); Block(c, 1, 34f);                // [X . X]
            PackageRow(c, 0, 0f, 13f); PackageRow(c, 1, 2.6f, 27f);
            Add(ZG);

            c = new Chunk("Hard_ZG_StarBridge", SegmentDifficulty.Hard);
            Wedge(c, "RampUp", 4f, 12f, 3f, 0f, LaneWidth * 3f, "Ramp");
            Platform(c, 12f, 28f, 3f, 0f, LaneWidth * 3f);
            Wedge(c, "RampDown", 36f, 28f, 3f, 0f, LaneWidth * 3f, "Ramp");
            Block(c, -1, 15f, 3f); Block(c, 1, 15f, 3f);        // [X . X] on the bridge
            Block(c, 0, 24f, 3f);                               // [. X .]
            Mystery(c, -1, 3f, 26f);
            Add(ZG);

            c = new Chunk("Hard_ZG_CometTrail", SegmentDifficulty.Hard);
            HopCar(c, -1, 16f, 8f, speed: 6f);                  // stops at 8
            HopCar(c, 0, 24f, 10f, speed: 9f);                  // stops at 14
            HopCar(c, 1, 32f, 10f, speed: 7f);                  // stops at 22
            HopCar(c, -1, 33f, 10f, speed: 8f);                 // stops at 23
            AirPackages(c, -1, 9f); AirPackages(c, 0, 15f); AirPackages(c, 1, 23f);
            Add(ZG);

            c = new Chunk("Hard_ZG_Gravity", SegmentDifficulty.Hard);
            High(c, -1, 7f); High(c, 0, 7f); High(c, 1, 7f);    // [S S S]
            Low(c, -1, 16f); High(c, 0, 16f); Low(c, 1, 16f);   // [J S J]
            Wall(c, -1, 25f); Low(c, 0, 25f); Wall(c, 1, 25f);  // [X J X]
            High(c, -1, 33f); High(c, 0, 33f); High(c, 1, 33f); // [S S S]
            PackageRow(c, 0, 2.6f, 25f); PackageRow(c, -1, 0f, 11f);
            Add(ZG);

            c = new Chunk("Hard_ZG_PadGauntlet", SegmentDifficulty.Hard);
            Pad(4f, 10f, 1.5f, 0); Block(c, -1, 7f); Block(c, 1, 7f);       // [X pad X]
            Wall(c, -1, 17f); Wall(c, 0, 17f);                              // [X X .]
            Pad(21f, 27f, 1.3f, 1); Block(c, -1, 24f); Block(c, 0, 24f);    // [X X pad]
            High(c, -1, 34f); High(c, 0, 34f); High(c, 1, 34f);             // [S S S]
            PackageRow(c, 0, 2.6f, 13f); PackageRow(c, 1, 2.6f, 30f);
            Add(ZG);
        }
    }
}
