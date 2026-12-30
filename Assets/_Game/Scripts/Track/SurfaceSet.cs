using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// The ground materials for the current map (from its TrackTheme): road, sidewalk and curb, each with a
    /// texture tile size in metres. Null material = the chunk's own greybox material (with the map's road tint).
    /// Textured surfaces get world-anchored tiling (TrackSegment.ApplySurfaces), so they never stretch when a
    /// chunk is stretched for row spacing and they run on seamlessly from one pooled chunk to the next.
    /// </summary>
    public sealed class SurfaceSet
    {
        public Material road, sidewalk, curb;
        public float roadTile = 4f, sidewalkTile = 2.5f, curbTile = 2.5f;
        /// <summary>Greybox road colour (used only when there's no road material).</summary>
        public Color roadTint = new Color(0.5f, 0.5f, 0.5f);
    }
}
