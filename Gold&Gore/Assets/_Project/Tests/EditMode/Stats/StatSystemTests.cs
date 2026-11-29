using System;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Stats;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.Stats
{
    [TestFixture]
    public sealed class StatSystemTests
    {
        [Test]
        public void RuntimeStatBlock_InitializesAllTenDefaultStats()
        {
            var stats = new RuntimeStatBlock();

            Assert.AreEqual(100f, stats.GetValue(StatType.Health), 0.001f);
            Assert.AreEqual(10f, stats.GetValue(StatType.Armor), 0.001f);
            Assert.AreEqual(20f, stats.GetValue(StatType.Damage), 0.001f);
            Assert.AreEqual(0f, stats.GetValue(StatType.ArmorPenetration), 0.001f);
            Assert.AreEqual(1f, stats.GetValue(StatType.AttackSpeed), 0.001f);
            Assert.AreEqual(0.05f, stats.GetValue(StatType.CriticalChance), 0.001f);
            Assert.AreEqual(1.5f, stats.GetValue(StatType.CriticalDamage), 0.001f);
            Assert.AreEqual(6f, stats.GetValue(StatType.MovementSpeed), 0.001f);
            Assert.AreEqual(0f, stats.GetValue(StatType.LifeSteal), 0.001f);
            Assert.AreEqual(1.5f, stats.GetValue(StatType.HealthRegeneration), 0.001f);
            Assert.AreEqual(1.0f, stats.GetValue(StatType.GoldMultiplier), 0.001f);
        }

        [Test]
        public void RuntimeStatBlock_EvaluatesModifiersInDeterministicOrder_FlatThenAdditivePercentThenMultiplicative()
        {
            // Base Damage = 20
            // +5 Flat -> 25
            // +50% AdditivePercent (0.20 + 0.30) -> 25 * 1.5 = 37.5
            // x2 Multiplicative -> 37.5 * 2 = 75
            var stats = new RuntimeStatBlock();

            stats.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.Multiplicative, 2f));
            stats.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.AdditivePercent, 0.20f));
            stats.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.Flat, 5f));
            stats.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.AdditivePercent, 0.30f));

            Assert.AreEqual(75f, stats.GetValue(StatType.Damage), 0.001f);
        }

        [Test]
        public void RuntimeStatBlock_DoesNotMutateSharedScriptableObjectDefinition()
        {
            EntityStatsDefinition sharedDef = EntityStatsDefinition.CreateRuntimeDefault();
            try
            {
                float originalBaseDamage = sharedDef.GetEntry(StatType.Damage).BaseValue;
                var runtimeA = new RuntimeStatBlock(sharedDef);
                var runtimeB = new RuntimeStatBlock(sharedDef);

                runtimeA.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.Flat, 50f));
                runtimeA.SetBaseValue(StatType.Damage, 30f);

                Assert.AreEqual(80f, runtimeA.GetValue(StatType.Damage), 0.001f);
                Assert.AreEqual(originalBaseDamage, runtimeB.GetValue(StatType.Damage), 0.001f);
                Assert.AreEqual(originalBaseDamage, sharedDef.GetEntry(StatType.Damage).BaseValue, 0.001f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sharedDef);
            }
        }

        [Test]
        public void RuntimeStatBlock_StackingPolicies_WorkAsExpected()
        {
            var stats = new RuntimeStatBlock();
            object source = new object();

            // ReplaceSource replaces previous modifier from same source
            stats.AddModifier(new StatModifier(StatType.Armor, StatModifierOperation.Flat, 10f, source, null, StatStackingPolicy.ReplaceSource));
            Assert.AreEqual(20f, stats.GetValue(StatType.Armor), 0.001f);

            stats.AddModifier(new StatModifier(StatType.Armor, StatModifierOperation.Flat, 25f, source, null, StatStackingPolicy.ReplaceSource));
            Assert.AreEqual(35f, stats.GetValue(StatType.Armor), 0.001f);
            Assert.AreEqual(1, stats.GetModifiers(StatType.Armor).Count);

            // RefreshDuration resets duration and updates value on existing modifier from same source
            object buffSource = new object();
            stats.AddModifier(new StatModifier(StatType.MovementSpeed, StatModifierOperation.Flat, 2f, buffSource, 5f, StatStackingPolicy.RefreshDuration));
            stats.Tick(3f);
            Assert.AreEqual(8f, stats.GetValue(StatType.MovementSpeed), 0.001f);

            stats.AddModifier(new StatModifier(StatType.MovementSpeed, StatModifierOperation.Flat, 4f, buffSource, 5f, StatStackingPolicy.RefreshDuration));
            Assert.AreEqual(10f, stats.GetValue(StatType.MovementSpeed), 0.001f);

            stats.Tick(3f); // Would have expired original 5s if not refreshed
            Assert.AreEqual(10f, stats.GetValue(StatType.MovementSpeed), 0.001f);

            stats.Tick(2.5f); // Now expires
            Assert.AreEqual(6f, stats.GetValue(StatType.MovementSpeed), 0.001f);
        }

        [Test]
        public void RuntimeStatBlock_RemovalAndClamping_EnforceSafeBounds()
        {
            var stats = new RuntimeStatBlock();

            // Extreme negative roll on AttackSpeed clamps to 0.1f (never zero or negative)
            Guid penaltyId = stats.AddModifier(new StatModifier(StatType.AttackSpeed, StatModifierOperation.Flat, -999f));
            Assert.AreEqual(0.1f, stats.GetValue(StatType.AttackSpeed), 0.0001f);
            Assert.IsTrue(stats.IsAtMinCap(StatType.AttackSpeed));

            // Removing penalty restores base attack speed (1.0f)
            Assert.IsTrue(stats.RemoveModifier(penaltyId));
            Assert.AreEqual(1f, stats.GetValue(StatType.AttackSpeed), 0.0001f);

            // CriticalChance clamps to [0, 1]
            stats.AddModifier(new StatModifier(StatType.CriticalChance, StatModifierOperation.Flat, 5f));
            Assert.AreEqual(1f, stats.GetValue(StatType.CriticalChance), 0.0001f);
            Assert.IsTrue(stats.IsAtMaxCap(StatType.CriticalChance));
        }

        [Test]
        public void RuntimeStatBlock_DisallowBelowBaseValue_ClampsAtBaseValue()
        {
            EntityStatsDefinition def = EntityStatsDefinition.CreateRuntimeDefault(allowBelowBase: false);
            try
            {
                var stats = new RuntimeStatBlock(def);
                stats.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.Flat, -10f));

                Assert.AreEqual(20f, stats.GetValue(StatType.Damage), 0.001f);
                Assert.IsTrue(stats.IsAtMinCap(StatType.Damage));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(def);
            }
        }

        [Test]
        public void HealthComponent_MaxHealthChanges_AndRegeneration_AndSingleDeathEvent()
        {
            var go = new GameObject("TestEntity");
            try
            {
                var runState = go.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var health = go.AddComponent<HealthComponent>();
                var stats = new RuntimeStatBlock();
                health.Initialize(stats, runState, healOnMaxHealthIncrease: false);

                Assert.AreEqual(100f, health.CurrentHealth, 0.001f);
                Assert.AreEqual(100f, health.MaxHealth, 0.001f);

                // Take 40 damage -> 60/100
                float dealt = health.ApplyDamage(40f);
                Assert.AreEqual(40f, dealt, 0.001f);
                Assert.AreEqual(60f, health.CurrentHealth, 0.001f);

                // Increase MaxHealth by +50 -> 60/150 (does not heal automatically by default)
                Guid maxHpMod = stats.AddModifier(new StatModifier(StatType.Health, StatModifierOperation.Flat, 50f));
                Assert.AreEqual(150f, health.MaxHealth, 0.001f);
                Assert.AreEqual(60f, health.CurrentHealth, 0.001f);

                // Reduce MaxHealth to 50 -> CurrentHealth clamps down to 50
                stats.RemoveModifier(maxHpMod);
                stats.AddModifier(new StatModifier(StatType.Health, StatModifierOperation.Flat, -50f));
                Assert.AreEqual(50f, health.MaxHealth, 0.001f);
                Assert.AreEqual(50f, health.CurrentHealth, 0.001f);

                // Damage by 20 -> 30/50, then test HealthRegeneration (base 1.5 + 3.5 mod = 5 HP/s for 2s = +10 HP -> 40/50)
                health.ApplyDamage(20f);
                stats.AddModifier(new StatModifier(StatType.HealthRegeneration, StatModifierOperation.Flat, 3.5f));
                health.TickRegeneration(2f);
                Assert.AreEqual(40f, health.CurrentHealth, 0.001f);

                // Regeneration and damage are gated when RunState is Paused or Intermission
                runState.TryPause();
                health.TickRegeneration(2f);
                Assert.AreEqual(40f, health.CurrentHealth, 0.001f);
                Assert.AreEqual(0f, health.ApplyDamage(10f), 0.001f);

                // Resume and test lethal damage fires Died event exactly once
                runState.TryResume();
                int diedCount = 0;
                health.Died += _ => diedCount++;

                health.ApplyDamage(100f);
                health.ApplyDamage(50f);

                Assert.IsFalse(health.IsAlive);
                Assert.AreEqual(0f, health.CurrentHealth, 0.001f);
                Assert.AreEqual(1, diedCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
