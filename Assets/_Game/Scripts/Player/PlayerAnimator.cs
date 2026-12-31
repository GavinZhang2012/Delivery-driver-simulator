using UnityEngine;

namespace DeliveryDriver.Player
{
    /// <summary>
    /// Poses the courier from what the player is doing. The clips (Art/Character/Animations/Anim_&lt;state&gt;.fbx,
    /// Mixamo, imported Generic) are states of the Courier controller the Dev Map builder makes; nothing here
    /// moves the player: PlayerController does, and turns / leans the whole body for lane changes.
    ///
    ///   Kick    the map's punch (E on Main Street), played fast as one hit
    ///   Hang    hanging from the drone (Express Drone Lift): Jump To Hang, played once, holding the hang
    ///   Slide   while sliding
    ///   Board   on the snowboard (Frostbite)
    ///   Jump    in the air, stretched to the map's airtime (Zero-G's floaty jumps play it slower)
    ///   Run     otherwise, faster as the run speeds up
    ///   Idle    the menu and the level intro (Showcase), on unscaled time: the run is frozen behind the menu
    ///
    /// Priority runs top to bottom. A crash freezes the pose for the wipeout tumble.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerAnimator : MonoBehaviour
    {
        public enum Pose { Run, Slide, Jump, Kick, Board, Idle, Hang }

        [SerializeField] private Animator animator;
        [SerializeField] private PlayerController player;
        [SerializeField] private MapAbilities abilities;
        [SerializeField] private PowerUpManager powerUps;

        [Header("Playback speed")]
        [Tooltip("Run cycle speed at the start of a run, and at top speed.")]
        [SerializeField] private float runSpeedAtStart = 1f;
        [SerializeField] private float runSpeedAtMax = 1.4f;
        [Tooltip("The slide clip is 1.6 s; the slide itself ~0.7 s.")]
        [SerializeField] private float slideSpeed = 2f;
        [Tooltip("The MMA kick is 1.6 s: played fast, it's one quick hit (~0.65 s).")]
        [SerializeField] private float kickSpeed = 2.5f;
        [Tooltip("Jump clip speed for a normal-length jump; longer airtime (Zero-G) slows it to match.")]
        [SerializeField] private float jumpSpeed = 1f;
        [SerializeField] private float boardSpeed = 1f;
        [SerializeField] private float idleSpeed = 1f;
        [Tooltip("Jump To Hang (2 s): grabbing the drone. Plays once and holds the hang.")]
        [SerializeField] private float hangSpeed = 1.3f;
        [SerializeField, Min(0f)] private float blendTime = 0.12f;

        private static readonly int[] Hashes =
        {
            Animator.StringToHash("Run"), Animator.StringToHash("Slide"), Animator.StringToHash("Jump"),
            Animator.StringToHash("Kick"), Animator.StringToHash("Board"), Animator.StringToHash("Idle"),
            Animator.StringToHash("Hang"),
        };

        private Pose current = Pose.Run;
        private bool hasPose;            // False = nothing played yet / hand back to the run: the next Update picks.
        private bool showcase;
        private float kickUntil;
        private float jumpRate = 1f;     // The jump clip speed for the jump in progress.

        public Pose Current => current;

        private void Reset()
        {
            animator = GetComponentInChildren<Animator>();
            player = GetComponent<PlayerController>();
            abilities = GetComponent<MapAbilities>();
            powerUps = GetComponent<PowerUpManager>();
        }

        private void OnEnable()
        {
            if (player == null) return;
            player.Punched += OnKick;
            player.Jumped += OnJump;
            player.SlideStarted += OnSlide;
        }

        private void OnDisable()
        {
            if (player == null) return;
            player.Punched -= OnKick;
            player.Jumped -= OnJump;
            player.SlideStarted -= OnSlide;
        }

        // ------------------------------------------------------------------ events: restart the clip

        private void OnKick()
        {
            kickUntil = Time.time + ClipLength(Pose.Kick, 1.6f) / kickSpeed;
            Play(Pose.Kick, restart: true);
        }

        private void OnJump()
        {
            if (Boarding || Hanging) return;
            jumpRate = JumpRate();
            Play(Pose.Jump, restart: true);
        }

        private void OnSlide() => Play(Pose.Slide, restart: true);

        // ------------------------------------------------------------------ the menu

        /// <summary>
        /// On: the menu / level intro pose (Idle, unscaled time); restart = from its first frame.
        /// Off: hands the body back to the run (normal time; Run cross-fades in on the next frame).
        /// </summary>
        public void Showcase(bool on, bool restart = false)
        {
            if (animator == null) return;
            if (on)
            {
                animator.updateMode = AnimatorUpdateMode.UnscaledTime;
                animator.speed = idleSpeed;
                if (restart || !showcase) Play(Pose.Idle, restart, restart ? 0.15f : 0f);
            }
            else if (showcase)
            {
                animator.updateMode = AnimatorUpdateMode.Normal;
                hasPose = false;
            }
            showcase = on;
        }

        // ------------------------------------------------------------------ per frame

        private bool Boarding => abilities != null && abilities.OnSnowboard;
        /// <summary>The drone has him (Express Drone Lift): hang from it. When it lets go he falls, and the jump clip plays.</summary>
        private bool Hanging => powerUps != null && powerUps.IsActive(PowerUpType.ExpressDroneLift);

        private void Update()
        {
            if (animator == null || player == null || showcase) return;
            if (player.IsCrashed) { animator.speed = 0f; return; }

            Pose want = Time.time < kickUntil ? Pose.Kick
                : Hanging ? Pose.Hang
                : player.IsSliding ? Pose.Slide
                : Boarding ? Pose.Board
                : !player.IsGrounded ? Pose.Jump
                : Pose.Run;
            if (want == Pose.Jump && current != Pose.Jump) jumpRate = JumpRate();   // Ran off an edge / launched.
            Play(want, restart: false);
            animator.speed = SpeedOf(current);
        }

        private float SpeedOf(Pose pose) => pose switch
        {
            Pose.Run => Mathf.Lerp(runSpeedAtStart, runSpeedAtMax, player.SpeedNormalized),
            Pose.Slide => slideSpeed,
            Pose.Kick => kickSpeed,
            Pose.Jump => jumpRate,
            Pose.Board => boardSpeed,
            Pose.Hang => hangSpeed,
            _ => idleSpeed,
        };

        /// <summary>The jump clip spans this map's airtime: x1 on normal gravity, slower the longer you float.</summary>
        private float JumpRate()
        {
            float normal = player.NormalJumpAirTime, now = player.JumpAirTime;
            return now > 0.01f ? jumpSpeed * Mathf.Clamp(normal / now, 0.25f, 2f) : jumpSpeed;
        }

        /// <summary>Cross-fades to a pose; restart = from its first frame even if it's already playing.</summary>
        private void Play(Pose pose, bool restart, float fade = -1f)
        {
            if (animator == null || (!restart && hasPose && pose == current)) return;
            int hash = Hashes[(int)pose];
            if (!animator.HasState(0, hash)) return;   // Clip missing: keep the current pose.
            animator.CrossFadeInFixedTime(hash, fade < 0f ? blendTime : fade, 0, 0f);
            current = pose;
            hasPose = true;
        }

        private float ClipLength(Pose pose, float fallback)
        {
            var rac = animator != null ? animator.runtimeAnimatorController : null;
            if (rac == null) return fallback;
            string name = pose.ToString();
            foreach (var c in rac.animationClips)
                if (c != null && c.name == name) return c.length;
            return fallback;
        }
    }
}
