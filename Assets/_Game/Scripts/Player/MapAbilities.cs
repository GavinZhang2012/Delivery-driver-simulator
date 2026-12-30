using System;
using DeliveryDriver.Core;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Player
{
    /// <summary>
    /// The current map's gear (TrackTheme > Movement > Abilities), switched on and off with E:
    ///
    ///   Main Street   Punch       E punches (handled by PlayerController.RequestPunch)
    ///   Frostbite     Snowboard   E: snowboard on / off. On: a bit faster, and kickers (SnowboardRamp) launch you
    ///   Zero-G        Rocket      E: rocket on / off. On: much faster on the ground, and kickers launch you
    ///
    /// The board / rocket only shows while it's on. It starts off on every run and map switch.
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
        [SerializeField] private GameObject snowboardVisual;

        [Header("Rocket (Zero-G)")]
        [Tooltip("x Run speed with the rocket on (E in Zero-G). It stays on the ground: you still jump, slide and dodge.")]
        [SerializeField, Min(1f)] private float rocketSpeedMultiplier = 1.5f;
        [SerializeField] private GameObject rocketVisual;

        [Header("Feel")]
        [Tooltip("Seconds to reach the gear's full speed (and to slow back down).")]
        [SerializeField, Min(0.05f)] private float speedEaseTime = 0.6f;
        [SerializeField] private LayerMask groundMask;

        private PlayerController player;
        private SnowboardRamp ramp;      // The kicker we're riding up.
        private float onRampTime = -99f;

        public bool OnSnowboard { get; private set; }
        /// <summary>The player has switched this map's gear on (E). Off at the start of every run and on every map switch.</summary>
        public bool GearOn { get; private set; }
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

            // E switches the map's gear on / off (it starts off, and goes off again on a map switch).
            var mods = player.Modifiers;
            if (!ReferenceEquals(mods, gearMods)) { gearMods = mods; GearOn = false; }
            if (GameInput.GearPressed && MapLaunches) GearOn = !GearOn;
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

        /// <summary>Switch the map's gear on / off from code (what E does). Ignored on maps without a snowboard / rocket.</summary>
        public void SetGear(bool on) => GearOn = on && MapLaunches;

        /// <summary>Everything off at once (crash, restart).</summary>
        public void StopAll()
        {
            GearOn = false;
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
                ramp = null;
            }
            else if (Time.time - onRampTime > 0.5f) ramp = null;   // Jumped off the side / sideways.
        }

        private void ShowVisuals()
        {
            if (snowboardVisual != null) snowboardVisual.SetActive(OnSnowboard);
            if (rocketVisual != null) rocketVisual.SetActive(RocketOn);
        }
    }
}
