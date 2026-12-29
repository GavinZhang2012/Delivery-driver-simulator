namespace DeliveryDriver.Track
{
    /// <summary>What a lane asks of the player at one obstacle row.</summary>
    public enum LaneClear { Open, Jump, Slide, Punch, Dodge }

    /// <summary>
    /// One row of obstacles across the 3 lanes, in chunk-local Z (the chunk's authored layout).
    /// Obstacles whose Z ranges are within the spawner's Row Merge Gap form one row, so a
    /// staggered formation counts as a single row.
    /// Built by <see cref="TrackSegment.GetRows"/>; used by the SegmentSpawner's reaction spacing.
    /// </summary>
    public class ObstacleRow
    {
        /// <summary>Near and far edges of the row (chunk-local, before any spacing stretch).</summary>
        public float front, back;
        /// <summary>Lanes -1 / 0 / 1 at index 0 / 1 / 2.</summary>
        public readonly LaneClear[] lanes = { LaneClear.Open, LaneClear.Open, LaneClear.Open };
        /// <summary>Seconds you may still be in the air after this row (kicker walls / roofs): the next row waits that long.</summary>
        public float airSeconds;
        /// <summary>This row is a kicker's lip (you leave the ground here).</summary>
        public bool launches;
        /// <summary>This row is a KickerObstacle (wall / roof) that its kicker launches you over / onto.</summary>
        public bool kickerTarget;

        public bool HasOpenLane => lanes[0] == LaneClear.Open || lanes[1] == LaneClear.Open || lanes[2] == LaneClear.Open;

        /// <summary>No open lane: every way through needs a Jump, Slide or Punch.</summary>
        public bool IsForcedAction => !HasOpenLane;

        /// <summary>
        /// True when this row has an open lane in a lane where <paramref name="prev"/> could be cleared by
        /// a jump/slide/punch, so the player can land and keep going without changing lanes.
        /// </summary>
        public bool IsAlignedAfter(ObstacleRow prev)
        {
            for (int i = 0; i < 3; i++)
            {
                var p = prev.lanes[i];
                if ((p == LaneClear.Jump || p == LaneClear.Slide || p == LaneClear.Punch) && lanes[i] == LaneClear.Open) return true;
            }
            return false;
        }

        /// <summary>Folds another obstacle's demand on a lane into this row ("worst" wins; jump + slide = dodge).</summary>
        public void Combine(int laneIndex, LaneClear c)
        {
            var cur = lanes[laneIndex];
            if (cur == c || c == LaneClear.Open) return;
            if (cur == LaneClear.Open) { lanes[laneIndex] = c; return; }
            if ((cur == LaneClear.Jump && c == LaneClear.Slide) || (cur == LaneClear.Slide && c == LaneClear.Jump)) { lanes[laneIndex] = LaneClear.Dodge; return; }
            if (c > cur) lanes[laneIndex] = c;
        }

        public override string ToString()
        {
            static char C(LaneClear l) => l switch { LaneClear.Open => '.', LaneClear.Jump => 'J', LaneClear.Slide => 'S', LaneClear.Punch => 'P', _ => 'X' };
            return $"[{C(lanes[0])}{C(lanes[1])}{C(lanes[2])}] z {front:0.0}-{back:0.0}";
        }
    }
}
