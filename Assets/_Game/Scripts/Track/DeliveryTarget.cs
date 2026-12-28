using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// A House/Porch beside the road. Its trigger box (on this root, Pickup layer) reaches across the
    /// nearest outer lane. Run through it while carrying a package and the DeliveryCarrier throws one
    /// at the porch automatically (one delivery per house per spawn). When the package lands the
    /// house flashes gold, then white, then back.
    /// Pooled with its chunk: TrackSegment.OnSpawned calls ResetTarget().
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DeliveryTarget : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Header("Porch")]
        [Tooltip("Where thrown packages land.")]
        [SerializeField] private Transform landingPoint;

        [Header("Flash")]
        [SerializeField] private Renderer[] flashRenderers = new Renderer[0];
        [SerializeField] private Color flashColor = new Color(1f, 0.78f, 0.12f);
        [SerializeField, Min(0.05f)] private float flashDuration = 0.7f;

        private MaterialPropertyBlock block;
        private Color[] baseColors;
        private float flashTime = -1f;

        /// <summary>A throw is on its way (or has landed) for this spawn.</summary>
        public bool Served { get; private set; }
        public int PackagesReceived { get; private set; }
        public Vector3 LandingPoint => landingPoint != null ? landingPoint.position : transform.position;

        private void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            block = new MaterialPropertyBlock();
            baseColors = new Color[flashRenderers.Length];
            for (int i = 0; i < flashRenderers.Length; i++)
            {
                var m = flashRenderers[i] != null ? flashRenderers[i].sharedMaterial : null;
                baseColors[i] = m != null && m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.white;
            }
        }

        public void ResetTarget()
        {
            if (block == null) Awake();
            Served = false;
            flashTime = -1f;
            foreach (var r in flashRenderers) if (r != null) r.SetPropertyBlock(null);
        }

        private void OnTriggerStay(Collider other)   // Stay, not Enter: a package picked up inside the zone still gets delivered.
        {
            if (Served) return;
            var carrier = other.GetComponent<DeliveryCarrier>();
            if (carrier != null && carrier.TryDeliver(this)) Served = true;
        }

        /// <summary>Called by the carrier when the thrown package reaches the porch.</summary>
        public void ReceivePackage()
        {
            PackagesReceived++;
            flashTime = 0f;
        }

        private void Update()
        {
            if (flashTime < 0f) return;
            flashTime += Time.deltaTime;
            float u = flashTime / flashDuration;
            for (int i = 0; i < flashRenderers.Length; i++)
            {
                var r = flashRenderers[i];
                if (r == null) continue;
                if (u >= 1f) { r.SetPropertyBlock(null); continue; }
                Color c = u < 0.3f
                    ? Color.Lerp(flashColor, Color.white, u / 0.3f)
                    : Color.Lerp(Color.white, baseColors[i], (u - 0.3f) / 0.7f);
                block.SetColor(BaseColorId, c);
                r.SetPropertyBlock(block);
            }
            if (u >= 1f) flashTime = -1f;
        }
    }
}
