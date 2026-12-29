using System;
using DeliveryDriver.Player;
using DeliveryDriver.Track;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeliveryDriver.Core
{
    /// <summary>Every sound hook the game fires. The AudioManager's SFX list has one slot per value.</summary>
    public enum SfxHook
    {
        LaneSwitch, Jump, Slide, PackageDelivery, ObstacleSmash,
        PowerUpPickup, ShieldBreak, CrashGameOver, ButtonClick, UpgradeBuy,
    }

    /// <summary>
    /// Music + SFX in one place, listening to events the game already fires. It never calls into
    /// movement, physics or spawning; it only subscribes:
    ///
    ///   LaneSwitch / Jump / Slide     PlayerController.LaneChanged / Jumped / SlideStarted
    ///   PackageDelivery               DeliveryCarrier.PackageDelivered
    ///   ObstacleSmash                 PowerUpManager.ObstacleShattered, BreakableBarrier.AnyBroken (punch)
    ///   PowerUpPickup / ShieldBreak   PowerUpManager.PowerUpStarted / ShieldPopped
    ///   CrashGameOver                 PlayerController.Crashed
    ///   ButtonClick                   every uGUI Button (Start Shift, Retry, Pause, menus...) and the
    ///                                 keyboard Start / Pause / Resume (GameFlow state changes), once per frame
    ///   UpgradeBuy                    UpgradeManager.Purchased (the shop's Buy buttons skip ButtonClick)
    ///
    /// Two AudioSources: Music (looping; the current TrackTheme's music, else defaultMusic) and SFX
    /// (PlayOneShot). Repetitive hooks (lane, jump, slide, delivery) get a random pitch ±pitchVariation,
    /// played on a few small pitched voices so the variation never bends a sound that's still ringing.
    /// Empty slots are skipped silently. Volumes come from GameSettings (Master = AudioListener.volume,
    /// SFX and Music scale the two sources) and update live when the sliders move.
    ///
    /// Survives scene reloads (Retry / Quit to Menu reload the scene) so music doesn't restart and the
    /// click isn't cut off; a duplicate in the reloaded scene removes itself and the survivor re-binds.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class AudioManager : MonoBehaviour
    {
        [Serializable]
        public class SfxSlot
        {
            [HideInInspector] public string name;
            public SfxHook hook;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 1f;
            [Tooltip("Random pitch ±pitchVariation each time (keeps repeated sounds from sounding robotic).")]
            public bool randomizePitch;
        }

        public static AudioManager Instance { get; private set; }

        [Header("Sources")]
        [SerializeField] private AudioSource musicSource;
        [SerializeField] private AudioSource sfxSource;

        [Header("Music")]
        [Tooltip("Plays when the current map has no music of its own (TrackTheme > Audio > Music).")]
        [SerializeField] private AudioClip defaultMusic;
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.6f;
        [Tooltip("Music volume multiplier while paused.")]
        [SerializeField, Range(0f, 1f)] private float pausedMusicDuck = 0.4f;

        [Header("SFX (one slot per hook)")]
        [SerializeField] private SfxSlot[] sfx = new SfxSlot[0];
        [SerializeField, Range(0f, 0.3f)] private float pitchVariation = 0.08f;
        [SerializeField, Range(1, 8)] private int pitchedVoices = 4;

        private readonly int[] fireCounts = new int[HookCount];
        private AudioSource[] voices;
        private int nextVoice;
        private int lastClickFrame = -1;
        private PlayerController player;
        private PowerUpManager powerUps;
        private DeliveryCarrier carrier;
        private GameFlow flow;
        private AudioClip currentMusic;
        private bool musicDucked;

        public static int HookCount => Enum.GetValues(typeof(SfxHook)).Length;
        /// <summary>Times each hook fired since boot (counted even when its slot has no clip).</summary>
        public int FireCount(SfxHook hook) => fireCounts[(int)hook];
        public SfxHook? LastHook { get; private set; }
        public AudioClip ClipFor(SfxHook hook) => Slot(hook)?.clip;
        public AudioClip CurrentMusic => currentMusic;
        public float SfxSourceVolume => sfxSource != null ? sfxSource.volume : 0f;
        public float MusicSourceVolume => musicSource != null ? musicSource.volume : 0f;

        // =====================================================================
        // Lifecycle
        // =====================================================================

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            if (transform.parent != null) transform.SetParent(null);
            DontDestroyOnLoad(gameObject);

            if (musicSource == null) musicSource = gameObject.AddComponent<AudioSource>();
            if (sfxSource == null) sfxSource = gameObject.AddComponent<AudioSource>();
            musicSource.loop = true;
            musicSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.playOnAwake = false;
            voices = new AudioSource[pitchedVoices];
            for (int i = 0; i < voices.Length; i++)
            {
                voices[i] = gameObject.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
            }
            EnsureSlots();
            ApplyVolumes();
        }

        private void OnEnable()
        {
            if (Instance != this) return;
            GameSettings.Changed += ApplyVolumes;
            SceneManager.sceneLoaded += OnSceneLoaded;
            BreakableBarrier.AnyBroken += OnBarrierBroken;
            UpgradeManager.Purchased += OnPurchased;
        }

        private void OnDisable()
        {
            if (Instance != this) return;
            GameSettings.Changed -= ApplyVolumes;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            BreakableBarrier.AnyBroken -= OnBarrierBroken;
            UpgradeManager.Purchased -= OnPurchased;
            Unbind();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            if (Instance == this) Bind();
        }

        private void OnSceneLoaded(Scene _, LoadSceneMode __) => Bind();

        private void OnValidate() => EnsureSlots();

        /// <summary>Exactly one slot per hook, in enum order (repetitive ones pitch-randomized by default).</summary>
        private void EnsureSlots()
        {
            int n = HookCount;
            if (sfx != null && sfx.Length == n) { for (int i = 0; i < n; i++) if (sfx[i] != null) { sfx[i].hook = (SfxHook)i; sfx[i].name = ((SfxHook)i).ToString(); } return; }
            var old = sfx ?? new SfxSlot[0];
            sfx = new SfxSlot[n];
            for (int i = 0; i < n; i++)
            {
                var h = (SfxHook)i;
                sfx[i] = Array.Find(old, s => s != null && s.hook == h) ?? new SfxSlot
                {
                    hook = h,
                    randomizePitch = h == SfxHook.LaneSwitch || h == SfxHook.Jump || h == SfxHook.Slide || h == SfxHook.PackageDelivery,
                };
                sfx[i].name = h.ToString();
            }
        }

        private SfxSlot Slot(SfxHook hook)
        {
            int i = (int)hook;
            return sfx != null && i < sfx.Length ? sfx[i] : null;
        }

        // =====================================================================
        // Binding to the scene's objects (again after every reload)
        // =====================================================================

        private void Bind()
        {
            Unbind();
            var run = FindAnyObjectByType<DevRunManager>();
            player = run != null ? run.Player : FindAnyObjectByType<PlayerController>();
            if (player != null)
            {
                player.LaneChanged += OnLane;
                player.Jumped += OnJump;
                player.SlideStarted += OnSlide;
                player.Crashed += OnCrash;
                powerUps = player.GetComponent<PowerUpManager>();
                carrier = player.GetComponent<DeliveryCarrier>();
            }
            if (powerUps != null)
            {
                powerUps.PowerUpStarted += OnPowerUp;
                powerUps.ShieldPopped += OnShield;
                powerUps.ObstacleShattered += OnShattered;
            }
            if (carrier != null) carrier.PackageDelivered += OnDelivered;
            flow = FindAnyObjectByType<GameFlow>();
            if (flow != null) { flow.StateChanged += OnFlowState; prevState = flow.Current; }

            foreach (var b in FindObjectsByType<Button>(FindObjectsInactive.Include))
            {
                if (b.name == "BuyButton") continue;   // The shop plays UpgradeBuy instead.
                b.onClick.RemoveListener(OnButton);
                b.onClick.AddListener(OnButton);
            }
            UpdateMusic(force: true);
        }

        private void Unbind()
        {
            if (player != null)
            {
                player.LaneChanged -= OnLane;
                player.Jumped -= OnJump;
                player.SlideStarted -= OnSlide;
                player.Crashed -= OnCrash;
            }
            if (powerUps != null)
            {
                powerUps.PowerUpStarted -= OnPowerUp;
                powerUps.ShieldPopped -= OnShield;
                powerUps.ObstacleShattered -= OnShattered;
            }
            if (carrier != null) carrier.PackageDelivered -= OnDelivered;
            if (flow != null) flow.StateChanged -= OnFlowState;
            player = null; powerUps = null; carrier = null; flow = null;
        }

        private void OnLane(int _) => Play(SfxHook.LaneSwitch);
        private void OnJump() => Play(SfxHook.Jump);
        private void OnSlide() => Play(SfxHook.Slide);
        private void OnCrash(string _) => Play(SfxHook.CrashGameOver);
        private void OnDelivered(DeliveryTarget _) => Play(SfxHook.PackageDelivery);
        private void OnPowerUp(PowerUpType _) => Play(SfxHook.PowerUpPickup);
        private void OnShield() => Play(SfxHook.ShieldBreak);
        private void OnShattered(Obstacle _) => Play(SfxHook.ObstacleSmash);
        private void OnBarrierBroken(BreakableBarrier _) => Play(SfxHook.ObstacleSmash);
        private void OnPurchased(UpgradeType _) => Play(SfxHook.UpgradeBuy);
        private void OnButton() => Click();

        /// <summary>Keyboard Start Shift (Enter) / Pause (Esc, P) / Resume click too; a button press the same frame doesn't double it.</summary>
        private void OnFlowState(GameFlow.State s)
        {
            bool click = (s == GameFlow.State.Running && (prevState == GameFlow.State.Title || prevState == GameFlow.State.Paused))
                         || (s == GameFlow.State.Paused && prevState == GameFlow.State.Running);
            prevState = s;
            if (click) Click();
        }

        private GameFlow.State prevState;

        private void Click()
        {
            if (lastClickFrame == Time.frameCount) return;
            lastClickFrame = Time.frameCount;
            Play(SfxHook.ButtonClick);
        }

        // =====================================================================
        // Playing
        // =====================================================================

        /// <summary>Fire a hook. Always counted; plays only if its slot has a clip (empty = silent, no warnings).</summary>
        public void Play(SfxHook hook)
        {
            fireCounts[(int)hook]++;
            LastHook = hook;
            var slot = Slot(hook);
            if (slot == null || slot.clip == null || sfxSource == null) return;
            if (slot.randomizePitch && voices != null && voices.Length > 0)
            {
                var v = voices[nextVoice];
                nextVoice = (nextVoice + 1) % voices.Length;
                v.pitch = 1f + UnityEngine.Random.Range(-pitchVariation, pitchVariation);
                v.volume = sfxSource.volume;
                v.PlayOneShot(slot.clip, slot.volume);
            }
            else sfxSource.PlayOneShot(slot.clip, slot.volume);
        }

        private void Update()
        {
            UpdateMusic(force: false);
            bool duck = flow != null && flow.Current == GameFlow.State.Paused;
            if (duck != musicDucked) { musicDucked = duck; ApplyVolumes(); }
        }

        /// <summary>Switch tracks when the map's music changes (map switch, scene reload).</summary>
        private void UpdateMusic(bool force)
        {
            if (musicSource == null) return;
            var theme = player != null ? player.CurrentTheme : null;
            AudioClip want = theme != null && theme.music != null ? theme.music : defaultMusic;
            if (!force && want == currentMusic) return;
            if (want == currentMusic && (want == null || musicSource.isPlaying)) return;
            currentMusic = want;
            musicSource.Stop();
            musicSource.clip = want;
            if (want != null) musicSource.Play();
        }

        /// <summary>Master goes through AudioListener.volume (GameSettings); SFX and Music scale their sources.</summary>
        private void ApplyVolumes()
        {
            if (sfxSource != null) sfxSource.volume = GameSettings.SfxVolume;
            if (voices != null) foreach (var v in voices) if (v != null) v.volume = GameSettings.SfxVolume;
            if (musicSource != null) musicSource.volume = GameSettings.MusicVolume * musicVolume * (musicDucked ? pausedMusicDuck : 1f);
        }

        /// <summary>One line per hook: fired count and whether a clip is assigned (bots, Stage Tester).</summary>
        public string Summary()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < HookCount; i++)
            {
                var h = (SfxHook)i;
                sb.Append(h).Append(' ').Append(fireCounts[i]).Append(ClipFor(h) != null ? "" : " (no clip)");
                if (i < HookCount - 1) sb.Append(", ");
            }
            return sb.ToString();
        }
    }
}
