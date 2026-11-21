using System;
using System.Collections.Generic;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Gambling
{
    /// <summary>
    /// Configurable per-stat roll range and modifier operation for roulette outcomes.
    /// </summary>
    [Serializable]
    public struct StatGambleRollRange
    {
        public StatType Stat;
        public StatModifierOperation Operation;
        [Min(0.0001f)]
        public float MinRollAmount;
        [Min(0.0001f)]
        public float MaxRollAmount;

        public StatGambleRollRange(
            StatType stat,
            StatModifierOperation operation,
            float minRollAmount,
            float maxRollAmount)
        {
            Stat = stat;
            Operation = operation;
            MinRollAmount = Mathf.Max(0.0001f, minRollAmount);
            MaxRollAmount = Mathf.Max(MinRollAmount, maxRollAmount);
        }
    }

    /// <summary>
    /// ScriptableObject holding designer-tunable parameters for the European Roulette gambling system:
    /// pocket weights (18 Red / 18 Black / 1 Green), colour multipliers (x2 / x2 / x37),
    /// escalating cost progression, and per-stat random roll ranges.
    /// </summary>
    [CreateAssetMenu(fileName = "GamblingConfig", menuName = "GoldAndGore/Gambling/Gambling Config")]
    public sealed class GamblingConfig : ScriptableObject
    {
        [Header("European Roulette Pocket Weights")]
        [SerializeField]
        [Min(1)]
        private int _redPocketWeight = 18;

        [SerializeField]
        [Min(1)]
        private int _blackPocketWeight = 18;

        [SerializeField]
        [Min(1)]
        private int _greenPocketWeight = 1;

        [Header("Colour Stat Multipliers")]
        [SerializeField]
        [Min(1f)]
        private float _redMultiplier = 2f;

        [SerializeField]
        [Min(1f)]
        private float _blackMultiplier = 2f;

        [SerializeField]
        [Min(1f)]
        private float _greenMultiplier = 37f;

        [Header("Escalating Gold Cost Progression")]
        [SerializeField]
        [Min(1)]
        private int _startingGambleCost = 25;

        [Tooltip("Exponential growth factor per gamble: cost(n) = round(startCost * growthRate^(n - 1)), strictly increasing each gamble.")]
        [SerializeField]
        [Min(1.01f)]
        private float _costGrowthRate = 1.35f;

        [Header("Access Rules")]
        [Tooltip("When true, gambling is only allowed during RunState.Intermission (intermission menu between waves).")]
        [SerializeField]
        private bool _requireIntermissionState = true;

        [Header("Per-Stat Base Roll Ranges (Before Colour Multiplier/Divisor)")]
        [SerializeField]
        private List<StatGambleRollRange> _statRollRanges = CreateDefaultStatRollRanges();

        public int RedPocketWeight => Mathf.Max(1, _redPocketWeight);
        public int BlackPocketWeight => Mathf.Max(1, _blackPocketWeight);
        public int GreenPocketWeight => Mathf.Max(1, _greenPocketWeight);
        public int TotalPocketWeight => RedPocketWeight + BlackPocketWeight + GreenPocketWeight;

        public float RedMultiplier => Mathf.Max(1f, _redMultiplier);
        public float BlackMultiplier => Mathf.Max(1f, _blackMultiplier);
        public float GreenMultiplier => Mathf.Max(1f, _greenMultiplier);

        public int StartingGambleCost => Mathf.Max(1, _startingGambleCost);
        public float CostGrowthRate => Mathf.Max(1.01f, _costGrowthRate);
        public bool RequireIntermissionState => _requireIntermissionState;
        public IReadOnlyList<StatGambleRollRange> StatRollRanges => _statRollRanges;

        public float GetColourMultiplier(RouletteColour colour)
        {
            switch (colour)
            {
                case RouletteColour.Red:
                    return RedMultiplier;
                case RouletteColour.Black:
                    return BlackMultiplier;
                case RouletteColour.Green:
                    return GreenMultiplier;
                default:
                    throw new ArgumentOutOfRangeException(nameof(colour), colour, "Unknown RouletteColour.");
            }
        }

        /// <summary>
        /// Calculates the gold cost for the next gamble given how many valid gambles have already occurred in the run.
        /// Guarantees that cost(n + 1) &gt; cost(n) and guards against integer overflow.
        /// </summary>
        public int CalculateGambleCost(int completedGamblesCount)
        {
            int safeCount = Mathf.Max(0, completedGamblesCount);
            int currentCost = StartingGambleCost;

            for (int i = 1; i <= safeCount; i++)
            {
                double raw = StartingGambleCost * Math.Pow(CostGrowthRate, i);
                long rounded = (long)Math.Round(raw, MidpointRounding.AwayFromZero);
                long strictlyHigher = Math.Max((long)currentCost + 1L, rounded);
                if (strictlyHigher >= int.MaxValue)
                {
                    return int.MaxValue;
                }

                currentCost = (int)strictlyHigher;
            }

            return currentCost;
        }

        public StatGambleRollRange GetRollRange(StatType stat)
        {
            if (_statRollRanges != null)
            {
                for (int i = 0; i < _statRollRanges.Count; i++)
                {
                    if (_statRollRanges[i].Stat == stat)
                    {
                        return _statRollRanges[i];
                    }
                }
            }

            return GetDefaultRollRange(stat);
        }

        public static GamblingConfig CreateRuntimeDefault(bool requireIntermissionState = true)
        {
            var config = CreateInstance<GamblingConfig>();
            config._requireIntermissionState = requireIntermissionState;
            config._statRollRanges = CreateDefaultStatRollRanges();
            return config;
        }

        public static StatGambleRollRange GetDefaultRollRange(StatType stat)
        {
            switch (stat)
            {
                case StatType.Health:
                    return new StatGambleRollRange(StatType.Health, StatModifierOperation.Flat, 8f, 20f);
                case StatType.Armor:
                    return new StatGambleRollRange(StatType.Armor, StatModifierOperation.Flat, 2f, 6f);
                case StatType.Damage:
                    return new StatGambleRollRange(StatType.Damage, StatModifierOperation.Flat, 2f, 5f);
                case StatType.ArmorPenetration:
                    return new StatGambleRollRange(StatType.ArmorPenetration, StatModifierOperation.Flat, 0.02f, 0.05f);
                case StatType.AttackSpeed:
                    return new StatGambleRollRange(StatType.AttackSpeed, StatModifierOperation.Flat, 0.05f, 0.12f);
                case StatType.CriticalChance:
                    return new StatGambleRollRange(StatType.CriticalChance, StatModifierOperation.Flat, 0.02f, 0.05f);
                case StatType.CriticalDamage:
                    return new StatGambleRollRange(StatType.CriticalDamage, StatModifierOperation.Flat, 0.08f, 0.20f);
                case StatType.MovementSpeed:
                    return new StatGambleRollRange(StatType.MovementSpeed, StatModifierOperation.Flat, 0.25f, 0.60f);
                case StatType.LifeSteal:
                    return new StatGambleRollRange(StatType.LifeSteal, StatModifierOperation.Flat, 0.015f, 0.04f);
                case StatType.HealthRegeneration:
                    return new StatGambleRollRange(StatType.HealthRegeneration, StatModifierOperation.Flat, 0.5f, 2.0f);
                default:
                    throw new ArgumentOutOfRangeException(nameof(stat), stat, "Unknown StatType.");
            }
        }

        public static List<StatGambleRollRange> CreateDefaultStatRollRanges()
        {
            var stats = (StatType[])Enum.GetValues(typeof(StatType));
            var list = new List<StatGambleRollRange>(stats.Length);
            for (int i = 0; i < stats.Length; i++)
            {
                list.Add(GetDefaultRollRange(stats[i]));
            }

            return list;
        }
    }
}
