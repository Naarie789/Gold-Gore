using System;
using System.Collections.Generic;
using GoldAndGore.Allies;
using GoldAndGore.Combat;
using GoldAndGore.Economy;
using GoldAndGore.Enemies;
using GoldAndGore.Enemies.AI;
using GoldAndGore.Gambling;
using GoldAndGore.Persistence;
using GoldAndGore.Player;
using GoldAndGore.Presentation;
using GoldAndGore.Settings;
using GoldAndGore.Stats;
using GoldAndGore.UI;
using GoldAndGore.Waves;
using GoldAndGore.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GoldAndGore.Core
{
    /// <summary>
    /// Top-level scene bootstrapper that wires together <see cref="RunStateController"/>,
    /// <see cref="PlayerActor"/>, <see cref="RouletteGamblingController"/>, <see cref="WaveManager"/>,
    /// <see cref="CinematicCameraController"/>, <see cref="ArenaAtmosphereController"/>,
    /// <see cref="PlayerInteractionController"/>, <see cref="SaveLoadService"/>, <see cref="GameSettingsService"/>,
    /// and the full medieval Gore &amp; Gilded Gambling UI via <see cref="ArenaUiFactory"/>.
    /// </summary>
    public sealed class ArenaRunBootstrapper : MonoBehaviour
    {
        /// <summary>
        /// Canonical village entrance starting point inside the fortified twin-towered Slavica gate
        /// (EA03_Fence_WallGate_01a_PRE at (-3.9, -0.3, -8.4)), facing East (+X) into the village courtyard.
        /// </summary>
        public static readonly Vector3 DefaultVillageEntrancePosition = new Vector3(-1.5f, 0f, -8.0f);

        /// <summary>
        /// Open outdoor village entrance courtyard focal point in front of the cobble stairs
        /// (used for player orientation, outdoor war bell, and cinematic camera framing).
        /// </summary>
        public static readonly Vector3 DefaultVillageCourtyardFocalPosition = new Vector3(4.5f, 0f, -8.0f);

        /// <summary>
        /// Indoor ground-floor position inside the Slavica Guild/Tavern Hall
        /// (EA03_Town_Building_Administrative _01a_PRE / EA_Room_Int_LivingRoom_Comp_7x7_01b_PRE),
        /// ~2.3m inside the open West entrance doorway off the cobble road, clear of all crates, stools, and walls.
        /// </summary>
        public static readonly Vector3 DefaultGamblingTablePosition = new Vector3(22.5f, 0.72f, -25.2f);

        /// <summary>
        /// Open village lane/courtyard enemy spawn points around the Slavica entrance and upper plaza.
        /// </summary>
        public static readonly Vector3[] DefaultVillageSpawnPointOffsets =
        {
            new Vector3(11.5f, 0f, -7.8f),
            new Vector3(15.5f, 0f, -7.5f),
            new Vector3(4.5f, 0f, 0.5f),
            new Vector3(6.5f, 0f, 3.0f),
            new Vector3(11.5f, 0f, 2.0f),
            new Vector3(-1.5f, 0f, -17.5f),
            new Vector3(8.5f, 0f, -23.0f),
            new Vector3(-9.5f, 0f, -8.0f)
        };

        [Header("Data Assets")]
        [SerializeField] private EntityStatsDefinition _playerStatsDefinition;
        [SerializeField] private WeaponDefinition _startingWeaponDefinition;
        [SerializeField] private GamblingConfig _gamblingConfig;
        [SerializeField] private WaveProgressionConfig _waveProgressionConfig;
        [SerializeField] private EnemyDefinition _fallbackEnemyDefinition;
        [SerializeField] private WeaponDropConfig _weaponDropConfig;

        [Header("Run Tuning")]
        [SerializeField] [Min(0)] private int _startingGold;
        [SerializeField] private bool _showMainMenuOnPlay = true;
        [SerializeField] private bool _autoStartWaveOneOnAwake = true;
        [SerializeField] private bool _autoBuildCanvasIfMissing = true;
        [SerializeField] private bool _applyVillageEntranceLayout = true;

        [Header("Scene Components")]
        [SerializeField] private RunStateController _runStateController;
        [SerializeField] private PlayerActor _playerActor;
        [SerializeField] private RouletteGamblingController _gamblingController;
        [SerializeField] private WaveManager _waveManager;
        [SerializeField] private AllyManager _allyManager;
        [SerializeField] private Transform[] _enemySpawnPoints;

        [Header("Ally Companion Visuals")]
        [SerializeField] private GameObject[] _allyVisualPrefabs;
        [SerializeField] private Texture2D _allyVisualTexture;

        [Header("UI Views")]
        [SerializeField] private ArenaHudView _hudView;
        [SerializeField] private IntermissionGamblingMenuView _intermissionMenuView;
        [SerializeField] private IntermissionArmoryView _intermissionArmoryView;
        [SerializeField] private RunEndOverlayView _runEndOverlayView;

        private MainMenuView _mainMenuView;
        private StoryCinematicOverlayView _storyOverlayView;
        private SettingsMenuView _settingsMenuView;
        private SaveLoadMenuView _saveLoadMenuView;
        private CinematicCameraController _cinematicCamera;
        private ArenaAtmosphereController _atmosphereController;
        private ArenaWeatherController _weatherController;
        private EnemyCombatDirector _combatDirector;
        private PlayerInteractionController _interactionController;
        private PlayerWeaponInventory _weaponInventory;
        private WeaponDropService _weaponDropService;
        private SaveLoadService _saveService;
        private GameSettingsService _settingsService;
        private Text _armoryButtonLabel;

        private Vector3 _initialPlayerPosition;
        private Quaternion _initialPlayerRotation;
        private int _totalKillsThisRun;
        private bool _isInitialized;

        public RunStateController RunStateController => _runStateController;
        public PlayerActor PlayerActor => _playerActor;
        public RouletteGamblingController GamblingController => _gamblingController;
        public WaveManager WaveManager => _waveManager;
        public AllyManager AllyManager => _allyManager;
        public ArenaHudView HudView => _hudView;
        public IntermissionGamblingMenuView IntermissionMenuView => _intermissionMenuView;
        public IntermissionArmoryView IntermissionArmoryView => _intermissionArmoryView;
        public RunEndOverlayView RunEndOverlayView => _runEndOverlayView;
        public MainMenuView MainMenuView => _mainMenuView;
        public SettingsMenuView SettingsMenuView => _settingsMenuView;
        public SaveLoadMenuView SaveLoadMenuView => _saveLoadMenuView;
        public CinematicCameraController CinematicCamera => _cinematicCamera;
        public ArenaAtmosphereController AtmosphereController => _atmosphereController;
        public ArenaWeatherController WeatherController => _weatherController;
        public EnemyCombatDirector CombatDirector => _combatDirector;
        public PlayerInteractionController InteractionController => _interactionController;
        public PlayerWeaponInventory WeaponInventory => _weaponInventory;
        public WeaponDropService WeaponDropService => _weaponDropService;
        public SaveLoadService SaveService => _saveService;

        private void Awake()
        {
            if (_isInitialized)
            {
                return;
            }

            if (Application.isPlaying)
            {
                int pendingSlot = -1;
                PendingSessionAction pending = GameSessionManager.HasInstance
                    ? GameSessionManager.Instance.ConsumePendingAction(out pendingSlot)
                    : PendingSessionAction.None;

                if (!GameSessionManager.HasInstance)
                {
                    _ = GameSessionManager.Instance;
                }

                if (pending == PendingSessionAction.LoadSaveSlot)
                {
                    InitializeRun(startWaveOne: false);
                    if (!LoadRunFromSlot(pendingSlot))
                    {
                        EnterMainMenu();
                    }
                }
                else if (pending == PendingSessionAction.StartNewRunWithIntro)
                {
                    InitializeRun(startWaveOne: false);
                    BeginNewRunWithIntroCinematic();
                }
                else if (pending == PendingSessionAction.StartNewRunImmediate)
                {
                    InitializeRun(startWaveOne: true);
                }
                else if (_showMainMenuOnPlay)
                {
                    InitializeRun(startWaveOne: false);
                    EnterMainMenu();
                }
                else
                {
                    InitializeRun(_autoStartWaveOneOnAwake);
                }
            }
            else
            {
                InitializeRun(_autoStartWaveOneOnAwake);
            }
        }

        private void OnDestroy()
        {
            UnsubscribeAll();
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            if (_interactionController != null)
            {
                bool allowWorldInteract = _runStateController != null && _runStateController.CurrentState == RunState.Playing;
                _interactionController.TickFocusDetection(allowWorldInteract);
            }
        }

        public void InitializeRun(
            bool startWaveOne = true,
            IRandomSource randomSource = null,
            SaveLoadService saveServiceOverride = null,
            GameSettingsService settingsServiceOverride = null)
        {
            UnsubscribeAll();

            _saveService = saveServiceOverride ?? SaveLoadService.Shared;
            _settingsService = settingsServiceOverride ?? GameSettingsService.Shared;
            _totalKillsThisRun = 0;

            Transform gamblingTableTransform = NormalizeSceneArenaProps(_applyVillageEntranceLayout);

            GameAudioPresenter audioPresenter = GetComponent<GameAudioPresenter>();
            if (audioPresenter == null)
            {
                audioPresenter = gameObject.AddComponent<GameAudioPresenter>();
            }
            audioPresenter.Initialize();

            if (_runStateController == null)
            {
                _runStateController = GetComponent<RunStateController>() ?? gameObject.AddComponent<RunStateController>();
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

            bool hasSlavicaMap = HasSlavicaMapEnvironment();
            if (_applyVillageEntranceLayout && hasSlavicaMap)
            {
                Vector3 entrancePos = FindClearGroundPosition(DefaultVillageEntrancePosition, 0.05f, clearanceRadius: 0.45f, ignoredRoot: _playerActor.transform.root);
                CharacterController playerCc = _playerActor.GetComponent<CharacterController>();
                if (playerCc != null) playerCc.enabled = false;
                _playerActor.transform.position = entrancePos;
                if (playerCc != null) playerCc.enabled = true;

                RepositionLegacySpawnPointsToVillage(_enemySpawnPoints);
            }
            else
            {
                SnapTransformToWalkableGround(_playerActor.transform, 0.05f);
            }

            if (hasSlavicaMap && _applyVillageEntranceLayout)
            {
                // Face East down the village entrance lane into the sunlit courtyard
                Vector3 toCourtyard = DefaultVillageCourtyardFocalPosition - _playerActor.transform.position;
                toCourtyard.y = 0f;
                if (toCourtyard.sqrMagnitude > 0.25f)
                {
                    _playerActor.transform.rotation = Quaternion.LookRotation(toCourtyard.normalized, Vector3.up);
                }
            }
            else if (gamblingTableTransform != null)
            {
                Vector3 toTable = gamblingTableTransform.position - _playerActor.transform.position;
                toTable.y = 0f;
                if (toTable.sqrMagnitude > 0.25f)
                {
                    _playerActor.transform.rotation = Quaternion.LookRotation(toTable.normalized, Vector3.up);
                }
            }

            _initialPlayerPosition = _playerActor.transform.position;
            _initialPlayerRotation = _playerActor.transform.rotation;

            Vector3 navMeshCenter = hasSlavicaMap && _applyVillageEntranceLayout
                ? new Vector3(10f, 0f, -14f)
                : _initialPlayerPosition;
            ArenaNavMeshBuilder.EnsureArenaNavMeshBuilt(navMeshCenter, forceRebuild: false);

            _playerActor.Initialize(
                statsDefinition: _playerStatsDefinition,
                startingWeapon: _startingWeaponDefinition,
                runStateController: _runStateController,
                randomSource: randomSource);

            if (_gamblingController == null)
            {
                _gamblingController = GetComponent<RouletteGamblingController>() ?? gameObject.AddComponent<RouletteGamblingController>();
            }

            if (_waveManager == null)
            {
                _waveManager = GetComponent<WaveManager>() ?? gameObject.AddComponent<WaveManager>();
            }

            _gamblingController.Initialize(
                playerStats: _playerActor.Stats,
                runStateProvider: _runStateController,
                randomSource: randomSource,
                startingGold: _startingGold,
                configOverride: _gamblingConfig,
                waveNumberProvider: () => _waveManager != null ? _waveManager.CurrentWaveNumber : 1);

            _combatDirector = GetComponent<EnemyCombatDirector>() ?? gameObject.AddComponent<EnemyCombatDirector>();
            _combatDirector.Initialize(_playerActor.transform, _playerActor.Health);

            _waveManager.Initialize(
                config: _waveProgressionConfig,
                playerTransform: _playerActor.transform,
                playerDamageable: _playerActor.Health,
                goldWallet: _gamblingController.Wallet,
                runStateController: _runStateController,
                randomSource: randomSource,
                fallbackEnemyDefinition: _fallbackEnemyDefinition,
                spawnPoints: _enemySpawnPoints,
                combatDirector: _combatDirector);

            _weaponInventory = new PlayerWeaponInventory(
                weaponController: _playerActor.WeaponController,
                starterWeapon: _playerActor.WeaponController != null ? _playerActor.WeaponController.EquippedWeapon : _startingWeaponDefinition,
                runStateProvider: _runStateController);

            _weaponDropService = new WeaponDropService(
                config: _weaponDropConfig,
                inventory: _weaponInventory,
                randomSource: randomSource);

            if (_allyManager == null)
            {
                _allyManager = GetComponent<AllyManager>() ?? gameObject.AddComponent<AllyManager>();
            }

            EnsureDefaultAllyVisualAssetsInEditor();
            _allyManager.Initialize(
                playerTransform: _playerActor.transform,
                playerStats: _playerActor.Stats,
                playerWeaponInventory: _weaponInventory,
                waveManager: _waveManager,
                runStateProvider: _runStateController,
                randomSource: randomSource,
                visualPrefabsOverride: _allyVisualPrefabs,
                visualTextureOverride: _allyVisualTexture);
            _combatDirector.SetAllyManager(_allyManager);

            // Presentation & World Immersion Systems (Skills 14, 22, 23, 36)
            // Keep outdoor cinematic camera framing centered on the open village courtyard when the table is indoors
            Vector3 cinematicFocalPos = (hasSlavicaMap && _applyVillageEntranceLayout)
                ? DefaultVillageCourtyardFocalPosition
                : (gamblingTableTransform != null
                    ? gamblingTableTransform.position
                    : _initialPlayerPosition + (_initialPlayerRotation * Vector3.forward * 4.5f));

            _cinematicCamera = GetComponent<CinematicCameraController>() ?? gameObject.AddComponent<CinematicCameraController>();
            _cinematicCamera.Initialize(_playerActor.CameraController, _initialPlayerPosition, cinematicFocalPos);

            _atmosphereController = GetComponent<ArenaAtmosphereController>() ?? gameObject.AddComponent<ArenaAtmosphereController>();
            _atmosphereController.Initialize(_runStateController, _waveManager, gamblingTableTransform, _playerActor.transform);

            _weatherController = GetComponent<ArenaWeatherController>() ?? gameObject.AddComponent<ArenaWeatherController>();
            _weatherController.Initialize(_runStateController, _waveManager, _atmosphereController, _playerActor.transform, _combatDirector);

            _interactionController = _playerActor.GetComponent<PlayerInteractionController>() ?? _playerActor.gameObject.AddComponent<PlayerInteractionController>();
            _interactionController.Initialize(_playerActor.CameraController != null ? _playerActor.CameraController.CameraPivot : _playerActor.transform);
            SetupInteractiveCourtyardProps(gamblingTableTransform, _atmosphereController.TableLanternLight);

            // Build or bind UI
            if (_autoBuildCanvasIfMissing && (_hudView == null || _intermissionMenuView == null || _runEndOverlayView == null))
            {
                ArenaUiBundle bundle = ArenaUiFactory.BuildFullArenaUi(
                    parent: transform,
                    runStateController: _runStateController,
                    playerActor: _playerActor,
                    gamblingController: _gamblingController,
                    waveManager: _waveManager,
                    weaponInventory: _weaponInventory,
                    saveService: _saveService,
                    settingsService: _settingsService,
                    onRestartRequested: RestartRun,
                    onContinueOrLoadSlot: slot => LoadRunFromSlot(slot),
                    onNewRunRequested: BeginNewRunWithIntroCinematic,
                    onSaveToSlotRequested: SaveCurrentRunToSlot,
                    onSkipIntroRequested: SkipIntroAndStartWaveOne,
                    onReturnToMainMenuRequested: EnterMainMenu,
                    onQuitRequested: QuitApplication,
                    allyManager: _allyManager);

                _hudView = bundle.HudView;
                _intermissionMenuView = bundle.IntermissionMenuView;
                _intermissionArmoryView = bundle.IntermissionArmoryView;
                _runEndOverlayView = bundle.RunEndOverlayView;
                _mainMenuView = bundle.MainMenuView;
                _storyOverlayView = bundle.StoryOverlayView;
                _settingsMenuView = bundle.SettingsMenuView;
                _saveLoadMenuView = bundle.SaveLoadMenuView;
                _armoryButtonLabel = bundle.ArmoryButtonLabel;
            }
            else
            {
                if (_hudView != null)
                {
                    _hudView.Bind(
                        playerHealth: _playerActor.Health,
                        playerStats: _playerActor.Stats,
                        goldWallet: _gamblingController.Wallet,
                        waveManager: _waveManager,
                        runStateProvider: _runStateController,
                        gamblingController: _gamblingController,
                        playerWeaponController: _playerActor.WeaponController,
                        playerActor: _playerActor,
                        allyManager: _allyManager);
                }

                _intermissionMenuView?.Bind(_gamblingController, _waveManager, _runStateController, allyManager: _allyManager);
                _runEndOverlayView?.Bind(_runStateController, RestartRun);
            }

            SubscribeAll();
            RefreshArmoryButtonLabel();
            _isInitialized = true;

            if (startWaveOne)
            {
                _mainMenuView?.SetVisible(false);
                _storyOverlayView?.SetVisible(false);
                _cinematicCamera?.ReturnToFirstPerson();
                _waveManager.StartRun();
            }
        }

        public void EnterMainMenu()
        {
            if (!_isInitialized)
            {
                InitializeRun(startWaveOne: false);
            }

            _settingsMenuView?.Close();
            _saveLoadMenuView?.Close();
            _intermissionArmoryView?.CloseArmory();
            _storyOverlayView?.SetVisible(false);
            _waveManager?.DespawnAllActiveEnemies();

            _runStateController.ResetRun(RunState.MainMenu);
            _mainMenuView?.SetVisible(true);
            _cinematicCamera?.StartMainMenuOrbit();
        }

        public void BeginNewRunWithIntroCinematic()
        {
            if (!_isInitialized)
            {
                InitializeRun(startWaveOne: false);
            }

            ResetRunEntitiesToWaveOneState();
            _settingsMenuView?.Close();
            _saveLoadMenuView?.Close();
            _mainMenuView?.SetVisible(false);

            if (Application.isPlaying)
            {
                _saveService?.RecordRunStarted();
            }

            _runStateController.ResetRun(RunState.IntroCinematic);
            _storyOverlayView?.SetVisible(true);
            _cinematicCamera?.StartIntroCinematic(onCompleted: OnIntroCinematicFinished);
        }

        public void SkipIntroAndStartWaveOne()
        {
            if (_cinematicCamera != null && _cinematicCamera.IsPlayingIntro)
            {
                _cinematicCamera.SkipIntroCinematic();
            }
            else
            {
                OnIntroCinematicFinished();
            }
        }

        public void TogglePause()
        {
            if (_runStateController == null)
            {
                return;
            }

            // Close open modal drawers before toggling Pause
            if (_settingsMenuView != null && _settingsMenuView.IsVisible)
            {
                if (!_settingsMenuView.IsRebinding)
                {
                    _settingsMenuView.Close();
                }
                return;
            }

            if (_saveLoadMenuView != null && _saveLoadMenuView.IsVisible)
            {
                _saveLoadMenuView.Close();
                return;
            }

            if (_runStateController.CurrentState == RunState.IntroCinematic)
            {
                SkipIntroAndStartWaveOne();
                return;
            }

            if (_runStateController.CurrentState == RunState.MainMenu)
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

            _settingsMenuView?.Close();
            _saveLoadMenuView?.Close();
            _mainMenuView?.SetVisible(false);
            _storyOverlayView?.SetVisible(false);
            _cinematicCamera?.ReturnToFirstPerson();

            ResetRunEntitiesToWaveOneState();
            if (Application.isPlaying)
            {
                _saveService?.RecordRunStarted();
            }

            _runStateController.ResetRun(RunState.WaitingToStart);
            _waveManager.StartRun();
            _hudView?.RefreshAll();
            _intermissionMenuView?.RefreshMenuState();
        }

        public bool SaveCurrentRunToSlot(int slotIndex)
        {
            if (!_isInitialized || _saveService == null || _playerActor == null || _waveManager == null || _gamblingController == null)
            {
                return false;
            }

            int clearedWave = _waveManager.CurrentState == WaveProgressionState.Intermission
                ? Mathf.Max(1, _waveManager.CurrentWaveNumber)
                : Mathf.Max(0, _waveManager.CurrentWaveNumber - 1);

            var data = new RunSaveData
            {
                SlotIndex = slotIndex,
                SceneName = SceneManager.GetActiveScene().name,
                ClearedWaveNumber = clearedWave,
                IsInIntermission = clearedWave >= 1,
                CurrentGold = _gamblingController.Wallet.CurrentGold,
                TotalGoldEarned = _gamblingController.Wallet.TotalGoldEarned,
                TotalGoldSpent = _gamblingController.Wallet.TotalGoldSpent,
                CompletedGamblesCount = _gamblingController.GamblingService.CompletedGamblesCount,
                TotalKillsThisRun = _totalKillsThisRun,
                PlayerCurrentHealth = _playerActor.Health.CurrentHealth,
                PlayerMaxHealth = _playerActor.Health.MaxHealth,
                PlayerPosX = _playerActor.transform.position.x,
                PlayerPosY = _playerActor.transform.position.y,
                PlayerPosZ = _playerActor.transform.position.z,
                PlayerYaw = _playerActor.transform.eulerAngles.y
            };

            if (_playerActor.Stats is RuntimeStatBlock statBlock)
            {
                List<StatModifier> mods = statBlock.ExportPermanentModifiers();
                for (int i = 0; i < mods.Count; i++)
                {
                    data.PermanentStatModifiers.Add(new SerializedStatModifier
                    {
                        Stat = (int)mods[i].Stat,
                        Operation = (int)mods[i].Operation,
                        Value = mods[i].Value
                    });
                }
            }

            if (_weaponInventory != null)
            {
                IReadOnlyList<WeaponInstance> owned = _weaponInventory.OwnedWeapons;
                int equippedIdx = 0;
                for (int i = 0; i < owned.Count; i++)
                {
                    WeaponInstance inst = owned[i];
                    if (inst == null || inst.Definition == null) continue;
                    if (inst == _weaponInventory.EquippedWeapon)
                    {
                        equippedIdx = data.OwnedWeapons.Count;
                        data.EquippedWeaponDisplayName = inst.DisplayName;
                    }

                    data.OwnedWeapons.Add(new SerializedWeaponRecord
                    {
                        WeaponAssetName = inst.Definition.name,
                        DisplayName = inst.DisplayName,
                        Level = inst.Level,
                        AcquiredWave = inst.AcquiredWave
                    });
                }

                data.EquippedWeaponIndex = equippedIdx;
            }

            if (_allyManager != null)
            {
                data.RecruitedAlliesCount = _allyManager.ActiveAllyCount;
                data.AvailableAllyRecruits = _allyManager.AvailableRecruitTokens;
            }

            return _saveService.SaveRun(slotIndex, data);
        }

        public bool LoadRunFromSlot(int slotIndex)
        {
            if (!_isInitialized || _saveService == null)
            {
                return false;
            }

            if (!_saveService.TryLoadRun(slotIndex, out RunSaveData data) || data == null)
            {
                return false;
            }

            _settingsMenuView?.Close();
            _saveLoadMenuView?.Close();
            _mainMenuView?.SetVisible(false);
            _storyOverlayView?.SetVisible(false);
            _intermissionArmoryView?.CloseArmory();
            _cinematicCamera?.ReturnToFirstPerson();

            _waveManager.DespawnAllActiveEnemies();

            // 1. Restore permanent stat modifiers
            if (_playerActor.Stats is RuntimeStatBlock statBlock)
            {
                var restoredMods = new List<StatModifier>(data.PermanentStatModifiers.Count);
                for (int i = 0; i < data.PermanentStatModifiers.Count; i++)
                {
                    SerializedStatModifier m = data.PermanentStatModifiers[i];
                    restoredMods.Add(new StatModifier(
                        stat: (StatType)m.Stat,
                        operation: (StatModifierOperation)m.Operation,
                        value: m.Value,
                        source: _gamblingController.GamblingService,
                        durationSeconds: null,
                        stackingPolicy: StatStackingPolicy.Stack));
                }

                statBlock.RestorePermanentModifiers(restoredMods);
            }

            // 2. Restore player position, orientation, and HP
            CharacterController cc = _playerActor.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            Vector3 loadPos = new Vector3(data.PlayerPosX, data.PlayerPosY, data.PlayerPosZ);
            if (loadPos.sqrMagnitude < 0.001f)
            {
                loadPos = _initialPlayerPosition;
            }
            _playerActor.transform.position = loadPos;
            SnapTransformToWalkableGround(_playerActor.transform, 0.05f);
            _playerActor.CameraController?.SetOrientation(data.PlayerYaw, 0f);
            if (cc != null) cc.enabled = true;

            _playerActor.Health.SetHealthForLoad(data.PlayerCurrentHealth);

            // 3. Restore Gold Wallet & Gambling progression
            if (_gamblingController.Wallet is GoldWallet concreteWallet)
            {
                concreteWallet.RestoreState(data.CurrentGold, data.TotalGoldEarned, data.TotalGoldSpent);
            }
            _gamblingController.GamblingService.RestoreCompletedGambles(data.CompletedGamblesCount);
            _totalKillsThisRun = Mathf.Max(0, data.TotalKillsThisRun);

            // 4. Restore Leveled Weapon Inventory
            var restoredWeapons = new List<WeaponInstance>();
            for (int i = 0; i < data.OwnedWeapons.Count; i++)
            {
                SerializedWeaponRecord rec = data.OwnedWeapons[i];
                WeaponDefinition resolvedDef = ResolveWeaponDefinitionByRecord(rec);
                if (resolvedDef != null)
                {
                    restoredWeapons.Add(new WeaponInstance(resolvedDef, rec.Level, rec.AcquiredWave));
                }
            }
            _weaponInventory?.RestoreInventory(restoredWeapons, data.EquippedWeaponIndex);
            _allyManager?.RestoreFromSave(data.RecruitedAlliesCount, data.AvailableAllyRecruits);

            // 5. Restore to Wave 1 combat if saved before clearing Wave 1, or Intermission checkpoint after ClearedWaveNumber
            if (data.ClearedWaveNumber <= 0)
            {
                _runStateController.ResetRun(RunState.WaitingToStart);
                _waveManager.StartWave(1);
                _intermissionArmoryView?.RefreshArmoryList();
                RefreshArmoryButtonLabel();
                _hudView?.RefreshAll();
                _intermissionMenuView?.RefreshMenuState();
                _hudView?.ShowAnnouncement(
                    "✦ CHECKPOINT RESTORED — WAVE 1 ✦",
                    $"Purse: {data.CurrentGold} Gold  •  Hold the line, challenger!",
                    MedievalUiTheme.BrightCoinGold,
                    durationSeconds: 2.8f);
            }
            else
            {
                _waveManager.RestoreToIntermissionAfterWave(data.ClearedWaveNumber);
                _intermissionArmoryView?.RefreshArmoryList();
                RefreshArmoryButtonLabel();
                _hudView?.RefreshAll();
                _intermissionMenuView?.RefreshMenuState();
                _hudView?.ShowAnnouncement(
                    $"✦ CHECKPOINT RESTORED — WAVE {data.ClearedWaveNumber} ✦",
                    $"Purse: {data.CurrentGold} Gold  •  Spin the Gilded Wheel or march into Wave {data.ClearedWaveNumber + 1}!",
                    MedievalUiTheme.BrightCoinGold,
                    durationSeconds: 3.0f);
            }
            return true;
        }

        private void ResetRunEntitiesToWaveOneState()
        {
            _waveManager.DespawnAllActiveEnemies();
            _totalKillsThisRun = 0;

            if (_playerActor != null)
            {
                CharacterController cc = _playerActor.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                _playerActor.transform.SetPositionAndRotation(_initialPlayerPosition, _initialPlayerRotation);
                _playerActor.CameraController?.SetOrientation(_initialPlayerRotation.eulerAngles.y, 0f);
                if (cc != null) cc.enabled = true;

                _playerActor.Stats.ClearModifiers();
                _playerActor.Health.ResetHealth();
            }

            _gamblingController.Wallet.Reset(_startingGold);
            _gamblingController.GamblingService.ResetRun();
            _weaponInventory?.ResetToStarter(_startingWeaponDefinition);
            _allyManager?.ResetRun();
            _combatDirector?.ResetForNewWave(1);
            _weatherController?.SetWeather(ArenaWeatherType.ClearMist, immediate: true);
            _intermissionArmoryView?.CloseArmory();
            _intermissionArmoryView?.RefreshArmoryList();
            RefreshArmoryButtonLabel();
        }

        private void OnIntroCinematicFinished()
        {
            _storyOverlayView?.SetVisible(false);
            _cinematicCamera?.ReturnToFirstPerson();
            _runStateController.ResetRun(RunState.WaitingToStart);
            _waveManager.StartRun();
            _hudView?.RefreshAll();
        }

        private void OnStoryCaptionUpdated(StoryCaptionFrame frame)
        {
            _storyOverlayView?.ApplyCaptionFrame(frame);
        }

        private void OnRunStateChangedForPresentation(RunState previous, RunState current)
        {
            if (current == RunState.GameOver || current == RunState.Victory)
            {
                _cinematicCamera?.StartEndRunOrbit();
                if (current == RunState.Victory && Application.isPlaying)
                {
                    _saveService?.RecordVictory();
                }
            }
            else if (current == RunState.Playing)
            {
                _cinematicCamera?.ReturnToFirstPerson();
                _mainMenuView?.SetVisible(false);
                _storyOverlayView?.SetVisible(false);
            }
        }

        private void OnWaveStartedForJuice(int waveNumber, int totalScheduled)
        {
            if (_waveManager != null && _waveManager.Config != null && _waveManager.Config.IsBossWave(waveNumber))
            {
                _playerActor?.CameraController?.AddCameraShake(0.55f);
            }
        }

        private void OnWaveCompletedForAutoSave(int clearedWaveNumber)
        {
            if (_waveManager != null && _waveManager.Config != null && _waveManager.Config.IsBossWave(clearedWaveNumber))
            {
                _hudView?.ShowAnnouncement(
                    "✦  BOSS SLAIN — NEW ALLY READY  ✦",
                    "Engage a sworn companion in the Intermission menu! Their stats & weapon auto-upgrade with yours.",
                    new Color(0.48f, 0.88f, 0.44f, 1f),
                    durationSeconds: 3.4f);
            }

            if (!Application.isPlaying)
            {
                return;
            }

            SaveCurrentRunToSlot(SaveLoadService.AutoSaveSlotIndex);
            _saveService?.RecordWaveCleared(
                waveNumber: clearedWaveNumber,
                currentGold: _gamblingController != null ? _gamblingController.CurrentGold : 0,
                ownedWeaponCount: _weaponInventory != null ? _weaponInventory.OwnedCount : 1,
                totalKillsIncrement: _waveManager != null ? _waveManager.KilledThisWaveCount : 0);
        }

        private void OnGambleResolvedForCareer(GambleResult result)
        {
            if (result.IsSuccess && Application.isPlaying)
            {
                bool isGreenJackpot = result.IsWin && result.ChosenColour == RouletteColour.Green;
                _saveService?.RecordGambleOutcome(isGreenJackpot);
            }
        }

        private void OnAchievementUnlocked(string achievementDisplayLabel)
        {
            GameAudioPresenter.Instance?.PlaySaveChime();
            _hudView?.ShowAnnouncement(
                "✦  HONOR UNLOCKED  ✦",
                achievementDisplayLabel,
                MedievalUiTheme.BrightCoinGold,
                durationSeconds: 3.4f);
        }

        private void OnPlayerTargetHitForCameraShake(IDamageable target, DamageResult result)
        {
            if (result.ActualDamageDealt > 0f)
            {
                _playerActor?.CameraController?.AddCameraShake(result.IsCritical ? 0.36f : 0.16f);
            }
        }

        private void OnPlayerParrySucceededForShake(object attacker)
        {
            _playerActor?.CameraController?.AddCameraShake(0.32f);
        }

        private void OnPlayerDamagedForShake(float amount, object source)
        {
            _playerActor?.CameraController?.AddCameraShake(0.45f);
        }

        private void OnFocusedInteractableChanged(ArenaInteractable interactable)
        {
            if (interactable != null)
            {
                _hudView?.SetInteractPrompt(interactable.PromptTitle, interactable.PromptAction, visible: true);
            }
            else
            {
                _hudView?.SetInteractPrompt(string.Empty, string.Empty, visible: false);
            }
        }

        private void OnPlayerInteractPressed()
        {
            if (_runStateController == null || _runStateController.CurrentState != RunState.Playing)
            {
                return;
            }

            _interactionController?.TryInteractWithFocused();
        }

        private void OnCourtyardPropInteracted(ArenaInteractable prop)
        {
            if (prop == null)
            {
                return;
            }

            GameAudioPresenter.Instance?.PlayUiClick();
            if (prop.InteractableType == ArenaInteractableType.GamblingTable)
            {
                _hudView?.ShowAnnouncement(
                    "✦  THE GILDED FATE TABLE  ✦",
                    "Clear the active wave to spin the 37-pocket Wheel and wager your blood-gold!",
                    MedievalUiTheme.BrightCoinGold,
                    durationSeconds: 2.8f);
            }
            else if (prop.InteractableType == ArenaInteractableType.WarBell)
            {
                GameAudioPresenter.Instance?.PlayBossWaveHorn();
                _playerActor?.CameraController?.AddCameraShake(0.30f);
                _hudView?.ShowAnnouncement(
                    "☠  THE BLOOD-OATH BELL TOLLS  ☠",
                    "\"One hundred waves of steel for the Usurper's crown. Stand unbroken, Rio!\"",
                    MedievalUiTheme.ArterialRed,
                    durationSeconds: 3.0f);
            }
        }

        private void OnWaveEnemyKilledForDrops(EnemyActor enemy, int remainingCount)
        {
            _totalKillsThisRun++;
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
                CombatVfxSpawner.SpawnWeaponDropBeaconVfx(enemy.transform.position, rarityColor);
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

        private void OnInventoryWeaponChanged(WeaponInstance _)
        {
            RefreshArmoryButtonLabel();
            _hudView?.RefreshControlsAndWeaponReadout();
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

        private WeaponDefinition ResolveWeaponDefinitionByRecord(SerializedWeaponRecord rec)
        {
            if (rec == null)
            {
                return _startingWeaponDefinition;
            }

            if (_startingWeaponDefinition != null &&
                (string.Equals(_startingWeaponDefinition.name, rec.WeaponAssetName, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(_startingWeaponDefinition.DisplayName, rec.DisplayName, StringComparison.OrdinalIgnoreCase)))
            {
                return _startingWeaponDefinition;
            }

            if (_weaponDropConfig != null && _weaponDropConfig.DroppableWeapons != null)
            {
                IReadOnlyList<WeaponDefinition> roster = _weaponDropConfig.DroppableWeapons;
                for (int i = 0; i < roster.Count; i++)
                {
                    WeaponDefinition def = roster[i];
                    if (def == null) continue;
                    if (string.Equals(def.name, rec.WeaponAssetName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(def.DisplayName, rec.DisplayName, StringComparison.OrdinalIgnoreCase))
                    {
                        return def;
                    }
                }
            }

            return _startingWeaponDefinition;
        }

        private void SetupInteractiveCourtyardProps(Transform gamblingTable, Light tableLantern)
        {
            if (gamblingTable != null)
            {
                if (gamblingTable.GetComponentInChildren<Collider>() == null)
                {
                    BoxCollider box = gamblingTable.gameObject.AddComponent<BoxCollider>();
                    box.size = new Vector3(2.4f, 1.8f, 2.4f);
                    box.center = new Vector3(0f, 0.9f, 0f);
                    box.isTrigger = true;
                }

                ArenaInteractable tableInteract = gamblingTable.GetComponent<ArenaInteractable>() ?? gamblingTable.gameObject.AddComponent<ArenaInteractable>();
                tableInteract.Configure(
                    ArenaInteractableType.GamblingTable,
                    "The Gilded Fate Table",
                    "Inspect the Cursed Wheel",
                    interactionRadius: 4.5f,
                    accentLight: tableLantern);
                tableInteract.Interacted -= OnCourtyardPropInteracted;
                tableInteract.Interacted += OnCourtyardPropInteracted;
            }

            // Create a handcrafted low-poly medieval Blood-Oath War Bell post cleanly in the outdoor entrance courtyard
            if (gamblingTable != null && GameObject.Find("Arena_BloodOathBell") == null)
            {
                var bellRoot = new GameObject("Arena_BloodOathBell");
                Vector3 desiredBellPos = HasSlavicaMapEnvironment() && _applyVillageEntranceLayout
                    ? DefaultVillageCourtyardFocalPosition + new Vector3(1.8f, 0f, 1.2f)
                    : gamblingTable.position + new Vector3(2.8f, 0f, 1.2f);
                bellRoot.transform.position = FindClearGroundPosition(desiredBellPos, 0f, clearanceRadius: 0.7f, ignoredRoot: gamblingTable.root);

                Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material woodMat = litShader != null ? new Material(litShader) { color = new Color(0.26f, 0.16f, 0.10f, 1f) } : null;
                Material goldMat = litShader != null ? new Material(litShader) { color = new Color(0.84f, 0.64f, 0.20f, 1f) } : null;

                CreateLowPolyPropPart("LeftPost", PrimitiveType.Cube, bellRoot.transform, new Vector3(-0.45f, 0.95f, 0f), new Vector3(0.14f, 1.9f, 0.14f), woodMat);
                CreateLowPolyPropPart("RightPost", PrimitiveType.Cube, bellRoot.transform, new Vector3(0.45f, 0.95f, 0f), new Vector3(0.14f, 1.9f, 0.14f), woodMat);
                CreateLowPolyPropPart("Crossbeam", PrimitiveType.Cube, bellRoot.transform, new Vector3(0f, 1.88f, 0f), new Vector3(1.22f, 0.16f, 0.18f), woodMat);
                CreateLowPolyPropPart("BrassBell", PrimitiveType.Cylinder, bellRoot.transform, new Vector3(0f, 1.48f, 0f), new Vector3(0.34f, 0.24f, 0.34f), goldMat);

                BoxCollider bellCol = bellRoot.AddComponent<BoxCollider>();
                bellCol.center = new Vector3(0f, 1.0f, 0f);
                bellCol.size = new Vector3(1.2f, 2.0f, 0.8f);
                bellCol.isTrigger = true;

                ArenaInteractable bellInteract = bellRoot.AddComponent<ArenaInteractable>();
                bellInteract.Configure(
                    ArenaInteractableType.WarBell,
                    "Blood-Oath War Bell",
                    "Toll the Bell of Slavica",
                    interactionRadius: 3.8f);
                bellInteract.Interacted += OnCourtyardPropInteracted;
            }
        }

        private static void CreateLowPolyPropPart(string name, PrimitiveType primitive, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject part = GameObject.CreatePrimitive(primitive);
            part.name = name;
            part.transform.SetParent(parent, worldPositionStays: false);
            part.transform.localPosition = localPos;
            part.transform.localScale = localScale;
            Collider col = part.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = part.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        private static Transform NormalizeSceneArenaProps(bool applyVillageEntranceLayout)
        {
            bool hasMapEnvironment = HasSlavicaMapEnvironment();
            if (hasMapEnvironment)
            {
                GameObject fallbackFloor = GameObject.Find("Arena_Floor");
                if (fallbackFloor != null)
                {
                    fallbackFloor.SetActive(false);
                }
            }

            GameObject tableProp = GameObject.Find("Arena_GamblingTableProp");
            if (tableProp != null)
            {
                tableProp.transform.localScale = new Vector3(0.4f, 0.4f, 0.4f);

                // Relocate indoors into the Slavica Guild/Tavern Hall ground floor, using a low-ceiling raycast
                // so the table lands flush on the wooden indoor floor and NEVER floats on a roof or entrance archway.
                if (applyVillageEntranceLayout && hasMapEnvironment)
                {
                    Vector3 indoorAnchor = ResolveIndoorGamblingTableAnchor();
                    tableProp.transform.position = indoorAnchor;
                    tableProp.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                    SnapPropBottomFlushToIndoorFloor(tableProp.transform, indoorAnchor);
                }
                else
                {
                    SnapTransformToWalkableGround(tableProp.transform, 0f);
                }

                GameObject diceProp = GameObject.Find("Arena_GamblingDiceProp");
                if (diceProp != null)
                {
                    diceProp.transform.localScale = new Vector3(0.18f, 0.18f, 0.18f);
                    PlaceDiceFlushOnTableTop(diceProp.transform, tableProp.transform);
                }

                return tableProp.transform;
            }

            return null;
        }

        public static Vector3 ResolveIndoorGamblingTableAnchor()
        {
            // Anchor dynamically inside the ground-floor tavern living hall if present in the scene
            GameObject livingHall = GameObject.Find("EA_Room_Int_LivingRoom_Comp_7x7_01b_PRE");
            if (livingHall != null)
            {
                // Offset into the wide open front-west floor space inside the West doorway (clear of crates & stools)
                return livingHall.transform.position + new Vector3(-2.34f, 0.24f, 2.40f);
            }

            return DefaultGamblingTablePosition;
        }

        public static void SnapPropBottomFlushToIndoorFloor(Transform prop, Vector3 indoorAnchor)
        {
            if (prop == null)
            {
                return;
            }

            // Raycast strictly from INSIDE the room (~1.5m above floor, well below the ~3.5m roof/ceiling!)
            float floorY = indoorAnchor.y;
            Vector3 rayOrigin = new Vector3(indoorAnchor.x, indoorAnchor.y + 1.5f, indoorAnchor.z);
            RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 4.5f, ~0, QueryTriggerInteraction.Ignore);

            float bestFloorY = float.MinValue;
            bool foundFloor = false;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.collider.transform.root == prop.root)
                {
                    continue;
                }

                if (hit.normal.y < 0.65f)
                {
                    continue;
                }

                // Prefer the highest walkable indoor floor beneath the ceiling probe
                if (hit.point.y > bestFloorY)
                {
                    bestFloorY = hit.point.y;
                    foundFloor = true;
                }
            }

            if (foundFloor)
            {
                floorY = bestFloorY;
            }

            prop.position = new Vector3(indoorAnchor.x, floorY, indoorAnchor.z);

            // Seat the actual rendered mesh bottom flush onto floorY (eliminating any pivot-offset floating!)
            if (TryComputeRendererBounds(prop, out Bounds bounds))
            {
                float bottomDelta = floorY - bounds.min.y;
                prop.position += new Vector3(0f, bottomDelta, 0f);
            }
        }

        public static void PlaceDiceFlushOnTableTop(Transform dice, Transform table)
        {
            if (dice == null || table == null)
            {
                return;
            }

            float tableTopY = table.position.y + 0.42f;
            if (TryComputeRendererBounds(table, out Bounds tableBounds))
            {
                tableTopY = tableBounds.max.y;
            }

            dice.position = new Vector3(table.position.x + 0.14f, tableTopY, table.position.z - 0.10f);
            if (TryComputeRendererBounds(dice, out Bounds diceBounds))
            {
                dice.position += new Vector3(0f, tableTopY - diceBounds.min.y, 0f);
            }
        }

        private static bool TryComputeRendererBounds(Transform root, out Bounds combined)
        {
            combined = default;
            if (root == null)
            {
                return false;
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: false);
            bool hasAny = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                if (!hasAny)
                {
                    combined = r.bounds;
                    hasAny = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }

            return hasAny;
        }

        private static bool HasSlavicaMapEnvironment()
        {
            return GameObject.Find("Terrain") != null || GameObject.Find("Environments") != null;
        }

        private static void RepositionLegacySpawnPointsToVillage(Transform[] spawnPoints)
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                return;
            }

            for (int i = 0; i < spawnPoints.Length; i++)
            {
                Transform pt = spawnPoints[i];
                if (pt == null)
                {
                    continue;
                }

                Vector3 desired = DefaultVillageSpawnPointOffsets[i % DefaultVillageSpawnPointOffsets.Length];
                pt.position = FindClearGroundPosition(desired, 0.05f, clearanceRadius: 0.55f, ignoredRoot: pt.root);

                Vector3 toEntrance = DefaultVillageEntrancePosition - pt.position;
                toEntrance.y = 0f;
                if (toEntrance.sqrMagnitude > 0.01f)
                {
                    pt.rotation = Quaternion.LookRotation(toEntrance.normalized, Vector3.up);
                }
            }
        }

        private static Vector3 FindClearGroundPosition(
            Vector3 desiredPosition,
            float heightOffset,
            float clearanceRadius,
            Transform ignoredRoot)
        {
            Vector3 snapped = SnapPositionToGroundStatic(desiredPosition, heightOffset, ignoredRoot);
            if (!IsBlockedByWallCollider(snapped, clearanceRadius, ignoredRoot))
            {
                return snapped;
            }

            // Probe concentric rings around desiredPosition to guarantee zero wall overlap
            float[] radii = { 1.0f, 1.8f, 2.6f, 3.5f };
            for (int r = 0; r < radii.Length; r++)
            {
                for (int a = 0; a < 8; a++)
                {
                    float rad = (a / 8f) * Mathf.PI * 2f;
                    Vector3 candidate = desiredPosition + new Vector3(Mathf.Cos(rad) * radii[r], 0f, Mathf.Sin(rad) * radii[r]);
                    Vector3 grounded = SnapPositionToGroundStatic(candidate, heightOffset, ignoredRoot);
                    if (!IsBlockedByWallCollider(grounded, clearanceRadius, ignoredRoot))
                    {
                        return grounded;
                    }
                }
            }

            return snapped;
        }

        private static Vector3 SnapPositionToGroundStatic(Vector3 position, float heightOffset, Transform ignoredRoot)
        {
            // Probe from +4.5m above expected ground level (NOT +45m, which hits roofs, gate archways, and tree canopies)
            Vector3 origin = new Vector3(position.x, position.y + 4.5f, position.z);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 18f, ~0, QueryTriggerInteraction.Ignore);

            bool foundGround = false;
            float bestY = float.MinValue;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null) continue;
                if (ignoredRoot != null && hit.collider.transform.root == ignoredRoot) continue;
                if (hit.normal.y < 0.55f) continue;

                // Ignore overhead roofs/archways/trees if there is a lower ground surface below them
                string name = hit.collider.gameObject.name;
                if (name.IndexOf("Roof", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Gate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Tover", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (hit.point.y > bestY)
                {
                    bestY = hit.point.y;
                    foundGround = true;
                }
            }

            if (foundGround)
            {
                return new Vector3(position.x, bestY + heightOffset, position.z);
            }

            return new Vector3(position.x, heightOffset, position.z);
        }

        private static bool IsBlockedByWallCollider(Vector3 groundPosition, float clearanceRadius, Transform ignoredRoot)
        {
            Vector3 bottom = groundPosition + new Vector3(0f, 0.55f, 0f);
            Vector3 top = groundPosition + new Vector3(0f, 1.85f, 0f);
            Collider[] hits = Physics.OverlapCapsule(bottom, top, Mathf.Max(0.25f, clearanceRadius), ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null) continue;
                if (ignoredRoot != null && col.transform.root == ignoredRoot) continue;
                if (col is TerrainCollider) continue;

                string objName = col.gameObject.name;
                if (objName.IndexOf("Road", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Terrain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Ground", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Floor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Mud", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Sand", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                // Ignore low flat ground meshes beneath waist height
                if (col.bounds.max.y <= groundPosition.y + 0.45f)
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private void EnsureDefaultAllyVisualAssetsInEditor()
        {
#if UNITY_EDITOR
            if (_allyVisualPrefabs == null || _allyVisualPrefabs.Length == 0)
            {
                string[] allyModelPaths =
                {
                    "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/rich_citizzens_2.fbx",
                    "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/rich_citizzens_3.fbx",
                    "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/city_dwellers_2.fbx",
                    "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/peasant_2.fbx",
                    "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/peasant_3.fbx"
                };

                var loaded = new List<GameObject>(allyModelPaths.Length);
                for (int i = 0; i < allyModelPaths.Length; i++)
                {
                    GameObject model = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(allyModelPaths[i]);
                    if (model != null)
                    {
                        loaded.Add(model);
                    }
                }

                if (loaded.Count > 0)
                {
                    _allyVisualPrefabs = loaded.ToArray();
                }
            }

            if (_allyVisualTexture == null)
            {
                _allyVisualTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(
                    "Assets/Free Medieval 3D People Low Poly Pack/texture/people_texture_map.png");
            }
#endif
        }

        private static void SnapTransformToWalkableGround(Transform target, float heightOffset)
        {
            if (target == null)
            {
                return;
            }

            CharacterController cc = target.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            target.position = SnapPositionToGroundStatic(target.position, heightOffset, target.root);

            if (cc != null) cc.enabled = true;
        }

        private void SubscribeAll()
        {
            if (_waveManager != null)
            {
                _waveManager.EnemyKilledInWave += OnWaveEnemyKilledForDrops;
                _waveManager.WaveStarted += OnWaveStartedForJuice;
                _waveManager.WaveCompleted += OnWaveCompletedForAutoSave;
            }

            if (_weaponInventory != null)
            {
                _weaponInventory.WeaponUnlocked += OnInventoryWeaponChanged;
                _weaponInventory.WeaponEquipped += OnInventoryWeaponChanged;
                _weaponInventory.WeaponSold += OnInventoryWeaponSold;
            }

            if (_runStateController != null)
            {
                _runStateController.StateChanged += OnRunStateChangedForPresentation;
            }

            if (_playerActor != null)
            {
                _playerActor.PausePressed += TogglePause;
                _playerActor.InteractPressed += OnPlayerInteractPressed;
                if (_playerActor.WeaponController != null)
                {
                    _playerActor.WeaponController.TargetHit += OnPlayerTargetHitForCameraShake;
                    _playerActor.WeaponController.ParrySucceeded += OnPlayerParrySucceededForShake;
                }
                if (_playerActor.Health != null)
                {
                    _playerActor.Health.Damaged += OnPlayerDamagedForShake;
                }
            }

            if (_interactionController != null)
            {
                _interactionController.FocusedInteractableChanged += OnFocusedInteractableChanged;
            }

            if (_cinematicCamera != null)
            {
                _cinematicCamera.IntroCaptionUpdated += OnStoryCaptionUpdated;
            }

            if (_gamblingController != null)
            {
                _gamblingController.GambleResolved += OnGambleResolvedForCareer;
            }

            if (_saveService != null)
            {
                _saveService.AchievementUnlocked += OnAchievementUnlocked;
            }
        }

        private void UnsubscribeAll()
        {
            if (_waveManager != null)
            {
                _waveManager.EnemyKilledInWave -= OnWaveEnemyKilledForDrops;
                _waveManager.WaveStarted -= OnWaveStartedForJuice;
                _waveManager.WaveCompleted -= OnWaveCompletedForAutoSave;
            }

            if (_weaponInventory != null)
            {
                _weaponInventory.WeaponUnlocked -= OnInventoryWeaponChanged;
                _weaponInventory.WeaponEquipped -= OnInventoryWeaponChanged;
                _weaponInventory.WeaponSold -= OnInventoryWeaponSold;
            }

            if (_runStateController != null)
            {
                _runStateController.StateChanged -= OnRunStateChangedForPresentation;
            }

            if (_playerActor != null)
            {
                _playerActor.PausePressed -= TogglePause;
                _playerActor.InteractPressed -= OnPlayerInteractPressed;
                if (_playerActor.WeaponController != null)
                {
                    _playerActor.WeaponController.TargetHit -= OnPlayerTargetHitForCameraShake;
                    _playerActor.WeaponController.ParrySucceeded -= OnPlayerParrySucceededForShake;
                }
                if (_playerActor.Health != null)
                {
                    _playerActor.Health.Damaged -= OnPlayerDamagedForShake;
                }
            }

            if (_interactionController != null)
            {
                _interactionController.FocusedInteractableChanged -= OnFocusedInteractableChanged;
            }

            if (_cinematicCamera != null)
            {
                _cinematicCamera.IntroCaptionUpdated -= OnStoryCaptionUpdated;
            }

            if (_gamblingController != null)
            {
                _gamblingController.GambleResolved -= OnGambleResolvedForCareer;
            }

            if (_saveService != null)
            {
                _saveService.AchievementUnlocked -= OnAchievementUnlocked;
            }
        }

        private static void QuitApplication()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
