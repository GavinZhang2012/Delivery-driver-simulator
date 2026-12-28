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
    /// Passability test. Only runs when a build is launched with  -ddplay &lt;folder&gt;.
    /// A simple bot "plays" both obstacle sections on every map (section A at start speed,
    /// section B at the speed cap) using only the normal Request...() inputs, then writes
    /// playthrough.txt. A crash means that spot is impossible (or the bot is too dumb: check the reason).
    /// </summary>
    public class DevPlaythrough : MonoBehaviour
    {
        private enum Kind { Low, High, Block, Breakable }

        private struct Info { public Obstacle o; public Bounds b; public Kind kind; public int lane; }   // lane -1 = all lanes

        private string folder;
        private readonly List<string> log = new List<string>();
        private GreyboxRunTester tester;
        private PlayerController player;
        private bool driving;
        private int lanePlan = -1;
        private readonly Queue<string> trace = new Queue<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-ddplay")
                {
                    var go = new GameObject("DevPlaythrough");
                    go.AddComponent<DevPlaythrough>().folder = args[i + 1];
                    DontDestroyOnLoad(go);
                }
        }

        private void Log(string s) { log.Add(s); Debug.Log("[Playthrough] " + s); }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            StartCoroutine(Watchdog());
            yield return null;
            tester = FindAnyObjectByType<GreyboxRunTester>();
            player = tester.Player;

            int fails = 0;
            for (int t = 0; t < tester.Themes.Length; t++)
            {
                yield return Run(t, 60f, 292f, false, r => fails += r ? 0 : 1);
                yield return Run(t, 620f, 1160f, true, r => fails += r ? 0 : 1);
            }
            Log(fails == 0 ? "RESULT: PASS, every map got through both sections" : $"RESULT: {fails} run(s) crashed");
            File.WriteAllLines(Path.Combine(folder, "playthrough.txt"), log);
            yield return new WaitForSeconds(0.3f);
            Application.Quit();
        }

        private IEnumerator Run(int theme, float fromZ, float toZ, bool topSpeed, System.Action<bool> done)
        {
            tester.ApplyTheme(theme);
            player.Respawn(new Vector3(0f, 0.05f, fromZ), 1);
            tester.ResetTrack();
            tester.RunSpeed.Begin();
            tester.RunSpeed.SetElapsed(topSpeed ? tester.RunSpeed.RampDuration : 0f);
            lanePlan = -1;

            int gated = 0, active = 0;
            foreach (var o in tester.AllObstacles)
                if (o.RequiredAbility != ThemeAbility.None) { gated++; if (o.gameObject.activeInHierarchy) active++; }

            float t0 = Time.time;
            driving = true;
            while (!player.IsCrashed && player.transform.position.z < toZ && Time.time - t0 < 60f) yield return null;
            driving = false;

            bool ok = !player.IsCrashed && player.transform.position.z >= toZ;
            string name = tester.Themes[theme].displayName;
            Log($"{name,-20} z {fromZ:0}-{toZ:0} @ {tester.RunSpeed.CurrentSpeed:0.0} m/s: " +
                (ok ? "PASS" : player.IsCrashed ? $"CRASH at z {player.transform.position.z:0.0} lane {player.CurrentLane} ('{tester.CrashReason}')" : "TIMEOUT") +
                $"   [punch walls active {active}/{gated}]");
            if (!ok)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"fail_{theme}_{fromZ:0}.png"));
                foreach (var line in trace) Log("    " + line);
            }
            yield return new WaitForSeconds(0.2f);
            done(ok);
        }

        // ------------------------------------------------------------- the bot
        private void Update()
        {
            if (!driving || player.IsCrashed) return;
            float speed = Mathf.Max(1f, player.ForwardSpeed);
            float front = player.transform.position.z + 0.4f;
            float look = Mathf.Max(25f, speed * 1.6f);

            var ahead = new List<Info>();
            foreach (var o in tester.AllObstacles)
            {
                if (!o.isActiveAndEnabled) continue;
                var col = o.GetComponent<Collider>();
                if (!col.enabled) continue;
                Bounds b = col.bounds;
                if (b.max.z < front - 0.8f || b.min.z - front > look) continue;
                ahead.Add(new Info { o = o, b = b, kind = Classify(o, b), lane = LaneOf(b) });
            }

            Info? threat = null;
            foreach (var i in ahead)
                if ((i.lane == player.CurrentLane || i.lane == -1) && i.b.max.z > front - 0.8f && (threat == null || i.b.min.z < threat.Value.b.min.z))
                    threat = i;

            if (lanePlan >= 0 && lanePlan != player.CurrentLane) { player.RequestLaneChange(lanePlan - player.CurrentLane); return; }
            lanePlan = -1;
            if (threat == null) return;

            Info th = threat.Value;
            float dist = th.b.min.z - front;
            trace.Enqueue($"z {player.transform.position.z:0.00} y {player.transform.position.y:0.00} {player.State} grounded {player.IsGrounded} threat {th.kind}@{th.b.min.z:0.0} dist {dist:0.00}");
            while (trace.Count > 25) trace.Dequeue();
            switch (th.kind)
            {
                case Kind.Block:
                    if (dist > speed * 0.7f + 3f) break;   // Too far to care yet (stops lane ping-pong).
                    lanePlan = FreeLane(ahead, th.b.min.z);
                    if (lanePlan >= 0) player.RequestLaneChange(lanePlan - player.CurrentLane);
                    break;
                case Kind.Low:
                    if (player.IsGrounded && dist < speed * 0.2f + 0.6f) player.RequestJump();
                    break;
                case Kind.High:
                    if (!player.IsGrounded && dist < speed * 0.45f + 1f) player.RequestSlide();        // fast-fall under it
                    else if (player.IsGrounded && !player.IsSliding && dist < speed * 0.25f + 1f) player.RequestSlide();
                    break;
                case Kind.Breakable:
                    if (dist < 3f) player.RequestPunch();
                    break;
            }
        }

        private Kind Classify(Obstacle o, Bounds b)
        {
            if (o is BreakableBarrier) return Kind.Breakable;
            if (b.min.y > 0.9f) return Kind.High;
            if (b.max.y < 1.2f) return Kind.Low;
            return Kind.Block;
        }

        private int LaneOf(Bounds b)
        {
            if (b.size.x > player.LaneWidth * 1.5f) return -1;
            return Mathf.Clamp(Mathf.RoundToInt(b.center.x / player.LaneWidth) + 1, 0, 2);
        }

        private int FreeLane(List<Info> ahead, float rowZ)
        {
            int best = -1;
            for (int lane = 0; lane < 3; lane++)
            {
                bool blocked = false;
                foreach (var i in ahead)
                    if (i.kind == Kind.Block && (i.lane == lane || i.lane == -1) && i.b.min.z < rowZ + 3f && i.b.max.z > rowZ - 3f) blocked = true;
                if (!blocked && (best < 0 || Mathf.Abs(lane - player.CurrentLane) < Mathf.Abs(best - player.CurrentLane))) best = lane;
            }
            return best;
        }

        private IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(300f);
            Log("FAIL watchdog: over 300 s");
            File.WriteAllLines(Path.Combine(folder, "playthrough.txt"), log);
            Application.Quit();
        }
    }
}
