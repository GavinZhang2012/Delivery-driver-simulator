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

        [Header("Readability")]
        [Tooltip("Dark translucent panel sized to the top-center order text (hidden when there's no text).")]
        [SerializeField] private RectTransform orderBacking;
        [Tooltip("Dark translucent panel behind Tips / Distance / Score.")]
        [SerializeField] private RectTransform statsBacking;
        [SerializeField] private Vector2 backingPadding = new Vector2(18f, 8f);
        [Tooltip("While the F1 debug box is showing, the order text moves down to sit this far below it.")]
        [SerializeField, Min(0f)] private float debugBoxGap = 12f;

        [Header("Tips pulse")]
        [Tooltip("TIPS grows by this fraction and flashes this colour each time money comes in.")]
        [SerializeField, Range(0f, 1f)] private float tipsPulseScale = 0.3f;
        [SerializeField] private Color tipsPulseColor = new Color(0.45f, 1f, 0.45f);
        private float tipsPulse;
        private Color tipsBaseColor;

        [Header("Banners")]
        [SerializeField] private Color powerUpColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField, Min(0.2f)] private float bannerSeconds = 1.6f;

        private PlayerController player;
        private DeliveryCarrier carrier;
        private PowerUpManager powerUps;
        private float bannerUntil = -1f;
        private int shownTips = -1, shownDistance = -1, shownScore = -1;

        private GreyboxDebugHud debugHud;
        private Canvas canvas;
        private float orderBaseY;

        private void Awake()
        {
            canvas = GetComponentInParent<Canvas>();
            debugHud = FindAnyObjectByType<GreyboxDebugHud>();   // Once, not per frame.
            if (orderText != null) orderBaseY = orderText.rectTransform.anchoredPosition.y;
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

        private MapAbilities gear;

        /// <summary>Snowboard / rocket status for the power-up corner: time left, cooldown, or ready (E).</summary>
        private string GearLine()
        {
            if (gear == null) gear = player.GetComponent<MapAbilities>();
            if (gear == null || player.IsCrashed || !gear.MapLaunches) return "";
            string n = gear.AbilityName.ToUpperInvariant();
            if (gear.GearOn) return $"<color=#7CF0FF>{n}  {gear.GearTimeLeft:0.0}s</color>";
            if (gear.CooldownLeft > 0f) return $"<color=#9AA3AD>{n}  recharging {gear.CooldownLeft:0.0}s</color>";
            return $"<color=#7CFF8A>{n} READY  [E]</color>";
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

        /// <summary>Order text clear of the debug box, and the dark panels sized to the text (after Update set it).</summary>
        private void LateUpdate()
        {
            if (hudRoot == null || !hudRoot.activeSelf) return;
            Vector2 pad = backingPadding;

            if (orderText != null)
            {
                var ort = orderText.rectTransform;
                float y = orderBaseY;
                if (debugHud != null && debugHud.StatsShowing)
                {
                    float scale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
                    y = Mathf.Min(orderBaseY, -(GreyboxDebugHud.StatsRect.yMax / scale + debugBoxGap));   // IMGUI is in screen pixels.
                }
                ort.anchoredPosition = new Vector2(ort.anchoredPosition.x, y);

                if (orderBacking != null)
                {
                    bool show = !string.IsNullOrEmpty(orderText.text);
                    if (orderBacking.gameObject.activeSelf != show) orderBacking.gameObject.SetActive(show);
                    if (show)
                    {
                        Vector2 size = orderText.GetPreferredValues(orderText.text, ort.rect.width, 0f);
                        orderBacking.sizeDelta = new Vector2(Mathf.Min(size.x, ort.rect.width) + pad.x * 2f, size.y + pad.y * 2f);
                        orderBacking.anchoredPosition = new Vector2(ort.anchoredPosition.x, y + pad.y);
                    }
                }
            }

            if (statsBacking != null && tipsText != null && distanceText != null)
            {
                float w = Mathf.Max(tipsText.preferredWidth, distanceText.preferredWidth, scoreText != null ? scoreText.preferredWidth : 0f);
                var top = tipsText.rectTransform;
                var bottom = (scoreText != null ? scoreText : distanceText).rectTransform;
                float height = (top.anchoredPosition.y) - (bottom.anchoredPosition.y - bottom.rect.height);
                statsBacking.anchoredPosition = new Vector2(top.anchoredPosition.x + pad.x, top.anchoredPosition.y + pad.y);
                statsBacking.sizeDelta = new Vector2(w + pad.x * 2f, height + pad.y * 2f);
            }
        }

        private void Update()
        {
            if (player == null || hudRoot == null || !hudRoot.activeSelf) return;

            // Numbers only rebuild their strings when they change (no per-frame garbage).
            if (carrier != null)
            {
                if (carrier.deliveredTips != shownTips)
                {
                    if (shownTips >= 0 && carrier.deliveredTips > shownTips) tipsPulse = 1f;   // Money came in: pulse the counter.
                    shownTips = carrier.deliveredTips;
                    tipsText.text = $"TIPS  <b>{shownTips}</b>";
                }
                if (carrier.score != shownScore) { shownScore = carrier.score; if (scoreText != null) scoreText.text = $"Score {shownScore}"; }
            }
            // TIPS pulse: swells and flashes green, settling back over ~0.35 s.
            if (tipsText != null)
            {
                if (tipsBaseColor.a <= 0f) tipsBaseColor = tipsText.color;
                tipsPulse = Mathf.MoveTowards(tipsPulse, 0f, Time.unscaledDeltaTime / 0.35f);
                float e = tipsPulse * tipsPulse;
                tipsText.rectTransform.localScale = Vector3.one * (1f + tipsPulseScale * e);
                tipsText.color = Color.Lerp(tipsBaseColor, tipsPulseColor, e);
            }

            int d = Mathf.FloorToInt(player.Distance);
            if (d != shownDistance) { shownDistance = d; distanceText.text = $"{d} m"; }

            if (orderText != null)
                orderText.text = director != null && !player.IsCrashed ? director.Status : "";

            if (powerUpText != null)
            {
                string active = powerUps != null && !player.IsCrashed ? powerUps.Summary : "";
                string gearLine = GearLine();
                powerUpText.text = (active.Length > 0 ? "<size=70%>POWER-UPS</size>\n" + active : "") +
                                   (gearLine.Length > 0 ? (active.Length > 0 ? "\n" : "") + gearLine : "");
            }

            if (bannerText != null && bannerText.gameObject.activeSelf && Time.time > bannerUntil)
                bannerText.gameObject.SetActive(false);
        }
    }
}
