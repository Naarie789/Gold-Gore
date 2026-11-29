using System.Collections.Generic;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Gambling;
using GoldAndGore.Stats;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.Gambling
{
    [TestFixture]
    public sealed class GamblingSystemTests
    {
        private sealed class QueuedRandomSource : IRandomSource
        {
            private readonly Queue<int> _ints = new Queue<int>();
            private readonly Queue<float> _floats = new Queue<float>();

            public void EnqueueInt(int value) => _ints.Enqueue(value);
            public void EnqueueFloat(float value) => _floats.Enqueue(value);

            public float NextFloat01() => _floats.Count > 0 ? _floats.Dequeue() : 0.5f;

            public float Range(float minInclusive, float maxInclusive)
            {
                if (_floats.Count > 0)
                {
                    float t = Mathf.Clamp01(_floats.Dequeue());
                    return Mathf.Lerp(minInclusive, maxInclusive, t);
                }

                return (minInclusive + maxInclusive) * 0.5f;
            }

            public int Range(int minInclusive, int maxExclusive)
            {
                if (_ints.Count > 0)
                {
                    int v = _ints.Dequeue();
                    return Mathf.Clamp(v, minInclusive, maxExclusive - 1);
                }

                return minInclusive;
            }
        }

        [Test]
        public void RouletteGamblingService_EuropeanProbabilities_Match18Red18Black1Green()
        {
            GamblingConfig config = GamblingConfig.CreateRuntimeDefault(requireIntermissionState: false);
            try
            {
                Assert.AreEqual(18, config.RedPocketWeight);
                Assert.AreEqual(18, config.BlackPocketWeight);
                Assert.AreEqual(1, config.GreenPocketWeight);
                Assert.AreEqual(37, config.TotalPocketWeight);

                // Verify exact pocket mapping 0..36
                var queued = new QueuedRandomSource();
                for (int pocket = 0; pocket < 37; pocket++)
                {
                    queued.EnqueueInt(pocket);
                }

                var service = new RouletteGamblingService(
                    config,
                    new GoldWallet(0),
                    new RuntimeStatBlock(),
                    queued);

                int redCount = 0;
                int blackCount = 0;
                int greenCount = 0;

                for (int pocket = 0; pocket < 37; pocket++)
                {
                    RouletteColour outcome = service.RollWheelOutcome();
                    if (outcome == RouletteColour.Red) redCount++;
                    else if (outcome == RouletteColour.Black) blackCount++;
                    else if (outcome == RouletteColour.Green) greenCount++;
                }

                Assert.AreEqual(18, redCount);
                Assert.AreEqual(18, blackCount);
                Assert.AreEqual(1, greenCount);
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void RouletteGamblingService_WinAdds100PercentOr500PercentOnGreen_LossHas90PercentConsolation25PercentAnd10PercentPenalty()
        {
            GamblingConfig config = GamblingConfig.CreateRuntimeDefault(requireIntermissionState: false);
            try
            {
                var wallet = new GoldWallet(startingGold: 2000);
                var stats = new RuntimeStatBlock();
                var rng = new QueuedRandomSource();

                var service = new RouletteGamblingService(config, wallet, stats, rng);

                // 1) Bet Red (+100%), roll pocket 5 (Red -> WIN!), choose stat index 2 (Damage, range [1.176, 2.744]), roll t=0.5 -> 1.96 base roll
                // Expected delta = +1.96 * 1.0 = +1.96 Damage (20 -> 21.96)
                rng.EnqueueInt(5);      // Pocket 5 = Red (WIN)
                rng.EnqueueInt(2);      // Stat index 2 = Damage
                rng.EnqueueFloat(0.5f); // Midpoint of Damage range [1.176, 2.744] = 1.96

                int firstCost = service.NextGambleCost;
                GambleResult redWin = service.TryGamble(RouletteColour.Red);

                Assert.IsTrue(redWin.IsSuccess);
                Assert.IsTrue(redWin.IsWin);
                Assert.AreEqual(firstCost, redWin.GoldSpent);
                Assert.AreEqual(StatType.Damage, redWin.AffectedStat);
                Assert.AreEqual(1.96f, redWin.BaseRolledStatAmount, 0.001f);
                Assert.AreEqual(1.96f, redWin.FinalStatDelta, 0.001f);
                Assert.AreEqual(21.96f, stats.GetValue(StatType.Damage), 0.001f);

                // 2) Bet Green (+500%), roll pocket 36 (Green -> JACKPOT WIN!), choose stat index 2 (Damage), roll t=0.5 -> 1.96 base roll
                // Expected delta = +1.96 * 5.0 = +9.8 Damage (21.96 -> 31.76)
                rng.EnqueueInt(36);     // Pocket 36 = Green (WIN)
                rng.EnqueueInt(2);      // Stat index 2 = Damage
                rng.EnqueueFloat(0.5f); // Base roll = 1.96

                GambleResult greenWin = service.TryGamble(RouletteColour.Green);
                Assert.IsTrue(greenWin.IsSuccess);
                Assert.IsTrue(greenWin.IsWin);
                Assert.AreEqual(9.8f, greenWin.FinalStatDelta, 0.001f);
                Assert.AreEqual(31.76f, stats.GetValue(StatType.Damage), 0.001f);

                // 3) Bet Red, roll pocket 20 (Black -> LOSS!), roll 0.50 on loss check (>= 0.10 -> 90% CONSOLATION +25% stat gain!)
                // Choose stat index 2 (Damage), roll t=1.0 -> 2.744 base roll * 0.25 = +0.686 Damage (31.76 -> 32.446)
                rng.EnqueueInt(20);     // Pocket 20 = Black (LOSS)
                rng.EnqueueFloat(0.50f); // Penalty roll 0.50 >= 0.10 -> Consolation +25%!
                rng.EnqueueInt(2);      // Stat index 2 = Damage
                rng.EnqueueFloat(1.0f); // Max of Damage range [1.176, 2.744] = 2.744

                GambleResult consolationLoss = service.TryGamble(RouletteColour.Red);
                Assert.IsTrue(consolationLoss.IsSuccess);
                Assert.IsFalse(consolationLoss.IsWin);
                Assert.IsTrue(consolationLoss.IsConsolationGain);
                Assert.IsFalse(consolationLoss.IsStatPenalty);
                Assert.AreEqual(0.686f, consolationLoss.FinalStatDelta, 0.001f);
                Assert.AreEqual(32.446f, stats.GetValue(StatType.Damage), 0.001f);

                // 4) Bet Red, roll pocket 20 (Black -> LOSS!), roll 0.04 on loss check (< 0.10 -> 10% STAT PENALTY!)
                // Choose stat index 2 (Damage), roll t=0.5 -> 1.96 base roll * -1.0 = -1.96 Damage (32.446 -> 30.486)
                rng.EnqueueInt(20);     // Pocket 20 = Black (LOSS)
                rng.EnqueueFloat(0.04f); // Penalty roll 0.04 < 0.10 -> 10% Stat Loss Penalty!
                rng.EnqueueInt(2);      // Stat index 2 = Damage
                rng.EnqueueFloat(0.5f); // Base roll = 1.96

                GambleResult penaltyLoss = service.TryGamble(RouletteColour.Red);
                Assert.IsTrue(penaltyLoss.IsSuccess);
                Assert.IsFalse(penaltyLoss.IsWin);
                Assert.IsFalse(penaltyLoss.IsConsolationGain);
                Assert.IsTrue(penaltyLoss.IsStatPenalty);
                Assert.AreEqual(-1.96f, penaltyLoss.FinalStatDelta, 0.001f);
                Assert.AreEqual(30.486f, stats.GetValue(StatType.Damage), 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void RouletteGamblingService_InsufficientGold_DoesNotConsumeGambleCountOrModifyStats()
        {
            GamblingConfig config = GamblingConfig.CreateRuntimeDefault(requireIntermissionState: false);
            try
            {
                var wallet = new GoldWallet(startingGold: 5); // Default start cost = 10
                var stats = new RuntimeStatBlock();
                var service = new RouletteGamblingService(config, wallet, stats, new SystemRandomSource(42));

                int initialCost = service.NextGambleCost;
                GambleResult failed = service.TryGamble(RouletteColour.Black);

                Assert.IsFalse(failed.IsSuccess);
                Assert.AreEqual(GambleFailureReason.InsufficientGold, failed.FailureReason);
                Assert.AreEqual(0, service.CompletedGamblesCount);
                Assert.AreEqual(initialCost, service.NextGambleCost);
                Assert.AreEqual(5, wallet.CurrentGold);
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void RouletteGamblingService_PreventsDoubleClicksWhileResolving_AndGatesOnIntermissionState()
        {
            var go = new GameObject("GamblingRunState");
            GamblingConfig config = GamblingConfig.CreateRuntimeDefault(requireIntermissionState: true);
            try
            {
                var runState = go.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var wallet = new GoldWallet(startingGold: 500);
                var stats = new RuntimeStatBlock();
                var service = new RouletteGamblingService(config, wallet, stats, new SystemRandomSource(123), runState);

                // Blocked during Playing state because gambling is via the Intermission menu
                GambleResult blockedByState = service.TryGamble(RouletteColour.Red);
                Assert.IsFalse(blockedByState.IsSuccess);
                Assert.AreEqual(GambleFailureReason.NotInIntermission, blockedByState.FailureReason);

                // Enter Intermission -> gamble with waitForPresentation = true
                runState.TrySetState(RunState.Intermission);
                GambleResult firstSpin = service.TryGamble(RouletteColour.Red, waitForPresentation: true);
                Assert.IsTrue(firstSpin.IsSuccess);
                Assert.IsTrue(service.IsResolving);

                // Repeated click while wheel animation is resolving is rejected without spending gold
                int goldAfterFirstSpin = wallet.CurrentGold;
                GambleResult doubleClick = service.TryGamble(RouletteColour.Black, waitForPresentation: true);
                Assert.IsFalse(doubleClick.IsSuccess);
                Assert.AreEqual(GambleFailureReason.AlreadyResolving, doubleClick.FailureReason);
                Assert.AreEqual(goldAfterFirstSpin, wallet.CurrentGold);
                Assert.AreEqual(1, service.CompletedGamblesCount);

                // Complete presentation -> next gamble is now allowed
                service.CompleteCurrentResolution();
                Assert.IsFalse(service.IsResolving);

                GambleResult secondSpin = service.TryGamble(RouletteColour.Black, waitForPresentation: false);
                Assert.IsTrue(secondSpin.IsSuccess);
                Assert.AreEqual(2, service.CompletedGamblesCount);
            }
            finally
            {
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(go);
            }
        }
    }
}
