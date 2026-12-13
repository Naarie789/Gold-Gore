using System;
using GoldAndGore.Allies;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Gambling;
using GoldAndGore.Persistence;
using GoldAndGore.Player;
using GoldAndGore.Settings;
using GoldAndGore.Waves;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    public sealed class ArenaUiBundle
    {
        public Canvas RootCanvas;
        public ArenaHudView HudView;
        public IntermissionGamblingMenuView IntermissionMenuView;
        public IntermissionArmoryView IntermissionArmoryView;
        public RunEndOverlayView RunEndOverlayView;
        public MainMenuView MainMenuView;
        public StoryCinematicOverlayView StoryOverlayView;
        public SettingsMenuView SettingsMenuView;
        public SaveLoadMenuView SaveLoadMenuView;
        public Text ArmoryButtonLabel;
    }

    /// <summary>
    /// Constructs the complete low-poly medieval Gore &amp; Gilded Gambling Canvas hierarchy:
    /// Combat HUD, Gore Wave Banners, Gilded Roulette Casino Table, Armory Drawer,
    /// Main Menu over live 3D vista, Story Intro Letterbox, Pause/End Overlay, Settings, and Save/Load Ledger.
    /// </summary>
    public static class ArenaUiFactory
    {
        public static ArenaUiBundle BuildFullArenaUi(
            Transform parent,
            RunStateController runStateController,
            PlayerActor playerActor,
            RouletteGamblingController gamblingController,
            WaveManager waveManager,
            PlayerWeaponInventory weaponInventory,
            SaveLoadService saveService,
            GameSettingsService settingsService,
            Action onRestartRequested,
            Action<int> onContinueOrLoadSlot,
            Action onNewRunRequested,
            Func<int, bool> onSaveToSlotRequested,
            Action onSkipIntroRequested,
            Action onReturnToMainMenuRequested,
            Action onQuitRequested,
            AllyManager allyManager = null)
        {
            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.transform.SetParent(parent, worldPositionStays: false);
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
            }

            var canvasGo = new GameObject("GoldAndGore_ArenaCanvas");
            canvasGo.transform.SetParent(parent, worldPositionStays: false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            Font font = MedievalUiTheme.GetFont();

            var bundle = new ArenaUiBundle { RootCanvas = canvas };

            // =========================================================================
            // 1. COMBAT HUD LAYER (Hammered Iron + Blood-Gore Wave Banners)
            // =========================================================================
            GameObject hudGo = MedievalUiTheme.CreatePlainPanel("ArenaHUD", canvasGo.transform, Color.clear, Vector2.zero, Vector2.one);
            hudGo.GetComponent<Image>().raycastTarget = false;
            bundle.HudView = hudGo.AddComponent<ArenaHudView>();

            // Radial Arterial Blood Vignette Overlay
            var damageFilterGo = new GameObject("DamageBloodVignetteOverlay");
            damageFilterGo.transform.SetParent(hudGo.transform, worldPositionStays: false);
            RectTransform dmgRt = damageFilterGo.AddComponent<RectTransform>();
            dmgRt.anchorMin = Vector2.zero;
            dmgRt.anchorMax = Vector2.one;
            dmgRt.offsetMin = Vector2.zero;
            dmgRt.offsetMax = Vector2.zero;
            Image damageFilterImg = damageFilterGo.AddComponent<Image>();
            damageFilterImg.sprite = MedievalUiTheme.GetBloodVignetteSprite();
            damageFilterImg.color = new Color(0.72f, 0.05f, 0.05f, 0f);
            damageFilterImg.raycastTarget = false;

            // Combat HUD Container (hidden on Main Menu & Story Intro)
            var combatHudGroup = new GameObject("CombatHudGroup");
            combatHudGroup.transform.SetParent(hudGo.transform, worldPositionStays: false);
            RectTransform combatGroupRt = combatHudGroup.AddComponent<RectTransform>();
            combatGroupRt.anchorMin = Vector2.zero;
            combatGroupRt.anchorMax = Vector2.one;
            combatGroupRt.offsetMin = Vector2.zero;
            combatGroupRt.offsetMax = Vector2.zero;

            // Crosshair Diamond (flashes White on hit, Coin Gold on Crit)
            GameObject crosshair = MedievalUiTheme.CreatePlainPanel("Crosshair", hudGo.transform, MedievalUiTheme.BrightCoinGold, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            RectTransform crossRt = crosshair.GetComponent<RectTransform>();
            crossRt.sizeDelta = new Vector2(8f, 8f);
            crossRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Image crosshairImg = crosshair.GetComponent<Image>();
            crosshairImg.raycastTarget = false;

            // Top-Left: Forged Iron Vitality & Gold Purse Plaque
            GameObject topLeftPanel = MedievalUiTheme.CreateIronPanel("TopLeftStatusPlaque", combatHudGroup.transform, new Vector2(0.014f, 0.835f), new Vector2(0.265f, 0.982f));
            GameObject healthBg = MedievalUiTheme.CreatePlainPanel("HealthBarBg", topLeftPanel.transform, new Color(0.16f, 0.03f, 0.03f, 1f), new Vector2(0.055f, 0.54f), new Vector2(0.945f, 0.86f));
            Outline hpOutline = healthBg.AddComponent<Outline>();
            hpOutline.effectColor = MedievalUiTheme.TarnishedBronze;
            hpOutline.effectDistance = new Vector2(1.5f, -1.5f);

            GameObject healthFillGo = MedievalUiTheme.CreatePlainPanel("HealthBarFill", healthBg.transform, MedievalUiTheme.ArterialRed, Vector2.zero, Vector2.one);
            Image healthFillImg = healthFillGo.GetComponent<Image>();
            healthFillImg.type = Image.Type.Filled;
            healthFillImg.fillMethod = Image.FillMethod.Horizontal;

            Text healthText = MedievalUiTheme.CreateStyledText("HealthText", healthBg.transform, "HP: 100 / 100", 21, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, addOutline: true);

            GameObject goldBadge = MedievalUiTheme.CreateGildedPanel("GoldPurseBadge", topLeftPanel.transform, new Vector2(0.055f, 0.09f), new Vector2(0.945f, 0.48f));
            Text goldText = MedievalUiTheme.CreateStyledText("GoldText", goldBadge.transform, "GOLD: 0", 22, TextAnchor.MiddleCenter, MedievalUiTheme.BrightCoinGold, addOutline: true);

            // Below Top-Left: Sworn Allies Status Plaque (shown once an ally is engaged after a Boss Wave)
            GameObject alliesStatusPanel = MedievalUiTheme.CreateIronPanel("AlliesStatusPlaque", combatHudGroup.transform, new Vector2(0.014f, 0.742f), new Vector2(0.265f, 0.824f));
            Text alliesStatusText = MedievalUiTheme.CreateStyledText("AlliesStatusText", alliesStatusPanel.transform, "⚔ SWORN ALLIES: 0", 16, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f), addOutline: true);
            alliesStatusPanel.SetActive(false);

            // Top-Right: Blood-Iron Wave & Remaining Foes Plaque
            GameObject topRightPanel = MedievalUiTheme.CreateIronPanel("TopRightWavesPlaque", combatHudGroup.transform, new Vector2(0.735f, 0.835f), new Vector2(0.986f, 0.982f));
            Text waveText = MedievalUiTheme.CreateStyledText("WaveText", topRightPanel.transform, "WAVE: 1 / 100", 25, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, new Vector2(0.05f, 0.50f), new Vector2(0.95f, 0.90f), addOutline: true);
            Text enemiesText = MedievalUiTheme.CreateStyledText("EnemiesText", topRightPanel.transform, "ENEMIES: 3", 21, TextAnchor.MiddleCenter, new Color(0.90f, 0.34f, 0.28f, 1f), new Vector2(0.05f, 0.10f), new Vector2(0.95f, 0.48f), addOutline: true);

            // Bottom-Left: Equipped Weapon & Parry/Dash Readiness Plaque
            GameObject bottomLeftPanel = MedievalUiTheme.CreateIronPanel("BottomLeftWeaponPlaque", combatHudGroup.transform, new Vector2(0.014f, 0.018f), new Vector2(0.285f, 0.118f));
            Text equippedWeaponText = MedievalUiTheme.CreateStyledText("EquippedWeaponText", bottomLeftPanel.transform, "Lv.1 KNIGHT'S LONGSWORD", 18, TextAnchor.MiddleCenter, MedievalUiTheme.BrightCoinGold, new Vector2(0.04f, 0.50f), new Vector2(0.96f, 0.92f), addOutline: true);
            Text abilityStatusText = MedievalUiTheme.CreateStyledText("AbilityStatusText", bottomLeftPanel.transform, "PARRY READY   |   DASH READY", 15, TextAnchor.MiddleCenter, MedievalUiTheme.WarmBone, new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.48f));

            // Bottom-Right: Forged Iron Controls Hint (Synced to Active Rebindings)
            GameObject controlsPanel = MedievalUiTheme.CreateIronPanel("ControlsHintPanel", combatHudGroup.transform, new Vector2(0.725f, 0.018f), new Vector2(0.986f, 0.118f));
            Text controlsHintText = MedievalUiTheme.CreateStyledText(
                "ControlsHintText",
                controlsPanel.transform,
                "LMB: Slash  |  RMB: Parry\nQ: Dash  |  Shift: Sprint",
                15,
                TextAnchor.MiddleCenter,
                MedievalUiTheme.ParchmentCream,
                new Vector2(0.04f, 0.08f),
                new Vector2(0.96f, 0.92f));

            // Center-Lower: Interactive World Prop Prompt ([E] Gilded Fate Table)
            GameObject interactPrompt = MedievalUiTheme.CreateGildedPanel("InteractPromptBanner", combatHudGroup.transform, new Vector2(0.37f, 0.22f), new Vector2(0.63f, 0.31f));
            Text interactPromptText = MedievalUiTheme.CreateStyledText("InteractPromptText", interactPrompt.transform, "[E] INSPECT", 19, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.92f), addOutline: true);
            interactPrompt.SetActive(false);

            // Top-Center: Gore Boss Health Bar (Hidden until Boss enters)
            GameObject bossPanel = MedievalUiTheme.CreateGoreBannerPanel("BossHealthPanel", combatHudGroup.transform, new Vector2(0.28f, 0.855f), new Vector2(0.72f, 0.985f));
            Text bossNameText = MedievalUiTheme.CreateStyledText("BossNameText", bossPanel.transform, "☠ USURPER KING — BOSS ☠", 22, TextAnchor.MiddleCenter, MedievalUiTheme.BrightCoinGold, new Vector2(0.08f, 0.54f), new Vector2(0.92f, 0.90f), addOutline: true);
            GameObject bossBarBg = MedievalUiTheme.CreatePlainPanel("BossBarBg", bossPanel.transform, new Color(0.14f, 0.02f, 0.02f, 1f), new Vector2(0.08f, 0.20f), new Vector2(0.92f, 0.50f));
            GameObject bossBarFillGo = MedievalUiTheme.CreatePlainPanel("BossBarFill", bossBarBg.transform, new Color(0.84f, 0.10f, 0.10f, 1f), Vector2.zero, Vector2.one);
            Image bossBarFillImg = bossBarFillGo.GetComponent<Image>();
            Text bossHpValueText = MedievalUiTheme.CreateStyledText("BossHpValueText", bossBarBg.transform, "260 / 260", 17, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, addOutline: true);
            bossPanel.SetActive(false);

            // Center-Upper: Torn Blood-Drenched Gore Wave Announcement Banner
            GameObject announcementPanel = MedievalUiTheme.CreateGoreBannerPanel("WaveAnnouncementPanel", hudGo.transform, new Vector2(0.20f, 0.64f), new Vector2(0.80f, 0.83f));
            announcementPanel.GetComponent<Image>().raycastTarget = false;
            Text announcementTitle = MedievalUiTheme.CreateStyledText("AnnouncementTitle", announcementPanel.transform, "⚔ WAVE 1 — BLOOD RISES ⚔", 35, TextAnchor.MiddleCenter, MedievalUiTheme.ArterialRed, new Vector2(0.08f, 0.45f), new Vector2(0.92f, 0.88f), addOutline: true);
            announcementTitle.raycastTarget = false;
            Text announcementSubtitle = MedievalUiTheme.CreateStyledText("AnnouncementSubtitle", announcementPanel.transform, "SLAUGHTER ALL CHALLENGERS", 20, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, new Vector2(0.08f, 0.16f), new Vector2(0.92f, 0.44f), addOutline: true);
            announcementSubtitle.raycastTarget = false;
            announcementPanel.SetActive(false);

            // =========================================================================
            // 2. INTERMISSION GILDED CASINO GAMBLING LAYER (Shiny Antique Gold & Felt)
            // =========================================================================
            GameObject statsPanel = MedievalUiTheme.CreateGildedPanel("StatsSheetPanel", canvasGo.transform, new Vector2(0.025f, 0.12f), new Vector2(0.305f, 0.87f));
            Text statsSheetText = MedievalUiTheme.CreateStyledText("StatsSheetText", statsPanel.transform, "CHALLENGER LEDGER", 20, TextAnchor.UpperLeft, MedievalUiTheme.ParchmentCream, new Vector2(0.08f, 0.05f), new Vector2(0.92f, 0.94f));
            statsSheetText.lineSpacing = 1.22f;

            GameObject intermissionPanel = MedievalUiTheme.CreateGildedPanel("IntermissionGamblingPanel", canvasGo.transform, new Vector2(0.32f, 0.12f), new Vector2(0.975f, 0.87f));
            bundle.IntermissionMenuView = intermissionPanel.AddComponent<IntermissionGamblingMenuView>();

            GameObject feltMat = MedievalUiTheme.CreatePlainPanel("CasinoFeltInnerMat", intermissionPanel.transform, new Color(0.11f, 0.22f, 0.14f, 0.88f), new Vector2(0.035f, 0.045f), new Vector2(0.965f, 0.955f));
            Outline feltTrim = feltMat.AddComponent<Outline>();
            feltTrim.effectColor = MedievalUiTheme.AntiqueGold;
            feltTrim.effectDistance = new Vector2(2f, -2f);
            feltMat.GetComponent<Image>().raycastTarget = false;

            Text intermissionHeader = MedievalUiTheme.CreateStyledText("HeaderText", intermissionPanel.transform, "✦ WAVE CLEARED — THE GILDED WHEEL ✦", 29, TextAnchor.MiddleCenter, MedievalUiTheme.BrightCoinGold, new Vector2(0.05f, 0.875f), new Vector2(0.95f, 0.96f), addOutline: true);
            intermissionHeader.gameObject.AddComponent<UiGoldShimmer>();

            Text intermissionGoldCost = MedievalUiTheme.CreateStyledText("GoldAndCostText", intermissionPanel.transform, "PURSE: 0 GOLD  ✦  WAGER COST: 10 GOLD", 21, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, new Vector2(0.05f, 0.795f), new Vector2(0.95f, 0.875f), addOutline: true);

            GameObject wheelContainer = MedievalUiTheme.CreatePlainPanel("RouletteWheelContainer", intermissionPanel.transform, Color.clear, new Vector2(0.5f, 0.625f), new Vector2(0.5f, 0.625f));
            RectTransform wheelContainerRt = wheelContainer.GetComponent<RectTransform>();
            wheelContainerRt.sizeDelta = new Vector2(228f, 228f);
            wheelContainer.GetComponent<Image>().raycastTarget = false;

            GameObject wheelDiscGo = MedievalUiTheme.CreatePlainPanel("RouletteWheelDisc", wheelContainer.transform, Color.white, Vector2.zero, Vector2.one);
            RectTransform wheelDiscRt = wheelDiscGo.GetComponent<RectTransform>();
            Image wheelDiscImage = wheelDiscGo.GetComponent<Image>();
            wheelDiscImage.sprite = RouletteWheelVisualGenerator.GetOrCreateWheelSprite();
            wheelDiscImage.preserveAspect = true;
            wheelDiscImage.raycastTarget = false;

            Text wheelTopPointer = MedievalUiTheme.CreateStyledText("WheelTopPointer", wheelContainer.transform, "<b>▼</b>", 32, TextAnchor.UpperCenter, MedievalUiTheme.BrightCoinGold, new Vector2(0.35f, 0.85f), new Vector2(0.65f, 1.14f), addOutline: true);
            wheelTopPointer.raycastTarget = false;
            wheelTopPointer.gameObject.AddComponent<UiGoldShimmer>();

            GameObject wheelBanner = MedievalUiTheme.CreateIronPanel("WheelPocketBanner", intermissionPanel.transform, new Vector2(0.14f, 0.39f), new Vector2(0.86f, 0.475f));
            Image wheelBannerImage = wheelBanner.GetComponent<Image>();
            Text wheelPocketText = MedievalUiTheme.CreateStyledText("WheelPocketText", wheelBanner.transform, "37-POCKET ROYAL WHEEL (18 RED / 18 BLACK / 1 GREEN)", 19, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, addOutline: true);

            Text outcomeText = MedievalUiTheme.CreateStyledText("OutcomeSummaryText", intermissionPanel.transform, "Wager your gold on Red (+100%), Black (+100%), or Green Zero (+500%), or march into the next wave.", 18, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, new Vector2(0.06f, 0.275f), new Vector2(0.94f, 0.385f));

            Button redBtn = MedievalUiTheme.CreateMedievalButton("BetRedButton", intermissionPanel.transform, "<b>BET RED</b>\n+100% STAT (18/37)", new Color(0.68f, 0.14f, 0.12f, 1f), new Vector2(0.06f, 0.145f), new Vector2(0.345f, 0.27f), 18);
            Button blackBtn = MedievalUiTheme.CreateMedievalButton("BetBlackButton", intermissionPanel.transform, "<b>BET BLACK</b>\n+100% STAT (18/37)", new Color(0.20f, 0.18f, 0.18f, 1f), new Vector2(0.36f, 0.145f), new Vector2(0.64f, 0.27f), 18);
            Button greenBtn = MedievalUiTheme.CreateMedievalButton("BetGreenButton", intermissionPanel.transform, "<b>BET GREEN ZERO</b>\n+500% STAT (1/37)", new Color(0.14f, 0.50f, 0.20f, 1f), new Vector2(0.655f, 0.145f), new Vector2(0.94f, 0.27f), 18, MedievalUiTheme.BrightCoinGold);

            Button armoryBtn = MedievalUiTheme.CreateMedievalButton("OpenArmoryButton", intermissionPanel.transform, "ARMORY (1)", new Color(0.38f, 0.27f, 0.16f, 1f), new Vector2(0.045f, 0.045f), new Vector2(0.24f, 0.13f), 17, MedievalUiTheme.BrightCoinGold);
            bundle.ArmoryButtonLabel = armoryBtn.GetComponentInChildren<Text>();

            Button engageAllyBtn = MedievalUiTheme.CreateMedievalButton("EngageAllyButton", intermissionPanel.transform, "ALLIES: 0\n(BOSS W10)", new Color(0.16f, 0.44f, 0.28f, 1f), new Vector2(0.25f, 0.045f), new Vector2(0.50f, 0.13f), 16, MedievalUiTheme.BrightCoinGold);
            Text engageAllyBtnLabel = engageAllyBtn.GetComponentInChildren<Text>();

            Button intermissionSaveBtn = MedievalUiTheme.CreateMedievalButton("IntermissionSaveButton", intermissionPanel.transform, "SAVE RUN", new Color(0.30f, 0.36f, 0.20f, 1f), new Vector2(0.51f, 0.045f), new Vector2(0.675f, 0.13f), 17);
            Button nextWaveBtn = MedievalUiTheme.CreateMedievalButton("NextWaveButton", intermissionPanel.transform, "⚔ NEXT WAVE ⚔", new Color(0.76f, 0.54f, 0.14f, 1f), new Vector2(0.685f, 0.045f), new Vector2(0.955f, 0.13f), 18, MedievalUiTheme.ParchmentCream);

            // =========================================================================
            // 2b. INTERMISSION ARMORY DRAWER
            // =========================================================================
            GameObject armoryPanel = MedievalUiTheme.CreateGildedPanel("IntermissionArmoryPanel", canvasGo.transform, new Vector2(0.32f, 0.12f), new Vector2(0.975f, 0.87f));
            bundle.IntermissionArmoryView = armoryPanel.AddComponent<IntermissionArmoryView>();

            Text armoryHeader = MedievalUiTheme.CreateStyledText("ArmoryHeaderText", armoryPanel.transform, "⚔ WAR CHEST — OWNED WEAPONS (1) ⚔", 26, TextAnchor.MiddleCenter, MedievalUiTheme.BrightCoinGold, new Vector2(0.05f, 0.88f), new Vector2(0.95f, 0.96f), addOutline: true);
            Text armoryEquippedSummary = MedievalUiTheme.CreateStyledText("ArmoryEquippedSummary", armoryPanel.transform, "EQUIPPED:", 17, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, new Vector2(0.05f, 0.80f), new Vector2(0.95f, 0.88f));

            GameObject scrollGo = MedievalUiTheme.CreatePlainPanel("ArmoryScrollArea", armoryPanel.transform, new Color(0.07f, 0.05f, 0.05f, 0.85f), new Vector2(0.045f, 0.155f), new Vector2(0.955f, 0.79f));
            ScrollRect scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.scrollSensitivity = 28f;
            scrollGo.AddComponent<RectMask2D>();

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(scrollGo.transform, worldPositionStays: false);
            RectTransform contentRt = contentGo.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = contentGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.padding = new RectOffset(10, 10, 10, 10);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            ContentSizeFitter csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = scrollGo.GetComponent<RectTransform>();
            scrollRect.content = contentRt;

            Button closeArmoryBtn = MedievalUiTheme.CreateMedievalButton("CloseArmoryButton", armoryPanel.transform, "BACK TO GILDED WHEEL", new Color(0.58f, 0.22f, 0.16f, 1f), new Vector2(0.26f, 0.045f), new Vector2(0.74f, 0.13f), 19);

            // =========================================================================
            // 3. PAUSE / GAME OVER / VICTORY OVERLAY
            // =========================================================================
            GameObject overlayPanel = MedievalUiTheme.CreateGildedPanel("RunEndOverlayPanel", canvasGo.transform, new Vector2(0.26f, 0.16f), new Vector2(0.74f, 0.84f));
            bundle.RunEndOverlayView = overlayPanel.AddComponent<RunEndOverlayView>();

            Text overlayTitle = MedievalUiTheme.CreateStyledText("OverlayTitle", overlayPanel.transform, "⚔  PAUSED  ⚔", 36, TextAnchor.MiddleCenter, MedievalUiTheme.BrightCoinGold, new Vector2(0.06f, 0.78f), new Vector2(0.94f, 0.94f), addOutline: true);
            Text overlaySubtitle = MedievalUiTheme.CreateStyledText("OverlaySubtitle", overlayPanel.transform, string.Empty, 19, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, new Vector2(0.08f, 0.62f), new Vector2(0.92f, 0.77f));

            Button resumeBtn = MedievalUiTheme.CreateMedievalButton("ResumeButton", overlayPanel.transform, "RESUME SLAUGHTER", new Color(0.24f, 0.46f, 0.22f, 1f), new Vector2(0.20f, 0.49f), new Vector2(0.80f, 0.59f), 20);
            Button pauseSaveLoadBtn = MedievalUiTheme.CreateMedievalButton("PauseSaveLoadButton", overlayPanel.transform, "SAVE / LOAD RUN", new Color(0.68f, 0.48f, 0.14f, 1f), new Vector2(0.20f, 0.37f), new Vector2(0.80f, 0.47f), 19);
            Button pauseSettingsBtn = MedievalUiTheme.CreateMedievalButton("PauseSettingsButton", overlayPanel.transform, "SETTINGS & CONTROLS", new Color(0.36f, 0.27f, 0.19f, 1f), new Vector2(0.20f, 0.25f), new Vector2(0.80f, 0.35f), 19);
            Button restartBtn = MedievalUiTheme.CreateMedievalButton("RestartButton", overlayPanel.transform, "RESTART RUN (WAVE 1)", new Color(0.60f, 0.16f, 0.14f, 1f), new Vector2(0.20f, 0.13f), new Vector2(0.80f, 0.23f), 19);
            Button pauseMainMenuBtn = MedievalUiTheme.CreateMedievalButton("PauseMainMenuButton", overlayPanel.transform, "MAIN MENU", new Color(0.24f, 0.20f, 0.18f, 1f), new Vector2(0.20f, 0.03f), new Vector2(0.80f, 0.115f), 18);

            // =========================================================================
            // 4. MAIN MENU (OVER LIVE 3D SLAVICA ARENA VISTA)
            // =========================================================================
            GameObject mainMenuRoot = MedievalUiTheme.CreatePlainPanel("MainMenuRoot", canvasGo.transform, new Color(0.05f, 0.03f, 0.03f, 0.36f), Vector2.zero, Vector2.one);
            bundle.MainMenuView = mainMenuRoot.AddComponent<MainMenuView>();

            GameObject titlePlaque = MedievalUiTheme.CreateGoreBannerPanel("TitleGoreCrest", mainMenuRoot.transform, new Vector2(0.18f, 0.70f), new Vector2(0.82f, 0.94f));
            Text titleText = MedievalUiTheme.CreateStyledText(
                "GameTitleText",
                titlePlaque.transform,
                "<color=#F5CF58><b>GOLD</b></color>  <color=#EFE3C8>&</color>  <color=#D62822><b>GORE</b></color>",
                66,
                TextAnchor.MiddleCenter,
                MedievalUiTheme.BrightCoinGold,
                new Vector2(0.05f, 0.36f),
                new Vector2(0.95f, 0.90f),
                addOutline: true);
            titleText.gameObject.AddComponent<UiGoldShimmer>();
            MedievalUiTheme.CreateStyledText(
                "GameSubtitleText",
                titlePlaque.transform,
                "✦  THE CURSED WHEEL OF SLAVICA — 100 WAVES OF BLOOD & FORTUNE  ✦",
                20,
                TextAnchor.MiddleCenter,
                MedievalUiTheme.ParchmentCream,
                new Vector2(0.06f, 0.12f),
                new Vector2(0.94f, 0.36f),
                addOutline: true);

            GameObject menuButtonsPlaque = MedievalUiTheme.CreateGildedPanel("MainMenuButtonsPlaque", mainMenuRoot.transform, new Vector2(0.06f, 0.14f), new Vector2(0.42f, 0.66f));
            Button continueBtn = MedievalUiTheme.CreateMedievalButton("ContinueRunButton", menuButtonsPlaque.transform, "CONTINUE RUN", new Color(0.72f, 0.52f, 0.15f, 1f), new Vector2(0.08f, 0.78f), new Vector2(0.92f, 0.92f), 19, MedievalUiTheme.ParchmentCream);
            Button newRunBtn = MedievalUiTheme.CreateMedievalButton("NewRunButton", menuButtonsPlaque.transform, "⚔  NEW RUN (STORY INTRO)", new Color(0.64f, 0.15f, 0.12f, 1f), new Vector2(0.08f, 0.60f), new Vector2(0.92f, 0.74f), 20);
            Button loadGameBtn = MedievalUiTheme.CreateMedievalButton("LoadGameButton", menuButtonsPlaque.transform, "LOAD SAVED RUN", new Color(0.36f, 0.27f, 0.18f, 1f), new Vector2(0.08f, 0.42f), new Vector2(0.92f, 0.56f), 19);
            Button settingsMenuBtn = MedievalUiTheme.CreateMedievalButton("MainMenuSettingsButton", menuButtonsPlaque.transform, "SETTINGS & CONTROLS", new Color(0.30f, 0.24f, 0.18f, 1f), new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.38f), 19);
            Button quitBtn = MedievalUiTheme.CreateMedievalButton("QuitGameButton", menuButtonsPlaque.transform, "ABANDON PIT (QUIT)", new Color(0.24f, 0.12f, 0.11f, 1f), new Vector2(0.08f, 0.07f), new Vector2(0.92f, 0.20f), 18);

            GameObject chroniclePlaque = MedievalUiTheme.CreateIronPanel("CareerChroniclePlaque", mainMenuRoot.transform, new Vector2(0.56f, 0.14f), new Vector2(0.94f, 0.40f));
            Text careerLedgerText = MedievalUiTheme.CreateStyledText("CareerLedgerText", chroniclePlaque.transform, "CHALLENGER CHRONICLE", 18, TextAnchor.UpperLeft, MedievalUiTheme.ParchmentCream, new Vector2(0.06f, 0.08f), new Vector2(0.94f, 0.92f));
            careerLedgerText.lineSpacing = 1.25f;

            // =========================================================================
            // 5. STORY INTRO CINEMATIC LETTERBOX OVERLAY
            // =========================================================================
            var storyRoot = new GameObject("StoryCinematicOverlay");
            storyRoot.transform.SetParent(canvasGo.transform, worldPositionStays: false);
            RectTransform storyRt = storyRoot.AddComponent<RectTransform>();
            storyRt.anchorMin = Vector2.zero;
            storyRt.anchorMax = Vector2.one;
            storyRt.offsetMin = Vector2.zero;
            storyRt.offsetMax = Vector2.zero;
            bundle.StoryOverlayView = storyRoot.AddComponent<StoryCinematicOverlayView>();

            MedievalUiTheme.CreatePlainPanel("TopLetterbox", storyRoot.transform, new Color(0.04f, 0.02f, 0.02f, 0.94f), new Vector2(0f, 0.87f), Vector2.one);
            GameObject bottomLetterbox = MedievalUiTheme.CreatePlainPanel("BottomLetterbox", storyRoot.transform, new Color(0.04f, 0.02f, 0.02f, 0.95f), Vector2.zero, new Vector2(1f, 0.25f));

            Text storyChapterTitle = MedievalUiTheme.CreateStyledText("StoryChapterTitle", bottomLetterbox.transform, "I. THE BLOOD TAX OF SLAVICA", 26, TextAnchor.MiddleCenter, MedievalUiTheme.BrightCoinGold, new Vector2(0.08f, 0.62f), new Vector2(0.92f, 0.92f), addOutline: true);
            Text storyBodyText = MedievalUiTheme.CreateStyledText("StoryBodyText", bottomLetterbox.transform, string.Empty, 21, TextAnchor.MiddleCenter, MedievalUiTheme.ParchmentCream, new Vector2(0.10f, 0.20f), new Vector2(0.90f, 0.62f));

            GameObject storyProgBg = MedievalUiTheme.CreatePlainPanel("StoryProgressBg", bottomLetterbox.transform, new Color(0.16f, 0.10f, 0.08f, 1f), new Vector2(0.18f, 0.07f), new Vector2(0.82f, 0.12f));
            GameObject storyProgFill = MedievalUiTheme.CreatePlainPanel("StoryProgressFill", storyProgBg.transform, MedievalUiTheme.AntiqueGold, Vector2.zero, new Vector2(0f, 1f));

            Button skipIntroBtn = MedievalUiTheme.CreateMedievalButton("SkipIntroButton", storyRoot.transform, "SKIP INTRO [SPACE]", new Color(0.56f, 0.39f, 0.14f, 0.95f), new Vector2(0.80f, 0.89f), new Vector2(0.97f, 0.97f), 17);

            // =========================================================================
            // 6. SETTINGS & SAVE/LOAD MODAL LAYERS (Topmost Z-Order)
            // =========================================================================
            bundle.SettingsMenuView = SettingsMenuView.BuildRuntimeView(canvasGo.transform);
            bundle.SettingsMenuView.Bind(
                settingsService: settingsService,
                inputActionsAsset: playerActor != null ? playerActor.InputActionsAsset : null,
                onClosed: () => bundle.HudView?.RefreshControlsAndWeaponReadout(),
                onBindingsChanged: () => bundle.HudView?.RefreshControlsAndWeaponReadout());

            var saveLoadHost = new GameObject("SaveLoadMenuHost");
            saveLoadHost.transform.SetParent(canvasGo.transform, worldPositionStays: false);
            bundle.SaveLoadMenuView = saveLoadHost.AddComponent<SaveLoadMenuView>();
            bundle.SaveLoadMenuView.BuildAndBind(
                canvasParent: canvasGo.transform,
                saveService: saveService,
                onSaveToSlotRequested: onSaveToSlotRequested,
                onLoadFromSlotRequested: slot =>
                {
                    onContinueOrLoadSlot?.Invoke(slot);
                    return true;
                },
                onClosed: () => bundle.MainMenuView?.RefreshMenuData());

            // =========================================================================
            // 7. BIND ALL VIEWS
            // =========================================================================
            bundle.HudView.Bind(
                playerHealth: playerActor.Health,
                playerStats: playerActor.Stats,
                goldWallet: gamblingController.Wallet,
                waveManager: waveManager,
                healthText: healthText,
                healthFillImage: healthFillImg,
                goldText: goldText,
                waveText: waveText,
                enemiesRemainingText: enemiesText,
                statsSheetText: statsSheetText,
                statsPanelRoot: statsPanel,
                damageFilterImage: damageFilterImg,
                runStateProvider: runStateController,
                gamblingController: gamblingController,
                bossHealthPanelRoot: bossPanel,
                bossNameText: bossNameText,
                bossHealthFillImage: bossBarFillImg,
                bossHealthValueText: bossHpValueText,
                announcementPanelRoot: announcementPanel,
                announcementTitleText: announcementTitle,
                announcementSubtitleText: announcementSubtitle,
                playerWeaponController: playerActor.WeaponController,
                crosshairImage: crosshairImg,
                equippedWeaponText: equippedWeaponText,
                abilityStatusText: abilityStatusText,
                controlsHintText: controlsHintText,
                interactPromptRoot: interactPrompt,
                interactPromptText: interactPromptText,
                combatHudGroupRoot: combatHudGroup,
                playerActor: playerActor,
                allyManager: allyManager,
                alliesStatusPanelRoot: alliesStatusPanel,
                alliesStatusText: alliesStatusText);

            bundle.IntermissionArmoryView.Bind(
                inventory: weaponInventory,
                runStateProvider: runStateController,
                wallet: gamblingController.Wallet,
                waveManager: waveManager,
                armoryRootPanel: armoryPanel,
                headerText: armoryHeader,
                equippedSummaryText: armoryEquippedSummary,
                weaponListContainer: contentRt,
                closeButton: closeArmoryBtn,
                font: font);

            armoryBtn.onClick.AddListener(() => bundle.IntermissionArmoryView?.OpenArmory());
            intermissionSaveBtn.onClick.AddListener(() => bundle.SaveLoadMenuView?.Open(allowSaving: true));

            bundle.IntermissionMenuView.Bind(
                gamblingController: gamblingController,
                waveManager: waveManager,
                runStateProvider: runStateController,
                menuRootPanel: intermissionPanel,
                headerText: intermissionHeader,
                goldAndCostText: intermissionGoldCost,
                wheelPocketDisplayText: wheelPocketText,
                wheelPocketBannerImage: wheelBannerImage,
                outcomeSummaryText: outcomeText,
                betRedButton: redBtn,
                betBlackButton: blackBtn,
                betGreenButton: greenBtn,
                nextWaveButton: nextWaveBtn,
                rouletteWheelDiscTransform: wheelDiscRt,
                rouletteWheelDiscImage: wheelDiscImage,
                allyManager: allyManager,
                engageAllyButton: engageAllyBtn,
                engageAllyButtonLabel: engageAllyBtnLabel);

            bundle.RunEndOverlayView.Bind(
                runStateController: runStateController,
                onRestartRequested: onRestartRequested,
                overlayPanel: overlayPanel,
                titleText: overlayTitle,
                subtitleText: overlaySubtitle,
                resumeButton: resumeBtn,
                restartButton: restartBtn,
                saveLoadButton: pauseSaveLoadBtn,
                settingsButton: pauseSettingsBtn,
                mainMenuButton: pauseMainMenuBtn,
                onSaveLoadRequested: () => bundle.SaveLoadMenuView?.Open(allowSaving: runStateController.CurrentState == RunState.Paused),
                onSettingsRequested: () => bundle.SettingsMenuView?.Open(),
                onMainMenuRequested: onReturnToMainMenuRequested);

            bundle.MainMenuView.Bind(
                rootPanel: mainMenuRoot,
                continueButton: continueBtn,
                newRunButton: newRunBtn,
                loadGameButton: loadGameBtn,
                settingsButton: settingsMenuBtn,
                quitButton: quitBtn,
                careerLedgerText: careerLedgerText,
                saveService: saveService,
                onContinueSlotRequested: onContinueOrLoadSlot,
                onNewRunRequested: onNewRunRequested,
                onOpenLoadMenuRequested: () => bundle.SaveLoadMenuView?.Open(allowSaving: false),
                onOpenSettingsRequested: () => bundle.SettingsMenuView?.Open(),
                onQuitRequested: onQuitRequested);

            bundle.StoryOverlayView.Bind(
                rootPanel: storyRoot,
                chapterTitleText: storyChapterTitle,
                bodyCaptionText: storyBodyText,
                progressFillImage: storyProgFill.GetComponent<Image>(),
                skipButton: skipIntroBtn,
                onSkipRequested: onSkipIntroRequested);

            return bundle;
        }
    }
}
