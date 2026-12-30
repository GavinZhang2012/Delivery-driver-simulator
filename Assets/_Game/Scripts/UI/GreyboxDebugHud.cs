using DeliveryDriver.Core;
using UnityEngine;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// Minimal dev readout: speed, lane, state, distance, map and current chunk, plus a Restart
    /// button after a crash. OnGUI = Unity's immediate-mode debug UI (like drawing Labels in
    /// Godot's _draw). The real HUD will be uGUI / UI Toolkit.
    /// </summary>
    public class GreyboxDebugHud : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private DevRunManager run;

        private GUIStyle style, big;
        private DeliveryDriver.Player.DeliveryCarrier carrier;
        private DeliveryDriver.Track.DeliveryDirector director;
        private GUIStyle order, missed, powerStyle, powerBanner;
        private DeliveryDriver.Player.PowerUpManager powerUps;
        private string bannerText = "";
        private float bannerTime = -100f;

        private void OnDestroy()
        {
            if (powerUps == null) return;
            powerUps.PowerUpStarted -= OnPowerUp;
            powerUps.ShieldPopped -= OnShieldPopped;
        }

        private void OnPowerUp(DeliveryDriver.Player.PowerUpType t) { bannerText = $"? {DeliveryDriver.Player.PowerUpManager.DisplayName(t).ToUpperInvariant()} !"; bannerTime = Time.time; }
        private void OnShieldPopped() { bannerText = "POP!  Bubble Wrap saved you"; bannerTime = Time.time; }

        [Header("Visibility")]
        [Tooltip("Show the stats box in the Editor. F1 toggles it at runtime. Builds (dev and release) always start with it hidden.")]
        [SerializeField] private bool showStats = true;

        /// <summary>Where the stats box is drawn, in screen pixels from the top-left (the RunHUD keeps clear of it).</summary>
        public static readonly Rect StatsRect = new Rect(10, 10, 430, 172);

        /// <summary>F1 state (tests can switch it).</summary>
        public bool ShowStats { get => showStats; set => showStats = value; }

        /// <summary>The stats box is on screen right now.</summary>
        public bool StatsShowing
        {
            get
            {
                if (!showStats || run == null || !enabled) return false;
                if (!flowChecked) { flow = GetComponent<GameFlow>(); flowChecked = true; }
                return flow == null || (flow.Current != GameFlow.State.Title && flow.Current != GameFlow.State.GameOver);
            }
        }

        private GameFlow flow;
        private bool flowChecked;

        private void Start()
        {
#if !UNITY_EDITOR
            showStats = false;   // Players never see the dev box unless they press F1.
#endif
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1)) showStats = !showStats;
        }

        private void OnGUI()
        {
            if (run == null) return;
            if (!flowChecked) { flow = GetComponent<GameFlow>(); flowChecked = true; }
            if (flow != null)
            {
                // The uGUI RunHUD / GameOverUI / TitleOverlay own the player-facing UI; this is
                // only the dev stats box, shown during a run.
                if (!showStats || flow.Current == GameFlow.State.Title || flow.Current == GameFlow.State.GameOver) return;
                DrawStats();
                return;
            }
            DrawLegacy();
        }

        private DeliveryDriver.Player.MapAbilities abilities;

        /// <summary>"punch", "snowboard (ON)", "rocket" ... for the controls line.</summary>
        private string AbilityLabel(DeliveryDriver.Player.PlayerController p)
        {
            if (abilities == null) abilities = p.GetComponent<DeliveryDriver.Player.MapAbilities>();
            if (abilities == null) return "punch";
            // The controls line reads "E <this>": what pressing E does right now.
            if (abilities.OnSnowboard) return $"-  (snowboard ON {abilities.GearTimeLeft:0.0} s: ride the kickers)";
            if (abilities.RocketOn) return $"-  (rocket LIT {abilities.GearTimeLeft:0.0} s: hit the pad)";
            if (abilities.CooldownLeft > 0f) return $"-  ({abilities.AbilityName.ToLower()} cooling down {abilities.CooldownLeft:0.0} s)";
            if (abilities.AbilityName == "Snowboard") return "snowboard, 3 s  (press just before a kicker)";
            if (abilities.AbilityName == "Rocket") return "rocket  (press just before a launch pad)";
            return abilities.AbilityName == "Punch" ? "punch" : "-";
        }

        private void DrawStats()
        {
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = 16 };
                style.normal.textColor = Color.white;
            }
            var p = run.Player;
            if (carrier == null) carrier = p.GetComponent<DeliveryDriver.Player.DeliveryCarrier>();
            var theme = p.CurrentTheme;
            var seg = run.Spawner.CurrentSegment;
            string lane = p.CurrentLane < 0 ? "Left (-1)" : p.CurrentLane > 0 ? "Right (1)" : "Middle (0)";
            string text =
                $"Speed     {p.ForwardSpeed:0.0} / {p.MaxSpeed:0} m/s\n" +
                $"Lane      {lane}    State  {p.State}\n" +
                $"Map       {(theme != null ? $"{theme.displayName}  ({theme.mechanicName})" : "Dev Map  (base moveset)")}\n" +
                $"Chunk     {(seg != null ? $"{seg.name} [{seg.Difficulty}]" : "-")}\n" +
                (carrier != null ? $"Carrying  {carrier.carriedPackages}   delivered {carrier.deliveriesMade}, missed {carrier.missedDeliveries}\n" : "") +
                $"A/D lanes  Space jump  S slide  E {AbilityLabel(p)}\n1/2/3 map   R restart   Esc/P pause   F1 hide";
            GUI.Box(StatsRect, GUIContent.none);
            GUI.Label(new Rect(StatsRect.x + 8, StatsRect.y + 4, StatsRect.width - 14, StatsRect.height - 6), text, style);
        }

        /// <summary>The original all-in-one OnGUI HUD, used when the scene has no GameFlow.</summary>
        private void DrawLegacy()
        {
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = 18 };
                style.normal.textColor = Color.white;
                big = new GUIStyle(style) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            }

            var p = run.Player;
            if (carrier == null) carrier = p.GetComponent<DeliveryDriver.Player.DeliveryCarrier>();
            if (director == null && run.Spawner != null) director = run.Spawner.GetComponent<DeliveryDriver.Track.DeliveryDirector>();
            string delivery = carrier == null ? "" :
                $"Carrying  {carrier.carriedPackages} package(s)\n" +
                $"Tips      {carrier.deliveredTips}   ({carrier.deliveriesMade} delivered, {carrier.missedDeliveries} missed)\n" +
                $"Score     {carrier.score}\n";

            // Current order, top centre; a red banner for a moment after a miss.
            if (order == null)
            {
                order = new GUIStyle(style) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                missed = new GUIStyle(order) { fontSize = 30 };
                missed.normal.textColor = new Color(1f, 0.3f, 0.25f);
            }
            if (director != null && !p.IsCrashed)
            {
                GUI.Label(new Rect(0, 12, Screen.width, 34), director.Status, order);
            }
            // Power-ups: names + time left under the stats box, and a yellow banner on pickup.
            if (powerUps == null && (powerUps = p.GetComponent<DeliveryDriver.Player.PowerUpManager>()) != null)
            {
                powerUps.PowerUpStarted += OnPowerUp;
                powerUps.ShieldPopped += OnShieldPopped;
            }
            if (powerStyle == null)
            {
                powerStyle = new GUIStyle(style) { fontSize = 20, fontStyle = FontStyle.Bold };
                powerStyle.normal.textColor = new Color(1f, 0.85f, 0.2f);
                powerBanner = new GUIStyle(order) { fontSize = 30 };
                powerBanner.normal.textColor = new Color(1f, 0.85f, 0.2f);
            }
            if (powerUps != null && !p.IsCrashed)
            {
                string active = powerUps.Summary;
                if (active.Length > 0)
                {
                    int lines = active.Split('\n').Length;
                    GUI.Box(new Rect(10, 308, 470, 34 + lines * 26), GUIContent.none);
                    GUI.Label(new Rect(20, 312, 450, 30 + lines * 26), "POWER-UPS\n" + active, powerStyle);
                }
                if (Time.time - bannerTime < 1.6f)
                    GUI.Label(new Rect(0, Screen.height * 0.22f, Screen.width, 50), bannerText, powerBanner);
            }

            var theme = p.CurrentTheme;
            var seg = run.Spawner.CurrentSegment;
            string lane = p.CurrentLane < 0 ? "Left (-1)" : p.CurrentLane > 0 ? "Right (1)" : "Middle (0)";
            string text =
                $"Speed     {p.ForwardSpeed:0.0} / {p.MaxSpeed:0} m/s\n" +
                $"Lane      {lane}\n" +
                $"State     {p.State}\n" +
                $"Distance  {p.Distance:0} m\n" +
                $"Map       {(theme != null ? $"{theme.displayName}  ({theme.mechanicName})" : "Dev Map  (base moveset)")}\n" +
                $"Chunk     {(seg != null ? $"{seg.name} [{seg.Difficulty}]" : "-")}\n" +
                delivery + "\n" +
                "A/D lanes  Space jump  S slide/fast-fall  E punch\n1/2/3 switch map   R restart";

            GUI.Box(new Rect(10, 10, 470, 290), GUIContent.none);
            GUI.Label(new Rect(20, 16, 450, 280), text, style);

            if (p.IsCrashed)
            {
                GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 120),
                    $"DELIVERY FAILED\n<size=22>{run.CrashReason}</size>", big);
                if (GUI.Button(new Rect(Screen.width * 0.5f - 110, Screen.height * 0.3f + 135, 220, 48), "Restart (R)"))
                    run.Restart();
            }
        }
    }
}
