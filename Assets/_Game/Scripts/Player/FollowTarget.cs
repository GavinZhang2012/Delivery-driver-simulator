using UnityEngine;

namespace DeliveryDriver.Player
{
    /// <summary>
    /// Keeps a power-up visual stuck to the courier: at the average of its target bones (the drone over both
    /// hands, the shield on the upper back), offset and turned in the reference's space (VisualRoot, so it leans
    /// with lane changes). Runs after the Animator has posed the bones. Optionally hidden while the body is.
    /// </summary>
    public class FollowTarget : MonoBehaviour
    {
        [SerializeField] private Transform[] targets;
        [Tooltip("Offset and rotation are in this transform's space (the courier's VisualRoot).")]
        [SerializeField] private Transform reference;
        [SerializeField] private Vector3 offset;
        [SerializeField] private Vector3 euler;
        [Tooltip("Hide this visual while the courier's body is hidden (e.g. the shield while he's a car).")]
        [SerializeField] private BodyVisibility hideWith;

        private Renderer[] renderers;
        private bool shown = true;

        private void OnEnable() => Snap();
        private void LateUpdate() => Snap();

        private void Snap()
        {
            if (reference == null || targets == null || targets.Length == 0) return;
            Vector3 p = Vector3.zero;
            int n = 0;
            foreach (var t in targets) if (t != null) { p += t.position; n++; }
            if (n == 0) return;
            transform.SetPositionAndRotation(p / n + reference.rotation * offset, reference.rotation * Quaternion.Euler(euler));

            bool show = hideWith == null || !hideWith.Hidden;
            if (show == shown) return;
            shown = show;
            if (renderers == null) renderers = GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers) r.enabled = show;
        }
    }
}
