using DeliveryDriver.Core;
using UnityEngine;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// Throwaway on-screen readout for the greybox (OnGUI = Unity's immediate-mode debug UI,
    /// like drawing Labels in Godot's _draw). The real HUD will be uGUI / UI Toolkit.
    /// </summary>
    public class GreyboxDebugHud : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GreyboxRunTester tester;

        private GUIStyle style, big;

        private void OnGUI()
        {
            if (tester == null) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = 18 };
                style.normal.textColor = Color.white;
                big = new GUIStyle(style) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                big.normal.textColor = Color.white;
            }

            var p = tester.Player;
            var theme = p.CurrentTheme;
            string text =
                $"{(theme != null ? theme.FullName : "No theme")}\n" +
                $"Mechanic: {(theme != null ? theme.mechanicName : "-")}\n" +
                $"Speed {tester.RunSpeed.CurrentSpeed:0.0} / {tester.RunSpeed.MaxSpeed:0} m/s   Distance {tester.RunSpeed.Distance:0} m\n" +
                $"State {p.State}   Lane {p.CurrentLane}\n\n" +
                "A/D lanes   Space jump   S slide / fast-fall   E punch (Main Street)\n" +
                "1 / 2 / 3 switch map   R restart";

            GUI.Box(new Rect(10, 10, 560, 170), GUIContent.none);
            GUI.Label(new Rect(20, 16, 540, 160), text, style);

            if (p.IsCrashed)
                GUI.Label(new Rect(0, Screen.height * 0.35f, Screen.width, 120),
                    $"DELIVERY FAILED\n<size=22>{tester.CrashReason}. Press R.</size>", big);
        }
    }
}
