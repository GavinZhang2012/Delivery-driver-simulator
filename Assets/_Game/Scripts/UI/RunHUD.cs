using DeliveryDriver.Core;
using DeliveryDriver.Player;
using DeliveryDriver.Track;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// In-run HUD (uGUI + TextMeshPro): Tips, Distance, Score, the current order, active
    /// power-ups with time left, pickup/miss banners, and a Pause button with its pause panel.
    /// Read-only: it never changes gameplay, it just shows numbers and calls GameFlow.
    /// </summary>
    public class RunHUD : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameFlow flow;
        [SerializeField] private DeliveryDirector director;

        [Header("HUD")]
        [SerializeField] private GameObject hudRoot;
        [SerializeField] private TMP_Text tipsText;
        [SerializeField] private TMP_Text distanceText;
        [SerializeField] private TMP_Text scoreText;
        [SerializeField] private TMP_Text orderText;
        [SerializeField] private TMP_Text powerUpText;
        [SerializeField] private TMP_Text bannerText;
        [SerializeField] private Button pauseButton;

        [Header("Pause panel")]
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private GameObject pauseBox;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button menuButton;
        [SerializeField] private SettingsPanel settings;

        [Header("Banners")]
        [SerializeField] private Color powerUpColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color missColor = new Color(1f, 0.35f, 0.3f);
        [SerializeField, Min(0.2f)] private float bannerSeconds = 1.6f;

        private PlayerController player;
        private DeliveryCarrier carrier;
        private PowerUpManager powerUps;
        private float bannerUntil = -1f, lastMissSeen = -1f;
        private int shownTips = -1, shownDistance = -1, shownScore = -1;

        private void Awake()
        {
            if (flow == null) return;
            player = flow.Player;
            if (player != null)
            {
                carrier = player.GetComponent<DeliveryCarrier>();
                powerUps = player.GetComponent<PowerUpManager>();
            }
            Hook(pauseButton, flow.TogglePause);
            Hook(resumeButton, flow.Resume);
            Hook(settingsButton, () => { if (settings != null) settings.Open(pauseBox); });
            Hook(retryButton, flow.RetryShift);
            Hook(menuButton, flow.QuitToMenu);
        }

        private void OnEnable()
        {
            if (flow != null) flow.StateChanged += Show;
            if (powerUps != null) { powerUps.PowerUpStarted += OnPowerUp; powerUps.ShieldPopped += OnShieldPopped; }
        }

        private void OnDisable()
        {
            if (flow != null) flow.StateChanged -= Show;
            if (powerUps != null) { powerUps.PowerUpStarted -= OnPowerUp; powerUps.ShieldPopped -= OnShieldPopped; }
        }

        private void Start()
        {
            if (bannerText != null) bannerText.gameObject.SetActive(false);
            if (flow != null) Show(flow.Current);
        }

        /// <summary>Clicking a button selects it, and a selected button eats Space/Enter: clear it.</summary>
        public static void Hook(Button b, UnityEngine.Events.UnityAction action)
        {
            if (b == null) return;
            b.onClick.AddListener(action);
            b.onClick.AddListener(() => { if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null); });
        }

        private void Show(GameFlow.State s)
        {
            if (hudRoot != null) hudRoot.SetActive(s == GameFlow.State.Running || s == GameFlow.State.Paused);
            if (pausePanel != null) pausePanel.SetActive(s == GameFlow.State.Paused);
            if (s != GameFlow.State.Paused && settings != null && settings.IsOpen) settings.Close();
        }

        private void OnPowerUp(PowerUpType t) => Banner($"? {PowerUpManager.DisplayName(t).ToUpperInvariant()} !", powerUpColor);
        private void OnShieldPopped() => Banner("POP!  Bubble Wrap saved you", powerUpColor);

        private void Banner(string text, Color c)
        {
            if (bannerText == null) return;
            bannerText.text = text;
            bannerText.color = c;
            bannerText.gameObject.SetActive(true);
            bannerUntil = Time.time + bannerSeconds;
        }

        private void Update()
        {
            if (player == null || hudRoot == null || !hudRoot.activeSelf) return;

            // Numbers only rebuild their strings when they change (no per-frame garbage).
            if (carrier != null)
            {
                if (carrier.deliveredTips != shownTips) { shownTips = carrier.deliveredTips; tipsText.text = $"TIPS  <b>{shownTips}</b>"; }
                if (carrier.score != shownScore) { shownScore = carrier.score; if (scoreText != null) scoreText.text = $"Score {shownScore}"; }
            }
            int d = Mathf.FloorToInt(player.Distance);
            if (d != shownDistance) { shownDistance = d; distanceText.text = $"{d} m"; }

            if (orderText != null)
                orderText.text = director != null && !player.IsCrashed ? director.Status : "";

            if (powerUpText != null)
            {
                string active = powerUps != null && !player.IsCrashed ? powerUps.Summary : "";
                powerUpText.text = active.Length > 0 ? "<size=70%>POWER-UPS</size>\n" + active : "";
            }

            if (director != null && director.LastMissTime > lastMissSeen && Time.time - director.LastMissTime < 0.1f)
            {
                lastMissSeen = director.LastMissTime;
                Banner($"MISSED DELIVERY\n<size=60%>{director.LastMissReason}</size>", missColor);
            }
            if (bannerText != null && bannerText.gameObject.activeSelf && Time.time > bannerUntil)
                bannerText.gameObject.SetActive(false);
        }
    }
}
