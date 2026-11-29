using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Stats;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.Combat
{
    [TestFixture]
    public sealed class CombatSystemTests
    {
        private sealed class FixedRandomSource : IRandomSource
        {
            private readonly float _value01;

            public FixedRandomSource(float value01)
            {
                _value01 = Mathf.Clamp01(value01);
            }

            public float NextFloat01() => _value01;
            public float Range(float minInclusive, float maxInclusive) => Mathf.Lerp(minInclusive, maxInclusive, _value01);
            public int Range(int minInclusive, int maxExclusive) => minInclusive;
        }

        [Test]
        public void DamageCalculator_ResolvesArmorAndArmorPenetrationAndCriticalHitsDeterministically()
        {
            var attackerStats = new RuntimeStatBlock();
            // Set Base Damage = 15, add +5 -> 20. Weapon bonus = +10 -> 30 total base.
            attackerStats.SetBaseValue(StatType.Damage, 15f);
            attackerStats.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.Flat, 5f));
            // Crit Chance = 0.50, Crit Damage = 2.0x
            attackerStats.SetBaseValue(StatType.CriticalChance, 0.50f);
            attackerStats.SetBaseValue(StatType.CriticalDamage, 2.0f);
            // Armor Penetration = 50% (0.5)
            attackerStats.SetBaseValue(StatType.ArmorPenetration, 0.50f);

            var weaponMod = new WeaponAttackModifier(bonusBaseDamage: 10f, damageMultiplier: 1f);

            // Roll 0.25 (< 0.50) -> Critical Hit!
            // Pre-mitigation = 30 * 2.0 = 60.
            // Target Armor = 200, 50% ArmorPen -> EffectiveArmor = 100.
            // Mitigation = 100 / (100 + 100) = 0.5 -> Post-mitigation = 30.
            var critCalc = new DamageCalculator(new FixedRandomSource(0.25f));
            DamageResult critResult = critCalc.ComputePreview(attackerStats, targetArmor: 200f, weaponModifier: weaponMod);

            Assert.IsTrue(critResult.IsCritical);
            Assert.AreEqual(60f, critResult.PreMitigationDamage, 0.001f);
            Assert.AreEqual(100f, critResult.EffectiveTargetArmor, 0.001f);
            Assert.AreEqual(0.5f, critResult.ArmorMitigationMultiplier, 0.001f);
            Assert.AreEqual(30f, critResult.PostMitigationDamage, 0.001f);

            // Roll 0.75 (>= 0.50) -> Non-critical Hit!
            // Pre-mitigation = 30, Post-mitigation = 15.
            var nonCritCalc = new DamageCalculator(new FixedRandomSource(0.75f));
            DamageResult nonCritResult = nonCritCalc.ComputePreview(attackerStats, targetArmor: 200f, weaponModifier: weaponMod);

            Assert.IsFalse(nonCritResult.IsCritical);
            Assert.AreEqual(30f, nonCritResult.PreMitigationDamage, 0.001f);
            Assert.AreEqual(15f, nonCritResult.PostMitigationDamage, 0.001f);
        }

        [Test]
        public void DamageCalculator_AppliesLifeStealFromActualDamageDealt_AndConfirmedKill()
        {
            var attackerGo = new GameObject("Attacker");
            var targetGo = new GameObject("Target");

            try
            {
                var attackerStats = new RuntimeStatBlock();
                attackerStats.SetBaseValue(StatType.Damage, 50f);
                attackerStats.SetBaseValue(StatType.CriticalChance, 0f);
                attackerStats.SetBaseValue(StatType.LifeSteal, 0.20f); // 20% life steal

                var attackerHealth = attackerGo.AddComponent<HealthComponent>();
                attackerHealth.Team = CombatTeam.Player;
                attackerHealth.Initialize(attackerStats);
                attackerHealth.ApplyDamage(40f); // CurrentHealth = 60/100

                var targetStats = new RuntimeStatBlock();
                targetStats.SetBaseValue(StatType.Health, 25f);
                targetStats.SetBaseValue(StatType.Armor, 0f);

                var targetHealth = targetGo.AddComponent<HealthComponent>();
                targetHealth.Team = CombatTeam.Enemy;
                targetHealth.Initialize(targetStats);

                var calc = new DamageCalculator(new FixedRandomSource(0.9f));
                // Attacker deals 50 post-mitigation damage to a 25 HP enemy.
                // Actual damage dealt = 25. 20% life steal of 25 = 5 HP healed (not 10 HP overkill).
                DamageResult result = calc.ResolveAttack(attackerStats, targetHealth, attackerHealth);

                Assert.AreEqual(50f, result.PostMitigationDamage, 0.001f);
                Assert.AreEqual(25f, result.ActualDamageDealt, 0.001f);
                Assert.IsTrue(result.KilledTarget);
                Assert.IsFalse(targetHealth.IsAlive);
                Assert.AreEqual(5f, result.LifeStealHealed, 0.001f);
                Assert.AreEqual(65f, attackerHealth.CurrentHealth, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(attackerGo);
                Object.DestroyImmediate(targetGo);
            }
        }

        [Test]
        public void MeleeWeaponController_EnforcesHitWindows_Cooldowns_AndSingleHitPerTargetPerSwing()
        {
            var rootGo = new GameObject("CombatRoot");
            var enemyGo = new GameObject("Enemy");
            WeaponDefinition weapon = WeaponDefinition.CreateRuntimeDefault(
                displayName: "TestSword",
                bonusBaseDamage: 15f,
                windupDuration: 0.10f,
                activeDuration: 0.20f,
                recoveryDuration: 0.10f,
                maxHitsPerTargetPerSwing: 1);

            try
            {
                var runState = rootGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var playerStats = new RuntimeStatBlock();
                playerStats.SetBaseValue(StatType.Damage, 10f);
                playerStats.SetBaseValue(StatType.CriticalChance, 0f);
                playerStats.SetBaseValue(StatType.AttackSpeed, 1f);

                var playerHealth = rootGo.AddComponent<HealthComponent>();
                playerHealth.Team = CombatTeam.Player;
                playerHealth.Initialize(playerStats, runState);

                var enemyStats = new RuntimeStatBlock();
                enemyStats.SetBaseValue(StatType.Health, 100f);
                enemyStats.SetBaseValue(StatType.Armor, 0f);

                var enemyHealth = enemyGo.AddComponent<HealthComponent>();
                enemyHealth.Team = CombatTeam.Enemy;
                enemyHealth.Initialize(enemyStats, runState);

                var weaponController = rootGo.AddComponent<MeleeWeaponController>();
                weaponController.Initialize(
                    playerStats,
                    playerHealth,
                    new DamageCalculator(new FixedRandomSource(0.99f)),
                    runState,
                    weapon);

                // Cannot hit while Idle
                Assert.AreEqual(MeleeAttackPhase.Idle, weaponController.CurrentPhase);
                Assert.IsFalse(weaponController.TryHitTarget(enemyHealth));

                // Start attack -> enters Windup
                Assert.IsTrue(weaponController.TryStartAttack());
                Assert.AreEqual(MeleeAttackPhase.Windup, weaponController.CurrentPhase);
                // Cannot start another attack while attacking
                Assert.IsFalse(weaponController.TryStartAttack());
                // Cannot hit during Windup
                Assert.IsFalse(weaponController.TryHitTarget(enemyHealth));

                // Advance into Active window (0.12s > 0.10s windup)
                weaponController.Tick(0.12f, performPhysicsQuery: false);
                Assert.AreEqual(MeleeAttackPhase.Active, weaponController.CurrentPhase);
                Assert.IsTrue(weaponController.IsHitWindowActive);

                // First hit on enemy succeeds (10 + 15 = 25 damage)
                Assert.IsTrue(weaponController.TryHitTarget(enemyHealth));
                Assert.AreEqual(75f, enemyHealth.CurrentHealth, 0.001f);

                // Second hit on the same enemy during the same swing is blocked (deduplicated)
                Assert.IsFalse(weaponController.TryHitTarget(enemyHealth));
                Assert.AreEqual(75f, enemyHealth.CurrentHealth, 0.001f);

                // Advance into Recovery phase (0.20s active elapsed)
                weaponController.Tick(0.20f, performPhysicsQuery: false);
                Assert.AreEqual(MeleeAttackPhase.Recovery, weaponController.CurrentPhase);
                Assert.IsFalse(weaponController.IsHitWindowActive);

                // Advance to completion (0.10s recovery elapsed) -> back to Idle
                weaponController.Tick(0.11f, performPhysicsQuery: false);
                Assert.AreEqual(MeleeAttackPhase.Idle, weaponController.CurrentPhase);

                // A new swing can now hit the same enemy again
                Assert.IsTrue(weaponController.TryStartAttack());
                weaponController.Tick(0.12f, performPhysicsQuery: false);
                Assert.IsTrue(weaponController.TryHitTarget(enemyHealth));
                Assert.AreEqual(50f, enemyHealth.CurrentHealth, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(weapon);
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(enemyGo);
            }
        }

        [Test]
        public void MeleeWeaponController_CancelsAttackOnOwnerDeathOrPause()
        {
            var rootGo = new GameObject("Player");
            WeaponDefinition weapon = WeaponDefinition.CreateRuntimeDefault();

            try
            {
                var runState = rootGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var playerStats = new RuntimeStatBlock();
                var playerHealth = rootGo.AddComponent<HealthComponent>();
                playerHealth.Initialize(playerStats, runState);

                var weaponController = rootGo.AddComponent<MeleeWeaponController>();
                weaponController.Initialize(playerStats, playerHealth, new DamageCalculator(), runState, weapon);

                Assert.IsTrue(weaponController.TryStartAttack());
                weaponController.Tick(0.15f, performPhysicsQuery: false);
                Assert.AreEqual(MeleeAttackPhase.Active, weaponController.CurrentPhase);

                // Transitioning to Intermission immediately cancels active attack and closes hit window
                runState.TrySetState(RunState.Intermission);
                Assert.AreEqual(MeleeAttackPhase.Idle, weaponController.CurrentPhase);
                Assert.IsFalse(weaponController.IsHitWindowActive);
                Assert.IsFalse(weaponController.TryStartAttack());
            }
            finally
            {
                Object.DestroyImmediate(weapon);
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void MeleeWeaponController_ParryNegatesEnemyAttack_AndStunsAttacker()
        {
            var playerGo = new GameObject("Player");
            var enemyGo = new GameObject("Enemy");
            WeaponDefinition weapon = WeaponDefinition.CreateRuntimeDefault();
            GoldAndGore.Enemies.EnemyDefinition enemyDef = GoldAndGore.Enemies.EnemyDefinition.CreateRuntimeDefault(
                baseHealth: 50f,
                baseDamage: 20f);

            try
            {
                var runState = playerGo.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var playerStats = new RuntimeStatBlock();
                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Team = CombatTeam.Player;
                playerHealth.Initialize(playerStats, runState);

                var weaponController = playerGo.AddComponent<MeleeWeaponController>();
                weaponController.Initialize(playerStats, playerHealth, new DamageCalculator(), runState, weapon);

                playerGo.transform.position = Vector3.zero;
                enemyGo.transform.position = new Vector3(0f, 0f, 1.2f); // Within 1.85m attack range

                var enemy = enemyGo.AddComponent<GoldAndGore.Enemies.EnemyActor>();
                enemy.InitializeForSpawn(
                    enemyDef,
                    GoldAndGore.Enemies.EnemyWaveScaleMultipliers.WaveOne,
                    playerGo.transform,
                    playerHealth,
                    null,
                    runState);

                // Enemy enters AttackWindup, then completes windup (0.36s) -> enters AttackActive
                enemy.TickAI(0.05f);
                Assert.AreEqual(GoldAndGore.Enemies.EnemyAIState.AttackWindup, enemy.CurrentState);

                // Player triggers Parry just before enemy strike lands!
                Assert.IsTrue(weaponController.TryStartParry());
                Assert.IsTrue(weaponController.IsParryWindowActive);

                // Enemy transitions into AttackActive and strikes while player is parrying
                enemy.TickAI(0.36f);
                enemy.TickAI(0.02f);

                // Player took 0 damage, enemy is Stunned, and player weapon returned to Idle for instant riposte
                Assert.AreEqual(100f, playerHealth.CurrentHealth, 0.001f);
                Assert.AreEqual(GoldAndGore.Enemies.EnemyAIState.Stunned, enemy.CurrentState);
                Assert.AreEqual(MeleeAttackPhase.Idle, weaponController.CurrentPhase);
            }
            finally
            {
                Object.DestroyImmediate(enemyDef);
                Object.DestroyImmediate(weapon);
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(playerGo);
            }
        }
    }
}
