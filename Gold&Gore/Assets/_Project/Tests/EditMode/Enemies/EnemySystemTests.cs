using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Enemies;
using GoldAndGore.Stats;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.Enemies
{
    [TestFixture]
    public sealed class EnemySystemTests
    {
        [Test]
        public void EnemyRuntimeStatsFactory_ScalesRuntimeStatsWithoutMutatingSharedDefinition()
        {
            EnemyDefinition sharedDef = EnemyDefinition.CreateRuntimeDefault(
                archetypeId: "peasant_1",
                baseHealth: 50f,
                baseDamage: 10f,
                baseArmor: 5f,
                baseGoldReward: 12);

            try
            {
                var wave10Scaling = new EnemyWaveScaleMultipliers(
                    waveNumber: 10,
                    healthMultiplier: 2.5f,
                    damageMultiplier: 1.8f,
                    flatArmorBonus: 15f,
                    movementSpeedMultiplier: 1.1f,
                    attackSpeedMultiplier: 1.2f,
                    goldRewardMultiplier: 2.0f);

                RuntimeStatBlock scaledStats = EnemyRuntimeStatsFactory.CreateRuntimeStats(sharedDef, wave10Scaling);
                int scaledGold = EnemyRuntimeStatsFactory.CalculateScaledGoldReward(sharedDef, wave10Scaling);

                Assert.AreEqual(125f, scaledStats.GetValue(StatType.Health), 0.001f);
                Assert.AreEqual(18f, scaledStats.GetValue(StatType.Damage), 0.001f);
                Assert.AreEqual(20f, scaledStats.GetValue(StatType.Armor), 0.001f);
                Assert.AreEqual(24, scaledGold);

                // Shared definition remains untouched
                Assert.AreEqual(50f, sharedDef.BaseHealth, 0.001f);
                Assert.AreEqual(10f, sharedDef.BaseDamage, 0.001f);
                Assert.AreEqual(5f, sharedDef.BaseArmor, 0.001f);
                Assert.AreEqual(12, sharedDef.BaseGoldReward);
            }
            finally
            {
                Object.DestroyImmediate(sharedDef);
            }
        }

        [Test]
        public void EnemyActor_ApproachesTarget_EntersWindupActiveRecovery_DealsDamageOncePerSwing_AndStopsOnPlayerDeath()
        {
            var playerGo = new GameObject("PlayerTarget");
            var enemyGo = new GameObject("Enemy");
            EnemyDefinition def = EnemyDefinition.CreateRuntimeDefault(
                baseHealth: 40f,
                baseDamage: 10f,
                baseMoveSpeed: 5f);

            try
            {
                var runState = playerGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var playerStats = new RuntimeStatBlock();
                playerStats.SetBaseValue(StatType.Health, 100f);
                playerStats.SetBaseValue(StatType.Armor, 0f);

                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Team = CombatTeam.Player;
                playerHealth.Initialize(playerStats, runState);

                playerGo.transform.position = Vector3.zero;
                enemyGo.transform.position = new Vector3(0f, 0f, 4f); // Outside 1.85m attack range

                var enemy = enemyGo.AddComponent<EnemyActor>();
                enemy.InitializeForSpawn(
                    def,
                    EnemyWaveScaleMultipliers.WaveOne,
                    playerGo.transform,
                    playerHealth,
                    new GoldWallet(0),
                    runState);

                Assert.AreEqual(EnemyAIState.Move, enemy.CurrentState);

                // Move for 0.6s at 5m/s -> moves 3m closer (from z=4 to z=1, within 1.85m attack range)
                enemy.TickAI(0.6f);
                enemy.TickAI(0.05f); // Next tick transitions Move -> AttackWindup
                Assert.AreEqual(EnemyAIState.AttackWindup, enemy.CurrentState);
                Assert.AreEqual(100f, playerHealth.CurrentHealth, 0.001f);

                // Complete wind-up (0.35s) -> enters AttackActive
                enemy.TickAI(0.36f);
                Assert.AreEqual(EnemyAIState.AttackActive, enemy.CurrentState);

                // Multiple ticks inside AttackActive deal damage AT MOST ONCE per swing
                enemy.TickAI(0.05f);
                Assert.AreEqual(90f, playerHealth.CurrentHealth, 0.001f);
                enemy.TickAI(0.05f);
                Assert.AreEqual(90f, playerHealth.CurrentHealth, 0.001f);

                // Finish AttackActive (total 0.15s) -> enters AttackRecover
                enemy.TickAI(0.06f);
                Assert.AreEqual(EnemyAIState.AttackRecover, enemy.CurrentState);

                // If player dies, enemy immediately transitions to Idle and stops attacking
                playerHealth.ApplyDamage(999f);
                enemy.TickAI(0.1f);
                Assert.AreEqual(EnemyAIState.Idle, enemy.CurrentState);
            }
            finally
            {
                Object.DestroyImmediate(def);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(enemyGo);
            }
        }

        [Test]
        public void EnemyActor_AwardsGoldExactlyOnceOnConfirmedDeath_NeverOnDespawn_AndResetsCleanlyFromPool()
        {
            var poolRoot = new GameObject("PoolRoot");
            var playerGo = new GameObject("Player");
            EnemyDefinition def = EnemyDefinition.CreateRuntimeDefault(
                archetypeId: "peasant_pool_test",
                baseHealth: 30f,
                baseGoldReward: 15);

            var pool = new EnemyPool(poolRoot.transform);

            try
            {
                var runState = playerGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);
                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Initialize(new RuntimeStatBlock(), runState);

                var wallet = new GoldWallet(startingGold: 0);

                // 1) Acquire enemy from pool, despawn without killing -> 0 gold awarded!
                EnemyActor enemy = pool.Acquire(def, Vector3.zero, Quaternion.identity);
                enemy.InitializeForSpawn(
                    def,
                    EnemyWaveScaleMultipliers.WaveOne,
                    playerGo.transform,
                    playerHealth,
                    wallet,
                    runState);

                enemy.DespawnToPool();
                pool.Release(enemy);
                Assert.AreEqual(0, wallet.CurrentGold);

                // 2) Re-acquire the pooled enemy, initialize for wave 2 (gold x2 = 30), boost player GoldMultiplier to 1.50x -> 45 gold!
                playerHealth.StatProvider.AddModifier(new StatModifier(StatType.GoldMultiplier, StatModifierOperation.Flat, 0.50f));
                Assert.AreEqual(1.50f, playerHealth.StatProvider.GetValue(StatType.GoldMultiplier), 0.001f);

                var wave2Scaling = new EnemyWaveScaleMultipliers(waveNumber: 2, goldRewardMultiplier: 2f);
                EnemyActor reused = pool.Acquire(def, Vector3.zero, Quaternion.identity);
                Assert.AreSame(enemy, reused);

                reused.InitializeForSpawn(
                    def,
                    wave2Scaling,
                    playerGo.transform,
                    playerHealth,
                    wallet,
                    runState);

                Assert.IsTrue(reused.IsAlive);
                Assert.AreEqual(30f, reused.Health.CurrentHealth, 0.001f);

                // Confirm kill -> awards 30 * 1.50 = 45 gold exactly once
                reused.Health.ApplyDamage(50f);
                reused.Health.ApplyDamage(50f); // Duplicate lethal damage must not award extra gold
                reused.DespawnToPool();          // Subsequent despawn must not award extra gold

                Assert.AreEqual(45, wallet.CurrentGold);
                pool.Release(reused);
            }
            finally
            {
                pool.ClearAndDestroyAll();
                Object.DestroyImmediate(def);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(poolRoot);
            }
        }

        [Test]
        public void EnemyActor_SteersAroundBlockingObstacleCollider()
        {
            var enemyGo = new GameObject("Enemy");
            var playerGo = new GameObject("Player");
            var obstacleGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacleGo.name = "WallObstacle";
            EnemyDefinition def = EnemyDefinition.CreateRuntimeDefault();

            try
            {
                enemyGo.transform.position = Vector3.zero;
                playerGo.transform.position = new Vector3(0f, 0f, 6f);

                // Place a blocking obstacle wall directly between enemy (z=0) and player (z=6) at z=1.3
                obstacleGo.transform.position = new Vector3(0f, 1f, 1.3f);
                obstacleGo.transform.localScale = new Vector3(1.2f, 2f, 0.5f);
                Physics.SyncTransforms();

                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Team = CombatTeam.Player;
                playerHealth.Initialize(new RuntimeStatBlock());

                var enemy = enemyGo.AddComponent<EnemyActor>();
                enemy.InitializeForSpawn(
                    def,
                    EnemyWaveScaleMultipliers.WaveOne,
                    playerGo.transform,
                    playerHealth);

                Vector3 desiredDir = Vector3.forward;
                Vector3 steeredDir = enemy.ComputeObstacleAvoidanceDirection(desiredDir);

                // Steered direction must deflect laterally around the wall (non-zero X component)
                Assert.Greater(Mathf.Abs(steeredDir.x), 0.1f);
            }
            finally
            {
                Object.DestroyImmediate(def);
                Object.DestroyImmediate(obstacleGo);
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(playerGo);
            }
        }
    }
}
