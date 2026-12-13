using System.Collections.Generic;
using GoldAndGore.Allies;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Enemies;
using GoldAndGore.Enemies.AI;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.Enemies
{
    [TestFixture]
    public sealed class TacticalAIAndWeatherTests
    {
        [Test]
        public void EnemyCombatDirector_EnforcesAttackTokenLimit_AndAssignsRoleBiasedRingSlots()
        {
            var rootGo = new GameObject("DirectorTestRoot");
            var playerGo = new GameObject("Player");
            var e1Go = new GameObject("Peasant1");
            var e2Go = new GameObject("Peasant2");
            var e3Go = new GameObject("FastSkirmisher");
            var tankGo = new GameObject("TankBrute");
            var bossGo = new GameObject("BossKing");

            EnemyDefinition basicDef = EnemyDefinition.CreateRuntimeDefault("basic", "Peasant", EnemyArchetypeCategory.Basic);
            EnemyDefinition fastDef = EnemyDefinition.CreateRuntimeDefault("fast", "Fast", EnemyArchetypeCategory.Fast);
            EnemyDefinition tankDef = EnemyDefinition.CreateRuntimeDefault("tank", "Tank", EnemyArchetypeCategory.Tank);
            EnemyDefinition bossDef = EnemyDefinition.CreateRuntimeDefault("boss", "Boss", EnemyArchetypeCategory.Boss);

            try
            {
                playerGo.transform.position = Vector3.zero;
                playerGo.transform.forward = Vector3.forward;

                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Team = CombatTeam.Player;
                playerHealth.Initialize(new RuntimeStatBlock());

                var director = rootGo.AddComponent<EnemyCombatDirector>();
                director.Initialize(playerGo.transform, playerHealth);
                director.ResetForNewWave(1); // Wave 1 -> 2 melee tokens

                var e1 = e1Go.AddComponent<EnemyActor>();
                var e2 = e2Go.AddComponent<EnemyActor>();
                var e3 = e3Go.AddComponent<EnemyActor>();
                var tank = tankGo.AddComponent<EnemyActor>();
                var boss = bossGo.AddComponent<EnemyActor>();

                e1.InitializeForSpawn(basicDef, EnemyWaveScaleMultipliers.WaveOne, playerGo.transform, playerHealth, combatDirector: director);
                e2.InitializeForSpawn(basicDef, EnemyWaveScaleMultipliers.WaveOne, playerGo.transform, playerHealth, combatDirector: director);
                e3.InitializeForSpawn(fastDef, EnemyWaveScaleMultipliers.WaveOne, playerGo.transform, playerHealth, combatDirector: director);
                tank.InitializeForSpawn(tankDef, EnemyWaveScaleMultipliers.WaveOne, playerGo.transform, playerHealth, combatDirector: director);
                boss.InitializeForSpawn(bossDef, EnemyWaveScaleMultipliers.WaveOne, playerGo.transform, playerHealth, combatDirector: director);

                // Attack Token cap: first 2 melee enemies succeed, 3rd is denied until one releases; Boss has its own token!
                Assert.IsTrue(director.TryAcquireAttackToken(e1));
                Assert.IsTrue(director.TryAcquireAttackToken(e2));
                Assert.IsFalse(director.TryAcquireAttackToken(e3), "3rd standard melee enemy should wait while 2 tokens are active.");
                Assert.IsTrue(director.TryAcquireAttackToken(boss), "Boss should have a dedicated Boss Token.");

                director.ReleaseAttackToken(e1);
                Assert.IsTrue(director.TryAcquireAttackToken(e3), "Waiting enemy should acquire token once released.");

                // Role-biased Ring Slots: Tank prefers frontal slot (z > 0), Fast skirmisher prefers rear blind-spot (z < 0)
                tankGo.transform.position = new Vector3(0.5f, 0f, 0f);
                e3Go.transform.position = new Vector3(-0.5f, 0f, 0f);

                Vector3 tankSlot = director.AcquireTacticalRingPosition(tank, playerGo.transform, useInnerRing: true, preferFrontVanguard: true);
                Vector3 fastSlot = director.AcquireTacticalRingPosition(e3, playerGo.transform, useInnerRing: false, preferRearFlank: true);

                Assert.Greater(tankSlot.z, 0f, "Tank vanguard should claim a frontal slot in front of the player.");
                Assert.Less(fastSlot.z, 0f, "Fast skirmisher should claim a flanking/rear blind-spot slot behind the player.");
            }
            finally
            {
                Object.DestroyImmediate(bossDef);
                Object.DestroyImmediate(tankDef);
                Object.DestroyImmediate(fastDef);
                Object.DestroyImmediate(basicDef);
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(tankGo);
                Object.DestroyImmediate(e3Go);
                Object.DestroyImmediate(e2Go);
                Object.DestroyImmediate(e1Go);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void EnemyThreatTable_SwitchesTargetToAllyWhenAllyDealsHighThreat_AndDecaysBackToPlayer()
        {
            var playerGo = new GameObject("Player");
            var allyGo = new GameObject("Ally");

            try
            {
                playerGo.transform.position = new Vector3(0f, 0f, 8f);
                allyGo.transform.position = new Vector3(0f, 0f, 4f);

                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Team = CombatTeam.Player;
                playerHealth.Initialize(new RuntimeStatBlock());

                var allyHealth = allyGo.AddComponent<HealthComponent>();
                allyHealth.Team = CombatTeam.Player;
                allyHealth.Initialize(new RuntimeStatBlock());
                var allyActor = allyGo.AddComponent<AllyActor>();

                var candidates = new List<ThreatTargetCandidate>
                {
                    new ThreatTargetCandidate(playerGo.transform, playerHealth, isPlayer: true),
                    new ThreatTargetCandidate(allyGo.transform, allyHealth, isPlayer: false)
                };

                var threatTable = new EnemyThreatTable();

                // Ally deals heavy peel damage -> threat table switches target to Ally
                threatTable.RecordDamageThreat(allyActor, 45f);
                ThreatTargetCandidate chosen = threatTable.SelectBestTarget(Vector3.zero, candidates, weatherVisibilityMultiplier: 1f, checkLineOfSight: false);
                Assert.AreSame(allyHealth, chosen.Damageable, "Enemy should switch aggro to the ally dealing heavy damage.");

                // After threat decays and player stands closer, enemy switches back to the player
                threatTable.TickDecay(15f);
                playerGo.transform.position = new Vector3(0f, 0f, 1.5f);
                allyGo.transform.position = new Vector3(0f, 0f, 12f);

                ThreatTargetCandidate switchedBack = threatTable.SelectBestTarget(Vector3.zero, candidates, weatherVisibilityMultiplier: 1f, checkLineOfSight: false);
                Assert.AreSame(playerHealth, switchedBack.Damageable, "After threat decays and player closes in, enemy should target player again.");
            }
            finally
            {
                Object.DestroyImmediate(allyGo);
                Object.DestroyImmediate(playerGo);
            }
        }

        [Test]
        public void EnemyUtilityBrain_ProducesDistinctArchetypeBehaviorsForAllFiveRoles()
        {
            // 1. Fast Skirmisher disengages/strafes right after landing a hit
            var fastCtx = new EnemyUtilityContext(
                category: EnemyArchetypeCategory.Fast,
                distanceToTarget: 1.8f,
                attackRange: 1.85f,
                healthRatio01: 1f,
                hasAttackToken: false,
                hasCombatDirector: true,
                nearbyAllyCount: 1,
                isPlayerAttacking: false,
                specialCooldownReady: true,
                justFinishedAttack: true,
                isBossEnragedPhaseTwo: false,
                currentIntent: EnemyTacticalIntent.DirectEngage);
            Assert.AreEqual(EnemyTacticalIntent.DisengageStrafe, EnemyUtilityBrain.Evaluate(in fastCtx).Intent);

            // 2. Tank Brute raises Iron Guard when player attacks nearby
            var tankCtx = new EnemyUtilityContext(
                category: EnemyArchetypeCategory.Tank,
                distanceToTarget: 2.5f,
                attackRange: 1.85f,
                healthRatio01: 0.9f,
                hasAttackToken: true,
                hasCombatDirector: true,
                nearbyAllyCount: 1,
                isPlayerAttacking: true,
                specialCooldownReady: true,
                justFinishedAttack: false,
                isBossEnragedPhaseTwo: false,
                currentIntent: EnemyTacticalIntent.DirectEngage);
            Assert.AreEqual(EnemyTacticalIntent.GuardStance, EnemyUtilityBrain.Evaluate(in tankCtx).Intent);

            // 3. Elite Queen triggers Royal Rally when 2+ subordinate enemies are nearby
            var eliteCtx = new EnemyUtilityContext(
                category: EnemyArchetypeCategory.Elite,
                distanceToTarget: 7.5f,
                attackRange: 1.85f,
                healthRatio01: 1f,
                hasAttackToken: false,
                hasCombatDirector: true,
                nearbyAllyCount: 3,
                isPlayerAttacking: false,
                specialCooldownReady: true,
                justFinishedAttack: false,
                isBossEnragedPhaseTwo: false,
                currentIntent: EnemyTacticalIntent.CommanderStandoff);
            Assert.AreEqual(EnemyTacticalIntent.RoyalRally, EnemyUtilityBrain.Evaluate(in eliteCtx).Intent);

            // 4. Boss King uses Bull Charge at mid-long range (Phase 1)
            var bossChargeCtx = new EnemyUtilityContext(
                category: EnemyArchetypeCategory.Boss,
                distanceToTarget: 10.5f,
                attackRange: 2.0f,
                healthRatio01: 0.85f,
                hasAttackToken: true,
                hasCombatDirector: true,
                nearbyAllyCount: 0,
                isPlayerAttacking: false,
                specialCooldownReady: true,
                justFinishedAttack: false,
                isBossEnragedPhaseTwo: false,
                currentIntent: EnemyTacticalIntent.DirectEngage);
            Assert.AreEqual(EnemyTacticalIntent.BossCharge, EnemyUtilityBrain.Evaluate(in bossChargeCtx).Intent);

            // 5. Boss King uses AoE Ground Slam at close range in Enraged Phase 2
            var bossSlamCtx = new EnemyUtilityContext(
                category: EnemyArchetypeCategory.Boss,
                distanceToTarget: 3.0f,
                attackRange: 2.0f,
                healthRatio01: 0.45f,
                hasAttackToken: true,
                hasCombatDirector: true,
                nearbyAllyCount: 0,
                isPlayerAttacking: false,
                specialCooldownReady: true,
                justFinishedAttack: false,
                isBossEnragedPhaseTwo: true,
                currentIntent: EnemyTacticalIntent.DirectEngage);
            Assert.AreEqual(EnemyTacticalIntent.BossGroundSlam, EnemyUtilityBrain.Evaluate(in bossSlamCtx).Intent);
        }

        [Test]
        public void EliteRoyalRallyAndBossPhaseTwo_ApplyStatModifiersCorrectly()
        {
            var rootGo = new GameObject("PhaseBRuntimeRoot");
            var playerGo = new GameObject("Player");
            var queenGo = new GameObject("Queen");
            var peasantGo = new GameObject("Peasant");
            var bossGo = new GameObject("Boss");

            EnemyDefinition queenDef = EnemyDefinition.CreateRuntimeDefault("queen", "Crimson Queen", EnemyArchetypeCategory.Elite);
            EnemyDefinition peasantDef = EnemyDefinition.CreateRuntimeDefault("peasant", "Peasant", EnemyArchetypeCategory.Basic);
            EnemyDefinition bossDef = EnemyDefinition.CreateRuntimeDefault("king", "Usurper King", EnemyArchetypeCategory.Boss, baseHealth: 200f);

            try
            {
                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Initialize(new RuntimeStatBlock());

                var director = rootGo.AddComponent<EnemyCombatDirector>();
                director.Initialize(playerGo.transform, playerHealth);

                var queen = queenGo.AddComponent<EnemyActor>();
                var peasant = peasantGo.AddComponent<EnemyActor>();
                var boss = bossGo.AddComponent<EnemyActor>();

                queen.InitializeForSpawn(queenDef, EnemyWaveScaleMultipliers.WaveOne, playerGo.transform, playerHealth, combatDirector: director);
                peasant.InitializeForSpawn(peasantDef, EnemyWaveScaleMultipliers.WaveOne, playerGo.transform, playerHealth, combatDirector: director);
                boss.InitializeForSpawn(bossDef, EnemyWaveScaleMultipliers.WaveOne, playerGo.transform, playerHealth, combatDirector: director);

                float peasantSpeedBefore = peasant.Stats.GetValue(StatType.MovementSpeed);
                int buffed = director.ApplyRoyalRallyBuff(queen, radius: 10f, durationSeconds: 5f);
                Assert.GreaterOrEqual(buffed, 2);
                Assert.Greater(peasant.Stats.GetValue(StatType.MovementSpeed), peasantSpeedBefore);

                // Drop Boss below 60% HP -> transitions to Enraged Phase II with boosted attack & move speed
                float bossSpeedBefore = boss.Stats.GetValue(StatType.MovementSpeed);
                Assert.IsFalse(boss.IsBossEnragedPhaseTwo);
                boss.Health.ApplyDamage(100f); // 200 -> 100 (50% <= 60%)
                boss.TickAI(0.05f);
                Assert.IsTrue(boss.IsBossEnragedPhaseTwo);
                Assert.Greater(boss.Stats.GetValue(StatType.MovementSpeed), bossSpeedBefore);
            }
            finally
            {
                Object.DestroyImmediate(bossDef);
                Object.DestroyImmediate(peasantDef);
                Object.DestroyImmediate(queenDef);
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(peasantGo);
                Object.DestroyImmediate(queenGo);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void ArenaWeatherController_SwitchesWeatherPresets_DetectsIndoorRoof_AndUpdatesDirectorVisibility()
        {
            var rootGo = new GameObject("WeatherTestRoot");
            var playerGo = new GameObject("Player");
            var roofGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roofGo.name = "GuildHallRoof";

            try
            {
                playerGo.transform.position = Vector3.zero;
                roofGo.transform.position = new Vector3(0f, 4.0f, 0f);
                roofGo.transform.localScale = new Vector3(8f, 0.4f, 8f);
                Physics.SyncTransforms();

                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Initialize(new RuntimeStatBlock());

                var atmosphere = rootGo.AddComponent<ArenaAtmosphereController>();
                atmosphere.Initialize(null, null, null, playerGo.transform);

                var director = rootGo.AddComponent<EnemyCombatDirector>();
                director.Initialize(playerGo.transform, playerHealth);

                var weather = rootGo.AddComponent<ArenaWeatherController>();
                weather.Initialize(null, null, atmosphere, playerGo.transform, director);

                Assert.AreEqual(ArenaWeatherType.ClearMist, weather.CurrentWeather);
                Assert.IsNotNull(weather.RainParticleSystem);
                Assert.IsTrue(weather.RainParticleSystem.collision.enabled, "Rain should collide with roofs so it never falls indoors.");
                Assert.AreEqual(1.0f, director.WeatherVisibilityMultiplier, 0.001f);

                // Boss wave always selects BossEmberStorm
                Assert.AreEqual(ArenaWeatherType.BossEmberStorm, ArenaWeatherController.SelectWeatherForWave(10, isBossWave: true));

                // Switching to Rainstorm reduces EnemyCombatDirector perception visibility and ticks indoor roof detection
                weather.SetWeather(ArenaWeatherType.Rainstorm, immediate: true);
                weather.TickWeather(0.3f);
                Assert.AreEqual(ArenaWeatherType.Rainstorm, weather.CurrentWeather);
                Assert.Less(director.WeatherVisibilityMultiplier, 0.90f);
                Assert.IsTrue(weather.IsPlayerIndoors, "Overhead roof collider should mark player as sheltered indoors.");
            }
            finally
            {
                Object.DestroyImmediate(roofGo);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(rootGo);
            }
        }
    }
}
