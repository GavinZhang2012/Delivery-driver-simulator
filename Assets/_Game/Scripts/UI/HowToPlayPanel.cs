using DeliveryDriver.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// How to Play (uGUI + TextMeshPro), opened from the Title Overlay: the goal, controls, each map's gear
    /// and its timer, parked cars and power-ups, in two columns. The text lives here (Left / Right) so it's
    /// one place to edit. Esc or Back closes it and returns to the title; "Replay tutorial" shows the beginner
    /// tutorial (TutorialCoach) again on the next shift.
    /// </summary>
    public class HowToPlayPanel : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text leftText;
        [SerializeField] private TMP_Text rightText;
        [SerializeField] private Button backButton;
        [Tooltip("Shows the beginner tutorial again on the next shift.")]
        [SerializeField] private Button replayTutorialButton;

        public const string Left =
            "<b><color=#FFD933>THE JOB</color></b>\n" +
            "Run through <b>brown packages</b> to pick them up. Each one lights up a house ahead: its stoop and windows glow <b>gold</b> " +
            "and a gold beacon marks the next one. Just run past it in any lane and the package is thrown to the porch: <b>+$ tips</b>. " +
            "Two stacked boxes are a <b>double</b>, worth twice as much. Missed packages cost nothing.\n" +
            "Hit an obstacle and your shift is over. The road gets faster the further you go.\n\n" +
            "<b><color=#FFD933>CONTROLS</color></b>\n" +
            "<b>A / D</b> or <b>Left / Right</b><pos=46%>switch lanes\n" +
            "<b>W / Up / Space</b><pos=46%>jump\n" +
            "<b>S / Down</b><pos=46%>slide (in the air: fast-fall)\n" +
            "<b>E</b><pos=46%>this map's gear (below)\n" +
            "<b>Esc / P</b><pos=46%>pause\n\n" +
            "<b><color=#FFD933>READING THE ROAD</color></b>\n" +
            "<color=#FF9A05>Orange</color> barrier: jump    <color=#0DCCFF>Cyan</color> sign: slide    <color=#E01414>Red</color> block: change lane\n" +
            "<color=#FF14D9>Magenta</color> cars drive at you: get out of their lane\n" +
            "<color=#29A0B8>Teal</color> parked cars are safe: run up onto them";

        public const string Right =
            "<b><color=#FFD933>THE MAPS AND THEIR GEAR (E)</color></b>\n" +
            "<b>Main Street</b>: <b>Punch</b>. Green barriers fill every lane: press E right in front of one to smash through.\n" +
            "<b>Frostbite Boulevard</b>: <b>Snowboard</b>, slippery steering. E puts the board on for <b>3 s</b> (then <b>3 s</b> to recharge). " +
            "Ride a white kicker on it to fly over violet ice walls or land on truck roofs. Press E just before the kicker.\n" +
            "<b>Zero-G Strip Mall</b>: <b>Rocket</b>, floaty jumps. Like the punch, it's for one thing: press E up to <b>2 s</b> before a white " +
            "launch pad and it fires you over the violet force field.\n" +
            "The top-right corner shows the gear's time left, its recharge, or <b>READY [E]</b>.\n\n" +
            "<b><color=#FFD933>PARKED CARS</color></b>\n" +
            "Run straight up onto a teal car and jump from roof to roof. Packages sit on the roofs and hang over the gaps. Drop into a gap " +
            "and the next car carries you back up.\n\n" +
            "<b><color=#FFD933>PERKS</color></b>\n" +
            "Yellow <b>?</b> boxes give a random power-up: Espresso Overdrive (fast and unstoppable), Bubble Wrap (blocks one hit), Package Magnet, " +
            "Express Drone (lifts you over everything), Double Tips.\n" +
            "Coloured gates switch maps. Spend tips in the <b>Shop</b> between shifts.";

        public bool IsOpen => panel != null && panel.activeSelf;

        private void ReplayTutorial()
        {
            TutorialCoach.ResetProgress();
            var label = replayTutorialButton != null ? replayTutorialButton.GetComponentInChildren<TMP_Text>() : null;
            if (label != null) label.text = "Tutorial: next shift";
        }
        private GameObject returnTo;

        private void Awake()
        {
            if (leftText != null) leftText.text = Left;
            if (rightText != null) rightText.text = Right;
            RunHUD.Hook(backButton, Close);
            RunHUD.Hook(replayTutorialButton, ReplayTutorial);
            if (panel != null) panel.SetActive(false);
        }

        public void Open(GameObject hide)
        {
            returnTo = hide;
            if (returnTo != null) returnTo.SetActive(false);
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

        private void Update()
        {
            if (IsOpen && GameInput.PausePressed) Close();
        }

        private void OnDisable() { if (IsOpen) GameFlow.OverlayOpen = false; }
    }
}
