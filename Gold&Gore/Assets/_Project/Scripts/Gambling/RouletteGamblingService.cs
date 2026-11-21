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
    /// 4. On a win (rolledColour == chosenColour):
    ///      Selects a random stat not at MaxCap, rolls a positive base amount, and applies (+baseAmount * chosenColourMultiplier).
    /// 5. On a loss (rolledColour != chosenColour):
    ///      Selects a random stat not at MinCap, rolls a positive base amount, and applies (-baseAmount / chosenColourMultiplier).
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
            IRunStateProvider runStateProvider = null)
        {
            _config = config != null ? config : GamblingConfig.CreateRuntimeDefault();
            _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
            _playerStats = playerStats ?? throw new ArgumentNullException(nameof(playerStats));
            _random = random ?? new SystemRandomSource();
            _runStateProvider = runStateProvider;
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

            if (!HasAnyEligibleStat(isWin: true) && !HasAnyEligibleStat(isWin: false))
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
        public GambleResult TryGamble(RouletteColour chosenColour, bool waitForPresentation = false)
        {
            if (!CanGamble(out GambleFailureReason failureReason))
            {
                return GambleResult.Failed(failureReason, chosenColour);
            }

            // Roll authoritative roulette colour outcome using a single weighted random roll
            RouletteColour rolledColour = RollWheelOutcome();
            bool isWin = rolledColour == chosenColour;

            // Gather eligible stats for this outcome direction (fallback to all stats if only the opposite direction was available)
            PopulateEligibleStats(isWin, _eligibleStatsBuffer);
            if (_eligibleStatsBuffer.Count == 0)
            {
                return GambleResult.Failed(GambleFailureReason.NoEligibleStats, chosenColour);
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

            float baseRoll = _random.Range(rollRange.MinRollAmount, rollRange.MaxRollAmount);
            float colourMultiplier = Mathf.Max(1f, _config.GetColourMultiplier(chosenColour));

            // Win: +baseRoll * colourMultiplier. Loss: -baseRoll / colourMultiplier.
            float finalDelta = isWin
                ? baseRoll * colourMultiplier
                : -(baseRoll / colourMultiplier);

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
                colourMultiplier: colourMultiplier,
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

        private bool HasAnyEligibleStat(bool isWin)
        {
            for (int i = 0; i < AllStats.Length; i++)
            {
                StatType stat = AllStats[i];
                if (isWin && !_playerStats.IsAtMaxCap(stat))
                {
                    return true;
                }

                if (!isWin && !_playerStats.IsAtMinCap(stat))
                {
                    return true;
                }
            }

            return false;
        }

        private void PopulateEligibleStats(bool isWin, List<StatType> buffer)
        {
            buffer.Clear();
            for (int i = 0; i < AllStats.Length; i++)
            {
                StatType stat = AllStats[i];
                bool eligible = isWin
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
