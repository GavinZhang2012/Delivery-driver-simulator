using UnityEngine;

namespace DeliveryDriver.Player
{
    /// <summary>
    /// Plays the courier's Mixamo clips (Art/Character/Animations, states built by the Dev Map builder) from what
    /// the player is doing. Priority: Punch (Main Street E) > Slide > Board (Frostbite E) > Jump (in the air) > Run.
    /// The clips never move the player: PlayerController does, the Animator only poses the body.
    /// Lane changes are not a clip: PlayerController turns and leans the whole body (see UpdateVisual).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerAnimator : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private PlayerController player;
        [SerializeField] private MapAbilities abilities;

        [Header("Playback speed")]
        [Tooltip("Run cycle speed at the start of a run, and at top speed.")]
        [SerializeField] private float runSpeedAtStart = 1f;
        [SerializeField] private float runSpeedAtMax = 1.4f;
        [Tooltip("The slide clip is 1.6 s; the slide itself ~0.7 s.")]
        [SerializeField] private float slideSpeed = 2f;
        [Tooltip("The knee + punch combo is 2.7 s: played fast, it's one quick flying hit.")]
        [SerializeField] private float punchSpeed = 2.4f;
        [SerializeField] private float jumpSpeed = 1f;
        [SerializeField] private float boardSpeed = 1f;
        [SerializeField, Min(0f)] private float blendTime = 0.12f;

        private string current;
        private float punchUntil;

        private bool Boarding => abilities != null && abilities.OnSnowboard;

        private void Reset()
        {
            animator = GetComponentInChildren<Animator>();
            player = GetComponent<PlayerController>();
            abilities = GetComponent<MapAbilities>();
        }

        private void OnEnable()
        {
            if (player == null) return;
            player.Punched += OnPunched;
            player.Jumped += OnJumped;
            player.SlideStarted += OnSlide;
        }

        private void OnDisable()
        {
            if (player == null) return;
            player.Punched -= OnPunched;
            player.Jumped -= OnJumped;
            player.SlideStarted -= OnSlide;
        }

        private void OnPunched()
        {
            punchUntil = Time.time + ClipLength("Punch", 2.7f) / punchSpeed;
            Play("Punch", true);
        }

        private void OnJumped() { if (!Boarding) Play("Jump", true); }
        private void OnSlide() => Play("Slide", true);

        private void Update()
        {
            if (animator == null || player == null) return;
            if (player.IsCrashed) { animator.speed = 0f; return; }   // Freeze the pose for the wipeout tumble.

            string want = Time.time < punchUntil ? "Punch"
                : player.IsSliding ? "Slide"
                : Boarding ? "Board"
                : !player.IsGrounded ? "Jump"
                : "Run";
            if (want != current) Play(want, false);
            animator.speed = SpeedOf(current);
        }

        private float SpeedOf(string state) => state switch
        {
            "Run" => Mathf.Lerp(runSpeedAtStart, runSpeedAtMax, player.SpeedNormalized),
            "Slide" => slideSpeed,
            "Punch" => punchSpeed,
            "Jump" => jumpSpeed,
            "Board" => boardSpeed,
            _ => 1f,
        };

        /// <summary>Cross-fades to a state; restart = from its first frame even if it's already playing.</summary>
        private void Play(string state, bool restart)
        {
            if (animator == null || (!restart && state == current)) return;
            animator.CrossFadeInFixedTime(state, blendTime, 0, 0f);
            current = state;
        }

        private float ClipLength(string state, float fallback)
        {
            var rac = animator != null ? animator.runtimeAnimatorController : null;
            if (rac == null) return fallback;
            foreach (var c in rac.animationClips)
                if (c != null && c.name == state) return c.length;
            return fallback;
        }
    }
}
