using DeliveryDriver.Player;
using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// A house beside the road. Houses line the whole street (6 styles, muted colours: DevMapBuilder.Houses);
    /// most want nothing. When the DeliveryDirector makes one the address of a package its porch pad, door
    /// and windows light up GOLD and its trigger zone switches on. Pass it in any lane while carrying the
    /// package and the DeliveryCarrier throws it to the porch. When it lands those parts flash gold, then
    /// white, and go back to normal (it doesn't need anything any more).
    /// Pooled with its chunk: TrackSegment.OnSpawned calls ResetTarget().
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DeliveryTarget : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Header("Porch")]
        [Tooltip("Where thrown packages land.")]
        [SerializeField] private Transform landingPoint;
        [Tooltip("Lilac band across the road, shown only while this house is waiting for a package.")]
        [SerializeField] private GameObject dropZone;

        [Header("Look (parallel arrays: renderer i uses material i)")]
        [SerializeField] private Renderer[] flashRenderers = new Renderer[0];
        [Tooltip("Waiting for a package (gold porch / door / windows).")]
        [SerializeField] private Material[] targetMaterials = new Material[0];
        [Tooltip("Doesn't need a package (normal look).")]
        [SerializeField] private Material[] plainMaterials = new Material[0];

        [Header("Flash")]
        [SerializeField] private Color flashColor = new Color(1f, 0.78f, 0.12f);
        [SerializeField, Min(0.05f)] private float flashDuration = 0.7f;

        private MaterialPropertyBlock block;
        private Collider zone;
        private float flashTime = -1f;

        /// <summary>A throw is on its way (or has landed) for this spawn.</summary>
        public bool Served { get; private set; }
        /// <summary>This house is waiting for one of the player's packages (set by the DeliveryDirector).</summary>
        public bool IsTarget { get; private set; }
        /// <summary>Free to be picked as a new address.</summary>
        public bool IsAvailable => !IsTarget && !Served;
        /// <summary>-1 = left of the road, +1 = right.</summary>
        public int Side => transform.position.x < 0f ? -1 : 1;
        public int PackagesReceived { get; private set; }
        /// <summary>Packages this address is waiting for: 1, or 2 for a double order.</summary>
        public int PackagesWanted { get; private set; } = 1;
        /// <summary>Packages already thrown at this address this spawn.</summary>
        public int PackagesThrown { get; private set; }

        [Tooltip("Gap between the throws of a double order, so the two boxes don't overlap.")]
        [SerializeField, Min(0f)] private float throwGap = 0.15f;
        private float lastThrowTime = -100f;
        public Vector3 LandingPoint => landingPoint != null ? landingPoint.position : transform.position;

        /// <summary>World z where the porch zone ends: once the player is past this, the delivery is missed.</summary>
        public float ZoneEndZ
        {
            get
            {
                // Pure transform maths: physics bounds can lag a frame behind on freshly re-pooled chunks.
                if (!(zone is BoxCollider box)) return transform.position.z;
                return transform.TransformPoint(box.center).z + box.size.z * 0.5f * Mathf.Abs(transform.lossyScale.z);
            }
        }

        private void Awake()
        {
            zone = GetComponent<Collider>();
            zone.isTrigger = true;
            block = new MaterialPropertyBlock();
        }

        public void ResetTarget()
        {
            if (block == null) Awake();
            Served = false;
            PackagesThrown = 0;
            PackagesWanted = 1;
            flashTime = -1f;
            foreach (var r in flashRenderers) if (r != null) r.SetPropertyBlock(null);
            SetTarget(false);
        }

        /// <summary>Purple + porch zone on (waiting for a package), or plain red.</summary>
        public void SetTarget(bool target, int wanted = 1)
        {
            if (block == null) Awake();
            IsTarget = target;
            if (target) { PackagesWanted = Mathf.Max(1, wanted); PackagesThrown = 0; }
            ApplyLook(target);
            if (dropZone != null) dropZone.SetActive(target);
            zone.enabled = target;   // Plain houses cost nothing in physics.
        }

        private void ApplyLook(bool target)
        {
            Material[] look = target ? targetMaterials : plainMaterials;
            for (int i = 0; i < flashRenderers.Length && i < look.Length; i++)
                if (flashRenderers[i] != null && look[i] != null) flashRenderers[i].sharedMaterial = look[i];
        }

        private void OnTriggerStay(Collider other)   // Stay, not Enter: a package picked up inside the zone still gets delivered.
        {
            if (Served || !IsTarget || Time.time - lastThrowTime < throwGap) return;
            var carrier = other.GetComponent<DeliveryCarrier>();
            if (carrier == null) return;
            // Count first: the carrier's PackageThrown event reads Served to know the order is complete.
            PackagesThrown++;
            if (PackagesThrown >= PackagesWanted) Served = true;
            if (carrier.TryDeliver(this)) lastThrowTime = Time.time;
            else { PackagesThrown--; Served = false; }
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
            if (u >= 1f)
            {
                flashTime = -1f;
                foreach (var r in flashRenderers) if (r != null) r.SetPropertyBlock(null);
                if (Served) SetTarget(false);   // Delivered: back to a plain red house.
                else ApplyLook(true);           // Half of a double so far: still waiting (purple).
                return;
            }
            for (int i = 0; i < flashRenderers.Length; i++)
            {
                var r = flashRenderers[i];
                if (r == null) continue;
                Color settle = i < plainMaterials.Length && plainMaterials[i] != null ? plainMaterials[i].GetColor(BaseColorId) : Color.white;
                Color c = u < 0.3f ? Color.Lerp(flashColor, Color.white, u / 0.3f) : Color.Lerp(Color.white, settle, (u - 0.3f) / 0.7f);
                block.SetColor(BaseColorId, c);
                r.SetPropertyBlock(block);
            }
        }
    }
}
