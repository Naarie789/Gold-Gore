using System;
using System.Collections.Generic;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Stats;
using UnityEngine;

namespace GoldAndGore.Gambling
{
    /// <summary>
    /// Authoritative domain service for European Roulette gambling.
    ///
    /// Rules enforced:
    /// 1. Validates intermission state (when configured), resolution lock, eligible stats, and player gold balance.
    /// 2. Determines the roulette wheel outcome before any UI wheel animation plays.
    /// 3. Deducts gold exactly once and increments GambleCount only on a valid transaction.
    /// 4. On a WIN (rolledColour == chosenColour):
    ///      Player receives 100% of the random rolled stat (+baseRoll * 1.0 on Red/Black),
    ///      or a large multiplied stat boost on Green (+baseRoll * GreenMultiplier, e.g. 500%).
    /// 5. On a LOSS (rolledColour != chosenColour):
    ///      Rolls a 10% chance (<see cref="GamblingConfig.StatLossChanceOnLose"/>) of losing stats:
    ///      - 10% chance: loses the random stat amount (-baseRoll * StatLossPenaltyMultiplier).
    ///      - 90% chance: does not lose stats, and instead gains +25% (<see cref="GamblingConfig.ConsolationGainFractionOnLose"/>)
    ///        of the random stat added (+baseRoll * 0.25).
    /// 6. Locks out duplicate/repeated clicks while a spin presentation is resolving until <see cref="CompleteCurrentResolution"/> is called.
    /// </summary>
    public sealed class RouletteGamblingService
    {
        private static readonly StatType[] AllStats = (StatType[])Enum.GetValues(typeof(StatType));

        private readonly GamblingConfig _config;
        private readonly IGoldWallet _wallet;
        private readonly IStatProvider _playerStats;
        private readonly IRandomSource _random;
        private readonly IRunStateProvider _runStateProvider;
        private readonly Func<int> _waveNumberProvider;
        private readonly List<StatType> _eligibleStatsBuffer = new List<StatType>(AllStats.Length);

        private int _completedGamblesCount;
        private bool _isResolving;
        private GambleResult _lastResult;

        public int CompletedGamblesCount => _completedGamblesCount;
        public int NextGambleCost => _config.CalculateGambleCost(_completedGamblesCount);
        public bool IsResolving => _isResolving;
        public GambleResult LastResult => _lastResult;

        public event Action<GambleResult> GambleResolved;
        public event Action<GambleResult> GamblePresentationCompleted;

        public RouletteGamblingService(
            GamblingConfig config,
            IGoldWallet wallet,
            IStatProvider playerStats,
            IRandomSource random = null,
            IRunStateProvider runStateProvider = null,
            Func<int> waveNumberProvider = null)
        {
            _config = config != null ? config : GamblingConfig.CreateRuntimeDefault();
            _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
            _playerStats = playerStats ?? throw new ArgumentNullException(nameof(playerStats));
            _random = random ?? new SystemRandomSource();
            _runStateProvider = runStateProvider;
            _waveNumberProvider = waveNumberProvider;
        }

        public bool CanGamble(out GambleFailureReason failureReason)
        {
            if (_isResolving)
            {
                failureReason = GambleFailureReason.AlreadyResolving;
                return false;
            }

            if (_config.RequireIntermissionState &&
                _runStateProvider != null &&
                !_runStateProvider.IsIntermission)
            {
                failureReason = GambleFailureReason.NotInIntermission;
                return false;
            }

            int cost = NextGambleCost;
            if (!_wallet.CanAfford(cost))
            {
                failureReason = GambleFailureReason.InsufficientGold;
                return false;
            }

            if (!HasAnyEligibleStat(isPositiveGain: true) && !HasAnyEligibleStat(isPositiveGain: false))
            {
                failureReason = GambleFailureReason.NoEligibleStats;
                return false;
            }

            failureReason = GambleFailureReason.None;
            return true;
        }

