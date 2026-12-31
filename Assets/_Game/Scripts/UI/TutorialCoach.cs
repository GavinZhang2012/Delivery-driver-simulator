using DeliveryDriver.Track;
using DeliveryDriver.Core;
using DeliveryDriver.Player;
using TMPro;
using UnityEngine;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// The beginner tutorial: it runs during your very first shift, as a coach panel at the bottom of the screen.
    /// Each step asks for one thing and waits until you've done it (switch lanes, jump, slide, grab a package,
    /// deliver it, use the map's gear...), then says "Nice!" and moves on. Steps that depend on the road (packages,
    /// houses) give up after a while so you're never stuck.
    ///
    /// While it runs a practice shield is on: obstacles burst instead of ending the shift, and the coach tells you
    /// that hit would have counted. Progress is saved per step (crash or quit and it picks up where you were);
    /// finished or skipped (Tab), it never shows again, until How to Play's "Replay tutorial" resets it.
    /// Bots never see it.
    /// </summary>
    public class TutorialCoach : MonoBehaviour
    {
        public const string ProgressKey = "TutorialStep";

        [SerializeField] private GameFlow flow;
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text bodyText;
        [SerializeField] private TMP_Text stepText;
        [SerializeField] private CanvasGroup group;

        [Header("Feel")]
        [Tooltip("Seconds \"Nice!\" shows after a step is done.")]
        [SerializeField, Min(0f)] private float praiseSeconds = 0.9f;
        [Tooltip("The practice shield stays on this long after the tutorial ends.")]
        [SerializeField, Min(0f)] private float graceAfter = 3f;

        private enum Wait { Time, LaneChange, Jump, Slide, Package, Delivery, Gear }

        private struct Step
        {
            public string title, body;
            public Wait wait;
            public int count;        // Lane changes needed.
            public float seconds;    // Wait.Time: how long it shows; otherwise: give up after this (0 = never).
        }

        private Step[] steps;
        private int index = -1;
        private int progress;        // Count of the current step's action so far.
        private float stepStart;
        private float praiseUntil = -1f;
        private float hintUntil = -1f;
        private string hint = "";
        private bool running;

        private PlayerController player;
        private DeliveryCarrier carrier;
        private PowerUpManager powerUps;
        private MapAbilities gear;

        /// <summary>The tutorial still has steps to show (first shift, not skipped).</summary>
        public static bool Pending => !GameFlow.BotMode && PlayerPrefs.GetInt(SaveManager.KeyPrefix + ProgressKey, 0) < StepCount;
        private const int StepCount = 9;

        /// <summary>Show the tutorial again on the next shift (How to Play's "Replay tutorial").</summary>
        public static void ResetProgress()
        {
            PlayerPrefs.DeleteKey(SaveManager.KeyPrefix + ProgressKey);
            PlayerPrefs.Save();
        }

        private static void SaveProgress(int step)
        {
            PlayerPrefs.SetInt(SaveManager.KeyPrefix + ProgressKey, step);
            PlayerPrefs.Save();
        }

        private void Awake()
        {
            if (panel != null) panel.SetActive(false);
            if (flow == null) return;
            player = flow.Player;
            if (player == null) return;
            carrier = player.GetComponent<DeliveryCarrier>();
            powerUps = player.GetComponent<PowerUpManager>();
            gear = player.GetComponent<MapAbilities>();
        }

        private void OnEnable()
        {
            if (flow != null) flow.StateChanged += OnState;
            if (player == null) return;
            player.LaneChanged += OnLane;
            player.Jumped += OnJump;
            player.SlideStarted += OnSlide;
            player.Punched += OnPunch;
            if (carrier != null) { carrier.PackageCollected += OnPackage; carrier.PackageDelivered += OnDelivered; }
            if (gear != null) gear.Toggled += OnGear;
            if (powerUps != null) powerUps.ObstacleShattered += OnShattered;
        }

        private void OnDisable()
        {
            if (flow != null) flow.StateChanged -= OnState;
            if (player == null) return;
            player.LaneChanged -= OnLane;
            player.Jumped -= OnJump;
            player.SlideStarted -= OnSlide;
            player.Punched -= OnPunch;
            if (carrier != null) { carrier.PackageCollected -= OnPackage; carrier.PackageDelivered -= OnDelivered; }
            if (gear != null) gear.Toggled -= OnGear;
            if (powerUps != null) powerUps.ObstacleShattered -= OnShattered;
        }

        /// <summary>The first time the shift goes live: start (or carry on with) the tutorial.</summary>
        private void OnState(GameFlow.State s)
        {
            if (s == GameFlow.State.Running && !running && index < 0 && Pending && player != null) Begin();
            if (panel != null && running) panel.SetActive(s == GameFlow.State.Running || s == GameFlow.State.Paused);
        }

        private void Start()
        {
            if (flow != null) OnState(flow.Current);
        }

        private void Begin()
        {
            steps = BuildSteps();
            running = true;
            int saved = Mathf.Clamp(PlayerPrefs.GetInt(SaveManager.KeyPrefix + ProgressKey, 0), 0, steps.Length - 1);
            if (panel != null) panel.SetActive(true);
            Go(saved);
        }

        private static string Key(string k) => $"<color=#FFD933><b>{k}</b></color>";

        private Step[] BuildSteps()
        {
            var s = new Step[StepCount];
            s[0] = new Step { title = "Welcome to your first shift!", wait = Wait.Time, seconds = 4.5f,
                body = "You're a delivery courier. Grab packages, drop them at the glowing houses and earn tips.\nA practice shield keeps you safe while you learn." };
            s[1] = new Step { title = "Switch lanes", wait = Wait.LaneChange, count = 2,
                body = $"Press {Key("A")} / {Key("D")} or the {Key("Left")} / {Key("Right")} arrows to move between the 3 lanes. Try it twice." };
            s[2] = new Step { title = "Jump", wait = Wait.Jump,
                body = $"Press {Key("Space")}, {Key("W")} or {Key("Up")} to jump over low barriers." };
            s[3] = new Step { title = "Slide", wait = Wait.Slide,
                body = $"Press {Key("S")} or {Key("Down")} to slide under signs. In the air it drops you down fast." };
            s[4] = new Step { title = "Grab a package", wait = Wait.Package, seconds = 25f,
                body = "Run straight through a <color=#C98A4B><b>brown box</b></color> to pick it up. Two stacked boxes are worth double." };
            s[5] = new Step { title = "Deliver it", wait = Wait.Delivery, seconds = 30f,
                body = "A house ahead now glows <color=#FFD933><b>gold</b></color>. Just run past it, in any lane, and the package is thrown to the porch for tips." };
            s[6] = new Step { title = "Watch the road", wait = Wait.Time, seconds = 7f,
                body = "<color=#FF9A05>Orange</color> barrier: jump.   <color=#0DCCFF>Cyan</color> sign: slide.   <color=#E01414>Red</color> block: change lane.\n" +
                       "Hitting anything ends your shift (once the practice shield is gone), and the road keeps speeding up." };
            s[7] = GearStep();
            s[8] = new Step { title = "Power-ups", wait = Wait.Time, seconds = 6f,
                body = $"Yellow {Key("?")} boxes give a random power-up: a car, a drone, a shield and more.\nIts icon shows up top right, with a ring for the time left." };
            return s;
        }

        /// <summary>The map's E gear: punch (Main Street), snowboard (Frostbite), plane (Zero-G).</summary>
        private Step GearStep()
        {
            string ability = gear != null ? gear.AbilityName : "";
            switch (ability)
            {
                case "Punch":
                    return new Step { title = "Punch!", wait = Wait.Gear, seconds = 12f,
                        body = $"Press {Key("E")} to kick. Green barriers fill every lane: kick one right in front of you to smash through." };
                case "Snowboard":
                    return new Step { title = "Snowboard", wait = Wait.Gear, seconds = 12f,
                        body = $"Press {Key("E")} to ride your snowboard for a few seconds. Ride a white kicker on it to fly over ice walls." };
                case "Rocket":
                    return new Step { title = "The plane", wait = Wait.Gear, seconds = 12f,
                        body = $"Press {Key("E")} to fly the plane. Reach a white launch pad while it's on to fly over force fields." };
                default:
                    return new Step { title = "Your gear", wait = Wait.Time, seconds = 4f,
                        body = $"Each map has its own gear on {Key("E")}. The top-right corner shows when it's ready." };
            }
        }

        private void Go(int i)
        {
            index = i;
            progress = 0;
            stepStart = Time.time;
            praiseUntil = -1f;
            SaveProgress(i);
            if (i >= steps.Length) { Finish(); return; }
            if (i == 7) steps[7] = GearStep();   // The map may have changed since the tutorial started.
            Refresh();
        }

        private void Refresh()
        {
            if (index < 0 || index >= steps.Length) return;
            var st = steps[index];
            bool praise = Time.time < praiseUntil;
            if (titleText != null) titleText.text = praise ? "<color=#7CFF8A>Nice!</color>" : st.title;
            if (bodyText != null)
            {
                string body = st.body;
                if (Time.time < hintUntil) body = $"<color=#FF8A7A>{hint}</color>\n" + body;
                bodyText.text = body;
            }
            if (stepText != null)
            {
                string count = st.wait == Wait.LaneChange ? $"   ({Mathf.Min(progress, st.count)}/{st.count})" : "";
                stepText.text = $"Tutorial  {index + 1}/{steps.Length}{count}      <color=#9AA3AD>[Tab] skip</color>";
            }
        }

        private void Update()
        {
            if (!running || player == null) return;
            if (flow != null && flow.Current != GameFlow.State.Running) return;

            if (GameInput.SkipTutorialPressed) { Finish(); return; }
            if (player.IsCrashed) return;   // A non-hazard crash (it happens): the saved step carries on next shift.

            // Practice shield: hazards burst instead of ending the run.
            if (powerUps != null) powerUps.GrantGrace(0.3f);

            var st = steps[index];
            if (praiseUntil > 0f)
            {
                if (Time.time >= praiseUntil) Go(index + 1);
                else Refresh();
                return;
            }
            float t = Time.time - stepStart;
            if (st.wait == Wait.Time) { if (t >= st.seconds) Go(index + 1); }
            else if (st.seconds > 0f && t >= st.seconds) Go(index + 1);   // The road didn't offer it: move on.
            if (running) Refresh();

            if (group != null) group.alpha = Mathf.MoveTowards(group.alpha, 1f, Time.unscaledDeltaTime * 4f);
        }

        private void Finish()
        {
            running = false;
            index = StepCount;
            SaveProgress(StepCount);
            if (powerUps != null) powerUps.GrantGrace(graceAfter);
            if (panel != null) panel.SetActive(false);
        }

        // ------------------------------------------------------------------ actions

        private void Did(Wait w)
        {
            if (!running || praiseUntil > 0f || index < 0 || index >= steps.Length) return;
            var st = steps[index];
            if (st.wait != w) return;
            progress++;
            if (w == Wait.LaneChange && progress < st.count) { Refresh(); return; }
            praiseUntil = Time.time + praiseSeconds;
            Refresh();
        }

        private void OnLane(int _) => Did(Wait.LaneChange);
        private void OnJump() => Did(Wait.Jump);
        private void OnSlide() => Did(Wait.Slide);
        private void OnPunch() => Did(Wait.Gear);
        private void OnPackage() => Did(Wait.Package);
        private void OnDelivered(DeliveryTarget _) => Did(Wait.Delivery);
        private void OnGear(string _, bool on) { if (on) Did(Wait.Gear); }

        /// <summary>The practice shield saved you (not a real power-up): say so.</summary>
        private void OnShattered(Obstacle _) => ShieldSaved();

        private void ShieldSaved()
        {
            if (!running || powerUps == null) return;
            if (powerUps.IsActive(PowerUpType.EspressoOverdrive) || powerUps.IsActive(PowerUpType.ExpressDroneLift)) return;
            hint = "Ouch! That hit would have ended your shift. The practice shield saved you.";
            hintUntil = Time.time + 2.5f;
            Refresh();
        }
    }
}
