namespace GoldAndGore.Combat
{
    /// <summary>
    /// Determines which damage value is multiplied by <see cref="Stats.StatType.LifeSteal"/>.
    /// </summary>
    public enum LifeStealDamageBasis
    {
        /// <summary>
        /// Life steal is calculated from actual health points removed from the target (prevents overkill healing on 1-HP enemies).
        /// </summary>
        ActualDamageDealt = 0,

        /// <summary>
        /// Life steal is calculated from the full post-mitigation damage even if it exceeds the target's remaining health.
        /// </summary>
        PostMitigationDamage = 1
    }

    /// <summary>
    /// Immutable breakdown of a single damage resolution step.
    /// </summary>
    public readonly struct DamageResult
    {
        public readonly float PreMitigationDamage;
        public readonly float PostMitigationDamage;
        public readonly float ActualDamageDealt;
        public readonly float EffectiveTargetArmor;
        public readonly float ArmorMitigationMultiplier;
        public readonly float LifeStealHealed;
        public readonly bool IsCritical;
        public readonly bool KilledTarget;

        public DamageResult(
            float preMitigationDamage,
            float postMitigationDamage,
            float actualDamageDealt,
            float effectiveTargetArmor,
            float armorMitigationMultiplier,
            float lifeStealHealed,
            bool isCritical,
            bool killedTarget)
        {
            PreMitigationDamage = preMitigationDamage;
            PostMitigationDamage = postMitigationDamage;
            ActualDamageDealt = actualDamageDealt;
            EffectiveTargetArmor = effectiveTargetArmor;
            ArmorMitigationMultiplier = armorMitigationMultiplier;
            LifeStealHealed = lifeStealHealed;
            IsCritical = isCritical;
            KilledTarget = killedTarget;
        }
    }
}
