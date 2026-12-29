using DeliveryDriver.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// The Tip Shop (uGUI + TextMeshPro), opened from the Title Overlay. Shows the spendable Tips
    /// (lifetime total minus what's been spent) and one row per upgrade: name, what it gives, level,
    /// next cost and a Buy button that's disabled when you can't afford it or it's maxed.
    /// Purchases go through UpgradeManager; they take effect from the next shift.
    /// </summary>
    public class ShopPanel : MonoBehaviour
    {
        [System.Serializable]
        public class Row
        {
            public UpgradeType type;
            public TMP_Text nameText;
            public TMP_Text effectText;
            public TMP_Text levelText;
            public Button buyButton;
            public TMP_Text buyLabel;
        }

        [Header("Panel")]
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text walletText;
        [SerializeField] private Row[] rows = new Row[0];
        [SerializeField] private Button backButton;

        [Header("Colours")]
        [SerializeField] private Color affordable = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color locked = new Color(0.35f, 0.35f, 0.37f);

        private GameObject returnTo;
        public bool IsOpen => panel != null && panel.activeSelf;

        private void Awake()
        {
            foreach (var r in rows)
            {
                var row = r;
                RunHUD.Hook(row.buyButton, () => { UpgradeManager.TryBuy(row.type); Refresh(); });
            }
            RunHUD.Hook(backButton, Close);
            if (panel != null) panel.SetActive(false);
        }

        public void Open(GameObject hide)
        {
            returnTo = hide;
            if (returnTo != null) returnTo.SetActive(false);
            Refresh();
            panel.SetActive(true);
            GameFlow.OverlayOpen = true;
        }

        public void Close()
        {
            if (!IsOpen) return;
            panel.SetActive(false);
            if (returnTo != null) returnTo.SetActive(true);
            returnTo = null;
            GameFlow.OverlayOpen = false;
        }

        public void Refresh()
        {
            if (walletText != null)
                walletText.text = $"Tips to spend  <b>${UpgradeManager.Wallet}</b>      <size=75%>Lifetime Tips  {SaveManager.TotalLifetimeTips}   (spent {UpgradeManager.TipsSpent})</size>";
            foreach (var r in rows)
            {
                int lvl = UpgradeManager.Level(r.type), max = UpgradeManager.MaxLevel(r.type);
                bool maxed = UpgradeManager.IsMaxed(r.type);
                bool can = UpgradeManager.CanBuy(r.type);
                if (r.nameText != null) r.nameText.text = UpgradeManager.DisplayName(r.type);
                if (r.effectText != null) r.effectText.text = UpgradeManager.EffectText(r.type);
                if (r.levelText != null) r.levelText.text = max == 1 ? (lvl > 0 ? "OWNED" : "-") : $"Lv {lvl} / {max}";
                if (r.buyLabel != null) r.buyLabel.text = maxed ? "MAXED" : $"Buy  ${UpgradeManager.NextCost(r.type)}";
                if (r.buyButton != null)
                {
                    r.buyButton.interactable = can;
                    var cb = r.buyButton.colors;
                    cb.normalColor = can ? affordable : locked;
                    cb.disabledColor = locked;
                    r.buyButton.colors = cb;
                }
                if (r.buyLabel != null) r.buyLabel.color = can ? new Color(0.1f, 0.1f, 0.1f) : new Color(0.7f, 0.7f, 0.72f);
            }
        }

        private void Update()
        {
            if (IsOpen && GameInput.PausePressed) Close();
        }

        private void OnDisable() { if (IsOpen) GameFlow.OverlayOpen = false; }
    }
}
