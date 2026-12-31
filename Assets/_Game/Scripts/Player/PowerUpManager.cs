using System;
using System.Collections.Generic;
using System.Text;
using DeliveryDriver.Core;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Player
{
    /// <summary>
    /// Runs the Priority Mystery Parcel power-ups. Sits next to the PlayerController.
    /// Each effect has its own timer; picking the same one again refreshes it, and different ones
    /// stack. When a timer runs out (or the run crashes) exactly what it changed is put back:
    ///
    ///   Espresso Overdrive   PlayerController.SpeedMultiplier (eased), invincible, shatters obstacles ahead; the
    ///                        courier disappears and becomes a car (espressoVisual) until it runs out
    ///   Bubble Wrap Shield   absorbs one hazard hit (the obstacle bursts), then pops; a shield on his back
    ///   Package Magnet       pulls packages in all 3 lanes ahead to the driver
    ///   Express Drone Lift   PlayerController.LiftHeight: hovers over ground obstacles hanging from a drone
    ///                        (PlayerAnimator's Hang pose; the jump clip as he drops); its tether grabs packages
    ///   Double Tip           DeliveryCarrier.TipMultiplier = 2 on every delivery that lands
    ///
    /// It only touches the player through those neutral hooks plus HitInterceptor, so movement and
    /// delivery maths are unchanged when nothing is active. After a protective effect ends there's a
    /// short grace window (still invincible) so you never die the instant it wears off.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PowerUpManager : MonoBehaviour
    {
        public const int Count = 5;

        [Header("Espresso Overdrive")]
        [SerializeField, Min(0.5f)] private float espressoDuration = 7f;
        [SerializeField, Min(1f)] private float espressoSpeedMultiplier = 1.4f;
        [Tooltip("Seconds to ease into / out of the boost.")]
        [SerializeField, Min(0.01f)] private float speedEaseTime = 0.4f;

        [Header("Bubble Wrap Shield")]
        [Tooltip("0 = lasts until it pops.")]
        [SerializeField, Min(0f)] private float shieldDuration = 0f;

        [Header("Package Magnet")]
        [SerializeField, Min(0.5f)] private float magnetDuration = 8f;
        [Tooltip("How far ahead packages get pulled in (all 3 lanes).")]
        [SerializeField, Min(2f)] private float magnetRange = 16f;
        [Tooltip("Pull speed on top of the driver's own speed.")]
        [SerializeField, Min(1f)] private float magnetPullSpeed = 24f;

        [Header("Express Drone Lift")]
        [SerializeField, Min(0.5f)] private float droneDuration = 6f;
        [Tooltip("Hover height above the road. Clears blocks (3 m), DUCK signs (4 m) and the punch wall (5 m).")]
        [SerializeField, Min(1f)] private float droneHeight = 5.4f;
        [Tooltip("The drone's tether grabs packages in your lane while you hover, so flying never costs you a delivery.")]
        [SerializeField] private bool droneGrabsPackages = true;
        [SerializeField, Min(1f)] private float droneGrabRange = 8f;

        [Header("Double Tip Multiplier")]
        [SerializeField, Min(0.5f)] private float doubleTipDuration = 12f;
        [SerializeField, Min(1)] private int tipMultiplier = 2;

        [Header("Safety")]
        [Tooltip("Still invincible this long after Espresso / Drone end or the shield pops.")]
        [SerializeField, Min(0f)] private float graceTime = 1.2f;

        [Header("Physics")]
        [SerializeField] private LayerMask obstacleMask = 0;
        [SerializeField] private LayerMask pickupMask = 0;

        [Header("Visuals (shown while active, optional)")]
        [SerializeField] private GameObject espressoVisual;
        [SerializeField] private GameObject shieldVisual;
        [SerializeField] private GameObject magnetVisual;
        [SerializeField] private GameObject droneVisual;
        [SerializeField] private GameObject doubleTipVisual;

        [Header("Shatter Debris (pooled)")]
        [SerializeField, Min(0)] private int debrisPoolSize = 24;
        [SerializeField, Min(1)] private int debrisPerBreak = 6;
        [SerializeField, Min(0.1f)] private float debrisLife = 0.8f;

        public event Action<PowerUpType> PowerUpStarted;
        public event Action<PowerUpType> PowerUpEnded;
        public event Action ShieldPopped;
        public event Action<Obstacle> ObstacleShattered;

        private PlayerController player;
        private DeliveryCarrier carrier;
        private readonly float[] remaining = new float[Count];   // > 0 = active
        private float graceUntil = -1f;
        private float speedTarget = 1f;
        private readonly Collider[] hits = new Collider[32];
        private readonly List<Obstacle> pendingShatter = new List<Obstacle>();

        private struct Shard { public Transform t; public Vector3 vel, spin; public float life; }
        private readonly Stack<Transform> shardPool = new Stack<Transform>();
        private readonly List<Shard> shards = new List<Shard>();
        private Transform shardRoot;

        // Tip Shop upgrades, read once at run start (0 = nothing bought = the original values).
        private float espressoBonus, magnetBonus;
        public float EspressoDuration => espressoDuration + espressoBonus;
        public float MagnetRange => magnetRange + magnetBonus;

        /// <summary>Reads the Tip Shop upgrades. Called at run start; the Stage Tester can call it again.</summary>
        public void ApplyUpgrades()
        {
            espressoBonus = UpgradeManager.EspressoBonusSeconds;
            magnetBonus = UpgradeManager.MagnetBonusMetres;
        }

        private void Start()
        {
            ApplyUpgrades();
            if (UpgradeManager.StartWithShield) Activate(PowerUpType.BubbleWrapShield);   // Pre-Wrapped upgrade.
        }

        public int ShieldHitsAbsorbed { get; private set; }
        public int ObstaclesShattered { get; private set; }
        public bool IsInvincible => IsActive(PowerUpType.EspressoOverdrive) || IsActive(PowerUpType.ExpressDroneLift) || Time.time < graceUntil;

        public bool IsActive(PowerUpType type) => remaining[(int)type] > 0f;
        /// <summary>Seconds left (PositiveInfinity = until used, e.g. the shield).</summary>
        public float Remaining(PowerUpType type) => Mathf.Max(0f, remaining[(int)type]);
        public bool AnyActive { get { foreach (var r in remaining) if (r > 0f) return true; return false; } }

        /// <summary>A power-up's full length in seconds (PositiveInfinity = until used: the shield).</summary>
        public float Duration(PowerUpType type) => type switch
        {
            PowerUpType.EspressoOverdrive => EspressoDuration,
            PowerUpType.BubbleWrapShield => shieldDuration > 0f ? shieldDuration : float.PositiveInfinity,
            PowerUpType.PackageMagnet => magnetDuration,
            PowerUpType.ExpressDroneLift => droneDuration,
            PowerUpType.DoubleTipMultiplier => doubleTipDuration,
            _ => 1f,
        };

        /// <summary>0..1 of the power-up left (1 for one that lasts until used; 0 when off). The HUD's timer ring.</summary>
        public float FractionLeft(PowerUpType type)
        {
            float r = remaining[(int)type];
            if (r <= 0f) return 0f;
            if (float.IsPositiveInfinity(r)) return 1f;
            return Mathf.Clamp01(r / Mathf.Max(0.01f, Duration(type)));
        }

        public static string DisplayName(PowerUpType type) => type switch
        {
            PowerUpType.EspressoOverdrive => "Espresso Overdrive",
            PowerUpType.BubbleWrapShield => "Bubble Wrap Shield",
            PowerUpType.PackageMagnet => "Package Magnet",
            PowerUpType.ExpressDroneLift => "Express Drone Lift",
            PowerUpType.DoubleTipMultiplier => "Double Tips",
            _ => type.ToString(),
        };

        /// <summary>"Espresso Overdrive 3.2 s   Bubble Wrap Shield (until hit)" for the HUD; empty when none.</summary>
        public string Summary
        {
            get
            {
                var sb = new StringBuilder();
                for (int i = 0; i < Count; i++)
                {
                    if (remaining[i] <= 0f) continue;
                    if (sb.Length > 0) sb.Append("\n");
                    sb.Append(DisplayName((PowerUpType)i));
                    sb.Append(float.IsPositiveInfinity(remaining[i]) ? "  (until hit)" : $"  {remaining[i]:0.0} s");
                }
                return sb.ToString();
            }
        }

        // =====================================================================
        // Lifecycle
        // =====================================================================

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            carrier = GetComponent<DeliveryCarrier>();
            if (obstacleMask.value == 0) obstacleMask = LayerMask.GetMask("Obstacle");
            if (pickupMask.value == 0) pickupMask = LayerMask.GetMask("Pickup");
            shardRoot = new GameObject("ShatterDebris (pool)").transform;
            for (int i = 0; i < debrisPoolSize; i++) shardPool.Push(CreateShard());
            ShowVisuals();
        }

        private void OnEnable()
        {
            player.HitInterceptor = Intercept;
            player.Crashed += OnCrashed;
        }

        private void OnDisable()
        {
            if (player.HitInterceptor == (Func<Obstacle, Vector3, bool>)Intercept) player.HitInterceptor = null;
            player.Crashed -= OnCrashed;
            ClearAll();
        }

        private void OnCrashed(string _) => ClearAll();

        private void Update()
        {
            float dt = Time.deltaTime;
            TickShards(dt);
            if (player.IsCrashed) return;

            for (int i = 0; i < Count; i++)
            {
                if (remaining[i] <= 0f || float.IsPositiveInfinity(remaining[i])) continue;
                remaining[i] -= dt;
                if (remaining[i] <= 0f) End((PowerUpType)i);
            }

            // Ease the speed boost in and out (no instant jolt).
            float rate = Mathf.Max(0.01f, espressoSpeedMultiplier - 1f) / speedEaseTime;
            player.SpeedMultiplier = Mathf.MoveTowards(player.SpeedMultiplier, speedTarget, rate * dt);

            if (IsActive(PowerUpType.EspressoOverdrive)) ShatterAhead();
            Vector3 p = player.transform.position;
            if (IsActive(PowerUpType.PackageMagnet))
                PullPackages(dt, 0f, player.LaneWidth * 1.8f, p.y + 1f, MagnetRange);                      // All 3 lanes.
            else if (IsActive(PowerUpType.ExpressDroneLift) && droneGrabsPackages)
                PullPackages(dt, p.x, player.LaneWidth * 0.55f, p.y - droneHeight * 0.5f, droneGrabRange);   // Tether: your lane, below you.
        }

        private void LateUpdate()
        {
            // Hits absorbed inside the CharacterController's callback are broken here, outside Move().
            foreach (var o in pendingShatter) Shatter(o);
            pendingShatter.Clear();
        }

        // =====================================================================
        // Public API
        // =====================================================================

        /// <summary>Give a random power-up (what a Mystery Parcel does). Returns which one.</summary>
        public PowerUpType ActivateRandom()
        {
            var type = (PowerUpType)UnityEngine.Random.Range(0, Count);
            Activate(type);
            return type;
        }

        /// <summary>Start (or refresh) one power-up.</summary>
        public void Activate(PowerUpType type)
        {
            if (player.IsCrashed) return;
            int i = (int)type;
            switch (type)
            {
                case PowerUpType.EspressoOverdrive:
                    remaining[i] = EspressoDuration;
                    speedTarget = espressoSpeedMultiplier;
                    break;
                case PowerUpType.BubbleWrapShield:
                    remaining[i] = shieldDuration > 0f ? shieldDuration : float.PositiveInfinity;
                    break;
                case PowerUpType.PackageMagnet:
                    remaining[i] = magnetDuration;
                    break;
                case PowerUpType.ExpressDroneLift:
                    remaining[i] = droneDuration;
                    player.LiftHeight = droneHeight;
                    break;
                case PowerUpType.DoubleTipMultiplier:
                    remaining[i] = doubleTipDuration;
                    if (carrier != null) carrier.TipMultiplier = tipMultiplier;
                    break;
            }
            ShowVisuals();
            Trace($"{DisplayName(type)} ON");
            PowerUpStarted?.Invoke(type);
        }

        /// <summary>Switch everything off now and restore normal stats (crash, restart, Stage Tester).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < Count; i++) if (remaining[i] > 0f) End((PowerUpType)i, grace: false);
            speedTarget = 1f;
            if (player != null) { player.SpeedMultiplier = 1f; player.LiftHeight = 0f; }
            if (carrier != null) carrier.TipMultiplier = 1;
            graceUntil = -1f;
            ShowVisuals();
        }

        private void End(PowerUpType type, bool grace = true)
        {
            remaining[(int)type] = 0f;
            switch (type)
            {
                case PowerUpType.EspressoOverdrive:
                    speedTarget = 1f;
                    if (grace) GiveGrace();
                    break;
                case PowerUpType.ExpressDroneLift:
                    player.LiftHeight = 0f;   // Gravity takes over: drop back to the road.
                    if (grace) GiveGrace();
                    break;
                case PowerUpType.DoubleTipMultiplier:
                    if (carrier != null) carrier.TipMultiplier = 1;
                    break;
            }
            ShowVisuals();
            Trace($"{DisplayName(type)} off");
            PowerUpEnded?.Invoke(type);
        }

        private void GiveGrace() => graceUntil = Mathf.Max(graceUntil, Time.time + graceTime);

        /// <summary>A few seconds of the after-power-up invincibility (MapAbilities: landing after the rocket).</summary>
        public void GrantGrace(float seconds) => graceUntil = Mathf.Max(graceUntil, Time.time + seconds);

        // =====================================================================
        // Effects
        // =====================================================================

        /// <summary>PlayerController asks this before a hazard hit crashes the run.</summary>
        private bool Intercept(Obstacle obstacle, Vector3 normal)
        {
            if (IsInvincible) { pendingShatter.Add(obstacle); return true; }
            if (IsActive(PowerUpType.BubbleWrapShield))
            {
                ShieldHitsAbsorbed++;
                pendingShatter.Add(obstacle);   // The obstacle bursts too, so you carry on through.
                End(PowerUpType.BubbleWrapShield);
                GiveGrace();
                Trace($"Bubble Wrap popped on '{obstacle.name}'");
                ShieldPopped?.Invoke();
                return true;
            }
            return false;
        }

        /// <summary>Espresso: break whatever is just ahead before the driver touches it.</summary>
        private void ShatterAhead()
        {
            Vector3 p = player.transform.position;
            float reach = 1.2f + player.ForwardSpeed * 0.12f;
            Vector3 center = p + new Vector3(0f, 1.1f, reach * 0.5f);
            Vector3 half = new Vector3(player.LaneWidth * 0.5f, 0.95f, reach * 0.5f + 0.4f);
            int n = Physics.OverlapBoxNonAlloc(center, half, hits, Quaternion.identity, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (hits[i].TryGetComponent(out Obstacle o)) Shatter(o);
        }

        /// <summary>Packages inside a box (centre x / half width / centre y, from just behind to `range` ahead) slide to the driver.</summary>
        private void PullPackages(float dt, float centerX, float halfWidth, float centerY, float range)
        {
            Vector3 p = player.transform.position;
            Vector3 center = new Vector3(centerX, centerY, p.z + range * 0.5f - 1f);
            Vector3 half = new Vector3(halfWidth, 4f, range * 0.5f + 1f);
            int n = Physics.OverlapBoxNonAlloc(center, half, hits, Quaternion.identity, pickupMask, QueryTriggerInteraction.Collide);
            Vector3 target = p + Vector3.up * 1f;
            float step = (magnetPullSpeed + player.ForwardSpeed) * dt;
            for (int i = 0; i < n; i++)
                if (hits[i].TryGetComponent(out PackagePickup pkg) && !pkg.IsCollected) pkg.PullTowards(target, step, carrier);
        }

        /// <summary>Break an obstacle (pool-safe: hidden, never destroyed; TrackSegment.OnSpawned restores it).</summary>
        private void Shatter(Obstacle o)
        {
            if (o == null || !o.gameObject.activeInHierarchy) return;
            if (o is IPunchable p) { if (!p.CanBePunched) return; }
            Burst(o);
            if (o is IPunchable punchable) punchable.Punch(Vector3.forward);
            else o.gameObject.SetActive(false);
            ObstaclesShattered++;
            ObstacleShattered?.Invoke(o);
        }

        // =====================================================================
        // Debris (a few pooled cubes flung out of the broken obstacle)
        // =====================================================================

        private Transform CreateShard()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);   // Pool warm-up only.
            go.name = "Shard";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(shardRoot, false);
            go.SetActive(false);
            return go.transform;
        }

        private void Burst(Obstacle o)
        {
            var col = o.GetComponent<Collider>();
            var rend = o.GetComponent<Renderer>();
            if (col == null) return;
            Bounds b = col.bounds;
            for (int i = 0; i < debrisPerBreak && shardPool.Count > 0; i++)
            {
                Transform t = shardPool.Pop();
                if (rend != null) t.GetComponent<Renderer>().sharedMaterial = rend.sharedMaterial;
                t.position = b.center + Vector3.Scale(b.extents, new Vector3(UnityEngine.Random.Range(-0.8f, 0.8f), UnityEngine.Random.Range(-0.8f, 0.8f), UnityEngine.Random.Range(-0.8f, 0.8f)));
                t.rotation = UnityEngine.Random.rotation;
                t.localScale = Vector3.one * UnityEngine.Random.Range(0.25f, 0.55f);
                t.gameObject.SetActive(true);
                shards.Add(new Shard
                {
                    t = t,
                    vel = new Vector3(UnityEngine.Random.Range(-6f, 6f), UnityEngine.Random.Range(4f, 9f), player.ForwardSpeed * 0.6f + UnityEngine.Random.Range(2f, 8f)),
                    spin = UnityEngine.Random.insideUnitSphere * 720f,
                    life = debrisLife,
                });
            }
        }

        private void TickShards(float dt)
        {
            for (int i = shards.Count - 1; i >= 0; i--)
            {
                Shard s = shards[i];
                s.life -= dt;
                if (s.life <= 0f)
                {
                    s.t.gameObject.SetActive(false);
                    shardPool.Push(s.t);
                    shards.RemoveAt(i);
                    continue;
                }
                s.vel += Physics.gravity * dt;
                s.t.position += s.vel * dt;
                s.t.Rotate(s.spin * dt, Space.Self);
                s.t.localScale = Vector3.one * (s.t.localScale.x * (1f - dt * 1.5f));
                shards[i] = s;
            }
        }

        private BodyVisibility body;

        private void ShowVisuals()
        {
            // Espresso: the courier turns into the car (espressoVisual) and reappears when it runs out.
            if (body == null) body = GetComponent<BodyVisibility>();
            if (body != null) body.SetHidden("car", IsActive(PowerUpType.EspressoOverdrive));
            Show(espressoVisual, PowerUpType.EspressoOverdrive);
            Show(shieldVisual, PowerUpType.BubbleWrapShield);
            Show(magnetVisual, PowerUpType.PackageMagnet);
            Show(droneVisual, PowerUpType.ExpressDroneLift);
            Show(doubleTipVisual, PowerUpType.DoubleTipMultiplier);
        }

        private void Show(GameObject go, PowerUpType type)
        {
            if (go != null && go.activeSelf != IsActive(type)) go.SetActive(IsActive(type));
        }

        private static void Trace(string s)
        {
            if (Debug.isDebugBuild) Debug.Log("[PowerUps] " + s);
        }
    }
}
