using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Small per-spawn variety for a house's visuals (its "Visual" child): a random setback from the sidewalk,
    /// a slight height change, a random wall colour and a random roof colour. Runs in OnEnable, which fires every
    /// time the pooled chunk brings its house slots back, so the same chunk never looks quite the same twice.
    /// Only the visuals move: the house root, its porch pad, landing point (beacon) and trigger zone stay put.
    /// Built by DevMapBuilder.Houses (the meshes are shared per style, so this only swaps materials). On the
    /// imported Tokyo buildings there are no wall/roof options, so only the setback and height vary.
    /// </summary>
    public class HouseVariant : MonoBehaviour
    {
        [Tooltip("Random setback toward / away from the sidewalk, metres (local x).")]
        [SerializeField, Min(0f)] private float setback = 0.3f;
        [Tooltip("Random height change, as a fraction (0.06 = up to 6% shorter or taller).")]
        [SerializeField, Range(0f, 0.2f)] private float heightVariance = 0.06f;

        [Header("Wall colour")]
        [SerializeField] private Renderer walls;
        [Tooltip("Wall materials to pick from (same texture, different muted tints).")]
        [SerializeField] private Material[] wallOptions = new Material[0];

        [Header("Roof colour")]
        [Tooltip("The renderer holding the roof (one of its sub-meshes).")]
        [SerializeField] private Renderer trim;
        [Tooltip("Which material slot of Trim is the roof (-1 = none).")]
        [SerializeField] private int roofSlot = -1;
        [SerializeField] private Material[] roofOptions = new Material[0];

        private Vector3 basePos, baseScale;
        private bool hasBase;
        private Material[] trimMats;

        private void OnEnable()
        {
            if (!hasBase) { basePos = transform.localPosition; baseScale = transform.localScale; hasBase = true; }
            transform.localPosition = basePos + new Vector3(Random.Range(-setback, setback), 0f, 0f);
            transform.localScale = Vector3.Scale(baseScale, new Vector3(1f, 1f + Random.Range(-heightVariance, heightVariance), 1f));
            if (walls != null && wallOptions != null && wallOptions.Length > 0)
            {
                var m = wallOptions[Random.Range(0, wallOptions.Length)];
                if (m != null) walls.sharedMaterial = m;
            }
            if (trim != null && roofSlot >= 0 && roofOptions != null && roofOptions.Length > 0)
            {
                trimMats ??= trim.sharedMaterials;
                if (roofSlot < trimMats.Length)
                {
                    var m = roofOptions[Random.Range(0, roofOptions.Length)];
                    if (m != null) { trimMats[roofSlot] = m; trim.sharedMaterials = trimMats; }
                }
            }
        }
    }
}
