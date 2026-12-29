using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Priority Mystery Parcel: a spinning yellow "?" box. Run through it and the driver's
    /// PowerUpManager gets a random power-up. It's pooled with its chunk: picking it up only hides
    /// it, and TrackSegment.OnSpawned calls ResetParcel() when the chunk is laid again.
    /// The root holds the trigger (Pickup layer); only the child visual spins and bobs.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class MysteryParcel : MonoBehaviour
    {
        [Header("Look")]
        [SerializeField] private Transform visual;
        [SerializeField] private float spinSpeed = 140f;
        [SerializeField, Min(0f)] private float bobHeight = 0.18f;
        [SerializeField, Min(0f)] private float bobSpeed = 2.6f;

        private Collider trigger;
        private Vector3 visualBase;
        private float phase;

        public bool IsCollected { get; private set; }
        /// <summary>What the last pickup gave (for HUD / tests).</summary>
        public PowerUpType LastGiven { get; private set; }

        private void Awake()
        {
            trigger = GetComponent<Collider>();
            trigger.isTrigger = true;
            if (visual != null) visualBase = visual.localPosition;
            phase = Random.value * 10f;
        }

        public void ResetParcel()
        {
            if (trigger == null) Awake();
            IsCollected = false;
            trigger.enabled = true;
            if (visual != null) visual.gameObject.SetActive(true);
        }

        private void Update()
        {
            if (IsCollected || visual == null) return;
            float t = Time.time + phase;
            visual.localRotation = Quaternion.Euler(0f, t * spinSpeed, 0f);
            visual.localPosition = visualBase + Vector3.up * (Mathf.Sin(t * bobSpeed) * bobHeight);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (IsCollected || !other.TryGetComponent(out PowerUpManager powerUps)) return;
            if (other.TryGetComponent(out PlayerController pc) && pc.IsCrashed) return;
            IsCollected = true;
            trigger.enabled = false;
            if (visual != null) visual.gameObject.SetActive(false);
            LastGiven = powerUps.ActivateRandom();
        }
    }
}
