using System.Text;
using GoldAndGore.Economy;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using UnityEngine;
using UnityEngine.UI;

namespace GoldAndGore.UI
{
    /// <summary>
    /// Read-only HUD view displaying live player health, gold balance, wave counter,
    /// remaining enemies, and all 10 player stats. Owns zero authoritative gameplay rules.
    /// </summary>
    public sealed class ArenaHudView : MonoBehaviour
    {
        [Header("HUD Text Elements")]
        [SerializeField]
        private Text _healthText;

        [SerializeField]
        private Image _healthFillImage;

        [SerializeField]
        private Text _goldText;

        [SerializeField]
        private Text _waveText;

        [SerializeField]
        private Text _enemiesRemainingText;

        [SerializeField]
        private Text _statsSheetText;

        private readonly StringBuilder _statsBuilder = new StringBuilder(512);

        private HealthComponent _playerHealth;
        private IStatProvider _playerStats;
        private IGoldWallet _goldWallet;
        private WaveManager _waveManager;

        public string CurrentHealthDisplay => _healthText != null ? _healthText.text : string.Empty;
        public string CurrentGoldDisplay => _goldText != null ? _goldText.text : string.Empty;
        public string CurrentWaveDisplay => _waveText != null ? _waveText.text : string.Empty;
        public string CurrentEnemiesDisplay => _enemiesRemainingText != null ? _enemiesRemainingText.text : string.Empty;
        public string CurrentStatsDisplay => _statsSheetText != null ? _statsSheetText.text : string.Empty;

        private void OnDestroy()
        {
            UnsubscribeAll();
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
            Text statsSheetText = null)
        {
            UnsubscribeAll();

            if (healthText != null) _healthText = healthText;
            if (healthFillImage != null) _healthFillImage = healthFillImage;
            if (goldText != null) _goldText = goldText;
            if (waveText != null) _waveText = waveText;
            if (enemiesRemainingText != null) _enemiesRemainingText = enemiesRemainingText;
            if (statsSheetText != null) _statsSheetText = statsSheetText;

            _playerHealth = playerHealth;
            _playerStats = playerStats;
            _goldWallet = goldWallet;
            _waveManager = waveManager;

            if (_playerHealth != null)
            {
                _playerHealth.HealthChanged += OnHealthChanged;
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

            RefreshAll();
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
            RefreshStatsSheet();
        }

        private void OnHealthChanged(float current, float max)
        {
            float safeMax = Mathf.Max(1f, max);
            if (_healthFillImage != null)
            {
                _healthFillImage.fillAmount = Mathf.Clamp01(current / safeMax);
            }

            if (_healthText != null)
            {
                _healthText.text = $"HP: {Mathf.CeilToInt(current)} / {Mathf.CeilToInt(safeMax)}";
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
            RefreshWaveInfo();
        }

        private void OnWaveStateChanged(int waveNumber, WaveProgressionState state)
        {
            RefreshWaveInfo();
        }

        private void OnEnemySpawned(Enemies.EnemyActor enemy)
        {
            RefreshWaveInfo();
        }

        private void OnEnemyKilled(Enemies.EnemyActor enemy, int remainingCount)
        {
            RefreshWaveInfo();
        }

        private void OnStatChanged(StatType stat, float previous, float current)
        {
            RefreshStatsSheet();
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
            _statsBuilder.AppendLine("<b>PLAYER STATS</b>");
            _statsBuilder.AppendLine($"Max Health: {_playerStats.GetValue(StatType.Health):F1}");
            _statsBuilder.AppendLine($"Armor: {_playerStats.GetValue(StatType.Armor):F1}");
            _statsBuilder.AppendLine($"Damage: {_playerStats.GetValue(StatType.Damage):F1}");
            _statsBuilder.AppendLine($"Armor Pen: {_playerStats.GetValue(StatType.ArmorPenetration) * 100f:F1}%");
            _statsBuilder.AppendLine($"Attack Speed: {_playerStats.GetValue(StatType.AttackSpeed):F2}x");
            _statsBuilder.AppendLine($"Crit Chance: {_playerStats.GetValue(StatType.CriticalChance) * 100f:F1}%");
            _statsBuilder.AppendLine($"Crit Damage: {_playerStats.GetValue(StatType.CriticalDamage) * 100f:F0}%");
            _statsBuilder.AppendLine($"Move Speed: {_playerStats.GetValue(StatType.MovementSpeed):F2}");
            _statsBuilder.AppendLine($"Life Steal: {_playerStats.GetValue(StatType.LifeSteal) * 100f:F1}%");
            _statsBuilder.Append($"HP Regen: {_playerStats.GetValue(StatType.HealthRegeneration):F2}/s");

            _statsSheetText.text = _statsBuilder.ToString();
        }

        private void UnsubscribeAll()
        {
            if (_playerHealth != null)
            {
                _playerHealth.HealthChanged -= OnHealthChanged;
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
        }
    }
}
