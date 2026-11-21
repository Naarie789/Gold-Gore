using System;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Enemies
{
    /// <summary>
    /// Immutable scaling multipliers for a specific wave.
    /// </summary>
    public readonly struct EnemyWaveScaleMultipliers
    {
        public readonly int WaveNumber;
        public readonly float HealthMultiplier;
        public readonly float DamageMultiplier;
        public readonly float FlatArmorBonus;
        public readonly float MovementSpeedMultiplier;
        public readonly float AttackSpeedMultiplier;
        public readonly float GoldRewardMultiplier;

        public EnemyWaveScaleMultipliers(
            int waveNumber,
            float healthMultiplier = 1f,
            float damageMultiplier = 1f,
            float flatArmorBonus = 0f,
            float movementSpeedMultiplier = 1f,
            float attackSpeedMultiplier = 1f,
            float goldRewardMultiplier = 1f)
        {
            WaveNumber = Mathf.Max(1, waveNumber);
            HealthMultiplier = Mathf.Max(0.1f, healthMultiplier);
            DamageMultiplier = Mathf.Max(0.1f, damageMultiplier);
            FlatArmorBonus = flatArmorBonus;
            MovementSpeedMultiplier = Mathf.Max(0.1f, movementSpeedMultiplier);
            AttackSpeedMultiplier = Mathf.Max(0.1f, attackSpeedMultiplier);
            GoldRewardMultiplier = Mathf.Max(0.1f, goldRewardMultiplier);
        }

        public static EnemyWaveScaleMultipliers WaveOne => new EnemyWaveScaleMultipliers(1);
    }

    /// <summary>
    /// Builds runtime stat blocks and gold rewards for enemy instances from an <see cref="EnemyDefinition"/>
    /// and wave scaling multipliers without ever mutating the shared <see cref="EnemyDefinition"/> asset.
    /// </summary>
    public static class EnemyRuntimeStatsFactory
    {
        public static RuntimeStatBlock CreateRuntimeStats(
            EnemyDefinition definition,
            EnemyWaveScaleMultipliers scaling)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            var stats = new RuntimeStatBlock();
            stats.SetBaseValue(StatType.Health, Mathf.Max(1f, definition.BaseHealth * scaling.HealthMultiplier));
            stats.SetBaseValue(StatType.Armor, definition.BaseArmor + scaling.FlatArmorBonus);
            stats.SetBaseValue(StatType.Damage, Mathf.Max(1f, definition.BaseDamage * scaling.DamageMultiplier));
            stats.SetBaseValue(StatType.ArmorPenetration, definition.BaseArmorPenetration);
            stats.SetBaseValue(StatType.AttackSpeed, Mathf.Max(0.1f, definition.BaseAttackSpeed * scaling.AttackSpeedMultiplier));
            stats.SetBaseValue(StatType.CriticalChance, definition.BaseCriticalChance);
            stats.SetBaseValue(StatType.CriticalDamage, definition.BaseCriticalDamage);
            stats.SetBaseValue(StatType.MovementSpeed, Mathf.Max(0.5f, definition.BaseMovementSpeed * scaling.MovementSpeedMultiplier));
            stats.SetBaseValue(StatType.LifeSteal, 0f);
            stats.SetBaseValue(StatType.HealthRegeneration, 0f);

            return stats;
        }

        public static int CalculateScaledGoldReward(
            EnemyDefinition definition,
            EnemyWaveScaleMultipliers scaling)
        {
            if (definition == null)
            {
                return 0;
            }

            double scaled = definition.BaseGoldReward * (double)Mathf.Max(0.1f, scaling.GoldRewardMultiplier);
            long rounded = (long)Math.Round(scaled, MidpointRounding.AwayFromZero);
            if (rounded < 1L)
            {
                return 1;
            }

            return rounded > int.MaxValue ? int.MaxValue : (int)rounded;
        }
    }
}
