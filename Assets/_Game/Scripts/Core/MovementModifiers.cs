using System;
using UnityEngine;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// Map-specific abilities. A flags enum, so one theme can switch on several.
    /// (Godot: like an export_flags property.)
    /// </summary>
    [Flags]
    public enum ThemeAbility
    {
        None = 0,
        Punch = 1 << 0,       // Main Street: E breaks through BreakableBarriers.
        Snowboard = 1 << 1,   // Frostbite: E summons / stows a snowboard (faster; snowboard ramps launch you).
        Rocket = 1 << 2,      // Zero-G: E switches a rocket on / off (very fast, flies over obstacles).
    }

    /// <summary>
    /// How a TrackTheme bends the player's base physics. Every value is a MULTIPLIER on the
    /// PlayerController's own tuning (1 = unchanged), so the base moveset stays tuned in one place
    /// and each map just says "jump twice as high" or "lane changes take twice as long".
    ///
    /// It's a [Serializable] class (not a struct) so the field defaults below are what you get
    /// when a new TrackTheme asset is created. (Godot: a Resource sub-property with default values.)
    /// </summary>
    [Serializable]
    public class MovementModifiers
    {
        public static readonly MovementModifiers Identity = new MovementModifiers();

        [Tooltip("Extra moves this map allows.")]
        public ThemeAbility abilities = ThemeAbility.None;

        [Header("Lane Switching")]
        [Tooltip("x Time to settle into a new lane. Higher = sluggish, slidey lane changes.")]
        [Min(0.1f)] public float laneChangeTimeMultiplier = 1f;

        [Tooltip("Replace the player's lane damping. 1 = no overshoot, below 1 = drifts past the lane and wobbles back (ice).")]
        public bool overrideLaneDamping = false;
        [Range(0.2f, 1.5f)] public float laneDamping = 1f;

        [Header("Jump & Air")]
        [Tooltip("x Jump apex height.")]
        [Min(0.1f)] public float jumpHeightMultiplier = 1f;

        [Tooltip("x Time to reach the apex (rise is slower and floatier above 1).")]
        [Min(0.1f)] public float airtimeMultiplier = 1f;

        [Tooltip("x Extra gravity applied while falling. Below 1 = slower descent.")]
        [Min(0.05f)] public float fallGravityMultiplier = 1f;

        [Tooltip("x Terminal fall speed.")]
        [Min(0.05f)] public float maxFallSpeedMultiplier = 1f;

        public bool Has(ThemeAbility ability) => (abilities & ability) == ability && ability != ThemeAbility.None;
    }
}
