using System;
using DeliveryDriver.Core;
using DeliveryDriver.Track;
using UnityEngine;

namespace DeliveryDriver.Player
{
    public enum PlayerState { Running, Jumping, Sliding, Crashed }

    /// <summary>
    /// The delivery driver: auto-runs forward (+Z) on a speed curve with a hard cap, switches between
    /// 3 lanes (-1, 0, 1), jumps, slides, fast-falls and (on maps that allow it) punches.
    /// Moves with a CharacterController (a capsule collider), so ramp wedges just work
    /// (Godot: CharacterBody3D + move_and_slide()).
    ///
    /// Per-map physics: TrackTheme.movement is applied by ApplyTheme(), which also writes the public
    /// multiplier fields (laneDamping, jumpForceMultiplier, gravityMultiplier). You can tweak those
    /// live in the Inspector while playing.
    ///
    /// Input goes through the public Request...() methods, so keyboard, touch, a bot or a replay can
    /// all drive the same controller.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Mesh root at the feet. Squashed when sliding, leaned on lane changes, flung on a crash.")]
        [SerializeField] private Transform visualRoot;
        [Tooltip("Read the keyboard via GameInput. Turn off for bots / cutscenes.")]
        [SerializeField] private bool readKeyboard = true;

        [Header("Forward Speed")]
        [Tooltip("Metres per second at the start of a run.")]
        [SerializeField, Min(0f)] private float startSpeed = 12f;
        [Tooltip("Hard cap. Speed never goes above this.")]
        [SerializeField, Min(0f)] private float maxSpeed = 30f;
        [Tooltip("Seconds of running to go from start speed to the cap.")]
        [SerializeField, Min(1f)] private float speedRampDuration = 300f;
        [Tooltip("Shape of the ramp. X = 0..1 of ramp time, Y = 0..1 from start to max speed.")]
        [SerializeField] private AnimationCurve speedCurve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 1.7f), new Keyframe(1f, 1f, 0f, 0f));
        [SerializeField] private bool startRunningOnAwake = true;

        [Header("Lanes")]
        [SerializeField, Min(0.5f)] private float laneWidth = 3f;
        [SerializeField, Range(-1, 1)] private int startLane = 0;
        [Tooltip("Seconds to (about 95%) settle into a new lane.")]
        [SerializeField, Min(0.03f)] private float laneChangeTime = 0.16f;
        [SerializeField] private float maxLeanAngle = 14f;
        [Tooltip("Lane change: how far (degrees) the body turns toward the new lane at full sideways speed.")]
        [SerializeField] private float sideTurnAngle = 24f;
        [Tooltip("Lane change: how high (m) the body skips off the road mid-change. Visual only.")]
        [SerializeField, Min(0f)] private float sideStepHop = 0.15f;

        [Header("Jump")]
        [SerializeField, Min(0.1f)] private float jumpHeight = 2.2f;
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
        [SerializeField, Min(0f)] private float punchCooldown = 0.15f;
        [SerializeField, Min(0.5f)] private float punchReach = 2.4f;
        [Tooltip("Extra reach per m/s of speed (seconds of look-ahead), so fast punches still land.")]
        [SerializeField, Min(0f)] private float punchLeadTime = 0.06f;

        [Header("Crash / Wipeout")]
        [Tooltip("How head-on a hit must be for a punch to save you (0 = any angle, 1 = dead-on).")]
        [SerializeField, Range(0f, 1f)] private float headOnThreshold = 0.6f;
        [Tooltip("Share of forward speed the body bounces back off the obstacle with.")]
        [SerializeField, Range(0f, 1.5f)] private float wipeoutBounce = 0.35f;
        [SerializeField, Min(0f)] private float wipeoutUpImpulse = 6f;
        [SerializeField, Min(0f)] private float wipeoutSpin = 12f;

        [Header("Lift (Express Drone power-up)")]
        [Tooltip("What the drone measures its hover height from (the road, ramps and platforms, not obstacle tops).")]
        [SerializeField] private LayerMask liftGroundMask = 0;
        [Tooltip("How quickly the drone climbs to / holds its hover height.")]
        [SerializeField, Min(0.5f)] private float liftResponse = 5f;
        [SerializeField, Min(1f)] private float liftMaxRise = 14f;

        [Header("Theme")]
        [SerializeField] private TrackTheme startingTheme;

        [Header("Per-Map Multipliers (written by ApplyTheme, tweak live)")]
        [Tooltip("Lane spring damping. 1 = no overshoot. Below 1 = slides past the lane and wobbles back (ice).")]
        [Range(0.2f, 1.5f)] public float laneDamping = 1f;
        [Tooltip("x Jump launch speed.")]
        [Min(0.1f)] public float jumpForceMultiplier = 1f;
        [Tooltip("x Gravity (rise and fall).")]
        [Min(0.05f)] public float gravityMultiplier = 1f;

        // ---------------------------------------------------------------- events
        public event Action Jumped;
        public event Action Landed;
        public event Action SlideStarted;
        public event Action Punched;
        /// <summary>A lane change was accepted (new target lane). Not fired at the road's edge.</summary>
        public event Action<int> LaneChanged;
        /// <summary>Fires once per crash. The string is the obstacle's crash reason.</summary>
        public event Action<string> Crashed;

        // ---------------------------------------------------------------- public state
        public PlayerState State { get; private set; } = PlayerState.Running;
        public bool IsGrounded { get; private set; }
        public bool IsSliding => slideTimer > 0f;
        public bool IsPunching => punchTimer > 0f;
        public bool IsCrashed => State == PlayerState.Crashed;
        public bool IsRunning { get; private set; }
        /// <summary>-1 = left, 0 = middle, 1 = right.</summary>
        public int CurrentLane => targetLane;
        public float VerticalVelocity => verticalVelocity;
        public float ForwardSpeed { get; private set; }
        public float MaxSpeed => maxSpeed;
        /// <summary>0 at start speed, 1 at the cap (FOV kick, music, spawn density...).</summary>
        public float SpeedNormalized => Mathf.InverseLerp(startSpeed, maxSpeed, ForwardSpeed);
        public float SpeedRampDuration => speedRampDuration;
        public float RunTime { get; private set; }
        /// <summary>Metres travelled this run (unaffected by floating-origin shifts).</summary>
        public float Distance { get; private set; }
        /// <summary>Height of the last ground stood on. Lets the camera ignore jump bobbing.</summary>
        public float LastGroundY { get; private set; }
        public TrackTheme CurrentTheme { get; private set; }
        public MovementModifiers Modifiers => mods;
        public float LaneWidth => laneWidth;
        public float LaneX(int lane) => Mathf.Clamp(lane, -1, 1) * laneWidth;

        // ---------------------------------------------------------------- power-up hooks (all neutral by default)
        /// <summary>
        /// Asked before a hazard hit ends the run (obstacle, hit normal). Return true if the hit was
        /// absorbed (shield, invincibility). Null = every hit crashes, as normal.
        /// </summary>
        public Func<Obstacle, Vector3, bool> HitInterceptor { get; set; }
        /// <summary>x Forward speed on top of the speed curve (1 = normal).</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        /// <summary>Hover this high above the road (0 = off: normal gravity, jumps and slides).</summary>
        public float LiftHeight { get; set; }
        public bool IsLifted => LiftHeight > 0f || AbilityLiftHeight > 0f;

        // ---------------------------------------------------------------- map-ability hooks (MapAbilities; separate from power-ups)
        /// <summary>x Forward speed from the map's E ability (snowboard, rocket). Multiplies with SpeedMultiplier.</summary>
        public float AbilitySpeedMultiplier { get; set; } = 1f;
        /// <summary>Hover height from the map's E ability (rocket). The higher of this and LiftHeight is used.</summary>
        public float AbilityLiftHeight { get; set; }
        private float EffLiftHeight => Mathf.Max(LiftHeight, AbilityLiftHeight);

        /// <summary>Throw the driver up so the arc peaks about `height` metres higher (snowboard ramps).</summary>
        public void LaunchToHeight(float height)
        {
            if (IsCrashed || IsLifted) return;
            if (IsSliding) EndSlide();
            verticalVelocity = Mathf.Sqrt(2f * RiseGravity * Mathf.Max(0.1f, height));
            jumpedSinceGrounded = true;
            fastFalling = false;
            jumpRequestTime = -99f;
            IsGrounded = false;
        }

        // ---------------------------------------------------------------- internals
        private const float GroundedStickVelocity = -2f;

        private CharacterController cc;
        private float standingStepOffset;
        private MovementModifiers mods = MovementModifiers.Identity;
        private int targetLane;
        private float lateralPos, lateralVel;
        private bool rigged;   // VisualRoot holds an animated model (PlayerAnimator), not the greybox boxes.
        private float verticalVelocity;
        private float lastGroundedTime = -99f, jumpRequestTime = -99f, slideRequestTime = -99f;
        private float slideTimer, punchTimer, punchCooldownTimer;
        private bool fastFalling, jumpedSinceGrounded;
        private readonly Collider[] punchHits = new Collider[8];

        // Wipeout ragdoll: the visual root becomes a free physics body on a crash.
        private Rigidbody visualBody;
        private Collider visualCollider;
        private Transform visualParent;
        private Vector3 visualLocalPos;
        private bool wipeoutPending;
        private Vector3 crashNormal = Vector3.back;

        // =====================================================================
        // Lifecycle
        // =====================================================================

        private void Awake()
        {
            cc = GetComponent<CharacterController>();
            cc.minMoveDistance = 0f;   // Otherwise tiny per-frame moves are silently dropped.
            standingStepOffset = cc.stepOffset;
            SetColliderHeight(standHeight);

            if (visualRoot != null)
            {
                visualParent = visualRoot.parent;
                visualLocalPos = visualRoot.localPosition;
                visualBody = visualRoot.GetComponent<Rigidbody>();
                visualCollider = visualRoot.GetComponent<Collider>();
                rigged = visualRoot.GetComponentInChildren<Animator>() != null;
                // The flung body must not collide with our own CharacterController.
                Physics.IgnoreLayerCollision(gameObject.layer, visualRoot.gameObject.layer);
            }

            targetLane = Mathf.Clamp(startLane, -1, 1);
            Teleport(new Vector3(LaneX(targetLane), transform.position.y, transform.position.z));
            ForwardSpeed = startSpeed;
            ApplyTheme(startingTheme);
            if (startRunningOnAwake) BeginRun();
        }

        private void Update()
        {
            if (IsCrashed)
            {
                // Fling on the frame AFTER the crash: velocities set inside the CharacterController's
                // hit callback (mid-Move) get dropped by the physics engine.
                if (wipeoutPending) { wipeoutPending = false; Wipeout(); }
                return;
            }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (readKeyboard) ReadKeyboard();
            TickSpeed(dt);
            TickTimers(dt);

            bool grounded = IsGrounded;
            if (grounded) { lastGroundedTime = Time.time; jumpedSinceGrounded = false; }

            if (IsLifted) LiftVertical();
            else
            {
                HandleJumpAndSlide(ref grounded);
                ApplyGravity(dt, grounded);
            }
            UpdateLateral(dt);
            if (IsPunching) PunchSweep();

            // ---- move (Godot: move_and_slide). OnControllerColliderHit fires during this call.
            float forward = IsRunning ? ForwardSpeed * dt : 0f;
            Vector3 delta = new Vector3(lateralPos - transform.position.x, verticalVelocity * dt, forward);
            CollisionFlags flags = cc.Move(delta);
            if (IsCrashed) return;   // A hit during Move ended the run.

            if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f) verticalVelocity = 0f;

            bool nowGrounded = (flags & CollisionFlags.Below) != 0;
            if (!nowGrounded && grounded && verticalVelocity <= 0f) nowGrounded = SnapToGround();

            // Blocked sideways (e.g. pinned against a curb): stop pushing into it.
            if (Mathf.Abs(transform.position.x - lateralPos) > 0.05f)
            {
                lateralPos = transform.position.x;
                lateralVel = 0f;
            }

            UpdateGroundState(nowGrounded);
            UpdateVisual();
        }

        // =====================================================================
        // Speed (lives on the player, so it carries over when the map changes)
        // =====================================================================

        public void BeginRun()
        {
            IsRunning = true;
            RunTime = 0f;
            Distance = 0f;
            ForwardSpeed = startSpeed;
        }

        /// <summary>Jump to a point on the speed curve (resume a run, debugging, tests).</summary>
        public void SetRunTime(float seconds)
        {
            RunTime = Mathf.Max(0f, seconds);
            ForwardSpeed = BaseSpeedOverride > 0f ? BaseSpeedOverride : SpeedAt(RunTime);
        }

        private float SpeedAt(float t) =>
            Mathf.Min(maxSpeed, Mathf.LerpUnclamped(startSpeed, maxSpeed, speedCurve.Evaluate(Mathf.Clamp01(t / speedRampDuration))));

        /// <summary>Dev/testing: hold forward speed at this value (m/s). 0 = follow the speed curve.</summary>
        public float SpeedLock { get; set; }

        /// <summary>
        /// Base speed from outside (the DifficultyRamp: distance-based). 0 = use the built-in time curve.
        /// Power-ups still multiply on top (SpeedMultiplier), so they always ease back to this.
        /// </summary>
        public float BaseSpeedOverride { get; set; }
        public float StartSpeed => startSpeed;
        /// <summary>Base speed before power-ups (what Espresso returns to).</summary>
        public float BaseSpeed => SpeedLock > 0f ? SpeedLock : BaseSpeedOverride > 0f ? BaseSpeedOverride : SpeedAt(RunTime);

        private void TickSpeed(float dt)
        {
            if (!IsRunning) return;
            RunTime += dt;
            ForwardSpeed = BaseSpeed * Mathf.Max(0f, SpeedMultiplier) * Mathf.Max(0f, AbilitySpeedMultiplier);
            Distance += ForwardSpeed * dt;
        }

        /// <summary>Right-click the PlayerController component > Open Stage Tester. Editor-only, compiled out of builds.</summary>
        [ContextMenu("Open Stage Tester")]
        private void OpenStageTester()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.ExecuteMenuItem("Tools/Delivery Runner/Stage Tester");
