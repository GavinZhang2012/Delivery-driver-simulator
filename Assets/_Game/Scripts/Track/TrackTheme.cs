using DeliveryDriver.Core;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Everything that makes a map a map, as a data asset: name, unlock cost, physics rules, look.
    /// Gameplay code only ever reads a TrackTheme; adding a 4th map = making a new asset, no code.
    /// (Godot: a custom Resource saved as .tres.)
    /// Create one with right-click > Create > Delivery Driver > Track Theme.
    /// </summary>
    [CreateAssetMenu(menuName = "Delivery Driver/Track Theme", fileName = "TrackTheme")]
    public class TrackTheme : ScriptableObject
    {
        [Header("Identity")]
        public string themeId = "main_street";
        public string displayName = "Main Street";
        public string subtitle = "Cape & Collaterals";
        public string mechanicName = "Punch Through";
        [TextArea(2, 4)] public string mechanicDescription;

        [Header("Unlock")]
        public bool unlockedByDefault = false;
        [Tooltip("Delivery Stars needed to unlock this map.")]
        [Min(0)] public int unlockCost = 500;

        [Header("Movement Rules")]
        public MovementModifiers movement = new MovementModifiers();

        [Header("Audio")]
        [Tooltip("Background music on this map. Empty = the AudioManager's default track.")]
        public AudioClip music;

        [Header("Chunks")]
        [Tooltip("The chunks this map is built from (picked by difficulty as usual). Empty = every chunk on the SegmentSpawner. " +
                 "Keep every chunk passable on every map: a map switch keeps the track already laid ahead.")]
        public TrackSegment[] chunkPool = new TrackSegment[0];
        [Tooltip("Laid in order at the start of a run on this map (right after the start road), and next in line when you switch to this map.")]
        public TrackSegment[] introChunks = new TrackSegment[0];

        [Header("Obstacle Row Spacing (0 = use the SegmentSpawner's value)")]
        [Tooltip("Seconds of road between obstacle rows on this map (gap = speed x this).")]
        [Min(0f)] public float minReactionTime = 0f;
        [Tooltip("Seconds of road after a row with no open lane (forced jump / slide / punch) on this map.")]
        [Min(0f)] public float postActionRecoveryTime = 0f;

        [Header("Difficulty Ramp (0 = use the DifficultyRamp's value)")]
        [Tooltip("Forward speed added per 100 m travelled (m/s).")]
        [Min(0f)] public float speedRampRate = 0f;
        [Tooltip("Hard cap on the ramped forward speed (m/s). Power-ups like Espresso still go above it.")]
        [Min(0f)] public float maxForwardSpeed = 0f;
        [Tooltip("Lowest the obstacle-row reaction time may tighten to as the run ramps up (seconds).")]
        [Min(0f)] public float minReactionTimeFloor = 0f;
        [Tooltip("Extra chance per 100 m that a breather chunk is swapped for one with obstacles.")]
        [Min(0f)] public float obstacleDensityRamp = 0f;

        [Header("Greybox Look")]
        public Color groundColor = new Color(0.3f, 0.3f, 0.32f);
        public Color laneLineColor = Color.white;
        public Color skyColor = new Color(0.6f, 0.75f, 0.9f);
        [Header("Ground Materials (empty = greybox)")]
        [Tooltip("Road surface on this map (e.g. Mat_Asphalt_MainStreet). Tiled in world space, so it never stretches.")]
        public Material roadMaterial;
        [Tooltip("Sidewalk slabs on this map (e.g. Mat_Sidewalk_MainStreet).")]
        public Material sidewalkMaterial;
        [Tooltip("Raised curb strips between road and sidewalk. Empty = greybox curb.")]
        public Material curbMaterial;
        [Tooltip("Metres of road per texture tile. Keep it a divisor of 40 (a chunk) for tidy numbers.")]
        [Min(0.5f)] public float roadTileMetres = 4f;
        [Tooltip("Metres of sidewalk / curb per texture tile.")]
        [Min(0.5f)] public float sidewalkTileMetres = 2.5f;

        [Header("Distance Fog (ExponentialSquared)")]
        [Tooltip("Fog colour = Sky Color, so the far end of the street melts into the horizon. Untick to use Fog Color.")]
        public bool fogMatchesSky = true;
        [Tooltip("Used only when Fog Matches Sky is off.")]
        public Color fogColor = new Color(0.7f, 0.8f, 0.9f);
        [Tooltip("ExponentialSquared density. ~0.012-0.018: the street fades out over the last 100-150 m. 0 = no fog. Tweak live in Play Mode.")]
        [Range(0f, 0.05f)] public float fogDensity = 0.011f;
        [HideInInspector] public int fogVersion;   // DevMapBuilder: 1 = ExponentialSquared defaults, 2 = 20% thinner (each applied once).

        [Header("Sky & Light")]
        [Tooltip("Skybox material (Skybox/Cubemap with an HDRI from Art/Skies). Its cubemap also feeds glossy reflections. Empty = flat Sky Color.")]
        public Material skybox;
        [Tooltip("Use this map's own ambient colours. Off = the scene's golden-hour ambient.")]
        public bool overrideAmbient;
        public Color ambientSky = new Color(0.62f, 0.68f, 0.8f);
        public Color ambientEquator = new Color(0.6f, 0.52f, 0.46f);
        public Color ambientGround = new Color(0.28f, 0.25f, 0.23f);
        [Tooltip("Use this map's own sun colour / strength (direction stays). Off = the scene's golden-hour sun.")]
        public bool overrideSun;
        public Color sunColor = Color.white;
        [Min(0f)] public float sunIntensity = 1f;
        [Range(0f, 1f)] public float sunShadowStrength = 0.85f;
        [HideInInspector] public int skyVersion;   // DevMapBuilder: 1 = HDRI skies + matched fog / ambient / sun (applied once).

        /// <summary>The fog colour actually used.</summary>
        public Color FogColor => fogMatchesSky ? skyColor : fogColor;

        /// <summary>The skybox's cubemap (for reflections), or null.</summary>
        [Tooltip("Reflection cubemap made from a small copy of the sky (the skybox itself is a full-resolution panorama).")]
        public Cubemap reflectionCubemap;

        public Texture SkyCubemap => reflectionCubemap != null ? reflectionCubemap : skybox != null && skybox.HasProperty("_Tex") ? skybox.GetTexture("_Tex") : null;

        public string FullName => string.IsNullOrEmpty(subtitle) ? displayName : $"{displayName}: {subtitle}";
    }
}
