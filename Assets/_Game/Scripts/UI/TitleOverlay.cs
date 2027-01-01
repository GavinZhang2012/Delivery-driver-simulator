using System.Collections;
using DeliveryDriver.Core;
using DeliveryDriver.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// The main menu, over the frozen street (GameFlow holds Time.timeScale at 0 while it's up):
    ///
    ///   Splash   the courier, seen from the front, breathing (Idle clip), under the logo; the camera drifts
    ///            round him. On launch it fades in from black and the logo drops in; "[ENTER] to start your shift"
    ///   Home     Play / Shop / Settings, records and wallet (the courier moves to the right of the screen)
    ///   Levels   scroll through the maps (A / D, arrows, mouse wheel, the arrow buttons): the street behind
    ///            the menu turns into that map; Enter / Play picks it
    ///   Intro    the courier stands breathing (front view), the camera orbits round behind them into the
    ///            normal chase view, and the shift starts running (Enter / Space skips ahead)
    ///
    /// Everything runs on unscaled time. The splash only shows on launch; Quit to Menu comes back to Home.
    /// If the shift is started some other way (Stage Tester, bots) the menu just steps aside.
    /// </summary>
    public class TitleOverlay : MonoBehaviour
    {
        private enum MenuScreen { Hidden, Splash, Home, Levels, Intro }

        [Header("References")]
        [SerializeField] private GameFlow flow;
        [SerializeField] private DevRunManager run;
        [SerializeField] private ShopPanel shop;
        [SerializeField] private SettingsPanel settings;

        [Header("Screens")]
        [SerializeField] private GameObject panel;
        [SerializeField] private GameObject splash;
        [SerializeField] private TMP_Text pressEnter;

        [Header("Splash look")]
        [Tooltip("The logo image: drops in on launch, then bobs gently.")]
        [SerializeField] private RectTransform logo;
        [Tooltip("Subtitle + tagline under the logo: fade in after it lands.")]
        [SerializeField] private CanvasGroup splashTagline;
        [Tooltip("The Enter key + \"to start your shift\": fades in last; the key taps itself now and then.")]
        [SerializeField] private CanvasGroup prompt;
        [SerializeField] private RectTransform promptKey;
        [SerializeField] private TMP_Text splashRecords;
        [Tooltip("Full-screen black: fades out when the game opens.")]
        [SerializeField] private Image fadeCover;
        [Tooltip("The camera drifts side to side round the courier on the splash (metres).")]
        [SerializeField] private float splashDrift = 0.22f;
        [SerializeField] private GameObject home;
        [SerializeField] private GameObject levels;
        [Tooltip("The dark band behind Home / Levels (hidden on the splash and during the intro).")]
        [SerializeField] private GameObject sideShade;

        [Header("Home")]
        [SerializeField] private TMP_Text recordsText;
        [SerializeField] private Button playButton;
        [SerializeField] private Button shopButton;
        [SerializeField] private Button settingsButton;

        [Header("Level select")]
        [SerializeField] private TMP_Text levelCountText;
        [SerializeField] private TMP_Text levelNameText;
        [SerializeField] private TMP_Text levelSubtitleText;
        [SerializeField] private TMP_Text levelMechanicText;
        [SerializeField] private TMP_Text levelDescriptionText;
        [SerializeField] private Button prevButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private Button goButton;
        [SerializeField] private Button levelsBackButton;

        [Header("Camera")]
        [Tooltip("How far (m) the courier shifts right on screen while Home / Levels are up.")]
        [SerializeField] private float menuShift = 1.3f;
        [SerializeField, Min(0.01f)] private float shiftTime = 0.45f;

        [Header("Intro (level picked)")]
        [Tooltip("Seconds facing the courier (front view) before the camera swings round behind him.")]
        [SerializeField, Min(0f)] private float introHold = 0.8f;
        [Tooltip("Seconds for the camera to orbit from the front view to the chase view.")]
        [SerializeField, Min(0.05f)] private float swingTime = 1.6f;

        /// <summary>The splash shows once per launch.</summary>
        private static bool splashSeen;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => splashSeen = false;

        private MenuScreen screen = MenuScreen.Hidden;
        private ChaseCamera cam;
        private PlayerAnimator courier;
        private int level;
        private float shiftVel;
        private Coroutine intro;
        private float splashStart;
        private Vector2 logoBase, keyBase;
        private bool basesRead;
        private bool launched;   // The fade from black plays once per launch.

        public bool IsShowing => panel != null && panel.activeSelf;

        private void Awake()
        {
            if (flow == null) return;
            if (run == null) run = flow.GetComponent<DevRunManager>();
            RunHUD.Hook(playButton, () => Go(MenuScreen.Levels));
            RunHUD.Hook(shopButton, () => { if (shop != null) shop.Open(home); });
            RunHUD.Hook(settingsButton, () => { if (settings != null) settings.Open(home); });
            RunHUD.Hook(prevButton, () => Scroll(-1));
            RunHUD.Hook(nextButton, () => Scroll(1));
            RunHUD.Hook(goButton, StartIntro);
            RunHUD.Hook(levelsBackButton, () => Go(MenuScreen.Home));
        }

        private void OnEnable()
        {
            if (flow != null) flow.StateChanged += OnState;
            UpgradeManager.Purchased += OnPurchased;
        }

        private void OnDisable()
        {
            if (flow != null) flow.StateChanged -= OnState;
            UpgradeManager.Purchased -= OnPurchased;
        }

        private void Start()
        {
            if (flow != null) OnState(flow.Current);
        }

        /// <summary>GameFlow may announce the state before our Start: find the camera and courier on first use.</summary>
        private void Resolve()
        {
            if (cam == null && Camera.main != null) cam = Camera.main.GetComponent<ChaseCamera>();
            if (courier == null && run != null && run.Player != null) courier = run.Player.GetComponent<PlayerAnimator>();
        }

        private void OnPurchased(UpgradeType _) => RefreshRecords();

        private void OnState(GameFlow.State s)
        {
            Resolve();
            if (s == GameFlow.State.Title)
            {
                if (screen == MenuScreen.Hidden) Go(splashSeen ? MenuScreen.Home : MenuScreen.Splash);
                return;
            }
            // The shift is running (our intro finished, or something else started it): step aside.
            if (intro != null) { StopCoroutine(intro); intro = null; }
            screen = MenuScreen.Hidden;
            if (panel != null) panel.SetActive(false);
            if (cam != null) { cam.Showcase = 0f; cam.ShowcaseShift = 0f; }
            if (courier != null) courier.Showcase(false);
        }

        private void Go(MenuScreen next)
        {
            screen = next;
            if (next == MenuScreen.Splash) { splashSeen = true; BeginSplash(); }
            else if (fadeCover != null) fadeCover.gameObject.SetActive(false);   // Skipped the fade-in: no half-black screen.
            if (panel != null) panel.SetActive(next != MenuScreen.Hidden);
            if (splash != null) splash.SetActive(next == MenuScreen.Splash);
            if (home != null) home.SetActive(next == MenuScreen.Home);
            if (levels != null) levels.SetActive(next == MenuScreen.Levels);
            if (sideShade != null) sideShade.SetActive(next == MenuScreen.Home || next == MenuScreen.Levels);
            if (cam != null && next != MenuScreen.Intro) cam.Showcase = 1f;
            if (courier != null && next != MenuScreen.Intro) courier.Showcase(true);
            if (next == MenuScreen.Home) RefreshRecords();
            if (next == MenuScreen.Levels)
            {
                level = run != null ? Mathf.Max(0, run.ThemeIndex) : 0;
                if (run != null && DevRunManager.ChosenTheme < -1)   // First visit this launch: last level played.
                    level = PlayerPrefs.GetInt(SaveManager.KeyPrefix + DevRunManager.LastLevelKey, level);
                ShowLevel();
            }
        }

        // ------------------------------------------------------------------ level select

        private int LevelCount => run != null && run.Themes != null ? run.Themes.Length : 0;

        private void Scroll(int dir)
        {
            int n = LevelCount;
            if (n == 0) return;
            level = ((level + dir) % n + n) % n;
            ShowLevel();
        }

        private void ShowLevel()
        {
            int n = LevelCount;
            if (n == 0)
            {
                if (levelNameText != null) levelNameText.text = "Dev Map";
                return;
            }
            level = Mathf.Clamp(level, 0, n - 1);
            run.SelectMap(level);   // The street behind the menu becomes this map.
            var t = run.Themes[level];
            if (levelCountText != null) levelCountText.text = $"LEVEL {level + 1} / {n}";
            if (levelNameText != null) levelNameText.text = t != null ? t.displayName.ToUpperInvariant() : $"Level {level + 1}";
            if (levelSubtitleText != null) levelSubtitleText.text = t != null ? t.subtitle : "";
            if (levelMechanicText != null) levelMechanicText.text = t != null && !string.IsNullOrEmpty(t.mechanicName) ? $"E  =  {t.mechanicName}" : "";
            if (levelDescriptionText != null) levelDescriptionText.text = t != null ? t.mechanicDescription : "";
        }

        // ------------------------------------------------------------------ intro: idle, orbit, run

        private void StartIntro()
        {
            if (screen != MenuScreen.Levels || flow == null) return;
            Go(MenuScreen.Intro);
            intro = StartCoroutine(Intro());
        }

        private IEnumerator Intro()
        {
            if (courier != null) courier.Showcase(true, restart: true);
            bool skip = false;
            // Front view, courier centred, breathing.
            for (float t = 0f; t < introHold && !skip; t += Time.unscaledDeltaTime)
            {
                skip = SkipPressed();
                yield return null;
            }
            // Orbit round behind them into the chase view.
            float from = cam != null ? cam.Showcase : 0f;
            for (float t = 0f; t < swingTime && !skip; t += Time.unscaledDeltaTime)
            {
                if (cam != null) cam.Showcase = Mathf.Lerp(from, 0f, Mathf.SmoothStep(0f, 1f, t / swingTime));
                skip = SkipPressed();
                yield return null;
            }
            intro = null;
            flow.StartShift();   // OnState hands the camera and the body back to the run.
        }

        private static bool SkipPressed() =>
            Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space);

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            if (screen == MenuScreen.Hidden) return;

            // The courier slides to the right while a menu is up, back to the centre otherwise.
            if (screen == MenuScreen.Splash) AnimateSplash();
            if (cam != null)
            {
                float want = screen == MenuScreen.Home || screen == MenuScreen.Levels ? menuShift
                    : screen == MenuScreen.Splash ? splashDrift * Mathf.Sin((Time.unscaledTime - splashStart) * 0.45f) : 0f;
                cam.ShowcaseShift = Mathf.SmoothDamp(cam.ShowcaseShift, want, ref shiftVel, shiftTime, Mathf.Infinity, Time.unscaledDeltaTime);
            }
            if (pressEnter != null && screen == MenuScreen.Splash && prompt == null)
            {
                var c = pressEnter.color;
                c.a = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Cos(Time.unscaledTime * 3.2f));
                pressEnter.color = c;
            }

            if (GameFlow.OverlayBlocksKeys) return;   // Shop / Settings own the keys.
            bool enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            bool back = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace);
            switch (screen)
            {
                case MenuScreen.Splash:
                    if (enter || Input.GetMouseButtonDown(0)) Go(MenuScreen.Home);
                    break;
                case MenuScreen.Home:
                    if (enter) Go(MenuScreen.Levels);
                    else if (back) Go(MenuScreen.Splash);
                    break;
                case MenuScreen.Levels:
                    if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow) || Input.mouseScrollDelta.y > 0.1f) Scroll(-1);
                    else if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow) || Input.mouseScrollDelta.y < -0.1f) Scroll(1);
                    else if (enter) StartIntro();
                    else if (back) Go(MenuScreen.Home);
                    break;
            }
        }

        // ------------------------------------------------------------------ splash animation

        private void BeginSplash()
        {
            if (!basesRead)
            {
                basesRead = true;
                if (logo != null) logoBase = logo.anchoredPosition;
                if (promptKey != null) keyBase = promptKey.anchoredPosition;
            }
            splashStart = Time.unscaledTime;
            if (fadeCover != null)
            {
                fadeCover.gameObject.SetActive(!launched);
                fadeCover.color = new Color(0f, 0f, 0f, launched ? 0f : 1f);
            }
            launched = true;
            if (splashRecords != null)
            {
                float d = SaveManager.BestDistance;
                int t = SaveManager.BestTips;
                splashRecords.text = d <= 0f && t <= 0 ? "" : $"Best shift   {d:N0} m    |    ${t:N0} in tips";
            }
            AnimateSplash();
        }

        private static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            x = Mathf.Clamp01(x) - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        /// <summary>
        /// Launch: black fades away (0.9 s), the logo drops in with a little overshoot, the tagline then the prompt fade
        /// in. After that: the logo bobs, the Enter key taps itself every couple of seconds, the camera drifts.
        /// </summary>
        private void AnimateSplash()
        {
            float t = Time.unscaledTime - splashStart;
            if (fadeCover != null && fadeCover.gameObject.activeSelf)
            {
                float a = 1f - Mathf.Clamp01(t / 0.9f);
                fadeCover.color = new Color(0f, 0f, 0f, a);
                if (a <= 0f) fadeCover.gameObject.SetActive(false);
            }
            if (logo != null)
            {
                float drop = EaseOutBack((t - 0.2f) / 0.75f);
                float bob = Mathf.Sin(t * 1.6f) * 6f * Mathf.Clamp01(t - 1f);
                logo.anchoredPosition = logoBase + new Vector2(0f, (1f - drop) * 320f + bob);
                logo.localScale = Vector3.one * (1f + 0.012f * Mathf.Sin(t * 1.1f) * Mathf.Clamp01(t - 1f));
                logo.localRotation = Quaternion.Euler(0f, 0f, (1f - drop) * 6f);
            }
            if (splashTagline != null) splashTagline.alpha = Mathf.SmoothStep(0f, 1f, (t - 0.8f) / 0.5f);
            if (prompt != null)
            {
                prompt.alpha = Mathf.SmoothStep(0f, 1f, (t - 1.15f) / 0.5f) * (0.78f + 0.22f * Mathf.Cos(t * 3f));
            }
            if (promptKey != null)
            {
                // A tap: the key dips and squashes for a moment, every 1.8 s.
                float cyc = Mathf.Repeat(t - 1.6f, 1.8f);
                float press = t > 1.6f && cyc < 0.22f ? Mathf.Sin(cyc / 0.22f * Mathf.PI) : 0f;
                promptKey.anchoredPosition = keyBase + new Vector2(0f, -6f * press);
                promptKey.localScale = new Vector3(1f + 0.04f * press, 1f - 0.1f * press, 1f);
            }
        }

        private void RefreshRecords()
        {
            if (recordsText == null) return;
            float d = SaveManager.BestDistance;
            int t = SaveManager.BestTips;
            recordsText.text = (d <= 0f && t <= 0 ? "No shifts on record. Fresh meat." : $"Best Tips  <b>{t:N0}</b>\nBest Distance  <b>{d:N0} m</b>")
                               + $"\n<color=#FFD933>Wallet  <b>${UpgradeManager.Wallet:N0}</b></color>";
        }
    }
}
