using UnityEngine;
using UnityEngine.Audio;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// Player settings in PlayerPrefs: Master / SFX / Music volume (0..1) and Camera Shake on/off.
    /// Master drives AudioListener.volume. If an AudioMixer is registered (SettingsPanel's optional
    /// mixer field), all three are also pushed to its exposed parameters "MasterVolume", "SFXVolume"
    /// and "MusicVolume" in decibels. Code that plays sounds later can scale by SfxVolume / MusicVolume.
    /// </summary>
    public static class GameSettings
    {
        private const string MasterKey = "Settings_MasterVolume";
        private const string SfxKey = "Settings_SfxVolume";
        private const string MusicKey = "Settings_MusicVolume";
        private const string ShakeKey = "Settings_CameraShake";

        public static event System.Action Changed;

        private static AudioMixer mixer;

        public static float MasterVolume { get => PlayerPrefs.GetFloat(MasterKey, 1f); set => SetFloat(MasterKey, value); }
        public static float SfxVolume { get => PlayerPrefs.GetFloat(SfxKey, 1f); set => SetFloat(SfxKey, value); }
        public static float MusicVolume { get => PlayerPrefs.GetFloat(MusicKey, 0.8f); set => SetFloat(MusicKey, value); }
        public static bool CameraShake
        {
            get => PlayerPrefs.GetInt(ShakeKey, 1) != 0;
            set { PlayerPrefs.SetInt(ShakeKey, value ? 1 : 0); Apply(); }
        }

        public static void RegisterMixer(AudioMixer m) { mixer = m; Apply(); }

        private static void SetFloat(string key, float v)
        {
            PlayerPrefs.SetFloat(key, Mathf.Clamp01(v));
            Apply();
        }

        /// <summary>Pushes the saved values to the audio system. Safe to call any time.</summary>
        public static void Apply()
        {
            AudioListener.volume = MasterVolume;
            if (mixer != null)
            {
                mixer.SetFloat("MasterVolume", ToDb(MasterVolume));
                mixer.SetFloat("SFXVolume", ToDb(SfxVolume));
                mixer.SetFloat("MusicVolume", ToDb(MusicVolume));
            }
            Changed?.Invoke();
        }

        public static void Save() => PlayerPrefs.Save();

        private static float ToDb(float v) => v <= 0.0001f ? -80f : Mathf.Log10(v) * 20f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplyOnBoot() => Apply();
    }
}
