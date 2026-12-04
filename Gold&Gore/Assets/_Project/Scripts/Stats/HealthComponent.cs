using System;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using UnityEngine;

namespace GoldAndGore.Stats
{
    /// <summary>
    /// Manages runtime current health, synchronization with <see cref="StatType.Health"/> (MaxHealth),
    /// <see cref="StatType.HealthRegeneration"/> ticking, and single-fire death transitions.
    /// </summary>
    public sealed class HealthComponent : MonoBehaviour, IDamageable
    {
        [SerializeField]
        private CombatTeam _team = CombatTeam.Player;

        [SerializeField]
        private EntityStatsDefinition _fallbackStatsDefinition;

        [Tooltip("If false (default), increasing MaxHealth via modifiers does not automatically heal CurrentHealth.")]
        [SerializeField]
        private bool _healOnMaxHealthIncrease;

        [SerializeField]
        private RunStateController _runStateController;

        private IStatProvider _statProvider;
        private IRunStateProvider _runStateProvider;
        private float _currentHealth;
        private float _maxHealth;
        private bool _isDead;
        private bool _isInitialized;

        public CombatTeam Team
        {
            get => _team;
            set => _team = value;
        }

        public bool IsAlive => !_isDead && _currentHealth > 0f;
        public bool IsDead => _isDead;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => _maxHealth;
        public float Armor => _statProvider != null ? _statProvider.GetValue(StatType.Armor) : 0f;
        public IStatProvider StatProvider => _statProvider;

        public event Action<float, float> HealthChanged;
        public event Action<float, object> Damaged;
        public event Action<float, object> Healed;
        public event Action<object> Died;

        private void Awake()
        {
            if (!_isInitialized)
            {
                var stats = new RuntimeStatBlock(_fallbackStatsDefinition);
                Initialize(stats, _runStateController, _healOnMaxHealthIncrease);
            }
        }

        private void OnDestroy()
        {
            UnsubscribeStatProvider();
        }

        private void Update()
        {
            TickRegeneration(Time.deltaTime);
        }

        public void Initialize(
            IStatProvider statProvider,
            IRunStateProvider runStateProvider = null,
            bool healOnMaxHealthIncrease = false)
        {
            UnsubscribeStatProvider();

            _statProvider = statProvider ?? new RuntimeStatBlock(_fallbackStatsDefinition);
            _runStateProvider = runStateProvider ?? _runStateController;
            _healOnMaxHealthIncrease = healOnMaxHealthIncrease;

            _statProvider.StatChanged += OnStatChanged;

            _maxHealth = Mathf.Max(1f, _statProvider.GetValue(StatType.Health));
            _currentHealth = _maxHealth;
            _isDead = false;
            _isInitialized = true;

            HealthChanged?.Invoke(_currentHealth, _maxHealth);
        }

        /// <summary>
        /// Resets health and death state for run restart or enemy pool reuse.
        /// </summary>
        public void ResetHealth()
        {
            if (_statProvider == null)
            {
                Initialize(new RuntimeStatBlock(_fallbackStatsDefinition), _runStateProvider, _healOnMaxHealthIncrease);
                return;
            }

            _maxHealth = Mathf.Max(1f, _statProvider.GetValue(StatType.Health));
            _currentHealth = _maxHealth;
            _isDead = false;
            HealthChanged?.Invoke(_currentHealth, _maxHealth);
        }

        /// <summary>
        /// Restores health silently from a saved run snapshot without triggering damage or heal feedback events.
        /// </summary>
        public void SetHealthForLoad(float currentHealth)
        {
            if (!_isInitialized)
            {
                Awake();
            }

            _maxHealth = _statProvider != null ? Mathf.Max(1f, _statProvider.GetValue(StatType.Health)) : Mathf.Max(1f, _maxHealth);
            _currentHealth = Mathf.Clamp(currentHealth, 1f, _maxHealth);
            _isDead = false;
            HealthChanged?.Invoke(_currentHealth, _maxHealth);
        }

        public float ApplyDamage(float amount, object source = null)
        {
            if (!_isInitialized)
            {
                Awake();
            }

            if (_isDead || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
            {
                return 0f;
            }

            if (_runStateProvider != null && !_runStateProvider.IsGameplayActive)
            {
                return 0f;
            }

            float previousHealth = _currentHealth;
            _currentHealth = Mathf.Max(0f, _currentHealth - amount);
            float actualDamage = previousHealth - _currentHealth;

            if (actualDamage > 0f)
            {
                Damaged?.Invoke(actualDamage, source);
                HealthChanged?.Invoke(_currentHealth, _maxHealth);
            }

            if (_currentHealth <= 0f && !_isDead)
            {
                _isDead = true;
                Died?.Invoke(source);
            }

            return actualDamage;
        }

        public float Heal(float amount, object source = null)
        {
            if (!_isInitialized)
            {
                Awake();
            }

            if (_isDead || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
            {
                return 0f;
            }

            float previousHealth = _currentHealth;
            _currentHealth = Mathf.Min(_maxHealth, _currentHealth + amount);
            float actualHealed = _currentHealth - previousHealth;

            if (actualHealed > 0f)
            {
                Healed?.Invoke(actualHealed, source);
                HealthChanged?.Invoke(_currentHealth, _maxHealth);
            }

            return actualHealed;
        }

        public void TickRegeneration(float deltaTime)
        {
            if (!_isInitialized || _isDead || deltaTime <= 0f || _statProvider == null)
            {
                return;
            }

            if (_runStateProvider != null && !_runStateProvider.IsGameplayActive)
            {
                return;
            }

            float regenPerSecond = _statProvider.GetValue(StatType.HealthRegeneration);
            if (regenPerSecond > 0f && _currentHealth < _maxHealth)
            {
                Heal(regenPerSecond * deltaTime, this);
            }
        }

        private void OnStatChanged(StatType stat, float previousValue, float newValue)
        {
            if (stat != StatType.Health)
            {
                return;
            }

            float newMax = Mathf.Max(1f, newValue);
            float delta = newMax - _maxHealth;
            _maxHealth = newMax;

            if (!_isDead)
            {
                if (delta > 0f && _healOnMaxHealthIncrease)
                {
                    _currentHealth = Mathf.Min(_maxHealth, _currentHealth + delta);
                }
                else if (_currentHealth > _maxHealth)
                {
                    _currentHealth = _maxHealth;
                }
            }

            HealthChanged?.Invoke(_currentHealth, _maxHealth);
        }

        private void UnsubscribeStatProvider()
        {
            if (_statProvider != null)
            {
                _statProvider.StatChanged -= OnStatChanged;
            }
        }
    }
}
