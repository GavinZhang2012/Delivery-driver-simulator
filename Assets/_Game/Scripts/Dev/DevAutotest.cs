using System.Collections;
using System.Collections.Generic;
using System.IO;
using DeliveryDriver.Core;
using DeliveryDriver.Player;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Dev
{
    /// <summary>
    /// Movement smoke test. Only runs when a build is launched with  -ddtest &lt;folder&gt;.
    /// A bot drives the PlayerController through every map on flat road and measures jump
    /// apex/airtime, lane-change overshoot, slide, fast-fall, punch, ramp climbing, side-swipe and
    /// head-on crashes, then writes autotest.txt + screenshots into the folder and quits.
    /// </summary>
    public class DevAutotest : MonoBehaviour
    {
        private string folder;
        private readonly List<string> log = new List<string>();
        private DevRunManager run;
        private PlayerController player;
        private SegmentSpawner spawner;
        private Material testMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-ddtest")
                {
                    UpgradeManager.ResetAll();   // Bot prefix: leftovers from an aborted run must not skew the tests.
                    var go = new GameObject("DevAutotest");
                    go.AddComponent<DevAutotest>().folder = args[i + 1];
                    DontDestroyOnLoad(go);
                }
        }

        private float nextBeat;

        /// <summary>Every 2 s (real time) one state line in heartbeat.txt: if the game ever freezes, the last line shows where.</summary>
        private void Update()
        {
            if (Time.unscaledTime < nextBeat || player == null) return;
            nextBeat = Time.unscaledTime + 2f;
            try
            {
                File.AppendAllText(Path.Combine(folder, "heartbeat.txt"),
                    $"t {Time.unscaledTime:0} z {player.transform.position.z:0.0} speed {player.ForwardSpeed:0.0} timeScale {Time.timeScale:0.00} " +
                    $"chunks {spawner.ActiveSegments.Count} crashed {player.IsCrashed} last '{(log.Count > 0 ? log[log.Count - 1] : "")}'\n");
            }
            catch (IOException) { }
        }

        private void Log(string s)
        {
            log.Add(s);
            Debug.Log("[Autotest] " + s);
            try { File.AppendAllText(Path.Combine(folder, "autotest_partial.txt"), s + "\n"); } catch (IOException) { }   // Survives a freeze.
        }
        private void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));

        private TrackSegment Chunk(string name)
        {
            foreach (var p in spawner.SegmentPrefabs) if (p != null && p.name == name) return p;
            return null;
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            StartCoroutine(Watchdog());
            yield return null;
            run = FindAnyObjectByType<DevRunManager>();
            if (run == null) { Log("FAIL no DevRunManager"); Finish(); yield break; }
            player = run.Player;
            spawner = run.Spawner;
            testMaterial = player.GetComponentInChildren<Renderer>().sharedMaterial;
            var parcelDirector = spawner.GetComponent<MysteryParcelDirector>();
            if (parcelDirector != null) parcelDirector.ChancePerChunk = 0f;   // Random ? boxes would skew the scripted tests (PowerUpTest places its own).

            spawner.DebugForce(Chunk("Easy_OpenRoad"));   // Movement tests on empty road.
            spawner.Rebuild();

            yield return new WaitForSeconds(1f);
            Shot("01_start");
            Log($"start pos {player.transform.position} grounded {player.IsGrounded} speed {player.ForwardSpeed:0.0} lane {player.CurrentLane}");

            for (int i = 0; i < run.Themes.Length; i++)
            {
                run.ApplyTheme(i);
                Log($"--- map {i}: {run.Themes[i].FullName}  (jumpForce x{player.jumpForceMultiplier:0.00}, gravity x{player.gravityMultiplier:0.00}, laneDamping {player.laneDamping:0.00})");
                yield return new WaitForSeconds(0.4f);
                yield return JumpTest($"jump_map{i}");
                yield return LaneTest();
                yield return SlideTest(i);
                yield return FastFallTest();
                if (player.Modifiers.Has(ThemeAbility.Punch)) yield return PunchTest();
                if (player.IsCrashed) { Finish(); yield break; }
            }

            run.ApplyTheme(0);
            yield return DeliveryTest();
            var popups = FindAnyObjectByType<DeliveryDriver.UI.TipPopups>();
            Log($"tip popups: {(popups != null ? $"last '{popups.LastText}', live now {popups.LiveCount}" : "MISSING")}");
            var feed = FindAnyObjectByType<DeliveryDriver.UI.TipFeed>();
            Log($"tip feed: {(feed != null ? $"last '{feed.LastText}', lines showing {feed.LineCount}" : "MISSING")}");
            Shot("tip_feed");
            yield return null;
            yield return HudTest();
            ColourTest();
            yield return GroundTest();
            yield return BeaconTest();
            yield return ChoiceTunnelTest();
            yield return SpeedLockTest();
            run.ApplyTheme(0);
            yield return DifficultyTest();
            yield return JuiceTest();
            run.ApplyTheme(0);
            yield return PowerUpTest();
            yield return RowSpacingTest();
            yield return MapPoolTest();
            yield return AbilityTest();
            yield return RouteTest();
            run.ApplyTheme(0);
            yield return RampTest();
            yield return SideHitTest();
            yield return CrashTest();
            yield return GameLoopTest();
            AudioTest();
            Finish();
        }

        /// <summary>
        /// Lays every chunk in turn at 18 and 30 m/s and measures each consecutive row gap against
        /// speed x reaction time (or x recovery time after a forced jump/slide/punch row).
        /// Runs once with spacing off (the authored layout) and once with it on.
        /// </summary>
        private IEnumerator RowSpacingTest()
        {
            run.ApplyTheme(0);
            foreach (float speed in new[] { 18f, 30f })
            {
                player.SpeedLock = speed;
                yield return null;
                yield return null;
                foreach (bool enforce in new[] { false, true })
                {
                    spawner.EnforceRowSpacing = enforce;
                    int pairs = 0, bad = 0, pushed = 0;
                    float worst = float.MaxValue, added = 0f;
                    string worstAt = "", lengths = "";
                    // Layouts: every chunk in sequence (all chunk-to-chunk joins), then each chunk repeated.
                    for (int layout = -1; layout < spawner.SegmentPrefabs.Count; layout++)
                    {
                        if (layout < 0) spawner.DebugCycleAll(); else spawner.DebugForce(spawner.SegmentPrefabs[layout]);
                        spawner.Rebuild();
                        yield return null;
                        pushed += spawner.RowsPushed;
                        added += spawner.MetresInserted;
                        TrackSegment prevSeg = null;
                        ObstacleRow prev = null;
                        foreach (var seg in spawner.ActiveSegments)
                        {
                            var rows = seg.GetRows(player.LaneWidth, spawner.RowMergeGap);
                            if (layout >= 0 && seg.SourcePrefab == spawner.SegmentPrefabs[layout] && !lengths.Contains(seg.name))
                                lengths += $"\n    {seg.name}: {seg.Length:0.0} m, rows {string.Join("  ", rows)}";
                            foreach (var r in rows)
                            {
                                if (prev != null)
                                {
                                    pairs++;
                                    float gap = seg.RowFrontZ(r) - prevSeg.RowBackZ(prev);
                                    float need = spawner.RequiredGap(prev, r, player.ForwardSpeed);
                                    if (gap < need - 0.05f) bad++;
                                    if (gap - need < worst) { worst = gap - need; worstAt = $"{prevSeg.name} {prev} -> {seg.name} {r}: gap {gap:0.0} m, need {need:0.0} m"; }
                                }
                                prev = r;
                                prevSeg = seg;
                            }
                        }
                    }
                    Log($"row spacing {(enforce ? "ON " : "OFF")} at {speed:0} m/s: {pairs} row pairs, {bad} closer than reaction distance, " +
                        $"{pushed} rows pushed (+{added:0} m road); tightest: {worstAt}" + (enforce ? lengths : ""));
                }
            }
            spawner.EnforceRowSpacing = true;
            player.SpeedLock = 0f;
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            spawner.Rebuild();
            yield return new WaitForSeconds(0.5f);
        }

        /// <summary>
        /// Main Street PBR ground: which materials the road / sidewalk / curb use, and whether the texture lines up
        /// across chunk seams (texture coordinate at the end of one road = at the start of the next, mod 1).
        /// </summary>
        private IEnumerator GroundTest()
        {
            if (player.IsCrashed) { player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0); player.BeginRun(); }
            run.ApplyTheme(0);
            spawner.DebugForce(null);
            spawner.Rebuild();
            yield return new WaitForSeconds(1.2f);
            var segs = new List<TrackSegment>(spawner.ActiveSegments);
            string mats = "-";
            float worst = 0f;
            int seams = 0;
            var mpb = new MaterialPropertyBlock();
            for (int i = 0; i + 1 < segs.Count; i++)
            {
                var a = Road(segs[i]); var b = Road(segs[i + 1]);
                if (a == null || b == null) continue;
                if (i == 0) mats = $"road {a.sharedMaterial.name}, sidewalk {Named(segs[i], "Sidewalk")}, curb {Named(segs[i], "CurbStrip")}";
                // Texture coordinate along Z at the seam, from each side: uv = st.offset + st.tiling * t (t = 0..1 along the face).
                float ea = SeamCoord(a, mpb, end: true), sb = SeamCoord(b, mpb, end: false);
                float ra = SeamCoordReversed(a, mpb, end: true), rb = SeamCoordReversed(b, mpb, end: false);
                float d = Mathf.Min(Mathf.Abs(Mathf.Repeat(ea - sb + 0.5f, 1f) - 0.5f), Mathf.Abs(Mathf.Repeat(ra - rb + 0.5f, 1f) - 0.5f));
                worst = Mathf.Max(worst, d); seams++;
            }
            Log($"ground Main Street: {mats}; texture mismatch across {seams} chunk seams: worst {worst:0.0000} tile (expect ~0)");
            Shot("ground_mainstreet");
        }

        private static Renderer Road(TrackSegment s)
        {
            foreach (var r in s.GetComponentsInChildren<Renderer>()) if (r.name == "Road") return r;
            return null;
        }

        private static string Named(TrackSegment s, string n)
        {
            foreach (var r in s.GetComponentsInChildren<Renderer>()) if (r.name == n) return r.sharedMaterial != null ? r.sharedMaterial.name : "null";
            return "-";
        }

        /// <summary>World-anchored texture coordinate (in tiles) at the road's near / far edge, read back from its _BaseMap_ST.</summary>
        private static float SeamCoord(Renderer r, MaterialPropertyBlock mpb, bool end)
        {
            r.GetPropertyBlock(mpb);
            Vector4 st = mpb.GetVector("_BaseMap_ST");
            // Whichever of u / v runs along Z has tiling = length / tile; the other = width / tile. Road is longer than wide.
            bool vAlongZ = st.y >= st.x;
            float tiling = vAlongZ ? st.y : st.x, offset = vAlongZ ? st.w : st.z;
            // UV may run with +Z or -Z: far edge of A = offset + tiling (or offset), near edge of B = offset (or offset + tiling).
            return end ? offset + tiling : offset;
        }

        private static float SeamCoordReversed(Renderer r, MaterialPropertyBlock mpb, bool end) => SeamCoord(r, mpb, !end);

        /// <summary>Obstacle archetype colours: which shared material each kind uses across every chunk prefab.</summary>
        private void ColourTest()
        {
            var byKind = new Dictionary<string, HashSet<Material>>();
            int renderers = 0;
            foreach (var p in spawner.SegmentPrefabs)
            {
                if (p == null) continue;
                foreach (var o in p.GetComponentsInChildren<Obstacle>(true))
                {
                    string kind = o is BreakableBarrier ? "Punch" : o is MovingHazard ? "Moving" : o is KickerObstacle ? "KickerOnly" : o.name switch
                    {
                        "LowBarrier" => "Jump", "DuckSign" => "Slide", _ => "LaneSwitch",
                    };
                    var r = o.GetComponent<Renderer>();
                    if (r == null) continue;
                    renderers++;
                    if (!byKind.TryGetValue(kind, out var set)) byKind[kind] = set = new HashSet<Material>();
                    set.Add(r.sharedMaterial);
                }
            }
            var parts = new List<string>();
            foreach (var kv in byKind)
            {
                var names = new List<string>();
                foreach (var m in kv.Value) names.Add(m != null ? $"{m.name} #{ColorUtility.ToHtmlStringRGB(m.GetColor("_BaseColor"))}" : "null");
                parts.Add($"{kv.Key}: {string.Join(", ", names)}");
            }
            Log($"obstacle colours ({renderers} obstacle renderers in {spawner.SegmentPrefabs.Count} chunk prefabs): {string.Join("  |  ", parts)}");
        }

        /// <summary>Next-house beacon: on the HUD's next house while carrying; moves on / hides the moment it's delivered.</summary>
        private IEnumerator BeaconTest()
        {
            var beacon = FindAnyObjectByType<NextHouseBeacon>();
            var director = spawner.GetComponent<DeliveryDirector>();
            var pu = player.GetComponent<PowerUpManager>();
            if (beacon == null || director == null) { Log("beacon: FAIL no NextHouseBeacon / DeliveryDirector"); yield break; }
            if (player.IsCrashed) { player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0); player.BeginRun(); }
            run.ApplyTheme(0);
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            spawner.Rebuild();
            yield return new WaitForSeconds(1.5f);
            // Chase packages until we carry one whose house is addressed.
            float t0 = Time.time;
            while (director.NextHouse == null && Time.time - t0 < 20f && !player.IsCrashed)
            {
                if (pu != null) pu.GrantGrace(1f);
                int? want = director.TargetLane;
                if (want.HasValue && want.Value != player.CurrentLane) player.RequestLaneChange(want.Value - player.CurrentLane);
                yield return null;
            }
            yield return null;
            var first = director.NextHouse;
            bool onIt = first != null && beacon.Current == first;
            float dz = first != null ? first.transform.position.z - player.transform.position.z : 0f;
            Log($"beacon: carrying {(first != null)}, beacon on the HUD's next house {onIt} ({(first != null ? (first.Side < 0 ? "left" : "right") : "-")}, {dz:0} m ahead), beacon at the porch {(first != null && Vector3.Distance(beacon.transform.position, first.LandingPoint) < 0.01f)}");
            if (first == null) yield break;
            bool shot = false;
            t0 = Time.time;
            while (!first.Served && Time.time - t0 < 25f && !player.IsCrashed)   // Until THIS house is delivered.
            {
                if (pu != null) pu.GrantGrace(1f);
                if (!shot && first.transform.position.z - player.transform.position.z < 30f) { Shot("beacon_next_house"); shot = true; }
                yield return null;
            }
            yield return null;   // Beacon updates in LateUpdate.
            Log($"beacon after delivery: house served {first.Served}, beacon still on it {beacon.Current == first} (expect False), now on {(beacon.Current != null ? $"the next house {beacon.Current.transform.position.z - player.transform.position.z:0} m ahead" : "nothing (no other order)")}, matches HUD {beacon.Current == director.NextHouse}");
        }

        /// <summary>HUD readability: dark backings, and the order text never overlaps the F1 debug box.</summary>
        private IEnumerator HudTest()
        {
            var dbg = FindAnyObjectByType<DeliveryDriver.UI.GreyboxDebugHud>();
            var hud = FindAnyObjectByType<DeliveryDriver.UI.RunHUD>();
            if (dbg == null || hud == null) { Log("hud: FAIL missing GreyboxDebugHud / RunHUD"); yield break; }
            bool defaultShown = dbg.ShowStats;
            Transform root = hud.transform;
            var orderBack = FindDeep(root, "OrderBacking") as RectTransform;
            var statsBack = FindDeep(root, "StatsBacking") as RectTransform;
            foreach (bool on in new[] { false, true })
            {
                dbg.ShowStats = on;
                yield return null; yield return null;
                string overlap = "-";
                if (orderBack != null && orderBack.gameObject.activeInHierarchy)
                {
                    var c = new Vector3[4];
                    orderBack.GetWorldCorners(c);   // Screen-space overlay canvas: world = screen pixels (y up).
                    var box = DeliveryDriver.UI.GreyboxDebugHud.StatsRect;
                    float topFromTop = Screen.height - c[1].y, left = c[0].x;
                    bool hits = on && left < box.xMax && topFromTop < box.yMax;
                    overlap = $"order panel x {c[0].x:0}-{c[2].x:0}, top {topFromTop:0} px from the top -> overlaps the debug box {hits}";
                }
                Log($"hud (debug box {(on ? "ON" : "off")}): {overlap}; stats panel {(statsBack != null && statsBack.gameObject.activeInHierarchy ? $"{statsBack.sizeDelta.x:0}x{statsBack.sizeDelta.y:0}" : "MISSING")}");
                Shot(on ? "hud_debug_on" : "hud_debug_off");
                yield return null;
            }
            Log($"hud: debug box shown by default in this build {defaultShown} (expect False outside the Editor)");
            dbg.ShowStats = true;   // The other screenshots keep the stats box for diagnosis.
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = FindDeep(c, name); if (f != null) return f; }
            return null;
        }

        /// <summary>
        /// Collectable route: on random chunks, a bot that always steers to the nearest package ahead (like a
        /// player would) should get (nearly) all of them. Compared with the old random spots. Invincible
        /// (grace) so the number measures the package layout, not obstacle dodging.
        /// </summary>
        private IEnumerator RouteTest()
        {
            var director = spawner.GetComponent<DeliveryDirector>();
            var pu = player.GetComponent<PowerUpManager>();
            if (director == null || pu == null) { Log("route: FAIL no DeliveryDirector / PowerUpManager"); yield break; }
            if (player.IsCrashed) { player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0); player.BeginRun(); }
            bool wasRoute = director.CollectableRoute;
            foreach (bool route in new[] { true, false })
                foreach (float speed in route ? new[] { 18f, 28f } : new[] { 18f })   // Old random layout: one baseline speed.
                    for (int m = 0; m < run.Themes.Length; m++)
                    {
                        director.CollectableRoute = route;
                        run.ApplyTheme(m);
                        player.GetComponent<MapAbilities>()?.SetGear(true);   // E: ride the kickers (packages hang on the arcs).
                        player.SpeedLock = speed;
                        spawner.DebugForce(null);
                        spawner.Rebuild();
                        yield return null;
                        int got0 = director.PackagesPickedUp, left0 = director.PackagesLeftBehind;
                        float travelled = 0f, lastZ = player.transform.position.z;
                        while (travelled < 450f && !player.IsCrashed)
                        {
                            pu.GrantGrace(1f);
                            int? want = director.TargetLane;
                            if (want.HasValue && want.Value != player.CurrentLane) player.RequestLaneChange(want.Value - player.CurrentLane);
                            float dz = player.transform.position.z - lastZ; if (dz > 0f) travelled += dz; lastZ = player.transform.position.z;
                            yield return null;
                        }
                        int got = director.PackagesPickedUp - got0, left = director.PackagesLeftBehind - left0;
                        Log($"route {(route ? "ON " : "off")} {run.Themes[m].displayName,-20} @ {speed:0} m/s: picked up {got}, left behind {left} -> {(got + left > 0 ? 100f * got / (got + left) : 0f):0}%{(player.IsCrashed ? "  CRASHED" : "")}");
                        if (player.IsCrashed) { player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0); player.BeginRun(); }
                    }
            director.CollectableRoute = wasRoute;
            player.SpeedLock = 0f;
            run.ApplyTheme(0);
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            spawner.Rebuild();
            while (player.CurrentLane != 0) { player.RequestLaneChange(-player.CurrentLane); yield return null; }
            yield return new WaitForSeconds(2f);   // Grace runs out on empty road.
        }

        /// <summary>Audio hooks: what fired during the whole test run, and empty slots stay silent (no console noise).</summary>
        private void AudioTest()
        {
            var am = AudioManager.Instance;
            if (am == null) { Log("audio: FAIL no AudioManager"); return; }
            Log($"audio hooks fired during the tests: {am.Summary()}");
            int noise = 0;
            Application.LogCallback count = (msg, st, type) => { if (type != LogType.Log) noise++; };
            Application.logMessageReceived += count;
            for (int k = 0; k < AudioManager.HookCount; k++) am.Play((SfxHook)k);
            Application.logMessageReceived -= count;
            float userSfx = GameSettings.SfxVolume;   // Shared with the real game's PlayerPrefs: put it back.
            GameSettings.SfxVolume = 0.25f;
            float sfxVol = am.SfxSourceVolume;
            GameSettings.SfxVolume = userSfx;
            Log($"audio: fired every hook once more with empty slots -> {noise} warnings/errors (expect 0); SFX slider 0.25 -> source volume {sfxVol:0.00}; music '{(am.CurrentMusic != null ? am.CurrentMusic.name : "none")}'");
        }

        /// <summary>E abilities: cars drive at you (Main Street), snowboard + kickers (Frostbite), rocket (Zero-G).</summary>
        private IEnumerator AbilityTest()
        {
            var ab = player.GetComponent<MapAbilities>();
            if (ab == null) { Log("abilities: FAIL no MapAbilities on the player"); yield break; }
            if (player.IsCrashed) { player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0); player.BeginRun(); }
            player.SpeedLock = 18f;

            // Cars: the middle lane of Easy_Traffic, dodge left once it starts driving.
            run.ApplyTheme(0);
            spawner.DebugForce(Chunk("Easy_Traffic"));
            spawner.Rebuild();
            yield return null;
            MovingHazard car = null;
            foreach (var seg in spawner.ActiveSegments)
                if (seg.StartZ > player.transform.position.z + 10f) { foreach (var h in seg.GetComponentsInChildren<MovingHazard>()) if (h.name == "Car") { car = h; break; } if (car != null) break; }
            float carZ0 = car != null ? car.transform.localPosition.z : 0f;
            bool shot = false;
            float t0 = Time.time;
            while (car != null && car.transform.position.z > player.transform.position.z - 3f && Time.time - t0 < 6f && !player.IsCrashed)
            {
                if (car.IsDriving && player.CurrentLane == 0) player.RequestLaneChange(-1);
                if (!shot && car.IsDriving && car.transform.position.z - player.transform.position.z < 20f) { Shot("ability_car"); shot = true; }
                yield return null;
            }
            Log($"cars: gear on Main Street: snowboard {ab.OnSnowboard} rocket {ab.RocketOn} (expect False False); car found {car != null}, drove {(car != null ? carZ0 - car.transform.localPosition.z : 0f):0.0} m toward you, dodged without crashing {!player.IsCrashed}{(player.IsCrashed ? $" (crash: '{run.CrashReason}', {Time.time - t0:0.00} s in, lane {player.CurrentLane}, car {(car != null ? car.transform.position.z - player.transform.position.z : 0f):0.0} m ahead)" : "")}");
            if (player.IsCrashed) yield break;
            while (player.CurrentLane != 0) { player.RequestLaneChange(-player.CurrentLane); yield return null; }

            // Snowboard (always on in Frostbite) over Easy_Kicker.
            run.ApplyTheme(1);
            spawner.DebugForce(Chunk("Easy_Kicker"));
            spawner.Rebuild();
            yield return null;
            yield return null;
            float base0 = player.BaseSpeed;
            bool offAtStart = !ab.OnSnowboard;
            ab.SetGear(true);   // What E does.
            yield return null;
            Log($"gear: Frostbite snowboard off until E {offAtStart}, on after E {ab.OnSnowboard}");
            float maxRise = 0f, groundY = player.LastGroundY, maxMult = 1f;
            int launches0 = ab.RampLaunches;
            shot = false;
            bool landedAfterLaunch = false;
            for (float t = 0f; t < 4f && !player.IsCrashed && !landedAfterLaunch; t += Time.deltaTime)   // Stop once we've landed (row spacing moved the hurdles past the landing).
            {
                if (ab.RampLaunches > launches0 && player.IsGrounded && maxRise > 1f) landedAfterLaunch = true;
                maxRise = Mathf.Max(maxRise, player.transform.position.y - groundY);
                maxMult = Mathf.Max(maxMult, player.ForwardSpeed / Mathf.Max(0.1f, player.BaseSpeed));
                if (!shot && ab.RampLaunches > launches0 && t > 0.2f && player.transform.position.y - groundY > 3f) { Shot("ability_snowboard"); shot = true; }
                yield return null;
            }
            Log($"snowboard: on {ab.OnSnowboard}, speed x{maxMult:0.00} (base {base0:0.0}), kicker launches {ab.RampLaunches - launches0}, highest {maxRise:0.0} m above the road, crashed {player.IsCrashed}");
            if (player.IsCrashed) yield break;
            // Narrow kicker: Easy_SideKickers has a 1-lane kicker in the LEFT lane first.
            spawner.DebugForce(Chunk("Easy_SideKickers"));
            spawner.Rebuild();
            while (player.CurrentLane != -1) { player.RequestLaneChange(-1); yield return null; }
            int nl0 = ab.RampLaunches;
            float narrowRise = 0f, gy = player.LastGroundY;
            for (float t = 0f; t < 3f && !player.IsCrashed; t += Time.deltaTime)
            {
                narrowRise = Mathf.Max(narrowRise, player.transform.position.y - gy);
                yield return null;
            }
            Log($"snowboard on a 1-lane kicker (left lane, Easy_SideKickers): launches {ab.RampLaunches - nl0}, highest {narrowRise:0.0} m, crashed {player.IsCrashed}");
            if (player.IsCrashed) yield break;
            while (player.CurrentLane != 0) { player.RequestLaneChange(1); yield return null; }

            // Kicker-only walls and the truck roof, at the slowest and the top speed.
            foreach (float lockSpeed in new[] { 16.8f, 30f })
            {
                player.SpeedLock = lockSpeed;
                yield return KickerRun(ab, 1, "Intro_Frostbite", 0);
                yield return KickerRun(ab, 1, "Medium_IceWallLeft", -1);
                yield return KickerRun(ab, 1, "Medium_TruckJump", -1);
                yield return KickerRun(ab, 2, "Medium_ForceFieldRight", 1);
                yield return KickerRun(ab, 2, "Hard_ForceFieldMiddle", 0);
                if (player.IsCrashed) yield break;
            }
            // On Main Street the same chunk's wall is hidden (no gear to launch you).
            run.ApplyTheme(0);
            spawner.DebugForce(Chunk("Medium_IceWallLeft"));
            spawner.Rebuild();
            yield return null;
            int shownWalls = 0;
            foreach (var seg in spawner.ActiveSegments) foreach (var k in seg.GetComponentsInChildren<KickerObstacle>()) shownWalls++;
            Log($"kicker walls on Main Street: {shownWalls} showing (expect 0); snowboard {ab.OnSnowboard} (expect False)");

            // Map intros: a fresh run opens with the map's own showcase chunks right after the start road.
            spawner.DebugForce(null);
            for (int m = 0; m < run.Themes.Length; m++)
            {
                run.ApplyTheme(m);
                spawner.Rebuild();
                yield return null;
                var names = new List<string>();
                foreach (var seg in spawner.ActiveSegments) { names.Add(seg.name); if (names.Count >= 5) break; }
                float firstAction = -1f;
                foreach (var seg in spawner.ActiveSegments)
                    if (seg.Obstacles.Count > 0 && seg.EndZ > player.transform.position.z) { firstAction = Mathf.Max(0f, seg.StartZ - player.transform.position.z); break; }
                Log($"intro {run.Themes[m].displayName}: track {string.Join(" > ", names)}; first obstacles {firstAction:0} m ahead");
            }
            player.SpeedLock = 18f;

            // Rocket (always on in Zero-G): speed only, stays on the ground on open road.
            run.ApplyTheme(2);
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            spawner.Rebuild();
            yield return null;
            ab.SetGear(true);   // E: rocket on.
            yield return new WaitUntil(() => player.IsGrounded || player.IsCrashed);   // Not still in the air from the last test.
            yield return new WaitForSeconds(0.3f);
            float groundY0 = player.LastGroundY, maxRiseR = 0f, peakMult = 1f, travelled = 0f, lastZ = player.transform.position.z;
            shot = false;
            while (travelled < 200f && !player.IsCrashed)
            {
                maxRiseR = Mathf.Max(maxRiseR, player.transform.position.y - groundY0);
                peakMult = Mathf.Max(peakMult, player.ForwardSpeed / Mathf.Max(0.1f, player.BaseSpeed));
                float dz = player.transform.position.z - lastZ; if (dz > 0f) travelled += dz; lastZ = player.transform.position.z;
                if (!shot && travelled > 80f) { Shot("ability_rocket"); shot = true; }
                yield return null;
            }
            Log($"rocket: on {ab.RocketOn}, speed x{peakMult:0.00} ({player.ForwardSpeed:0.0} m/s), highest {maxRiseR:0.00} m above the road (expect ~0: no flying), grounded {player.IsGrounded}, lifted {player.IsLifted}, crashed {player.IsCrashed}");
            if (player.IsCrashed) yield break;
            run.ApplyTheme(0);
            yield return new WaitForSeconds(1.5f);
            Log($"rocket after switching to Main Street: on {ab.RocketOn} (expect False), ability speed x{player.AbilitySpeedMultiplier:0.00}");

            player.SpeedLock = 0f;
            ab.StopAll();
            run.ApplyTheme(0);
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            spawner.Rebuild();
            yield return new WaitForSeconds(0.3f);
            if (player.IsCrashed) { player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0); player.BeginRun(); }
        }

        /// <summary>
        /// Ride one kicker chunk in the kicker's lane with the map's gear: the wall must be cleared (or the roof
        /// landed on) without crashing. Logs launches, height over the obstacle and packages picked up.
        /// </summary>
        private IEnumerator KickerRun(MapAbilities ab, int theme, string chunk, int lane)
        {
            if (player.IsCrashed) yield break;
            var director = spawner.GetComponent<DeliveryDirector>();
            var pu = player.GetComponent<PowerUpManager>();
            float lockWas = player.SpeedLock;
            var t = run.Themes[theme];
            if (t.maxForwardSpeed > 0f) player.SpeedLock = Mathf.Min(lockWas, t.maxForwardSpeed);   // Zero-G tops out at 24 (x1.5 rocket = 36).
            run.ApplyTheme(theme);
            ab.SetGear(true);   // E: snowboard / rocket on.
            spawner.DebugForce(Chunk(chunk));
            spawner.Rebuild();
            yield return null;
            KickerObstacle target = null;
            foreach (var seg in spawner.ActiveSegments)
                foreach (var k in seg.GetComponentsInChildren<KickerObstacle>())
                    if (k.transform.position.z > player.transform.position.z + 70f && (target == null || k.transform.position.z < target.transform.position.z)) target = k;   // Far enough to change lanes first.
            if (target == null) { Log($"kicker {chunk}: FAIL no KickerObstacle showing on {run.Themes[theme].displayName}"); yield break; }
            var tb = target.GetComponent<Collider>().bounds;
            int launches0 = ab.RampLaunches, picked0 = director != null ? director.PackagesPickedUp : 0;
            float overBy = float.NegativeInfinity, roofTime = 0f;
            bool shot = false;
            float t0 = Time.time;
            if (pu != null) pu.ClearAll();
            bool approach = false;
            while (!player.IsCrashed && player.transform.position.z < tb.max.z + 3f && Time.time - t0 < 12f)
            {
                // The run-up (an earlier copy of the chunk may start right where we stand after the rebuild) is
                // protected; from 45 m before the measured wall on, no help at all.
                if (!approach && player.transform.position.z < tb.min.z - 45f) { if (pu != null) pu.GrantGrace(0.3f); }
                else if (!approach) { approach = true; if (pu != null) pu.ClearAll(); }
                tb = target.GetComponent<Collider>().bounds;   // Re-read: a floating-origin shift moves everything.
                if (player.CurrentLane != lane && player.transform.position.z < tb.min.z - 25f) player.RequestLaneChange(lane - player.CurrentLane);
                var p = player.transform.position;
                if (p.z > tb.min.z - 0.5f && p.z < tb.min.z + 0.8f) overBy = Mathf.Max(overBy, p.y - tb.max.y);
                if (target.IsRoof && player.IsGrounded && p.z > tb.min.z && p.z < tb.max.z && Mathf.Abs(p.y - tb.max.y) < 0.3f) roofTime += Time.deltaTime;
                if (!shot && ab.RampLaunches > launches0 && p.z > tb.min.z - 8f) { Shot($"kicker_{chunk}_{(player.SpeedLock > 20f ? "fast" : "slow")}"); shot = true; }
                yield return null;
            }
            string speed = $"{player.ForwardSpeed:0} m/s";
            string what = target.IsRoof ? $"rode the roof {roofTime:0.00} s" : $"cleared the wall by {overBy:0.0} m";
            Log($"kicker {chunk,-22} {run.Themes[theme].displayName,-20} @ {speed}: lane {player.CurrentLane}, launches {ab.RampLaunches - launches0}, {what}, packages {(director != null ? director.PackagesPickedUp - picked0 : 0)}, crashed {player.IsCrashed}{(player.IsCrashed ? $" ('{run.CrashReason}')" : "")}");
            player.SpeedLock = lockWas;
            if (player.IsCrashed) { player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0); player.BeginRun(); }
        }

        /// <summary>Each map lays only its own chunks (random picker, several rebuilds per map).</summary>
        private IEnumerator MapPoolTest()
        {
            var start = Chunk("Easy_OpenRoad");
            var seenBy = new Dictionary<string, HashSet<int>>();
            for (int i = 0; i < run.Themes.Length; i++)
            {
                run.ApplyTheme(i);
                spawner.DebugForce(null);
                int laid = 0, foreign = 0;
                var names = new HashSet<string>();
                for (int k = 0; k < 6; k++)
                {
                    spawner.Rebuild();
                    yield return null;
                    var pool = new List<TrackSegment>(spawner.ActivePool);
                    foreach (var seg in spawner.ActiveSegments)
                    {
                        if (seg.SourcePrefab == start && !pool.Contains(start)) continue;   // The safe start road.
                        laid++;
                        names.Add(seg.name);
                        if (!pool.Contains(seg.SourcePrefab)) foreign++;
                        if (!seenBy.TryGetValue(seg.name, out var set)) seenBy[seg.name] = set = new HashSet<int>();
                        set.Add(i);
                    }
                }
                Log($"map pool {run.Themes[i].displayName}: {spawner.ActivePool.Count} chunks in its pool, laid {laid} ({names.Count} different), from other maps {foreign}");
            }
            int shared = 0;
            foreach (var kv in seenBy) if (kv.Key != "Easy_OpenRoad" && kv.Value.Count > 1) shared++;
            Log($"map pools: {shared} chunk(s) appeared on more than one map (expect 0)");
            run.ApplyTheme(0);
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            spawner.Rebuild();
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>Distance ramp: speed, reaction tightening, density, and Espresso on top of the ramped speed.</summary>
        private IEnumerator DifficultyTest()
        {
            var ramp = run.Ramp;
            if (ramp == null) { Log("FAIL difficulty: no DifficultyRamp"); yield break; }
            var pu = player.GetComponent<PowerUpManager>();
            player.SpeedLock = 0f;
            spawner.DebugForce(Chunk("Easy_OpenRoad"));   // Nothing to hit while speeds jump around.
            spawner.Rebuild();
            ramp.SkipTo(0f);
            yield return new WaitForSeconds(0.2f);
            Log($"difficulty @0 m: base {ramp.CurrentBaseSpeed:0.0} m/s (x{ramp.SpeedMultiplier:0.00}), reaction {spawner.MinReactionTime:0.000} s, density +{ramp.ObstacleDensityBias * 100f:0}%");
            ramp.SkipTo(1500f);
            yield return new WaitForSeconds(0.2f);
            float base1500 = ramp.CurrentBaseSpeed;
            Log($"difficulty @1500 m: base {base1500:0.0} m/s (x{ramp.SpeedMultiplier:0.00}, {ramp.Difficulty01 * 100f:0}%), forward {player.ForwardSpeed:0.0}, reaction {spawner.MinReactionTime:0.000} s, density +{ramp.ObstacleDensityBias * 100f:0}%");

            // Espresso: boost on top of the ramped speed, then back to the CURRENT ramped speed (not the start speed).
            pu.Activate(PowerUpType.EspressoOverdrive);
            yield return new WaitForSeconds(1f);
            float boosted = player.ForwardSpeed, baseDuring = ramp.CurrentBaseSpeed;
            while (pu.IsActive(PowerUpType.EspressoOverdrive)) yield return null;
            yield return new WaitForSeconds(0.8f);
            Log($"espresso on ramp: {boosted:0.0} m/s boosted (base {baseDuring:0.0}, x{boosted / Mathf.Max(0.01f, baseDuring):0.00}); after it ends {player.ForwardSpeed:0.0} m/s vs ramped base {ramp.CurrentBaseSpeed:0.0} (start speed {player.StartSpeed:0.0})");
            pu.ClearAll();

            ramp.SkipToMax();
            yield return new WaitForSeconds(0.2f);
            Log($"difficulty @cap ({ramp.RampDistance:0} m): base {ramp.CurrentBaseSpeed:0.0} / cap {ramp.MaxForwardSpeed:0}, reaction {spawner.MinReactionTime:0.000} s (floor {ramp.MinReactionTimeFloor:0.00}), density +{ramp.ObstacleDensityBias * 100f:0}%");
            ramp.SkipTo(5000f);
            yield return new WaitForSeconds(0.2f);
            Log($"difficulty @5000 m: base {ramp.CurrentBaseSpeed:0.0} (capped), reaction {spawner.MinReactionTime:0.000} s");
            ramp.ResetRamp();
            ramp.SkipTo(0f);
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>Camera FOV with speed / Espresso, and shake trauma decay.</summary>
        private IEnumerator JuiceTest()
        {
            var juice = FindAnyObjectByType<CameraJuice>();
            if (juice == null) { Log("FAIL juice: no CameraJuice"); yield break; }
            var pu = player.GetComponent<PowerUpManager>();
            yield return new WaitForSeconds(1f);
            float slow = juice.CurrentFov;
            run.Ramp.SkipToMax();
            yield return new WaitForSeconds(1.5f);
            float fast = juice.CurrentFov;
            pu.Activate(PowerUpType.EspressoOverdrive);
            yield return new WaitForSeconds(1.2f);
            float espresso = juice.CurrentFov;
            Shot("juice_espresso");
            yield return null;
            pu.ClearAll();
            run.Ramp.SkipTo(0f);
            juice.AddTrauma(0.8f);
            yield return null;
            float t0 = juice.Trauma;
            yield return new WaitForSeconds(0.25f);
            float t1 = juice.Trauma;
            yield return new WaitForSeconds(0.6f);
            Log($"juice: FOV {slow:0.0} at start speed, {fast:0.0} at the cap, {espresso:0.0} with Espresso; shake trauma {t0:0.00} -> {t1:0.00} -> {juice.Trauma:0.00} (decays), shake setting {(GameSettings.CameraShake ? "on" : "off")}");
            yield return new WaitForSeconds(1.2f);
        }

        private void SaveTest()
        {
            SaveManager.ResetAll();
            var a = SaveManager.RecordRun(100f, 5);
            var b = SaveManager.RecordRun(50f, 9);
            Log($"save: run1 newBestDist {a.newBestDistance} newBestTips {a.newBestTips}; run2 newBestDist {b.newBestDistance} newBestTips {b.newBestTips}; " +
                $"stored best {SaveManager.BestDistance:0} m / {SaveManager.BestTips} tips / lifetime {SaveManager.TotalLifetimeTips} (expect 100 / 9 / 14), prefix '{SaveManager.KeyPrefix}'");
            SaveManager.ResetAll();
        }

        private void Refind()
        {
            run = FindAnyObjectByType<DevRunManager>();
            player = run.Player;
            spawner = run.Spawner;
        }

        /// <summary>Shift Terminated panel, Retry, Pause, title overlay, Start Shift (scene reloads in between).</summary>
        private IEnumerator GameLoopTest()
        {
            SaveTest();
            var flow = run.GetComponent<GameFlow>();
            if (flow == null) { Log("FAIL game loop: no GameFlow"); yield break; }

            // 1. The crash from CrashTest -> Shift Terminated panel after the wipeout delay.
            float t0 = Time.realtimeSinceStartup;
            while (flow.Current != GameFlow.State.GameOver && Time.realtimeSinceStartup - t0 < 4f) yield return null;
            yield return new WaitForSecondsRealtime(0.2f);
            var go = FindAnyObjectByType<DeliveryDriver.UI.GameOverUI>();
            Log($"game over: state {flow.Current}, panel showing {(go != null && go.IsShowing)}, run {flow.LastRun.distance:0} m / {flow.LastRun.tips} tips, " +
                $"best {flow.LastRun.bestDistance:0} m / {flow.LastRun.bestTips} tips (new {flow.LastRun.newBestDistance}/{flow.LastRun.newBestTips}), saved best {SaveManager.BestDistance:0} m, reason '{flow.LastCrashReason}'");
            Shot("gameover");
            yield return new WaitForSecondsRealtime(0.3f);

            // 2. Retry Shift: fresh scene, straight into the run.
            flow.RetryShift();
            yield return new WaitForSecondsRealtime(1.2f);
            Refind();
            flow = run.GetComponent<GameFlow>();
            var carrier = player.GetComponent<DeliveryCarrier>();
            Log($"retry: state {flow.Current}, timeScale {Time.timeScale:0}, crashed {player.IsCrashed}, distance {player.Distance:0} m, tips {(carrier != null ? carrier.deliveredTips : -1)}, " +
                $"ramp reset: base {(run.Ramp != null ? run.Ramp.CurrentBaseSpeed : -1f):0.0} m/s at ramp distance {(run.Ramp != null ? run.Ramp.RampDistance : -1f):0} m, reaction {spawner.MinReactionTime:0.000} s");

            // 3. Pause eases time to a stop and locks the controls; resume continues it.
            flow.Pause();
            yield return null;
            bool blockedAtOnce = GameInput.GameplayBlocked;
            float scaleAfterOneFrame = Time.timeScale;
            yield return new WaitForSecondsRealtime(0.25f);   // Past the ease.
            float d0 = player.Distance;
            Log($"pause ease: controls blocked at once {blockedAtOnce}, timeScale {scaleAfterOneFrame:0.00} after one frame, {Time.timeScale:0.00} after 0.25 s");

            // Settings from the pause menu: Esc closes it without resuming.
            var settings = FindAnyObjectByType<DeliveryDriver.UI.SettingsPanel>();
            if (settings != null)
            {
                float oldMaster = GameSettings.MasterVolume;
                bool oldShake = GameSettings.CameraShake;
                settings.Open(null);
                GameSettings.MasterVolume = 0.5f;
                yield return null;
                Shot("settings");
                yield return null;
                Log($"settings: open {settings.IsOpen}, overlay blocks Esc {GameFlow.OverlayOpen}, master 0.5 -> AudioListener.volume {AudioListener.volume:0.00}, state {flow.Current}");
                GameSettings.MasterVolume = oldMaster;
                GameSettings.CameraShake = oldShake;
                settings.Close();
                yield return null;
                Log($"settings closed: state still {flow.Current}, timeScale {Time.timeScale:0.00}");
            }
            else Log("FAIL settings panel missing");
            yield return new WaitForSecondsRealtime(0.6f);
            Shot("pause");
            yield return null;   // The capture happens at the end of the frame: keep the pause until then.
            float d1 = player.Distance;
            flow.Resume();
            yield return new WaitForSecondsRealtime(0.6f);
            Log($"pause: moved {d1 - d0:0.00} m while paused (timeScale was 0), {player.Distance - d1:0.0} m in 0.6 s after resume, state {flow.Current}");

            // Tip Shop maths (bot prefix: the player's real wallet is never touched).
            UpgradeManager.ResetAll();
            SaveManager.RecordRun(0f, 400);   // 400 lifetime Tips to spend.
            bool e1 = UpgradeManager.TryBuy(UpgradeType.EspressoDuration);
            bool m1 = UpgradeManager.TryBuy(UpgradeType.MagnetRadius);
            bool s1 = UpgradeManager.TryBuy(UpgradeType.StartingShield);
            bool s2 = UpgradeManager.TryBuy(UpgradeType.StartingShield);
            bool t1 = UpgradeManager.TryBuy(UpgradeType.BaseTipMultiplier);
            bool t2 = UpgradeManager.TryBuy(UpgradeType.BaseTipMultiplier);
            Log($"shop: bought espresso {e1}, magnet {m1}, shield {s1}, shield again {s2} (maxed), tips {t1}, tips again {t2} (too poor); " +
                $"wallet {UpgradeManager.Wallet} (expect 400-40-40-200-120 = 0), lifetime still {SaveManager.TotalLifetimeTips}, spent {UpgradeManager.TipsSpent}");

            // 4. Quit to Menu -> title overlay holds the run until Start Shift.
            GameFlow.ForceTitleOnNextLoad = true;   // Bots normally skip the title.
            flow.QuitToMenu();
            yield return new WaitForSecondsRealtime(1.2f);
            Refind();
            flow = run.GetComponent<GameFlow>();
            var title = FindAnyObjectByType<DeliveryDriver.UI.TitleOverlay>();

            // Upgrades are read at run start (this fresh scene).
            var pu = player.GetComponent<PowerUpManager>();
            var carrier2 = player.GetComponent<DeliveryCarrier>();
            Log($"upgrades in run: espresso {pu.EspressoDuration:0.0} s (base 7 + 1), magnet {pu.MagnetRange:0.0} m (base 16 + 3), starting shield {pu.IsActive(PowerUpType.BubbleWrapShield)}, tip x{carrier2.UpgradeTipMultiplier:0.0}");
            var shop = FindAnyObjectByType<DeliveryDriver.UI.ShopPanel>();
            if (shop != null)
            {
                shop.Open(null);
                yield return null;
                Shot("shop");
                yield return null;
                shop.Close();
            }
            else Log("FAIL shop panel missing");
            UpgradeManager.ResetAll();
            d0 = player.Distance;
            yield return new WaitForSecondsRealtime(0.6f);
            Shot("title");
            yield return null;
            Log($"title: state {flow.Current}, overlay showing {(title != null && title.IsShowing)}, timeScale {Time.timeScale:0}, moved {player.Distance - d0:0.00} m while on the title");
            flow.StartShift();
            yield return new WaitForSecondsRealtime(1.5f);
            Shot("hud_running");
            yield return null;
            Log($"start shift: state {flow.Current}, overlay showing {(title != null && title.IsShowing)}, distance {player.Distance:0.0} m after 1.5 s");
            SaveManager.ResetAll();
        }

        private IEnumerator JumpTest(string shotName)
        {
            yield return new WaitUntil(() => player.IsGrounded);
            float y0 = player.transform.position.y, t0 = Time.time, maxY = y0;
            bool shot = false;
            player.RequestJump();
            yield return null;
            while (!(player.IsGrounded && Time.time - t0 > 0.1f) && Time.time - t0 < 5f)
            {
                maxY = Mathf.Max(maxY, player.transform.position.y);
                if (!shot && player.VerticalVelocity <= 0f) { Shot(shotName); shot = true; }
                yield return null;
            }
            Log($"jump apex {maxY - y0:0.00} m, airtime {Time.time - t0:0.00} s");
        }

        private IEnumerator LaneTest()
        {
            int startLane = player.CurrentLane;
            player.RequestLaneChange(+1);
            float target = player.LaneX(player.CurrentLane), t0 = Time.time, reach = -1f, maxX = float.MinValue;
            while (Time.time - t0 < 1.5f)
            {
                float x = player.transform.position.x;
                maxX = Mathf.Max(maxX, x);
                if (reach < 0f && Mathf.Abs(x - target) < 0.1f) reach = Time.time - t0;
                yield return null;
            }
            Log($"lane {startLane}->{player.CurrentLane}: within 10cm after {reach:0.00} s, overshoot {maxX - target:0.00} m, final x {player.transform.position.x:0.00}");
            player.RequestLaneChange(-1);
            yield return new WaitForSeconds(1.2f);
        }

        private IEnumerator SlideTest(int i)
        {
            yield return new WaitUntil(() => player.IsGrounded);
            player.RequestSlide();
            yield return new WaitForSeconds(0.15f);
            var cc = player.GetComponent<CharacterController>();
            Log($"slide: state {player.State}, collider height {cc.height:0.00}");
            if (i == 0) Shot("slide");
            yield return new WaitForSeconds(1f);
            Log($"after slide: state {player.State}, collider height {cc.height:0.00}");
        }

        private IEnumerator FastFallTest()
        {
            yield return new WaitUntil(() => player.IsGrounded);
            player.RequestJump();
            yield return new WaitForSeconds(0.2f);
            float t0 = Time.time;
            player.RequestSlide();
            yield return null;
            while (!player.IsGrounded && Time.time - t0 < 3f) yield return null;
            yield return null;
            Log($"fast-fall: landed {Time.time - t0:0.00} s after input, state on landing {player.State}");
            yield return new WaitForSeconds(1f);
        }

        private IEnumerator PunchTest()
        {
            var barrier = SpawnBox(true, new Vector3(0f, 2.5f, player.transform.position.z + 30f), new Vector3(9.6f, 5f, 0.5f));
            yield return new WaitUntil(() => player.IsCrashed || barrier.transform.position.z - player.transform.position.z < 3.5f);
            player.RequestPunch();
            yield return new WaitForSeconds(0.6f);
            Log($"punch: barrier broken {barrier.GetComponent<BreakableBarrier>().IsBroken}, crashed {player.IsCrashed}");
            Destroy(barrier);
        }

        /// <summary>
        /// Dense deliveries on plain road (Easy_OpenRoad: package spots in the left/right lanes):
        ///   A. 280 m chasing the nearest package  -> lots collected and delivered, few misses
        ///   B. 160 m holding the middle lane      -> every package missed, score drops
        /// </summary>
        private IEnumerator DeliveryTest()
        {
            var carrier = player.GetComponent<DeliveryCarrier>();
            var director = spawner.GetComponent<DeliveryDirector>();
            if (carrier == null || director == null) { Log("delivery: FAIL DeliveryCarrier or DeliveryDirector missing"); yield break; }
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            spawner.Rebuild();
            carrier.score = 2000;   // Room for penalties to show.
            yield return null;

            string[] modes = { "chase packages", "hold middle lane", "chase doubles only" };
            float[] lengths = { 280f, 160f, 240f };
            float chance0 = director.DoubleChance;
            for (int m = 0; m < modes.Length; m++)
            {
                if (m == 2)
                {
                    director.DoubleChance = 1f;   // Every spot a double.
                    spawner.Rebuild();
                    yield return null;
                }
                int dels0 = carrier.deliveriesMade;
                bool shotDouble = false, shotHeld = false;
                int got0 = carrier.packagesCollected, tips0 = carrier.deliveredTips, missed0 = carrier.missedDeliveries, score0 = carrier.score;
                float lastZ = player.transform.position.z, travelled = 0f, t0 = Time.time;
                bool shot = false;
                int maxOpen = 0;
                while (travelled < lengths[m] && Time.time - t0 < 30f && !player.IsCrashed)
                {
                    float dz = player.transform.position.z - lastZ;   // Ignores the floating-origin jump back.
                    if (dz > 0f) travelled += dz;
                    lastZ = player.transform.position.z;
                    int want = m != 1 ? director.TargetLane ?? player.CurrentLane : 0;
                    if (want != player.CurrentLane) player.RequestLaneChange(want - player.CurrentLane);
                    maxOpen = Mathf.Max(maxOpen, director.OpenOrders);
                    if (m == 0 && !shot && carrier.InFlight > 0) { Shot("delivery_throw"); shot = true; }
                    if (m == 2 && !shotDouble && Time.time - t0 > 1.2f) { Shot("delivery_double_road"); shotDouble = true; }
                    if (m == 2 && !shotHeld && carrier.carriedPackages >= 2) { Shot("delivery_double_held"); shotHeld = true; }
                    if (m == 2 && !shot && carrier.InFlight >= 2) { Shot("delivery_double_throw"); shot = true; }
                    yield return null;
                }
                yield return new WaitForSeconds(0.6f);   // Let throws land.
                Log($"delivery '{modes[m]}' over {lengths[m]:0} m: collected {carrier.packagesCollected - got0}, delivered +{carrier.deliveredTips - tips0} tips " +
                    $"({carrier.deliveriesMade - dels0} packages), " +
                    $"missed +{carrier.missedDeliveries - missed0}, score {score0} -> {carrier.score}, open orders up to {maxOpen}, crashed {player.IsCrashed}");
            }
            director.DoubleChance = chance0;
            Log($"delivery: StartDeliveryNow ->{director.StartDeliveryNow()}, status '{director.Status}'");
            carrier.AddPackages(5);
            Log($"delivery: +5 test packages -> carrying {carrier.carriedPackages}");
            carrier.AddPackages(-carrier.carriedPackages);
            while (player.CurrentLane != 0) { player.RequestLaneChange(-player.CurrentLane); yield return null; }
        }
        /// <summary>Spawns a Choice Tunnel ahead and drives through the right-lane gate (Zero-G).</summary>
        private IEnumerator ChoiceTunnelTest()
        {
            run.ApplyTheme(-1);
            Log($"dev profile: theme {(player.CurrentTheme == null ? "none" : player.CurrentTheme.name)}, jumpForce x{player.jumpForceMultiplier:0.00}, index {run.ThemeIndex}");
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            bool spawned = run.SpawnChoiceTunnelNow();
            player.RequestLaneChange(+1);
            float t0 = Time.time;
            bool shot = false;
            while (run.ThemeIndex != 2 && Time.time - t0 < 8f && !player.IsCrashed)
            {
                var seg = spawner.CurrentSegment;
                if (!shot && seg != null && seg.name == "Special_ChoiceTunnel") { yield return new WaitForSeconds(0.25f); Shot("choice_tunnel"); shot = true; }
                yield return null;
            }
            Log($"choice tunnel: spawned {spawned}, map after the right gate = {run.ThemeIndex} ({(player.CurrentTheme != null ? player.CurrentTheme.displayName : "dev")}), took {Time.time - t0:0.0} s");
            player.RequestLaneChange(-1);
            yield return new WaitForSeconds(0.5f);
        }

        private IEnumerator SpeedLockTest()
        {
            player.SpeedLock = 42f;
            yield return new WaitForSeconds(0.3f);
            float locked = player.ForwardSpeed;
            player.SpeedLock = 0f;
            yield return null;
            Log($"speed lock: {locked:0.0} m/s while locked, {player.ForwardSpeed:0.0} m/s after release");
        }

        /// <summary>Each Mystery Parcel power-up on its own, then a real ? box pickup.</summary>
        private IEnumerator PowerUpTest()
        {
            var pu = player.GetComponent<PowerUpManager>();
            var carrier = player.GetComponent<DeliveryCarrier>();
            var director = spawner.GetComponent<DeliveryDirector>();
            if (pu == null) { Log("power-ups: FAIL no PowerUpManager"); yield break; }
            pu.ClearAll();
            while (player.CurrentLane != 0) { player.RequestLaneChange(-player.CurrentLane); yield return null; }

            // 1. Espresso Overdrive: straight down the middle of the Gauntlet (blocks + barriers).
            spawner.DebugForce(Chunk("Hard_Gauntlet"));
            spawner.Rebuild();
            yield return new WaitForSeconds(0.3f);
            float baseSpeed = player.ForwardSpeed, peak = 0f;
            int broken0 = pu.ObstaclesShattered;
            pu.Activate(PowerUpType.EspressoOverdrive);
            bool shot = false;
            for (float t = 0f; t < 4f && !player.IsCrashed; t += Time.deltaTime)
            {
                peak = Mathf.Max(peak, player.ForwardSpeed / Mathf.Max(0.01f, baseSpeed));
                if (!shot && pu.ObstaclesShattered > broken0) { yield return new WaitForSeconds(0.05f); Shot("powerup_espresso"); shot = true; }
                yield return null;
            }
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            spawner.Rebuild();
            yield return new WaitUntil(() => player.IsCrashed || !pu.IsActive(PowerUpType.EspressoOverdrive));
            yield return new WaitForSeconds(0.6f);   // Speed eases back to normal.
            Log($"espresso: crashed {player.IsCrashed}, shattered {pu.ObstaclesShattered - broken0} obstacles, speed x{peak:0.00} at peak, " +
                $"multiplier after {player.SpeedMultiplier:0.00}, active after {pu.IsActive(PowerUpType.EspressoOverdrive)}");
            if (player.IsCrashed) yield break;

            // 2. Bubble Wrap: a full-width wall pops it; a second wall (after the grace window) crashes.
            pu.Activate(PowerUpType.BubbleWrapShield);
            yield return new WaitForSeconds(0.3f);
            Shot("powerup_shield");
            float z = player.transform.position.z;
            var wall1 = OnTrack(SpawnBox(false, new Vector3(0f, 1.5f, z + 25f), new Vector3(9.6f, 3f, 0.6f)));
            var wall2 = OnTrack(SpawnBox(false, new Vector3(0f, 1.5f, z + 25f + 70f), new Vector3(9.6f, 3f, 0.6f)));
            float zStart = player.Distance;
            yield return new WaitUntil(() => player.IsCrashed || player.Distance > zStart + 30f);
            Log($"bubble wrap: wall 1 -> crashed {player.IsCrashed}, absorbed {pu.ShieldHitsAbsorbed}, shield still up {pu.IsActive(PowerUpType.BubbleWrapShield)}");
            float t0 = Time.time;
            yield return new WaitUntil(() => player.IsCrashed || Time.time - t0 > 6f);
            Log($"bubble wrap: wall 2 (no shield left) -> crashed {player.IsCrashed} ('{run.CrashReason}')");
            Destroy(wall1); Destroy(wall2);
            if (player.IsCrashed) { player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0); player.BeginRun(); }
            spawner.Rebuild();
            yield return new WaitForSeconds(1f);

            // 3. Magnet: hold the middle lane (packages are in the side lanes) for 160 m.
            if (director != null && carrier != null)
            {
                int got0 = carrier.packagesCollected, miss0 = carrier.missedDeliveries;
                float travelled = 0f, lastZ = player.transform.position.z;
                shot = false;
                while (travelled < 160f && !player.IsCrashed)
                {
                    if (!pu.IsActive(PowerUpType.PackageMagnet)) pu.Activate(PowerUpType.PackageMagnet);
                    float dz = player.transform.position.z - lastZ; if (dz > 0f) travelled += dz; lastZ = player.transform.position.z;
                    if (!shot && carrier.packagesCollected > got0) { Shot("powerup_magnet"); shot = true; }
                    yield return null;
                }
                Log($"magnet (middle lane only, 160 m): collected {carrier.packagesCollected - got0}, missed +{carrier.missedDeliveries - miss0}, lane {player.CurrentLane}");
                pu.ClearAll();
            }

            // 4. Drone lift over the Gauntlet's middle lane.
            spawner.DebugForce(Chunk("Hard_Gauntlet"));
            spawner.Rebuild();
            yield return new WaitForSeconds(0.2f);
            int broken1 = pu.ObstaclesShattered;
            int grabbed0 = carrier != null ? carrier.packagesCollected : 0, missedD0 = carrier != null ? carrier.missedDeliveries : 0;
            while (player.CurrentLane != 1) { player.RequestLaneChange(1); yield return null; }   // Packages + DUCK signs + blocks in this lane.
            pu.Activate(PowerUpType.ExpressDroneLift);
            float maxY = 0f;
            shot = false;
            for (float t = 0f; t < 3.4f && !player.IsCrashed; t += Time.deltaTime)
            {
                maxY = Mathf.Max(maxY, player.transform.position.y);
                if (!shot && t > 1.5f) { Shot("powerup_drone"); shot = true; }
                yield return null;
            }
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            spawner.Rebuild();
            yield return new WaitUntil(() => player.IsCrashed || (!pu.IsActive(PowerUpType.ExpressDroneLift) && player.IsGrounded));
            Log($"drone lift (right lane of the Gauntlet): max height {maxY:0.00} m, crashed {player.IsCrashed}, obstacles touched {pu.ObstaclesShattered - broken1}, " +
                $"tether grabbed {(carrier != null ? carrier.packagesCollected - grabbed0 : 0)} packages, missed +{(carrier != null ? carrier.missedDeliveries - missedD0 : 0)}, landed {player.IsGrounded}, lift after {player.LiftHeight:0.0}");
            if (player.IsCrashed) yield break;

            // 4b. Drone tether: hover down the right lane of open road (package spots at z 6/9/12 of every chunk).
            if (carrier != null)
            {
                yield return new WaitForSeconds(1.5f);   // Chunks ahead get their packages.
                int g0 = carrier.packagesCollected;
                pu.Activate(PowerUpType.ExpressDroneLift);
                yield return new WaitForSeconds(5.8f);
                Log($"drone tether (right lane, open road, 6 s hover): grabbed {carrier.packagesCollected - g0} packages from {player.transform.position.y:0.0} m up");
                yield return new WaitUntil(() => player.IsCrashed || (!pu.IsActive(PowerUpType.ExpressDroneLift) && player.IsGrounded));
            }

            // 5. Double Tips: chase packages (singles only) and compare tips per delivered package.
            if (director != null && carrier != null)
            {
                float chance0 = director.DoubleChance;
                director.DoubleChance = 0f;
                spawner.Rebuild();
                yield return null;
                int tips0 = carrier.deliveredTips, dels0 = carrier.deliveriesMade;
                float travelled = 0f, lastZ = player.transform.position.z;
                while (travelled < 200f && !player.IsCrashed)
                {
                    if (!pu.IsActive(PowerUpType.DoubleTipMultiplier)) pu.Activate(PowerUpType.DoubleTipMultiplier);
                    int want = director.TargetLane ?? player.CurrentLane;
                    if (want != player.CurrentLane) player.RequestLaneChange(want - player.CurrentLane);
                    float dz = player.transform.position.z - lastZ; if (dz > 0f) travelled += dz; lastZ = player.transform.position.z;
                    yield return null;
                }
                yield return new WaitForSeconds(0.6f);
                int dels = carrier.deliveriesMade - dels0, tips = carrier.deliveredTips - tips0;
                pu.ClearAll();
                Log($"double tips: {dels} deliveries -> {tips} tips ({(dels > 0 ? (float)tips / dels : 0f):0.0} per delivery), tip multiplier after clear {carrier.TipMultiplier}");
                director.DoubleChance = chance0;
            }

            // 6. A real ? box: switch one on ahead, steer into it.
            MysteryParcel parcel = null;
            foreach (var seg in spawner.ActiveSegments)
            {
                if (seg.StartZ < player.transform.position.z + 25f) continue;
                foreach (var slot in seg.MysterySlots)
                {
                    if (slot == null) continue;
                    slot.gameObject.SetActive(true);
                    parcel = slot.GetComponentInChildren<MysteryParcel>(true);
                    break;
                }
                if (parcel != null) break;
            }
            if (parcel == null) { Log("mystery parcel: FAIL no ? spot ahead"); yield break; }
            int lane = Mathf.RoundToInt(parcel.transform.position.x / player.LaneWidth);
            while (player.CurrentLane != lane) { player.RequestLaneChange(lane - player.CurrentLane); yield return null; }
            shot = false;
            t0 = Time.time;
            while (!parcel.IsCollected && parcel.transform.position.z > player.transform.position.z - 2f && Time.time - t0 < 8f && !player.IsCrashed)
            {
                if (!shot && parcel.transform.position.z - player.transform.position.z < 14f) { Shot("mystery_parcel"); shot = true; }
                yield return null;
            }
            yield return null;
            Log($"mystery parcel: collected {parcel.IsCollected}, gave {(parcel.IsCollected ? PowerUpManager.DisplayName(parcel.LastGiven) : "-")}, HUD '{pu.Summary.Replace('\n', '|')}'");
            yield return new WaitForSeconds(0.3f);
            Shot("mystery_hud");
            yield return null;   // The capture happens at the end of the frame: clear after it.
            pu.ClearAll();
            Log($"power-ups cleared: any active {pu.AnyActive}, speed x{player.SpeedMultiplier:0.00}, lift {player.LiftHeight:0.0}, tips x{(carrier != null ? carrier.TipMultiplier : 1)}");
            while (player.CurrentLane != 0) { player.RequestLaneChange(-player.CurrentLane); yield return null; }
        }

        private IEnumerator RampTest()
        {
            spawner.DebugForce(Chunk("Medium_Overpass"));
            spawner.Rebuild();
            player.RequestLaneChange(-1);   // The overpass has a block in the middle lane.
            float maxY = 0f, z0 = player.transform.position.z, t0 = Time.time;
            bool shot = false;
            while (player.transform.position.z < z0 + 240f && Time.time - t0 < 30f && !player.IsCrashed)
            {
                maxY = Mathf.Max(maxY, player.transform.position.y);
                if (!shot && player.transform.position.y > 1.9f) { Shot("ramp_platform"); shot = true; }
                yield return null;
            }
            Log($"ramp: max height {maxY:0.00} m over the Medium_Overpass chunks (platform is 2.0), crashed {player.IsCrashed} ('{run.CrashReason}')");
            spawner.DebugForce(Chunk("Easy_OpenRoad"));
            player.RequestLaneChange(+1);
            if (player.IsCrashed) player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0);
            spawner.Rebuild();
            yield return new WaitForSeconds(1f);
        }

        private IEnumerator SideHitTest()
        {
            yield return new WaitUntil(() => player.IsGrounded);
            float z = player.transform.position.z;
            var block = SpawnBox(false, new Vector3(player.LaneX(1), player.transform.position.y + 1.5f, z + 25f), new Vector3(2.6f, 3f, 30f));
            yield return new WaitUntil(() => player.IsCrashed || player.transform.position.z > z + 16f);
            player.RequestLaneChange(+1);
            yield return new WaitUntil(() => player.IsCrashed);
            yield return new WaitForSeconds(0.25f);
            var vb0 = GameObject.Find("VisualRoot")?.GetComponent<Rigidbody>();
            if (vb0 != null) Log($"  wipeout body 0.25 s after crash: speed {vb0.linearVelocity.magnitude:0.0} m/s, height {vb0.position.y:0.00} m");
            yield return new WaitForSeconds(0.35f);
            Log($"side hit: crashed {player.IsCrashed}, reason '{run.CrashReason}'");
            Shot("side_hit_wipeout");
            yield return new WaitForSeconds(0.3f);
            Destroy(block);
            player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z + 2f), 0);
            player.BeginRun();
            yield return new WaitForSeconds(0.5f);
        }

        private IEnumerator CrashTest()
        {
            run.ApplyTheme(1);   // No punch on ice.
            var wall = SpawnBox(true, new Vector3(0f, 2.5f, player.transform.position.z + 30f), new Vector3(9.6f, 5f, 0.5f));
            yield return new WaitUntil(() => player.IsCrashed || wall.transform.position.z < player.transform.position.z - 2f);
            player.RequestPunch();
            yield return new WaitForSeconds(0.5f);
            Log($"head-on crash (ice, punch disabled): crashed {player.IsCrashed}, state {player.State}, reason '{run.CrashReason}'");
            yield return new WaitForSeconds(0.4f);
            var visual = GameObject.Find("VisualRoot");   // Detached from the player on a crash.
            var body = visual != null ? visual.GetComponent<Rigidbody>() : null;
            Shot("crash_wipeout");
            Log($"wipeout body flung: {(body == null ? "no body" : $"{Vector3.Distance(body.position, player.transform.position):0.0} m from the player")}");
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>Parent a test object to the chunk under it, so the floating-origin shift moves it with the track.</summary>
        private GameObject OnTrack(GameObject go)
        {
            float z = go.transform.position.z;
            foreach (var seg in spawner.ActiveSegments)
                if (z >= seg.StartZ && z < seg.EndZ) { go.transform.SetParent(seg.transform, true); break; }
            return go;
        }

        private GameObject SpawnBox(bool breakable, Vector3 pos, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = breakable ? "TestWall" : "TestBlock";
            go.layer = LayerMask.NameToLayer("Obstacle");
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = testMaterial;   // The default material renders magenta in URP builds.
            if (breakable) go.AddComponent<BreakableBarrier>(); else go.AddComponent<Obstacle>();
            return go;
        }

        private void Finish()
        {
            Log($"SPEED at end {player.ForwardSpeed:0.0} m/s, distance {player.Distance:0} m");
            File.WriteAllLines(Path.Combine(folder, "autotest.txt"), log);
            StartCoroutine(QuitSoon());
        }

        private IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(720f);
            Log("FAIL watchdog: test took over 300 s");
            Finish();
        }

        private IEnumerator QuitSoon()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }
    }
}
