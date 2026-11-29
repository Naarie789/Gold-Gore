using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoldAndGore.Stats
{
    /// <summary>
    /// Designer-configurable base value and clamping bounds for a single <see cref="StatType"/>.
    /// </summary>
    [Serializable]
    public struct StatDefinitionEntry
    {
        public StatType Stat;
        public float BaseValue;
        public float MinValue;
        public float MaxValue;

        public StatDefinitionEntry(StatType stat, float baseValue, float minValue, float maxValue)
        {
            Stat = stat;
            BaseValue = baseValue;
            MinValue = minValue;
            MaxValue = maxValue;
        }
    }

    /// <summary>
    /// Read-only ScriptableObject configuration for an entity's 10 attributes.
    /// Runtime state and modifiers must be created in a <see cref="RuntimeStatBlock"/> so this asset is never mutated during play.
    /// </summary>
    [CreateAssetMenu(fileName = "EntityStatsDefinition", menuName = "GoldAndGore/Stats/Entity Stats Definition")]
    public sealed class EntityStatsDefinition : ScriptableObject
    {
        [Tooltip("Whether negative modifiers (e.g., roulette losses) can reduce effective stats below their starting BaseValue down to MinValue.")]
        [SerializeField]
        private bool _allowModifiersBelowBaseValue = true;

        [SerializeField]
        private List<StatDefinitionEntry> _stats = CreateDefaultEntries();

        public bool AllowModifiersBelowBaseValue => _allowModifiersBelowBaseValue;
        public IReadOnlyList<StatDefinitionEntry> Entries => _stats;

        public StatDefinitionEntry GetEntry(StatType stat)
        {
            if (_stats != null)
            {
                for (int i = 0; i < _stats.Count; i++)
                {
                    if (_stats[i].Stat == stat)
                    {
                        return _stats[i];
                    }
                }
            }

            return GetDefaultEntry(stat);
        }

        /// <summary>
        /// Creates an in-memory <see cref="EntityStatsDefinition"/> populated with sensible default values.
        /// </summary>
        public static EntityStatsDefinition CreateRuntimeDefault(bool allowBelowBase = true)
        {
            var definition = CreateInstance<EntityStatsDefinition>();
            definition._allowModifiersBelowBaseValue = allowBelowBase;
            definition._stats = CreateDefaultEntries();
            return definition;
        }

        /// <summary>
        /// Default stat specification for Gold and Gore's 10 attributes.
        /// Fractional stats (CriticalChance, ArmorPenetration, LifeSteal) use 0..1 (where 1.0 = 100%).
        /// CriticalDamage uses a multiplier basis (where 1.5 = 150% damage on critical hit).
        /// </summary>
        public static StatDefinitionEntry GetDefaultEntry(StatType stat)
        {
            switch (stat)
            {
                case StatType.Health:
                    return new StatDefinitionEntry(StatType.Health, baseValue: 100f, minValue: 1f, maxValue: 100000f);
                case StatType.Armor:
                    return new StatDefinitionEntry(StatType.Armor, baseValue: 10f, minValue: -100f, maxValue: 10000f);
                case StatType.Damage:
                    return new StatDefinitionEntry(StatType.Damage, baseValue: 15f, minValue: 1f, maxValue: 100000f);
                case StatType.ArmorPenetration:
                    return new StatDefinitionEntry(StatType.ArmorPenetration, baseValue: 0f, minValue: 0f, maxValue: 1f);
                case StatType.AttackSpeed:
                    return new StatDefinitionEntry(StatType.AttackSpeed, baseValue: 1f, minValue: 0.1f, maxValue: 10f);
                case StatType.CriticalChance:
                    return new StatDefinitionEntry(StatType.CriticalChance, baseValue: 0.05f, minValue: 0f, maxValue: 1f);
                case StatType.CriticalDamage:
                    return new StatDefinitionEntry(StatType.CriticalDamage, baseValue: 1.5f, minValue: 1f, maxValue: 20f);
                case StatType.MovementSpeed:
                    return new StatDefinitionEntry(StatType.MovementSpeed, baseValue: 6f, minValue: 1f, maxValue: 25f);
                case StatType.LifeSteal:
                    return new StatDefinitionEntry(StatType.LifeSteal, baseValue: 0f, minValue: 0f, maxValue: 1f);
                case StatType.HealthRegeneration:
                    return new StatDefinitionEntry(StatType.HealthRegeneration, baseValue: 1.5f, minValue: 0f, maxValue: 5000f);
                case StatType.GoldMultiplier:
                    return new StatDefinitionEntry(StatType.GoldMultiplier, baseValue: 1.10f, minValue: 0.1f, maxValue: 100f);
                default:
                    throw new ArgumentOutOfRangeException(nameof(stat), stat, "Unknown StatType.");
            }
        }

        public static List<StatDefinitionEntry> CreateDefaultEntries()
        {
            var values = (StatType[])Enum.GetValues(typeof(StatType));
            var list = new List<StatDefinitionEntry>(values.Length);
            for (int i = 0; i < values.Length; i++)
            {
                list.Add(GetDefaultEntry(values[i]));
            }

            return list;
        }

        private void OnValidate()
        {
            if (_stats == null)
            {
                _stats = CreateDefaultEntries();
                return;
            }

            var values = (StatType[])Enum.GetValues(typeof(StatType));
            var seen = new HashSet<StatType>();

            for (int i = 0; i < _stats.Count; i++)
            {
                StatDefinitionEntry entry = _stats[i];
                if (entry.MaxValue < entry.MinValue)
                {
                    entry.MaxValue = entry.MinValue;
                }

                entry.BaseValue = Mathf.Clamp(entry.BaseValue, entry.MinValue, entry.MaxValue);
                _stats[i] = entry;
                seen.Add(entry.Stat);
            }

            for (int i = 0; i < values.Length; i++)
            {
                if (!seen.Contains(values[i]))
                {
                    _stats.Add(GetDefaultEntry(values[i]));
                }
            }
        }
    }
}
