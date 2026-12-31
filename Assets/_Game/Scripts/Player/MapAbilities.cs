using System;
using DeliveryDriver.Core;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Player
{
    /// <summary>
    /// The current map's gear (TrackTheme > Movement > Abilities), used with E for a limited time:
    ///
    ///   Main Street   Punch       E punches (handled by PlayerController.RequestPunch)
    ///   Frostbite     Snowboard   E: snowboard for 3 s (a bit faster, kickers launch you), then 3 s cooldown
    ///   Zero-G        Rocket      E: like the punch, a short burst (2 s) that only matters on a launch pad:
    ///                             hit the pad while it's lit and it fires you over the force field. 1 s cooldown.
    ///
    /// If the time runs out mid-air after a launch, the gear stays on until you land. The board / rocket only
    /// shows while it's on. It's off (and ready) on every run and map switch.
    ///
    /// Levels are built around it: some walls can only be cleared by flying off a kicker, some roofs can
    /// only be reached that way, and packages hang along the arcs. Uses PlayerController's ability hooks
    /// (AbilitySpeedMultiplier, LaunchToHeight), not the power-up ones, so it never fights Espresso or the
    /// Drone. Everything comes off on a crash and goes back on when the next run starts on that map.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class MapAbilities : MonoBehaviour
    {
        [Header("Snowboard (Frostbite)")]
        [SerializeField, Min(1f)] private float snowboardSpeedMultiplier = 1.2f;
        [Tooltip("Extra height of the jump off a kicker's lip (metres) when the kicker doesn't set its own.")]
        [SerializeField, Min(0.5f)] private float rampLaunchHeight = 5f;
        [Tooltip("Seconds the snowboard lasts after E.")]
        [SerializeField, Min(0.1f)] private float snowboardDuration = 3f;
        [Tooltip("Seconds after the snowboard comes off before E works again.")]
        [SerializeField, Min(0f)] private float snowboardCooldown = 3f;
        [SerializeField] private GameObject snowboardVisual;

        [Header("Rocket / plane (Zero-G)")]
        [Tooltip("x Run speed while the plane flies.")]
        [SerializeField, Min(1f)] private float rocketSpeedMultiplier = 1.4f;
        [Tooltip("Seconds the plane lasts after E (launch pads fire you over the force field while it's on).")]
        [SerializeField, Min(0.1f)] private float rocketDuration = 4f;
        [SerializeField, Min(0f)] private float rocketCooldown = 0.5f;
        [SerializeField] private GameObject rocketVisual;

        [Header("Feel")]
        [Tooltip("Seconds to reach the gear's full speed (and to slow back down).")]
        [SerializeField, Min(0.05f)] private float speedEaseTime = 0.6f;
        [SerializeField] private LayerMask groundMask;

        private PlayerController player;
        private SnowboardRamp ramp;      // The kicker we're riding up.
        private float onRampTime = -99f;

        public bool OnSnowboard { get; private set; }
        /// <summary>This map's gear is on (E pressed, its time not up yet). Off at the start of every run and on every map switch.</summary>
        public bool GearOn => gearTimer > 0f || holdInAir;
        /// <summary>Seconds of gear left (0 when off).</summary>
        public float GearTimeLeft => gearTimer;
        /// <summary>Seconds until E works again (0 = ready).</summary>
        public float CooldownLeft => cooldownTimer;
        /// <summary>E would switch the gear on right now.</summary>
        public bool GearReady => MapLaunches && !GearOn && cooldownTimer <= 0f;
        private float gearTimer, cooldownTimer;
        private bool holdInAir;          // Time ran out mid-launch: stays on until we land.
        private bool launchedThisUse;
        private MovementModifiers gearMods;
        public bool RocketOn { get; private set; }
        /// <summary>
        /// The speed multiplier the current map's gear is heading to (read straight from the map's rules, so it's
        /// right even in the frame the map changes, before the gear has eased in). Used for row spacing.
        /// </summary>
        public float TargetSpeedMultiplier
        {
            get
            {
                var mods = player != null ? player.Modifiers : null;
                if (mods == null) return 1f;
                return mods.Has(ThemeAbility.Rocket) ? rocketSpeedMultiplier : mods.Has(ThemeAbility.Snowboard) ? snowboardSpeedMultiplier : 1f;
            }
        }

        /// <summary>Kickers launch you on this map (snowboard / rocket), also before the gear has switched on.</summary>
        public bool MapLaunches
        {
            get { var m = player != null ? player.Modifiers : null; return m != null && (m.Has(ThemeAbility.Snowboard) || m.Has(ThemeAbility.Rocket)); }
        }

        /// <summary>Kickers launch you (snowboard or rocket on).</summary>
        public bool CanLaunch => OnSnowboard || RocketOn;
        public int RampLaunches { get; private set; }
        /// <summary>Fires with "Snowboard" / "Rocket" and on / off.</summary>
        public event Action<string, bool> Toggled;

        /// <summary>This map's gear ("" = nothing extra).</summary>
        public string AbilityName
        {
            get
            {
                var m = player != null ? player.Modifiers : null;
                if (m == null) return "";
                if (m.Has(ThemeAbility.Snowboard)) return "Snowboard";
                if (m.Has(ThemeAbility.Rocket)) return "Rocket";
                if (m.Has(ThemeAbility.Punch)) return "Punch";
                return "";
            }
        }

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            if (groundMask.value == 0) groundMask = LayerMask.GetMask("Ground");
            ShowVisuals();
        }

        private void OnEnable() => player.Crashed += OnCrashed;
        private void OnDisable() { player.Crashed -= OnCrashed; StopAll(); }
        private void OnCrashed(string _) => StopAll();

        private void Update()
        {
            if (player.IsCrashed) return;

            // E switches the map's gear on for its duration, then it cools down (off and ready again on a map switch).
            var mods = player.Modifiers;
            if (!ReferenceEquals(mods, gearMods)) { gearMods = mods; gearTimer = cooldownTimer = 0f; holdInAir = false; }
            if (GameInput.GearPressed) SetGear(true);
            TickTimers(mods);
            SetSnowboard(GearOn && mods.Has(ThemeAbility.Snowboard));
            SetRocket(GearOn && mods.Has(ThemeAbility.Rocket));

            float target = RocketOn ? rocketSpeedMultiplier : OnSnowboard ? snowboardSpeedMultiplier : 1f;
            float rate = Mathf.Max(0.05f, Mathf.Max(rocketSpeedMultiplier, snowboardSpeedMultiplier) - 1f) / speedEaseTime;
            player.AbilitySpeedMultiplier = Mathf.MoveTowards(player.AbilitySpeedMultiplier, target, rate * Time.deltaTime);

            if (CanLaunch) TickRamps();
        }

        public void SetSnowboard(bool on)
        {
            if (OnSnowboard == on) return;
            OnSnowboard = on;
            ramp = null;
            ShowVisuals();
            Toggled?.Invoke("Snowboard", on);
        }

        public void SetRocket(bool on)
        {
            if (RocketOn == on) return;
            RocketOn = on;
            ramp = null;
            ShowVisuals();
            Toggled?.Invoke("Rocket", on);
        }

        /// <summary>
        /// true = what E does: switch the gear on for its duration (ignored while on, cooling down, or on maps
        /// without a snowboard / rocket). false = switch it off now (the cooldown starts).
        /// </summary>
        public void SetGear(bool on)
        {
            var mods = player != null ? player.Modifiers : null;
            if (on)
            {
                if (!GearReady || mods == null) return;
                gearTimer = mods.Has(ThemeAbility.Rocket) ? rocketDuration : snowboardDuration + UpgradeManager.SnowboardBonusSeconds;
                launchedThisUse = false;
            }
            else if (GearOn) EndGear(mods);
        }

        private void TickTimers(MovementModifiers mods)
        {
            if (cooldownTimer > 0f) cooldownTimer = Mathf.Max(0f, cooldownTimer - Time.deltaTime);
            if (holdInAir)
            {
                if (player.IsGrounded) EndGear(mods);   // Landed after the time ran out.
                return;
            }
            if (gearTimer <= 0f) return;
            gearTimer -= Time.deltaTime;
            if (gearTimer > 0f) return;
            gearTimer = 0f;
            if (launchedThisUse && !player.IsGrounded) holdInAir = true;   // Keep the board / rocket for the landing.
            else EndGear(mods);
        }

        private void EndGear(MovementModifiers mods)
        {
            gearTimer = 0f;
            holdInAir = false;
            float cd = mods != null && mods.Has(ThemeAbility.Rocket) ? rocketCooldown : snowboardCooldown;
            cooldownTimer = Mathf.Max(0.25f, cd - UpgradeManager.CooldownCutSeconds);   // Tip Shop: Quick Recharge.
        }

        /// <summary>Everything off at once (crash, restart).</summary>
        public void StopAll()
        {
            gearTimer = cooldownTimer = 0f;
            holdInAir = false;
            OnSnowboard = false;
            RocketOn = false;
            ramp = null;
            if (player != null) { player.AbilityLiftHeight = 0f; player.AbilitySpeedMultiplier = 1f; }
            ShowVisuals();
        }

        /// <summary>Riding up a kicker: launch when you reach (or just leave) its lip.</summary>
        private void TickRamps()
        {
            Vector3 p = transform.position;
            if (player.IsGrounded && Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 1.5f, groundMask, QueryTriggerInteraction.Ignore)
                && hit.collider.TryGetComponent(out SnowboardRamp r))
            {
                if (r != ramp && p.z < r.LipZ - 0.5f) ramp = r;
                if (r == ramp) onRampTime = Time.time;
            }
            if (ramp == null) return;
            bool atLip = p.z >= ramp.LipZ - 0.6f;
            bool justLeft = !player.IsGrounded && Time.time - onRampTime < 0.2f && p.z >= ramp.LipZ - 2.5f;
            if (atLip || justLeft)
            {
                player.LaunchToHeight(ramp.LaunchHeight > 0f ? ramp.LaunchHeight : rampLaunchHeight);
                RampLaunches++;
                launchedThisUse = true;
                ramp = null;
            }
            else if (Time.time - onRampTime > 0.5f) ramp = null;   // Jumped off the side / sideways.
        }

        private void ShowVisuals()
        {
            if (snowboardVisual != null) snowboardVisual.SetActive(OnSnowboard);
            if (rocketVisual != null) rocketVisual.SetActive(RocketOn);
            // On the plane the courier disappears (he's inside it).
            if (body == null) body = GetComponent<BodyVisibility>();
            if (body != null) body.SetHidden("plane", RocketOn);
        }

        private BodyVisibility body;
    }
}
