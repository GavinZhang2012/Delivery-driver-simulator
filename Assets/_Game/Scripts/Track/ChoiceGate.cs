using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>One lane's trigger inside a ChoiceTunnel (Pickup layer, trigger collider).</summary>
    [RequireComponent(typeof(Collider))]
    public class ChoiceGate : MonoBehaviour
    {
        [Tooltip("Map this gate leads to (index into DevRunManager > Themes).")]
        [SerializeField, Min(0)] private int mapIndex;

        private ChoiceTunnel tunnel;

        public int MapIndex => mapIndex;

        private void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            tunnel = GetComponentInParent<ChoiceTunnel>(true);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (tunnel == null) return;
            var player = other.GetComponent<PlayerController>();
            if (player != null && !player.IsCrashed) tunnel.Choose(mapIndex);
        }
    }
}
