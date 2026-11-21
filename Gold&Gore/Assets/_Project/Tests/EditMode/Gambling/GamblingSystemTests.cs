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
        public void RouletteGamblingService_WinMultipliesPositiveStatRoll_LossDividesNegativeStatRoll()
        {
            GamblingConfig config = GamblingConfig.CreateRuntimeDefault(requireIntermissionState: false);
            try
            {
                var wallet = new GoldWallet(startingGold: 1000);
                var stats = new RuntimeStatBlock();
                var rng = new QueuedRandomSource();

                var service = new RouletteGamblingService(config, wallet, stats, rng);

                // 1) Bet Red (x2), roll pocket 5 (Red -> WIN!), choose stat index 2 (Damage), roll midpoint (t=0.5 -> 3.5 base roll)
                // Expected delta = +3.5 * 2 = +7.0 Damage (15 -> 22)
                rng.EnqueueInt(5);     // Pocket 5 = Red
                rng.EnqueueInt(2);     // Stat index 2 = Damage
                rng.EnqueueFloat(0.5f); // Midpoint of Damage range [2, 5] = 3.5

                int firstCost = service.NextGambleCost;
                GambleResult winResult = service.TryGamble(RouletteColour.Red);

                Assert.IsTrue(winResult.IsSuccess);
                Assert.IsTrue(winResult.IsWin);
                Assert.AreEqual(firstCost, winResult.GoldSpent);
                Assert.AreEqual(1000 - firstCost, wallet.CurrentGold);
                Assert.AreEqual(StatType.Damage, winResult.AffectedStat);
                Assert.AreEqual(3.5f, winResult.BaseRolledStatAmount, 0.001f);
                Assert.AreEqual(7.0f, winResult.FinalStatDelta, 0.001f);
                Assert.AreEqual(22.0f, stats.GetValue(StatType.Damage), 0.001f);

                // 2) Bet Green (x37), roll pocket 20 (Black -> LOSS!), choose stat index 2 (Damage), roll t=1.0 (5.0 base roll)
                // Expected delta = -5.0 / 37 = -0.135135f Damage
                rng.EnqueueInt(20);    // Pocket 20 = Black
                rng.EnqueueInt(2);     // Stat index 2 = Damage
                rng.EnqueueFloat(1.0f); // Max of Damage range [2, 5] = 5.0

                int secondCost = service.NextGambleCost;
                Assert.Greater(secondCost, firstCost);

                GambleResult lossResult = service.TryGamble(RouletteColour.Green);

                Assert.IsTrue(lossResult.IsSuccess);
                Assert.IsFalse(lossResult.IsWin);
                Assert.AreEqual(37f, lossResult.ColourMultiplier, 0.001f);
                Assert.AreEqual(-5.0f / 37f, lossResult.FinalStatDelta, 0.0001f);
                Assert.AreEqual(22.0f - (5.0f / 37f), stats.GetValue(StatType.Damage), 0.001f);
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
                var wallet = new GoldWallet(startingGold: 10); // Default start cost = 25
                var stats = new RuntimeStatBlock();
                var service = new RouletteGamblingService(config, wallet, stats, new SystemRandomSource(42));

                int initialCost = service.NextGambleCost;
                GambleResult failed = service.TryGamble(RouletteColour.Black);

                Assert.IsFalse(failed.IsSuccess);
                Assert.AreEqual(GambleFailureReason.InsufficientGold, failed.FailureReason);
                Assert.AreEqual(0, service.CompletedGamblesCount);
                Assert.AreEqual(initialCost, service.NextGambleCost);
                Assert.AreEqual(10, wallet.CurrentGold);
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
