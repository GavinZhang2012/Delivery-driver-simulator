using System.Collections.Generic;
using UnityEngine;

namespace DeliveryDriver.Player
{
    /// <summary>
    /// Hides the courier's body (renderers only: the Animator keeps running, so he's mid-stride again the moment
    /// he reappears) for as long as ANY reason asks: the Zero-G plane, the Espresso car. Each reason switches
    /// itself on and off independently, so two at once never fight over it.
    /// </summary>
    [DisallowMultipleComponent]
    public class BodyVisibility : MonoBehaviour
    {
        [Tooltip("The courier's body (VisualRoot): every renderer under it is hidden.")]
        [SerializeField] private GameObject body;

        private readonly HashSet<string> reasons = new HashSet<string>();

        public bool Hidden => reasons.Count > 0;

        /// <summary>Hide (or stop hiding) the body for `reason` ("plane", "car").</summary>
        public void SetHidden(string reason, bool hidden)
        {
            bool was = Hidden;
            if (hidden) reasons.Add(reason); else reasons.Remove(reason);
            if (was != Hidden) Apply();
        }

        /// <summary>Everything visible again (crash, restart).</summary>
        public void ShowAll()
        {
            if (reasons.Count == 0) return;
            reasons.Clear();
            Apply();
        }

        private void Apply()
        {
            if (body == null) return;
            foreach (var r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = !Hidden;
        }
    }
}
