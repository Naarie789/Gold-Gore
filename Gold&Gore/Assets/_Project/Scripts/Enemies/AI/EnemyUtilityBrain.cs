using UnityEngine;

namespace GoldAndGore.Enemies.AI
{
    /// <summary>
    /// High-level tactical decision selected by <see cref="EnemyUtilityBrain"/> using normalized [0..1]
    /// Utility AI response curves and archetype roles.
    /// </summary>
    public enum EnemyTacticalIntent
    {
        DirectEngage = 0,
        FlankAndEncircle = 1,
        DisengageStrafe = 2,
        GuardStance = 3,
        CommanderStandoff = 4,
        RoyalRally = 5,
        BossCharge = 6,
        BossGroundSlam = 7
    }

    /// <summary>
    /// Immutable snapshot of world &amp; agent inputs evaluated by <see cref="EnemyUtilityBrain"/>.
    /// Value type (zero GC allocations per decision tick).
    /// </summary>
    public readonly struct EnemyUtilityContext
    {
        public readonly EnemyArchetypeCategory Category;
        public readonly float DistanceToTarget;
        public readonly float AttackRange;
        public readonly float HealthRatio01;
        public readonly bool HasAttackToken;
        public readonly bool HasCombatDirector;
        public readonly int NearbyAllyCount;
        public readonly bool IsPlayerAttacking;
        public readonly bool SpecialCooldownReady;
        public readonly bool JustFinishedAttack;
        public readonly bool IsBossEnragedPhaseTwo;
        public readonly EnemyTacticalIntent CurrentIntent;

        public EnemyUtilityContext(
            EnemyArchetypeCategory category,
            float distanceToTarget,
            float attackRange,
            float healthRatio01,
            bool hasAttackToken,
            bool hasCombatDirector,
            int nearbyAllyCount,
            bool isPlayerAttacking,
            bool specialCooldownReady,
            bool justFinishedAttack,
            bool isBossEnragedPhaseTwo,
            EnemyTacticalIntent currentIntent)
        {
            Category = category;
            DistanceToTarget = Mathf.Max(0f, distanceToTarget);
            AttackRange = Mathf.Max(0.5f, attackRange);
            HealthRatio01 = Mathf.Clamp01(healthRatio01);
            HasAttackToken = hasAttackToken;
            HasCombatDirector = hasCombatDirector;
            NearbyAllyCount = Mathf.Max(0, nearbyAllyCount);
            IsPlayerAttacking = isPlayerAttacking;
            SpecialCooldownReady = specialCooldownReady;
            JustFinishedAttack = justFinishedAttack;
            IsBossEnragedPhaseTwo = isBossEnragedPhaseTwo;
            CurrentIntent = currentIntent;
        }
    }

    public readonly struct EnemyUtilityDecision
    {
        public readonly EnemyTacticalIntent Intent;
        public readonly float WinningScore;

        public EnemyUtilityDecision(EnemyTacticalIntent intent, float winningScore)
        {
            Intent = intent;
            WinningScore = winningScore;
        }
    }

    /// <summary>
    /// Stateless Utility AI decision scorer differentiating all 5 Slavica enemy archetypes:
    /// - <see cref="EnemyArchetypeCategory.Basic"/> (Mad Peasant): Pack morale mob flanking vs cautious approach.
    /// - <see cref="EnemyArchetypeCategory.Fast"/> (Frenzied Townsman): Blind-spot flanker with post-strike disengage strafe.
    /// - <see cref="EnemyArchetypeCategory.Tank"/> (Gilded Brute): Frontal vanguard bodyblock + Iron Guard stance.
    /// - <see cref="EnemyArchetypeCategory.Elite"/> (Crimson Queen): Mid-range commander standoff + Royal Rally aura buff.
    /// - <see cref="EnemyArchetypeCategory.Boss"/> (Usurper King): Multi-phase selector (Phase 1 Bull Charge; Phase 2 AoE Ground Slam).
    /// </summary>
    public static class EnemyUtilityBrain
    {
        private const float IntentHysteresisBonus = 0.08f;

