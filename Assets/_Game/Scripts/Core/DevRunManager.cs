using DeliveryDriver.Player;
using DeliveryDriver.Track;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// Dev Map run glue: applies the starting map, hot-swaps maps with 1/2/3, restarts with R
    /// (or the HUD button), and keeps the look per map. The real RunManager (choice tunnels,
    /// fail screen, currency) grows out of this later.
    /// </summary>
    public class DevRunManager : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerController player;
        [SerializeField] private SegmentSpawner spawner;
        [SerializeField] private Camera viewCamera;

        [Header("Maps")]
        [SerializeField] private TrackTheme[] themes = new TrackTheme[0];
        [Tooltip("-1 = plain Dev Map profile (base moveset, no map rules).")]
        [SerializeField, Min(-1)] private int startThemeIndex = 0;

        [Header("Look")]
        [Tooltip("Dev Map colour guide: road stays neutral grey on every map. Untick to use each map's own colours.")]
        [SerializeField] private bool neutralRoad = true;
        [Tooltip("Fog density for the plain Dev Map profile (no map). Maps use their TrackTheme's Fog Density.")]
        [SerializeField, Range(0f, 0.05f)] private float devFogDensity = 0.011f;

        public PlayerController Player => player;
        public SegmentSpawner Spawner => spawner;
        /// <summary>Distance-based difficulty (sits on this GameObject). Null = the player's old time curve.</summary>
        public DifficultyRamp Ramp => ramp != null ? ramp : ramp = GetComponent<DifficultyRamp>();
        private DifficultyRamp ramp;
        public TrackTheme[] Themes => themes;
        /// <summary>Index into Themes, or -1 for the plain Dev Map profile.</summary>
        public int ThemeIndex { get; private set; }
        public int StartThemeIndex => startThemeIndex;
        public string CrashReason { get; private set; }

        private static readonly Color DevSky = new Color(0.66f, 0.74f, 0.82f);

        private void OnEnable() => ChoiceTunnel.MapChosen += OnMapChosen;
        private void OnDisable() => ChoiceTunnel.MapChosen -= OnMapChosen;

        private void Start()
        {
            player.Crashed += OnCrashed;
            ApplyTheme(startThemeIndex);
            spawner.Rebuild();   // Lay the run with this map's pool and intro (the spawner may have laid a track before the map was set).
        }

        private void OnDestroy()
        {
            if (player != null) player.Crashed -= OnCrashed;
        }

        private void OnMapChosen(int index)
        {
            if (!player.IsCrashed) ApplyTheme(index);
        }

        /// <summary>Lays a Choice Tunnel just ahead. False if the spawner has no tunnel prefab.</summary>
        public bool SpawnChoiceTunnelNow() => spawner != null && spawner.SpawnChoiceTunnelNow(Mathf.Max(25f, player.ForwardSpeed * 1.2f));

        /// <summary>Plain Dev Map: base moveset with no map rules, neutral grey road, sky-coloured fog.</summary>
        public void ApplyDevProfile()
        {
            ThemeIndex = -1;
            player.ApplyTheme(null);
            spawner.SetTheme(MovementModifiers.Identity, Grey(0.5f));
            spawner.SetSpacingOverrides(0f, 0f);
            spawner.SetChunkPool(null);   // Dev Map: every chunk.
            spawner.SetIntroChunks(null);
            if (Ramp != null) Ramp.SetTheme(null);
            if (viewCamera != null) viewCamera.backgroundColor = DevSky;
            ApplyFog();
        }

        private void Update()
        {
            if (GameInput.RestartPressed) { Restart(); return; }
            int n = GameInput.NumberPressed();
            if (n >= 0 && n < themes.Length && !player.IsCrashed) ApplyTheme(n);
        }

        /// <summary>Fresh run: reloads the scene and skips the title overlay.</summary>
        public void Restart()
        {
            GameFlow.SkipTitleOnNextLoad = true;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public void ApplyTheme(int index)
        {
            if (index < 0 || themes == null || themes.Length == 0) { ApplyDevProfile(); return; }
            ThemeIndex = Mathf.Clamp(index, 0, themes.Length - 1);
            TrackTheme t = themes[ThemeIndex];
            player.ApplyTheme(t);
            if (t == null) { Debug.LogWarning($"[DevRunManager] Map slot {ThemeIndex} is empty."); return; }

            Color road = neutralRoad ? Grey(Mathf.Lerp(0.42f, 0.62f, t.groundColor.grayscale)) : t.groundColor;
            spawner.SetTheme(t.movement, new SurfaceSet
            {
                road = t.roadMaterial, sidewalk = t.sidewalkMaterial, curb = t.curbMaterial,
                roadTile = t.roadTileMetres, sidewalkTile = t.sidewalkTileMetres, curbTile = t.sidewalkTileMetres,
                roadTint = road,
            });
            spawner.SetSpacingOverrides(t.minReactionTime, t.postActionRecoveryTime);
            spawner.SetChunkPool(t.chunkPool);   // This map's own chunks from here on (track already laid stays).
            spawner.SetIntroChunks(t.introChunks);   // ...opening with its showcase chunk(s).
            if (Ramp != null) Ramp.SetTheme(t);
            if (viewCamera != null) viewCamera.backgroundColor = t.skyColor;
            ApplyFog();
        }

        /// <summary>
        /// Distance fog for the current map: ExponentialSquared, coloured like the sky so the far street
        /// melts into the horizon. Runs on every map switch (Choice Tunnel, 1/2/3) and every frame after,
        /// so dragging a TrackTheme's Fog Density slider in Play Mode shows immediately. Visual only.
        /// </summary>
        private void ApplyFog()
        {
            TrackTheme t = ThemeIndex >= 0 && themes != null && ThemeIndex < themes.Length ? themes[ThemeIndex] : null;
            float density = t != null ? t.fogDensity : devFogDensity;
            Color colour = t != null ? t.FogColor : DevSky;
            bool on = density > 0f;
            if (RenderSettings.fog != on) RenderSettings.fog = on;
            if (RenderSettings.fogMode != FogMode.ExponentialSquared) RenderSettings.fogMode = FogMode.ExponentialSquared;
            if (RenderSettings.fogColor != colour) RenderSettings.fogColor = colour;
            if (!Mathf.Approximately(RenderSettings.fogDensity, density)) RenderSettings.fogDensity = density;
        }

        private void LateUpdate() => ApplyFog();

        private static Color Grey(float v) => new Color(v, v, v);

        private void OnCrashed(string reason) => CrashReason = reason;
    }
}
