using System;
using DeliveryDriver.Core;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Main Street barrier: too tall to jump, too low to slide, spans every lane. Punch it or crash.
    /// Breaking only switches it off (no Destroy), so a chunk pool can ResetBarrier() and reuse it.
    /// </summary>
    public class BreakableBarrier : Obstacle, IPunchable
    {
        [Header("Breakable")]
        [Tooltip("Hidden when broken. Defaults to this object's renderers.")]
        [SerializeField] private Renderer[] visuals;

        private Collider col;

        public override ThemeAbility RequiredAbility => ThemeAbility.Punch;

        public bool IsBroken { get; private set; }
        public bool CanBePunched => !IsBroken;
        public event Action<BreakableBarrier> Broken;
        /// <summary>Any barrier anywhere broke (camera shake, sounds). Listeners unsubscribe in OnDisable.</summary>
        public static event Action<BreakableBarrier> AnyBroken;

        private void Awake()
        {
            col = GetComponent<Collider>();
            if (visuals == null || visuals.Length == 0) visuals = GetComponentsInChildren<Renderer>();
        }

        public void Punch(Vector3 hitDirection)
        {
            if (IsBroken) return;
            IsBroken = true;
            col.enabled = false;
            foreach (var r in visuals) r.enabled = false;
            Broken?.Invoke(this);
            AnyBroken?.Invoke(this);
            // Later: pooled debris burst + "POW" decal.
        }

        public void ResetBarrier()
        {
            IsBroken = false;
            col.enabled = true;
            foreach (var r in visuals) r.enabled = true;
        }
    }
}
