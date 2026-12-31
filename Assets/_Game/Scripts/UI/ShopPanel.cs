using DeliveryDriver.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// The Tip Shop (uGUI + TextMeshPro), opened from the main menu. Shows the spendable Tips (lifetime total
    /// minus what's been spent) and one card per upgrade: name, what it's for, what you have now and what the
    /// next level gives, level pips, and a Buy button (greyed when you can't afford it, MAXED at the top).
    /// A purchase flashes its card and the wallet. Purchases go through UpgradeManager; they take effect from
    /// the next shift. Runs on unscaled time (the game is frozen behind the menu).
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
            [Tooltip("Optional: one-line description.")]
            public TMP_Text blurbText;
            [Tooltip("Optional: one square per level (extra squares hide).")]
            public Image[] pips = new Image[0];
            [Tooltip("Optional: the card background (flashes on purchase).")]
            public Image card;
        }

        [Header("Panel")]
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text walletText;
        [SerializeField] private Row[] rows = new Row[0];
        [SerializeField] private Button backButton;

        [Header("Colours")]
        [SerializeField] private Color affordable = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color locked = new Color(0.35f, 0.35f, 0.37f);
        [SerializeField] private Color pipOn = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color pipOff = new Color(0.32f, 0.32f, 0.35f);
        [SerializeField] private Color cardColour = new Color(0.22f, 0.22f, 0.24f);
        [SerializeField] private Color flashColour = new Color(0.55f, 0.45f, 0.1f);
        [SerializeField, Min(0.05f)] private float flashTime = 0.5f;

        private GameObject returnTo;
        private Row flashRow;
        private float flashUntil;
        public bool IsOpen => panel != null && panel.activeSelf;

        private void Awake()
        {
            foreach (var r in rows)
            {
                var row = r;
                RunHUD.Hook(row.buyButton, () =>
                {
                    if (UpgradeManager.TryBuy(row.type)) { flashRow = row; flashUntil = Time.unscaledTime + flashTime; }
                    Refresh();
                });
            }
            RunHUD.Hook(backButton, Close);
            if (panel != null) panel.SetActive(false);
        }

        public void Open(GameObject hide)
        {
            returnTo = hide;
            if (returnTo != null) returnTo.SetActive(false);
            flashRow = null;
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
                walletText.text = $"Wallet  <b>${UpgradeManager.Wallet:N0}</b>      <size=70%><color=#B8B8BC>Lifetime Tips {SaveManager.TotalLifetimeTips:N0}   |   spent {UpgradeManager.TipsSpent:N0}</color></size>";
            foreach (var r in rows)
            {
                int lvl = UpgradeManager.Level(r.type), max = UpgradeManager.MaxLevel(r.type);
                bool maxed = UpgradeManager.IsMaxed(r.type);
                bool can = UpgradeManager.CanBuy(r.type);
                if (r.nameText != null) r.nameText.text = UpgradeManager.DisplayName(r.type);
                if (r.blurbText != null) r.blurbText.text = UpgradeManager.Blurb(r.type);
                if (r.effectText != null)
                    r.effectText.text = maxed
                        ? $"{UpgradeManager.EffectAt(r.type, lvl)}   <color=#FFD933>(max)</color>"
                        : lvl == 0 && max == 1
                            ? $"<color=#FFD933>{UpgradeManager.EffectAt(r.type, 1)}</color>"
                            : $"{UpgradeManager.EffectAt(r.type, lvl)}   <color=#8A8A90>></color>   <color=#FFD933>{UpgradeManager.EffectAt(r.type, lvl + 1)}</color>";
                if (r.levelText != null) r.levelText.text = max == 1 ? (lvl > 0 ? "OWNED" : "") : $"Lv {lvl} / {max}";
                if (r.pips != null)
                    for (int i = 0; i < r.pips.Length; i++)
                    {
                        if (r.pips[i] == null) continue;
                        r.pips[i].gameObject.SetActive(i < max);
                        r.pips[i].color = i < lvl ? pipOn : pipOff;
                    }
                if (r.buyLabel != null)
                {
                    int cost = UpgradeManager.NextCost(r.type);
                    r.buyLabel.text = maxed ? "MAXED" : can ? $"Buy  ${cost:N0}" : $"${cost:N0}";
                    r.buyLabel.color = can ? new Color(0.1f, 0.1f, 0.1f) : new Color(0.7f, 0.7f, 0.72f);
                }
                if (r.buyButton != null)
                {
                    r.buyButton.interactable = can;
                    var cb = r.buyButton.colors;
                    cb.normalColor = can ? affordable : locked;
                    cb.disabledColor = locked;
                    r.buyButton.colors = cb;
                }
                if (r.card != null) r.card.color = cardColour;
            }
        }

        private void Update()
        {
            if (!IsOpen) return;
            if (GameInput.PausePressed || Input.GetKeyDown(KeyCode.Backspace)) { Close(); return; }
            if (flashRow != null && flashRow.card != null)
            {
                float k = Mathf.Clamp01((flashUntil - Time.unscaledTime) / flashTime);
                flashRow.card.color = Color.Lerp(cardColour, flashColour, k);
                if (k <= 0f) flashRow = null;
            }
        }

        private void OnDisable() { if (IsOpen) GameFlow.OverlayOpen = false; }
    }
}
