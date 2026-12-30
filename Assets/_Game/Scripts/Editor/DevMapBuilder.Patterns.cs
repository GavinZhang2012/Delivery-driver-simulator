using System.Collections.Generic;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// The pattern chunks (added to the random pool next to the original nine). Each one is a plain
    /// 40 m greybox chunk; the SegmentSpawner's reaction spacing stretches the gaps at high speed, so
    /// rows here are authored tight and never hand-tuned per speed.
    ///
    ///   Slalom Weave         staggered tall walls: left/right switches
    ///   Jump-Slide Rhythm    full-width low barrier then overhead barrier (forced actions)
    ///   Double-Lane Squeeze  two lanes walled off, one clear lane with the packages + a guaranteed ?
    ///   Oncoming Alley       a wrong-way van drives down one lane; another lane stays clear
    ///   Delivery Stretch     no hazards, packages everywhere, a porch every 4 m
    /// </summary>
    public static partial class DevMapBuilder
    {
        private static void BuildPatternChunks(List<TrackSegment> list)
        {
            // ---------------- Slalom Weave
            // The open lane only ever moves ONE lane per row: reaction spacing guarantees time to react,
            // not to cross two lanes (at 30 m/s on Frostbite a two-lane hop doesn't fit in 0.45 s).
            var c = new Chunk("Easy_Weave", SegmentDifficulty.Easy);
            Wall(c, -1, 12f); Wall(c, 0, 12f);    // open: right
            Wall(c, -1, 26f); Wall(c, 1, 26f);    // open: middle
            PackageRow(c, 1, 0f, 9f, 12f, 15f); PackageRow(c, 0, 0f, 24f, 27f, 30f);
            Mystery(c, 0, 0f, 19f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_SlalomWeave", SegmentDifficulty.Medium);
            Wall(c, -1, 8f); Wall(c, 0, 8f);      // open: right
            Wall(c, -1, 18f); Wall(c, 1, 18f);    // open: middle
            Wall(c, 0, 28f); Wall(c, 1, 28f);     // open: left
            PackageRow(c, 1, 0f, 8f); PackageRow(c, 0, 0f, 18f); PackageRow(c, -1, 0f, 28f, 32f);
            Mystery(c, 0, 0f, 13f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_SlalomZigzag", SegmentDifficulty.Hard);
            Wall(c, -1, 7f); Wall(c, 0, 7f);      // right
            Wall(c, -1, 15f); Wall(c, 1, 15f);    // middle
            Wall(c, 0, 23f); Wall(c, 1, 23f);     // left
            Wall(c, -1, 31f); Wall(c, 1, 31f);    // middle
            PackageRow(c, 1, 0f, 7f); PackageRow(c, 0, 0f, 15f, 31f); PackageRow(c, -1, 0f, 23f);
            Mystery(c, -1, 0f, 19f);
            Houses(c);
            list.Add(c.Save());

            // ---------------- Jump-Slide Rhythm
            c = new Chunk("Easy_JumpSlide", SegmentDifficulty.Easy);
            Low(c, -1, 12f); Low(c, 0, 12f); Low(c, 1, 12f);
            High(c, -1, 28f); High(c, 0, 28f); High(c, 1, 28f);
            PackageRow(c, 0, 0f, 18f, 21f);
            Mystery(c, 1, 0f, 20f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_JumpSlideRhythm", SegmentDifficulty.Medium);
            Low(c, -1, 8f); Low(c, 0, 8f); Low(c, 1, 8f);
            High(c, -1, 18f); High(c, 0, 18f); High(c, 1, 18f);
            Low(c, -1, 28f); Low(c, 0, 28f); Low(c, 1, 28f);
            PackageRow(c, 0, 0f, 13f); PackageRow(c, -1, 0f, 23f); PackageRow(c, 1, 0f, 33f);
            Mystery(c, 0, 0f, 23f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_RhythmMix", SegmentDifficulty.Hard);
            Low(c, -1, 8f); High(c, 0, 8f); Low(c, 1, 8f);      // [J S J]
            High(c, -1, 18f); Low(c, 0, 18f); High(c, 1, 18f);  // [S J S]
            Low(c, -1, 28f); Wall(c, 0, 28f); High(c, 1, 28f);  // [J X S]
            PackageRow(c, 0, 0f, 13f, 23f);
            Mystery(c, -1, 0f, 23f);
            Houses(c);
            list.Add(c.Save());

            // ---------------- Double-Lane Squeeze (bonus: the ? spot always gets a parcel)
            c = new Chunk("Easy_Squeeze", SegmentDifficulty.Easy);
            Squeeze(c, -1, 12f, 27f); Squeeze(c, 1, 12f, 27f);
            PackageRow(c, 0, 0f, 14f, 25f);
            Mystery(c, 0, 0f, 20f);
            Bonus(c);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Medium_Squeeze", SegmentDifficulty.Medium);
            Squeeze(c, -1, 7f, 16f); Squeeze(c, 0, 7f, 16f);    // clear lane: right
            Squeeze(c, -1, 25f, 34f); Squeeze(c, 1, 25f, 34f);  // clear lane: middle (one lane over)
            PackageRow(c, 1, 0f, 9f, 15f); PackageRow(c, 0, 0f, 27f, 33f);
            Mystery(c, 1, 0f, 12f);
            Bonus(c);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_SqueezeGauntlet", SegmentDifficulty.Hard);
            Squeeze(c, -1, 6f, 15f); Squeeze(c, 1, 6f, 15f); Low(c, 0, 10f);        // [X J X]
            Squeeze(c, 0, 24f, 33f); Squeeze(c, 1, 24f, 33f); High(c, -1, 28f);    // [S X X]
            PackageRow(c, 0, 0f, 13f); PackageRow(c, -1, 0f, 31f);
            Mystery(c, 0, 0f, 19f);
            Bonus(c);
            Houses(c);
            list.Add(c.Save());

            // ---------------- Oncoming Alley (a van drives toward you; it stops where its sweep ends)
            c = new Chunk("Medium_OncomingAlley", SegmentDifficulty.Medium);
            Oncoming(c, -1, 32f, 22f);   // Sweeps z 8..34 in the left lane.
            Low(c, 0, 20f);
            PackageRow(c, 1, 0f, 10f, 18f, 26f);
            Mystery(c, 1, 0f, 22f);
            Houses(c);
            list.Add(c.Save());

            c = new Chunk("Hard_OncomingDouble", SegmentDifficulty.Hard);
            Oncoming(c, -1, 32f, 23f);   // Left lane, z 7..34.
            Oncoming(c, 1, 27f, 18f);    // Right lane, z 7..29.
            Low(c, 0, 18f);              // The escape lane still asks for a hop.
            PackageRow(c, 0, 0f, 12f, 24f, 30f);
            Houses(c);
            list.Add(c.Save());

            // ---------------- Breather / Delivery Stretch (no hazards, dense porches)
            c = new Chunk("Easy_DeliveryStretch", SegmentDifficulty.Easy);
            PackageRow(c, -1, 0f, 6f, 10f); PackageRow(c, 0, 0f, 16f, 20f, 24f); PackageRow(c, 1, 0f, 28f, 32f);
            Mystery(c, 0, 0f, 12f);
            Houses(c, dense: true);
            list.Add(c.Save());

            c = new Chunk("Easy_PorchParade", SegmentDifficulty.Easy);
            PackageRow(c, 1, 0f, 6f); PackageRow(c, 0, 0f, 12f, 24f); PackageRow(c, -1, 0f, 18f); PackageRow(c, 1, 0f, 30f);
            Mystery(c, -1, 0f, 30f);
            Houses(c, dense: true);
            list.Add(c.Save());
        }

        /// <summary>Tall thin wall: too high to jump, too low to slide under. Dodge only.</summary>
        private static void Wall(Chunk c, int lane, float z)
        {
            var box = Box("FullWall", c.Obstacles, new Vector3(LX(lane), 2.25f, z), new Vector3(ObstacleWidth, 4.5f, 1f), "Wall", obstacleLayer);
            Reason(box.AddComponent<Obstacle>(), "Discovered the wall was load-bearing. So was your face.");
            SkinBlock(box, Mathf.RoundToInt(z * 5f) + lane);   // Tall construction hoarding (red wall if the models are missing).
        }

        /// <summary>
        /// A lane walled off from z0 to z1, built from 3 m tall blocks laid end to end (each under the
        /// lane-wall depth, so the stretch keeps them as one obstacle row with no gaps).
        /// </summary>
        private static void Squeeze(Chunk c, int lane, float z0, float z1)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / 3f));
            float len = (z1 - z0) / n;
            for (int i = 0; i < n; i++)
            {
                var box = Box("SqueezeWall", c.Obstacles, new Vector3(LX(lane), 2f, z0 + len * (i + 0.5f)), new Vector3(ObstacleWidth, 4f, len), "Wall", obstacleLayer);
                Reason(box.AddComponent<Obstacle>(), "Squeezed into a gap that was never there");
                SkinBlock(box, i + lane * 7);   // Hoarding along the lane (red blocks if the models are missing).
            }
        }

        /// <summary>Wrong-way delivery van: parked at z until you get close, then drives `travel` metres toward you.</summary>
        private static void Oncoming(Chunk c, int lane, float z, float travel)
        {
            var van = Box("OncomingVan", c.Obstacles, new Vector3(LX(lane), 1.1f, z), new Vector3(ObstacleWidth, 2.2f, 4f), "Oncoming", obstacleLayer);
            var hazard = van.AddComponent<MovingHazard>();
            Reason(hazard, "Head-on with a rival courier going the wrong way");
            Set(hazard, "travel", travel);
            foreach (float x in new[] { -0.8f, 0.8f })   // Headlights on the side facing you (local, unscaled via a child).
                Prim(PrimitiveType.Cube, "Headlight", van.transform, new Vector3(x / ObstacleWidth, -0.15f, -0.51f), new Vector3(0.5f / ObstacleWidth, 0.25f / 2.2f, 0.04f), "Headlight");
            SkinVehicle(van, Pick(VanModels, van.transform.localPosition));   // Post van / service truck from the vehicle pack.
        }

        private static void Bonus(Chunk c) => Set(c.Segment, "bonusMystery", true);

        /// <summary>
        /// Extra package spots: every 3 m in every lane (z 6..33) where a package can actually be reached,
        /// i.e. no obstacle in or over the spot, not in an oncoming van's path, and not on top of an
        /// existing package / ? spot. Sits on whatever ground is there (road, ramp, platform).
        /// The DeliveryDirector still decides how many are switched on per chunk.
        /// </summary>
        /// <summary>
        /// Keeps every chunk busy: wherever the authored layout leaves 14 m or more of road with nothing in ANY lane
        /// (no obstacle, hazard path, ramp, platform or parked car), one single-lane hurdle (or duck sign) goes in
        /// the middle of it, repeated until no gap that long is left. A single-lane jump / slide is always passable,
        /// so the chunk stays fair; the spawner's reaction spacing still pushes rows apart at speed.
        /// Skipped for breathers (no obstacles at all), kicker chunks (nothing may sit between a kicker and its wall)
        /// and the Choice Tunnel. Chunks with anything you ride up on only get hurdles: a duck sign could catch
        /// you in the air.
        /// </summary>
        private static void FillGaps(Chunk c)
        {
            var obstacles = c.Obstacles.GetComponentsInChildren<Obstacle>(true);
            if (obstacles.Length == 0) return;
            if (c.Root.GetComponentInChildren<SnowboardRamp>(true) != null || c.Root.GetComponentInChildren<KickerObstacle>(true) != null) return;
            Physics.SyncTransforms();

            var spans = new List<Vector2>();
            bool elevated = false;
            foreach (var o in obstacles)
            {
                var col = o.GetComponent<Collider>();
                if (col == null) continue;
                var b = col.bounds;
                if (o is MovingHazard mh)
                {
                    b = mh.SweepOf(b);
                    // Hop cars lift you up; flyers are head height: no duck signs that could catch you mid-jump.
                    if (mh.Pass != MovingHazard.PassBy.Dodge) elevated = true;
                }
                spans.Add(new Vector2(b.min.z, b.max.z));
            }
            foreach (var col in c.Geometry.GetComponentsInChildren<Collider>(true))
            {
                if (col.isTrigger || col.gameObject.layer != groundLayer) continue;
                var b = col.bounds;
                if (b.max.y < 0.2f || b.size.z > ChunkLength - 1f) continue;   // Road / curbs.
                spans.Add(new Vector2(b.min.z, b.max.z));
                elevated = true;
            }

            const float MinGap = 14f, From = TrackSegment.FlatZone + 2f, To = ChunkLength - TrackSegment.FlatZone - 2f;
            int seed = c.Name.GetHashCode();
            for (int guard = 0; guard < 8; guard++)
            {
                spans.Sort((p, q) => p.x.CompareTo(q.x));
                float cursor = From, bestA = 0f, bestLen = 0f;
                foreach (var s in spans)
                {
                    if (s.y < cursor) continue;
                    if (s.x > cursor && s.x - cursor > bestLen) { bestLen = s.x - cursor; bestA = cursor; }
                    cursor = Mathf.Max(cursor, s.y);
                }
                if (To - cursor > bestLen) { bestLen = To - cursor; bestA = cursor; }
                if (bestLen < MinGap) break;

                float z = bestA + bestLen * 0.5f;
                int h = Mathf.Abs(seed ^ (int)(z * 97f) ^ (guard * 7919));
                int lane = h % 3 - 1;
                if (!elevated && (h / 3) % 2 == 1) High(c, lane, z); else Low(c, lane, z);
                spans.Add(new Vector2(z - 0.3f, z + 0.3f));
            }
        }

        private static void AutoPackageSpots(Chunk c)
        {
            Physics.SyncTransforms();
            int groundMask = 1 << groundLayer, obstacleMask = 1 << obstacleLayer;
            var taken = new List<Vector3>();
            foreach (var s in c.PackageSlots) foreach (var p in s.GetComponentsInChildren<PackagePickup>(true)) taken.Add(p.transform.position);
            foreach (var s in c.MysterySlots) foreach (var m in s.GetComponentsInChildren<MysteryParcel>(true)) taken.Add(m.transform.position);
            var vans = c.Obstacles.GetComponentsInChildren<MovingHazard>(true);

            for (int lane = -1; lane <= 1; lane++)
                for (float z = 6f; z <= 33f; z += 3f)
                {
                    float x = LX(lane);
                    bool near = false;
                    foreach (var t in taken) if (Mathf.Abs(t.x - x) < 1f && Mathf.Abs(t.z - z) < 2.5f) near = true;
                    if (near) continue;

                    bool inVanPath = false;
                    foreach (var v in vans)
                    {
                        var b = v.SweepOf(v.GetComponent<Collider>().bounds);
                        if (x > b.min.x - 0.3f && x < b.max.x + 0.3f && z > b.min.z - 2f && z < b.max.z + 2f) inVanPath = true;
                    }
                    if (inVanPath) continue;

                    if (!Physics.Raycast(new Vector3(x, 30f, z), Vector3.down, out RaycastHit hit, 40f, groundMask, QueryTriggerInteraction.Ignore)) continue;
                    float y = hit.point.y;
                    // Clear of obstacles where the driver would be (with a little margin front and back).
                    if (Physics.CheckBox(new Vector3(x, y + 1.05f, z), new Vector3(1.2f, 0.95f, 1.8f), Quaternion.identity, obstacleMask, QueryTriggerInteraction.Ignore)) continue;

                    PackageRow(c, lane, y, z);
                    taken.Add(new Vector3(x, y, z));
                }
        }
    }
}
