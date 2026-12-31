using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// A person on the sidewalk (Art/People, Mixamo clips). Plays one state of the shared People controller,
    /// from a random point in the clip and at a slightly random speed so neighbours never move in step.
    /// Walkers stroll up and down the sidewalk around where they were placed (along their own forward axis),
    /// turning round at each end. Scenery only: no collider, never in a lane.
    /// </summary>
    [DisallowMultipleComponent]
    public class Pedestrian : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [Tooltip("Animator state: Idle, Talk, Wave or Walk.")]
        [SerializeField] private string state = "Idle";
        [Tooltip("Walkers only: metres either side of the start point they stroll.")]
        [SerializeField, Min(0f)] private float walkRange = 0f;
        [Tooltip("Walking speed (m/s) at animation speed 1.")]
        [SerializeField, Min(0f)] private float walkSpeed = 1.3f;
        [SerializeField, Min(1f)] private float turnSpeed = 220f;

        private Vector3 start;        // Parent-local: chunk stretches and floating-origin shifts carry it.
        private Vector3 forward;
        private float offset, turnTo = float.NaN;
        private float speedScale = 1f;

        private bool Walking => state == "Walk" && walkRange > 0f;

        private void Start()
        {
            start = transform.localPosition;
            forward = transform.localRotation * Vector3.forward;
            speedScale = Random.Range(0.9f, 1.1f);
            if (animator != null)
            {
                animator.speed = speedScale;
                animator.Play(state, 0, Random.value);
            }
            if (Walking) offset = Random.Range(-walkRange, walkRange);
        }

        private void Update()
        {
            if (!Walking) return;
            if (!float.IsNaN(turnTo))   // Turning round at an end: stand and turn, then walk back.
            {
                var target = Quaternion.Euler(0f, turnTo, 0f);
                transform.localRotation = Quaternion.RotateTowards(transform.localRotation, target, turnSpeed * Time.deltaTime);
                if (Quaternion.Angle(transform.localRotation, target) < 0.5f) { transform.localRotation = target; turnTo = float.NaN; }
                return;
            }
            Vector3 dir = transform.localRotation * Vector3.forward;
            float along = Vector3.Dot(dir, forward) >= 0f ? 1f : -1f;
            offset += along * walkSpeed * speedScale * Time.deltaTime;
            if (Mathf.Abs(offset) >= walkRange)
            {
                offset = Mathf.Clamp(offset, -walkRange, walkRange);
                turnTo = transform.localEulerAngles.y + 180f;
            }
            transform.localPosition = start + forward * offset;
        }
    }
}
