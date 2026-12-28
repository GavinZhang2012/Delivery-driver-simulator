using System;
using DeliveryDriver.Core;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Player
{
    public enum PlayerState { Running, Airborne, Sliding, Crashed }

    /// <summary>
    /// The delivery driver: auto-runs forward (+Z), switches between 3 lanes, jumps, slides,
    /// fast-falls, and (on maps that allow it) punches. Moves with a CharacterController, so
    /// ramps and hills just work (Godot: CharacterBody3D + move_and_slide()).
    ///
    /// Per-map rules come from TrackTheme.movement, a set of multipliers on the tuning below.
    /// Call ApplyTheme() whenever the run switches maps (e.g. leaving a choice tunnel).
    ///
    /// Input goes through the public Request...() methods, so keyboard, touch, an AI bot or a
    /// replay can all drive the same controller.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private RunSpeed runSpeed;
        [Tooltip("Mesh root at the feet. Squashed when sliding, leaned on lane changes.")]
        [SerializeField] private Transform visualRoot;
        [Tooltip("Read the keyboard via GameInput. Turn off for bots / cutscenes.")]
        [SerializeField] private bool readKeyboard = true;

        [Header("Lanes")]
        [SerializeField, Min(0.5f)] private float laneWidth = 2.5f;
        [SerializeField, Range(0, 2)] private int startLane = 1;
        [Tooltip("Seconds to (about 95%) settle into a new lane.")]
        [SerializeField, Min(0.03f)] private float laneChangeTime = 0.16f;
        [Tooltip("1 = snaps in with no overshoot. Below 1 = springy overshoot. Themes can override.")]
        [SerializeField, Range(0.2f, 1.5f)] private float laneDamping = 1f;
        [SerializeField] private float maxLeanAngle = 14f;
        [SerializeField] private float stumbleCooldown = 0.3f;

        [Header("Jump")]
        [SerializeField, Min(0.1f)] private float jumpHeight = 1.7f;
        [SerializeField, Min(0.05f)] private float timeToApex = 0.36f;
        [Tooltip("Gravity multiplier while falling: snappier landings.")]
        [SerializeField, Min(0.1f)] private float fallGravityMultiplier = 1.5f;
        [SerializeField, Min(1f)] private float maxFallSpeed = 45f;
        [Tooltip("Can still jump this long after running off an edge.")]
        [SerializeField, Min(0f)] private float coyoteTime = 0.1f;
        [Tooltip("A jump/slide pressed this early before landing still happens.")]
        [SerializeField, Min(0f)] private float inputBufferTime = 0.15f;

        [Header("Slide / Fast-fall")]
        [SerializeField, Min(0.1f)] private float slideDuration = 0.7f;
        [SerializeField, Min(0.5f)] private float standHeight = 1.8f;
        [SerializeField, Min(0.3f)] private float slideHeight = 0.8f;
        [Tooltip("Pressing slide in the air slams you down at this speed, then slides on landing.")]
        [SerializeField, Min(1f)] private float fastFallSpeed = 28f;
        [Tooltip("Step-up height while sliding. Keep it below (sign gap - slide height).")]
        [SerializeField, Min(0f)] private float slideStepOffset = 0.05f;

        [Header("Ground")]
        [Tooltip("Layers you can stand on (road, ramps, obstacle tops).")]
        [SerializeField] private LayerMask groundMask = ~0;
        [Tooltip("Keeps you glued to the road over hill crests and down slopes.")]
        [SerializeField, Min(0f)] private float groundSnapDistance = 0.7f;

        [Header("Punch (theme ability)")]
        [SerializeField] private LayerMask punchMask = ~0;
        [SerializeField, Min(0.05f)] private float punchActiveTime = 0.25f;
        [SerializeField, Min(0f)] private float punchCooldown = 0.35f;
        [Tooltip("Reach in front of the player, in metres.")]
        [SerializeField, Min(0.5f)] private float punchReach = 2.4f;
        [Tooltip("Extra reach per m/s of speed (seconds of look-ahead), so fast punches still land.")]
        [SerializeField, Min(0f)] private float punchLeadTime = 0.06f;

        [Header("Crash")]
        [Tooltip("How head-on a hit must be to crash (0 = any angle, 1 = perfectly head-on).")]
        [SerializeField, Range(0f, 1f)] private float headOnThreshold = 0.6f;

        [Header("Theme")]
        [SerializeField] private TrackTheme startingTheme;

        // ---------------------------------------------------------------- events
        public event Action Jumped;
        public event Action Landed;
        public event Action SlideStarted;
        public event Action Punched;
        public event Action Stumbled;
        /// <summary>Fires once. The string is the obstacle's crash reason.</summary>
        public event Action<string> Crashed;

        // ---------------------------------------------------------------- public state
        public PlayerState State { get; private set; } = PlayerState.Running;
        public bool IsGrounded { get; private set; }
        public bool IsSliding => slideTimer > 0f;
        public bool IsPunching => punchTimer > 0f;
        public bool IsCrashed => State == PlayerState.Crashed;
        public int CurrentLane => targetLane;
        public float VerticalVelocity => verticalVelocity;
        /// <summary>Height of the last ground stood on. Lets the camera ignore jump bobbing.</summary>
        public float LastGroundY { get; private set; }
        public TrackTheme CurrentTheme { get; private set; }
        public MovementModifiers Modifiers => mods;
        public float ForwardSpeed => runSpeed != null ? runSpeed.CurrentSpeed : 0f;
        public float LaneWidth => laneWidth;
        public float LaneX(int lane) => (lane - 1) * laneWidth;

        // ---------------------------------------------------------------- internals
        private const int LaneCount = 3;
        private const float GroundedStickVelocity = -2f;

        private CharacterController cc;
        private float standingStepOffset;
        private MovementModifiers mods = MovementModifiers.Identity;
        private int targetLane, previousLane;
        private float lateralPos, lateralVel;
        private float verticalVelocity;
        private float lastGroundedTime = -99f, jumpRequestTime = -99f, slideRequestTime = -99f;
        private float slideTimer, punchTimer, punchCooldownTimer, stumbleTimer;
        private bool fastFalling, jumpedSinceGrounded;
        private readonly Collider[] punchHits = new Collider[8];

        // =====================================================================
        // Lifecycle
        // =====================================================================

        private void Awake()
        {
            cc = GetComponent<CharacterController>();
            cc.minMoveDistance = 0f;   // Otherwise tiny per-frame moves are silently dropped.
            standingStepOffset = cc.stepOffset;
            SetColliderHeight(standHeight);
            targetLane = previousLane = startLane;
            lateralPos = LaneX(startLane);
            Teleport(new Vector3(lateralPos, transform.position.y, transform.position.z));
            ApplyTheme(startingTheme);
        }

        private void Update()
        {
            if (IsCrashed) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (readKeyboard) ReadKeyboard();
            TickTimers(dt);

            bool grounded = IsGrounded;
            if (grounded) { lastGroundedTime = Time.time; jumpedSinceGrounded = false; }

            HandleJumpAndSlide(ref grounded);
            ApplyGravity(dt, grounded);
            UpdateLateral(dt);
            if (IsPunching) PunchSweep();

            // ---- move (Godot: move_and_slide). OnControllerColliderHit fires during this call.
            Vector3 delta = new Vector3(lateralPos - transform.position.x, verticalVelocity * dt, ForwardSpeed * dt);
            CollisionFlags flags = cc.Move(delta);
            if (IsCrashed) return;   // A head-on hit during Move ended the run.

            if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f) verticalVelocity = 0f;

            bool nowGrounded = (flags & CollisionFlags.Below) != 0;
            if (!nowGrounded && grounded && verticalVelocity <= 0f) nowGrounded = SnapToGround();

            // Blocked sideways (e.g. pinned against a wall): stop pushing into it.
            if (Mathf.Abs(transform.position.x - lateralPos) > 0.05f)
            {
                lateralPos = transform.position.x;
                lateralVel = 0f;
            }

            UpdateGroundState(nowGrounded);
            UpdateVisual();
        }

        // =====================================================================
        // Input (public so bots, touch controls and replays can drive the player)
        // =====================================================================

        private void ReadKeyboard()
        {
            if (GameInput.LeftPressed) RequestLaneChange(-1);
            if (GameInput.RightPressed) RequestLaneChange(+1);
            if (GameInput.JumpPressed) RequestJump();
            if (GameInput.SlidePressed) RequestSlide();
            if (GameInput.PunchPressed) RequestPunch();
        }

        public void RequestLaneChange(int direction)
        {
            if (IsCrashed) return;
            int next = Mathf.Clamp(targetLane + Math.Sign(direction), 0, LaneCount - 1);
            if (next == targetLane) return;   // Later: wall-bump stumble at the road edge.
            previousLane = targetLane;
            targetLane = next;
        }

        public void RequestJump() { if (!IsCrashed) jumpRequestTime = Time.time; }
        public void RequestSlide() { if (!IsCrashed) slideRequestTime = Time.time; }

        public void RequestPunch()
        {
            if (IsCrashed || !mods.Has(ThemeAbility.Punch) || punchCooldownTimer > 0f) return;
            punchTimer = punchActiveTime;
            punchCooldownTimer = punchActiveTime + punchCooldown;
            Punched?.Invoke();
        }

        // =====================================================================
        // Themes
        // =====================================================================

        /// <summary>Switch to a map's movement rules. Null = plain base moveset.</summary>
        public void ApplyTheme(TrackTheme theme)
        {
            CurrentTheme = theme;
            ApplyModifiers(theme != null ? theme.movement : null);
        }

        public void ApplyModifiers(MovementModifiers modifiers)
        {
            mods = modifiers ?? MovementModifiers.Identity;
            if (!mods.Has(ThemeAbility.Punch)) punchTimer = 0f;
        }

        // Effective (base x theme) values.
        private float EffJumpHeight => jumpHeight * mods.jumpHeightMultiplier;
        private float EffTimeToApex => timeToApex * mods.airtimeMultiplier;
        private float RiseGravity => 2f * EffJumpHeight / (EffTimeToApex * EffTimeToApex);   // h = g t^2 / 2
        private float JumpVelocity => RiseGravity * EffTimeToApex;                            // v = g t
        private float EffFallGravityMultiplier => fallGravityMultiplier * mods.fallGravityMultiplier;
        private float EffMaxFallSpeed => maxFallSpeed * mods.maxFallSpeedMultiplier;
        private float EffLaneChangeTime => laneChangeTime * mods.laneChangeTimeMultiplier;
        private float EffLaneDamping => mods.overrideLaneDamping ? mods.laneDamping : laneDamping;

        // =====================================================================
        // Movement pieces
        // =====================================================================

        private void TickTimers(float dt)
        {
            punchTimer = Mathf.Max(0f, punchTimer - dt);
            punchCooldownTimer = Mathf.Max(0f, punchCooldownTimer - dt);
            stumbleTimer = Mathf.Max(0f, stumbleTimer - dt);

            if (slideTimer > 0f)
            {
                slideTimer -= dt;
                // Don't stand up inside a low ceiling: keep sliding until there's headroom.
                if (slideTimer <= 0f && !HasHeadroom()) slideTimer = 0.05f;
                if (slideTimer <= 0f) EndSlide();
            }
        }

        private void HandleJumpAndSlide(ref bool grounded)
        {
            bool jumpBuffered = Time.time - jumpRequestTime <= inputBufferTime;
            bool canJump = !jumpedSinceGrounded && (grounded || Time.time - lastGroundedTime <= coyoteTime);
            if (jumpBuffered && canJump)
            {
                jumpRequestTime = -99f;
                if (IsSliding) EndSlide();
                verticalVelocity = JumpVelocity;
                jumpedSinceGrounded = true;
                fastFalling = false;
                grounded = false;
                IsGrounded = false;
                Jumped?.Invoke();
            }

            bool slideBuffered = Time.time - slideRequestTime <= inputBufferTime;
            if (!slideBuffered) return;
            if (grounded)
            {
                slideRequestTime = -99f;
                StartSlide();
            }
            else if (!fastFalling)
            {
                // Fast-fall. Stays buffered-by-flag, so we slide the moment we land.
                slideRequestTime = -99f;
                fastFalling = true;
                verticalVelocity = Mathf.Min(verticalVelocity, -fastFallSpeed);
            }
        }

        private void ApplyGravity(float dt, bool grounded)
        {
            if (grounded && verticalVelocity <= 0f)
            {
                verticalVelocity = GroundedStickVelocity;   // Small push keeps the controller touching the road.
                return;
            }
            float g = RiseGravity * (verticalVelocity < 0f ? EffFallGravityMultiplier : 1f);
            verticalVelocity -= g * dt;
            float cap = fastFalling ? Mathf.Max(EffMaxFallSpeed, fastFallSpeed) : EffMaxFallSpeed;
            verticalVelocity = Mathf.Max(verticalVelocity, -cap);
        }

        /// <summary>
        /// Lateral motion is a damped spring pulling toward the target lane's X.
        /// Damping 1 = crisp, no overshoot (default). Ice lowers damping and slows the spring,
        /// so the driver keeps sliding past the lane and wobbles back: you must steer earlier.
        /// </summary>
        private void UpdateLateral(float dt)
        {
            float target = LaneX(targetLane);
            float omega = 4.74f / EffLaneChangeTime;   // Critically damped spring reaches 95% at t = 4.74 / omega.
            float zeta = EffLaneDamping;
            int steps = Mathf.CeilToInt(dt / (1f / 240f));   // Sub-steps keep a stiff spring stable at low FPS.
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                float accel = omega * omega * (target - lateralPos) - 2f * zeta * omega * lateralVel;
                lateralVel += accel * h;
                lateralPos += lateralVel * h;
            }
        }

        private bool SnapToGround()
        {
            Vector3 origin = transform.position + Vector3.up * 0.1f;
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, groundSnapDistance + 0.1f, groundMask, QueryTriggerInteraction.Ignore))
                return false;
            if (hit.normal.y < 0.6f) return false;   // Too steep to be "road".
            cc.Move(Vector3.down * (hit.distance - 0.1f + cc.skinWidth));
            return true;
        }

        private void UpdateGroundState(bool nowGrounded)
        {
            bool wasGrounded = IsGrounded;
            IsGrounded = nowGrounded;
            if (nowGrounded)
            {
                LastGroundY = transform.position.y;
                if (!wasGrounded)
                {
                    if (verticalVelocity < 0f) verticalVelocity = GroundedStickVelocity;
                    bool slideOnLand = fastFalling;
                    fastFalling = false;
                    Landed?.Invoke();
                    if (slideOnLand) StartSlide();
                }
            }
            State = IsSliding ? PlayerState.Sliding : (IsGrounded ? PlayerState.Running : PlayerState.Airborne);
        }

        // =====================================================================
        // Slide
        // =====================================================================

        private void StartSlide()
        {
            bool already = IsSliding;
            slideTimer = slideDuration;
            SetColliderHeight(slideHeight);
            if (!already) SlideStarted?.Invoke();
        }

        private void EndSlide()
        {
            slideTimer = 0f;
            SetColliderHeight(standHeight);
        }

        private void SetColliderHeight(float height)
        {
            cc.height = height;
            cc.center = new Vector3(0f, height * 0.5f, 0f);   // Pivot stays at the feet.
            // The CharacterController lifts itself by stepOffset while it moves (that's how it climbs
            // kerbs). While sliding that lift would push the short collider up into DUCK signs, so
            // sliding uses a tiny step offset.
            cc.stepOffset = height < standHeight ? slideStepOffset : standingStepOffset;
        }

        private bool HasHeadroom()
        {
            float r = cc.radius * 0.9f;
            Vector3 bottom = transform.position + Vector3.up * (slideHeight - r);
            Vector3 top = transform.position + Vector3.up * (standHeight - r);
            return !Physics.CheckCapsule(bottom, top, r, groundMask, QueryTriggerInteraction.Ignore);
        }

        // =====================================================================
        // Punch
        // =====================================================================

        private void PunchSweep()
        {
            float reach = punchReach + ForwardSpeed * punchLeadTime;
            Vector3 center = transform.position + new Vector3(0f, standHeight * 0.5f, reach * 0.5f);
            Vector3 halfExtents = new Vector3(laneWidth * 0.45f, standHeight * 0.5f, reach * 0.5f);
            int n = Physics.OverlapBoxNonAlloc(center, halfExtents, punchHits, Quaternion.identity, punchMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
                if (punchHits[i].TryGetComponent(out IPunchable target) && target.CanBePunched)
                    target.Punch(Vector3.forward);
        }

        // =====================================================================
        // Collisions & crash
        // =====================================================================

        /// <summary>Called by CharacterController.Move for every surface it touches.</summary>
        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (IsCrashed || hit.normal.y > 0.7f) return;   // Floors and obstacle tops are fine.
            if (!hit.collider.TryGetComponent(out Obstacle obstacle)) return;

            bool headOn = Vector3.Dot(hit.normal, Vector3.back) >= headOnThreshold;
            if (headOn)
            {
                if (IsPunching && obstacle is IPunchable p && p.CanBePunched) { p.Punch(Vector3.forward); return; }
                Crash(obstacle.CrashReason);
            }
            else if (Mathf.Abs(hit.normal.x) > 0.5f && stumbleTimer <= 0f && previousLane != targetLane)
            {
                // Clipped the side of something mid lane-change: bounce back to where we came from.
                stumbleTimer = stumbleCooldown;
                targetLane = previousLane;   // previousLane == targetLane now: no ping-pong stumbles.
                lateralVel *= -0.3f;
                Stumbled?.Invoke();
            }
        }

        public void Crash(string reason = "Unspecified delivery incident")
        {
            if (IsCrashed) return;
            State = PlayerState.Crashed;
            slideTimer = punchTimer = 0f;
            if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(-80f, 0f, 25f);   // Placeholder flop until the ragdoll exists.
            Crashed?.Invoke(reason);
        }

        /// <summary>Un-crash and put the driver back on the road (revive item, tests).</summary>
        public void Respawn(Vector3 position, int lane = 1)
        {
            State = PlayerState.Running;
            verticalVelocity = 0f;
            lateralVel = 0f;
            fastFalling = false;
            slideTimer = punchTimer = punchCooldownTimer = stumbleTimer = 0f;
            jumpRequestTime = slideRequestTime = -99f;
            SetColliderHeight(standHeight);
            targetLane = previousLane = Mathf.Clamp(lane, 0, LaneCount - 1);
            Teleport(new Vector3(LaneX(targetLane), position.y, position.z));
            if (visualRoot != null) { visualRoot.localRotation = Quaternion.identity; visualRoot.localScale = Vector3.one; }
        }

        /// <summary>Move instantly (respawn, floating-origin shift, test-track loop).</summary>
        public void Teleport(Vector3 position)
        {
            bool was = cc.enabled;
            cc.enabled = false;
            transform.position = position;
            cc.enabled = was;
            lateralPos = position.x;
        }

        // =====================================================================
        // Visual
        // =====================================================================

        private void UpdateVisual()
        {
            if (visualRoot == null) return;
            float squash = cc.height / standHeight;
            visualRoot.localScale = new Vector3(1f, squash, 1f);
            float lean = Mathf.Clamp(-lateralVel * 2.2f, -maxLeanAngle, maxLeanAngle);
            float pitch = IsSliding ? -20f : 0f;
            visualRoot.localRotation = Quaternion.Slerp(visualRoot.localRotation, Quaternion.Euler(pitch, 0f, lean), 1f - Mathf.Exp(-18f * Time.deltaTime));
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            for (int i = 0; i < LaneCount; i++)
            {
                Vector3 p = new Vector3(LaneX(i), transform.position.y + 0.05f, transform.position.z);
                Gizmos.DrawLine(p, p + Vector3.forward * 10f);
            }
            if (Application.isPlaying && IsPunching)
            {
                Gizmos.color = Color.red;
                float reach = punchReach + ForwardSpeed * punchLeadTime;
                Gizmos.DrawWireCube(transform.position + new Vector3(0f, standHeight * 0.5f, reach * 0.5f), new Vector3(laneWidth * 0.9f, standHeight, reach));
            }
        }
#endif
    }
}
