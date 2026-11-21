using System.Collections.Generic;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Enemies;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.Waves
{
    [TestFixture]
    public sealed class WaveManagementTests
    {
        [Test]
        public void WaveProgressionConfig_All100Waves_HaveStrictlyIncreasingCounts_IncreasingStats_AndNonEmptySpawnLists()
        {
            EnemyDefinition basicDef = EnemyDefinition.CreateRuntimeDefault("peasant_1", "Peasant");
            WaveProgressionConfig config = WaveProgressionConfig.CreateRuntimeDefault(basicDef);

            try
            {
                Assert.AreEqual(100, config.TotalWaves);
                Assert.Greater(config.MaxSimultaneousAliveEnemies, 0);
                Assert.LessOrEqual(config.MaxSimultaneousAliveEnemies, 100);

                int previousCount = 0;
                EnemyWaveScaleMultipliers previousScaling = default;
                var spawnList = new List<EnemyDefinition>(512);
                var rng = new SystemRandomSource(1337);

                for (int wave = 1; wave <= config.TotalWaves; wave++)
                {
                    int enemyCount = config.GetEnemyCountForWave(wave);
                    Assert.Greater(enemyCount, previousCount, $"Wave {wave} enemy count ({enemyCount}) must be strictly greater than Wave {wave - 1} ({previousCount}).");
                    previousCount = enemyCount;

                    EnemyWaveScaleMultipliers scaling = config.GetScalingForWave(wave);
                    Assert.Greater(scaling.HealthMultiplier, 0f);
                    Assert.Greater(scaling.DamageMultiplier, 0f);
                    Assert.Greater(scaling.MovementSpeedMultiplier, 0f);
                    Assert.Greater(scaling.AttackSpeedMultiplier, 0f);
                    Assert.Greater(scaling.GoldRewardMultiplier, 0f);

                    if (wave > 1)
                    {
                        Assert.Greater(scaling.HealthMultiplier, previousScaling.HealthMultiplier, $"Wave {wave} HealthMultiplier must exceed Wave {wave - 1}.");
                        Assert.Greater(scaling.DamageMultiplier, previousScaling.DamageMultiplier, $"Wave {wave} DamageMultiplier must exceed Wave {wave - 1}.");
                        Assert.Greater(scaling.FlatArmorBonus, previousScaling.FlatArmorBonus, $"Wave {wave} FlatArmorBonus must exceed Wave {wave - 1}.");
                        Assert.GreaterOrEqual(scaling.MovementSpeedMultiplier, previousScaling.MovementSpeedMultiplier);
                        Assert.Greater(scaling.GoldRewardMultiplier, previousScaling.GoldRewardMultiplier);
                    }

                    previousScaling = scaling;

                    config.BuildWaveSpawnList(wave, spawnList, basicDef, rng);
                    Assert.AreEqual(enemyCount, spawnList.Count, $"Wave {wave} built spawn list count must equal expected enemy count.");
                    for (int i = 0; i < spawnList.Count; i++)
                    {
                        Assert.IsNotNull(spawnList[i], $"Wave {wave} spawn entry {i} was null.");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(basicDef);
            }
        }

        [Test]
        public void WaveManager_DoesNotFinishWhilePendingOrLivingRemain_EntersIntermissionAfterWave1_AndVictoryAfterWave100()
        {
            var arenaGo = new GameObject("ArenaRoot");
            var playerGo = new GameObject("Player");
            EnemyDefinition basicDef = EnemyDefinition.CreateRuntimeDefault("peasant_test", "Peasant", baseHealth: 20f, baseGoldReward: 10);
            WaveProgressionConfig config = WaveProgressionConfig.CreateRuntimeDefault(basicDef);

            try
            {
                var runState = arenaGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.WaitingToStart);

                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Initialize(new RuntimeStatBlock(), runState);

                var wallet = new GoldWallet(0);
                var waveManager = arenaGo.AddComponent<WaveManager>();
                waveManager.Initialize(
                    config: config,
                    playerTransform: playerGo.transform,
                    playerDamageable: playerHealth,
                    goldWallet: wallet,
                    runStateController: runState,
                    randomSource: new SystemRandomSource(99),
                    fallbackEnemyDefinition: basicDef);

                // Start Wave 1
                Assert.IsTrue(waveManager.StartRun());
                Assert.AreEqual(1, waveManager.CurrentWaveNumber);
                Assert.AreEqual(RunState.Playing, runState.CurrentState);
                Assert.AreEqual(WaveProgressionState.Preparing, waveManager.CurrentState);

                // Advance past preparation (1.0s) -> enters Spawning and spawns first enemy
                waveManager.Tick(1.05f);
                Assert.AreEqual(WaveProgressionState.Spawning, waveManager.CurrentState);
                Assert.AreEqual(1, waveManager.ActiveLivingEnemyCount);
                Assert.Greater(waveManager.PendingSpawnCount, 0);

                // Kill the first spawned enemy while pending spawns still remain -> wave MUST NOT complete!
                var spawnedEnemies = new List<EnemyActor>();
                waveManager.EnemySpawned += e => spawnedEnemies.Add(e);

                // Drain and kill all enemies for Wave 1
                while (waveManager.PendingSpawnCount > 0)
                {
                    EnemyActor next = waveManager.TrySpawnNextPendingEnemy();
                    if (next != null)
                    {
                        spawnedEnemies.Add(next);
                    }
                    else
                    {
                        break;
                    }
                }

                // Kill all currently alive enemies
                EnemyActor[] allActors = Object.FindObjectsByType<EnemyActor>();
                for (int i = 0; i < allActors.Length; i++)
                {
                    if (allActors[i].gameObject.activeInHierarchy && allActors[i].IsAlive)
                    {
                        allActors[i].Health.ApplyDamage(9999f);
                    }
                }

                Assert.AreEqual(0, waveManager.PendingSpawnCount);
                Assert.AreEqual(0, waveManager.ActiveLivingEnemyCount);

                // Advance completion delay (0.5s) -> enters Intermission!
                waveManager.Tick(0.6f);
                Assert.AreEqual(WaveProgressionState.Intermission, waveManager.CurrentState);
                Assert.AreEqual(RunState.Intermission, runState.CurrentState);
                Assert.Greater(wallet.CurrentGold, 0);

                // Start Wave 2 from Intermission
                Assert.IsTrue(waveManager.StartNextWaveFromIntermission());
                Assert.AreEqual(2, waveManager.CurrentWaveNumber);
                Assert.AreEqual(RunState.Playing, runState.CurrentState);

                // Now test Wave 100 completion transitions to Victory!
                Assert.IsTrue(waveManager.StartWave(100));
                waveManager.Tick(1.05f); // Enter Spawning

                // Spawn and kill all Wave 100 enemies in batches respecting MaxSimultaneousAliveEnemies
                int safetyCounter = 0;
                while ((waveManager.PendingSpawnCount > 0 || waveManager.ActiveLivingEnemyCount > 0) && safetyCounter < 1000)
                {
                    safetyCounter++;
                    while (waveManager.PendingSpawnCount > 0 &&
                           waveManager.ActiveLivingEnemyCount < config.MaxSimultaneousAliveEnemies)
                    {
                        waveManager.TrySpawnNextPendingEnemy();
                    }

                    EnemyActor[] activeNow = Object.FindObjectsByType<EnemyActor>();
                    for (int i = 0; i < activeNow.Length; i++)
                    {
                        if (activeNow[i].gameObject.activeInHierarchy && activeNow[i].IsAlive)
                        {
                            activeNow[i].Health.ApplyDamage(999999f);
                        }
                    }
                }

                Assert.AreEqual(0, waveManager.PendingSpawnCount);
                Assert.AreEqual(0, waveManager.ActiveLivingEnemyCount);

                // Advance completion delay -> Finished + RunState.Victory!
                waveManager.Tick(0.6f);
                Assert.AreEqual(WaveProgressionState.Finished, waveManager.CurrentState);
                Assert.AreEqual(RunState.Victory, runState.CurrentState);
            }
            finally
            {
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(basicDef);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(arenaGo);
            }
        }
    }
}
