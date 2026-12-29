using DeliveryDriver.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// Minimal title overlay shown on Play: game name, best Tips / Distance, Start Shift.
    /// The run is frozen behind it (GameFlow holds Time.timeScale at 0) until Start is pressed.
    /// </summary>
    public class TitleOverlay : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameFlow flow;

        [Header("Panel")]
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text recordsText;
        [SerializeField] private Button startButton;
        [SerializeField] private Button quitButton;

        public bool IsShowing => panel != null && panel.activeSelf;

        private void Awake()
        {
            if (flow == null) return;
            RunHUD.Hook(startButton, flow.StartShift);
            RunHUD.Hook(quitButton, flow.QuitGame);
        }

        private void OnEnable() { if (flow != null) flow.StateChanged += Show; }
        private void OnDisable() { if (flow != null) flow.StateChanged -= Show; }
        private void Start() { if (flow != null) Show(flow.Current); }

        private void Show(GameFlow.State s)
        {
            bool on = s == GameFlow.State.Title;
            if (panel != null) panel.SetActive(on);
            if (!on || recordsText == null) return;
            float d = SaveManager.BestDistance;
            int t = SaveManager.BestTips, life = SaveManager.TotalLifetimeTips;
            recordsText.text = d <= 0f && t <= 0
                ? "No shifts on record. Fresh meat."
                : $"Best Tips  <b>{t}</b>        Best Distance  <b>{d:0} m</b>\n<size=75%>Lifetime Tips  {life}</size>";
        }

        private void Update()
        {
            // Enter starts too (not Space: that's jump, and would fire on the first frame).
            if (IsShowing && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) flow.StartShift();
        }
    }
}
