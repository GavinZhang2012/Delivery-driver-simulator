using System;
using DeliveryDriver.Core;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Player
{
    /// <summary>
    /// The current map's E ability (TrackTheme > Movement > Abilities):
    ///
    ///   Main Street   Punch       (handled by PlayerController.RequestPunch)
    ///   Frostbite     Snowboard   E summons / stows it. Faster while riding; leaving a SnowboardRamp's
    ///                             lip launches you into big air.
    ///   Zero-G        Rocket      E switches it on / off. Very fast, flies above the obstacles (no
    ///                             ground packages up there). Switching off gives a short grace so the
    ///                             drop back to the road can't kill you.
    ///
    /// Uses PlayerController's ability hooks (AbilitySpeedMultiplier, AbilityLiftHeight, LaunchToHeight),
    /// not the power-up ones, so it never fights Espresso or the Drone. Everything switches off on a
    /// crash or when the map changes to one without the ability.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class MapAbilities : MonoBehaviour
    {
        [Header("Snowboard (Frostbite)")]
        [SerializeField, Min(1f)] private float snowboardSpeedMultiplier = 1.2f;
        [Tooltip("Extra height of the jump off a snowboard ramp's lip (metres).")]
        [SerializeField, Min(0.5f)] private float rampLaunchHeight = 5f;
        [SerializeField] private GameObject snowboardVisual;

        [Header("Rocket (Zero-G)")]
        [SerializeField, Min(1f)] private float rocketSpeedMultiplier = 1.8f;
        [Tooltip("Flying height above the road (above the tallest walls, 4.5 m).")]
        [SerializeField, Min(0f)] private float rocketHeight = 5.4f;
        [Tooltip("Invincible this long after switching the rocket off (the drop back down).")]
        [SerializeField, Min(0f)] private float rocketOffGrace = 1.5f;
        [SerializeField] private GameObject rocketVisual;

        [Header("Feel")]
        [Tooltip("Seconds to reach the rocket's full speed (and to slow back down).")]
        [SerializeField, Min(0.05f)] private float speedEaseTime = 0.6f;
        [SerializeField] private LayerMask groundMask;

        private PlayerController player;
        private PowerUpManager powerUps;
        private SnowboardRamp ramp;      // The kicker we're riding up.
        private float onRampTime = -99f;

        public bool OnSnowboard { get; private set; }
        public bool RocketOn { get; private set; }
        public int RampLaunches { get; private set; }
        /// <summary>Fires with "Snowboard" / "Rocket" and on / off.</summary>
        public event Action<string, bool> Toggled;

        /// <summary>What E does on the current map ("" = nothing extra).</summary>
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
            powerUps = GetComponent<PowerUpManager>();
            if (groundMask.value == 0) groundMask = LayerMask.GetMask("Ground");
            ShowVisuals();
        }

        private void OnEnable() => player.Crashed += OnCrashed;
        private void OnDisable() { player.Crashed -= OnCrashed; StopAll(); }
        private void OnCrashed(string _) => StopAll();

        private void Update()
        {
            if (player.IsCrashed) return;
            if (GameInput.PunchPressed) Toggle();   // E (also F / click). Blocked while paused.

            var mods = player.Modifiers;
            if (OnSnowboard && !mods.Has(ThemeAbility.Snowboard)) SetSnowboard(false);
            if (RocketOn && !mods.Has(ThemeAbility.Rocket)) SetRocket(false);

            float target = RocketOn ? rocketSpeedMultiplier : OnSnowboard ? snowboardSpeedMultiplier : 1f;
            float rate = Mathf.Max(0.05f, rocketSpeedMultiplier - 1f) / speedEaseTime;
            player.AbilitySpeedMultiplier = Mathf.MoveTowards(player.AbilitySpeedMultiplier, target, rate * Time.deltaTime);

            if (OnSnowboard) TickRamps();
        }

        /// <summary>E: switch this map's ability. Returns true if something toggled (Punch maps: false).</summary>
        public bool Toggle()
        {
            if (player.IsCrashed) return false;
            var mods = player.Modifiers;
            if (mods.Has(ThemeAbility.Snowboard)) { SetSnowboard(!OnSnowboard); return true; }
            if (mods.Has(ThemeAbility.Rocket)) { SetRocket(!RocketOn); return true; }
            return false;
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
            player.AbilityLiftHeight = on ? rocketHeight : 0f;
            if (!on && !player.IsCrashed && powerUps != null) powerUps.GrantGrace(rocketOffGrace);
            ShowVisuals();
            Toggled?.Invoke("Rocket", on);
        }

        /// <summary>Everything off at once (crash, restart).</summary>
        public void StopAll()
        {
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
