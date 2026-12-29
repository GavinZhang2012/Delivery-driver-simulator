using DeliveryDriver.Core;
using DeliveryDriver.Track;
using DeliveryDriver.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// The game-loop UI, generated into the Dev Map scene: one Screen Space Overlay canvas with
    /// TitleOverlay, RunHUD (+ pause panel) and GameOverUI. Greybox look: flat grey boxes,
    /// white text, yellow for the one thing to press. Everything is plain uGUI + TextMeshPro, so
    /// it can be restyled in the scene (re-running the builder regenerates it).
    /// </summary>
    public static partial class DevMapBuilder
    {
        private const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        private static TMP_FontAsset uiFont;
        private static readonly Color Ink = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color Muted = new Color(0.72f, 0.72f, 0.74f);
        private static readonly Color Accent = new Color(1f, 0.85f, 0.2f);
        private static readonly Color Danger = new Color(1f, 0.38f, 0.32f);
        private static readonly Color ButtonGrey = new Color(0.3f, 0.3f, 0.32f, 0.95f);

        private static void BuildGameUI(GameFlow flow, DeliveryDirector director)
        {
            uiFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (uiFont == null) Debug.LogWarning("[DevMapBuilder] TMP font missing (" + FontPath + "): TextMeshPro falls back to its default.");

            // ---- EventSystem (classic Input Manager module)
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();

            // ---- Canvas
            var canvasGo = new GameObject("GameUI", typeof(RectTransform));
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var root = canvasGo.transform;

            BuildRunHud(root, flow, director);
            BuildGameOver(root, flow);
            BuildTitle(root, flow);   // Last = drawn on top.
        }

        // ------------------------------------------------------------------ run HUD + pause

        private static void BuildRunHud(Transform root, GameFlow flow, DeliveryDirector director)
        {
            var hud = Stretch(root, "RunHUD");
            var comp = hud.gameObject.AddComponent<RunHUD>();
            var hudRoot = Stretch(hud, "HudRoot");

            // Top right: Tips (big), Distance, Score, then power-ups. The pause button sits in the corner.
            var tips = Text(hudRoot, "Tips", "TIPS  0", 46, TextAlignmentOptions.TopRight, Ink, new Vector2(1, 1), new Vector2(-120, -24), new Vector2(520, 60));
            var dist = Text(hudRoot, "Distance", "0 m", 36, TextAlignmentOptions.TopRight, Ink, new Vector2(1, 1), new Vector2(-120, -84), new Vector2(520, 48));
            var score = Text(hudRoot, "Score", "Score 0", 24, TextAlignmentOptions.TopRight, Ink, new Vector2(1, 1), new Vector2(-120, -134), new Vector2(520, 34));
            var power = Text(hudRoot, "PowerUps", "", 26, TextAlignmentOptions.TopRight, Accent, new Vector2(1, 1), new Vector2(-32, -184), new Vector2(560, 220));
            var order = Text(hudRoot, "Order", "", 28, TextAlignmentOptions.Top, Ink, new Vector2(0.5f, 1), new Vector2(0, -22), new Vector2(1100, 44));
            order.fontStyle = FontStyles.Bold;
            var banner = Text(hudRoot, "Banner", "", 48, TextAlignmentOptions.Center, Accent, new Vector2(0.5f, 0.74f), Vector2.zero, new Vector2(1500, 150));
            banner.fontStyle = FontStyles.Bold;
            foreach (var t in new[] { tips, dist, score, power, order, banner }) Shadow(t);

            var pause = Button(hudRoot, "PauseButton", "II", new Vector2(1, 1), new Vector2(-24, -24), new Vector2(68, 68), 30,
                new Color(0.2f, 0.2f, 0.22f, 0.55f));

            // Pause panel: dim the road, a small box in the middle.
            var panel = Dim(hud, "PausePanel", new Color(0f, 0f, 0f, 0.55f));
            var box = Box(panel, "Box", new Vector2(640, 500));
            Text(box, "Header", "UNPAID BREAK", 60, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(600, 80)).fontStyle = FontStyles.Bold;
            Text(box, "Sub", "The package is judging you.", 26, TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 1), new Vector2(0, -128), new Vector2(600, 40));
            var resume = Button(box, "ResumeButton", "Resume  (Esc)", new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(380, 70), 30, Accent, dark: true);
            var retry = Button(box, "RetryButton", "Retry Shift", new Vector2(0.5f, 0.5f), new Vector2(0, -95), new Vector2(380, 64), 28, ButtonGrey);
            var menu = Button(box, "MenuButton", "Quit to Menu", new Vector2(0.5f, 0.5f), new Vector2(0, -172), new Vector2(380, 64), 28, ButtonGrey);
            panel.gameObject.SetActive(false);

            Set(comp, "flow", flow);
            Set(comp, "director", director);
            Set(comp, "hudRoot", hudRoot.gameObject);
            Set(comp, "tipsText", tips);
            Set(comp, "distanceText", dist);
            Set(comp, "scoreText", score);
            Set(comp, "orderText", order);
            Set(comp, "powerUpText", power);
            Set(comp, "bannerText", banner);
            Set(comp, "pauseButton", pause);
            Set(comp, "pausePanel", panel.gameObject);
            Set(comp, "resumeButton", resume);
            Set(comp, "retryButton", retry);
            Set(comp, "menuButton", menu);
        }

        // ------------------------------------------------------------------ Shift Terminated

        private static void BuildGameOver(Transform root, GameFlow flow)
        {
            var holder = Stretch(root, "GameOverUI");
            var comp = holder.gameObject.AddComponent<GameOverUI>();
            var panel = Dim(holder, "Panel", new Color(0.12f, 0.03f, 0.03f, 0.72f));
            var box = Box(panel, "Box", new Vector2(1000, 720));

            var head = Text(box, "Headline", "SHIFT TERMINATED", 86, TextAlignmentOptions.Center, Danger, new Vector2(0.5f, 1), new Vector2(0, -36), new Vector2(960, 110));
            head.fontStyle = FontStyles.Bold;
            var reason = Text(box, "Reason", "", 28, TextAlignmentOptions.Top, Muted, new Vector2(0.5f, 1), new Vector2(0, -156), new Vector2(900, 90));
            var tips = Text(box, "Tips", "", 40, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 0.5f), new Vector2(0, 60), new Vector2(900, 100));
            var dist = Text(box, "Distance", "", 40, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 0.5f), new Vector2(0, -50), new Vector2(900, 100));
            var footer = Text(box, "Footer", "", 22, TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 0.5f), new Vector2(0, -128), new Vector2(900, 34));
            var retry = Button(box, "RetryButton", "Retry Shift  (Enter)", new Vector2(0.5f, 0), new Vector2(-200, 80), new Vector2(360, 76), 30, Accent, dark: true);
            var menu = Button(box, "MenuButton", "Quit to Menu", new Vector2(0.5f, 0), new Vector2(200, 80), new Vector2(360, 76), 30, ButtonGrey);
            panel.gameObject.SetActive(false);

            Set(comp, "flow", flow);
            Set(comp, "panel", panel.gameObject);
            Set(comp, "headline", head);
            Set(comp, "reasonText", reason);
            Set(comp, "tipsText", tips);
            Set(comp, "distanceText", dist);
            Set(comp, "footerText", footer);
            Set(comp, "retryButton", retry);
            Set(comp, "menuButton", menu);
        }

        // ------------------------------------------------------------------ title

        private static void BuildTitle(Transform root, GameFlow flow)
        {
            var holder = Stretch(root, "TitleOverlay");
            var comp = holder.gameObject.AddComponent<TitleOverlay>();
            var panel = Dim(holder, "Panel", new Color(0.07f, 0.07f, 0.08f, 0.72f));

            Text(panel, "Title", "DELIVERY DRIVER", 120, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 0.5f), new Vector2(0, 250), new Vector2(1600, 150)).fontStyle = FontStyles.Bold;
            Text(panel, "Tagline", "Neither rain, nor ice, nor zero gravity. The package must arrive.", 32, TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 0.5f), new Vector2(0, 160), new Vector2(1600, 50)).fontStyle = FontStyles.Italic;
            var records = Text(panel, "Records", "", 36, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 0.5f), new Vector2(0, 50), new Vector2(1400, 110));
            var start = Button(panel, "StartButton", "Start Shift", new Vector2(0.5f, 0.5f), new Vector2(0, -90), new Vector2(460, 100), 46, Accent, dark: true);
            var quit = Button(panel, "QuitButton", "Clock Out (Quit)", new Vector2(0.5f, 0.5f), new Vector2(0, -190), new Vector2(320, 60), 26, ButtonGrey);
            Text(panel, "Controls", "Enter  start      A / D  lanes      Space  jump      S  slide      E  punch      Esc / P  pause",
                24, TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 0), new Vector2(0, 70), new Vector2(1700, 40));

            Set(comp, "flow", flow);
            Set(comp, "panel", panel.gameObject);
            Set(comp, "recordsText", records);
            Set(comp, "startButton", start);
            Set(comp, "quitButton", quit);
        }

        // ------------------------------------------------------------------ uGUI helpers

        private static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(anchor.x, anchor.y);
            if (anchor.x > 0f && anchor.x < 1f) rt.pivot = new Vector2(0.5f, rt.pivot.y);
            if (anchor.y > 0f && anchor.y < 1f) rt.pivot = new Vector2(rt.pivot.x, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        private static RectTransform Stretch(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>Full-screen tinted panel that also blocks clicks to whatever is behind it.</summary>
        private static RectTransform Dim(Transform parent, string name, Color c)
        {
            var rt = Stretch(parent, name);
            rt.gameObject.AddComponent<Image>().color = c;
            return rt;
        }

        private static RectTransform Box(Transform parent, string name, Vector2 size)
        {
            var rt = Rect(parent, name, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            rt.gameObject.AddComponent<Image>().color = new Color(0.16f, 0.16f, 0.18f, 1f);
            var edge = Rect(rt, "TopEdge", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(size.x, 8));
            edge.gameObject.AddComponent<Image>().color = new Color(0.5f, 0.5f, 0.52f);
            return rt;
        }

        private static TextMeshProUGUI Text(Transform parent, string name, string text, float size, TextAlignmentOptions align, Color color,
            Vector2 anchor, Vector2 pos, Vector2 box)
        {
            var rt = Rect(parent, name, anchor, pos, box);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (uiFont != null) t.font = uiFont;
            t.text = text;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            t.richText = true;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        private static void Shadow(TextMeshProUGUI t)
        {
            // A cheap legible-on-anything outline (SDF outline on a material instance is overkill for greybox).
            var s = t.gameObject.AddComponent<UnityEngine.UI.Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, 0.75f);
            s.effectDistance = new Vector2(2f, -2f);
        }

        private static Button Button(Transform parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size, float fontSize,
            Color fill, bool dark = false)
        {
            var rt = Rect(parent, name, anchor, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.white;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var colors = b.colors;
            colors.normalColor = fill;
            colors.highlightedColor = Color.Lerp(fill, Color.white, 0.25f);
            colors.selectedColor = fill;
            colors.pressedColor = Color.Lerp(fill, Color.black, 0.25f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.06f;
            b.colors = colors;
            b.navigation = new Navigation { mode = Navigation.Mode.None };   // Arrow keys steer the courier, not the menu.

            var t = Text(rt, "Label", label, fontSize, TextAlignmentOptions.Center, dark ? new Color(0.1f, 0.1f, 0.1f) : Ink,
                new Vector2(0.5f, 0.5f), Vector2.zero, size);
            t.fontStyle = FontStyles.Bold;
            return b;
        }
    }
}
