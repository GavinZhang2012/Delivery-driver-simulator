using UnityEngine;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// One place that reads the keyboard / mouse. Gameplay scripts never call Input directly,
    /// so rebinding, gamepad or the new Input System package later only touches this file.
    /// Uses the classic Input Manager (Project Settings > Player > Active Input Handling).
    /// (Godot: Input.is_action_just_pressed(), with the actions defined here instead of a menu.)
    ///
    /// CONTROLS
    ///   Lane left / right   A / D   or   Left / Right arrows
    ///   Jump                Space, W, Up arrow
    ///   Slide / fast-fall   S, Down arrow, Left Ctrl
    ///   Punch (Main Street) E, F, left mouse
    ///   Restart             R            Debug theme switch  1 / 2 / 3
    ///   Pause / resume      Esc, P
    ///   Skip the tutorial   Tab (first shift only)
    /// </summary>
    public static class GameInput
    {
        private static bool Down(KeyCode a) => Input.GetKeyDown(a);

        /// <summary>
        /// Set by GameFlow while the run isn't live (title, pause, game over): the runner's controls read
        /// as not pressed, so a key tapped in a menu never jumps or switches lanes behind it.
        /// </summary>
        public static bool GameplayBlocked { get; set; }

        private static bool Play(bool pressed) => pressed && !GameplayBlocked;

        public static bool LeftPressed => Play(Down(KeyCode.A) || Down(KeyCode.LeftArrow));
        public static bool RightPressed => Play(Down(KeyCode.D) || Down(KeyCode.RightArrow));
        public static bool JumpPressed => Play(Down(KeyCode.Space) || Down(KeyCode.W) || Down(KeyCode.UpArrow));
        public static bool SlidePressed => Play(Down(KeyCode.S) || Down(KeyCode.DownArrow) || Down(KeyCode.LeftControl));
        /// <summary>E: switch the map's gear (snowboard / rocket) on or off.</summary>
        public static bool GearPressed => Play(Down(KeyCode.E));
        public static bool PunchPressed => Play(Down(KeyCode.E) || Down(KeyCode.F) || (Input.GetMouseButtonDown(0) && !PointerOverUI));
        public static bool RestartPressed => Down(KeyCode.R);
        public static bool PausePressed => Down(KeyCode.Escape) || Down(KeyCode.P);
        /// <summary>Tab: skip the first-run tutorial.</summary>
        public static bool SkipTutorialPressed => Play(Down(KeyCode.Tab));

        /// <summary>True while the mouse is over a uGUI element (so clicking Pause doesn't also punch).</summary>
        public static bool PointerOverUI =>
            UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();

        /// <summary>Returns 0-8 if a number key 1-9 was pressed this frame, otherwise -1.</summary>
        public static int NumberPressed()
        {
            for (int i = 0; i < 9; i++)
                if (Down(KeyCode.Alpha1 + i)) return i;
            return -1;
        }
    }
}
