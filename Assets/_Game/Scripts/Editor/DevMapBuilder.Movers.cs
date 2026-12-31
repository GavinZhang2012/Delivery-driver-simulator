using System.Collections.Generic;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// More moving hazards, each with its own look per map, using the usual colour code
    /// (ORANGE = jump, CYAN = slide) plus a MAGENTA stripe that means "this one moves":
    ///
    ///   Roller    rolls down a lane at you; jump it        traffic drums on every map (greybox drum / snowball / rock without the model)
    ///   Flyer     flies down a lane at head height; slide  the delivery drone on every map (greybox drone / sign / junk without it)
    ///   Crosser   rolls ACROSS all three lanes; jump it    a car (vehicle pack) on every map (greybox car / sled / hover-cart without it)
    ///
    /// Same rules as the rest: every sweep stays inside z 4..36, nothing else sits in a roller's or
    /// flyer's lane along its path, Frostbite stays straight-line and Zero-G never puts two
    /// full-width jump rows back to back. The row analysis marks each sweep as a jump / slide in
    /// every lane it reaches (MovingHazard.SweepOf), so the spawner's reaction spacing still applies.
    /// </summary>
    public static partial class DevMapBuilder
    {
        private const int MoverMS = 0, MoverFB = 1, MoverZG = 2;

        private static readonly string[] RollerName = { "RollingDrum", "Snowball", "MoonRock" };
        private static readonly string[] RollerReason =
        {
            "Flattened by a runaway oil drum",
            "Flattened by a snowball with ambitions",
            "Run over by a moon rock. In space. Somehow.",
        };
        private static readonly string[] FlyerName = { "DeliveryDrone", "BlownSign", "SpaceJunk" };
        private static readonly string[] FlyerReason =
        {
            "Intercepted by a rival's delivery drone",
            "A sign blew off in the blizzard. You read it with your face.",
            "Caught a defunct satellite with your forehead",
        };
        private static readonly string[] CrosserName = { "CrossingCar", "Sled", "HoverCart" };
        private static readonly string[] CrosserReason =
        {
            "T-boned by a car that didn't stop at the crosswalk",
            "Bowled over by an unattended sled",
            "Clipped by a hover-cart with somewhere to be",
        };

        private static void BuildMoverChunks(List<TrackSegment> list)
        {
            Chunk c;
            void Add(int map)
            {
                Houses(c);
                list.Add(c.Save());
                MorePools[map].Add(c.Name);
            }

            // =========================================================== MAIN STREET
            c = new Chunk("Easy_MS_RollingDrums", SegmentDifficulty.Easy);
            Low(c, -1, 10f);                                    // [J . .]
            Roller(c, MoverMS, 0, 30f, 14f);                    // Middle: a drum rolls at you (z ~15..31).
            PackageRow(c, 1, 0f, 14f, 22f, 30f);
            Add(MoverMS);

            c = new Chunk("Medium_MS_DroneRun", SegmentDifficulty.Medium);
            Low(c, 0, 10f);                                     // [. J .]
            Flyer(c, MoverMS, -1, 32f, 16f);                    // Drones down both outer lanes (z ~15..33)...
            Flyer(c, MoverMS, 1, 32f, 16f);
            Block(c, 0, 24f);                                   // ...[S X S]: duck under one.
            PackageRow(c, 0, 0f, 16f);
            Add(MoverMS);

            c = new Chunk("Medium_MS_TrolleyDash", SegmentDifficulty.Medium);
            Crosser(c, MoverMS, 14f, -1);                       // A car cuts across all three lanes: jump it.
            Car(c, 1, 33f, 8f);                                 // Right closed ~23..35.
            High(c, -1, 28f);                                   // [S . X]
            PackageRow(c, 0, 0f, 22f, 30f);
            Add(MoverMS);

            c = new Chunk("Hard_MS_RushDelivery", SegmentDifficulty.Hard);
            Crosser(c, MoverMS, 8f, 1);                         // Car cutting right -> left: full-width jump.
            Roller(c, MoverMS, -1, 33f, 16f, 8f);               // Left: jump the drum (z ~16..34)...
            Flyer(c, MoverMS, 0, 30f, 14f, 9f);                 // Middle: slide the drone (z ~15..31)...
            Oncoming(c, 1, 33f, 18f);                           // Right: closed. [J S X]
            Add(MoverMS);

            // =========================================================== FROSTBITE (straight lines)
            c = new Chunk("Easy_FB_Snowballs", SegmentDifficulty.Easy);
            Low(c, -1, 20f); Low(c, 1, 20f);                    // [J snowball J]
            Roller(c, MoverFB, 0, 30f, 14f);                    // A snowball down the middle (z ~15..31).
            PackageRow(c, 1, 0f, 10f, 28f);
            Add(MoverFB);

            c = new Chunk("Medium_FB_Blizzard", SegmentDifficulty.Medium);
            Low(c, -1, 8f); Low(c, 0, 8f); Low(c, 1, 8f);       // [J J J]
            Flyer(c, MoverFB, -1, 30f, 14f);                    // Three signs blow at you together...
            Flyer(c, MoverFB, 0, 30f, 14f);
            Flyer(c, MoverFB, 1, 30f, 14f);                     // ...[S S S]: stay in your lane and slide.
            PackageRow(c, 0, 0f, 12f);
            Add(MoverFB);

            c = new Chunk("Hard_FB_SledRun", SegmentDifficulty.Hard);
            Crosser(c, MoverFB, 10f, -1);                       // A sled skids across: full-width jump.
            Squeeze(c, -1, 20f, 34f); Squeeze(c, 1, 20f, 34f);  // Ice walls both sides...
            Roller(c, MoverFB, 0, 33f, 12f, 9f);                // ...[X J X] and a snowball down the channel.
            Add(MoverFB);

            // =========================================================== ZERO-G
            c = new Chunk("Easy_ZG_MoonRocks", SegmentDifficulty.Easy);
            Roller(c, MoverZG, -1, 24f, 12f, 6f);               // Left rock (z ~11..25)...
            Roller(c, MoverZG, 1, 34f, 12f, 6f);                // ...right rock (z ~21..35). [J . J]
            PackageRow(c, 0, 0f, 12f, 20f, 28f);
            Add(MoverZG);

            c = new Chunk("Medium_ZG_SpaceJunk", SegmentDifficulty.Medium);
            Wall(c, -1, 10f);                                   // [X . .]
            Flyer(c, MoverZG, 0, 32f, 16f);                     // Middle: junk drifts at you (z ~15..33)...
            Wall(c, 1, 26f);                                    // ...[. S X]
            PackageRow(c, -1, 0f, 22f, 28f);
            Add(MoverZG);

            c = new Chunk("Hard_ZG_HoverTraffic", SegmentDifficulty.Hard);
            Crosser(c, MoverZG, 8f, 1);                         // Hover-cart right -> left: full-width jump.
            Flyer(c, MoverZG, -1, 33f, 14f);                    // Left: slide (z ~18..34).
            Block(c, 0, 26f);                                   // Middle: blocked.
            Roller(c, MoverZG, 1, 33f, 14f, 7f);                // Right: jump (z ~18..34). [S X J]
            Add(MoverZG);
        }

        // ---------------------------------------------------------------- parts

        /// <summary>
        /// An unscaled root holding the hit box, so the visuals under it can spin without shearing.
        /// (Box() bakes the size into the root's scale.)
        /// </summary>
        private static MovingHazard MoverRoot(Chunk c, string name, Vector3 pos, Vector3 size, string reason)
        {
            var go = new GameObject(name) { layer = obstacleLayer };
            go.transform.SetParent(c.Obstacles, false);
            go.transform.localPosition = pos;
            go.AddComponent<BoxCollider>().size = size;
            var hazard = go.AddComponent<MovingHazard>();
            Reason(hazard, reason);
            return hazard;
        }

        /// <summary>Rolls down `lane` from z toward you for `travel` m. Low (0.9 m): jump it. Keep z - travel - 0.6 &gt;= 4.</summary>
        private static void Roller(Chunk c, int map, int lane, float z, float travel, float speed = 7f)
        {
            const float D = 0.9f;
            var h = MoverRoot(c, RollerName[map], new Vector3(LX(lane), D * 0.5f, z), new Vector3(ObstacleWidth, D, 1.2f), RollerReason[map]);
            Set(h, "travel", travel);
            Set(h, "driveSpeed", speed);
            Set(h, "passBy", (int)MovingHazard.PassBy.JumpOver);

            // The rolling part: two traffic drums (greybox without the model: a drum, or a ball on Frostbite / Zero-G).
            var spin = new GameObject("Spinner").transform;
            spin.SetParent(h.transform, false);
            if (TrafficDrums(spin, ObstacleWidth * 0.92f, D)) { }   // Two orange traffic drums (every map).
            else if (map == MoverMS)
            {
                Prim(PrimitiveType.Cylinder, "Drum", spin, Vector3.zero, new Vector3(D, ObstacleWidth * 0.46f, D), "Low").transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                foreach (float s in new[] { -1f, 1f })
                    Prim(PrimitiveType.Cube, "Stripe", spin, new Vector3(0f, 0f, s * D * 0.5f), new Vector3(ObstacleWidth * 0.94f, 0.14f, 0.06f), "Oncoming");
            }
            else
            {
                // A ball the height of the hit box, with smaller ones either side so it fills the lane.
                string part = map == MoverFB ? "Ball" : "Rock";
                Prim(PrimitiveType.Sphere, part, spin, Vector3.zero, new Vector3(D, D, D), "Low");
                foreach (float x in new[] { -0.8f, 0.8f })
                    Prim(PrimitiveType.Sphere, part, spin, new Vector3(x, 0f, 0f), new Vector3(0.75f, 0.75f, 0.75f), "Low");
                foreach (float s in new[] { -1f, 1f })
                    Prim(PrimitiveType.Cube, "Stripe", spin, new Vector3(0f, 0f, s * D * 0.5f), new Vector3(ObstacleWidth * 0.8f, 0.14f, 0.06f), "Oncoming");
            }
            Set(h, "spinner", spin);
            Set(h, "spinRadius", D * 0.5f);
        }

        /// <summary>Flies down `lane` at head height (1.1..2.3 m, like a duck sign) toward you: slide under it.</summary>
        private static void Flyer(Chunk c, int map, int lane, float z, float travel, float speed = 8f)
        {
            // Hit box 1.45..2.65 m: up where a drone flies, but its underside still below the 1.8 m standing courier
            // (slide under it; the 0.8 m slide clears it with room to spare).
            var h = MoverRoot(c, FlyerName[map], new Vector3(LX(lane), 2.05f, z), new Vector3(ObstacleWidth, 1.2f, 1f), FlyerReason[map]);
            Set(h, "travel", travel);
            Set(h, "driveSpeed", speed);
            Set(h, "passBy", (int)MovingHazard.PassBy.SlideUnder);
            var t = h.transform;

            // The delivery drone (Art/Hazards/Hazard_Drone.glb) on every map. Big: a bit wider than its lane's hit box.
            if (DroneModel(h, ObstacleWidth * 1.3f)) return;
            switch (map)
            {
                case MoverMS:   // Greybox drone: body, four rotors, a magenta eye.
                    Prim(PrimitiveType.Cube, "Body", t, new Vector3(0f, -0.15f, 0f), new Vector3(1.4f, 0.6f, 0.9f), "High");
                    foreach (float x in new[] { -0.95f, 0.95f })
                    {
                        Prim(PrimitiveType.Cube, "Arm", t, new Vector3(x * 0.6f, 0.2f, 0f), new Vector3(1.0f, 0.1f, 0.12f), "Drone");
                        foreach (float zz in new[] { -0.3f, 0.3f })
                            Prim(PrimitiveType.Cylinder, "Rotor", t, new Vector3(x, 0.3f, zz), new Vector3(0.62f, 0.02f, 0.62f), "Rotor");
                    }
                    Prim(PrimitiveType.Cube, "Eye", t, new Vector3(0f, -0.15f, -0.47f), new Vector3(0.9f, 0.18f, 0.04f), "Oncoming");
                    Prim(PrimitiveType.Cube, "Parcel", t, new Vector3(0f, -0.5f, 0f), new Vector3(0.6f, 0.2f, 0.5f), "Package");
                    break;
                case MoverFB:   // A billboard torn off in the wind, tumbling edge-on toward you.
                    Prim(PrimitiveType.Cube, "Board", t, Vector3.zero, new Vector3(ObstacleWidth, 1.2f, 0.25f), "High");
                    Prim(PrimitiveType.Cube, "Stripe", t, new Vector3(0f, 0f, -0.14f), new Vector3(ObstacleWidth * 0.9f, 0.16f, 0.04f), "Oncoming");
                    foreach (float x in new[] { -0.9f, 0.9f })   // Snapped-off posts hanging under it.
                        Prim(PrimitiveType.Cube, "Post", t, new Vector3(x, -0.45f, 0f), new Vector3(0.12f, 0.3f, 0.12f), "Rail");
                    break;
                default:        // A dead satellite: box body, solar panels out to the sides.
                    Prim(PrimitiveType.Cube, "Body", t, Vector3.zero, new Vector3(0.9f, 0.9f, 0.9f), "High");
                    foreach (float x in new[] { -0.9f, 0.9f })
                        Prim(PrimitiveType.Cube, "Panel", t, new Vector3(x, 0f, 0f), new Vector3(0.8f, 0.6f, 0.06f), "Drone");
                    Prim(PrimitiveType.Cube, "Stripe", t, new Vector3(0f, 0f, -0.47f), new Vector3(0.8f, 0.16f, 0.04f), "Oncoming");
                    break;
            }
        }

        /// <summary>
        /// Rolls ACROSS the road at z, from the outer lane `fromLane` (-1 or 1) to the other side, starting as
        /// you get close. Low (0.9 m): a full-width jump row wherever it is when you arrive.
        /// </summary>
        private static void Crosser(Chunk c, int map, float z, int fromLane, float speed = 5f)
        {
            int side = fromLane < 0 ? -1 : 1;
            // A low car (roof 1.15 m, like the taxis: jump it or land on it) side-on across the road.
            bool car = CarModelAvailable("Cubara");   // The real car on every map (greybox sled / hover-cart only without it).
            Vector3 size = car ? new Vector3(4.4f, 1.15f, 2f) : new Vector3(2f, 0.9f, 1.4f);
            var h = MoverRoot(c, CrosserName[map], new Vector3(LX(side), size.y * 0.5f, z), size, CrosserReason[map]);
            Set(h, "travel", LaneWidth * 2f);
            Set(h, "driveSpeed", speed);
            Set(h, "direction", new Vector3(-side, 0f, 0f));
            Set(h, "triggerDistance", 32f);
            Set(h, "passBy", (int)MovingHazard.PassBy.JumpOver);
            var t = h.transform;

            // A car from the vehicle pack driving side-on, on every map.
            if (car && CrossingCarModel(h, "Cubara", side)) return;
            switch (map)
            {
                case MoverMS:   // Greybox car: an orange box with a magenta stripe.
                    Prim(PrimitiveType.Cube, "Body", t, Vector3.zero, size, "Low");
                    Prim(PrimitiveType.Cube, "Stripe", t, new Vector3(0f, 0f, -size.z * 0.5f - 0.02f), new Vector3(size.x * 0.9f, 0.14f, 0.04f), "Oncoming");
                    break;
                case MoverFB:   // Sled: a low deck on two runners.
                    Prim(PrimitiveType.Cube, "Deck", t, new Vector3(0f, 0.1f, 0f), new Vector3(1.9f, 0.5f, 1.2f), "Low");
                    foreach (float zz in new[] { -0.55f, 0.55f })
                        Prim(PrimitiveType.Cube, "Runner", t, new Vector3(0f, -0.35f, zz), new Vector3(2f, 0.1f, 0.1f), "Oncoming");
                    break;
                default:        // Hover-cart: a slab floating over a glowing pad.
                    Prim(PrimitiveType.Cube, "Slab", t, new Vector3(0f, 0.15f, 0f), new Vector3(1.9f, 0.5f, 1.3f), "Low");
                    Prim(PrimitiveType.Cube, "Glow", t, new Vector3(0f, -0.3f, 0f), new Vector3(1.5f, 0.12f, 1f), "Oncoming");
                    break;
            }
        }
    }
}
