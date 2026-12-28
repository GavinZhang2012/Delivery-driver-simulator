using System;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Greybox Choice Tunnel: a special chunk with one gate per lane, each leading to a different map.
    /// The first gate the player runs through wins; ChoiceTunnel.MapChosen tells the run manager.
    /// Lives on a child of the chunk; pooled chunks are re-enabled on reuse, so OnEnable resets it.
    /// </summary>
    public class ChoiceTunnel : MonoBehaviour
    {
        /// <summary>Raised with the chosen map index (index into the run manager's Themes).</summary>
        public static event Action<int> MapChosen;

        public bool Used { get; private set; }

        private void OnEnable() => Used = false;

        /// <summary>Called by a ChoiceGate. Returns true if this choice counted.</summary>
        public bool Choose(int mapIndex)
        {
            if (Used) return false;
            Used = true;
            MapChosen?.Invoke(mapIndex);
            return true;
        }
    }
}
