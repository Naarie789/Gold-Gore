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
    /// pocket weights (18 Red / 18 Black / 1 Green), win stat multipliers (100% on Red/Black, 500% large boost on Green),
    /// loss rules (10% chance of losing stats; 90% chance of gaining 25% of the random stat),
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

        [Header("Winning Stat Multipliers (1.0 = 100% of Rolled Stat)")]
        [SerializeField]
        [Min(0.1f)]
        private float _redMultiplier = 1f;

        [SerializeField]
        [Min(0.1f)]
        private float _blackMultiplier = 1f;

        [Tooltip("Large stat boost multiplier when winning on Green (e.g. 5.0 = 500% of the rolled stat).")]
        [SerializeField]
        [Min(1f)]
        private float _greenMultiplier = 5f;

        [Header("Losing Outcome Rules")]
        [Tooltip("Probability [0..1] of losing stats when a roulette bet misses (default 0.10 = 10% chance).")]
        [SerializeField]
        [Range(0f, 1f)]
        private float _statLossChanceOnLose = 0.10f;

        [Tooltip("Fraction of the random stat added when a roulette bet misses but avoids the 10% stat-loss roll (default 0.25 = +25% stat added).")]
        [SerializeField]
        [Range(0f, 1f)]
        private float _consolationGainFractionOnLose = 0.25f;

        [Tooltip("Multiplier applied to the negative stat penalty when the 10% stat-loss triggers on a missed bet (default 1.0 = -100% of rolled stat).")]
        [SerializeField]
        [Min(0.05f)]
        private float _statLossPenaltyMultiplier = 1.0f;

        [Header("Gold Cost Progression (Polynomial — Keeps 3–5 Rolls/Wave Through Wave 100)")]
        [SerializeField]
        [Min(1)]
        private int _startingGambleCost = 10;

        [Tooltip("Linear gold cost added per completed gamble: cost(n) = round(start + linear*n + quad*n^2).")]
        [SerializeField]
        [Min(0.5f)]
        private float _linearCostPerGamble = 3.5f;

        [Tooltip("Gentle quadratic gold cost factor per completed gamble squared.")]
        [SerializeField]
        [Min(0f)]
        private float _quadraticCostPerGamble = 0.035f;

        [Header("Late-Wave Stat Gain Scaling")]
        [Tooltip("Bonus multiplier added to gamble stat rolls per wave above Wave 1 (e.g. 0.03 = +3% per wave).")]
        [SerializeField]
        [Range(0f, 0.25f)]
        private float _statGainWaveBonusPerWave = 0.03f;

        [Header("Access Rules")]
        [Tooltip("When true, gambling is only allowed during RunState.Intermission (intermission menu between waves).")]
        [SerializeField]
        private bool _requireIntermissionState = true;

        [Header("Per-Stat Base Roll Ranges (100% Win Basis)")]
        [SerializeField]
        private List<StatGambleRollRange> _statRollRanges = CreateDefaultStatRollRanges();

        public int RedPocketWeight => Mathf.Max(1, _redPocketWeight);
        public int BlackPocketWeight => Mathf.Max(1, _blackPocketWeight);
        public int GreenPocketWeight => Mathf.Max(1, _greenPocketWeight);
        public int TotalPocketWeight => RedPocketWeight + BlackPocketWeight + GreenPocketWeight;

        public float RedMultiplier => Mathf.Max(0.1f, _redMultiplier);
        public float BlackMultiplier => Mathf.Max(0.1f, _blackMultiplier);
        public float GreenMultiplier => Mathf.Max(1f, _greenMultiplier);

        public float StatLossChanceOnLose => Mathf.Clamp01(_statLossChanceOnLose);
        public float ConsolationGainFractionOnLose => Mathf.Clamp01(_consolationGainFractionOnLose);
        public float StatLossPenaltyMultiplier => Mathf.Max(0.05f, _statLossPenaltyMultiplier);

        public int StartingGambleCost => Mathf.Max(1, _startingGambleCost);
        public float LinearCostPerGamble => Mathf.Max(0.5f, _linearCostPerGamble);
        public float QuadraticCostPerGamble => Mathf.Max(0f, _quadraticCostPerGamble);
        public float StatGainWaveBonusPerWave => Mathf.Max(0f, _statGainWaveBonusPerWave);
        public bool RequireIntermissionState => _requireIntermissionState;
        public IReadOnlyList<StatGambleRollRange> StatRollRanges => _statRollRanges;

        public float GetWaveStatGainMultiplier(int waveNumber)
        {
            int safeWave = Mathf.Max(1, waveNumber);
            return 1f + ((safeWave - 1) * StatGainWaveBonusPerWave);
        }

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
                double raw = StartingGambleCost
                             + ((double)LinearCostPerGamble * i)
                             + ((double)QuadraticCostPerGamble * i * i);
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
                    return new StatGambleRollRange(StatType.Health, StatModifierOperation.Flat, 4f, 9f);
                case StatType.Armor:
                    return new StatGambleRollRange(StatType.Armor, StatModifierOperation.Flat, 1.176f, 2.94f);
                case StatType.Damage:
                    return new StatGambleRollRange(StatType.Damage, StatModifierOperation.Flat, 1.176f, 2.744f);
                case StatType.ArmorPenetration:
                    return new StatGambleRollRange(StatType.ArmorPenetration, StatModifierOperation.Flat, 0.01176f, 0.02744f);
                case StatType.AttackSpeed:
                    return new StatGambleRollRange(StatType.AttackSpeed, StatModifierOperation.Flat, 0.0294f, 0.07056f);
                case StatType.CriticalChance:
                    return new StatGambleRollRange(StatType.CriticalChance, StatModifierOperation.Flat, 0.01176f, 0.02744f);
                case StatType.CriticalDamage:
                    return new StatGambleRollRange(StatType.CriticalDamage, StatModifierOperation.Flat, 0.04704f, 0.10584f);
                case StatType.MovementSpeed:
                    return new StatGambleRollRange(StatType.MovementSpeed, StatModifierOperation.Flat, 0.1372f, 0.3136f);
                case StatType.LifeSteal:
                    return new StatGambleRollRange(StatType.LifeSteal, StatModifierOperation.Flat, 0.00784f, 0.0196f);
                case StatType.HealthRegeneration:
                    return new StatGambleRollRange(StatType.HealthRegeneration, StatModifierOperation.Flat, 0.294f, 0.9408f);
                case StatType.GoldMultiplier:
                    return new StatGambleRollRange(StatType.GoldMultiplier, StatModifierOperation.Flat, 0.098f, 0.1372f);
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
