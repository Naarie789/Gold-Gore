using System;
using UnityEngine;

namespace GoldAndGore.Combat
{
    /// <summary>
    /// Runtime instance of a weapon in the player's inventory.
    /// Carries a drop <see cref="Level"/> (equal to the wave it dropped on) that scales combat stats
    /// without mutating the shared <see cref="WeaponDefinition"/> ScriptableObject asset.
    /// </summary>
    public sealed class WeaponInstance
    {
        public const float BaseDamageScalePerLevel = 0.04f;
        public const float DamageMultiplierBonusPerLevel = 0.005f;
        public const float CritChanceBonusPerLevel = 0.0014f;
        public const float CritDamageBonusPerLevel = 0.01f;
        public const float KnockbackScalePerLevel = 0.014f;

        public Guid InstanceId { get; }
        public WeaponDefinition Definition { get; }
        public int Level { get; }
        public int AcquiredWave { get; }

        public string DisplayName => Definition != null ? Definition.DisplayName : "Weapon";
        public WeaponRarity Rarity => Definition != null ? Definition.Rarity : WeaponRarity.Common;

        public float ScaledBonusBaseDamage
        {
            get
            {
                if (Definition == null) return 0f;
                int levelsAboveOne = Mathf.Max(0, Level - 1);
                return Definition.BonusBaseDamage * (1f + (levelsAboveOne * BaseDamageScalePerLevel));
            }
        }

        public float ScaledDamageMultiplier
        {
            get
            {
                if (Definition == null) return 1f;
                int levelsAboveOne = Mathf.Max(0, Level - 1);
                return Definition.DamageMultiplier + (levelsAboveOne * DamageMultiplierBonusPerLevel);
            }
        }

        public float ScaledBonusCriticalChance
        {
            get
            {
                if (Definition == null) return 0f;
                int levelsAboveOne = Mathf.Max(0, Level - 1);
                return Mathf.Clamp01(Definition.BonusCriticalChance + (levelsAboveOne * CritChanceBonusPerLevel));
            }
        }

        public float ScaledBonusCriticalDamage
        {
            get
            {
                if (Definition == null) return 0f;
                int levelsAboveOne = Mathf.Max(0, Level - 1);
                return Definition.BonusCriticalDamage + (levelsAboveOne * CritDamageBonusPerLevel);
            }
        }

        public float ScaledKnockbackForce
        {
            get
            {
                if (Definition == null) return 0f;
                int levelsAboveOne = Mathf.Max(0, Level - 1);
                return Definition.KnockbackForce * (1f + (levelsAboveOne * KnockbackScalePerLevel));
            }
        }

        public WeaponInstance(WeaponDefinition definition, int level = 1, int acquiredWave = 1)
        {
            InstanceId = Guid.NewGuid();
            Definition = definition != null ? definition : WeaponDefinition.CreateRuntimeDefault();
            Level = Mathf.Max(1, level);
            AcquiredWave = Mathf.Max(1, acquiredWave);
        }

        public WeaponAttackModifier ToAttackModifier()
        {
            return new WeaponAttackModifier(
                bonusBaseDamage: ScaledBonusBaseDamage,
                damageMultiplier: ScaledDamageMultiplier,
                bonusCriticalChance: ScaledBonusCriticalChance,
                bonusCriticalDamage: ScaledBonusCriticalDamage);
        }

        /// <summary>
        /// Computes the sell gold value based on weapon rarity, weapon level, and the current wave.
        /// </summary>
        public int CalculateSellValue(int currentWave)
        {
            int safeWave = Mathf.Max(1, currentWave);
            float rarityBaseValue;
            switch (Rarity)
            {
                case WeaponRarity.Common:
                    rarityBaseValue = 8f;
                    break;
                case WeaponRarity.Uncommon:
                    rarityBaseValue = 16f;
                    break;
                case WeaponRarity.Rare:
                    rarityBaseValue = 30f;
                    break;
                case WeaponRarity.Epic:
                    rarityBaseValue = 55f;
                    break;
                case WeaponRarity.Legendary:
                    rarityBaseValue = 100f;
                    break;
                default:
                    rarityBaseValue = 8f;
                    break;
            }

            float levelFactor = 1f + ((Level - 1) * 0.12f);
            float waveFactor = 1f + ((safeWave - 1) * 0.04f);
            return Mathf.Max(1, Mathf.RoundToInt(rarityBaseValue * levelFactor * waveFactor));
        }
    }
}
