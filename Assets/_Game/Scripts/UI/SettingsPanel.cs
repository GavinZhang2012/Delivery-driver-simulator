using DeliveryDriver.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// Settings (uGUI + TextMeshPro), opened from the Title Overlay or the Pause Menu:
    /// Master / SFX / Music volume sliders, a Camera Shake toggle and a read-only controls legend.
    /// Values live in GameSettings (PlayerPrefs) and apply as you drag. Esc or Back closes it and
    /// returns to whichever screen opened it.
    /// </summary>
    public class SettingsPanel : MonoBehaviour
    {
        [Header("Panel")]
        [SerializeField] private GameObject panel;
        [SerializeField] private Slider masterSlider;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private Slider musicSlider;
        [SerializeField] private TMP_Text masterValue;
        [SerializeField] private TMP_Text sfxValue;
        [SerializeField] private TMP_Text musicValue;
        [SerializeField] private Toggle shakeToggle;
        [SerializeField] private TMP_Text controlsText;
        [SerializeField] private Button backButton;

        [Header("Audio (optional)")]
        [Tooltip("If set, MasterVolume / SFXVolume / MusicVolume exposed parameters are driven too (dB).")]
        [SerializeField] private AudioMixer mixer;

        public const string ControlsLegend =
            "<b>A / D</b>  or  <b>Left / Right</b><pos=42%>Switch lanes\n" +
            "<b>W / Up / Space</b><pos=42%>Jump\n" +
            "<b>S / Down</b><pos=42%>Slide  (in the air: fast-fall)\n" +
            "<b>E</b><pos=42%>Map gear: punch (Main Street), snowboard 3 s (Frostbite),\n" +
            "<pos=42%>rocket off a launch pad (Zero-G). F / Click also punch\n" +
            "<b>Esc / P</b><pos=42%>Pause";

        private GameObject returnTo;
        public bool IsOpen => panel != null && panel.activeSelf;

        private void Awake()
        {
            if (mixer != null) GameSettings.RegisterMixer(mixer);
            if (controlsText != null) controlsText.text = ControlsLegend;
            Hook(masterSlider, v => { GameSettings.MasterVolume = v; Refresh(); });
            Hook(sfxSlider, v => { GameSettings.SfxVolume = v; Refresh(); });
            Hook(musicSlider, v => { GameSettings.MusicVolume = v; Refresh(); });
            if (shakeToggle != null) shakeToggle.onValueChanged.AddListener(on => GameSettings.CameraShake = on);
            RunHUD.Hook(backButton, Close);
            if (panel != null) panel.SetActive(false);
        }

        private static void Hook(Slider s, UnityEngine.Events.UnityAction<float> a) { if (s != null) s.onValueChanged.AddListener(a); }

        /// <summary>Show the panel; <paramref name="hide"/> (the title or pause box) comes back on Close.</summary>
        public void Open(GameObject hide)
        {
            returnTo = hide;
            if (returnTo != null) returnTo.SetActive(false);
            if (masterSlider != null) masterSlider.SetValueWithoutNotify(GameSettings.MasterVolume);
            if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(GameSettings.SfxVolume);
            if (musicSlider != null) musicSlider.SetValueWithoutNotify(GameSettings.MusicVolume);
            if (shakeToggle != null) shakeToggle.SetIsOnWithoutNotify(GameSettings.CameraShake);
            Refresh();
            panel.SetActive(true);
            GameFlow.OverlayOpen = true;
        }

        public void Close()
        {
            if (!IsOpen) return;
            GameSettings.Save();
            panel.SetActive(false);
            if (returnTo != null) returnTo.SetActive(true);
            returnTo = null;
            GameFlow.OverlayOpen = false;
        }

        private void Refresh()
        {
            if (masterValue != null) masterValue.text = $"{GameSettings.MasterVolume * 100f:0}%";
            if (sfxValue != null) sfxValue.text = $"{GameSettings.SfxVolume * 100f:0}%";
            if (musicValue != null) musicValue.text = $"{GameSettings.MusicVolume * 100f:0}%";
        }

        private void Update()
        {
            if (IsOpen && GameInput.PausePressed) Close();
        }

        private void OnDisable() { if (IsOpen) GameFlow.OverlayOpen = false; }
    }
}