#endif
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
            int before = targetLane;
            targetLane = Mathf.Clamp(targetLane + Math.Sign(direction), -1, 1);
            if (targetLane != before) LaneChanged?.Invoke(targetLane);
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

        /// <summary>
        /// Applies a map's modifiers and converts its designer-friendly "x jump height / x airtime"
        /// into the public force/gravity multipliers: v = 2h/t and g = 2h/t^2, so
        /// jumpForce = H / T and gravity = H / T^2.
        /// </summary>
        public void ApplyModifiers(MovementModifiers modifiers)
        {
            mods = modifiers ?? MovementModifiers.Identity;
            float h = mods.jumpHeightMultiplier, t = mods.airtimeMultiplier;
            jumpForceMultiplier = h / t;
            gravityMultiplier = h / (t * t);
            laneDamping = mods.overrideLaneDamping ? mods.laneDamping : 1f;
            if (!mods.Has(ThemeAbility.Punch)) punchTimer = 0f;
        }

        // Effective values.
        private float BaseGravity => 2f * jumpHeight / (timeToApex * timeToApex);   // h = g t^2 / 2
        private float RiseGravity => BaseGravity * gravityMultiplier;
        private float JumpVelocity => BaseGravity * timeToApex * jumpForceMultiplier;  // v = g t
        private float EffFallGravityMultiplier => fallGravityMultiplier * mods.fallGravityMultiplier;

        /// <summary>Seconds a normal jump spends in the air on this map (rise + fall; Zero-G's is much longer).</summary>
        public float JumpAirTime
        {
            get
            {
                float v = JumpVelocity, g = Mathf.Max(0.01f, RiseGravity);
                float apex = v * v / (2f * g);
                return v / g + Mathf.Sqrt(2f * apex / (g * Mathf.Max(0.01f, EffFallGravityMultiplier)));
            }
        }

        /// <summary>Seconds a jump spends in the air with no map modifiers (what the jump clip is timed for).</summary>
        public float NormalJumpAirTime => timeToApex * (1f + 1f / Mathf.Sqrt(Mathf.Max(0.01f, fallGravityMultiplier)));
        private float EffMaxFallSpeed => maxFallSpeed * mods.maxFallSpeedMultiplier;
        private float EffLaneChangeTime => laneChangeTime * mods.laneChangeTimeMultiplier;

        // =====================================================================
        // Movement pieces
        // =====================================================================

        private void TickTimers(float dt)
        {
            punchTimer = Mathf.Max(0f, punchTimer - dt);
            punchCooldownTimer = Mathf.Max(0f, punchCooldownTimer - dt);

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
                // Fast-fall. Remembered by the flag, so we slide the moment we land.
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
        /// laneDamping 1 = crisp, no overshoot. Ice lowers it and slows the spring, so the driver
        /// keeps sliding past the lane and wobbles back: you must steer earlier.
        /// </summary>
        private void UpdateLateral(float dt)
        {
            float target = LaneX(targetLane);
            float omega = 4.74f / EffLaneChangeTime;   // A critically damped spring reaches 95% at t = 4.74 / omega.
            int steps = Mathf.CeilToInt(dt / (1f / 240f));   // Sub-steps keep a stiff spring stable at low FPS.
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                float accel = omega * omega * (target - lateralPos) - 2f * laneDamping * omega * lateralVel;
                lateralVel += accel * h;
                lateralPos += lateralVel * h;
            }
        }

        /// <summary>
        /// Drone lift: no gravity, jumps or slides; vertical speed eases toward LiftHeight above the
        /// road (checked a little ahead too, so ramps and platforms are climbed early).
        /// </summary>
        private void LiftVertical()
        {
            jumpRequestTime = slideRequestTime = -99f;
            fastFalling = false;
            if (IsSliding) EndSlide();
            float ahead = ForwardSpeed * 0.35f;
            float road = Mathf.Max(RoadHeightAt(0f), RoadHeightAt(ahead));
            float target = road + EffLiftHeight;
            verticalVelocity = Mathf.Clamp((target - transform.position.y) * liftResponse, -liftMaxRise * 0.6f, liftMaxRise);
        }

        private float RoadHeightAt(float zAhead)
        {
            LayerMask mask = liftGroundMask.value != 0 ? liftGroundMask : groundMask;
            Vector3 origin = new Vector3(transform.position.x, transform.position.y + 0.5f, transform.position.z + zAhead);
            return Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 60f, mask, QueryTriggerInteraction.Ignore) ? hit.point.y : LastGroundY;
        }

        /// <summary>Keeps the controller on the surface when running down a wedge or over a crest.</summary>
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
            State = IsSliding ? PlayerState.Sliding : (IsGrounded ? PlayerState.Running : PlayerState.Jumping);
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
            // kerbs). While sliding that lift would push the short capsule up into DUCK signs.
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
        // Collisions, crash, respawn
        // =====================================================================

        /// <summary>Called by CharacterController.Move for every surface it touches.</summary>
        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (IsCrashed || hit.normal.y > 0.7f) return;   // Floors, ramps and obstacle tops are fine.
            if (!hit.collider.TryGetComponent(out Obstacle obstacle)) return;

            // A punch only saves you from a head-on hit with something punchable.
            bool headOn = Vector3.Dot(hit.normal, Vector3.back) >= headOnThreshold;
            if (headOn && IsPunching && obstacle is IPunchable p && p.CanBePunched) { p.Punch(Vector3.forward); return; }
            if (HitInterceptor != null && HitInterceptor(obstacle, hit.normal)) return;   // Power-up absorbed it.

            // Any other contact (head-on, side-swipe while changing lanes, bonk from below) ends the run.
            Crash(headOn ? obstacle.CrashReason : $"{obstacle.CrashReason} (side-swiped it)", hit.normal);
        }

        /// <summary>End the run. awayFromHit = direction to bounce the body (the hit surface's normal).</summary>
        public void Crash(string reason = "Unspecified delivery incident", Vector3? awayFromHit = null)
        {
            if (IsCrashed) return;
            Vector3 n = awayFromHit ?? Vector3.back;
            n.y = 0f;
            crashNormal = n.sqrMagnitude > 0.01f ? n.normalized : Vector3.back;
            State = PlayerState.Crashed;
            IsRunning = false;
            slideTimer = punchTimer = 0f;
            wipeoutPending = true;
            Crashed?.Invoke(reason);
        }

        /// <summary>Placeholder ragdoll: the body flies off as one rigid box with a spin.</summary>
        private void Wipeout()
        {
            if (visualRoot == null) return;
            if (visualBody == null) { visualRoot.localRotation = Quaternion.Euler(-80f, 0f, 25f); return; }

            cc.enabled = false;   // The run is over: nothing may pin the flung body.
            visualRoot.SetParent(null, true);
            visualRoot.position += Vector3.up * 0.15f + crashNormal * 0.3f;   // Start clear of the road and the obstacle.
            if (visualCollider != null) visualCollider.enabled = true;
            visualBody.isKinematic = false;
            StartCoroutine(FlingNextPhysicsStep());
        }

        /// <summary>A body that only just stopped being kinematic ignores velocity until the next physics step.</summary>
        private System.Collections.IEnumerator FlingNextPhysicsStep()
        {
            // Bounce off whatever we hit, pop up, and tumble.
            Vector3 v = crashNormal * (ForwardSpeed * wipeoutBounce + 2f) + Vector3.up * wipeoutUpImpulse;
            Vector3 spin = new Vector3(-wipeoutSpin, UnityEngine.Random.Range(-1f, 1f) * wipeoutSpin * 0.5f, UnityEngine.Random.Range(-1f, 1f) * wipeoutSpin);
            yield return new WaitForFixedUpdate();
            if (!IsCrashed || visualBody == null || visualBody.isKinematic) yield break;
            visualBody.linearVelocity = v;
            visualBody.angularVelocity = spin;
        }

        /// <summary>Un-crash and put the driver back on the road (revive item, tests).</summary>
        public void Respawn(Vector3 position, int lane = 0)
        {
            State = PlayerState.Running;
            wipeoutPending = false;
            verticalVelocity = 0f;
            lateralVel = 0f;
            fastFalling = false;
            slideTimer = punchTimer = punchCooldownTimer = 0f;
            jumpRequestTime = slideRequestTime = -99f;
            cc.enabled = true;
            SetColliderHeight(standHeight);
            targetLane = Mathf.Clamp(lane, -1, 1);
            Teleport(new Vector3(LaneX(targetLane), position.y, position.z));

            if (visualRoot != null)
            {
                if (visualBody != null) { visualBody.isKinematic = true; }
                if (visualCollider != null) visualCollider.enabled = false;
                visualRoot.SetParent(visualParent, false);
                visualRoot.localPosition = visualLocalPos;
                visualRoot.localRotation = Quaternion.identity;
                visualRoot.localScale = Vector3.one;
            }
            IsRunning = true;
        }

        /// <summary>Move instantly (respawn, floating-origin shift).</summary>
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

        /// <summary>
        /// Body pose on top of the animation. Lane change = a side-step: the body turns into the new lane, leans
        /// into the move and skips up off the road, all scaled by how fast it's crossing (peak mid-change, gone on
        /// arrival). Without a rigged model (greybox) the slide is also shown by squashing / pitching the body.
        /// </summary>
        private void UpdateVisual()
        {
            if (visualRoot == null) return;
            // -1..1: sideways speed against the lane spring's peak speed (~1.75 lane widths per change time).
            float side = Mathf.Clamp(lateralVel / (1.75f * laneWidth / laneChangeTime), -1f, 1f);
            float ease = Mathf.Sin(Mathf.Abs(side) * Mathf.PI * 0.5f);   // Snappy in, soft out.
            float yaw = Mathf.Sign(side) * ease * sideTurnAngle;
            float roll = -Mathf.Sign(side) * ease * maxLeanAngle;
            float skip = IsGrounded && !IsSliding ? ease * sideStepHop : 0f;

            float pitch = 0f;
            if (rigged) visualRoot.localScale = Vector3.one;   // The slide clip crouches; no squash.
            else
            {
                visualRoot.localScale = new Vector3(1f, cc.height / standHeight, 1f);
                pitch = IsSliding ? -20f : 0f;
            }
            float k = 1f - Mathf.Exp(-16f * Time.deltaTime);
            visualRoot.localRotation = Quaternion.Slerp(visualRoot.localRotation, Quaternion.Euler(pitch, yaw, roll), k);
            visualRoot.localPosition = Vector3.Lerp(visualRoot.localPosition, visualLocalPos + Vector3.up * skip, k);
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            for (int lane = -1; lane <= 1; lane++)
            {
                Vector3 p = new Vector3(LaneX(lane), transform.position.y + 0.05f, transform.position.z);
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
