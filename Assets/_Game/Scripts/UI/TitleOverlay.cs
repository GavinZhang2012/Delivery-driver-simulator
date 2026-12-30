using DeliveryDriver.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// Minimal title overlay shown on Play: game name, best Tips / Distance, Start Shift, plus the
    /// How to Play, Upgrades / Shop and Settings panels. The run is frozen behind it (GameFlow holds Time.timeScale
    /// at 0) until Start is pressed.
    /// </summary>
    public class TitleOverlay : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameFlow flow;
        [SerializeField] private ShopPanel shop;
        [SerializeField] private SettingsPanel settings;
        [SerializeField] private HowToPlayPanel howToPlay;

        [Header("Panel")]
        [SerializeField] private GameObject panel;
        [Tooltip("The part hidden while the Shop or Settings is open (the dim backdrop stays).")]
        [SerializeField] private GameObject content;
        [SerializeField] private TMP_Text recordsText;
        [SerializeField] private Button startButton;
        [SerializeField] private Button shopButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button howToPlayButton;
        [SerializeField] private Button quitButton;

        public bool IsShowing => panel != null && panel.activeSelf;

        private void Awake()
        {
            if (flow == null) return;
            RunHUD.Hook(startButton, flow.StartShift);
            RunHUD.Hook(quitButton, flow.QuitGame);
            RunHUD.Hook(shopButton, () => { if (shop != null) shop.Open(content); });
            RunHUD.Hook(settingsButton, () => { if (settings != null) settings.Open(content); });
            RunHUD.Hook(howToPlayButton, () => { if (howToPlay != null) howToPlay.Open(content); });
        }

        private void OnEnable()
        {
            if (flow != null) flow.StateChanged += Show;
            UpgradeManager.Purchased += OnPurchased;
        }

        private void OnDisable()
        {
            if (flow != null) flow.StateChanged -= Show;
            UpgradeManager.Purchased -= OnPurchased;
        }

        private void Start() { if (flow != null) Show(flow.Current); }

        private void OnPurchased(UpgradeType _) => RefreshRecords();

        private void Show(GameFlow.State s)
        {
            bool on = s == GameFlow.State.Title;
            if (panel != null) panel.SetActive(on);
            if (on) RefreshRecords();
        }

        private void RefreshRecords()
        {
            if (recordsText == null) return;
            float d = SaveManager.BestDistance;
            int t = SaveManager.BestTips, life = SaveManager.TotalLifetimeTips;
            recordsText.text = d <= 0f && t <= 0
                ? "No shifts on record. Fresh meat."
                : $"Best Tips  <b>{t}</b>        Best Distance  <b>{d:0} m</b>\n<size=75%>Lifetime Tips  {life}      Spendable  ${UpgradeManager.Wallet}</size>";
        }

        private void Update()
        {
            // Enter starts too (not Space: that's jump, and would fire on the first frame). Not while a panel is open.
            if (IsShowing && !GameFlow.OverlayBlocksKeys && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) flow.StartShift();
        }
    }
}
