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

        /// <summary>Plain Dev Map: base moveset with no map rules, neutral grey road, no fog.</summary>
        public void ApplyDevProfile()
        {
            ThemeIndex = -1;
            player.ApplyTheme(null);
            spawner.SetTheme(MovementModifiers.Identity, Grey(0.5f));
            spawner.SetSpacingOverrides(0f, 0f);
            spawner.SetChunkPool(null);   // Dev Map: every chunk.
            if (Ramp != null) Ramp.SetTheme(null);
            if (viewCamera != null) viewCamera.backgroundColor = DevSky;
            RenderSettings.fog = false;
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
            spawner.SetTheme(t.movement, road);
            spawner.SetSpacingOverrides(t.minReactionTime, t.postActionRecoveryTime);
            spawner.SetChunkPool(t.chunkPool);   // This map's own chunks from here on (track already laid stays).
            if (Ramp != null) Ramp.SetTheme(t);
            if (viewCamera != null) viewCamera.backgroundColor = t.skyColor;
            RenderSettings.fog = t.fogDensity > 0f;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = t.fogColor;
            RenderSettings.fogDensity = t.fogDensity;
        }

        private static Color Grey(float v) => new Color(v, v, v);

        private void OnCrashed(string reason) => CrashReason = reason;
    }
}
