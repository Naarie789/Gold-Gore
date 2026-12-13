using System.Collections.Generic;
using System.Text;
using GoldAndGore.Allies;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Enemies;
using GoldAndGore.Gambling;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using UnityEngine;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Read-only HUD view displaying live player health (with dynamic bar width &amp; fill),
    /// a subtle red screen filter on damage and when under 20% health, gold balance, wave counter,
    /// remaining enemies, a top-center Boss Health Bar when a Boss is active, a center-screen
    /// Wave &amp; Event Announcement Banner, and an Intermission-only large 10-stat sheet with
    /// animated green "+num" / red "-num" stat-change highlights.
    /// </summary>
    public sealed class ArenaHudView : MonoBehaviour
    {
        public const float LowHealthThresholdRatio = 0.20f;
        private const float MaxDamageFlashAlpha = 0.26f;
        private const float DamageFlashDecayPerSecond = 0.60f;
        private const float LowHealthMinPulseAlpha = 0.12f;
        private const float LowHealthMaxPulseAlpha = 0.22f;
        private const float StatHighlightDurationSeconds = 4.5f;
        private const float StatPopDurationSeconds = 0.35f;
        private const float HitMarkerDurationSeconds = 0.16f;

        private static Sprite _sharedWhiteSprite;

        [Header("HUD Text & Bar Elements")]
        [SerializeField]
        private Text _healthText;

        [SerializeField]
        private Image _healthFillImage;

        [SerializeField]
        private Image _damageFilterImage;

        [SerializeField]
        private Image _crosshairImage;

        [SerializeField]
        private Text _goldText;

        [SerializeField]
        private Text _waveText;

        [SerializeField]
        private Text _enemiesRemainingText;

        [Header("Boss Health Bar (Top Center)")]
        [SerializeField]
        private GameObject _bossHealthPanelRoot;

        [SerializeField]
        private Text _bossNameText;

        [SerializeField]
        private Image _bossHealthFillImage;

        [SerializeField]
        private Text _bossHealthValueText;

        [Header("Wave & Boss Event Announcement Banner")]
        [SerializeField]
        private GameObject _announcementPanelRoot;

        [SerializeField]
        private Text _announcementTitleText;

        [SerializeField]
        private Text _announcementSubtitleText;

        [Header("Intermission-Only Large Stats Sheet")]
        [SerializeField]
        private GameObject _statsPanelRoot;

        [SerializeField]
        private Text _statsSheetText;

        [Header("Combat Ability & Interaction Readouts")]
        [SerializeField]
        private Text _equippedWeaponText;

        [SerializeField]
        private Text _abilityStatusText;

        [SerializeField]
        private Text _controlsHintText;

        [SerializeField]
        private GameObject _interactPromptRoot;

        [SerializeField]
        private Text _interactPromptText;

        [SerializeField]
        private GameObject _combatHudGroupRoot;

        [SerializeField]
        private GameObject _alliesStatusPanelRoot;

        [SerializeField]
        private Text _alliesStatusText;

        private readonly StringBuilder _statsBuilder = new StringBuilder(640);
        private readonly List<EnemyActor> _activeBosses = new List<EnemyActor>(4);

        private HealthComponent _playerHealth;
        private IStatProvider _playerStats;
        private IGoldWallet _goldWallet;
        private WaveManager _waveManager;
        private IRunStateProvider _runStateProvider;
        private RouletteGamblingController _gamblingController;
        private MeleeWeaponController _playerWeaponController;
        private GoldAndGore.Player.PlayerMovementController _playerMovementController;
        private GoldAndGore.Player.PlayerActor _playerActor;
        private AllyManager _allyManager;

        private float _currentDamageFlashAlpha;
        private float _lowHealthPulsePhase;
        private float _currentDamageFilterAlpha;
        private float _hitMarkerTimer;
        private bool _hitMarkerIsCritical;

        private bool _hasActiveStatHighlight;
        private StatType _highlightedStat;
        private float _highlightedStatDelta;
        private float _statHighlightTimer;
        private float _statPopTimer;

        private float _announcementTimer;
        private float _announcementTotalDuration;

        public string CurrentHealthDisplay => _healthText != null ? _healthText.text : string.Empty;
        public string CurrentGoldDisplay => _goldText != null ? _goldText.text : string.Empty;
        public string CurrentWaveDisplay => _waveText != null ? _waveText.text : string.Empty;
        public string CurrentEnemiesDisplay => _enemiesRemainingText != null ? _enemiesRemainingText.text : string.Empty;
        public string CurrentStatsDisplay => _statsSheetText != null ? _statsSheetText.text : string.Empty;
        public float CurrentHealthFillRatio => _healthFillImage != null ? _healthFillImage.fillAmount : 0f;
        public float CurrentDamageFilterAlpha => _currentDamageFilterAlpha;
        public float CurrentHitMarkerTimer => _hitMarkerTimer;
        public bool LastHitMarkerWasCritical => _hitMarkerIsCritical;
        public bool IsStatsSheetVisible => _statsPanelRoot != null ? _statsPanelRoot.activeSelf : (_statsSheetText != null && _statsSheetText.gameObject.activeSelf);
        public bool IsBossHealthBarVisible => _bossHealthPanelRoot != null && _bossHealthPanelRoot.activeSelf;
        public float CurrentBossHealthFillRatio => _bossHealthFillImage != null ? _bossHealthFillImage.fillAmount : 0f;
        public string CurrentBossNameDisplay => _bossNameText != null ? _bossNameText.text : string.Empty;
        public bool IsAnnouncementVisible => _announcementPanelRoot != null && _announcementPanelRoot.activeSelf;
        public string CurrentAnnouncementTitle => _announcementTitleText != null ? _announcementTitleText.text : string.Empty;

        public bool IsUnderLowHealthThreshold
        {
            get
            {
                if (_playerHealth == null || !_playerHealth.IsAlive || _playerHealth.MaxHealth <= 0f)
                {
                    return false;
                }

                return (_playerHealth.CurrentHealth / _playerHealth.MaxHealth) <= LowHealthThresholdRatio + 0.0001f;
            }
        }

        private void OnDestroy()
        {
            UnsubscribeAll();
        }

        private void Update()
        {
            TickHudAnimations(Time.unscaledDeltaTime);
        }

        public void Bind(
            HealthComponent playerHealth,
            IStatProvider playerStats,
            IGoldWallet goldWallet,
            WaveManager waveManager,
            Text healthText = null,
            Image healthFillImage = null,
            Text goldText = null,
            Text waveText = null,
            Text enemiesRemainingText = null,
            Text statsSheetText = null,
            GameObject statsPanelRoot = null,
            Image damageFilterImage = null,
            IRunStateProvider runStateProvider = null,
            RouletteGamblingController gamblingController = null,
            GameObject bossHealthPanelRoot = null,
            Text bossNameText = null,
            Image bossHealthFillImage = null,
            Text bossHealthValueText = null,
            GameObject announcementPanelRoot = null,
            Text announcementTitleText = null,
            Text announcementSubtitleText = null,
            MeleeWeaponController playerWeaponController = null,
            Image crosshairImage = null,
            Text equippedWeaponText = null,
            Text abilityStatusText = null,
            Text controlsHintText = null,
            GameObject interactPromptRoot = null,
            Text interactPromptText = null,
            GameObject combatHudGroupRoot = null,
            GoldAndGore.Player.PlayerActor playerActor = null,
            AllyManager allyManager = null,
            GameObject alliesStatusPanelRoot = null,
            Text alliesStatusText = null)
        {
            UnsubscribeAll();

            if (healthText != null) _healthText = healthText;
            if (healthFillImage != null) _healthFillImage = healthFillImage;
            if (goldText != null) _goldText = goldText;
            if (waveText != null) _waveText = waveText;
            if (enemiesRemainingText != null) _enemiesRemainingText = enemiesRemainingText;
            if (statsSheetText != null) _statsSheetText = statsSheetText;
            if (statsPanelRoot != null) _statsPanelRoot = statsPanelRoot;
            if (damageFilterImage != null) _damageFilterImage = damageFilterImage;
            if (crosshairImage != null) _crosshairImage = crosshairImage;
            if (bossHealthPanelRoot != null) _bossHealthPanelRoot = bossHealthPanelRoot;
            if (bossNameText != null) _bossNameText = bossNameText;
            if (bossHealthFillImage != null) _bossHealthFillImage = bossHealthFillImage;
            if (bossHealthValueText != null) _bossHealthValueText = bossHealthValueText;
            if (announcementPanelRoot != null) _announcementPanelRoot = announcementPanelRoot;
            if (announcementTitleText != null) _announcementTitleText = announcementTitleText;
            if (announcementSubtitleText != null) _announcementSubtitleText = announcementSubtitleText;
            if (equippedWeaponText != null) _equippedWeaponText = equippedWeaponText;
            if (abilityStatusText != null) _abilityStatusText = abilityStatusText;
            if (controlsHintText != null) _controlsHintText = controlsHintText;
            if (interactPromptRoot != null) _interactPromptRoot = interactPromptRoot;
            if (interactPromptText != null) _interactPromptText = interactPromptText;
            if (combatHudGroupRoot != null) _combatHudGroupRoot = combatHudGroupRoot;
            if (alliesStatusPanelRoot != null) _alliesStatusPanelRoot = alliesStatusPanelRoot;
            if (alliesStatusText != null) _alliesStatusText = alliesStatusText;

            _playerActor = playerActor;
            _playerMovementController = playerActor != null ? playerActor.Movement : null;
            _allyManager = allyManager;

            if (_statsPanelRoot == null && _statsSheetText != null && _statsSheetText.transform.parent != null)
            {
                _statsPanelRoot = _statsSheetText.transform.parent.gameObject;
            }

            ConfigureFilledBarImage(_healthFillImage);
            ConfigureFilledBarImage(_bossHealthFillImage);

            _playerHealth = playerHealth;
            _playerStats = playerStats;
            _goldWallet = goldWallet;
            _waveManager = waveManager;
            _runStateProvider = runStateProvider;
            _gamblingController = gamblingController;
            _playerWeaponController = playerWeaponController;

            if (_playerWeaponController != null)
            {
                _playerWeaponController.TargetHit += OnPlayerTargetHit;
            }

            if (_playerHealth != null)
            {
                _playerHealth.HealthChanged += OnHealthChanged;
                _playerHealth.Damaged += OnPlayerDamaged;
            }

            if (_playerStats != null)
            {
                _playerStats.StatChanged += OnStatChanged;
            }

            if (_goldWallet != null)
            {
                _goldWallet.GoldChanged += OnGoldChanged;
            }

            if (_waveManager != null)
            {
                _waveManager.WaveStarted += OnWaveStarted;
                _waveManager.WaveStateChanged += OnWaveStateChanged;
                _waveManager.EnemySpawned += OnEnemySpawned;
                _waveManager.EnemyKilledInWave += OnEnemyKilled;
            }

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged += OnRunStateChanged;
            }

            if (_gamblingController != null)
            {
                _gamblingController.GamblePresentationCompleted += OnGamblePresentationCompleted;
            }

            if (_allyManager != null)
            {
                _allyManager.AlliesChanged += RefreshAlliesStatusPlaque;
                _allyManager.RecruitAvailabilityChanged += OnAllyRecruitAvailabilityChanged;
            }

            UpdateStatsPanelVisibility(_runStateProvider != null ? _runStateProvider.CurrentState : RunState.Playing);
            RefreshBossHealthBar();
            RefreshAll();
            TickHudAnimations(0f);
        }

        public void RefreshAll()
        {
            if (_playerHealth != null)
            {
                OnHealthChanged(_playerHealth.CurrentHealth, _playerHealth.MaxHealth);
            }

            if (_goldWallet != null)
            {
                OnGoldChanged(_goldWallet.CurrentGold, _goldWallet.CurrentGold, 0);
            }

            RefreshWaveInfo();
            RefreshBossHealthBar();
            RefreshStatsSheet();
            RefreshControlsAndWeaponReadout();
            RefreshAlliesStatusPlaque();
        }

        public void SetInteractPrompt(string title, string actionLabel, bool visible)
        {
            if (_interactPromptRoot != null)
            {
                _interactPromptRoot.SetActive(visible);
            }

            if (_interactPromptText != null && visible)
            {
                string interactKey = _playerActor != null ? _playerActor.GetActionBindingDisplay("Interact", "E") : "E";
                _interactPromptText.text = $"<color=#F0C858><b>[{interactKey}]</b></color> {actionLabel}\n<size=15><color=#C8B89A>{title}</color></size>";
            }
        }

        public void RefreshControlsAndWeaponReadout()
        {
            if (_equippedWeaponText != null && _playerWeaponController != null)
            {
                WeaponInstance inst = _playerWeaponController.EquippedWeaponInstance;
                if (inst != null)
                {
                    string hex = IntermissionArmoryView.GetRarityHex(inst.Rarity);
                    _equippedWeaponText.text = $"<color={hex}><b>Lv.{inst.Level} {inst.DisplayName.ToUpperInvariant()}</b></color>";
                }
            }

            if (_controlsHintText != null)
            {
                string atk = _playerActor != null ? _playerActor.GetActionBindingDisplay("Attack", "LMB") : "LMB";
                string pry = _playerActor != null ? _playerActor.GetActionBindingDisplay("Parry", "RMB") : "RMB";
                string dsh = _playerActor != null ? _playerActor.GetActionBindingDisplay("Dash", "Q") : "Q";
                string spr = _playerActor != null ? _playerActor.GetActionBindingDisplay("Sprint", "Shift") : "Shift";
                _controlsHintText.text =
                    $"<color=#E8BE54><b>{atk}</b></color>: Slash   |   <color=#E8BE54><b>{pry}</b></color>: Parry\n" +
                    $"<color=#E8BE54><b>{dsh}</b></color>: Dash   |   <color=#E8BE54><b>{spr}</b></color>: Sprint";
            }
        }

        /// <summary>
        /// Displays an animated center-screen announcement banner for wave starts, Boss waves, or custom arena events.
        /// </summary>
        public void ShowAnnouncement(string title, string subtitle, Color titleColor, float durationSeconds = 2.6f)
        {
            _announcementTotalDuration = Mathf.Max(0.25f, durationSeconds);
            _announcementTimer = _announcementTotalDuration;

            if (_announcementTitleText != null)
            {
                _announcementTitleText.text = title ?? string.Empty;
                _announcementTitleText.color = titleColor;
            }

            if (_announcementSubtitleText != null)
            {
                _announcementSubtitleText.text = subtitle ?? string.Empty;
            }

            if (_announcementPanelRoot != null)
            {
                _announcementPanelRoot.SetActive(true);
                _announcementPanelRoot.transform.localScale = Vector3.one;
            }
        }

        /// <summary>
        /// Triggers the crosshair hit-marker flash: Pure White for normal melee hits, Bright Yellow (larger) for Critical Hits.
        /// </summary>
        public void TriggerHitMarker(bool isCritical)
        {
            _hitMarkerTimer = HitMarkerDurationSeconds;
            _hitMarkerIsCritical = isCritical;
            TickHudAnimations(0f);
        }

        /// <summary>
        /// Triggers the animated green "+num" or red "-num" highlight on <paramref name="stat"/> in the Intermission stats sheet.
        /// </summary>
        public void NotifyStatGambleChange(StatType stat, float delta)
        {
            _hasActiveStatHighlight = true;
            _highlightedStat = stat;
            _highlightedStatDelta = delta;
            _statHighlightTimer = StatHighlightDurationSeconds;
            _statPopTimer = StatPopDurationSeconds;
            RefreshStatsSheet();
        }

        /// <summary>
        /// Advances the damage flash decay, under-20% low-health pulse, announcement banner timer, and stat gamble pop animation.
        /// </summary>
        public void TickHudAnimations(float deltaTime)
        {
            if (deltaTime > 0f)
            {
                _currentDamageFlashAlpha = Mathf.Max(0f, _currentDamageFlashAlpha - (DamageFlashDecayPerSecond * deltaTime));
            }

            float lowHealthAlpha = 0f;
            if (IsUnderLowHealthThreshold)
            {
                if (deltaTime > 0f)
                {
                    _lowHealthPulsePhase += deltaTime * 4.5f;
                }

                float pulse01 = (Mathf.Sin(_lowHealthPulsePhase) + 1f) * 0.5f;
                lowHealthAlpha = Mathf.Lerp(LowHealthMinPulseAlpha, LowHealthMaxPulseAlpha, pulse01);
            }
            else
            {
                _lowHealthPulsePhase = 0f;
            }

            _currentDamageFilterAlpha = Mathf.Clamp(Mathf.Max(_currentDamageFlashAlpha, lowHealthAlpha), 0f, 0.34f);

            if (_damageFilterImage != null)
            {
                Color c = _damageFilterImage.color;
                c.r = 0.72f;
                c.g = 0.05f;
                c.b = 0.05f;
                c.a = _currentDamageFilterAlpha;
                _damageFilterImage.color = c;
            }

            if (_abilityStatusText != null && (_runStateProvider == null || _runStateProvider.IsGameplayActive))
            {
                float parryCd = _playerWeaponController != null ? _playerWeaponController.ParryCooldownRemaining : 0f;
                float dashCd = _playerMovementController != null ? _playerMovementController.DashCooldownRemaining : 0f;
                string parryStr = parryCd <= 0.01f ? "<color=#E8BE54><b>PARRY READY</b></color>" : $"<color=#A08E78>PARRY {parryCd:F1}s</color>";
                string dashStr = dashCd <= 0.01f ? "<color=#E8BE54><b>DASH READY</b></color>" : $"<color=#A08E78>DASH {dashCd:F1}s</color>";
                _abilityStatusText.text = $"{parryStr}   |   {dashStr}";
            }

            if (_alliesStatusPanelRoot != null && _alliesStatusPanelRoot.activeSelf && _allyManager != null)
            {
                RefreshAlliesStatusPlaque();
            }

            if (_hitMarkerTimer > 0f && deltaTime > 0f)
            {
                _hitMarkerTimer = Mathf.Max(0f, _hitMarkerTimer - deltaTime);
            }

            if (_crosshairImage != null)
            {
                if (_hitMarkerTimer > 0f)
                {
                    _crosshairImage.color = _hitMarkerIsCritical
                        ? new Color(1f, 0.90f, 0.12f, 1f)
                        : Color.white;
                    float scale = _hitMarkerIsCritical ? 1.85f : 1.45f;
                    _crosshairImage.rectTransform.localScale = new Vector3(scale, scale, 1f);
                }
                else
                {
                    _crosshairImage.color = new Color(1f, 0.9f, 0.6f, 0.85f);
                    _crosshairImage.rectTransform.localScale = Vector3.one;
                }
            }

            if (_announcementTimer > 0f && deltaTime > 0f)
            {
                _announcementTimer = Mathf.Max(0f, _announcementTimer - deltaTime);
                if (_announcementPanelRoot != null)
                {
                    float elapsed = _announcementTotalDuration - _announcementTimer;
                    if (elapsed < 0.22f)
                    {
                        float pop = Mathf.Lerp(1.14f, 1.0f, elapsed / 0.22f);
                        _announcementPanelRoot.transform.localScale = new Vector3(pop, pop, 1f);
                    }
                    else
                    {
                        _announcementPanelRoot.transform.localScale = Vector3.one;
                    }

                    if (_announcementTimer <= 0f)
                    {
                        _announcementPanelRoot.SetActive(false);
                    }
                }
            }

            if (_hasActiveStatHighlight && deltaTime > 0f)
            {
                _statHighlightTimer -= deltaTime;
                if (_statPopTimer > 0f)
                {
                    _statPopTimer = Mathf.Max(0f, _statPopTimer - deltaTime);
                    if (_statsPanelRoot != null)
                    {
                        float popT = _statPopTimer / StatPopDurationSeconds;
                        float scale = 1f + (Mathf.Sin(popT * Mathf.PI) * 0.06f);
                        _statsPanelRoot.transform.localScale = new Vector3(scale, scale, 1f);
                    }
                }
                else if (_statsPanelRoot != null)
                {
                    _statsPanelRoot.transform.localScale = Vector3.one;
                }

                if (_statHighlightTimer <= 0f)
                {
                    _hasActiveStatHighlight = false;
                    if (_statsPanelRoot != null)
                    {
                        _statsPanelRoot.transform.localScale = Vector3.one;
                    }

                    RefreshStatsSheet();
                }
            }
        }

        private static void ConfigureFilledBarImage(Image barImage)
        {
            if (barImage == null)
            {
                return;
            }

            if (barImage.sprite == null)
            {
                barImage.sprite = GetOrCreateWhiteSprite();
            }

            barImage.type = Image.Type.Filled;
            barImage.fillMethod = Image.FillMethod.Horizontal;
            barImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        }

        private static void ApplyBarFillAndAnchor(Image barImage, float fillRatio01)
        {
            if (barImage == null)
            {
                return;
            }

            float clamped = Mathf.Clamp01(fillRatio01);
            ConfigureFilledBarImage(barImage);
            barImage.fillAmount = clamped;

            RectTransform rt = barImage.rectTransform;
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = new Vector2(clamped, 1f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
        }

        private static Sprite GetOrCreateWhiteSprite()
        {
            if (_sharedWhiteSprite == null)
            {
                Texture2D tex = Texture2D.whiteTexture;
                _sharedWhiteSprite = Sprite.Create(
                    tex,
                    new Rect(0f, 0f, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f));
            }

            return _sharedWhiteSprite;
        }

        private void OnHealthChanged(float current, float max)
        {
            float safeMax = Mathf.Max(1f, max);
            float fillRatio = Mathf.Clamp01(current / safeMax);
            ApplyBarFillAndAnchor(_healthFillImage, fillRatio);

            if (_healthText != null)
            {
                _healthText.text = $"HP: {Mathf.CeilToInt(current)} / {Mathf.CeilToInt(safeMax)}";
            }

            TickHudAnimations(0f);
        }

        private void OnPlayerDamaged(float damageAmount, object source)
        {
            float maxHp = _playerHealth != null ? Mathf.Max(1f, _playerHealth.MaxHealth) : 100f;
            float severity = Mathf.Clamp01(damageAmount / (maxHp * 0.35f));
            float flash = Mathf.Lerp(0.16f, MaxDamageFlashAlpha, severity);
            _currentDamageFlashAlpha = Mathf.Max(_currentDamageFlashAlpha, flash);
            GameAudioPresenter.Instance?.PlayPlayerHurt();
            TickHudAnimations(0f);
        }

        private void OnPlayerTargetHit(IDamageable target, DamageResult result)
        {
            if (result.ActualDamageDealt > 0f)
            {
                TriggerHitMarker(result.IsCritical);
            }
        }

        private void OnGoldChanged(int previous, int current, int delta)
        {
            if (_goldText != null)
            {
                _goldText.text = $"GOLD: {current}";
            }
        }

        private void OnWaveStarted(int waveNumber, int totalScheduled)
        {
            ClearTrackedBosses();
            RefreshWaveInfo();
            RefreshBossHealthBar();

            bool isBossWave = _waveManager != null && _waveManager.Config != null && _waveManager.Config.IsBossWave(waveNumber);
            if (isBossWave)
            {
                GameAudioPresenter.Instance?.PlayBossWaveHorn();
                ShowAnnouncement(
                    $"☠ BLOOD BOSS WAVE {waveNumber} ☠",
                    "THE USURPER'S EXECUTIONERS MARCH — SPILL ROYAL BLOOD!",
                    new Color(0.95f, 0.22f, 0.16f, 1f),
                    durationSeconds: 3.6f);
            }
            else
            {
                ShowAnnouncement(
                    $"⚔ WAVE {waveNumber} — BLOOD RISES ⚔",
                    $"SLAUGHTER ALL {totalScheduled} CHALLENGERS FOR GOLD & GORE",
                    new Color(0.92f, 0.20f, 0.16f, 1f),
                    durationSeconds: 2.5f);
            }
        }

        private void OnWaveStateChanged(int waveNumber, WaveProgressionState state)
        {
            RefreshWaveInfo();
            RefreshBossHealthBar();
        }

        private void OnEnemySpawned(EnemyActor enemy)
        {
            RefreshWaveInfo();

            if (enemy != null && enemy.Definition != null && enemy.Definition.Category == EnemyArchetypeCategory.Boss)
            {
                if (!_activeBosses.Contains(enemy))
                {
                    _activeBosses.Add(enemy);
                    if (enemy.Health != null)
                    {
                        enemy.Health.HealthChanged += OnTrackedBossHealthChanged;
                    }
                }

                ShowAnnouncement(
                    $"⚔ {enemy.Definition.DisplayName.ToUpperInvariant()} HAS ENTERED THE ARENA! ⚔",
                    $"Boss Wave {Mathf.Max(1, _waveManager != null ? _waveManager.CurrentWaveNumber : 1)} — Slay the Boss!",
                    new Color(1f, 0.24f, 0.18f, 1f),
                    durationSeconds: 3.2f);
            }

            RefreshBossHealthBar();
        }

        private void OnEnemyKilled(EnemyActor enemy, int remainingCount)
        {
            RefreshWaveInfo();
            if (enemy != null && _activeBosses.Remove(enemy))
            {
                if (enemy.Health != null)
                {
                    enemy.Health.HealthChanged -= OnTrackedBossHealthChanged;
                }
            }

            RefreshBossHealthBar();
        }

        private void OnTrackedBossHealthChanged(float current, float max)
        {
            RefreshBossHealthBar();
        }

        private void RefreshBossHealthBar()
        {
            // Prune dead or inactive bosses
            for (int i = _activeBosses.Count - 1; i >= 0; i--)
            {
                EnemyActor boss = _activeBosses[i];
                if (boss == null || !boss.gameObject.activeInHierarchy || !boss.IsAlive)
                {
                    if (boss != null && boss.Health != null)
                    {
                        boss.Health.HealthChanged -= OnTrackedBossHealthChanged;
                    }

                    _activeBosses.RemoveAt(i);
                }
            }

            bool showBossBar = _activeBosses.Count > 0 && (_runStateProvider == null || _runStateProvider.IsGameplayActive);
            if (_bossHealthPanelRoot != null)
            {
                _bossHealthPanelRoot.SetActive(showBossBar);
            }

            if (!showBossBar)
            {
                return;
            }

            EnemyActor primaryBoss = _activeBosses[0];
            float currentHp = primaryBoss.Health != null ? primaryBoss.Health.CurrentHealth : 0f;
            float maxHp = primaryBoss.Health != null ? Mathf.Max(1f, primaryBoss.Health.MaxHealth) : 1f;

            if (_bossNameText != null)
            {
                string displayName = primaryBoss.Definition != null ? primaryBoss.Definition.DisplayName.ToUpperInvariant() : "ARENA BOSS";
                _bossNameText.text = $"⚔ {displayName} — BOSS ⚔";
            }

            ApplyBarFillAndAnchor(_bossHealthFillImage, currentHp / maxHp);

            if (_bossHealthValueText != null)
            {
                _bossHealthValueText.text = $"{Mathf.CeilToInt(currentHp)} / {Mathf.CeilToInt(maxHp)}";
            }
        }

        private void ClearTrackedBosses()
        {
            for (int i = 0; i < _activeBosses.Count; i++)
            {
                EnemyActor boss = _activeBosses[i];
                if (boss != null && boss.Health != null)
                {
                    boss.Health.HealthChanged -= OnTrackedBossHealthChanged;
                }
            }

            _activeBosses.Clear();
        }

        private void OnStatChanged(StatType stat, float previous, float current) => RefreshStatsSheet();

        private void OnRunStateChanged(RunState previous, RunState current)
        {
            if (current != RunState.Intermission)
            {
                _hasActiveStatHighlight = false;
                _statHighlightTimer = 0f;
                if (_statsPanelRoot != null)
                {
                    _statsPanelRoot.transform.localScale = Vector3.one;
                }
            }

            if (current == RunState.Intermission && _announcementPanelRoot != null)
            {
                _announcementTimer = 0f;
                _announcementPanelRoot.SetActive(false);
            }

            UpdateStatsPanelVisibility(current);
            RefreshBossHealthBar();
            RefreshStatsSheet();
        }

        private void OnGamblePresentationCompleted(GambleResult result)
        {
            if (result.IsSuccess)
            {
                NotifyStatGambleChange(result.AffectedStat, result.FinalStatDelta);
            }
        }

        private void UpdateStatsPanelVisibility(RunState state)
        {
            bool showCombatHud = state == RunState.Playing || state == RunState.Intermission || state == RunState.Paused;
            if (_combatHudGroupRoot != null)
            {
                _combatHudGroupRoot.SetActive(showCombatHud);
            }

            if (_crosshairImage != null)
            {
                _crosshairImage.gameObject.SetActive(state == RunState.Playing);
            }

            bool showStats = state == RunState.Intermission;
            if (_statsPanelRoot != null)
            {
                _statsPanelRoot.SetActive(showStats);
            }
            else if (_statsSheetText != null)
            {
                _statsSheetText.gameObject.SetActive(showStats);
            }
        }

        private void RefreshWaveInfo()
        {
            if (_waveManager == null)
            {
                return;
            }

            int wave = Mathf.Max(1, _waveManager.CurrentWaveNumber);
            if (_waveText != null)
            {
                _waveText.text = $"WAVE: {wave} / {_waveManager.TotalWaves}";
            }

            if (_enemiesRemainingText != null)
            {
                _enemiesRemainingText.text = $"ENEMIES: {_waveManager.RemainingWaveEnemyCount}";
            }
        }

        private void RefreshStatsSheet()
        {
            if (_playerStats == null || _statsSheetText == null)
            {
                return;
            }

            _statsBuilder.Clear();
            _statsBuilder.AppendLine("<color=#F0C858><b><size=25>CHALLENGER LEDGER</size></b></color>");
            _statsBuilder.AppendLine("<color=#8C6C38>────────────────────</color>");

            AppendStatLine(StatType.Health, "Max Health", $"{_playerStats.GetValue(StatType.Health):F1}", isPercent: false);
            AppendStatLine(StatType.Armor, "Armor", $"{_playerStats.GetValue(StatType.Armor):F1}", isPercent: false);
            AppendStatLine(StatType.Damage, "Damage", $"{_playerStats.GetValue(StatType.Damage):F1}", isPercent: false);
            AppendStatLine(StatType.ArmorPenetration, "Armor Pen", $"{_playerStats.GetValue(StatType.ArmorPenetration) * 100f:F1}%", isPercent: true);
            AppendStatLine(StatType.AttackSpeed, "Attack Speed", $"{_playerStats.GetValue(StatType.AttackSpeed):F2}x", isPercent: false);
            AppendStatLine(StatType.CriticalChance, "Crit Chance", $"{_playerStats.GetValue(StatType.CriticalChance) * 100f:F1}%", isPercent: true);
            AppendStatLine(StatType.CriticalDamage, "Crit Damage", $"{_playerStats.GetValue(StatType.CriticalDamage) * 100f:F0}%", isPercent: true);
            AppendStatLine(StatType.MovementSpeed, "Move Speed", $"{_playerStats.GetValue(StatType.MovementSpeed):F2}", isPercent: false);
            AppendStatLine(StatType.LifeSteal, "Life Steal", $"{_playerStats.GetValue(StatType.LifeSteal) * 100f:F1}%", isPercent: true);
            AppendStatLine(StatType.HealthRegeneration, "HP Regen", $"{_playerStats.GetValue(StatType.HealthRegeneration):F2}/s", isPercent: false);
            AppendStatLine(StatType.GoldMultiplier, "Gold / Kill", $"{_playerStats.GetValue(StatType.GoldMultiplier):F2}x", isPercent: false, isLastLine: true);

            _statsSheetText.text = _statsBuilder.ToString();
        }

        private void AppendStatLine(StatType stat, string label, string formattedValue, bool isPercent, bool isLastLine = false)
        {
            bool isHighlighted = _hasActiveStatHighlight && _highlightedStat == stat;
            if (isHighlighted)
            {
                bool isPositive = _highlightedStatDelta >= 0f;
                string colorHex = isPositive ? "#7AD45C" : "#D63832";
                string sign = isPositive ? "+" : string.Empty;
                string arrow = isPositive ? "▲" : "▼";
                string deltaText = isPercent
                    ? $"{sign}{_highlightedStatDelta * 100f:F1}%"
                    : $"{sign}{_highlightedStatDelta:F2}";

                _statsBuilder.Append($"<b><color={colorHex}>► {label}: {formattedValue}   ({deltaText} {arrow})</color></b>");
            }
            else
            {
                _statsBuilder.Append($"{label}: <b>{formattedValue}</b>");
            }

            if (!isLastLine)
            {
                _statsBuilder.AppendLine();
            }
        }

        private void OnAllyRecruitAvailabilityChanged(int availableTokens)
        {
            RefreshAlliesStatusPlaque();
        }

        public void RefreshAlliesStatusPlaque()
        {
            if (_alliesStatusPanelRoot == null && _alliesStatusText == null)
            {
                return;
            }

            bool hasAllies = _allyManager != null && _allyManager.ActiveAllyCount > 0;
            bool show = hasAllies && (_runStateProvider == null || _runStateProvider.CurrentState == RunState.Playing || _runStateProvider.CurrentState == RunState.Paused);

            if (_alliesStatusPanelRoot != null)
            {
                _alliesStatusPanelRoot.SetActive(show);
            }

            if (!show || _alliesStatusText == null)
            {
                return;
            }

            int living = _allyManager.LivingAllyCount;
            int total = _allyManager.ActiveAllyCount;
            AllyActor lead = _allyManager.ActiveAllies[0];
            string weaponText = lead != null && lead.SyncedWeapon != null
                ? $"Lv.{lead.SyncedWeapon.Level} {lead.SyncedWeapon.DisplayName}"
                : "Synced Gear";
            string leadHp = lead != null && lead.Health != null
                ? $"{Mathf.CeilToInt(lead.Health.CurrentHealth)}/{Mathf.CeilToInt(lead.Health.MaxHealth)}"
                : string.Empty;

            _alliesStatusText.text = total == 1 && lead != null
                ? $"<color=#7AD45C><b>⚔ {lead.DisplayName.ToUpperInvariant()}</b></color>  ({leadHp})\n<size=14><color=#E8BE54>{weaponText}</color></size>"
                : $"<color=#7AD45C><b>⚔ SWORN ALLIES: {living} / {total}</b></color>\n<size=14><color=#E8BE54>Gear: {weaponText}</color></size>";
        }

        private void UnsubscribeAll()
        {
            ClearTrackedBosses();

            if (_playerHealth != null)
            {
                _playerHealth.HealthChanged -= OnHealthChanged;
                _playerHealth.Damaged -= OnPlayerDamaged;
            }

            if (_playerStats != null)
            {
                _playerStats.StatChanged -= OnStatChanged;
            }

            if (_goldWallet != null)
            {
                _goldWallet.GoldChanged -= OnGoldChanged;
            }

            if (_waveManager != null)
            {
                _waveManager.WaveStarted -= OnWaveStarted;
                _waveManager.WaveStateChanged -= OnWaveStateChanged;
                _waveManager.EnemySpawned -= OnEnemySpawned;
                _waveManager.EnemyKilledInWave -= OnEnemyKilled;
            }

            if (_runStateProvider != null)
            {
                _runStateProvider.StateChanged -= OnRunStateChanged;
            }

            if (_gamblingController != null)
            {
                _gamblingController.GamblePresentationCompleted -= OnGamblePresentationCompleted;
            }

            if (_playerWeaponController != null)
            {
                _playerWeaponController.TargetHit -= OnPlayerTargetHit;
            }

            if (_allyManager != null)
            {
                _allyManager.AlliesChanged -= RefreshAlliesStatusPlaque;
                _allyManager.RecruitAvailabilityChanged -= OnAllyRecruitAvailabilityChanged;
            }
        }
    }
}
