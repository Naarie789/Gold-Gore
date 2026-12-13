using GoldAndGore.Allies;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Economy;
using GoldAndGore.Enemies;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoldAndGore.Tests.EditMode.Allies
{
    [TestFixture]
    public sealed class AllySystemTests
    {
        [Test]
        public void AllyManager_GrantsRecruitTokenOnlyAfterBossWave_AndEngagesSyncedAlly()
        {
            var rootGo = new GameObject("AllyManagerTestRoot");
            try
            {
                var bootstrapper = rootGo.AddComponent<ArenaRunBootstrapper>();
                bootstrapper.InitializeRun(startWaveOne: false, randomSource: new SystemRandomSource(1234));

                AllyManager allyManager = bootstrapper.AllyManager;
                Assert.IsNotNull(allyManager);
                Assert.AreEqual(0, allyManager.AvailableRecruitTokens);
                Assert.AreEqual(0, allyManager.ActiveAllyCount);
                Assert.IsFalse(allyManager.CanRecruitAllyNow);

                // Clearing a non-boss wave (Wave 1) should NOT grant an ally recruit token
                bootstrapper.WaveManager.StartWave(1);
                ClearActiveWave(bootstrapper.WaveManager);
                Assert.AreEqual(0, allyManager.AvailableRecruitTokens);
                Assert.IsFalse(allyManager.CanRecruitAllyNow);

                // Clearing a boss wave (Wave 10) grants 1 ally recruit token
                bootstrapper.WaveManager.StartWave(10);
                ClearActiveWave(bootstrapper.WaveManager);
                Assert.AreEqual(1, allyManager.AvailableRecruitTokens);
                Assert.IsTrue(allyManager.CanRecruitAllyNow);

                // Engaging the ally consumes the token and spawns a live companion on CombatTeam.Player
                bool engaged = allyManager.TryEngageNewAlly(out AllyActor ally);
                Assert.IsTrue(engaged);
                Assert.IsNotNull(ally);
                Assert.AreEqual(0, allyManager.AvailableRecruitTokens);
                Assert.AreEqual(1, allyManager.ActiveAllyCount);
                Assert.AreEqual(CombatTeam.Player, ally.Health.Team);
                Assert.IsTrue(ally.IsAlive);

                // Save and reload preserves recruited allies and pending recruit tokens
                allyManager.GrantBossWaveRecruitToken();
                Assert.AreEqual(1, allyManager.AvailableRecruitTokens);
                bool saved = bootstrapper.SaveCurrentRunToSlot(2);
                Assert.IsTrue(saved);

                allyManager.ResetRun();
                Assert.AreEqual(0, allyManager.ActiveAllyCount);
                Assert.AreEqual(0, allyManager.AvailableRecruitTokens);

                bool loaded = bootstrapper.LoadRunFromSlot(2);
                Assert.IsTrue(loaded);
                Assert.AreEqual(1, allyManager.ActiveAllyCount);
                Assert.AreEqual(1, allyManager.AvailableRecruitTokens);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void AllyActor_AutoUpgradesStatsAndWeapon_WhenPlayerUpgradesStatsOrEquipsWeapon()
        {
            var playerGo = new GameObject("TestPlayer");
            var allyGo = new GameObject("TestAlly");
            try
            {
                var playerStats = new RuntimeStatBlock();
                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Initialize(playerStats);

                var weaponCtrl = playerGo.AddComponent<MeleeWeaponController>();
                WeaponDefinition starterDef = WeaponDefinition.CreateRuntimeDefault("Starter Sword", bonusBaseDamage: 12f);
                weaponCtrl.Initialize(playerStats, playerHealth, initialWeapon: starterDef);

                var inventory = new PlayerWeaponInventory(weaponCtrl, starterDef);

                var ally = allyGo.AddComponent<AllyActor>();
                ally.Initialize(
                    displayName: "Sworn Vanguard",
                    formationIndex: 0,
                    playerTransform: playerGo.transform,
                    playerStats: playerStats,
                    playerWeaponInventory: inventory);

                float initialAllyDamage = ally.Stats.GetValue(StatType.Damage);
                float initialAllyMaxHp = ally.Health.MaxHealth;
                Assert.AreEqual(playerStats.GetValue(StatType.Damage), initialAllyDamage, 0.01f);
                Assert.AreEqual("Starter Sword", ally.SyncedWeapon.DisplayName);
                Assert.AreEqual(1, ally.SyncedWeapon.Level);

                // Upgrade player stats via permanent modifiers (e.g. gambling reward) -> ally stats auto-upgrade immediately
                playerStats.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.Flat, 25f));
                playerStats.AddModifier(new StatModifier(StatType.Health, StatModifierOperation.Flat, 60f));
                playerStats.AddModifier(new StatModifier(StatType.CriticalChance, StatModifierOperation.Flat, 0.25f));

                Assert.AreEqual(initialAllyDamage + 25f, ally.Stats.GetValue(StatType.Damage), 0.01f);
                Assert.AreEqual(initialAllyMaxHp + 60f, ally.Health.MaxHealth, 0.01f);
                Assert.AreEqual(playerStats.GetValue(StatType.CriticalChance), ally.Stats.GetValue(StatType.CriticalChance), 0.001f);

                // Player acquires & equips a high-level weapon -> ally weapon automatically upgrades to match
                WeaponDefinition poleaxeDef = WeaponDefinition.CreateRuntimeDefault(
                    displayName: "Godslayer Poleaxe",
                    bonusBaseDamage: 38f,
                    rarity: WeaponRarity.Legendary,
                    damageMultiplier: 1.5f);
                WeaponInstance dropped = inventory.AddDroppedWeapon(poleaxeDef, waveNumber: 20);
                Assert.IsTrue(inventory.TryEquipWeapon(dropped));

                Assert.AreEqual("Godslayer Poleaxe", ally.SyncedWeapon.DisplayName);
                Assert.AreEqual(20, ally.SyncedWeapon.Level);
                Assert.AreEqual(dropped.ScaledBonusBaseDamage, ally.SyncedWeapon.ScaledBonusBaseDamage, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(allyGo);
                Object.DestroyImmediate(playerGo);
            }
        }

        [Test]
        public void AllyActor_FollowsPlayer_AvoidsObstacles_AndAttacksEnemiesInProtectRange()
        {
            var playerGo = new GameObject("TestPlayer");
            var allyGo = new GameObject("TestAlly");
            var enemyGo = new GameObject("TestEnemy");
            var obstacleGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                playerGo.transform.position = Vector3.zero;
                allyGo.transform.position = new Vector3(-9f, 0f, 0f);
                obstacleGo.transform.position = new Vector3(0f, 1f, 50f); // Out of the way initially
                obstacleGo.transform.localScale = new Vector3(3f, 3f, 1f);

                var playerStats = new RuntimeStatBlock();
                playerStats.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.Flat, 40f));

                var wallet = new GoldWallet(0);
                var ally = allyGo.AddComponent<AllyActor>();
                ally.Initialize(
                    displayName: "Iron Halberdier",
                    formationIndex: 0,
                    playerTransform: playerGo.transform,
                    playerStats: playerStats,
                    playerWeaponInventory: null,
                    damageCalculator: new DamageCalculator(new SystemRandomSource(99)));

                // 1. Follow Player when no enemies are nearby
                enemyGo.SetActive(false);
                float distBeforeFollow = Vector3.Distance(allyGo.transform.position, playerGo.transform.position);
                for (int i = 0; i < 10; i++)
                {
                    ally.TickAI(0.1f);
                }
                float distAfterFollow = Vector3.Distance(allyGo.transform.position, playerGo.transform.position);
                Assert.Less(distAfterFollow, distBeforeFollow, "Ally should move closer to follow the player.");

                // 2. Obstacle Avoidance steers around a wall directly in front of the ally
                allyGo.transform.position = new Vector3(0f, 0f, 0f);
                obstacleGo.transform.position = new Vector3(0f, 1f, 1.3f);
                Physics.SyncTransforms();
                Vector3 steered = ally.ComputeObstacleAvoidanceDirection(Vector3.forward);
                Assert.Greater(Mathf.Abs(steered.x), 0.1f, "Ally should steer laterally around an obstacle directly ahead.");

                // 3. Protect Range & Attack Range: enemy threatens player -> ally engages and kills enemy, awarding gold
                obstacleGo.transform.position = new Vector3(0f, 1f, 50f);
                Physics.SyncTransforms();

                enemyGo.SetActive(true);
                enemyGo.transform.position = new Vector3(1.5f, 0f, 0f);
                var enemy = enemyGo.AddComponent<EnemyActor>();
                var enemyDef = EnemyDefinition.CreateRuntimeDefault("test_peasant", "Peasant", EnemyArchetypeCategory.Basic, baseHealth: 30f, baseDamage: 5f, baseArmor: 0f, baseMoveSpeed: 3f, baseGoldReward: 15);
                enemy.InitializeForSpawn(enemyDef, EnemyWaveScaleMultipliers.WaveOne, playerGo.transform, null, goldWallet: wallet);

                allyGo.transform.position = new Vector3(0f, 0f, 0f);
                bool hitTriggered = false;
                ally.EnemyHitByAlly += (_, _, res) =>
                {
                    if (res.ActualDamageDealt > 0f) hitTriggered = true;
                };

                for (int i = 0; i < 40 && enemy.IsAlive; i++)
                {
                    ally.TickAI(0.05f);
                }

                Assert.IsTrue(hitTriggered, "Ally should strike enemies inside its protect/attack range.");
                Assert.IsFalse(enemy.IsAlive, "Ally should be able to defeat enemies in protect range.");
                Assert.Greater(wallet.CurrentGold, 0, "Enemies slain by allies should award gold to the player's wallet.");
            }
            finally
            {
                Object.DestroyImmediate(obstacleGo);
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(allyGo);
                Object.DestroyImmediate(playerGo);
            }
        }

        [Test]
        public void ArenaAtmosphereController_PreservesLinearSlavicaFog_AndBrightensShadows()
        {
            var rootGo = new GameObject("AtmosphereTestRoot");
            var sunGo = new GameObject("Directional Light");
            var playerGo = new GameObject("Player");
            try
            {
                Light sun = sunGo.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.shadowStrength = 1.0f;

                var controller = rootGo.AddComponent<ArenaAtmosphereController>();
                controller.Initialize(runStateController: null, waveManager: null, gamblingTableTransform: null, playerTransform: playerGo.transform);

                Assert.IsTrue(RenderSettings.fog);
                Assert.AreEqual(FogMode.Linear, RenderSettings.fogMode, "Should preserve the classic linear Slavica map fog.");
                Assert.AreEqual(AmbientMode.Trilight, RenderSettings.ambientMode, "Should use bright Trilight ambient to prevent dark shadows.");
                Assert.LessOrEqual(sun.shadowStrength, ArenaAtmosphereController.MaxReadableSunShadowStrength + 0.001f);
                Assert.IsNotNull(controller.ShadowFillLight, "Should create a shadowless bounce fill light opposite the sun.");
                Assert.AreEqual(LightShadows.None, controller.ShadowFillLight.shadows);
                Assert.IsNotNull(controller.PlayerVisibilityLight, "Should attach a soft visibility fill light to the player.");
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(sunGo);
                Object.DestroyImmediate(rootGo);
            }
        }

        private static void ClearActiveWave(WaveManager waveManager)
        {
            waveManager.Tick(1.1f);
            while (waveManager.PendingSpawnCount > 0 || waveManager.ActiveLivingEnemyCount > 0)
            {
                while (waveManager.PendingSpawnCount > 0 && waveManager.TrySpawnNextPendingEnemy() != null)
                {
                }

                EnemyActor[] enemies = Object.FindObjectsByType<EnemyActor>();
                for (int i = 0; i < enemies.Length; i++)
                {
                    if (enemies[i] != null && enemies[i].gameObject.activeInHierarchy && enemies[i].IsAlive)
                    {
                        enemies[i].Health.ApplyDamage(999999f);
                    }
                }
            }

            waveManager.Tick(0.6f);
        }
    }
}