        public static EnemyUtilityDecision Evaluate(in EnemyUtilityContext ctx)
        {
            // When running standalone without a CombatDirector, default to clean direct engagement unless an archetype special fires
            float engageScore = ScoreDirectEngage(in ctx);
            float flankScore = ScoreFlankAndEncircle(in ctx);
            float disengageScore = ScoreDisengageStrafe(in ctx);
            float guardScore = ScoreGuardStance(in ctx);
            float standoffScore = ScoreCommanderStandoff(in ctx);
            float rallyScore = ScoreRoyalRally(in ctx);
            float bossChargeScore = ScoreBossCharge(in ctx);
            float bossSlamScore = ScoreBossGroundSlam(in ctx);

            EnemyTacticalIntent bestIntent = EnemyTacticalIntent.DirectEngage;
            float bestScore = ApplyHysteresis(engageScore, EnemyTacticalIntent.DirectEngage, ctx.CurrentIntent);

            Consider(EnemyTacticalIntent.FlankAndEncircle, flankScore, ctx.CurrentIntent, ref bestIntent, ref bestScore);
            Consider(EnemyTacticalIntent.DisengageStrafe, disengageScore, ctx.CurrentIntent, ref bestIntent, ref bestScore);
            Consider(EnemyTacticalIntent.GuardStance, guardScore, ctx.CurrentIntent, ref bestIntent, ref bestScore);
            Consider(EnemyTacticalIntent.CommanderStandoff, standoffScore, ctx.CurrentIntent, ref bestIntent, ref bestScore);
            Consider(EnemyTacticalIntent.RoyalRally, rallyScore, ctx.CurrentIntent, ref bestIntent, ref bestScore);
            Consider(EnemyTacticalIntent.BossCharge, bossChargeScore, ctx.CurrentIntent, ref bestIntent, ref bestScore);
            Consider(EnemyTacticalIntent.BossGroundSlam, bossSlamScore, ctx.CurrentIntent, ref bestIntent, ref bestScore);

            return new EnemyUtilityDecision(bestIntent, Mathf.Clamp01(bestScore));
        }

        private static float ScoreDirectEngage(in EnemyUtilityContext ctx)
        {
            if (!ctx.HasCombatDirector)
            {
                return 0.72f;
            }

            if (ctx.HasAttackToken)
            {
                // Token holders strongly commit to attacking
                return 0.78f;
            }

            // Without a token, Tanks still press forward to bodyblock; others prefer flanking/encircling once near outer ring
            if (ctx.Category == EnemyArchetypeCategory.Tank)
            {
                return 0.68f;
            }

            if (ctx.Category == EnemyArchetypeCategory.Boss)
            {
                return 0.76f;
            }

            // Beyond outer ring (> 6.5m), advance directly before spreading into ring slots
            if (ctx.DistanceToTarget > 6.5f)
            {
                return 0.65f;
            }

            // Peasants with strong pack morale (>= 3 allies nearby) push aggressively
            if (ctx.Category == EnemyArchetypeCategory.Basic && ctx.NearbyAllyCount >= 3)
            {
                return 0.56f;
            }

            return 0.34f;
        }

        private static float ScoreFlankAndEncircle(in EnemyUtilityContext ctx)
        {
            if (!ctx.HasCombatDirector || ctx.HasAttackToken)
            {
                return 0.05f;
            }

            if (ctx.Category == EnemyArchetypeCategory.Boss || ctx.Category == EnemyArchetypeCategory.Tank)
            {
                return 0.10f;
            }

            // Fast skirmishers and waiting Peasants spread into the outer/flank ring instead of conga-lining
            float proximityCurve = Mathf.Clamp01(1f - Mathf.Abs(ctx.DistanceToTarget - 4.5f) / 6.5f);
            float roleBoost = ctx.Category == EnemyArchetypeCategory.Fast ? 0.34f : 0.24f;
            return Mathf.Clamp01(0.42f + (proximityCurve * 0.25f) + roleBoost);
        }

