using UnityEngine;

namespace DeliveryDriver.Core
{
    public enum UpgradeType { EspressoDuration, MagnetRadius, StartingShield, BaseTipMultiplier, SnowboardWax, QuickRecharge }   // New ones go at the END (saved by name, shown by index).

    /// <summary>
    /// The Tip Shop's upgrades, saved in PlayerPrefs (same KeyPrefix as SaveManager, so bots never touch
    /// the player's purchases).
    ///
    /// Money: SaveManager.TotalLifetimeTips stays the honest lifetime total; purchases are recorded as
    /// TipsSpent, so the wallet is TotalLifetimeTips - TipsSpent.
    ///
    ///   EspressoDuration   0-5   +1 s Espresso Overdrive per level
    ///   MagnetRadius       0-5   +3 m Package Magnet pull range per level
    ///   StartingShield     0-1   every run starts with a Bubble Wrap Shield
    ///   BaseTipMultiplier  0-5   +0.2x Tips on every auto-delivery per level
    ///   SnowboardWax       0-4   +0.5 s snowboard time (Frostbite, E) per level
    ///   QuickRecharge      0-3   -0.5 s snowboard / rocket cooldown per level (never below 0.25 s)
    ///
    /// Gameplay reads the bonuses once at run start (PowerUpManager / DeliveryCarrier Start); every
    /// level-0 bonus is neutral, so with nothing bought the maths is exactly the original.
    /// </summary>
    public static class UpgradeManager
    {
        public const int Count = 6;
        public const string TipsSpentKey = "TipsSpent";

        public const float EspressoSecondsPerLevel = 1f;
        public const float MagnetMetresPerLevel = 3f;
        public const float TipMultiplierPerLevel = 0.2f;
        public const float SnowboardSecondsPerLevel = 0.5f;
        public const float CooldownCutPerLevel = 0.5f;

        // Cost of the NEXT level (index = current level).
        // Roughly 4-5x the launch prices, and steeper at the top: the last level of anything is a long-term goal.
        private static readonly int[][] Costs =
        {
            new[] { 40, 90, 160, 260, 400 },       // Espresso Duration
            new[] { 40, 90, 160, 260, 400 },       // Magnet Radius
            new[] { 200 },                         // Starting Shield
            new[] { 120, 250, 450, 700, 1000 },    // Base Tip Multiplier
            new[] { 60, 130, 230, 360 },           // Snowboard Wax
            new[] { 150, 320, 550 },               // Quick Recharge
        };

        public static event System.Action<UpgradeType> Purchased;

        public static string Key(UpgradeType t) => SaveManager.KeyPrefix + "Upgrade_" + t;
        public static int MaxLevel(UpgradeType t) => Costs[(int)t].Length;
        public static int Level(UpgradeType t) => Mathf.Clamp(PlayerPrefs.GetInt(Key(t), 0), 0, MaxLevel(t));
        public static bool IsMaxed(UpgradeType t) => Level(t) >= MaxLevel(t);
        /// <summary>Cost of the next level, or -1 when maxed.</summary>
        public static int NextCost(UpgradeType t) => IsMaxed(t) ? -1 : Costs[(int)t][Level(t)];

        public static int TipsSpent => PlayerPrefs.GetInt(SaveManager.KeyPrefix + TipsSpentKey, 0);
        /// <summary>Tips available to spend: lifetime total minus everything already bought.</summary>
        public static int Wallet => Mathf.Max(0, SaveManager.TotalLifetimeTips - TipsSpent);
        public static bool CanBuy(UpgradeType t) => !IsMaxed(t) && Wallet >= NextCost(t);

        public static bool TryBuy(UpgradeType t)
        {
            if (!CanBuy(t)) return false;
            int cost = NextCost(t);
            PlayerPrefs.SetInt(SaveManager.KeyPrefix + TipsSpentKey, TipsSpent + cost);
            PlayerPrefs.SetInt(Key(t), Level(t) + 1);
            PlayerPrefs.Save();
            Purchased?.Invoke(t);
            return true;
        }

        // ------------------------------------------------------------------ bonuses (all neutral at level 0)
        public static float EspressoBonusSeconds => Level(UpgradeType.EspressoDuration) * EspressoSecondsPerLevel;
        public static float MagnetBonusMetres => Level(UpgradeType.MagnetRadius) * MagnetMetresPerLevel;
        public static bool StartWithShield => Level(UpgradeType.StartingShield) > 0;
        public static float TipMultiplier => 1f + Level(UpgradeType.BaseTipMultiplier) * TipMultiplierPerLevel;
        public static float SnowboardBonusSeconds => Level(UpgradeType.SnowboardWax) * SnowboardSecondsPerLevel;
        public static float CooldownCutSeconds => Level(UpgradeType.QuickRecharge) * CooldownCutPerLevel;

        public static string DisplayName(UpgradeType t) => t switch
        {
            UpgradeType.EspressoDuration => "Double-Shot Espresso",
            UpgradeType.MagnetRadius => "Stronger Package Magnet",
            UpgradeType.StartingShield => "Pre-Wrapped (Starting Shield)",
            UpgradeType.BaseTipMultiplier => "Customer Charm",
            UpgradeType.SnowboardWax => "Snowboard Wax",
            UpgradeType.QuickRecharge => "Quick Recharge",
            _ => t.ToString(),
        };

        /// <summary>What the CURRENT level gives.</summary>
        public static string EffectText(UpgradeType t) => EffectAt(t, Level(t));

        /// <summary>What a given level gives (the shop shows the current level and the next one).</summary>
        public static string EffectAt(UpgradeType t, int lvl) => t switch
        {
            UpgradeType.EspressoDuration => $"Espresso +{lvl * EspressoSecondsPerLevel:0} s",
            UpgradeType.MagnetRadius => $"Magnet range +{lvl * MagnetMetresPerLevel:0} m",
            UpgradeType.StartingShield => lvl > 0 ? "Every shift starts wrapped" : "No starting shield",
            UpgradeType.BaseTipMultiplier => $"Tips x{1f + lvl * TipMultiplierPerLevel:0.0}",
            UpgradeType.SnowboardWax => $"Snowboard {3f + lvl * SnowboardSecondsPerLevel:0.0} s",
            UpgradeType.QuickRecharge => $"Cooldowns -{lvl * CooldownCutPerLevel:0.0} s",
            _ => "",
        };

        /// <summary>One line on what the upgrade is for.</summary>
        public static string Blurb(UpgradeType t) => t switch
        {
            UpgradeType.EspressoDuration => "Longer Espresso Overdrive.",
            UpgradeType.MagnetRadius => "The Package Magnet pulls from further away.",
            UpgradeType.StartingShield => "Every shift starts with a Bubble Wrap Shield.",
            UpgradeType.BaseTipMultiplier => "More Tips on every delivery.",
            UpgradeType.SnowboardWax => "Longer snowboard rides (Frostbite, E).",
            UpgradeType.QuickRecharge => "Snowboard and rocket recharge faster.",
            _ => "",
        };

        /// <summary>Wipes levels and spending (Stage Tester, bots). Lifetime Tips are SaveManager's.</summary>
        public static void ResetAll()
        {
            for (int i = 0; i < Count; i++) PlayerPrefs.DeleteKey(Key((UpgradeType)i));
            PlayerPrefs.DeleteKey(SaveManager.KeyPrefix + TipsSpentKey);
            PlayerPrefs.Save();
        }
    }
}
