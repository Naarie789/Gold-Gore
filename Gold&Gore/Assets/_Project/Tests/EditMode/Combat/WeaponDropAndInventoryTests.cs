using System.Collections.Generic;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Enemies;
using GoldAndGore.Gambling;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.Combat
{
    [TestFixture]
    public sealed class WeaponDropAndInventoryTests
    {
        private sealed class FixedRandomSource : IRandomSource
        {
            private readonly float _next01;
            private readonly float _rangeRatio;

            public FixedRandomSource(float next01, float rangeRatio = 0.5f)
            {
                _next01 = next01;
                _rangeRatio = rangeRatio;
            }

            public float NextFloat01() => _next01;
            public float Range(float minInclusive, float maxInclusive) => Mathf.Lerp(minInclusive, maxInclusive, _rangeRatio);
            public int Range(int minInclusive, int maxExclusive) => minInclusive;
        }

        [Test]
        public void WeaponDropConfig_ScalesDropChance_RareOnEarlyMobs_HighOnBossesAndLateWaves()
        {
            WeaponDropConfig config = WeaponDropConfig.CreateRuntimeDefault();
            try
            {
                float wave1Mob = config.CalculateDropChance(EnemyArchetypeCategory.Basic, 1);
                float wave50Mob = config.CalculateDropChance(EnemyArchetypeCategory.Basic, 50);
                float wave10Elite = config.CalculateDropChance(EnemyArchetypeCategory.Elite, 10);
                float wave10Boss = config.CalculateDropChance(EnemyArchetypeCategory.Boss, 10);

                Assert.Less(wave1Mob, 0.03f, "Early basic mob drop chance should be very rare.");
                Assert.Greater(wave50Mob, wave1Mob * 5f, "Late wave drop chance should be significantly higher.");
                Assert.Greater(wave10Elite, config.CalculateDropChance(EnemyArchetypeCategory.Basic, 10));
                Assert.GreaterOrEqual(wave10Boss, 0.80f, "Bosses should have a very good drop chance.");
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void WeaponInstance_ScalesStatsWithWaveLevel_AndComputesRarityWaveSellValue()
        {
            WeaponDefinition def = WeaponDefinition.CreateRuntimeDefault(
                "Raider's Falchion",
                bonusBaseDamage: 20f,
                rarity: WeaponRarity.Rare);
            try
            {
                var lv1 = new WeaponInstance(def, level: 1, acquiredWave: 1);
                var lv25 = new WeaponInstance(def, level: 25, acquiredWave: 25);

                Assert.AreEqual(20f, lv1.ScaledBonusBaseDamage, 0.01f);
                Assert.Greater(lv25.ScaledBonusBaseDamage, lv1.ScaledBonusBaseDamage * 2f);
                Assert.Greater(lv25.ScaledDamageMultiplier, lv1.ScaledDamageMultiplier);
                Assert.Greater(lv25.CalculateSellValue(25), lv1.CalculateSellValue(25));
            }
            finally
            {
                Object.DestroyImmediate(def);
            }
        }

        [Test]
        public void PlayerWeaponInventory_AllowsIndefiniteDuplicates_GatesSwitchingAndSellingToIntermission()
        {
            var go = new GameObject("InventoryTest");
            WeaponDefinition starter = WeaponDefinition.CreateRuntimeDefault("Starter Sword", rarity: WeaponRarity.Common);
            WeaponDefinition poleaxe = WeaponDefinition.CreateRuntimeDefault("Godslayer Poleaxe", rarity: WeaponRarity.Legendary);

            try
            {
                var runState = go.AddComponent<RunStateController>();
                runState.Initialize(RunState.Playing);

                var controller = go.AddComponent<MeleeWeaponController>();
                controller.Initialize(new GoldAndGore.Stats.RuntimeStatBlock(), null, null, runState, starter);

                var wallet = new GoldWallet(0);
                var inventory = new PlayerWeaponInventory(controller, starter, runState);
                Assert.AreEqual(1, inventory.OwnedCount);
                Assert.AreSame(starter, controller.EquippedWeapon);

                // Drop same weapon at two different waves -> both kept as separate leveled instances
                WeaponInstance lv5Poleaxe = inventory.AddDroppedWeapon(poleaxe, waveNumber: 5);
                WeaponInstance lv25Poleaxe = inventory.AddDroppedWeapon(poleaxe, waveNumber: 25);
                Assert.AreEqual(3, inventory.OwnedCount);
                Assert.AreEqual(5, lv5Poleaxe.Level);
                Assert.AreEqual(25, lv25Poleaxe.Level);

                // Switching and selling blocked during active combat
                Assert.IsFalse(inventory.TryEquipWeapon(lv25Poleaxe));
                Assert.IsFalse(inventory.TrySellWeapon(lv5Poleaxe, 25, wallet, out _));

                // Enter Intermission -> equip Lv.25 Poleaxe, then sell Lv.5 Poleaxe for gold
                runState.TrySetState(RunState.Intermission);
                Assert.IsTrue(inventory.TryEquipWeapon(lv25Poleaxe));
                Assert.AreSame(lv25Poleaxe, controller.EquippedWeaponInstance);

                // Cannot sell currently equipped weapon
                Assert.IsFalse(inventory.TrySellWeapon(lv25Poleaxe, 25, wallet, out _));

                // Selling unequipped weapon removes it and awards gold
                Assert.IsTrue(inventory.TrySellWeapon(lv5Poleaxe, 25, wallet, out int goldEarned));
                Assert.Greater(goldEarned, 0);
                Assert.AreEqual(goldEarned, wallet.CurrentGold);
                Assert.AreEqual(2, inventory.OwnedCount);

                // Resetting run restores only starter weapon
                inventory.ResetToStarter(starter);
                Assert.AreEqual(1, inventory.OwnedCount);
                Assert.AreSame(starter, controller.EquippedWeapon);
            }
            finally
            {
                Object.DestroyImmediate(starter);
                Object.DestroyImmediate(poleaxe);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WeaponDropService_DropsIndefinitelyWithWaveLevel()
        {
            var go = new GameObject("DropServiceTest");
            WeaponDefinition starter = WeaponDefinition.CreateRuntimeDefault("Starter");
            WeaponDefinition dropA = WeaponDefinition.CreateRuntimeDefault("Falchion", rarity: WeaponRarity.Common);
            WeaponDropConfig config = WeaponDropConfig.CreateRuntimeDefault(new List<WeaponDefinition> { dropA });

            try
            {
                var controller = go.AddComponent<MeleeWeaponController>();
                controller.Initialize(new GoldAndGore.Stats.RuntimeStatBlock(), null, null, null, starter);

                var inventory = new PlayerWeaponInventory(controller, starter);
                var service = new WeaponDropService(config, inventory, new FixedRandomSource(next01: 0.001f, rangeRatio: 0.1f));

                WeaponDropOutcome first = service.RollDropForEnemyKill(EnemyArchetypeCategory.Boss, waveNumber: 10);
                WeaponDropOutcome second = service.RollDropForEnemyKill(EnemyArchetypeCategory.Boss, waveNumber: 30);

                Assert.IsTrue(first.DroppedWeapon);
                Assert.IsTrue(second.DroppedWeapon);
                Assert.AreEqual(10, first.WeaponInstance.Level);
                Assert.AreEqual(30, second.WeaponInstance.Level);
                Assert.AreEqual(3, inventory.OwnedCount);
            }
            finally
            {
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(starter);
                Object.DestroyImmediate(dropA);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GamblingConfig_Wave25CostStaysAffordable_AndLateWaveStatGainsScaleUp()
        {
            GamblingConfig config = GamblingConfig.CreateRuntimeDefault(requireIntermissionState: false);
            try
            {
                int costAtRoll0 = config.CalculateGambleCost(0);
                int costAtRoll100 = config.CalculateGambleCost(100); // ~Wave 25 at 4 rolls/wave
                int costAtRoll200 = config.CalculateGambleCost(200); // ~Wave 50 at 4 rolls/wave

                Assert.AreEqual(10, costAtRoll0);
                Assert.Less(costAtRoll100, 900, "Wave 25 gamble cost must stay affordable for multiple rolls.");
                Assert.Less(costAtRoll200, 2500, "Wave 50 gamble cost must remain sustainable.");

                Assert.AreEqual(1f, config.GetWaveStatGainMultiplier(1), 0.001f);
                Assert.Greater(config.GetWaveStatGainMultiplier(25), 1.5f);
                Assert.Greater(config.GetWaveStatGainMultiplier(50), 2.0f);
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }
    }
}