        private static float ScoreDisengageStrafe(in EnemyUtilityContext ctx)
        {
            if (ctx.Category != EnemyArchetypeCategory.Fast)
            {
                return 0f;
            }

            // Fast skirmisher hops back / strafes right after landing a hit or while waiting very close without a token
            if (ctx.JustFinishedAttack && ctx.SpecialCooldownReady)
            {
                return 0.92f;
            }

            if (ctx.HasCombatDirector && !ctx.HasAttackToken && ctx.DistanceToTarget < 2.6f)
            {
                return 0.76f;
            }

            return 0.08f;
        }

        private static float ScoreGuardStance(in EnemyUtilityContext ctx)
        {
            if (ctx.Category != EnemyArchetypeCategory.Tank || !ctx.SpecialCooldownReady)
            {
                return 0f;
            }

            // Gilded Brute raises Iron Guard when facing an attacking player at close-mid range
            if (ctx.IsPlayerAttacking && ctx.DistanceToTarget <= 4.2f)
            {
                return 0.93f;
            }

            if (ctx.HealthRatio01 < 0.65f && ctx.DistanceToTarget <= 3.6f && !ctx.HasAttackToken)
            {
                return 0.78f;
            }

            return 0.05f;
        }

        private static float ScoreCommanderStandoff(in EnemyUtilityContext ctx)
        {
            if (ctx.Category != EnemyArchetypeCategory.Elite || !ctx.HasCombatDirector)
            {
                return 0f;
            }

            // Crimson Queen holds mid-range command spacing (6.5m - 9m) while subordinate mobs are alive
            if (ctx.NearbyAllyCount >= 2 && ctx.DistanceToTarget < 6.2f && !ctx.HasAttackToken)
            {
                return 0.79f;
            }

            return 0.12f;
        }

        private static float ScoreRoyalRally(in EnemyUtilityContext ctx)
        {
            if (ctx.Category != EnemyArchetypeCategory.Elite || !ctx.SpecialCooldownReady)
            {
                return 0f;
            }

            // High priority when 2+ subordinate enemies are nearby to receive the AttackSpeed/MoveSpeed aura
            if (ctx.NearbyAllyCount >= 2 && ctx.DistanceToTarget <= 16f)
            {
                return 0.96f;
            }

            return 0.04f;
        }

        private static float ScoreBossCharge(in EnemyUtilityContext ctx)
        {
            if (ctx.Category != EnemyArchetypeCategory.Boss || !ctx.SpecialCooldownReady)
            {
                return 0f;
            }

            // Gap-closing bull charge when the player kites the Usurper King beyond 6.0m
            if (ctx.DistanceToTarget >= 6.0f && ctx.DistanceToTarget <= 16.5f)
            {
                return 0.95f;
            }

            return 0.05f;
        }

        private static float ScoreBossGroundSlam(in EnemyUtilityContext ctx)
        {
            if (ctx.Category != EnemyArchetypeCategory.Boss || !ctx.SpecialCooldownReady || !ctx.IsBossEnragedPhaseTwo)
            {
                return 0f;
            }

            // Phase 2 enraged AoE shockwave when target is close
            if (ctx.DistanceToTarget <= 4.4f)
            {
                return 0.97f;
            }

            return 0.06f;
        }

        private static void Consider(
            EnemyTacticalIntent candidateIntent,
            float rawScore,
            EnemyTacticalIntent currentIntent,
            ref EnemyTacticalIntent bestIntent,
            ref float bestScore)
        {
            float adjusted = ApplyHysteresis(rawScore, candidateIntent, currentIntent);
            if (adjusted > bestScore)
            {
                bestScore = adjusted;
                bestIntent = candidateIntent;
            }
        }

        private static float ApplyHysteresis(float rawScore, EnemyTacticalIntent candidate, EnemyTacticalIntent current)
        {
            if (rawScore <= 0.01f)
            {
                return 0f;
            }

            return candidate == current ? rawScore + IntentHysteresisBonus : rawScore;
        }
    }
}
