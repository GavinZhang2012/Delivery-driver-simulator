using DeliveryDriver.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// "Shift Terminated" panel after a crash: run vs best Tips and Distance, lifetime tips,
    /// Retry Shift (fresh run, no title) and Quit to Menu (title overlay).
    /// </summary>
    public class GameOverUI : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameFlow flow;

        [Header("Panel")]
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text headline;
        [SerializeField] private TMP_Text reasonText;
        [SerializeField] private TMP_Text tipsText;
        [SerializeField] private TMP_Text distanceText;
        [SerializeField] private TMP_Text footerText;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button menuButton;

        [Header("Flavour")]
        [SerializeField] private string[] hrNotes =
        {
            "HR has been notified. HR is also a package.",
            "Your exit interview will be conducted by the parking meter.",
            "Management thanks you for your sacrifice and has docked your pay for it.",
            "The package survived. That's what matters.",
            "This incident will appear on your Permanent Courier Record.",
            "Please return your vest. And your dignity, if found.",
        };
        [SerializeField] private Color newBestColor = new Color(1f, 0.85f, 0.2f);

        public bool IsShowing => panel != null && panel.activeSelf;

        private void Awake()
        {
            if (flow == null) return;
            RunHUD.Hook(retryButton, flow.RetryShift);
            RunHUD.Hook(menuButton, flow.QuitToMenu);
        }

        private void OnEnable() { if (flow != null) flow.StateChanged += Show; }
        private void OnDisable() { if (flow != null) flow.StateChanged -= Show; }
        private void Start() { if (flow != null) Show(flow.Current); }

        private void Show(GameFlow.State s)
        {
            bool on = s == GameFlow.State.GameOver;
            if (panel != null) panel.SetActive(on);
            if (!on) return;

            var r = flow.LastRun;
            string best = $"<color=#{ColorUtility.ToHtmlStringRGB(newBestColor)}>NEW BEST!</color>";
            if (headline != null) headline.text = "SHIFT TERMINATED";
            if (reasonText != null)
                reasonText.text = $"{flow.LastCrashReason}\n<size=75%><i>{hrNotes[Random.Range(0, Mathf.Max(1, hrNotes.Length))]}</i></size>";
            if (tipsText != null)
                tipsText.text = $"Run Tips  <b>{r.tips}</b>   {(r.newBestTips ? best : "")}\n<size=80%>Best Tips  {r.bestTips}</size>";
            if (distanceText != null)
                distanceText.text = $"Run Distance  <b>{r.distance:0} m</b>   {(r.newBestDistance ? best : "")}\n<size=80%>Best Distance  {r.bestDistance:0} m</size>";
            if (footerText != null)
                footerText.text = $"Shift length {Mathf.FloorToInt(flow.LastShiftSeconds / 60f)}:{Mathf.FloorToInt(flow.LastShiftSeconds % 60f):00}   ·   Lifetime Tips {r.lifetimeTips}";
        }

        private void Update()
        {
            if (IsShowing && Input.GetKeyDown(KeyCode.Return)) flow.RetryShift();
        }
    }
}
