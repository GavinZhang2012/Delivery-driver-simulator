#if UNITY_EDITOR
using DeliveryDriver.Core;
using DeliveryDriver.Player;
using DeliveryDriver.Track;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Tools > Delivery Runner > Stage Tester: a dockable panel for testing stages while developing.
    ///
    ///   Play Mode: switch map / physics profile instantly, spawn a Choice Tunnel just ahead,
    ///              lock the speed, add test packages, trigger a test crash, restart.
    ///   Edit Mode: the map buttons choose which map the next Play starts on (DevRunManager >
    ///              Start Theme Index in the open scene); the rest unlocks when you press Play.
    ///
    /// Build-safe: it lives in an Editor folder and is wrapped in #if UNITY_EDITOR, so it is never
    /// compiled into a standalone player. It only calls public runtime APIs, so it holds no game state.
    /// Also opens from the PlayerController's component menu (right-click > Open Stage Tester).
    /// </summary>
    public class StageTesterWindow : EditorWindow
    {
        private const string MenuPath = "Tools/Delivery Runner/Stage Tester";

        // One button per stage: -1 = the plain Dev Map profile, 0..2 = DevRunManager.Themes slots.
        private static readonly (string label, int index)[] Stages =
        {
            ("Dev Map", -1),
            ("Main Street (Punch)", 0),
            ("Frostbite Blvd (Ice Slide)", 1),
            ("Zero-G Strip Mall (High Float)", 2),
        };

        private DevRunManager run;           // Cached; re-found only when lost (scene change, play toggle).
        private float targetSpeed = 20f;
        private int packageCount = 5;
        private Vector2 scroll;
        private string lastAction = "";

        [MenuItem(MenuPath, priority = 0)]
        public static void Open()
        {
            var w = GetWindow<StageTesterWindow>();
            w.titleContent = new GUIContent("Stage Tester");
            w.minSize = new Vector2(300f, 360f);
            w.Show();
        }

        private void OnEnable() => EditorApplication.playModeStateChanged += OnPlayModeChanged;
        private void OnDisable() => EditorApplication.playModeStateChanged -= OnPlayModeChanged;

        private void OnPlayModeChanged(PlayModeStateChange _)
        {
            run = null;   // Play mode swaps the scene objects: find them again.
            lastAction = "";
            Repaint();
        }

        // Live numbers in Play Mode (about 10x a second; OnGUI alone only redraws on mouse-over).
        private void OnInspectorUpdate()
        {
            if (Application.isPlaying) Repaint();
        }

        private DevRunManager FindRun()
        {
            if (run == null) run = FindAnyObjectByType<DevRunManager>();
            return run;
        }

        // =====================================================================
        // GUI
        // =====================================================================

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            bool playing = Application.isPlaying;
            var r = FindRun();

            DrawStatus(playing, r);
            if (r == null)
            {
                EditorGUILayout.EndScrollView();
                return;
            }

            EditorGUILayout.Space(6f);
            DrawStageButtons(playing, r);

            EditorGUILayout.Space(6f);
            DrawGameLoopControls(playing, r);

            EditorGUILayout.Space(6f);
            using (new EditorGUI.DisabledScope(!playing))
            {
                DrawTrackControls(r);
                EditorGUILayout.Space(6f);
                DrawPlayerControls(r);
                EditorGUILayout.Space(6f);
                DrawPowerUpControls(r);
                EditorGUILayout.Space(6f);
                DrawAudioHooks();
            }
            if (!playing) EditorGUILayout.HelpBox("Track, speed, package, power-up and crash controls work in Play Mode.", MessageType.None);

            if (!string.IsNullOrEmpty(lastAction))
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.LabelField(lastAction, EditorStyles.miniLabel);
            }
            EditorGUILayout.EndScrollView();
        }

        /// <summary>
        /// Test Audio Hooks: one button per SFX hook (fires it exactly like the game does) and a live
        /// count of how often each hook fired from real gameplay, so wiring can be checked before any
        /// .wav files exist. Empty slots are silent but still counted.
        /// </summary>
        private void DrawAudioHooks()
        {
            EditorGUILayout.LabelField("Test Audio Hooks", EditorStyles.boldLabel);
            var am = AudioManager.Instance;
            if (am == null)
            {
                EditorGUILayout.HelpBox("No AudioManager running (Play Mode, Dev Map v17+).", MessageType.None);
                return;
            }
            EditorGUILayout.LabelField($"Music: {(am.CurrentMusic != null ? am.CurrentMusic.name : "none assigned")}   " +
                                       $"Music vol {am.MusicSourceVolume:0.00}   SFX vol {am.SfxSourceVolume:0.00}   Master {AudioListener.volume:0.00}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Last hook: {(am.LastHook.HasValue ? am.LastHook.Value.ToString() : "-")}", EditorStyles.miniLabel);
            int n = AudioManager.HookCount;
            for (int i = 0; i < n; i += 2)
            {
                EditorGUILayout.BeginHorizontal();
                for (int k = i; k < i + 2 && k < n; k++)
                {
                    var h = (SfxHook)k;
                    var clip = am.ClipFor(h);
                    string label = $"{h}  x{am.FireCount(h)}{(clip != null ? "" : "  (no clip)")}";
                    if (GUILayout.Button(label)) { am.Play(h); lastAction = $"Audio hook {h} fired{(clip != null ? $": {clip.name}" : " (no clip assigned, silent)")}."; }
                }
                EditorGUILayout.EndHorizontal();
            }
            if (GUILayout.Button("Fire every hook")) { for (int k = 0; k < n; k++) am.Play((SfxHook)k); lastAction = "Fired all audio hooks."; }
            if (Application.isPlaying) Repaint();   // Live counts.
        }

        /// <summary>Mode banner plus a checklist of the systems this window drives.</summary>
        private void DrawStatus(bool playing, DevRunManager r)
        {
            var banner = new GUIStyle(EditorStyles.helpBox) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            string mode = EditorApplication.isPaused ? "PLAY MODE (paused)" : playing ? "PLAY MODE" : "EDIT MODE";
            var old = GUI.backgroundColor;
            GUI.backgroundColor = playing ? new Color(0.45f, 0.85f, 0.5f) : new Color(0.75f, 0.75f, 0.75f);
            EditorGUILayout.LabelField(mode, banner, GUILayout.Height(26f));
            GUI.backgroundColor = old;

            if (r == null)
            {
                bool built = System.IO.File.Exists(DevMapBuilder.ScenePath);
                EditorGUILayout.HelpBox(playing
                        ? "No DevRunManager in the running scene, so there's nothing to drive. Play from the Dev Map."
                        : built ? "The open scene has no DevRunManager. Open the Dev Map to test stages."
                                : "The Dev Map hasn't been built yet.",
                    MessageType.Warning);
                using (new EditorGUI.DisabledScope(playing))
                {
                    if (built && GUILayout.Button("Open Dev Map") && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                        EditorSceneManager.OpenScene(DevMapBuilder.ScenePath);
                    if (!built && GUILayout.Button("Build Dev Map")) DevMapBuilder.BuildMenu();
                }
                return;
            }

            // Systems checklist: every missing piece is reported instead of throwing.
            var p = r.Player;
            var s = r.Spawner;
            int themeSlots = r.Themes != null ? r.Themes.Length : 0;
            int themesSet = 0;
            if (r.Themes != null) foreach (var t in r.Themes) if (t != null) themesSet++;
            Check("Player (PlayerController)", p != null);
            Check("Delivery (DeliveryCarrier)", p != null && p.GetComponent<DeliveryCarrier>() != null);
            Check($"Track (SegmentSpawner){(s != null ? $": {s.SegmentPrefabs.Count} chunks" : "")}", s != null);
            Check("Choice Tunnel prefab", s != null && s.ChoiceTunnelPrefab != null);
            Check("Deliveries (DeliveryDirector)", s != null && s.GetComponent<DeliveryDirector>() != null);
            Check($"Map themes (TrackTheme): {themesSet}/{themeSlots} assigned", themeSlots > 0 && themesSet == themeSlots);
            Check("Power-ups (PowerUpManager)", p != null && p.GetComponent<PowerUpManager>() != null);
            Check("Mystery Parcels (MysteryParcelDirector)", s != null && s.GetComponent<MysteryParcelDirector>() != null);
            Check("Game loop (GameFlow + title / HUD / Shift Terminated UI)", r.GetComponent<GameFlow>() != null);

            if (playing && p != null)
            {
                var c = p.GetComponent<DeliveryCarrier>();
                string map = r.ThemeIndex < 0 || p.CurrentTheme == null ? "Dev Map (base moveset)" : p.CurrentTheme.displayName;
                EditorGUILayout.LabelField(
                    $"Map: {map}\n" +
                    $"Speed: {p.ForwardSpeed:0.0} m/s{(p.SpeedLock > 0f ? "  (locked)" : "")}   State: {p.State}\n" +
                    $"Distance: {p.Distance:0} m   Chunk: {(s != null && s.CurrentSegment != null ? s.CurrentSegment.name : "-")}\n" +
                    (c != null ? $"Carrying: {c.carriedPackages}   Tips: {c.deliveredTips}   Missed: {c.missedDeliveries}   Score: {c.score}" : "Carrying: -"),
                    EditorStyles.helpBox);
            }
            else if (!playing)
            {
                int start = r.StartThemeIndex;
                EditorGUILayout.LabelField($"Next Play starts on: {StageName(r, start)}", EditorStyles.helpBox);
            }
        }

        /// <summary>Title / pause / game over state, plus the saved high scores.</summary>
        private void DrawGameLoopControls(bool playing, DevRunManager r)
        {
            EditorGUILayout.LabelField("Game loop + high scores", EditorStyles.boldLabel);
            var flow = r.GetComponent<GameFlow>();
            if (playing && flow != null)
            {
                EditorGUILayout.LabelField($"State: {flow.Current}{(flow.GameOverPending ? " (crash, panel coming)" : "")}", EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(flow.Current != GameFlow.State.Title))
                        if (GUILayout.Button("Start Shift", GUILayout.Height(24f))) { flow.StartShift(); lastAction = "Shift started."; }
                    using (new EditorGUI.DisabledScope(flow.Current != GameFlow.State.Running && flow.Current != GameFlow.State.Paused))
                        if (GUILayout.Button(flow.Current == GameFlow.State.Paused ? "Resume" : "Pause", GUILayout.Height(24f))) flow.TogglePause();
                    if (GUILayout.Button("Quit to Menu", GUILayout.Height(24f))) { flow.QuitToMenu(); lastAction = "Back to the title."; }
                }
            }
            EditorGUILayout.LabelField(
                $"Best Tips: {SaveManager.BestTips}   Best Distance: {SaveManager.BestDistance:0} m   Lifetime Tips: {SaveManager.TotalLifetimeTips}",
                EditorStyles.helpBox);
            if (GUILayout.Button("Reset High Scores (editor saves)", GUILayout.Height(22f))
                && EditorUtility.DisplayDialog("Reset high scores", "Wipe Best Tips, Best Distance and Lifetime Tips saved by Play Mode?", "Reset", "Cancel"))
            {
                SaveManager.ResetAll();
                lastAction = "High scores reset.";
            }
            EditorGUILayout.LabelField(
                $"Tip Shop: wallet ${UpgradeManager.Wallet} (spent {UpgradeManager.TipsSpent})   Espresso {UpgradeManager.Level(UpgradeType.EspressoDuration)}  Magnet {UpgradeManager.Level(UpgradeType.MagnetRadius)}  " +
                $"Shield {UpgradeManager.Level(UpgradeType.StartingShield)}  Charm {UpgradeManager.Level(UpgradeType.BaseTipMultiplier)}",
                EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("+100 Lifetime Tips (test)")) { SaveManager.RecordRun(0f, 100); lastAction = "Added 100 Lifetime Tips to spend in the shop."; }
                if (GUILayout.Button("Reset Upgrades") && EditorUtility.DisplayDialog("Reset upgrades", "Wipe every Tip Shop level and refund all spent Tips?", "Reset", "Cancel"))
                {
                    UpgradeManager.ResetAll();
                    lastAction = "Upgrades reset (Tips refunded). They apply from the next run.";
                }
            }
            if (!playing && flow != null)
                EditorGUILayout.HelpBox("Play opens on the title overlay; click Start Shift (or press Enter, or the button above). " +
                                        "Untick DevRun > GameFlow > Show Title to skip it while iterating.", MessageType.None);
        }

        private static void Check(string label, bool ok)
        {
            var style = new GUIStyle(EditorStyles.label) { richText = true };
            EditorGUILayout.LabelField(ok ? $"<color=#3c3>OK</color>   {label}" : $"<color=#e55>MISSING</color>   {label}", style);
        }

        private static string StageName(DevRunManager r, int index)
        {
            if (index < 0) return "Dev Map (base moveset)";
            if (r.Themes == null || index >= r.Themes.Length || r.Themes[index] == null) return $"Map {index + 1} (slot empty)";
            return r.Themes[index].displayName;
        }

        /// <summary>Play Mode: switch now. Edit Mode: set the map the next Play starts on.</summary>
        private void DrawStageButtons(bool playing, DevRunManager r)
        {
            EditorGUILayout.LabelField(playing ? "Stage (switches immediately)" : "Stage (for the next Play)", EditorStyles.boldLabel);
            int current = playing ? r.ThemeIndex : r.StartThemeIndex;
            foreach (var (label, index) in Stages)
            {
                bool exists = index < 0 || (r.Themes != null && index < r.Themes.Length && r.Themes[index] != null);
                using (new EditorGUI.DisabledScope(!exists || (playing && r.Player == null)))
                {
                    var old = GUI.backgroundColor;
                    if (index == current) GUI.backgroundColor = new Color(0.55f, 0.8f, 1f);
                    string text = exists ? label : $"{label}  (no TrackTheme assigned)";
                    if (GUILayout.Button(text, GUILayout.Height(24f)))
                    {
                        if (playing) { r.ApplyTheme(index); lastAction = $"Switched to {StageName(r, index)}."; }
                        else SetStartStage(r, index);
                    }
                    GUI.backgroundColor = old;
                }
            }
        }

        private void SetStartStage(DevRunManager r, int index)
        {
            var so = new SerializedObject(r);
            so.FindProperty("startThemeIndex").intValue = index;
            so.ApplyModifiedProperties();   // Undo-able, marks the scene dirty (save it to keep the choice).
            lastAction = $"Next Play starts on {StageName(r, index)}. Save the scene to keep it.";
        }

        private void DrawTrackControls(DevRunManager r)
        {
            EditorGUILayout.LabelField("Track", EditorStyles.boldLabel);
            bool hasTunnel = r.Spawner != null && r.Spawner.ChoiceTunnelPrefab != null;
            using (new EditorGUI.DisabledScope(!hasTunnel || r.Player == null || r.Player.IsCrashed))
            {
                if (GUILayout.Button(hasTunnel ? "Spawn Choice Tunnel Now" : "Spawn Choice Tunnel Now (no prefab assigned)", GUILayout.Height(24f)))
                    lastAction = r.SpawnChoiceTunnelNow()
                        ? "Choice Tunnel laid just ahead: left = Main Street, middle = Frostbite, right = Zero-G."
                        : "Couldn't spawn the Choice Tunnel.";
            }

            // Deliveries come one at a time, far apart: this skips the wait.
            var director = r.Spawner != null ? r.Spawner.GetComponent<DeliveryDirector>() : null;
            using (new EditorGUI.DisabledScope(director == null || r.Player == null || r.Player.IsCrashed))
            {
                if (GUILayout.Button(director != null ? "Start Delivery Now" : "Start Delivery Now (no DeliveryDirector)", GUILayout.Height(24f)))
                    lastAction = director.StartDeliveryNow()
                        ? "New order: package placed just ahead, its house follows a couple of chunks later."
                        : "No chunk ahead has a package spot yet. Try again in a second.";
            }
            if (director != null && Application.isPlaying) EditorGUILayout.LabelField($"Order: {director.Status}", EditorStyles.miniLabel);
        }

        private void DrawPlayerControls(DevRunManager r)
        {
            var p = r.Player;
            EditorGUILayout.LabelField("Player", EditorStyles.boldLabel);
            if (p == null) { EditorGUILayout.HelpBox("No PlayerController assigned on DevRunManager.", MessageType.Warning); return; }

            // Speed: lock to a value, or let the speed curve drive it again.
            targetSpeed = EditorGUILayout.Slider("Speed (m/s)", targetSpeed, 2f, 60f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Lock speed")) { p.SpeedLock = targetSpeed; lastAction = $"Speed locked at {targetSpeed:0.0} m/s."; }
                if (GUILayout.Button("Top speed"))
                {
                    p.SpeedLock = 0f; p.SetRunTime(p.SpeedRampDuration);
                    if (r.Ramp != null) r.Ramp.SkipToMax();
                    lastAction = "Jumped to the top of the speed ramp.";
                }
                if (GUILayout.Button("Follow ramp")) { p.SpeedLock = 0f; lastAction = "Speed follows the difficulty ramp again."; }
            }
            DrawDifficultyRamp(r);

            // Packages.
            var carrier = p.GetComponent<DeliveryCarrier>();
            using (new EditorGUI.DisabledScope(carrier == null))
            using (new EditorGUILayout.HorizontalScope())
            {
                packageCount = Mathf.Max(1, EditorGUILayout.IntField(packageCount, GUILayout.Width(40f)));
                if (GUILayout.Button($"+{packageCount} Packages")) { carrier.AddPackages(packageCount); lastAction = $"Added {packageCount} test package(s)."; }
                if (GUILayout.Button("Clear")) { carrier.AddPackages(-carrier.carriedPackages); lastAction = "Emptied the driver's hands."; }
            }

            // Crash and restart.
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(p.IsCrashed))
                    if (GUILayout.Button("Test Crash / Wipeout", GUILayout.Height(24f)))
                    {
                        p.Crash("Stage Tester: test wipeout");
                        lastAction = "Crashed on purpose.";
                    }
                if (GUILayout.Button("Restart Run", GUILayout.Height(24f))) { r.Restart(); lastAction = "Restarted."; }
            }
        }

        /// <summary>Live readout of the distance-based difficulty ramp, plus jumps along it.</summary>
        private void DrawDifficultyRamp(DevRunManager r)
        {
            var ramp = r.Ramp;
            if (ramp == null) { EditorGUILayout.HelpBox("No DifficultyRamp on the DevRun object: speed follows the player's time curve.", MessageType.Info); return; }
            var p = r.Player;
            EditorGUILayout.LabelField("Difficulty Ramp", EditorStyles.boldLabel);
            if (Application.isPlaying)
            {
                var sp = r.Spawner;
                EditorGUILayout.LabelField($"Distance (ramp)   {ramp.RampDistance:0} m");
                EditorGUILayout.LabelField($"Speed             {p.ForwardSpeed:0.0} m/s  (base {ramp.CurrentBaseSpeed:0.0}, cap {ramp.MaxForwardSpeed:0})");
                EditorGUILayout.LabelField($"Difficulty        x{ramp.SpeedMultiplier:0.00}  ({ramp.Difficulty01 * 100f:0}% of the way to the cap)");
                if (sp != null)
                    EditorGUILayout.LabelField($"Reaction time     {sp.MinReactionTime:0.000} s  (base {sp.BaseMinReactionTime:0.00}, floor {ramp.MinReactionTimeFloor:0.00})   recovery {sp.PostActionRecoveryTime:0.00} s");
                EditorGUILayout.LabelField($"Obstacle density  +{ramp.ObstacleDensityBias * 100f:0}% breather swap chance");
                Repaint();
            }
            bool on = EditorGUILayout.Toggle("Ramp enabled", ramp.RampEnabled);
            if (on != ramp.RampEnabled) { ramp.RampEnabled = on; lastAction = on ? "Difficulty ramp on." : "Ramp off: the player's old time curve drives speed."; }
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Reset ramp")) { ramp.ResetRamp(); lastAction = "Ramp back to the start speed."; }
                if (GUILayout.Button("+500 m")) { ramp.SkipTo(ramp.RampDistance + 500f); lastAction = $"Ramp jumped to {ramp.RampDistance:0} m."; }
                if (GUILayout.Button("Skip to cap")) { ramp.SkipToMax(); lastAction = "Ramp at the speed cap (tightest reaction time)."; }
            }
        }

        /// <summary>Priority Mystery Parcel effects: a random one (like picking up a ? box) or any specific one.</summary>
        private void DrawPowerUpControls(DevRunManager r)
        {
            EditorGUILayout.LabelField("Power-Ups (Mystery Parcel)", EditorStyles.boldLabel);
            var pu = r.Player != null ? r.Player.GetComponent<PowerUpManager>() : null;
            if (pu == null)
            {
                EditorGUILayout.HelpBox("No PowerUpManager on the Player. Rebuild the Dev Map (Delivery Driver > Build Dev Map).", MessageType.Warning);
                return;
            }
            bool dead = r.Player.IsCrashed;
            using (new EditorGUI.DisabledScope(dead))
            {
                if (GUILayout.Button("Trigger Random Power-Up", GUILayout.Height(24f)))
                    lastAction = $"Random power-up: {PowerUpManager.DisplayName(pu.ActivateRandom())}.";
                for (int i = 0; i < PowerUpManager.Count; i += 2)
                    using (new EditorGUILayout.HorizontalScope())
                        for (int k = i; k < i + 2 && k < PowerUpManager.Count; k++)
                        {
                            var type = (PowerUpType)k;
                            var old = GUI.backgroundColor;
                            if (Application.isPlaying && pu.IsActive(type)) GUI.backgroundColor = new Color(1f, 0.85f, 0.3f);
                            if (GUILayout.Button(PowerUpManager.DisplayName(type))) { pu.Activate(type); lastAction = $"{PowerUpManager.DisplayName(type)} on."; }
                            GUI.backgroundColor = old;
                        }
            }
            if (GUILayout.Button("Clear Power-Ups")) { pu.ClearAll(); lastAction = "All power-ups off, normal stats restored."; }
            if (Application.isPlaying)
            {
                string s = pu.Summary;
                EditorGUILayout.LabelField(s.Length > 0 ? s : "No power-up active.", EditorStyles.helpBox);
            }
        }
    }
}
#endif
