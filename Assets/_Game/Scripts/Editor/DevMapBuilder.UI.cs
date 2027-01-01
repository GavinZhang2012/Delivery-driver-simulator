using DeliveryDriver.Core;
using DeliveryDriver.Player;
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
            BuildRunHud(root, flow, director, settings);
            BuildGameOver(root, flow);
            BuildTitle(root, flow, shop, settings);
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
            var back = Button(box, "BackButton", "Got it  (Esc)", new Vector2(0.5f, 0), new Vector2(-190, 46), new Vector2(340, 70), 30, Accent, dark: true);
            var replay = Button(box, "ReplayTutorialButton", "Replay tutorial", new Vector2(0.5f, 0), new Vector2(190, 46), new Vector2(340, 70), 30, ButtonGrey);
            panel.gameObject.SetActive(false);
            Set(comp, "panel", panel.gameObject);
            Set(comp, "leftText", left);
            Set(comp, "rightText", right);
            Set(comp, "backButton", back);
            Set(comp, "replayTutorialButton", replay);
            return comp;
        }

        // ------------------------------------------------------------------ tip shop

        private static ShopPanel BuildShop(Transform root)
        {
            var holder = Stretch(root, "ShopPanel");
            var comp = holder.gameObject.AddComponent<ShopPanel>();
            var panel = Dim(holder, "Panel", new Color(0f, 0f, 0f, 0.35f));
            var box = Box(panel, "Box", new Vector2(1400, 1040));
            Text(box, "Header", "TIP SHOP", 60, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 1), new Vector2(0, -56), new Vector2(1300, 80)).fontStyle = FontStyles.Bold;
            Text(box, "Sub", "Prices went up. Inflation hits couriers too. Upgrades take effect next shift.", 24,
                TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 1), new Vector2(0, -116), new Vector2(1300, 36)).fontStyle = FontStyles.Italic;
            var wallet = Text(box, "Wallet", "", 38, TextAlignmentOptions.Center, Accent, new Vector2(0.5f, 1), new Vector2(0, -170), new Vector2(1300, 50));

            var types = new[] { Core.UpgradeType.EspressoDuration, Core.UpgradeType.MagnetRadius, Core.UpgradeType.StartingShield, Core.UpgradeType.BaseTipMultiplier,
                                Core.UpgradeType.SnowboardWax, Core.UpgradeType.QuickRecharge };
            var rows = new ShopPanel.Row[types.Length];
            for (int i = 0; i < types.Length; i++)
            {
                float y = 245 - i * 118;   // 6 cards between the wallet line and the Back button.
                var strip = Rect(box, "Row_" + types[i], new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(1300, 108));
                var card = strip.gameObject.AddComponent<Image>();
                card.color = new Color(0.22f, 0.22f, 0.24f);
                var row = new ShopPanel.Row { type = types[i], card = card };
                row.nameText = Text(strip, "Name", "", 30, TextAlignmentOptions.Left, Ink, new Vector2(0, 0.5f), new Vector2(28, 30), new Vector2(720, 40));
                row.nameText.fontStyle = FontStyles.Bold;
                row.blurbText = Text(strip, "Blurb", "", 21, TextAlignmentOptions.Left, Muted, new Vector2(0, 0.5f), new Vector2(28, 0), new Vector2(720, 30));
                row.blurbText.fontStyle = FontStyles.Italic;
                row.effectText = Text(strip, "Effect", "", 24, TextAlignmentOptions.Left, Ink, new Vector2(0, 0.5f), new Vector2(28, -30), new Vector2(720, 34));
                row.levelText = Text(strip, "Level", "", 24, TextAlignmentOptions.Center, Ink, new Vector2(1, 0.5f), new Vector2(-240, 18), new Vector2(200, 34));
                row.pips = new Image[5];
                for (int p = 0; p < row.pips.Length; p++)
                {
                    var pip = Rect(strip, "Pip" + p, new Vector2(1, 0.5f), new Vector2(-340 + (p - 2) * 34 + 13, -18), new Vector2(26, 14));
                    row.pips[p] = pip.gameObject.AddComponent<Image>();
                    row.pips[p].raycastTarget = false;
                }
                row.buyButton = Button(strip, "BuyButton", "Buy", new Vector2(1, 0.5f), new Vector2(-24, 0), new Vector2(240, 72), 28, Accent, dark: true);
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
                e.FindPropertyRelative("blurbText").objectReferenceValue = rows[i].blurbText;
                e.FindPropertyRelative("card").objectReferenceValue = rows[i].card;
                var pips = e.FindPropertyRelative("pips");
                pips.arraySize = rows[i].pips.Length;
                for (int p = 0; p < rows[i].pips.Length; p++) pips.GetArrayElementAtIndex(p).objectReferenceValue = rows[i].pips[p];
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
            // Active power-ups as icons with a timer ring (right under the stats); the gear line below them.
            bool iconRow = BuildPowerUpIcons(hudRoot, comp);
            var power = Text(hudRoot, "PowerUps", "", 26, TextAlignmentOptions.TopRight, Accent, new Vector2(1, 1), new Vector2(-32, iconRow ? -312 : -184), new Vector2(560, 220));
            var order = Text(hudRoot, "Order", "", 28, TextAlignmentOptions.Top, Ink, new Vector2(0.5f, 1), new Vector2(0, -22), new Vector2(1100, 44));
            order.fontStyle = FontStyles.Bold;
            var banner = Text(hudRoot, "Banner", "", 48, TextAlignmentOptions.Center, Accent, new Vector2(0.5f, 0.74f), Vector2.zero, new Vector2(1500, 150));
            banner.fontStyle = FontStyles.Bold;
            foreach (var t in new[] { tips, dist, score, power, order, banner }) Shadow(t);

            var pause = Button(hudRoot, "PauseButton", "II", new Vector2(1, 1), new Vector2(-24, -24), new Vector2(68, 68), 30,
                new Color(0.2f, 0.2f, 0.22f, 0.55f));
            BuildTipPopups(hudRoot);
            BuildTipFeed(hudRoot);
            BuildTutorial(hudRoot, flow);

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

        /// <summary>
        /// The main menu (TitleOverlay): no backdrop of its own: the 3D street and the courier (front view,
        /// breathing Idle clip) ARE the background. Splash, Home (Play / Shop / Settings) and the level select.
        /// </summary>
        private static void BuildTitle(Transform root, GameFlow flow, ShopPanel shop, SettingsPanel settings)
        {
            var holder = Stretch(root, "TitleOverlay");
            var comp = holder.gameObject.AddComponent<TitleOverlay>();
            var panel = Stretch(holder, "Panel");
            var left = new Vector2(0f, 0.5f);

            // A dark band down the left for Home / Levels; the courier stands to the right of it.
            var shade = Rect(panel, "SideShade", Vector2.zero, Vector2.zero, Vector2.zero);
            shade.anchorMin = Vector2.zero; shade.anchorMax = new Vector2(0.44f, 1f); shade.pivot = Vector2.zero;
            shade.offsetMin = shade.offsetMax = Vector2.zero;
            var shadeImg = shade.gameObject.AddComponent<Image>();
            shadeImg.color = new Color(0.04f, 0.04f, 0.06f, 0.62f);
            shadeImg.raycastTarget = false;

            // ---- Splash: the 3D street and the courier (front view, breathing) framed by a vignette, the logo up top
            // on a soft dark fade, the Enter prompt on another at the bottom. Art from Tools/render_logo.py; plain
            // text where it's missing. TitleOverlay animates it (fade in, logo drop, key taps, camera drift).
            var splash = Stretch(panel, "Splash");
            Sprite logoArt = IconSpriteAt(UiArtDir, "Logo"), vignette = IconSpriteAt(UiArtDir, "Vignette"),
                   fade = IconSpriteAt(UiArtDir, "Fade"), keyCap = IconSpriteAt(UiArtDir, "KeyCap");
            Image FullImage(Transform parent, string n, Sprite sp, Color c)
            {
                var rt = Stretch(parent, n);
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = sp; img.color = c; img.raycastTarget = false;
                return img;
            }
            Image Band(string n, bool top, float height, float alpha)
            {
                // Fade.png is opaque at its bottom: the bottom band as is, the top one turned round (opaque at the top).
                var rt = Rect(splash, n, Vector2.zero, Vector2.zero, Vector2.zero);
                rt.anchorMin = new Vector2(0f, top ? 1f : 0f); rt.anchorMax = new Vector2(1f, top ? 1f : 0f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = new Vector2(0f, top ? -height : 0f); rt.offsetMax = new Vector2(0f, top ? 0f : height);
                if (top) rt.localRotation = Quaternion.Euler(0f, 0f, 180f);
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = fade; img.color = new Color(0f, 0f, 0f, fade != null ? alpha : alpha * 0.6f); img.raycastTarget = false;
                return img;
            }
            if (vignette != null) FullImage(splash, "Vignette", vignette, new Color(0f, 0f, 0f, 0.85f));
            Band("TopFade", true, 470f, 0.75f);
            Band("BottomFade", false, 330f, 0.85f);

            RectTransform logoRt;
            CanvasGroup tagGroup;
            if (logoArt != null)
            {
                float w = 1000f, h = w * logoArt.rect.height / logoArt.rect.width;
                logoRt = Rect(splash, "Logo", new Vector2(0.5f, 1f), new Vector2(0, -28), new Vector2(w, h));
                var li = logoRt.gameObject.AddComponent<Image>();
                li.sprite = logoArt; li.preserveAspect = true; li.raycastTarget = false;
                // SIMULATOR tight under the logo; the tagline low, above the Enter prompt (clear of the courier).
                var tag = Stretch(splash, "Tagline");
                tagGroup = tag.gameObject.AddComponent<CanvasGroup>();
                tagGroup.blocksRaycasts = false;
                var sub = Text(tag, "Subtitle", "S I M U L A T O R", 34, TextAlignmentOptions.Top, Accent, new Vector2(0.5f, 1f), new Vector2(60, -28 - h + 6), new Vector2(1000, 46));
                sub.fontStyle = FontStyles.Bold; Shadow(sub);
                var line = Text(tag, "Line", "Every package. Every porch. No excuses.", 28, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 0f), new Vector2(0, 196), new Vector2(1600, 40));
                line.fontStyle = FontStyles.Italic; Shadow(line);
            }
            else
            {
                var title = Text(splash, "Title", "DELIVERY DRIVER", 120, TextAlignmentOptions.Center, Ink, new Vector2(0.5f, 1f), new Vector2(0, -60), new Vector2(1800, 140));
                title.fontStyle = FontStyles.Bold; Shadow(title);
                logoRt = title.rectTransform;
                var tag = Rect(splash, "Tagline", new Vector2(0.5f, 1f), new Vector2(0, -195), new Vector2(1700, 60));
                tagGroup = tag.gameObject.AddComponent<CanvasGroup>();
                var sub = Text(tag, "Subtitle", "S I M U L A T O R", 46, TextAlignmentOptions.Center, Accent, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1700, 60));
                sub.fontStyle = FontStyles.Bold; Shadow(sub);
            }

            // Bottom: [ENTER] to start your shift, and the best shift under it.
            var promptRt = Rect(splash, "Prompt", new Vector2(0.5f, 0f), new Vector2(0, 72), new Vector2(720, 110));
            var promptGroup = promptRt.gameObject.AddComponent<CanvasGroup>();
            promptGroup.blocksRaycasts = false;
            RectTransform keyRt = null;
            float textX = 0f;
            if (keyCap != null)
            {
                keyRt = Rect(promptRt, "Key", new Vector2(0f, 0.5f), new Vector2(0, 0), new Vector2(176, 110));
                var ki = keyRt.gameObject.AddComponent<Image>();
                ki.sprite = keyCap; ki.color = new Color(0.97f, 0.95f, 0.9f); ki.raycastTarget = false;
                var kt = Text(keyRt, "Label", "ENTER", 34, TextAlignmentOptions.Center, new Color(0.15f, 0.12f, 0.1f), new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(170, 60));
                kt.fontStyle = FontStyles.Bold;
                textX = 200f;
            }
            var press = Text(promptRt, "PressEnter", keyCap != null ? "to start your shift" : "Press Enter to start your shift", 46,
                keyCap != null ? TextAlignmentOptions.Left : TextAlignmentOptions.Center, Ink,
                new Vector2(0f, 0.5f), new Vector2(textX, 0), new Vector2(720 - textX, 80));
            press.fontStyle = FontStyles.Bold; Shadow(press);
            var splashRecords = Text(splash, "Records", "", 24, TextAlignmentOptions.Center, Muted, new Vector2(0.5f, 0f), new Vector2(0, 26), new Vector2(1200, 34));
            Shadow(splashRecords);
            var cover = FullImage(holder, "FadeCover", null, Color.black);   // Over everything; TitleOverlay fades it out.
            cover.gameObject.SetActive(false);

            // ---- Home: Play / Shop / Settings
            var home = Stretch(panel, "Home");
            var hTitle = Text(home, "Title", "DELIVERY DRIVER", 84, TextAlignmentOptions.Left, Ink, new Vector2(0f, 1f), new Vector2(110, -80), new Vector2(900, 100));
            hTitle.fontStyle = FontStyles.Bold; Shadow(hTitle);
            Text(home, "Subtitle", "S I M U L A T O R", 34, TextAlignmentOptions.Left, Accent, new Vector2(0f, 1f), new Vector2(114, -180), new Vector2(900, 46)).fontStyle = FontStyles.Bold;
            var play = Button(home, "PlayButton", "PLAY", left, new Vector2(110, 110), new Vector2(520, 110), 54, Accent, dark: true);
            var shopB = Button(home, "ShopButton", "SHOP", left, new Vector2(110, -20), new Vector2(520, 90), 40, ButtonGrey);
            var settingsB = Button(home, "SettingsButton", "SETTINGS", left, new Vector2(110, -130), new Vector2(520, 90), 40, ButtonGrey);
            var records = Text(home, "Records", "", 30, TextAlignmentOptions.TopLeft, Ink, left, new Vector2(114, -290), new Vector2(700, 140));
            Text(home, "Hint", "Enter  play      Esc  back", 22, TextAlignmentOptions.Left, Muted, new Vector2(0f, 0f), new Vector2(114, 50), new Vector2(800, 34));

            // ---- Level select
            var levels = Stretch(panel, "Levels");
            Text(levels, "Header", "SELECT LEVEL", 64, TextAlignmentOptions.Left, Ink, new Vector2(0f, 1f), new Vector2(110, -80), new Vector2(900, 80)).fontStyle = FontStyles.Bold;
            var count = Text(levels, "Count", "", 30, TextAlignmentOptions.Left, Accent, left, new Vector2(114, 300), new Vector2(700, 40));
            count.fontStyle = FontStyles.Bold;
            var prev = Button(levels, "PrevButton", "<", left, new Vector2(110, 215), new Vector2(76, 96), 54, ButtonGrey);
            var name = Text(levels, "Name", "", 58, TextAlignmentOptions.Center, Ink, left, new Vector2(196, 215), new Vector2(560, 96));
            name.fontStyle = FontStyles.Bold;
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.overflowMode = TextOverflowModes.Ellipsis;
            name.enableAutoSizing = true; name.fontSizeMin = 30; name.fontSizeMax = 58;
            var next = Button(levels, "NextButton", ">", left, new Vector2(766, 215), new Vector2(76, 96), 54, ButtonGrey);
            var subtitle = Text(levels, "Subtitle", "", 32, TextAlignmentOptions.Center, Muted, left, new Vector2(110, 130), new Vector2(732, 44));
            subtitle.fontStyle = FontStyles.Italic;
            var mech = Text(levels, "Mechanic", "", 34, TextAlignmentOptions.Left, Accent, left, new Vector2(114, 60), new Vector2(732, 46));
            mech.fontStyle = FontStyles.Bold;
            var desc = Text(levels, "Description", "", 26, TextAlignmentOptions.TopLeft, Ink, left, new Vector2(114, -40), new Vector2(728, 150));
            var go = Button(levels, "GoButton", "PLAY  (Enter)", left, new Vector2(110, -200), new Vector2(520, 104), 46, Accent, dark: true);
            var back = Button(levels, "BackButton", "Back  (Esc)", left, new Vector2(110, -320), new Vector2(300, 66), 28, ButtonGrey);
            Text(levels, "Hint", "A / D, arrows or mouse wheel  scroll levels", 22, TextAlignmentOptions.Left, Muted, new Vector2(0f, 0f), new Vector2(114, 50), new Vector2(800, 34));

            home.gameObject.SetActive(false);
            levels.gameObject.SetActive(false);
            shade.gameObject.SetActive(false);

            Set(comp, "flow", flow);
            Set(comp, "run", flow.GetComponent<DevRunManager>());
            Set(comp, "shop", shop);
            Set(comp, "settings", settings);
            Set(comp, "panel", panel.gameObject);
            Set(comp, "splash", splash.gameObject);
            Set(comp, "pressEnter", press);
            Set(comp, "logo", logoRt);
            Set(comp, "splashTagline", tagGroup);
            Set(comp, "prompt", promptGroup);
            if (keyRt != null) Set(comp, "promptKey", keyRt);
            Set(comp, "splashRecords", splashRecords);
            Set(comp, "fadeCover", cover);
            Set(comp, "home", home.gameObject);
            Set(comp, "levels", levels.gameObject);
            Set(comp, "sideShade", shade.gameObject);
            Set(comp, "recordsText", records);
            Set(comp, "playButton", play);
            Set(comp, "shopButton", shopB);
            Set(comp, "settingsButton", settingsB);
            Set(comp, "levelCountText", count);
            Set(comp, "levelNameText", name);
            Set(comp, "levelSubtitleText", subtitle);
            Set(comp, "levelMechanicText", mech);
            Set(comp, "levelDescriptionText", desc);
            Set(comp, "prevButton", prev);
            Set(comp, "nextButton", next);
            Set(comp, "goButton", go);
            Set(comp, "levelsBackButton", back);
        }

        // ------------------------------------------------------------------ uGUI helpers

        /// <summary>
        /// The first-shift beginner tutorial (TutorialCoach): a dark panel low in the middle of the screen with the
        /// step's title, what to press, and "Tutorial 3/9 [Tab] skip". Hidden until the first shift starts.
        /// </summary>
        private static void BuildTutorial(Transform hudRoot, GameFlow flow)
        {
            var holder = Stretch(hudRoot, "Tutorial");
            var comp = holder.gameObject.AddComponent<TutorialCoach>();
            var panel = Rect(holder, "Panel", new Vector2(0.5f, 0.2f), Vector2.zero, new Vector2(1180, 230));
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.06f, 0.09f, 0.78f);
            bg.raycastTarget = false;
            var group = panel.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            var stripe = Rect(panel, "Stripe", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1180, 6));
            var stripeImg = stripe.gameObject.AddComponent<Image>();
            stripeImg.color = Accent;
            stripeImg.raycastTarget = false;

            var title = Text(panel, "Title", "", 44, TextAlignmentOptions.Top, Accent, new Vector2(0.5f, 1f), new Vector2(0, -20), new Vector2(1120, 56));
            title.fontStyle = FontStyles.Bold;
            var body = Text(panel, "Body", "", 27, TextAlignmentOptions.Top, Ink, new Vector2(0.5f, 1f), new Vector2(0, -82), new Vector2(1100, 110));
            var step = Text(panel, "Step", "", 20, TextAlignmentOptions.Bottom, Ink, new Vector2(0.5f, 0f), new Vector2(0, 12), new Vector2(1120, 28));
            foreach (var t in new[] { title, body, step }) Shadow(t);
            panel.gameObject.SetActive(false);

            Set(comp, "flow", flow);
            Set(comp, "panel", panel.gameObject);
            Set(comp, "titleText", title);
            Set(comp, "bodyText", body);
            Set(comp, "stepText", step);
            Set(comp, "group", group);
        }

        private const string IconDir = Root + "/Art/UI/Icons";
        private const string UiArtDir = Root + "/Art/UI";

        /// <summary>Art/UI/Icons/{name}.png as a UI sprite (switches its import to Sprite the first time), or null.</summary>
        private static Sprite IconSprite(string name) => IconSpriteAt(IconDir, name);

        /// <summary>{dir}/{name}.png as a UI sprite (switches its import to Sprite the first time), or null.</summary>
        private static Sprite IconSpriteAt(string dir, string name)
        {
            string path = $"{dir}/{name}.png";
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return null;
            if (ti.textureType != TextureImporterType.Sprite || ti.spriteImportMode != SpriteImportMode.Single || !ti.alphaIsTransparency)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Badge colours per PowerUpType (enum order): car, shield, magnet, drone, double tips.</summary>
        private static readonly Color[] PowerUpTints =
        {
            new Color(0.85f, 0.32f, 0.18f), new Color(0.3f, 0.52f, 0.9f), new Color(0.72f, 0.28f, 0.78f),
            new Color(0.2f, 0.7f, 0.75f), new Color(0.3f, 0.72f, 0.32f),
        };

        /// <summary>
        /// The power-up icon row (RunHUD.UpdatePowerUpIcons lays it out): per PowerUpType a tinted badge, its icon
        /// (Art/UI/Icons/Icon_{type}.png, rendered by Tools/render_icons.py), a ring that empties radially with the
        /// time left, and the seconds under it. False (nothing built) if the icons aren't in the project.
        /// </summary>
        private static bool BuildPowerUpIcons(Transform hudRoot, RunHUD comp)
        {
            Sprite badge = IconSprite("Icon_Badge"), ring = IconSprite("Icon_Ring");
            if (badge == null || ring == null) return false;
            const float size = 92f;
            var row = Rect(hudRoot, "PowerUpIcons", new Vector2(1, 1), new Vector2(-36, -184), new Vector2(size, size + 30f));
            var slots = new RectTransform[PowerUpManager.Count];
            var rings = new Image[PowerUpManager.Count];
            var times = new TMP_Text[PowerUpManager.Count];
            for (int i = 0; i < PowerUpManager.Count; i++)
            {
                var type = (PowerUpType)i;
                var slot = Rect(row, "Slot_" + type, new Vector2(1, 1), Vector2.zero, new Vector2(size, size + 30f));
                slot.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;

                Image Layer(string name, Sprite s, Color c, float inset)
                {
                    var rt = Rect(slot, name, new Vector2(0.5f, 1f), new Vector2(0f, -inset), new Vector2(size - inset * 2f, size - inset * 2f));
                    var img = rt.gameObject.AddComponent<Image>();
                    img.sprite = s; img.color = c; img.raycastTarget = false; img.preserveAspect = true;
                    return img;
                }
                Layer("Badge", badge, PowerUpTints[i % PowerUpTints.Length] * 0.6f + new Color(0f, 0f, 0f, 0.4f), 0f);
                Layer("RingBack", ring, new Color(1f, 1f, 1f, 0.22f), 0f);   // The empty part of the ring.
                var fill = Layer("Ring", ring, Color.white, 0f);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Radial360;
                fill.fillOrigin = (int)Image.Origin360.Top;
                fill.fillClockwise = false;   // Empties clockwise from the top, like a clock running down.
                fill.fillAmount = 1f;
                var icon = IconSprite("Icon_" + type);
                if (icon != null) Layer("Icon", icon, Color.white, size * 0.16f);
                else Text(slot, "Letter", PowerUpManager.DisplayName(type).Substring(0, 1), 44, TextAlignmentOptions.Center, Ink,
                    new Vector2(0.5f, 1f), new Vector2(0f, -size * 0.5f + 26f), new Vector2(size, 52f));
                var t = Text(slot, "Time", "", 24, TextAlignmentOptions.Top, Ink, new Vector2(0.5f, 0f), new Vector2(0f, 2f), new Vector2(size, 30f));
                t.fontStyle = FontStyles.Bold;
                Shadow(t);
                slot.gameObject.SetActive(false);
                slots[i] = slot; rings[i] = fill; times[i] = t;
            }
            var so = new SerializedObject(comp);
            so.FindProperty("powerUpRow").objectReferenceValue = row;
            void Fill<T>(string prop, T[] items) where T : Object
            {
                var p = so.FindProperty(prop);
                p.arraySize = items.Length;
                for (int k = 0; k < items.Length; k++) p.GetArrayElementAtIndex(k).objectReferenceValue = items[k];
            }
            Fill("powerUpSlots", slots);
            Fill("powerUpRings", rings);
            Fill("powerUpTimes", times);
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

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
