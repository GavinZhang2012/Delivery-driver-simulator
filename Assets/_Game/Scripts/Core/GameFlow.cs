using System;
using DeliveryDriver.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// The shift's game loop: Title -> Running <-> Paused -> GameOver -> (Retry | Menu).
    ///
    /// It only freezes time (Time.timeScale) and listens for the crash, so movement, physics,
    /// power-ups and delivery maths are untouched. The UI scripts (TitleOverlay, RunHUD,
    /// GameOverUI) just follow <see cref="StateChanged"/> and call the public methods.
    ///
    /// Retry and Quit to Menu reload the scene, so every run starts from a fresh, clean state
    /// (no half-reset pools or timers). Retry skips the title; Menu shows it.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public enum State { Title, Running, Paused, GameOver }

        [Header("References")]
        [SerializeField] private DevRunManager run;

        [Header("Flow")]
        [Tooltip("Show the title overlay on Play. Untick to drop straight into the run (quick iteration).")]
        [SerializeField] private bool showTitle = true;
        [Tooltip("Seconds after the crash before the Shift Terminated panel appears (lets the wipeout play).")]
        [SerializeField, Min(0f)] private float gameOverDelay = 1.1f;
        [Tooltip("Seconds (real time) to ease Time.timeScale down to 0 when pausing. Controls lock instantly.")]
        [SerializeField, Min(0f)] private float pauseEaseTime = 0.12f;

        public State Current { get; private set; } = State.Running;
        public event Action<State> StateChanged;
        /// <summary>The last finished run (valid once Current == GameOver).</summary>
        public SaveManager.RunResult LastRun { get; private set; }
        public string LastCrashReason { get; private set; } = "";
        public float LastShiftSeconds { get; private set; }
        /// <summary>True while the crash has happened but the panel is still waiting for the wipeout.</summary>
        public bool GameOverPending => pendingGameOver;
        /// <summary>True when launched by a bot (-ddtest / -ddplay): no title, records saved under a test prefix.</summary>
        public static bool BotMode { get; private set; }

        /// <summary>Set before reloading the scene to start the next run without the title.</summary>
        public static bool SkipTitleOnNextLoad { get; set; }
        /// <summary>Show the title on the next load even in bot mode (the autotest checks the title).</summary>
        public static bool ForceTitleOnNextLoad { get; set; }
        /// <summary>A menu panel (Settings, Shop) is open on top: Esc/P belong to it, not to pause/resume.</summary>
        public static bool OverlayOpen
        {
            get => overlayOpen;
            set { if (overlayOpen && !value) overlayClosedFrame = Time.frameCount; overlayOpen = value; }
        }
        private static bool overlayOpen;
        private static int overlayClosedFrame = -1;
        /// <summary>True while an overlay is open, and on the frame one closed (its Esc mustn't also resume).</summary>
        public static bool OverlayBlocksKeys => overlayOpen || overlayClosedFrame == Time.frameCount;

        public PlayerController Player => run != null ? run.Player : null;

        private DeliveryCarrier carrier;
        private bool pendingGameOver;
        private float crashTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            SkipTitleOnNextLoad = false;
            ForceTitleOnNextLoad = false;
            overlayOpen = false;
            overlayClosedFrame = -1;
            GameInput.GameplayBlocked = false;
            BotMode = false;
            foreach (string a in Environment.GetCommandLineArgs())
                if (a == "-ddtest" || a == "-ddplay") BotMode = true;
            SaveManager.KeyPrefix = BotMode ? "ddbot_" : "";
        }

        private void Awake()
        {
            if (run == null) run = GetComponent<DevRunManager>();
            carrier = run != null && run.Player != null ? run.Player.GetComponent<DeliveryCarrier>() : null;
        }

        private void Start()
        {
            if (Player != null) Player.Crashed += OnCrashed;
            bool title = (showTitle && !BotMode && !SkipTitleOnNextLoad) || ForceTitleOnNextLoad;
            SkipTitleOnNextLoad = false;
            ForceTitleOnNextLoad = false;
            SetState(title ? State.Title : State.Running);
        }

        private void OnDestroy()
        {
            if (Player != null) Player.Crashed -= OnCrashed;
            Time.timeScale = 1f;
            GameInput.GameplayBlocked = false;
            OverlayOpen = false;
        }

        private void Update()
        {
            if (GameInput.PausePressed && !OverlayBlocksKeys)
            {
                if (Current == State.Running) Pause();
                else if (Current == State.Paused) Resume();
            }

            // Pausing eases time to a stop (real time); the controls were already locked in SetState.
            if (Current == State.Paused && Time.timeScale > 0f)
                Time.timeScale = pauseEaseTime <= 0f ? 0f : Mathf.MoveTowards(Time.timeScale, 0f, Time.unscaledDeltaTime / pauseEaseTime);

            if (pendingGameOver && Time.unscaledTime - crashTime >= gameOverDelay)
            {
                pendingGameOver = false;
                if (Player != null && Player.IsCrashed) SetState(State.GameOver);
            }

            // Bots and the Stage Tester respawn the player in place: carry on with the run.
            if ((Current == State.GameOver || pendingGameOver) && Player != null && !Player.IsCrashed)
            {
                pendingGameOver = false;
                SetState(State.Running);
            }
        }

        // ------------------------------------------------------------------ actions (UI buttons)

        public void StartShift()
        {
            if (Current == State.Title) SetState(State.Running);
        }

        public void Pause()
        {
            if (Current == State.Running && !pendingGameOver) SetState(State.Paused);
        }

        public void Resume()
        {
            if (Current == State.Paused) SetState(State.Running);
        }

        public void TogglePause()
        {
            if (Current == State.Paused) Resume(); else Pause();
        }

        /// <summary>Fresh run straight away, no title.</summary>
        public void RetryShift()
        {
            Time.timeScale = 1f;
            if (run != null) run.Restart();   // Reloads the scene with SkipTitleOnNextLoad set.
            else { SkipTitleOnNextLoad = true; ReloadScene(); }
        }

        /// <summary>Back to the title overlay (fresh scene).</summary>
        public void QuitToMenu()
        {
            Time.timeScale = 1f;
            SkipTitleOnNextLoad = false;
            ReloadScene();
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private static void ReloadScene() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

        // ------------------------------------------------------------------ internals

        private void OnCrashed(string reason)
        {
            // Freeze the run's numbers at the moment of the crash: a package still in the air
            // that lands afterwards doesn't count.
            LastCrashReason = reason;
            LastShiftSeconds = Player.RunTime;
            int tips = carrier != null ? carrier.deliveredTips : 0;
            LastRun = SaveManager.RecordRun(Player.Distance, tips);
            pendingGameOver = true;
            crashTime = Time.unscaledTime;
            if (Current == State.Paused) Time.timeScale = 1f;
        }

        private void SetState(State next)
        {
            Current = next;
            // Title freezes at once; Paused eases down in Update; everything else runs at full speed.
            if (next != State.Paused) Time.timeScale = next == State.Title ? 0f : 1f;
            else if (pauseEaseTime <= 0f) Time.timeScale = 0f;
            GameInput.GameplayBlocked = next != State.Running;
            StateChanged?.Invoke(next);
        }
    }
}
