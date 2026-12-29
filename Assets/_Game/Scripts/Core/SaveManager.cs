using UnityEngine;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// Local high scores in PlayerPrefs (Windows: the registry under the company/product name).
    /// Three values: BestDistance (m), BestTips, TotalLifetimeTips.
    /// (Godot: a ConfigFile in user://.)
    ///
    /// Bots set KeyPrefix so test runs never touch the player's real records.
    /// </summary>
    public static class SaveManager
    {
        public const string BestDistanceKey = "BestDistance";
        public const string BestTipsKey = "BestTips";
        public const string TotalLifetimeTipsKey = "TotalLifetimeTips";

        /// <summary>Prepended to every key. Empty for real play; "ddtest_" etc. for bots.</summary>
        public static string KeyPrefix { get; set; } = "";

        public struct RunResult
        {
            public float distance, bestDistance;
            public int tips, bestTips, lifetimeTips;
            public bool newBestDistance, newBestTips;
        }

        public static float BestDistance => PlayerPrefs.GetFloat(KeyPrefix + BestDistanceKey, 0f);
        public static int BestTips => PlayerPrefs.GetInt(KeyPrefix + BestTipsKey, 0);
        public static int TotalLifetimeTips => PlayerPrefs.GetInt(KeyPrefix + TotalLifetimeTipsKey, 0);

        /// <summary>Adds a finished run: updates the bests, adds its tips to the lifetime total, saves.</summary>
        public static RunResult RecordRun(float distance, int tips)
        {
            distance = Mathf.Max(0f, distance);
            tips = Mathf.Max(0, tips);
            var r = new RunResult { distance = distance, tips = tips };

            float oldDist = BestDistance;
            int oldTips = BestTips;
            r.newBestDistance = distance > oldDist + 0.01f;
            r.newBestTips = tips > oldTips;
            r.bestDistance = r.newBestDistance ? distance : oldDist;
            r.bestTips = r.newBestTips ? tips : oldTips;
            r.lifetimeTips = TotalLifetimeTips + tips;

            PlayerPrefs.SetFloat(KeyPrefix + BestDistanceKey, r.bestDistance);
            PlayerPrefs.SetInt(KeyPrefix + BestTipsKey, r.bestTips);
            PlayerPrefs.SetInt(KeyPrefix + TotalLifetimeTipsKey, r.lifetimeTips);
            PlayerPrefs.Save();
            return r;
        }

        /// <summary>Wipes the three records (Stage Tester button, bots).</summary>
        public static void ResetAll()
        {
            PlayerPrefs.DeleteKey(KeyPrefix + BestDistanceKey);
            PlayerPrefs.DeleteKey(KeyPrefix + BestTipsKey);
            PlayerPrefs.DeleteKey(KeyPrefix + TotalLifetimeTipsKey);
            PlayerPrefs.Save();
        }
    }
}
