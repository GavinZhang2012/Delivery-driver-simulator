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
    /// The spawner cycles through EVERY chunk prefab; a simple bot plays them on every map, at start
    /// speed and at the speed cap, using only the normal Request...() inputs, then writes
    /// playthrough.txt. A crash means that chunk is impossible on that map (or the bot is too dumb:
    /// check the trace).
    /// </summary>
    public class DevPlaythrough : MonoBehaviour
    {
        private enum Kind { Low, High, Block, Breakable, Kicker }

        private struct Info { public Bounds b; public Kind kind; public int lane; public float closing; }   // lane AllLanes = full width; closing = its speed toward us

        private const int AllLanes = 99;

        private string folder;
        private readonly List<string> log = new List<string>();
        private readonly Queue<string> trace = new Queue<string>();
        private readonly List<Info> ahead = new List<Info>();
        private DevRunManager run;
        private PlayerController player;
        private SegmentSpawner spawner;
        private bool driving;
        private int lanePlan = int.MinValue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-ddplay")
                {
                    UpgradeManager.ResetAll();   // Bot prefix only: the player's real upgrades are untouched.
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
            run = FindAnyObjectByType<DevRunManager>();
            player = run.Player;
            spawner = run.Spawner;
            // No ? boxes: an Espresso or Drone (invincible) could carry the bot through an impossible chunk.
            var parcels = spawner.GetComponent<MysteryParcelDirector>();
            if (parcels != null) parcels.ChancePerChunk = 0f;
            spawner.DebugCycleAll();

            int chunks = spawner.SegmentPrefabs.Count;
            Log($"cycling {chunks} chunk prefabs per run");
            int fails = 0;
            for (int t = 0; t < run.Themes.Length; t++)
            {
                yield return Run(t, false, ok => fails += ok ? 0 : 1);
                yield return Run(t, true, ok => fails += ok ? 0 : 1);
            }
            Log(fails == 0 ? "RESULT: PASS, every chunk passable on every map at both speeds" : $"RESULT: {fails} run(s) crashed");
            File.WriteAllLines(Path.Combine(folder, "playthrough.txt"), log);
            yield return new WaitForSeconds(0.3f);
            Application.Quit();
        }

        private IEnumerator Run(int theme, bool topSpeed, System.Action<bool> done)
        {
            run.ApplyTheme(theme);
            player.Respawn(new Vector3(0f, 0.05f, player.transform.position.z), 0);
            player.BeginRun();
            player.SetRunTime(topSpeed ? player.SpeedRampDuration : 0f);
            if (run.Ramp != null) { if (topSpeed) run.Ramp.SkipToMax(); else run.Ramp.ResetRamp(); }   // Cap speed + tightest reaction time.
            spawner.DebugCycleAll();
            spawner.Rebuild();
            lanePlan = int.MinValue;
            trace.Clear();

            float startDistance = player.Distance;
            float goal = (3 + spawner.SegmentPrefabs.Count) * 40f;   // Start chunks + one of every chunk.
            float t0 = Time.time;
            driving = true;
            float nextBeat = Time.time;
            while (!player.IsCrashed && player.Distance - startDistance < goal && Time.time - t0 < 240f)
            {
                if (Time.time >= nextBeat)
                {
                    nextBeat = Time.time + 3f;
                    var cur = spawner.CurrentSegment;
                    Debug.Log($"[Playthrough] beat z {player.transform.position.z:0.0} dist {player.Distance - startDistance:0} chunk {(cur != null ? cur.name : "-")} state {player.State}");
                }
                yield return null;
            }
            driving = false;

            bool ok = !player.IsCrashed && player.Distance - startDistance >= goal;
            var seg = spawner.CurrentSegment;
            Log($"{run.Themes[theme].displayName,-20} @ {player.ForwardSpeed:0.0} m/s: " +
                (ok ? $"PASS ({goal:0} m)" : player.IsCrashed ? $"CRASH in {(seg != null ? seg.name : "?")} lane {player.CurrentLane} ('{run.CrashReason}')" : "TIMEOUT"));
            if (!ok)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"fail_map{theme}_{(topSpeed ? "fast" : "slow")}.png"));
                foreach (var line in trace) Log("    " + line);
                yield return new WaitForSeconds(0.3f);
            }
            yield return new WaitForSeconds(0.2f);
            done(ok);
        }

        // ------------------------------------------------------------- the bot
        private MapAbilities gear;

        private void Update()
        {
            if (!driving || player.IsCrashed) return;
            if (gear == null) gear = player.GetComponent<MapAbilities>();
            float speed = Mathf.Max(1f, player.ForwardSpeed);
            // Press E when a kicker's lip is coming up inside the gear's window (snowboard 3 s, rocket 1 s).
            if (gear != null && gear.GearReady && KickerLipAhead(player.transform.position.z, speed * 0.8f)) gear.SetGear(true);
            float front = player.transform.position.z + 0.4f;
            float look = Mathf.Max(60f, speed * 2.5f);   // Far enough to line up with a kicker before its ramp starts.
            float groundY = player.LastGroundY;

            ahead.Clear();
            foreach (var seg in spawner.ActiveSegments)
            {
                if (seg.EndZ < front - 5f || seg.StartZ > front + look) continue;
                foreach (var o in seg.Obstacles)
                {
                    if (!o.isActiveAndEnabled) continue;
                    var col = o.GetComponent<Collider>();
                    if (!col.enabled) continue;
                    // Oncoming (dodge) and crossers: avoid / meet their whole path. Hop cars, rollers and flyers coming
                    // at us: jump onto / over or slide under them where they are, allowing for how fast they close in.
                    var mv = o as MovingHazard;
                    bool tracked = mv != null && mv.Pass != MovingHazard.PassBy.Dodge && !mv.Crossing;
                    Bounds b = mv != null && !tracked ? mv.SweepBounds : col.bounds;
                    if (b.max.z < front - 0.8f || b.min.z - front > look) continue;
                    ahead.Add(new Info { b = b, kind = Classify(o, b, groundY), lane = LaneOf(b), closing = tracked && mv.IsDriving ? mv.DriveSpeed : 0f });
                }
            }

            // Threat = the nearest obstacle still AHEAD in our lane (things alongside only block lane changes).
            Info? threat = null;
            foreach (var i in ahead)
                if ((i.lane == player.CurrentLane || i.lane == AllLanes) && i.b.min.z > front - 0.3f && (threat == null || i.b.min.z < threat.Value.b.min.z))
                    threat = i;

            // Finish a planned lane switch one step at a time, only when the next lane is clear alongside.
            if (lanePlan != int.MinValue && lanePlan != player.CurrentLane)
            {
                int step = player.CurrentLane + System.Math.Sign(lanePlan - player.CurrentLane);
                if (LaneClearAlongside(step, speed)) player.RequestLaneChange(step - player.CurrentLane);
                else if (!player.IsGrounded && player.VerticalVelocity > -5f && NothingBelow() && !KickerObstacleNear(speed)) player.RequestSlide();   // Fast-fall so we can switch sooner.
                Trace(threat, "switching");
                return;
            }
            lanePlan = int.MinValue;
            if (threat == null) return;

            Info th = threat.Value;
            float dist = th.b.min.z - front;
            Trace(threat, "");

            switch (th.kind)
            {
                case Kind.Block:
                    if (dist > speed * 0.7f + 3f) break;   // Too far to care yet.
                    int free = FreeLane(th.b.min.z);
                    if (free != int.MinValue) lanePlan = free;
                    else if (player.IsGrounded && dist < speed * 0.2f + 0.6f) player.RequestJump();   // Climb onto it (low enough on Zero-G).
                    break;
                case Kind.Low:
                    if (player.IsGrounded && dist < (speed + th.closing) * 0.2f + 0.6f) player.RequestJump();   // Hop cars close in faster.
                    break;
                case Kind.High:
                    if (!player.IsGrounded && dist < (speed + th.closing) * 0.45f + 1f) player.RequestSlide();        // fast-fall under it
                    else if (player.IsGrounded && !player.IsSliding && dist < (speed + th.closing) * 0.25f + 1f) player.RequestSlide();   // Flyers close in faster.
                    break;
                case Kind.Breakable:
                    if (dist < 3f) player.RequestPunch();
                    break;
                case Kind.Kicker:
                    // Only a kicker gets you over / onto it: line up with one and ride it (the map gear launches us).
                    if (!player.IsGrounded) break;
                    int kl = KickerLane(th.b, front);
                    if (kl != int.MinValue) { if (kl != player.CurrentLane) lanePlan = kl; break; }
                    if (dist > speed * 0.7f + 3f) break;   // No kicker reachable: dodge it like a block.
                    int fl = FreeLaneAround(th);
                    if (fl != int.MinValue) lanePlan = fl;
                    break;
            }
        }

        /// <summary>A kicker lip within `within` metres ahead.</summary>
        private bool KickerLipAhead(float z, float within)
        {
            foreach (var seg in spawner.ActiveSegments)
            {
                if (seg.EndZ < z || seg.StartZ > z + within + 10f) continue;
                foreach (var k in seg.GetComponentsInChildren<SnowboardRamp>())
                    if (k.LipZ > z && k.LipZ - z <= within) return true;
            }
            return false;
        }

        /// <summary>Nearest lane with a kicker still ahead (or under us) that launches over / onto this obstacle.</summary>
        private int KickerLane(Bounds target, float front)
        {
            var ab = player.GetComponent<MapAbilities>();
            if (ab == null || !ab.MapLaunches) return int.MinValue;
            int best = int.MinValue;
            foreach (var seg in spawner.ActiveSegments)
                foreach (var k in seg.GetComponentsInChildren<SnowboardRamp>())
                {
                    float lip = k.LipZ;
                    if (lip < front - 1f || lip > target.min.z || lip < target.min.z - 20f) continue;
                    for (int lane = -1; lane <= 1; lane++)
                    {
                        float cx = lane * player.LaneWidth;
                        if (k.MinX > cx || k.MaxX < cx || target.max.x <= cx - 0.9f || target.min.x >= cx + 0.9f) continue;
                        if (best == int.MinValue || Mathf.Abs(lane - player.CurrentLane) < Mathf.Abs(best - player.CurrentLane)) best = lane;
                    }
                }
            return best;
        }

        /// <summary>Flying toward / over a kicker wall or roof: never fast-fall into it.</summary>
        private bool KickerObstacleNear(float speed)
        {
            float z = player.transform.position.z;
            foreach (var i in ahead)
                if (i.kind == Kind.Kicker && i.b.max.z > z - 1f && i.b.min.z < z + speed * 1.2f) return true;
            return false;
        }

        /// <summary>A lane the obstacle doesn't cover (roofs only cover one lane).</summary>
        private int FreeLaneAround(Info th)
        {
            int best = int.MinValue;
            for (int lane = -1; lane <= 1; lane++)
            {
                float cx = lane * player.LaneWidth;
                if (th.b.max.x > cx - 0.9f && th.b.min.x < cx + 0.9f) continue;
                if (best == int.MinValue || Mathf.Abs(lane - player.CurrentLane) < Mathf.Abs(best - player.CurrentLane)) best = lane;
            }
            return best;
        }

        private static Kind Classify(Obstacle o, Bounds b, float groundY)
        {
            if (o is BreakableBarrier) return Kind.Breakable;
            if (o is KickerObstacle) return Kind.Kicker;
            if (b.min.y - groundY > 0.9f) return Kind.High;
            if (b.max.y - groundY < 1.2f) return Kind.Low;
            return Kind.Block;
        }

        private int LaneOf(Bounds b)
        {
            if (b.size.x > player.LaneWidth * 1.5f) return AllLanes;
            return Mathf.Clamp(Mathf.RoundToInt(b.center.x / player.LaneWidth), -1, 1);
        }

        /// <summary>Nearest lane with no Block overlapping this row (or the 3 m before it).</summary>
        private int FreeLane(float rowZ)
        {
            int best = int.MinValue;
            for (int lane = -1; lane <= 1; lane++)
            {
                bool blocked = false;
                foreach (var i in ahead)
                    if (i.kind == Kind.Block && (i.lane == lane || i.lane == AllLanes) && i.b.min.z < rowZ + 3f && i.b.max.z > rowZ - 3f) blocked = true;
                if (!blocked && (best == int.MinValue || Mathf.Abs(lane - player.CurrentLane) < Mathf.Abs(best - player.CurrentLane))) best = lane;
            }
            return best;
        }

        /// <summary>Is anything in this lane beside us, or about to be, while the switch happens?</summary>
        private bool LaneClearAlongside(int lane, float speed)
        {
            float z = player.transform.position.z;
            float from = z - 0.8f, to = z + speed * 0.3f + 1.2f;   // ~0.3 s of travel while crossing.
            foreach (var i in ahead)
            {
                if (i.lane != lane && i.lane != AllLanes) continue;
                if (i.kind == Kind.High && player.IsSliding) continue;
                if (i.b.min.z < to && i.b.max.z > from) return false;
            }
            return true;
        }

        /// <summary>Fully past what we just jumped? (Fast-falling onto its back edge is a crash.)</summary>
        private bool NothingBelow()
        {
            float z = player.transform.position.z;
            foreach (var i in ahead)
                if ((i.lane == player.CurrentLane || i.lane == AllLanes) && i.b.max.z > z - 0.6f && i.b.min.z < z + 0.6f) return false;
            return true;
        }

        private void Trace(Info? th, string note)
        {
            var p = player.transform.position;
            string t = th == null ? "none" : $"{th.Value.kind}@{th.Value.b.min.z:0.0} dist {th.Value.b.min.z - p.z - 0.4f:0.00}";
            trace.Enqueue($"z {p.z:0.00} y {p.y:0.00} x {p.x:0.00} {player.State} lane {player.CurrentLane} plan {(lanePlan == int.MinValue ? "-" : lanePlan.ToString())} threat {t} {note}");
            while (trace.Count > 20) trace.Dequeue();
        }

        private IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(1200f);
            Log("FAIL watchdog: over 1200 s");
            File.WriteAllLines(Path.Combine(folder, "playthrough.txt"), log);
            Application.Quit();
        }
    }
}
