using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryDriver.Core
{
    /// <summary>
    /// One place to find and tweak the scene's look: the golden-hour Sun and the Global Volume
    /// (ACES tonemapping, contrast / saturation, bloom). Pure references for the Inspector: click a field
    /// to jump to the object, or edit the Volume Profile asset (Settings/DM_GoldenHour.asset) right here.
    /// Fog is per map on each TrackTheme (DevRunManager applies it). Nothing in here runs at play time.
    /// </summary>
    public class LightingRig : MonoBehaviour
    {
        [Tooltip("Golden-hour directional light: rotation X = sun height (18 = low, long shadows), Y = angle across the lanes.")]
        public Light sun;
        [Tooltip("Global post-processing volume. Its profile holds Tonemapping (ACES), Color Adjustments and Bloom.")]
        public Volume globalVolume;
        [Tooltip("The profile asset on the Global Volume (edit its overrides here).")]
        public VolumeProfile profile;
    }
}
