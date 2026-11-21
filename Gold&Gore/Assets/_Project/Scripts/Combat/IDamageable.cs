using System;

namespace GoldAndGore.Combat
{
    /// <summary>
    /// Team alignment used to filter melee hit detection so entities do not hit allies or themselves.
    /// </summary>
    public enum CombatTeam
    {
        Neutral = 0,
        Player = 1,
        Enemy = 2
    }

    /// <summary>
    /// Contract for any entity that can receive damage, heal, and die.
    /// </summary>
    public interface IDamageable
    {
        CombatTeam Team { get; }
        bool IsAlive { get; }
        float CurrentHealth { get; }
        float MaxHealth { get; }

        /// <summary>
        /// Current effective Armor value used by the centralized damage pipeline.
        /// </summary>
        float Armor { get; }

        event Action<float, float> HealthChanged;
        event Action<float, object> Damaged;
        event Action<float, object> Healed;
        event Action<object> Died;

        /// <summary>
        /// Applies final post-mitigation damage and returns the actual health points deducted.
        /// </summary>
        float ApplyDamage(float amount, object source = null);

        /// <summary>
        /// Restores health up to <see cref="MaxHealth"/> and returns the actual health points restored.
        /// </summary>
        float Heal(float amount, object source = null);
    }
}
