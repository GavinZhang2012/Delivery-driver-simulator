using System.Collections.Generic;
using DeliveryDriver.Player;
using DeliveryDriver.Track;
using TMPro;
using UnityEngine;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// Floating "+$X" popups over the porch whenever a package auto-delivers ("+$X x2!" during Double
    /// Tips). Screen-space TextMeshPro labels from a fixed pool (cloned once in Awake, then only shown and
    /// hidden). Each one tracks its house in the world, drifts up and fades out. Read-only: it just
    /// listens to DeliveryCarrier.PackageDelivered.
    /// </summary>
    public class TipPopups : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private DeliveryCarrier carrier;
        [Tooltip("Inactive template label; cloned into the pool.")]
        [SerializeField] private TMP_Text template;
        [SerializeField] private Camera viewCamera;

        [Header("Popup")]
        [SerializeField, Min(0.1f)] private float popupDuration = 1.7f;
        [Tooltip("Screen pixels (at 1080p) the popup drifts up over its life.")]
        [SerializeField, Min(0f)] private float riseDistance = 190f;
        [Tooltip("Pop-in scale at spawn, overshooting then settling to 1.")]
        [SerializeField, Min(1f)] private float popScale = 2.2f;
        [SerializeField] private Color tipColor = new Color(0.45f, 1f, 0.45f);
        [SerializeField] private Color doubleColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField, Min(1)] private int poolSize = 8;
        [Tooltip("World height above the porch where the popup starts.")]
        [SerializeField] private float worldHeight = 2.2f;

        private struct Popup { public TMP_Text text; public Transform anchor; public Vector3 lastWorld; public float age; }

        private readonly Stack<TMP_Text> pool = new Stack<TMP_Text>();
        private readonly List<Popup> live = new List<Popup>();
        private RectTransform rect;

        public int LiveCount => live.Count;
        public string LastText { get; private set; } = "";

        private void Awake()
        {
            rect = (RectTransform)transform;
            if (carrier == null) carrier = FindAnyObjectByType<DeliveryCarrier>();
            if (template != null)
            {
                template.gameObject.SetActive(false);
                for (int i = 0; i < poolSize; i++) pool.Push(Clone());
            }
        }

        private TMP_Text Clone()
        {
            var t = Instantiate(template, transform);   // Pool warm-up (and rare growth) only.
            t.name = "TipPopup";
            t.gameObject.SetActive(false);
            return t;
        }

        private void OnEnable() { if (carrier != null) carrier.PackageDelivered += OnDelivered; }
        private void OnDisable() { if (carrier != null) carrier.PackageDelivered -= OnDelivered; }

        private void OnDelivered(DeliveryTarget target)
        {
            if (template == null || carrier.LastTipsAwarded <= 0) return;
            var t = pool.Count > 0 ? pool.Pop() : Clone();
            bool doubled = carrier.LastTipDoubled;
            t.text = doubled ? $"+${carrier.LastTipsAwarded} <size=70%>x2!</size>" : $"+${carrier.LastTipsAwarded}";
            t.color = doubled ? doubleColor : tipColor;
            t.gameObject.SetActive(true);
            LastText = t.text;
            Transform anchor = target != null ? target.transform : null;
            live.Add(new Popup { text = t, anchor = anchor, lastWorld = anchor != null ? anchor.position : Vector3.zero, age = 0f });
        }

        private void LateUpdate()
        {
            Camera cam = viewCamera != null ? viewCamera : Camera.main;
            float dt = Time.deltaTime;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Popup p = live[i];
                p.age += dt;
                float u = p.age / popupDuration;
                if (u >= 1f || cam == null)
                {
                    p.text.gameObject.SetActive(false);
                    pool.Push(p.text);
                    live.RemoveAt(i);
                    continue;
                }
                if (p.anchor != null && p.anchor.gameObject.activeInHierarchy) p.lastWorld = p.anchor.position;
                // Porches sit at the road edge: pull the anchor toward the road so the popup stays on screen.
                Vector3 world = new Vector3(p.lastWorld.x * 0.55f, p.lastWorld.y + worldHeight, p.lastWorld.z);
                Vector3 sp = cam.WorldToScreenPoint(world);
                bool visible = sp.z > 0f;
                p.text.enabled = visible;
                if (visible)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, sp, null, out Vector2 local);
                    float ease = 1f - (1f - u) * (1f - u);
                    p.text.rectTransform.anchoredPosition = local + Vector2.up * (riseDistance * ease);
                    // Punch in big, settle with a small bounce.
                    float k = Mathf.Clamp01(p.age / 0.28f);
                    float pop = Mathf.Lerp(popScale, 1f, k) + Mathf.Sin(k * Mathf.PI) * 0.15f;
                    p.text.rectTransform.localScale = Vector3.one * pop;
                    var c = p.text.color;
                    c.a = u < 0.7f ? 1f : 1f - (u - 0.7f) / 0.3f;
                    p.text.color = c;
                }
                live[i] = p;
            }
        }
    }
}
