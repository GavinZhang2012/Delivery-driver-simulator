using DeliveryDriver.Player;
using DeliveryDriver.Track;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// TEMPORARY greybox harness for testing the moveset on a static test track.
    /// Starts the run, lets you hot-swap themes with 1/2/3, loops the track, restarts with R.
    /// The real RunManager (pooled chunks, choice tunnels, fail screen) replaces this later.
    /// </summary>
    public class GreyboxRunTester : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerController player;
        [SerializeField] private RunSpeed runSpeed;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Transform obstaclesRoot;
        [SerializeField] private Renderer[] groundRenderers;
        [SerializeField] private Renderer[] laneLineRenderers;

        [Header("Themes")]
        [SerializeField] private TrackTheme[] themes;
        [SerializeField, Min(0)] private int startThemeIndex = 0;

        [Header("Look")]
        [Tooltip("Greybox phase: show each map's colours as plain greys. Untick once real colours/art come in.")]
        [SerializeField] private bool monochrome = true;

        [Header("Test Track")]
        [Tooltip("When the player passes this Z they're moved back by the same amount (track is built to repeat).")]
        [SerializeField, Min(50f)] private float loopLength = 1200f;
        [Tooltip("Ability-gated obstacles closer than this don't pop in when you switch maps (no surprise walls).")]
        [SerializeField, Min(0f)] private float popInSafeDistance = 25f;

        public PlayerController Player => player;
        public RunSpeed RunSpeed => runSpeed;
        public Transform ObstaclesRoot => obstaclesRoot;
        public TrackTheme[] Themes => themes;
        public int ThemeIndex { get; private set; }
        public string CrashReason { get; private set; }
        public int Loops { get; private set; }

        private BreakableBarrier[] barriers;
        private Obstacle[] gatedObstacles;
        private MaterialPropertyBlock block;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        /// <summary>Every obstacle on the test track (for bots/tests).</summary>
        public Obstacle[] AllObstacles { get; private set; }

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            AllObstacles = obstaclesRoot != null ? obstaclesRoot.GetComponentsInChildren<Obstacle>(true) : new Obstacle[0];
            barriers = obstaclesRoot != null ? obstaclesRoot.GetComponentsInChildren<BreakableBarrier>(true) : new BreakableBarrier[0];
            gatedObstacles = System.Array.FindAll(AllObstacles, o => o.RequiredAbility != ThemeAbility.None);
        }

        private void Start()
        {
            player.Crashed += OnCrashed;
            ApplyTheme(startThemeIndex);
            runSpeed.Begin();
        }

        private void OnDestroy()
        {
            if (player != null) player.Crashed -= OnCrashed;
        }

        private void Update()
        {
            if (GameInput.RestartPressed) { SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); return; }

            int n = GameInput.NumberPressed();
            if (n >= 0 && n < themes.Length && !player.IsCrashed) ApplyTheme(n);

            Vector3 p = player.transform.position;
            if (p.z > loopLength)
            {
                player.Teleport(new Vector3(p.x, p.y, p.z - loopLength));
                ResetTrack();
                Loops++;
            }
        }

        /// <summary>Rebuild broken barriers and re-apply which gated obstacles this map allows.</summary>
        public void ResetTrack()
        {
            foreach (var b in barriers) b.ResetBarrier();
            RefreshGatedObstacles();
        }

        /// <summary>
        /// Only keep obstacles the current map can actually pass (e.g. punch walls only on Main Street).
        /// The pooled chunk spawner will apply the same rule (Obstacle.IsPassableWith) when it spawns.
        /// </summary>
        private void RefreshGatedObstacles()
        {
            MovementModifiers mods = player.Modifiers;
            float pz = player.transform.position.z;
            foreach (var o in gatedObstacles)
            {
                bool allowed = o.IsPassableWith(mods);
                bool tooClose = o.transform.position.z > pz && o.transform.position.z - pz < popInSafeDistance;
                if (allowed && tooClose && !o.gameObject.activeSelf) continue;   // Don't spawn a wall in your face.
                o.gameObject.SetActive(allowed);
            }
        }

        public void ApplyTheme(int index)
        {
            if (themes == null || themes.Length == 0) return;
            ThemeIndex = Mathf.Clamp(index, 0, themes.Length - 1);
            TrackTheme t = themes[ThemeIndex];
            player.ApplyTheme(t);
            RefreshGatedObstacles();
            if (t == null) { Debug.LogWarning($"[GreyboxRunTester] Theme slot {ThemeIndex} is empty."); return; }

            // Monochrome: the road stays a mid grey (so dark blocks and white signs read on every map).
            Tint(groundRenderers, monochrome ? Grey(Mathf.Lerp(0.45f, 0.75f, t.groundColor.grayscale)) : t.groundColor);
            Tint(laneLineRenderers, monochrome ? Color.white : t.laneLineColor);
            if (viewCamera != null) viewCamera.backgroundColor = monochrome ? Grey(t.skyColor.grayscale) : t.skyColor;
            RenderSettings.fog = t.fogDensity > 0f;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = monochrome ? Grey(t.fogColor.grayscale) : t.fogColor;
            RenderSettings.fogDensity = t.fogDensity;
        }

        private static Color Grey(float v) => new Color(v, v, v);

        private void Tint(Renderer[] renderers, Color c)
        {
            if (renderers == null) return;
            block.SetColor(BaseColor, c);
            foreach (var r in renderers) if (r != null) r.SetPropertyBlock(block);   // No material asset gets modified.
        }

        private void OnCrashed(string reason)
        {
            CrashReason = reason;
            runSpeed.Stop();
        }
    }
}
