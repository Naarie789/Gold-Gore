using System;
using System.Collections.Generic;

namespace GoldAndGore.Stats
{
    /// <summary>
    /// Contract for querying and modifying an entity's runtime attributes.
    /// </summary>
    public interface IStatProvider
    {
        /// <summary>
        /// Event raised when a stat's effective value changes: (statType, previousValue, newValue).
        /// </summary>
        event Action<StatType, float, float> StatChanged;

        float GetBaseValue(StatType stat);
        float GetValue(StatType stat);
        float GetMinValue(StatType stat);
        float GetMaxValue(StatType stat);

        bool IsAtMinCap(StatType stat);
        bool IsAtMaxCap(StatType stat);

        IReadOnlyList<StatModifier> GetModifiers(StatType stat);
        Guid AddModifier(StatModifier modifier);
        bool RemoveModifier(Guid modifierId);
        int RemoveModifiersFromSource(object source);
        void ClearModifiers();
        void Tick(float deltaTime);
    }
}
