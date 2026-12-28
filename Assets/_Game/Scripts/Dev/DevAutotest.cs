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
    /// Headless-ish smoke test. Only runs when a build is launched with  -ddtest &lt;folder&gt;.
    /// A bot drives the PlayerController through every theme, measures jump apex/airtime,
    /// lane-change overshoot, slide, fast-fall, ramp climbing, punch and crash, writes
    /// autotest.txt + screenshots into the folder, then quits.
    /// </summary>
    public class DevAutotest : MonoBehaviour
    {
        private string folder;
        private readonly List<string> log = new List<string>();
        private GreyboxRunTester tester;
        private PlayerController player;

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

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            StartCoroutine(Watchdog());
            yield return null;
            tester = FindAnyObjectByType<GreyboxRunTester>();
            if (tester == null) { Log("FAIL no GreyboxRunTester"); Finish(); yield break; }
            player = tester.Player;
            tester.ObstaclesRoot.gameObject.SetActive(false);   // Movement tests on an empty road.

            yield return new WaitForSeconds(1f);
            Shot("01_start");
            Log($"start pos {player.transform.position} grounded {player.IsGrounded} speed {tester.RunSpeed.CurrentSpeed:0.0}");

            for (int i = 0; i < tester.Themes.Length; i++)
            {
                tester.ApplyTheme(i);
                Log($"--- theme {i}: {tester.Themes[i].FullName}");
                yield return new WaitForSeconds(0.4f);
                yield return JumpTest($"jump_theme{i}");
                yield return LaneTest();
                yield return SlideTest(i);
                yield return FastFallTest();
                if (player.Modifiers.Has(ThemeAbility.Punch)) yield return PunchTest();
                if (player.IsCrashed) yield break;   // PunchTest already called Finish().
            }

            tester.ApplyTheme(0);
            yield return RampTest();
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
            bool canPunch = player.Modifiers.Has(ThemeAbility.Punch);
            var barrier = SpawnWall(true, player.transform.position.z + 30f);
            yield return new WaitUntil(() => player.IsCrashed || barrier.transform.position.z - player.transform.position.z < 3.5f);
            player.RequestPunch();
            yield return new WaitForSeconds(0.6f);
            Log($"punch (ability {(canPunch ? "ON" : "off")}): barrier broken {barrier.GetComponent<BreakableBarrier>().IsBroken}, crashed {player.IsCrashed}");
            if (player.IsCrashed) { Finish(); yield break; }
            Destroy(barrier);
        }

        private IEnumerator RampTest()
        {
            float maxY = 0f, t0 = Time.time;
            Log($"ramp test from z {player.transform.position.z:0}");
            while (player.transform.position.z < 400f && Time.time - t0 < 40f)
            {
                if (player.transform.position.z > 300f) maxY = Mathf.Max(maxY, player.transform.position.y);
                if (player.transform.position.z > 340f && player.transform.position.z < 341f) Shot("ramp_plateau");
                yield return null;
            }
            Log($"ramp: max height on z 300-400 = {maxY:0.00} m (plateau is 2.5), crashed {player.IsCrashed}, z {player.transform.position.z:0}");
        }

        private IEnumerator CrashTest()
        {
            tester.ApplyTheme(1);   // No punch on ice.
            var wall = SpawnWall(true, player.transform.position.z + 30f);
            yield return new WaitUntil(() => player.IsCrashed || wall.transform.position.z < player.transform.position.z - 2f);
            player.RequestPunch();
            yield return new WaitForSeconds(0.5f);
            Log($"crash test (ice, punch disabled): crashed {player.IsCrashed}, reason '{tester.CrashReason}'");
            yield return new WaitForSeconds(0.3f);
            Shot("crash");
            yield return new WaitForSeconds(0.3f);
        }

        private GameObject SpawnWall(bool breakable, float z)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "TestWall";
            go.layer = LayerMask.NameToLayer("Obstacle");
            go.transform.position = new Vector3(0f, player.transform.position.y + 2.5f, z);
            go.transform.localScale = new Vector3(8f, 5f, 0.5f);
            if (tester.AllObstacles.Length > 0)   // Reuse a track material (the default one renders magenta in URP builds).
                go.GetComponent<Renderer>().sharedMaterial = tester.AllObstacles[0].GetComponent<Renderer>().sharedMaterial;
            if (breakable) go.AddComponent<BreakableBarrier>(); else go.AddComponent<Obstacle>();
            return go;
        }

        private void Finish()
        {
            Log($"SPEED at end {tester.RunSpeed.CurrentSpeed:0.0} m/s after {tester.RunSpeed.Elapsed:0.0} s");
            File.WriteAllLines(Path.Combine(folder, "autotest.txt"), log);
            StartCoroutine(QuitSoon());
        }

        private IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(110f);
            Log("FAIL watchdog: test took over 110 s");
            Finish();
        }

        private IEnumerator QuitSoon()
        {
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }
    }
}
