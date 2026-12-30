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

            // Shop + Settings are built first (others reference them) but drawn on top (moved last below).
            var settings = BuildSettings(root);
            var shop = BuildShop(root);
            var howTo = BuildHowToPlay(root);
            BuildRunHud(root, flow, director, settings);
            BuildGameOver(root, flow);
            BuildTitle(root, flow, shop, settings, howTo);
            howTo.transform.SetAsLastSibling();
            shop.transform.SetAsLastSibling();
            settings.transform.SetAsLastSibling();   // Last = drawn on top.
        }

        // ------------------------------------------------------------------ settings

        private static SettingsPanel BuildSettings(Transform root)
        {
            var holder = Stretch(root, "SettingsPanel");
            var comp = holder.gameObject.AddComponent<SettingsPanel>();
            var panel = Dim(holder, "Panel", new Color(0f, 0f, 0f, 0.35f));
            var box = Box(panel, "Box", new Vector2(980, 820));
            Text(box, "Header", "SETTINGS", 60, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(900, 80)).fontStyle = FontStyles.Bold;

            TMP_Text master, sfx, music;
            var masterS = SliderRow(box, "Master Volume", 230, out master);
            var sfxS = SliderRow(box, "SFX Volume", 150, out sfx);
            var musicS = SliderRow(box, "Music Volume", 70, out music);
            var shake = ToggleRow(box, "Camera Shake", -10);

            Text(box, "ControlsHeader", "CONTROLS", 28, TextAlignmentOptions.Left, Muted, new Vector2(0.5f, 0.5f), new Vector2(0, -75), new Vector2(820, 36)).fontStyle = FontStyles.Bold;
            var legend = Text(box, "Controls", SettingsPanel.ControlsLegend, 24, TextAlignmentOptions.TopLeft, Ink, new Vector2(0.5f, 0.5f), new Vector2(0, -190), new Vector2(820, 180));
            legend.lineSpacing = 8f;
            var back = Button(box, "BackButton", "Back  (Esc)", new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(340, 70), 30, Accent, dark: true);
            panel.gameObject.SetActive(false);

            Set(comp, "panel", panel.gameObject);
            Set(comp, "masterSlider", masterS);
            Set(comp, "sfxSlider", sfxS);
            Set(comp, "musicSlider", musicS);
            Set(comp, "masterValue", master);
            Set(comp, "sfxValue", sfx);
            Set(comp, "musicValue", music);
            Set(comp, "shakeToggle", shake);
            Set(comp, "controlsText", legend);
            Set(comp, "backButton", back);
            return comp;
        }

        private static Slider SliderRow(Transform box, string label, float y, out TMP_Text value)
        {
            Text(box, label + "Label", label, 30, TextAlignmentOptions.Left, Ink, new Vector2(0.5f, 0.5f), new Vector2(-250, y), new Vector2(320, 44));
            var rt = Rect(box, label + "Slider", new Vector2(0.5f, 0.5f), new Vector2(110, y), new Vector2(380, 28));
            var slider = rt.gameObject.AddComponent<Slider>();
            var bg = Stretch(rt, "Background");
            bg.gameObject.AddComponent<Image>().color = new Color(0.32f, 0.32f, 0.34f);
            var fillArea = Stretch(rt, "Fill Area");
            var fill = Stretch(fillArea, "Fill");
            fill.gameObject.AddComponent<Image>().color = Accent;
            var handleArea = Stretch(rt, "Handle Slide Area");
            handleArea.offsetMin = new Vector2(10, 0); handleArea.offsetMax = new Vector2(-10, 0);
            var handle = Stretch(handleArea, "Handle");
            handle.sizeDelta = new Vector2(20, 14);
            var himg = handle.gameObject.AddComponent<Image>();
            himg.color = Ink;
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = himg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f; slider.maxValue = 1f; slider.value = 1f;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            value = Text(box, label + "Value", "100%", 28, TextAlignmentOptions.Right, Muted, new Vector2(0.5f, 0.5f), new Vector2(380, y), new Vector2(110, 44));
            return slider;
        }

        private static Toggle ToggleRow(Transform box, string label, float y)
        {
            Text(box, label + "Label", label, 30, TextAlignmentOptions.Left, Ink, new Vector2(0.5f, 0.5f), new Vector2(-250, y), new Vector2(320, 44));
            var rt = Rect(box, label + "Toggle", new Vector2(0.5f, 0.5f), new Vector2(-55, y), new Vector2(44, 44));
            var toggle = rt.gameObject.AddComponent<Toggle>();
            var bg = Stretch(rt, "Background");
            var bgImg = bg.gameObject.AddComponent<Image>();
            bgImg.color = new Color(0.32f, 0.32f, 0.34f);
            var check = Stretch(bg, "Checkmark");
            check.offsetMin = new Vector2(8, 8); check.offsetMax = new Vector2(-8, -8);
            var checkImg = check.gameObject.AddComponent<Image>();
            checkImg.color = Accent;
            toggle.targetGraphic = bgImg;
            toggle.graphic = checkImg;
            toggle.isOn = true;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            return toggle;
        }

        // ------------------------------------------------------------------ how to play

        private static HowToPlayPanel BuildHowToPlay(Transform root)
        {
            var holder = Stretch(root, "HowToPlayPanel");
            var comp = holder.gameObject.AddComponent<HowToPlayPanel>();
            var panel = Dim(holder, "Panel", new Color(0f, 0f, 0f, 0.35f));
            var box = Box(panel, "Box", new Vector2(1720, 960));
            Text(box, "Header", "HOW TO PLAY", 60, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 1), new Vector2(0, -56), new Vector2(1600, 80)).fontStyle = FontStyles.Bold;
            var left = Text(box, "Left", HowToPlayPanel.Left, 22, TextAlignmentOptions.TopLeft, Ink, new Vector2(0.5f, 1), new Vector2(-415, -120), new Vector2(790, 720));
            var right = Text(box, "Right", HowToPlayPanel.Right, 22, TextAlignmentOptions.TopLeft, Ink, new Vector2(0.5f, 1), new Vector2(415, -120), new Vector2(790, 720));
            left.lineSpacing = right.lineSpacing = 2f;
            var back = Button(box, "BackButton", "Got it  (Esc)", new Vector2(0.5f, 0), new Vector2(0, 46), new Vector2(340, 70), 30, Accent, dark: true);
            panel.gameObject.SetActive(false);
            Set(comp, "panel", panel.gameObject);
            Set(comp, "leftText", left);
            Set(comp, "rightText", right);
            Set(comp, "backButton", back);
            return comp;
        }

        // ------------------------------------------------------------------ tip shop

        private static ShopPanel BuildShop(Transform root)
        {
            var holder = Stretch(root, "ShopPanel");
            var comp = holder.gameObject.AddComponent<ShopPanel>();
            var panel = Dim(holder, "Panel", new Color(0f, 0f, 0f, 0.35f));
            var box = Box(panel, "Box", new Vector2(1300, 1000));
            Text(box, "Header", "TIP SHOP", 60, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 1), new Vector2(0, -56), new Vector2(1200, 80)).fontStyle = FontStyles.Bold;
            Text(box, "Sub", "Spend your hard-earned gratuity on questionable performance enhancers. Takes effect next shift.", 24,
                TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 1), new Vector2(0, -116), new Vector2(1200, 36)).fontStyle = FontStyles.Italic;
            var wallet = Text(box, "Wallet", "", 34, TextAlignmentOptions.Center, Accent, new Vector2(0.5f, 1), new Vector2(0, -170), new Vector2(1200, 50));

            var types = new[] { Core.UpgradeType.EspressoDuration, Core.UpgradeType.MagnetRadius, Core.UpgradeType.StartingShield, Core.UpgradeType.BaseTipMultiplier,
                                Core.UpgradeType.SnowboardWax, Core.UpgradeType.QuickRecharge };
            var rows = new ShopPanel.Row[types.Length];
            for (int i = 0; i < types.Length; i++)
            {
                float y = 225 - i * 104;   // 6 rows between the wallet line and the Back button.
                var strip = Rect(box, "Row_" + types[i], new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(1200, 94));
                strip.gameObject.AddComponent<Image>().color = new Color(0.22f, 0.22f, 0.24f);
                var row = new ShopPanel.Row { type = types[i] };
                row.nameText = Text(strip, "Name", "", 32, TextAlignmentOptions.Left, Ink, new Vector2(0, 0.5f), new Vector2(28, 18), new Vector2(640, 44));
                row.nameText.fontStyle = FontStyles.Bold;
                row.effectText = Text(strip, "Effect", "", 24, TextAlignmentOptions.Left, Muted, new Vector2(0, 0.5f), new Vector2(28, -22), new Vector2(640, 36));
                row.levelText = Text(strip, "Level", "", 30, TextAlignmentOptions.Center, Ink, new Vector2(1, 0.5f), new Vector2(-330, 0), new Vector2(200, 44));
                row.buyButton = Button(strip, "BuyButton", "Buy", new Vector2(1, 0.5f), new Vector2(-24, 0), new Vector2(260, 70), 28, Accent, dark: true);
                row.buyLabel = row.buyButton.GetComponentInChildren<TMP_Text>();
                rows[i] = row;
            }
            var back = Button(box, "BackButton", "Back  (Esc)", new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(340, 66), 30, ButtonGrey);
            panel.gameObject.SetActive(false);

            Set(comp, "panel", panel.gameObject);
            Set(comp, "walletText", wallet);
            Set(comp, "backButton", back);
            var so = new SerializedObject(comp);
            var arr = so.FindProperty("rows");
            arr.arraySize = rows.Length;
            for (int i = 0; i < rows.Length; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("type").enumValueIndex = (int)rows[i].type;
                e.FindPropertyRelative("nameText").objectReferenceValue = rows[i].nameText;
                e.FindPropertyRelative("effectText").objectReferenceValue = rows[i].effectText;
                e.FindPropertyRelative("levelText").objectReferenceValue = rows[i].levelText;
                e.FindPropertyRelative("buyButton").objectReferenceValue = rows[i].buyButton;
                e.FindPropertyRelative("buyLabel").objectReferenceValue = rows[i].buyLabel;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return comp;
        }

        // ------------------------------------------------------------------ +$N side feed

        private static void BuildTipFeed(Transform hudRoot)
        {
            // Right edge, a little above the middle: below the TIPS / power-up block, clear of the road.
            var feed = Rect(hudRoot, "TipFeed", new Vector2(1f, 0.5f), new Vector2(-40, -10), new Vector2(460, 460));
            var comp = feed.gameObject.AddComponent<TipFeed>();
            var template = Text(feed, "TipFeedTemplate", "+$1", 68, TextAlignmentOptions.Right, new Color(0.45f, 1f, 0.45f), new Vector2(1f, 1f), Vector2.zero, new Vector2(460, 76));
            template.fontStyle = FontStyles.Bold;
            Outline(template);
            Shadow(template);
            template.gameObject.SetActive(false);
            Set(comp, "template", template);
        }

        // ------------------------------------------------------------------ +$ popups

        private static void BuildTipPopups(Transform hudRoot)
        {
            var layer = Stretch(hudRoot, "TipPopups");
            var comp = layer.gameObject.AddComponent<TipPopups>();
            var template = Text(layer, "TipPopupTemplate", "+$1", 96, TextAlignmentOptions.Center, new Color(0.45f, 1f, 0.45f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 130));
            template.fontStyle = FontStyles.Bold;
            Outline(template);
            Shadow(template);
            template.gameObject.SetActive(false);
            Set(comp, "template", template);
        }

        // ------------------------------------------------------------------ run HUD + pause

        private static void BuildRunHud(Transform root, GameFlow flow, DeliveryDirector director, SettingsPanel settings)
        {
            var hud = Stretch(root, "RunHUD");
            var comp = hud.gameObject.AddComponent<RunHUD>();
            var hudRoot = Stretch(hud, "HudRoot");

            // Dark translucent backings (drawn first = behind the text). RunHUD sizes them to the text every frame.
            var statsBack = Backing(hudRoot, "StatsBacking", new Vector2(1, 1));
            var orderBack = Backing(hudRoot, "OrderBacking", new Vector2(0.5f, 1));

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
            BuildTipPopups(hudRoot);
            BuildTipFeed(hudRoot);

            // Pause panel: dim the road, a small box in the middle.
            var panel = Dim(hud, "PausePanel", new Color(0f, 0f, 0f, 0.55f));
            var box = Box(panel, "Box", new Vector2(640, 600));
            Text(box, "Header", "UNPAID BREAK", 60, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(600, 80)).fontStyle = FontStyles.Bold;
            Text(box, "Sub", "The package is judging you.", 26, TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 1), new Vector2(0, -118), new Vector2(600, 40));
            var resume = Button(box, "ResumeButton", "Resume  (Esc)", new Vector2(0.5f, 0.5f), new Vector2(0, 50), new Vector2(380, 70), 30, Accent, dark: true);
            var settingsB = Button(box, "SettingsButton", "Settings", new Vector2(0.5f, 0.5f), new Vector2(0, -32), new Vector2(380, 64), 28, ButtonGrey);
            var retry = Button(box, "RetryButton", "Retry Shift", new Vector2(0.5f, 0.5f), new Vector2(0, -106), new Vector2(380, 64), 28, ButtonGrey);
            var menu = Button(box, "MenuButton", "Quit to Menu", new Vector2(0.5f, 0.5f), new Vector2(0, -180), new Vector2(380, 64), 28, ButtonGrey);
            panel.gameObject.SetActive(false);
            Set(comp, "pauseBox", box.gameObject);
            Set(comp, "settingsButton", settingsB);
            Set(comp, "settings", settings);

            Set(comp, "flow", flow);
            Set(comp, "director", director);
            Set(comp, "hudRoot", hudRoot.gameObject);
            Set(comp, "tipsText", tips);
            Set(comp, "distanceText", dist);
            Set(comp, "scoreText", score);
            Set(comp, "orderText", order);
            Set(comp, "orderBacking", orderBack);
            Set(comp, "statsBacking", statsBack);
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

        private static void BuildTitle(Transform root, GameFlow flow, ShopPanel shop, SettingsPanel settings, HowToPlayPanel howTo)
        {
            var holder = Stretch(root, "TitleOverlay");
            var comp = holder.gameObject.AddComponent<TitleOverlay>();
            var panel = Dim(holder, "Panel", new Color(0.07f, 0.07f, 0.08f, 0.72f));
            var content = Stretch(panel, "Content");   // Hidden while How to Play / Shop / Settings is open.

            Text(content, "Title", "DELIVERY DRIVER", 112, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 0.5f), new Vector2(0, 290), new Vector2(1700, 130)).fontStyle = FontStyles.Bold;
            Text(content, "Subtitle", "S I M U L A T O R", 46, TextAlignmentOptions.Center, Accent, new Vector2(0.5f, 0.5f), new Vector2(0, 205), new Vector2(1700, 60)).fontStyle = FontStyles.Bold;
            Text(content, "Tagline", "Neither rain, nor ice, nor zero gravity. The package must arrive.", 30, TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 0.5f), new Vector2(0, 140), new Vector2(1600, 46)).fontStyle = FontStyles.Italic;
            var records = Text(content, "Records", "", 36, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 0.5f), new Vector2(0, 45), new Vector2(1400, 110));
            var start = Button(content, "StartButton", "Start Shift", new Vector2(0.5f, 0.5f), new Vector2(0, -90), new Vector2(460, 100), 46, Accent, dark: true);
            var howToB = Button(content, "HowToPlayButton", "How to Play", new Vector2(0.5f, 0.5f), new Vector2(-480, -200), new Vector2(300, 62), 26, ButtonGrey);
            var shopB = Button(content, "ShopButton", "Upgrades / Shop", new Vector2(0.5f, 0.5f), new Vector2(-160, -200), new Vector2(300, 62), 26, ButtonGrey);
            var settingsB = Button(content, "SettingsButton", "Settings", new Vector2(0.5f, 0.5f), new Vector2(160, -200), new Vector2(300, 62), 26, ButtonGrey);
            var quit = Button(content, "QuitButton", "Clock Out (Quit)", new Vector2(0.5f, 0.5f), new Vector2(480, -200), new Vector2(300, 62), 26, ButtonGrey);
            Text(content, "Controls", "Enter  start      A / D  lanes      Space  jump      S  slide      E  map gear (punch / snowboard / rocket)      Esc / P  pause",
                24, TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 0), new Vector2(0, 70), new Vector2(1800, 40));

            Set(comp, "flow", flow);
            Set(comp, "shop", shop);
            Set(comp, "settings", settings);
            Set(comp, "howToPlay", howTo);
            Set(comp, "howToPlayButton", howToB);
            Set(comp, "panel", panel.gameObject);
            Set(comp, "content", content.gameObject);
            Set(comp, "recordsText", records);
            Set(comp, "startButton", start);
            Set(comp, "shopButton", shopB);
            Set(comp, "settingsButton", settingsB);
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

        /// <summary>A black ~50% panel behind HUD text (no raycasts, so it never blocks clicks).</summary>
        private static RectTransform Backing(Transform parent, string name, Vector2 anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.sizeDelta = new Vector2(10f, 10f);
            var img = go.GetComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0.55f);
            img.raycastTarget = false;
            return rt;
        }

        /// <summary>
        /// Thick dark outline for the +$ text: one shared TMP material asset (a copy of the font's default
        /// material with OUTLINE on), so every pooled label batches and no runtime material instances appear.
        /// </summary>
        private static void Outline(TextMeshProUGUI t)
        {
            const string path = Root + "/Materials/DM_TipTextOutline.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(t.fontSharedMaterial) { name = "DM_TipTextOutline" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = t.fontSharedMaterial.shader;
            mat.CopyPropertiesFromMaterial(t.fontSharedMaterial);
            mat.EnableKeyword("OUTLINE_ON");
            mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.28f);
            mat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.05f, 0.12f, 0.05f, 1f));
            mat.SetFloat(ShaderUtilities.ID_FaceDilate, 0.15f);
            EditorUtility.SetDirty(mat);
            t.fontSharedMaterial = mat;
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
