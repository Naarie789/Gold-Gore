using GoldAndGore.Combat;
using GoldAndGore.Enemies;
using GoldAndGore.Gambling;
using GoldAndGore.Player;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using GoldAndGore.UI;
using GoldAndGore.Waves;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GoldAndGore.Core
{
    /// <summary>
    /// Top-level scene bootstrapper that wires together <see cref="RunStateController"/>,
    /// <see cref="PlayerActor"/>, <see cref="RouletteGamblingController"/>, <see cref="WaveManager"/>,
    /// and the uGUI views (<see cref="ArenaHudView"/>, <see cref="IntermissionGamblingMenuView"/>, <see cref="RunEndOverlayView"/>).
    /// </summary>
    public sealed class ArenaRunBootstrapper : MonoBehaviour
    {
        [Header("Data Assets")]
        [SerializeField]
        private EntityStatsDefinition _playerStatsDefinition;

        [SerializeField]
        private WeaponDefinition _startingWeaponDefinition;

        [SerializeField]
        private GamblingConfig _gamblingConfig;

        [SerializeField]
        private WaveProgressionConfig _waveProgressionConfig;

        [SerializeField]
        private EnemyDefinition _fallbackEnemyDefinition;

        [SerializeField]
        private WeaponDropConfig _weaponDropConfig;

        [Header("Run Tuning")]
        [SerializeField]
        [Min(0)]
        private int _startingGold;

        [SerializeField]
        private bool _autoStartWaveOneOnAwake = true;

        [SerializeField]
        private bool _autoBuildCanvasIfMissing = true;

        [Header("Scene Components")]
        [SerializeField]
        private RunStateController _runStateController;

        [SerializeField]
        private PlayerActor _playerActor;

        [SerializeField]
        private RouletteGamblingController _gamblingController;

        [SerializeField]
        private WaveManager _waveManager;

        [SerializeField]
        private Transform[] _enemySpawnPoints;

        [Header("UI Views")]
        [SerializeField]
        private ArenaHudView _hudView;

        [SerializeField]
        private IntermissionGamblingMenuView _intermissionMenuView;

        [SerializeField]
        private IntermissionArmoryView _intermissionArmoryView;

        [SerializeField]
        private RunEndOverlayView _runEndOverlayView;

        private PlayerWeaponInventory _weaponInventory;
        private WeaponDropService _weaponDropService;
        private Text _armoryButtonLabel;
        private Vector3 _initialPlayerPosition;
        private Quaternion _initialPlayerRotation;
        private bool _isInitialized;

        public RunStateController RunStateController => _runStateController;
        public PlayerActor PlayerActor => _playerActor;
        public RouletteGamblingController GamblingController => _gamblingController;
        public WaveManager WaveManager => _waveManager;
        public ArenaHudView HudView => _hudView;
        public IntermissionGamblingMenuView IntermissionMenuView => _intermissionMenuView;
        public IntermissionArmoryView IntermissionArmoryView => _intermissionArmoryView;
        public RunEndOverlayView RunEndOverlayView => _runEndOverlayView;
        public PlayerWeaponInventory WeaponInventory => _weaponInventory;
        public WeaponDropService WeaponDropService => _weaponDropService;

        private void Awake()
        {
            if (!_isInitialized)
            {
                InitializeRun(_autoStartWaveOneOnAwake);
            }
        }

        private void OnDestroy()
        {
            if (_waveManager != null)
            {
                _waveManager.EnemyKilledInWave -= OnWaveEnemyKilledForDrops;
            }

            if (_weaponInventory != null)
            {
                _weaponInventory.WeaponUnlocked -= OnInventoryWeaponUnlocked;
                _weaponInventory.WeaponSold -= OnInventoryWeaponSold;
            }
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                TogglePause();
            }
        }

        public void InitializeRun(bool startWaveOne = true, IRandomSource randomSource = null)
        {
            NormalizeSceneArenaProps();

            GameAudioPresenter audioPresenter = GetComponent<GameAudioPresenter>();
            if (audioPresenter == null)
            {
                audioPresenter = gameObject.AddComponent<GameAudioPresenter>();
            }
            audioPresenter.Initialize();

            if (_runStateController == null)
            {
                _runStateController = GetComponent<RunStateController>();
                if (_runStateController == null)
                {
                    _runStateController = gameObject.AddComponent<RunStateController>();
                }
            }

            _runStateController.Initialize(RunState.WaitingToStart);

            if (_playerActor == null)
            {
                _playerActor = FindAnyObjectByType<PlayerActor>();
                if (_playerActor == null)
                {
                    var playerGo = new GameObject("Rio_PlayerActor");
                    _playerActor = playerGo.AddComponent<PlayerActor>();
                }
            }

            SnapTransformToWalkableGround(_playerActor.transform, 0.05f);
            _initialPlayerPosition = _playerActor.transform.position;
            _initialPlayerRotation = _playerActor.transform.rotation;

            // Ensure a NavMeshSurface is baked around the arena so enemies pathfind intelligently around map obstacles
            ArenaNavMeshBuilder.EnsureArenaNavMeshBuilt(_initialPlayerPosition, forceRebuild: false);

            _playerActor.Initialize(
                statsDefinition: _playerStatsDefinition,
                startingWeapon: _startingWeaponDefinition,
                runStateController: _runStateController,
                randomSource: randomSource);

            if (_gamblingController == null)
            {
                _gamblingController = GetComponent<RouletteGamblingController>();
                if (_gamblingController == null)
                {
                    _gamblingController = gameObject.AddComponent<RouletteGamblingController>();
                }
            }

            if (_waveManager == null)
            {
                _waveManager = GetComponent<WaveManager>();
                if (_waveManager == null)
                {
                    _waveManager = gameObject.AddComponent<WaveManager>();
                }
            }

            _gamblingController.Initialize(
                playerStats: _playerActor.Stats,
                runStateProvider: _runStateController,
                randomSource: randomSource,
                startingGold: _startingGold,
                configOverride: _gamblingConfig,
                waveNumberProvider: () => _waveManager != null ? _waveManager.CurrentWaveNumber : 1);

            _waveManager.Initialize(
                config: _waveProgressionConfig,
                playerTransform: _playerActor.transform,
                playerDamageable: _playerActor.Health,
                goldWallet: _gamblingController.Wallet,
                runStateController: _runStateController,
                randomSource: randomSource,
                fallbackEnemyDefinition: _fallbackEnemyDefinition,
                spawnPoints: _enemySpawnPoints);

            _weaponInventory = new PlayerWeaponInventory(
                weaponController: _playerActor.WeaponController,
                starterWeapon: _playerActor.WeaponController != null ? _playerActor.WeaponController.EquippedWeapon : _startingWeaponDefinition,
                runStateProvider: _runStateController);

            _weaponDropService = new WeaponDropService(
                config: _weaponDropConfig,
                inventory: _weaponInventory,
                randomSource: randomSource);

            _waveManager.EnemyKilledInWave -= OnWaveEnemyKilledForDrops;
            _waveManager.EnemyKilledInWave += OnWaveEnemyKilledForDrops;
            _weaponInventory.WeaponUnlocked -= OnInventoryWeaponUnlocked;
            _weaponInventory.WeaponUnlocked += OnInventoryWeaponUnlocked;
            _weaponInventory.WeaponSold -= OnInventoryWeaponSold;
            _weaponInventory.WeaponSold += OnInventoryWeaponSold;

            if (_autoBuildCanvasIfMissing && (_hudView == null || _intermissionMenuView == null || _runEndOverlayView == null))
            {
                BuildRuntimeCanvasAndViews();
            }

            if (_hudView != null)
            {
                _hudView.Bind(
                    playerHealth: _playerActor.Health,
                    playerStats: _playerActor.Stats,
                    goldWallet: _gamblingController.Wallet,
                    waveManager: _waveManager,
                    runStateProvider: _runStateController,
                    gamblingController: _gamblingController,
                    playerWeaponController: _playerActor.WeaponController);
            }

            if (_intermissionMenuView != null)
            {
                _intermissionMenuView.Bind(
                    gamblingController: _gamblingController,
                    waveManager: _waveManager,
                    runStateProvider: _runStateController);
            }

            if (_runEndOverlayView != null)
            {
                _runEndOverlayView.Bind(
                    runStateController: _runStateController,
                    onRestartRequested: RestartRun);
            }

            RefreshArmoryButtonLabel();
            _isInitialized = true;

            if (startWaveOne)
            {
                _waveManager.StartRun();
            }
        }

        public void TogglePause()
        {
            if (_runStateController == null)
            {
                return;
            }

            if (_runStateController.CurrentState == RunState.Paused)
            {
                _runStateController.TryResume();
            }
            else
            {
                _runStateController.TryPause();
            }
        }

        public void RestartRun()
        {
            if (!_isInitialized)
            {
                InitializeRun(startWaveOne: true);
                return;
            }

            _waveManager.DespawnAllActiveEnemies();

            if (_playerActor != null)
            {
                CharacterController cc = _playerActor.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                _playerActor.transform.SetPositionAndRotation(_initialPlayerPosition, _initialPlayerRotation);
                if (cc != null) cc.enabled = true;

                _playerActor.Stats.ClearModifiers();
                _playerActor.Health.ResetHealth();
            }

            _gamblingController.Wallet.Reset(_startingGold);
            _gamblingController.GamblingService.ResetRun();
            _weaponInventory?.ResetToStarter(_startingWeaponDefinition);
            _intermissionArmoryView?.CloseArmory();
            _intermissionArmoryView?.RefreshArmoryList();
            RefreshArmoryButtonLabel();

            _runStateController.ResetRun(RunState.WaitingToStart);
            _waveManager.StartRun();
            _hudView?.RefreshAll();
            _intermissionMenuView?.RefreshMenuState();
        }

        private void OnWaveEnemyKilledForDrops(EnemyActor enemy, int remainingCount)
        {
            if (enemy == null || _weaponDropService == null)
            {
                return;
            }

            EnemyArchetypeCategory category = enemy.Definition != null
                ? enemy.Definition.Category
                : EnemyArchetypeCategory.Basic;

            WeaponDropOutcome outcome = _weaponDropService.RollDropForEnemyKill(
                category,
                Mathf.Max(1, _waveManager != null ? _waveManager.CurrentWaveNumber : 1));

            if (outcome.DroppedWeapon && outcome.WeaponInstance != null)
            {
                WeaponInstance dropped = outcome.WeaponInstance;
                Color rarityColor = IntermissionArmoryView.GetRarityColor(dropped.Rarity);
                FloatingDamageNumberSpawner.SpawnStatusText(
                    enemy.transform.position + (Vector3.up * 2.1f),
                    $"DROP: Lv.{dropped.Level} {dropped.DisplayName.ToUpperInvariant()}!",
                    rarityColor);

                GameAudioPresenter.Instance?.PlayRouletteWin(dropped.Rarity >= WeaponRarity.Epic);
                _hudView?.ShowAnnouncement(
                    $"⚔ Lv.{dropped.Level} {dropped.DisplayName.ToUpperInvariant()} ⚔",
                    $"{dropped.Rarity} Weapon — Equip or Sell between waves in the Armory!",
                    rarityColor,
                    durationSeconds: 3.1f);
            }
        }

        private void OnInventoryWeaponUnlocked(WeaponInstance _)
        {
            RefreshArmoryButtonLabel();
        }

        private void OnInventoryWeaponSold(WeaponInstance _, int __)
        {
            RefreshArmoryButtonLabel();
        }

        private void RefreshArmoryButtonLabel()
        {
            if (_armoryButtonLabel != null && _weaponInventory != null)
            {
                _armoryButtonLabel.text = $"ARMORY ({_weaponInventory.OwnedCount})";
            }
        }

        private static void NormalizeSceneArenaProps()
        {
            // If a full map environment exists (e.g. Slavica Free 2022 Version), hide/remove any fallback primitive Arena_Floor
            bool hasMapEnvironment = GameObject.Find("Terrain") != null || GameObject.Find("Environments") != null;
            if (hasMapEnvironment)
            {
                GameObject fallbackFloor = GameObject.Find("Arena_Floor");
                if (fallbackFloor != null)
                {
                    fallbackFloor.SetActive(false);
                }
            }

            // Ensure the decorative gambling table prop is scaled to 0.4 and sits on the ground
            GameObject tableProp = GameObject.Find("Arena_GamblingTableProp");
            if (tableProp != null)
            {
                tableProp.transform.localScale = new Vector3(0.4f, 0.4f, 0.4f);
                SnapTransformToWalkableGround(tableProp.transform, 0f);

                GameObject diceProp = GameObject.Find("Arena_GamblingDiceProp");
                if (diceProp != null)
                {
                    diceProp.transform.localScale = new Vector3(0.18f, 0.18f, 0.18f);
                    diceProp.transform.position = tableProp.transform.position + new Vector3(0.18f, 0.42f, -0.12f);
                }
            }
        }

        private static void SnapTransformToWalkableGround(Transform target, float heightOffset)
        {
            if (target == null)
            {
                return;
            }

            CharacterController cc = target.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            Vector3 origin = target.position + (Vector3.up * 45f);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y >= 0.45f && hit.collider.transform.root != target.root)
                {
                    target.position = hit.point + new Vector3(0f, heightOffset, 0f);
                }
            }

            if (cc != null) cc.enabled = true;
        }

        private void BuildRuntimeCanvasAndViews()
        {
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.transform.SetParent(transform, worldPositionStays: false);
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
            }

            var canvasGo = new GameObject("GoldAndGore_ArenaCanvas");
            canvasGo.transform.SetParent(transform, worldPositionStays: false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            Font defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // 1. HUD Layer
            var hudGo = CreateUiPanel("ArenaHUD", canvasGo.transform, new Color(0f, 0f, 0f, 0f), Vector2.zero, Vector2.one);
            hudGo.GetComponent<Image>().raycastTarget = false;
            _hudView = hudGo.AddComponent<ArenaHudView>();

            // Full-screen subtle red damage & under-20% low-health filter overlay
            var damageFilterGo = CreateUiPanel("DamageRedFilterOverlay", hudGo.transform, new Color(0.76f, 0.04f, 0.04f, 0f), Vector2.zero, Vector2.one);
            Image damageFilterImg = damageFilterGo.GetComponent<Image>();
            damageFilterImg.raycastTarget = false;

            // Center Crosshair (flashes White on normal hit, Bright Yellow on Critical Hit)
            var crosshair = CreateUiPanel("Crosshair", hudGo.transform, new Color(1f, 0.9f, 0.6f, 0.85f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            crosshair.GetComponent<RectTransform>().sizeDelta = new Vector2(7f, 7f);
            Image crosshairImg = crosshair.GetComponent<Image>();
            crosshairImg.raycastTarget = false;

            // Top-left Health & Gold bar
            var topLeftPanel = CreateUiPanel("TopLeftStatus", hudGo.transform, new Color(0.08f, 0.06f, 0.06f, 0.82f), new Vector2(0.015f, 0.84f), new Vector2(0.26f, 0.98f));
            var healthBg = CreateUiPanel("HealthBarBg", topLeftPanel.transform, new Color(0.22f, 0.04f, 0.04f, 1f), new Vector2(0.05f, 0.55f), new Vector2(0.95f, 0.88f));
            var healthFillGo = CreateUiPanel("HealthBarFill", healthBg.transform, new Color(0.82f, 0.14f, 0.14f, 1f), Vector2.zero, Vector2.one);
            Image healthFillImg = healthFillGo.GetComponent<Image>();
            healthFillImg.type = Image.Type.Filled;
            healthFillImg.fillMethod = Image.FillMethod.Horizontal;

            Text healthText = CreateUiText("HealthText", healthBg.transform, defaultFont, "HP: 100 / 100", 22, TextAnchor.MiddleCenter, Color.white);
            Text goldText = CreateUiText("GoldText", topLeftPanel.transform, defaultFont, "GOLD: 0", 24, TextAnchor.MiddleLeft, new Color(1f, 0.84f, 0.25f), new Vector2(0.06f, 0.08f), new Vector2(0.95f, 0.48f));

            // Top-right Wave & Enemies panel
            var topRightPanel = CreateUiPanel("TopRightWaves", hudGo.transform, new Color(0.08f, 0.06f, 0.06f, 0.82f), new Vector2(0.74f, 0.84f), new Vector2(0.985f, 0.98f));
            Text waveText = CreateUiText("WaveText", topRightPanel.transform, defaultFont, "WAVE: 1 / 100", 26, TextAnchor.MiddleCenter, new Color(0.95f, 0.88f, 0.72f), new Vector2(0.05f, 0.50f), new Vector2(0.95f, 0.92f));
            Text enemiesText = CreateUiText("EnemiesText", topRightPanel.transform, defaultFont, "ENEMIES: 5", 22, TextAnchor.MiddleCenter, new Color(0.9f, 0.45f, 0.45f), new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.48f));

            // Bottom-right Controls Reminder (Attack, Parry, Dash)
            var controlsPanel = CreateUiPanel("ControlsHintPanel", hudGo.transform, new Color(0.06f, 0.05f, 0.05f, 0.70f), new Vector2(0.74f, 0.02f), new Vector2(0.985f, 0.11f));
            CreateUiText("ControlsHintText", controlsPanel.transform, defaultFont, "<b>LMB (Hold)</b>: Attack   |   <b>RMB / F</b>: Parry\n<b>Left Alt / Q</b>: Dash   |   <b>Shift</b>: Sprint", 16, TextAnchor.MiddleCenter, new Color(0.90f, 0.86f, 0.78f), new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f));

            // Top-Center Boss Health Bar (Hidden until a Boss Enemy spawns!)
            var bossPanel = CreateUiPanel("BossHealthPanel", hudGo.transform, new Color(0.08f, 0.04f, 0.04f, 0.90f), new Vector2(0.29f, 0.87f), new Vector2(0.71f, 0.98f));
            Text bossNameText = CreateUiText("BossNameText", bossPanel.transform, defaultFont, "⚔ USURPER KING — BOSS ⚔", 23, TextAnchor.MiddleCenter, new Color(1f, 0.82f, 0.28f), new Vector2(0.04f, 0.52f), new Vector2(0.96f, 0.94f));
            var bossBarBg = CreateUiPanel("BossBarBg", bossPanel.transform, new Color(0.20f, 0.03f, 0.03f, 1f), new Vector2(0.04f, 0.12f), new Vector2(0.96f, 0.48f));
            var bossBarFillGo = CreateUiPanel("BossBarFill", bossBarBg.transform, new Color(0.88f, 0.12f, 0.18f, 1f), Vector2.zero, Vector2.one);
            Image bossBarFillImg = bossBarFillGo.GetComponent<Image>();
            Text bossHpValueText = CreateUiText("BossHpValueText", bossBarBg.transform, defaultFont, "260 / 260", 18, TextAnchor.MiddleCenter, Color.white);
            bossPanel.SetActive(false);

            // Center-Upper Wave & Boss Event Announcement Banner
            var announcementPanel = CreateUiPanel("WaveAnnouncementPanel", hudGo.transform, new Color(0.05f, 0.03f, 0.03f, 0.84f), new Vector2(0.24f, 0.68f), new Vector2(0.76f, 0.82f));
            announcementPanel.GetComponent<Image>().raycastTarget = false;
            Text announcementTitle = CreateUiText("AnnouncementTitle", announcementPanel.transform, defaultFont, "WAVE 1", 34, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.32f), new Vector2(0.04f, 0.44f), new Vector2(0.96f, 0.94f));
            announcementTitle.raycastTarget = false;
            Text announcementSubtitle = CreateUiText("AnnouncementSubtitle", announcementPanel.transform, defaultFont, "Survive the Assault", 21, TextAnchor.MiddleCenter, new Color(0.94f, 0.90f, 0.84f), new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.44f));
            announcementSubtitle.raycastTarget = false;
            announcementPanel.SetActive(false);

            // Large 10-Stat Sheet (Displayed ONLY during Intermission Gambling alongside the Roulette menu!)
            var statsPanel = CreateUiPanel("StatsSheetPanel", canvasGo.transform, new Color(0.06f, 0.05f, 0.05f, 0.94f), new Vector2(0.03f, 0.14f), new Vector2(0.30f, 0.86f));
            Text statsSheetText = CreateUiText("StatsSheetText", statsPanel.transform, defaultFont, "PLAYER ATTRIBUTES", 22, TextAnchor.UpperLeft, new Color(0.94f, 0.91f, 0.85f), new Vector2(0.07f, 0.05f), new Vector2(0.93f, 0.95f));
            statsSheetText.lineSpacing = 1.18f;

            // 2. Intermission Roulette Gambling Menu Layer (Positioned beside the large Stats Sheet)
            var intermissionPanel = CreateUiPanel("IntermissionGamblingPanel", canvasGo.transform, new Color(0.05f, 0.04f, 0.04f, 0.94f), new Vector2(0.32f, 0.14f), new Vector2(0.96f, 0.86f));
            _intermissionMenuView = intermissionPanel.AddComponent<IntermissionGamblingMenuView>();

            _hudView.Bind(
                playerHealth: _playerActor.Health,
                playerStats: _playerActor.Stats,
                goldWallet: _gamblingController.Wallet,
                waveManager: _waveManager,
                healthText: healthText,
                healthFillImage: healthFillImg,
                goldText: goldText,
                waveText: waveText,
                enemiesRemainingText: enemiesText,
                statsSheetText: statsSheetText,
                statsPanelRoot: statsPanel,
                damageFilterImage: damageFilterImg,
                runStateProvider: _runStateController,
                gamblingController: _gamblingController,
                bossHealthPanelRoot: bossPanel,
                bossNameText: bossNameText,
                bossHealthFillImage: bossBarFillImg,
                bossHealthValueText: bossHpValueText,
                announcementPanelRoot: announcementPanel,
                announcementTitleText: announcementTitle,
                announcementSubtitleText: announcementSubtitle,
                playerWeaponController: _playerActor.WeaponController,
                crosshairImage: crosshairImg);

            Text intermissionHeader = CreateUiText("HeaderText", intermissionPanel.transform, defaultFont, "WAVE CLEARED — ROULETTE GAMBLE", 30, TextAnchor.MiddleCenter, new Color(1f, 0.84f, 0.28f), new Vector2(0.05f, 0.88f), new Vector2(0.95f, 0.97f));
            Text intermissionGoldCost = CreateUiText("GoldAndCostText", intermissionPanel.transform, defaultFont, "GOLD: 0 | NEXT GAMBLE COST: 10", 22, TextAnchor.MiddleCenter, Color.white, new Vector2(0.05f, 0.80f), new Vector2(0.95f, 0.88f));

            // 37-Pocket Spinning European Roulette Wheel Presentation (18 Red, 18 Black, 1 Green)
            var wheelContainer = CreateUiPanel("RouletteWheelContainer", intermissionPanel.transform, new Color(0f, 0f, 0f, 0f), new Vector2(0.5f, 0.64f), new Vector2(0.5f, 0.64f));
            RectTransform wheelContainerRt = wheelContainer.GetComponent<RectTransform>();
            wheelContainerRt.sizeDelta = new Vector2(216f, 216f);
            wheelContainer.GetComponent<Image>().raycastTarget = false;

            var wheelDiscGo = CreateUiPanel("RouletteWheelDisc", wheelContainer.transform, Color.white, Vector2.zero, Vector2.one);
            RectTransform wheelDiscRt = wheelDiscGo.GetComponent<RectTransform>();
            Image wheelDiscImage = wheelDiscGo.GetComponent<Image>();
            wheelDiscImage.sprite = RouletteWheelVisualGenerator.GetOrCreateWheelSprite();
            wheelDiscImage.preserveAspect = true;
            wheelDiscImage.raycastTarget = false;

            // Golden 12 o'clock pointer marker indicating the winning pocket at the top of the wheel
            Text wheelTopPointer = CreateUiText("WheelTopPointer", wheelContainer.transform, defaultFont, "<b>▼</b>", 28, TextAnchor.UpperCenter, new Color(1f, 0.86f, 0.22f, 1f), new Vector2(0.35f, 0.86f), new Vector2(0.65f, 1.12f));
            wheelTopPointer.raycastTarget = false;

            var wheelBanner = CreateUiPanel("WheelPocketBanner", intermissionPanel.transform, new Color(0.16f, 0.14f, 0.14f, 1f), new Vector2(0.15f, 0.41f), new Vector2(0.85f, 0.49f));
            Image wheelBannerImage = wheelBanner.GetComponent<Image>();
            Text wheelPocketText = CreateUiText("WheelPocketText", wheelBanner.transform, defaultFont, "EUROPEAN ROULETTE WHEEL (18 RED / 18 BLACK / 1 GREEN)", 21, TextAnchor.MiddleCenter, Color.white);

            Text outcomeText = CreateUiText("OutcomeSummaryText", intermissionPanel.transform, defaultFont, "Choose Red (+100%), Black (+100%), or Green (+500%) to spin the 37-pocket wheel!", 19, TextAnchor.MiddleCenter, new Color(0.92f, 0.9f, 0.85f), new Vector2(0.06f, 0.29f), new Vector2(0.94f, 0.40f));

            Button redBtn = CreateUiButton("BetRedButton", intermissionPanel.transform, defaultFont, "BET RED (+100%)\n18 / 37", new Color(0.72f, 0.14f, 0.14f, 1f), new Vector2(0.07f, 0.15f), new Vector2(0.35f, 0.28f));
            Button blackBtn = CreateUiButton("BetBlackButton", intermissionPanel.transform, defaultFont, "BET BLACK (+100%)\n18 / 37", new Color(0.15f, 0.15f, 0.18f, 1f), new Vector2(0.37f, 0.15f), new Vector2(0.65f, 0.28f));
            Button greenBtn = CreateUiButton("BetGreenButton", intermissionPanel.transform, defaultFont, "BET GREEN (+500%)\n1 / 37", new Color(0.12f, 0.60f, 0.22f, 1f), new Vector2(0.67f, 0.15f), new Vector2(0.93f, 0.28f));
            Button armoryBtn = CreateUiButton("OpenArmoryButton", intermissionPanel.transform, defaultFont, "ARMORY (1)", new Color(0.22f, 0.34f, 0.56f, 1f), new Vector2(0.07f, 0.03f), new Vector2(0.39f, 0.13f));
            _armoryButtonLabel = armoryBtn.GetComponentInChildren<Text>();
            Button nextWaveBtn = CreateUiButton("NextWaveButton", intermissionPanel.transform, defaultFont, "CONTINUE TO NEXT WAVE", new Color(0.55f, 0.42f, 0.12f, 1f), new Vector2(0.42f, 0.03f), new Vector2(0.93f, 0.13f));

            // 2b. Intermission Armory (Weapon Switcher Drawer)
            var armoryPanel = CreateUiPanel("IntermissionArmoryPanel", canvasGo.transform, new Color(0.05f, 0.05f, 0.06f, 0.97f), new Vector2(0.32f, 0.14f), new Vector2(0.96f, 0.86f));
            _intermissionArmoryView = armoryPanel.AddComponent<IntermissionArmoryView>();

            Text armoryHeader = CreateUiText("ArmoryHeaderText", armoryPanel.transform, defaultFont, "ARMORY — UNLOCKED WEAPONS (1)", 28, TextAnchor.MiddleCenter, new Color(0.55f, 0.82f, 1f), new Vector2(0.04f, 0.88f), new Vector2(0.96f, 0.97f));
            Text armoryEquippedSummary = CreateUiText("ArmoryEquippedSummary", armoryPanel.transform, defaultFont, "EQUIPPED:", 18, TextAnchor.MiddleCenter, Color.white, new Vector2(0.04f, 0.80f), new Vector2(0.96f, 0.88f));

            var scrollGo = CreateUiPanel("ArmoryScrollArea", armoryPanel.transform, new Color(0.03f, 0.03f, 0.04f, 0.85f), new Vector2(0.04f, 0.16f), new Vector2(0.96f, 0.79f));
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

            Button closeArmoryBtn = CreateUiButton("CloseArmoryButton", armoryPanel.transform, defaultFont, "BACK TO ROULETTE", new Color(0.45f, 0.20f, 0.18f, 1f), new Vector2(0.28f, 0.04f), new Vector2(0.72f, 0.13f));

            _intermissionArmoryView.Bind(
                inventory: _weaponInventory,
                runStateProvider: _runStateController,
                wallet: _gamblingController.Wallet,
                waveManager: _waveManager,
                armoryRootPanel: armoryPanel,
                headerText: armoryHeader,
                equippedSummaryText: armoryEquippedSummary,
                weaponListContainer: contentRt,
                closeButton: closeArmoryBtn,
                font: defaultFont);

            armoryBtn.onClick.AddListener(() => _intermissionArmoryView?.OpenArmory());

            _intermissionMenuView.Bind(
                gamblingController: _gamblingController,
                waveManager: _waveManager,
                runStateProvider: _runStateController,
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
                rouletteWheelDiscImage: wheelDiscImage);

            // 3. Pause / Game Over / Victory Overlay Layer
            var overlayPanel = CreateUiPanel("RunEndOverlayPanel", canvasGo.transform, new Color(0.03f, 0.02f, 0.02f, 0.92f), new Vector2(0.26f, 0.24f), new Vector2(0.74f, 0.76f));
            _runEndOverlayView = overlayPanel.AddComponent<RunEndOverlayView>();

            Text overlayTitle = CreateUiText("OverlayTitle", overlayPanel.transform, defaultFont, "PAUSED", 38, TextAnchor.MiddleCenter, new Color(0.95f, 0.25f, 0.25f), new Vector2(0.06f, 0.68f), new Vector2(0.94f, 0.90f));
            Text overlaySubtitle = CreateUiText("OverlaySubtitle", overlayPanel.transform, defaultFont, "", 22, TextAnchor.MiddleCenter, Color.white, new Vector2(0.08f, 0.46f), new Vector2(0.92f, 0.66f));
            Button resumeBtn = CreateUiButton("ResumeButton", overlayPanel.transform, defaultFont, "RESUME", new Color(0.22f, 0.48f, 0.22f, 1f), new Vector2(0.25f, 0.26f), new Vector2(0.75f, 0.40f));
            Button restartBtn = CreateUiButton("RestartButton", overlayPanel.transform, defaultFont, "RESTART RUN (WAVE 1)", new Color(0.58f, 0.18f, 0.18f, 1f), new Vector2(0.25f, 0.08f), new Vector2(0.75f, 0.22f));

            _runEndOverlayView.Bind(
                runStateController: _runStateController,
                onRestartRequested: RestartRun,
                overlayPanel: overlayPanel,
                titleText: overlayTitle,
                subtitleText: overlaySubtitle,
                resumeButton: resumeBtn,
                restartButton: restartBtn);
        }

        private static GameObject CreateUiPanel(string name, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, worldPositionStays: false);

            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private static Text CreateUiText(
            string name,
            Transform parent,
            Font font,
            string content,
            int fontSize,
            TextAnchor alignment,
            Color color,
            Vector2? anchorMin = null,
            Vector2? anchorMax = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, worldPositionStays: false);

            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin ?? Vector2.zero;
            rt.anchorMax = anchorMax ?? Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Text text = go.AddComponent<Text>();
            text.font = font;
            text.text = content;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.supportRichText = true;
            return text;
        }

        private static Button CreateUiButton(
            string name,
            Transform parent,
            Font font,
            string label,
            Color backgroundColor,
            Vector2 anchorMin,
            Vector2 anchorMax)
        {
            GameObject panel = CreateUiPanel(name, parent, backgroundColor, anchorMin, anchorMax);
            Button btn = panel.AddComponent<Button>();
            btn.targetGraphic = panel.GetComponent<Image>();
            CreateUiText("Label", panel.transform, font, label, 20, TextAnchor.MiddleCenter, Color.white);
            return btn;
        }
    }
}
