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
                    var go = new GameObject("DevAutotest");
                    go.AddComponent<DevAutotest>().folder = args[i + 1];
                    DontDestroyOnLoad(go);
                }
        }

        private void Log(string s) { log.Add(s); Debug.Log("[Autotest] " + s); }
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
            yield return ChoiceTunnelTest();
            yield return SpeedLockTest();
            run.ApplyTheme(0);
            yield return RampTest();
            yield return SideHitTest();
            yield return CrashTest();
            Finish();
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
            yield return new WaitForSecondsRealtime(300f);
            Log("FAIL watchdog: test took over 300 s");
            Finish();
        }

        private IEnumerator QuitSoon()
        {
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }
    }
}
