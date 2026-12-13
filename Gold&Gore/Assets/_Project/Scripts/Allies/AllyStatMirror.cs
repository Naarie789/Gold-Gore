using System;
using System.Collections.Generic;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Allies
{
    /// <summary>
    /// Live <see cref="IStatProvider"/> that automatically mirrors and upgrades an ally's stats
    /// whenever the player's <see cref="IStatProvider"/> changes (from roulette gambles, buffs, or save loads).
    /// Supports per-stat scaling factors (e.g., a slight movement speed bonus so allies keep pace with the player).
    /// </summary>
    public sealed class AllyStatMirror : IStatProvider, IDisposable
    {
        private readonly IStatProvider _playerStats;
        private readonly float _healthScale;
        private readonly float _damageScale;
        private readonly float _armorScale;
        private readonly float _moveSpeedScale;
        private readonly float _attackSpeedScale;
        private readonly Dictionary<StatType, float> _cachedValues = new Dictionary<StatType, float>(12);
        private readonly List<StatModifier> _emptyModifiers = new List<StatModifier>(0);
        private bool _isDisposed;

        public event Action<StatType, float, float> StatChanged;

        public AllyStatMirror(
            IStatProvider playerStats,
            float healthScale = 1.0f,
            float damageScale = 1.0f,
            float armorScale = 1.0f,
            float moveSpeedScale = 1.08f,
            float attackSpeedScale = 1.0f)
        {
            _playerStats = playerStats ?? new RuntimeStatBlock();
            _healthScale = Mathf.Max(0.1f, healthScale);
            _damageScale = Mathf.Max(0.1f, damageScale);
            _armorScale = Mathf.Max(0f, armorScale);
            _moveSpeedScale = Mathf.Max(0.25f, moveSpeedScale);
            _attackSpeedScale = Mathf.Max(0.25f, attackSpeedScale);

            RefreshAllCachedStats(notifyChanges: false);
            _playerStats.StatChanged += OnPlayerStatChanged;
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            if (_playerStats != null)
            {
                _playerStats.StatChanged -= OnPlayerStatChanged;
            }
        }

        /// <summary>
        /// Forces a full resynchronization of every <see cref="StatType"/> from the player's stats.
        /// </summary>
        public void SyncAllFromPlayer()
        {
            RefreshAllCachedStats(notifyChanges: true);
        }

        public float GetBaseValue(StatType stat)
        {
            return ScaleStat(stat, _playerStats.GetBaseValue(stat));
        }

        public float GetValue(StatType stat)
        {
            if (_cachedValues.TryGetValue(stat, out float cached))
            {
                return cached;
            }

            float computed = ComputeScaledPlayerStat(stat);
            _cachedValues[stat] = computed;
            return computed;
        }

        public float GetMinValue(StatType stat)
        {
            return ScaleStat(stat, _playerStats.GetMinValue(stat));
        }

        public float GetMaxValue(StatType stat)
        {
            return ScaleStat(stat, _playerStats.GetMaxValue(stat));
        }

        public bool IsAtMinCap(StatType stat) => _playerStats.IsAtMinCap(stat);
        public bool IsAtMaxCap(StatType stat) => _playerStats.IsAtMaxCap(stat);
        public IReadOnlyList<StatModifier> GetModifiers(StatType stat) => _emptyModifiers;

        public Guid AddModifier(StatModifier modifier) => Guid.Empty;
        public bool RemoveModifier(Guid modifierId) => false;
        public int RemoveModifiersFromSource(object source) => 0;
        public void ClearModifiers() { }
        public void Tick(float deltaTime) { }

        private void OnPlayerStatChanged(StatType stat, float previousPlayerValue, float newPlayerValue)
        {
            float prevAllyValue = _cachedValues.TryGetValue(stat, out float oldVal)
                ? oldVal
                : ScaleStat(stat, previousPlayerValue);

            float nextAllyValue = ScaleStat(stat, newPlayerValue);
            _cachedValues[stat] = nextAllyValue;

            if (!Mathf.Approximately(prevAllyValue, nextAllyValue))
            {
                StatChanged?.Invoke(stat, prevAllyValue, nextAllyValue);
            }
        }

        private void RefreshAllCachedStats(bool notifyChanges)
        {
            var statTypes = (StatType[])Enum.GetValues(typeof(StatType));
            for (int i = 0; i < statTypes.Length; i++)
            {
                StatType stat = statTypes[i];
                float prev = _cachedValues.TryGetValue(stat, out float existing) ? existing : 0f;
                float next = ComputeScaledPlayerStat(stat);
                _cachedValues[stat] = next;

                if (notifyChanges && !Mathf.Approximately(prev, next))
                {
                    StatChanged?.Invoke(stat, prev, next);
                }
            }
        }

        private float ComputeScaledPlayerStat(StatType stat)
        {
            return ScaleStat(stat, _playerStats.GetValue(stat));
        }

        private float ScaleStat(StatType stat, float playerValue)
        {
            if (float.IsNaN(playerValue) || float.IsInfinity(playerValue))
            {
                return 0f;
            }

            switch (stat)
            {
                case StatType.Health:
                    return Mathf.Max(1f, playerValue * _healthScale);
                case StatType.Damage:
                    return Mathf.Max(0f, playerValue * _damageScale);
                case StatType.Armor:
                    return playerValue * _armorScale;
                case StatType.MovementSpeed:
                    return Mathf.Max(1f, playerValue * _moveSpeedScale);
                case StatType.AttackSpeed:
                    return Mathf.Max(0.1f, playerValue * _attackSpeedScale);
                case StatType.CriticalChance:
                case StatType.ArmorPenetration:
                case StatType.LifeSteal:
                    return Mathf.Clamp01(playerValue);
                case StatType.CriticalDamage:
                    return Mathf.Max(1f, playerValue);
                case StatType.HealthRegeneration:
                    // Give allies at least baseline regeneration so they sustain alongside the player
                    return Mathf.Max(1.5f, playerValue);
                default:
                    return playerValue;
            }
        }
    }
}
