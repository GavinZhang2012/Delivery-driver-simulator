using UnityEngine;

namespace DeliveryDriver.Core
{
    public enum UpgradeType { EspressoDuration, MagnetRadius, StartingShield, BaseTipMultiplier }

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
    ///
    /// Gameplay reads the bonuses once at run start (PowerUpManager / DeliveryCarrier Start); every
    /// level-0 bonus is neutral, so with nothing bought the maths is exactly the original.
    /// </summary>
    public static class UpgradeManager
    {
        public const int Count = 4;
        public const string TipsSpentKey = "TipsSpent";

        public const float EspressoSecondsPerLevel = 1f;
        public const float MagnetMetresPerLevel = 3f;
        public const float TipMultiplierPerLevel = 0.2f;

        // Cost of the NEXT level (index = current level).
        private static readonly int[][] Costs =
        {
            new[] { 10, 20, 35, 55, 80 },      // Espresso Duration
            new[] { 10, 20, 35, 55, 80 },      // Magnet Radius
            new[] { 40 },                      // Starting Shield
            new[] { 25, 50, 90, 140, 200 },    // Base Tip Multiplier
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

        public static string DisplayName(UpgradeType t) => t switch
        {
            UpgradeType.EspressoDuration => "Double-Shot Espresso",
            UpgradeType.MagnetRadius => "Stronger Package Magnet",
            UpgradeType.StartingShield => "Pre-Wrapped (Starting Shield)",
            UpgradeType.BaseTipMultiplier => "Customer Charm",
            _ => t.ToString(),
        };

        /// <summary>What the CURRENT level gives.</summary>
        public static string EffectText(UpgradeType t) => t switch
        {
            UpgradeType.EspressoDuration => $"Espresso Overdrive +{EspressoBonusSeconds:0} s",
            UpgradeType.MagnetRadius => $"Magnet pull range +{MagnetBonusMetres:0} m",
            UpgradeType.StartingShield => StartWithShield ? "Every shift starts with Bubble Wrap" : "Start every shift with a Bubble Wrap Shield",
            UpgradeType.BaseTipMultiplier => $"Delivery Tips x{TipMultiplier:0.0}",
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
