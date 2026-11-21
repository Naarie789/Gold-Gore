using System;
using GoldAndGore.Stats;

namespace GoldAndGore.Gambling
{
    public enum GambleFailureReason
    {
        None = 0,
        AlreadyResolving = 1,
        NotInIntermission = 2,
        InsufficientGold = 3,
        NoEligibleStats = 4
    }

    /// <summary>
    /// Immutable record of an authoritative roulette gamble transaction and its stat outcome.
    /// Determined by gameplay logic before any wheel animation plays.
    /// </summary>
    public readonly struct GambleResult
    {
        public readonly bool IsSuccess;
        public readonly GambleFailureReason FailureReason;
        public readonly int GambleNumber;
        public readonly int GoldSpent;
        public readonly RouletteColour ChosenColour;
        public readonly RouletteColour RolledColour;
        public readonly bool IsWin;
        public readonly float ColourMultiplier;
        public readonly StatType AffectedStat;
        public readonly StatModifierOperation ModifierOperation;
        public readonly float BaseRolledStatAmount;
        public readonly float FinalStatDelta;
        public readonly float StatValueBefore;
        public readonly float StatValueAfter;
        public readonly Guid AppliedModifierId;

        public GambleResult(
            bool isSuccess,
            GambleFailureReason failureReason,
            int gambleNumber,
            int goldSpent,
            RouletteColour chosenColour,
            RouletteColour rolledColour,
            bool isWin,
            float colourMultiplier,
            StatType affectedStat,
            StatModifierOperation modifierOperation,
            float baseRolledStatAmount,
            float finalStatDelta,
            float statValueBefore,
            float statValueAfter,
            Guid appliedModifierId)
        {
            IsSuccess = isSuccess;
            FailureReason = failureReason;
            GambleNumber = gambleNumber;
            GoldSpent = goldSpent;
            ChosenColour = chosenColour;
            RolledColour = rolledColour;
            IsWin = isWin;
            ColourMultiplier = colourMultiplier;
            AffectedStat = affectedStat;
            ModifierOperation = modifierOperation;
            BaseRolledStatAmount = baseRolledStatAmount;
            FinalStatDelta = finalStatDelta;
            StatValueBefore = statValueBefore;
            StatValueAfter = statValueAfter;
            AppliedModifierId = appliedModifierId;
        }

        public static GambleResult Failed(GambleFailureReason reason, RouletteColour chosenColour)
        {
            return new GambleResult(
                isSuccess: false,
                failureReason: reason,
                gambleNumber: 0,
                goldSpent: 0,
                chosenColour: chosenColour,
                rolledColour: chosenColour,
                isWin: false,
                colourMultiplier: 0f,
                affectedStat: StatType.Health,
                modifierOperation: StatModifierOperation.Flat,
                baseRolledStatAmount: 0f,
                finalStatDelta: 0f,
                statValueBefore: 0f,
                statValueAfter: 0f,
                appliedModifierId: Guid.Empty);
        }
    }
}
