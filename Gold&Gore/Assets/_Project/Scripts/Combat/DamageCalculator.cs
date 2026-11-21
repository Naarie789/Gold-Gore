using System;
using GoldAndGore.Core;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Combat
{
    /// <summary>
    /// Input parameters for a weapon or ability attack into <see cref="DamageCalculator"/>.
    /// </summary>
    public readonly struct WeaponAttackModifier
    {
        public readonly float BonusBaseDamage;
        public readonly float DamageMultiplier;
        public readonly float BonusCriticalChance;
        public readonly float BonusCriticalDamage;

        public WeaponAttackModifier(
            float bonusBaseDamage = 0f,
            float damageMultiplier = 1f,
            float bonusCriticalChance = 0f,
            float bonusCriticalDamage = 0f)
        {
            BonusBaseDamage = bonusBaseDamage;
            DamageMultiplier = damageMultiplier;
            BonusCriticalChance = bonusCriticalChance;
            BonusCriticalDamage = bonusCriticalDamage;
        }

        public static WeaponAttackModifier Default => new WeaponAttackModifier(0f, 1f, 0f, 0f);
    }

    /// <summary>
    /// Centralized, stateless damage calculator for all melee combat in Gold and Gore.
    ///
    /// Exact formula and evaluation order:
    /// 1. Base Damage = max(0, Attacker.Damage + Weapon.BonusBaseDamage) * max(0, Weapon.DamageMultiplier)
    /// 2. Critical Hit:
    ///    - EffectiveCritChance = clamp01(Attacker.CriticalChance + Weapon.BonusCriticalChance)
    ///    - EffectiveCritDamage = max(1, Attacker.CriticalDamage + Weapon.BonusCriticalDamage)
    ///    - IsCritical = EffectiveCritChance > 0 and Random.NextFloat01() &lt; EffectiveCritChance
    ///    - PreMitigationDamage = IsCritical ? BaseDamage * EffectiveCritDamage : BaseDamage
    /// 3. Armor and Armor Penetration:
    ///    - EffectiveArmorPen = clamp01(Attacker.ArmorPenetration)
    ///    - EffectiveTargetArmor = Target.Armor &gt; 0 ? Target.Armor * (1 - EffectiveArmorPen) : Target.Armor
    ///    - If EffectiveTargetArmor &gt;= 0:
    ///        ArmorMultiplier = ArmorConstant / (ArmorConstant + EffectiveTargetArmor)
    ///      Else:
    ///        ArmorMultiplier = 2 - (ArmorConstant / (ArmorConstant - EffectiveTargetArmor))
    /// 4. Final Post-Mitigation Damage = max(0, PreMitigationDamage * ArmorMultiplier)
    /// 5. Health Application:
    ///    - ActualDamageDealt = Target.ApplyDamage(PostMitigationDamage, attackerSource)
    ///    - KilledTarget = Target was alive before hit and is now dead
    /// 6. Life Steal:
    ///    - BasisDamage = ActualDamageDealt (or PostMitigationDamage when configured)
    ///    - RawHeal = BasisDamage * clamp01(Attacker.LifeSteal)
    ///    - LifeStealHealed = Attacker.Heal(RawHeal, attackerSource) if Attacker is alive
    /// </summary>
    public sealed class DamageCalculator
    {
        public const float DefaultArmorConstant = 100f;

        private readonly IRandomSource _random;
        private readonly float _armorConstant;
        private readonly LifeStealDamageBasis _lifeStealBasis;

        public DamageCalculator(
            IRandomSource random = null,
            float armorConstant = DefaultArmorConstant,
            LifeStealDamageBasis lifeStealBasis = LifeStealDamageBasis.ActualDamageDealt)
        {
            _random = random ?? new SystemRandomSource();
            _armorConstant = armorConstant > 0.01f ? armorConstant : DefaultArmorConstant;
            _lifeStealBasis = lifeStealBasis;
        }

        public DamageResult ComputePreview(
            IStatProvider attackerStats,
            float targetArmor,
            WeaponAttackModifier weaponModifier = default)
        {
            if (attackerStats == null)
            {
                throw new ArgumentNullException(nameof(attackerStats));
            }

            float damageMultiplier = weaponModifier.DamageMultiplier <= 0f ? 1f : weaponModifier.DamageMultiplier;
            float attackerDamage = Mathf.Max(0f, attackerStats.GetValue(StatType.Damage));
            float baseDamage = Mathf.Max(0f, attackerDamage + weaponModifier.BonusBaseDamage) * damageMultiplier;

            float critChance = Mathf.Clamp01(attackerStats.GetValue(StatType.CriticalChance) + weaponModifier.BonusCriticalChance);
            float critDamage = Mathf.Max(1f, attackerStats.GetValue(StatType.CriticalDamage) + weaponModifier.BonusCriticalDamage);

            bool isCritical = critChance > 0f && _random.NextFloat01() < critChance;
            float preMitigation = isCritical ? baseDamage * critDamage : baseDamage;

            float armorPen = Mathf.Clamp01(attackerStats.GetValue(StatType.ArmorPenetration));
            float sanitizedTargetArmor = (float.IsNaN(targetArmor) || float.IsInfinity(targetArmor)) ? 0f : targetArmor;
            float effectiveArmor = sanitizedTargetArmor > 0f
                ? sanitizedTargetArmor * (1f - armorPen)
                : sanitizedTargetArmor;

            float armorMultiplier = CalculateArmorMultiplier(effectiveArmor, _armorConstant);
            float postMitigation = Mathf.Max(0f, preMitigation * armorMultiplier);

            if (float.IsNaN(postMitigation) || float.IsInfinity(postMitigation))
            {
                postMitigation = 0f;
            }

            return new DamageResult(
                preMitigationDamage: preMitigation,
                postMitigationDamage: postMitigation,
                actualDamageDealt: 0f,
                effectiveTargetArmor: effectiveArmor,
                armorMitigationMultiplier: armorMultiplier,
                lifeStealHealed: 0f,
                isCritical: isCritical,
                killedTarget: false);
        }

        public DamageResult ResolveAttack(
            IStatProvider attackerStats,
            IDamageable target,
            IDamageable attackerHealth = null,
            WeaponAttackModifier weaponModifier = default,
            object attackerSource = null)
        {
            if (attackerStats == null)
            {
                throw new ArgumentNullException(nameof(attackerStats));
            }

            if (target == null || !target.IsAlive)
            {
                return default;
            }

            if (attackerHealth != null && !attackerHealth.IsAlive)
            {
                return default;
            }

            DamageResult preview = ComputePreview(attackerStats, target.Armor, weaponModifier);
            bool wasAlive = target.IsAlive;
            object source = attackerSource ?? attackerHealth ?? (object)attackerStats;

            float actualDamage = target.ApplyDamage(preview.PostMitigationDamage, source);
            bool killedTarget = wasAlive && !target.IsAlive;

            float lifeStealFraction = Mathf.Clamp01(attackerStats.GetValue(StatType.LifeSteal));
            float lifeStealHealed = 0f;

            if (lifeStealFraction > 0f && attackerHealth != null && attackerHealth.IsAlive)
            {
                float basisDamage = _lifeStealBasis == LifeStealDamageBasis.PostMitigationDamage
                    ? preview.PostMitigationDamage
                    : actualDamage;

                if (basisDamage > 0f)
                {
                    lifeStealHealed = attackerHealth.Heal(basisDamage * lifeStealFraction, source);
                }
            }

            return new DamageResult(
                preMitigationDamage: preview.PreMitigationDamage,
                postMitigationDamage: preview.PostMitigationDamage,
                actualDamageDealt: actualDamage,
                effectiveTargetArmor: preview.EffectiveTargetArmor,
                armorMitigationMultiplier: preview.ArmorMitigationMultiplier,
                lifeStealHealed: lifeStealHealed,
                isCritical: preview.IsCritical,
                killedTarget: killedTarget);
        }

        public static float CalculateArmorMultiplier(float effectiveArmor, float armorConstant = DefaultArmorConstant)
        {
            float c = armorConstant > 0.01f ? armorConstant : DefaultArmorConstant;
            if (effectiveArmor >= 0f)
            {
                return c / (c + effectiveArmor);
            }

            return 2f - (c / (c - effectiveArmor));
        }
    }
}
