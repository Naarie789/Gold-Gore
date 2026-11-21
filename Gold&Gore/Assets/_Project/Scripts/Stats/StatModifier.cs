using System;

namespace GoldAndGore.Stats
{
    /// <summary>
    /// How a <see cref="StatModifier"/> contributes to the effective stat calculation.
    /// Evaluation order:
    /// 1. BaseValue + sum(Flat)
    /// 2. Result * (1 + sum(AdditivePercent))
    /// 3. Result * product(Multiplicative)
    /// 4. Clamp to configured [Min, Max] bounds.
    /// </summary>
    public enum StatModifierOperation
    {
        /// <summary>
        /// Adds a flat value directly to the base stat (e.g., +15 Health or -5 Armor).
        /// </summary>
        Flat = 0,

        /// <summary>
        /// Fractional percentage added into a shared sum before multiplying (e.g., 0.20f = +20%, -0.10f = -10%).
        /// </summary>
        AdditivePercent = 1,

        /// <summary>
        /// Direct multiplier applied sequentially after flat and additive-percent terms (e.g., 1.25f = x1.25).
        /// </summary>
        Multiplicative = 2
    }

    /// <summary>
    /// Defines how modifiers from the same non-null source interact when added.
    /// </summary>
    public enum StatStackingPolicy
    {
        /// <summary>
        /// Always adds as a new independent modifier instance.
        /// </summary>
        Stack = 0,

        /// <summary>
        /// Replaces any existing modifier for the same stat and operation from the same source.
        /// </summary>
        ReplaceSource = 1,

        /// <summary>
        /// Keeps the existing modifier's value from the same source (or updates it if stronger) and resets its duration.
        /// </summary>
        RefreshDuration = 2
    }

    /// <summary>
    /// Runtime stat modifier instance. Stored in runtime collections, never in shared ScriptableObjects.
    /// </summary>
    [Serializable]
    public sealed class StatModifier
    {
        public Guid Id { get; }
        public StatType Stat { get; }
        public StatModifierOperation Operation { get; }
        public float Value { get; private set; }
        public object Source { get; }
        public StatStackingPolicy StackingPolicy { get; }
        public bool IsTemporary { get; }
        public float InitialDuration { get; }
        public float RemainingDuration { get; private set; }
        public bool IsExpired => IsTemporary && RemainingDuration <= 0f;

        public StatModifier(
            StatType stat,
            StatModifierOperation operation,
            float value,
            object source = null,
            float? durationSeconds = null,
            StatStackingPolicy stackingPolicy = StatStackingPolicy.Stack)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), "StatModifier value cannot be NaN or Infinity.");
            }

            Id = Guid.NewGuid();
            Stat = stat;
            Operation = operation;
            Value = value;
            Source = source;
            StackingPolicy = stackingPolicy;

            if (durationSeconds.HasValue)
            {
                float sanitizedDuration = Math.Max(0f, durationSeconds.Value);
                IsTemporary = true;
                InitialDuration = sanitizedDuration;
                RemainingDuration = sanitizedDuration;
            }
            else
            {
                IsTemporary = false;
                InitialDuration = 0f;
                RemainingDuration = 0f;
            }
        }

        internal void Refresh(float newValue, float? newDurationSeconds)
        {
            if (!float.IsNaN(newValue) && !float.IsInfinity(newValue))
            {
                Value = newValue;
            }

            if (IsTemporary)
            {
                RemainingDuration = newDurationSeconds.HasValue
                    ? Math.Max(0f, newDurationSeconds.Value)
                    : InitialDuration;
            }
        }

        internal bool Tick(float deltaTime)
        {
            if (!IsTemporary || deltaTime <= 0f)
            {
                return false;
            }

            RemainingDuration = Math.Max(0f, RemainingDuration - deltaTime);
            return RemainingDuration <= 0f;
        }
    }
}
