using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoldAndGore.Stats
{
    /// <summary>
    /// Mutable runtime stat container for a player or enemy instance.
    /// Copies base definitions at construction time so shared <see cref="EntityStatsDefinition"/> assets are never mutated.
    ///
    /// Modifier evaluation order for each <see cref="StatType"/>:
    /// 1. Start from BaseValue.
    /// 2. Add the sum of all active <see cref="StatModifierOperation.Flat"/> modifiers.
    /// 3. Multiply by (1 + sum of all active <see cref="StatModifierOperation.AdditivePercent"/> modifiers).
    /// 4. Multiply sequentially by each active <see cref="StatModifierOperation.Multiplicative"/> modifier.
    /// 5. Sanitize NaN/Infinity and clamp to [EffectiveMinValue, MaxValue], where EffectiveMinValue is
    ///    BaseValue if AllowModifiersBelowBaseValue is false, or MinValue if AllowModifiersBelowBaseValue is true.
    /// </summary>
    public sealed class RuntimeStatBlock : IStatProvider
    {
        private const float CapEpsilon = 0.0001f;

        private readonly Dictionary<StatType, StatDefinitionEntry> _definitions;
        private readonly Dictionary<StatType, List<StatModifier>> _modifiers;
        private readonly Dictionary<StatType, float> _cachedValues;
        private readonly bool _allowModifiersBelowBaseValue;

        public event Action<StatType, float, float> StatChanged;

        public bool AllowModifiersBelowBaseValue => _allowModifiersBelowBaseValue;

        public RuntimeStatBlock(EntityStatsDefinition definition = null)
        {
            _allowModifiersBelowBaseValue = definition == null || definition.AllowModifiersBelowBaseValue;

            var statTypes = (StatType[])Enum.GetValues(typeof(StatType));
            _definitions = new Dictionary<StatType, StatDefinitionEntry>(statTypes.Length);
            _modifiers = new Dictionary<StatType, List<StatModifier>>(statTypes.Length);
            _cachedValues = new Dictionary<StatType, float>(statTypes.Length);

            for (int i = 0; i < statTypes.Length; i++)
            {
                StatType stat = statTypes[i];
                StatDefinitionEntry entry = definition != null
                    ? definition.GetEntry(stat)
                    : EntityStatsDefinition.GetDefaultEntry(stat);

                entry = SanitizeEntry(entry);
                _definitions[stat] = entry;
                _modifiers[stat] = new List<StatModifier>();
                _cachedValues[stat] = entry.BaseValue;
            }
        }

        public RuntimeStatBlock(IEnumerable<StatDefinitionEntry> entries, bool allowModifiersBelowBaseValue = true)
        {
            _allowModifiersBelowBaseValue = allowModifiersBelowBaseValue;

            var statTypes = (StatType[])Enum.GetValues(typeof(StatType));
            _definitions = new Dictionary<StatType, StatDefinitionEntry>(statTypes.Length);
            _modifiers = new Dictionary<StatType, List<StatModifier>>(statTypes.Length);
            _cachedValues = new Dictionary<StatType, float>(statTypes.Length);

            for (int i = 0; i < statTypes.Length; i++)
            {
                StatType stat = statTypes[i];
                StatDefinitionEntry entry = EntityStatsDefinition.GetDefaultEntry(stat);
                _definitions[stat] = entry;
                _modifiers[stat] = new List<StatModifier>();
                _cachedValues[stat] = entry.BaseValue;
            }

            if (entries != null)
            {
                foreach (StatDefinitionEntry raw in entries)
                {
                    StatDefinitionEntry entry = SanitizeEntry(raw);
                    _definitions[entry.Stat] = entry;
                    _cachedValues[entry.Stat] = entry.BaseValue;
                }
            }
        }

        public float GetBaseValue(StatType stat)
        {
            return _definitions[stat].BaseValue;
        }

        public float GetValue(StatType stat)
        {
            return _cachedValues[stat];
        }

        public float GetMinValue(StatType stat)
        {
            StatDefinitionEntry entry = _definitions[stat];
            return _allowModifiersBelowBaseValue
                ? entry.MinValue
                : Mathf.Max(entry.MinValue, entry.BaseValue);
        }

        public float GetMaxValue(StatType stat)
        {
            return _definitions[stat].MaxValue;
        }

        public bool IsAtMinCap(StatType stat)
        {
            return GetValue(stat) <= GetMinValue(stat) + CapEpsilon;
        }

        public bool IsAtMaxCap(StatType stat)
        {
            return GetValue(stat) >= GetMaxValue(stat) - CapEpsilon;
        }

        public IReadOnlyList<StatModifier> GetModifiers(StatType stat)
        {
            return _modifiers[stat];
        }

        /// <summary>
        /// Sets a new runtime base value for <paramref name="stat"/> (e.g., when initializing wave-scaled enemy stats)
        /// and recalculates the effective value.
        /// </summary>
        public void SetBaseValue(StatType stat, float newBaseValue)
        {
            if (float.IsNaN(newBaseValue) || float.IsInfinity(newBaseValue))
            {
                return;
            }

            StatDefinitionEntry entry = _definitions[stat];
            entry.BaseValue = Mathf.Clamp(newBaseValue, entry.MinValue, entry.MaxValue);
            _definitions[stat] = entry;
            RecalculateStat(stat);
        }

        public Guid AddModifier(StatModifier modifier)
        {
            if (modifier == null)
            {
                throw new ArgumentNullException(nameof(modifier));
            }

            if (modifier.IsTemporary && modifier.RemainingDuration <= 0f)
            {
                return Guid.Empty;
            }

            List<StatModifier> list = _modifiers[modifier.Stat];

            if (modifier.Source != null && modifier.StackingPolicy != StatStackingPolicy.Stack)
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    StatModifier existing = list[i];
                    if (!Equals(existing.Source, modifier.Source) || existing.Operation != modifier.Operation)
                    {
                        continue;
                    }

                    if (modifier.StackingPolicy == StatStackingPolicy.ReplaceSource)
                    {
                        list.RemoveAt(i);
                    }
                    else if (modifier.StackingPolicy == StatStackingPolicy.RefreshDuration)
                    {
                        float? duration = modifier.IsTemporary ? modifier.RemainingDuration : (float?)null;
                        existing.Refresh(modifier.Value, duration);
                        RecalculateStat(modifier.Stat);
                        return existing.Id;
                    }
                }
            }

            list.Add(modifier);
            RecalculateStat(modifier.Stat);
            return modifier.Id;
        }

        public bool RemoveModifier(Guid modifierId)
        {
            if (modifierId == Guid.Empty)
            {
                return false;
            }

            foreach (KeyValuePair<StatType, List<StatModifier>> pair in _modifiers)
            {
                List<StatModifier> list = pair.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Id == modifierId)
                    {
                        list.RemoveAt(i);
                        RecalculateStat(pair.Key);
                        return true;
                    }
                }
            }

            return false;
        }

        public int RemoveModifiersFromSource(object source)
        {
            if (source == null)
            {
                return 0;
            }

            int removedCount = 0;
            foreach (KeyValuePair<StatType, List<StatModifier>> pair in _modifiers)
            {
                List<StatModifier> list = pair.Value;
                bool changed = false;

                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (Equals(list[i].Source, source))
                    {
                        list.RemoveAt(i);
                        removedCount++;
                        changed = true;
                    }
                }

                if (changed)
                {
                    RecalculateStat(pair.Key);
                }
            }

            return removedCount;
        }

        public void ClearModifiers()
        {
            foreach (KeyValuePair<StatType, List<StatModifier>> pair in _modifiers)
            {
                if (pair.Value.Count > 0)
                {
                    pair.Value.Clear();
                    RecalculateStat(pair.Key);
                }
            }
        }

        public List<StatModifier> ExportPermanentModifiers()
        {
            var exported = new List<StatModifier>();
            foreach (KeyValuePair<StatType, List<StatModifier>> pair in _modifiers)
            {
                List<StatModifier> list = pair.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    StatModifier mod = list[i];
                    if (mod != null && !mod.IsTemporary && !mod.IsExpired)
                    {
                        exported.Add(mod);
                    }
                }
            }

            return exported;
        }

        public void RestorePermanentModifiers(IReadOnlyList<StatModifier> modifiers)
        {
            ClearModifiers();
            if (modifiers == null)
            {
                return;
            }

            for (int i = 0; i < modifiers.Count; i++)
            {
                StatModifier mod = modifiers[i];
                if (mod != null && !mod.IsTemporary)
                {
                    AddModifier(mod);
                }
            }
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            foreach (KeyValuePair<StatType, List<StatModifier>> pair in _modifiers)
            {
                List<StatModifier> list = pair.Value;
                bool expiredAny = false;

                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (list[i].Tick(deltaTime))
                    {
                        list.RemoveAt(i);
                        expiredAny = true;
                    }
                }

                if (expiredAny)
                {
                    RecalculateStat(pair.Key);
                }
            }
        }

        private void RecalculateStat(StatType stat)
        {
            StatDefinitionEntry entry = _definitions[stat];
            List<StatModifier> list = _modifiers[stat];

            double flatSum = 0.0;
            double additivePercentSum = 0.0;
            double multiplicativeProduct = 1.0;

            for (int i = 0; i < list.Count; i++)
            {
                StatModifier mod = list[i];
                if (mod.IsExpired || float.IsNaN(mod.Value) || float.IsInfinity(mod.Value))
                {
                    continue;
                }

                switch (mod.Operation)
                {
                    case StatModifierOperation.Flat:
                        flatSum += mod.Value;
                        break;
                    case StatModifierOperation.AdditivePercent:
                        additivePercentSum += mod.Value;
                        break;
                    case StatModifierOperation.Multiplicative:
                        multiplicativeProduct *= mod.Value;
                        break;
                }
            }

            double afterFlat = entry.BaseValue + flatSum;
            double afterAddPercent = afterFlat * (1.0 + additivePercentSum);
            double rawResult = afterAddPercent * multiplicativeProduct;

            float candidate = (double.IsNaN(rawResult) || double.IsInfinity(rawResult))
                ? entry.BaseValue
                : (float)rawResult;

            float minAllowed = GetMinValue(stat);
            float maxAllowed = entry.MaxValue;
            float clamped = Mathf.Clamp(candidate, minAllowed, maxAllowed);

            float previous = _cachedValues[stat];
            _cachedValues[stat] = clamped;

            if (!Mathf.Approximately(previous, clamped))
            {
                StatChanged?.Invoke(stat, previous, clamped);
            }
        }

        private static StatDefinitionEntry SanitizeEntry(StatDefinitionEntry entry)
        {
            if (float.IsNaN(entry.MinValue) || float.IsInfinity(entry.MinValue))
            {
                entry.MinValue = 0f;
            }

            if (float.IsNaN(entry.MaxValue) || float.IsInfinity(entry.MaxValue) || entry.MaxValue < entry.MinValue)
            {
                entry.MaxValue = Mathf.Max(entry.MinValue, 100000f);
            }

            if (float.IsNaN(entry.BaseValue) || float.IsInfinity(entry.BaseValue))
            {
                entry.BaseValue = entry.MinValue;
            }

            entry.BaseValue = Mathf.Clamp(entry.BaseValue, entry.MinValue, entry.MaxValue);
            return entry;
        }
    }
}