        /// <summary>
        /// Executes an authoritative roulette gamble.
        /// If <paramref name="waitForPresentation"/> is true, <see cref="IsResolving"/> remains true after determining
        /// and applying the result so repeated clicks during a wheel spin animation are rejected until
        /// <see cref="CompleteCurrentResolution"/> is called.
        /// </summary>
        public GambleResult TryGamble(RouletteColour chosenColour, bool waitForPresentation = false, int? waveNumberOverride = null)
        {
            if (!CanGamble(out GambleFailureReason failureReason))
            {
                return GambleResult.Failed(failureReason, chosenColour);
            }

            // 1. Roll authoritative roulette colour outcome using a single weighted random roll
            RouletteColour rolledColour = RollWheelOutcome();
            bool isWin = rolledColour == chosenColour;

            // 2. Determine whether this roll produces a positive stat gain or the 10% negative stat penalty
            float effectiveStatFactor;
            bool isPositiveStatChange;

            if (isWin)
            {
                isPositiveStatChange = true;
                effectiveStatFactor = Mathf.Max(0.1f, _config.GetColourMultiplier(chosenColour));
            }
            else
            {
                // On a loss: 10% chance to lose stats, 90% chance to gain +25% of the random stat roll
                float lossPenaltyRoll01 = _random.NextFloat01();
                bool triggeredStatPenalty = lossPenaltyRoll01 < _config.StatLossChanceOnLose;

                if (triggeredStatPenalty)
                {
                    isPositiveStatChange = false;
                    effectiveStatFactor = -_config.StatLossPenaltyMultiplier;
                }
                else
                {
                    isPositiveStatChange = true;
                    effectiveStatFactor = _config.ConsolationGainFractionOnLose;
                }
            }

            // 3. Gather eligible stats for this change direction
            PopulateEligibleStats(isPositiveStatChange, _eligibleStatsBuffer);
            if (_eligibleStatsBuffer.Count == 0)
            {
                // Fallback to opposite direction if all stats in primary direction were capped
                PopulateEligibleStats(!isPositiveStatChange, _eligibleStatsBuffer);
                if (_eligibleStatsBuffer.Count == 0)
                {
                    return GambleResult.Failed(GambleFailureReason.NoEligibleStats, chosenColour);
                }
            }

            int cost = NextGambleCost;
            if (!_wallet.TrySpendGold(cost, this))
            {
                return GambleResult.Failed(GambleFailureReason.InsufficientGold, chosenColour);
            }

            _isResolving = true;
            _completedGamblesCount++;

            int statIndex = _random.Range(0, _eligibleStatsBuffer.Count);
            StatType selectedStat = _eligibleStatsBuffer[statIndex];
            StatGambleRollRange rollRange = _config.GetRollRange(selectedStat);

            int currentWave = waveNumberOverride ?? (_waveNumberProvider != null ? _waveNumberProvider() : 1);
            float waveGainMultiplier = _config.GetWaveStatGainMultiplier(currentWave);

            float baseRoll = _random.Range(rollRange.MinRollAmount, rollRange.MaxRollAmount) * waveGainMultiplier;
            float finalDelta = baseRoll * effectiveStatFactor;

            if (float.IsNaN(finalDelta) || float.IsInfinity(finalDelta))
            {
                finalDelta = 0f;
            }

            float beforeValue = _playerStats.GetValue(selectedStat);
            var modifier = new StatModifier(
                stat: selectedStat,
                operation: rollRange.Operation,
                value: finalDelta,
                source: this,
                durationSeconds: null,
                stackingPolicy: StatStackingPolicy.Stack);

            Guid modifierId = _playerStats.AddModifier(modifier);
            float afterValue = _playerStats.GetValue(selectedStat);

            _lastResult = new GambleResult(
                isSuccess: true,
                failureReason: GambleFailureReason.None,
                gambleNumber: _completedGamblesCount,
                goldSpent: cost,
                chosenColour: chosenColour,
                rolledColour: rolledColour,
                isWin: isWin,
                colourMultiplier: Mathf.Abs(effectiveStatFactor),
                affectedStat: selectedStat,
                modifierOperation: rollRange.Operation,
                baseRolledStatAmount: baseRoll,
                finalStatDelta: finalDelta,
                statValueBefore: beforeValue,
                statValueAfter: afterValue,
                appliedModifierId: modifierId);

            GambleResolved?.Invoke(_lastResult);

            if (!waitForPresentation)
            {
                CompleteCurrentResolution();
            }

            return _lastResult;
        }

        /// <summary>
        /// Releases the resolution lock once the roulette wheel UI animation finishes displaying <see cref="LastResult"/>.
        /// </summary>
        public void CompleteCurrentResolution()
        {
            if (!_isResolving)
            {
                return;
            }

            _isResolving = false;
            GamblePresentationCompleted?.Invoke(_lastResult);
        }

        public RouletteColour RollWheelOutcome()
        {
            int redWeight = _config.RedPocketWeight;
            int blackWeight = _config.BlackPocketWeight;
            int totalWeight = _config.TotalPocketWeight;

            int pocket = _random.Range(0, totalWeight);
            if (pocket < redWeight)
            {
                return RouletteColour.Red;
            }

            if (pocket < redWeight + blackWeight)
            {
                return RouletteColour.Black;
            }

            return RouletteColour.Green;
        }

        public void ResetRun()
        {
            _completedGamblesCount = 0;
            _isResolving = false;
            _lastResult = default;
        }

        public void RestoreCompletedGambles(int completedGamblesCount)
        {
            _completedGamblesCount = Mathf.Max(0, completedGamblesCount);
            _isResolving = false;
            _lastResult = default;
        }

        private bool HasAnyEligibleStat(bool isPositiveGain)
        {
            for (int i = 0; i < AllStats.Length; i++)
            {
                StatType stat = AllStats[i];
                if (isPositiveGain && !_playerStats.IsAtMaxCap(stat))
                {
                    return true;
                }

                if (!isPositiveGain && !_playerStats.IsAtMinCap(stat))
                {
                    return true;
                }
            }

            return false;
        }

        private void PopulateEligibleStats(bool isPositiveGain, List<StatType> buffer)
        {
            buffer.Clear();
            for (int i = 0; i < AllStats.Length; i++)
            {
                StatType stat = AllStats[i];
                bool eligible = isPositiveGain
                    ? !_playerStats.IsAtMaxCap(stat)
                    : !_playerStats.IsAtMinCap(stat);

                if (eligible)
                {
                    buffer.Add(stat);
                }
            }
        }
    }
}
