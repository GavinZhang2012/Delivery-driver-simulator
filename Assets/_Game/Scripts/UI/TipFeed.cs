using System.Collections.Generic;
using DeliveryDriver.Player;
using TMPro;
using UnityEngine;

namespace DeliveryDriver.UI
{
    /// <summary>
    /// "+$N" feed down the side of the screen: every time the run's Tips go up (any source), a new
    /// line appears at the top of the stack, older ones slide down, then each fades out.
    /// Pooled TextMeshPro labels (cloned once in Awake). Read-only: it only watches DeliveryCarrier.deliveredTips.
    /// </summary>
    public class TipFeed : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private DeliveryCarrier carrier;
        [Tooltip("Inactive template label; cloned into the pool.")]
        [SerializeField] private TMP_Text template;

        [Header("Feed")]
        [SerializeField, Min(0.2f)] private float lineDuration = 2.6f;
        [Tooltip("Pixels (at 1080p) between lines.")]
        [SerializeField, Min(10f)] private float lineSpacing = 72f;
        [Tooltip("New lines punch in at this scale and settle to 1.")]
        [SerializeField, Min(1f)] private float popScale = 1.7f;
        [SerializeField, Min(1)] private int maxLines = 6;
        [SerializeField] private Color tipColor = new Color(0.45f, 1f, 0.45f);
        [SerializeField] private Color doubleColor = new Color(1f, 0.85f, 0.2f);

        private struct Line { public TMP_Text text; public float age; public float y; }

        private readonly Stack<TMP_Text> pool = new Stack<TMP_Text>();
        private readonly List<Line> lines = new List<Line>();   // Newest first.
        private int lastTips;

        public int LineCount => lines.Count;
        public string LastText { get; private set; } = "";

        private void Awake()
        {
            if (carrier == null) carrier = FindAnyObjectByType<DeliveryCarrier>();
            if (template == null) return;
            template.gameObject.SetActive(false);
            for (int i = 0; i < maxLines + 2; i++) pool.Push(Clone());
        }

        private void Start() => lastTips = carrier != null ? carrier.deliveredTips : 0;

        private TMP_Text Clone()
        {
            var t = Instantiate(template, transform);   // Pool warm-up only.
            t.name = "TipFeedLine";
            t.gameObject.SetActive(false);
            return t;
        }

        private void Update()
        {
            if (carrier == null || template == null) return;
            int tips = carrier.deliveredTips;
            if (tips < lastTips) lastTips = tips;               // New run.
            if (tips > lastTips) { Push(tips - lastTips, carrier.TipMultiplier > 1); lastTips = tips; }

            float dt = Time.unscaledDeltaTime * (Time.timeScale > 0f ? 1f : 0f);   // Frozen while paused.
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                Line l = lines[i];
                l.age += dt;
                if (l.age >= lineDuration) { Release(i); continue; }
                float targetY = -i * lineSpacing;
                l.y = Mathf.Lerp(l.y, targetY, 1f - Mathf.Exp(-14f * dt));   // Slide down smoothly as new lines arrive.
                float slideIn = Mathf.Clamp01(l.age / 0.12f);
                l.text.rectTransform.anchoredPosition = new Vector2((1f - slideIn) * 60f, l.y);
                float k = Mathf.Clamp01(l.age / 0.22f);
                l.text.rectTransform.localScale = Vector3.one * (Mathf.Lerp(popScale, 1f, k) + Mathf.Sin(k * Mathf.PI) * 0.12f);
                var c = l.text.color;
                c.a = l.age < lineDuration * 0.65f ? slideIn : 1f - (l.age - lineDuration * 0.65f) / (lineDuration * 0.35f);
                l.text.color = c;
                lines[i] = l;
            }
        }

        private void Push(int amount, bool doubled)
        {
            while (lines.Count >= maxLines) Release(lines.Count - 1);
            var t = pool.Count > 0 ? pool.Pop() : Clone();
            t.text = doubled ? $"+${amount} <size=70%>x2!</size>" : $"+${amount}";
            t.color = doubled ? doubleColor : tipColor;
            t.rectTransform.localScale = Vector3.one * popScale;
            t.gameObject.SetActive(true);
            LastText = t.text;
            lines.Insert(0, new Line { text = t, age = 0f, y = lineSpacing });
        }

        private void Release(int i)
        {
            lines[i].text.gameObject.SetActive(false);
            pool.Push(lines[i].text);
            lines.RemoveAt(i);
        }
    }
}
