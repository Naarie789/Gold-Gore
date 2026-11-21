using GoldAndGore.Core;
using GoldAndGore.Gambling;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.UI
{
    [TestFixture]
    public sealed class ArenaUiAndPresentationTests
    {
        [Test]
        public void ArenaRunBootstrapper_WiresAllSystems_AndIntermissionMenuResolvesSpinAndAdvancesWave()
        {
            var rootGo = new GameObject("TestArenaBootstrapper");
            try
            {
                var bootstrapper = rootGo.AddComponent<ArenaRunBootstrapper>();
                bootstrapper.InitializeRun(startWaveOne: true, randomSource: new SystemRandomSource(777));

                Assert.IsNotNull(bootstrapper.RunStateController);
                Assert.IsNotNull(bootstrapper.PlayerActor);
                Assert.IsNotNull(bootstrapper.GamblingController);
                Assert.IsNotNull(bootstrapper.WaveManager);
                Assert.IsNotNull(bootstrapper.HudView);
                Assert.IsNotNull(bootstrapper.IntermissionMenuView);
                Assert.IsNotNull(bootstrapper.RunEndOverlayView);

                // Wave 1 is active -> HUD displays Wave 1, Intermission menu is hidden
                Assert.AreEqual(RunState.Playing, bootstrapper.RunStateController.CurrentState);
                Assert.AreEqual(1, bootstrapper.WaveManager.CurrentWaveNumber);
                Assert.IsFalse(bootstrapper.IntermissionMenuView.IsMenuVisible);
                StringAssert.Contains("WAVE: 1 / 100", bootstrapper.HudView.CurrentWaveDisplay);

                // Award player 100 gold and transition to Intermission (as when Wave 1 clears)
                bootstrapper.GamblingController.Wallet.TryAddGold(100);
                StringAssert.Contains("GOLD: 100", bootstrapper.HudView.CurrentGoldDisplay);

                // Clear Wave 1 by draining and killing Wave 1 enemies
                bootstrapper.WaveManager.Tick(1.1f); // Pass preparation
                while (bootstrapper.WaveManager.PendingSpawnCount > 0)
                {
                    bootstrapper.WaveManager.TrySpawnNextPendingEnemy();
                }

                var enemies = Object.FindObjectsByType<GoldAndGore.Enemies.EnemyActor>();
                for (int i = 0; i < enemies.Length; i++)
                {
                    if (enemies[i].gameObject.activeInHierarchy && enemies[i].IsAlive)
                    {
                        enemies[i].Health.ApplyDamage(9999f);
                    }
                }

                bootstrapper.WaveManager.Tick(0.6f); // Pass completion delay -> enters Intermission
                Assert.AreEqual(WaveProgressionState.Intermission, bootstrapper.WaveManager.CurrentState);
                Assert.AreEqual(RunState.Intermission, bootstrapper.RunStateController.CurrentState);
                Assert.IsTrue(bootstrapper.IntermissionMenuView.IsMenuVisible);

                // Test roulette gamble with timed wheel spin presentation
                bootstrapper.IntermissionMenuView.WheelSpinDurationSeconds = 0.5f;
                int goldBeforeGamble = bootstrapper.GamblingController.CurrentGold;
                int cost = bootstrapper.GamblingController.NextGambleCost;

                bootstrapper.IntermissionMenuView.OnBetRedClicked();

                // Authoritative transaction happened immediately, and wheel spin animation is now active & locking duplicate clicks
                Assert.AreEqual(goldBeforeGamble - cost, bootstrapper.GamblingController.CurrentGold);
                Assert.IsTrue(bootstrapper.IntermissionMenuView.IsPlayingSpinAnimation);
                Assert.IsTrue(bootstrapper.GamblingController.IsResolving);

                // Double click during spin animation is ignored
                bootstrapper.IntermissionMenuView.OnBetBlackClicked();
                Assert.AreEqual(goldBeforeGamble - cost, bootstrapper.GamblingController.CurrentGold);

                // Advance wheel spin timer to completion (0.55s >= 0.50s)
                bootstrapper.IntermissionMenuView.TickSpinPresentation(0.55f);
                Assert.IsFalse(bootstrapper.IntermissionMenuView.IsPlayingSpinAnimation);
                Assert.IsFalse(bootstrapper.GamblingController.IsResolving);

                // Continue to Wave 2 from Intermission menu
                bootstrapper.IntermissionMenuView.OnNextWaveClicked();
                Assert.AreEqual(2, bootstrapper.WaveManager.CurrentWaveNumber);
                Assert.AreEqual(RunState.Playing, bootstrapper.RunStateController.CurrentState);
                Assert.IsFalse(bootstrapper.IntermissionMenuView.IsMenuVisible);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void CharacterAnimatorBridge_ProvidesProceduralFallbackWhenNoAnimatorClipsExist_AndResetsForPool()
        {
            var actorGo = new GameObject("AnimatedCharacter");
            var visualChild = new GameObject("VisualModel");
            visualChild.transform.SetParent(actorGo.transform, worldPositionStays: false);

            try
            {
                var health = actorGo.AddComponent<HealthComponent>();
                health.Initialize(new RuntimeStatBlock());

                var bridge = actorGo.AddComponent<CharacterAnimatorBridge>();
                bridge.Initialize(health: health, proceduralVisualTarget: visualChild.transform);

                Assert.IsFalse(bridge.HasActiveAnimatorController);
                Assert.IsFalse(bridge.LastSyncedDeadState);

                // Kill character -> procedural fallback tilts visual toward death pose
                health.ApplyDamage(999f);
                bridge.SyncPresentation(0.25f);
                Assert.IsTrue(bridge.LastSyncedDeadState);
                Assert.AreNotEqual(Quaternion.identity, visualChild.transform.localRotation);

                // Pool reset restores identity pose and alive state
                health.ResetHealth();
                bridge.ResetPresentationForPool();
                Assert.IsFalse(bridge.LastSyncedDeadState);
                Assert.AreEqual(Quaternion.identity, visualChild.transform.localRotation);
            }
            finally
            {
                Object.DestroyImmediate(actorGo);
            }
        }

        [Test]
        public void CharacterAnimatorBridge_AnimatesSkeletalRigBonesDuringEnemyWalkAndAttack()
        {
            var enemyGo = new GameObject("RiggedEnemy");
            var visualRoot = new GameObject("VisualModel");
            visualRoot.transform.SetParent(enemyGo.transform, worldPositionStays: false);

            var thighL = new GameObject("Thigh_L");
            thighL.transform.SetParent(visualRoot.transform, worldPositionStays: false);
            var upperArmR = new GameObject("Upperarm_R");
            upperArmR.transform.SetParent(visualRoot.transform, worldPositionStays: false);

            var playerGo = new GameObject("PlayerTarget");
            var def = GoldAndGore.Enemies.EnemyDefinition.CreateRuntimeDefault();

            try
            {
                enemyGo.transform.position = Vector3.zero;
                playerGo.transform.position = new Vector3(0f, 0f, 10f);

                var playerHealth = playerGo.AddComponent<HealthComponent>();
                playerHealth.Initialize(new RuntimeStatBlock());

                var enemyActor = enemyGo.AddComponent<GoldAndGore.Enemies.EnemyActor>();
                var bridge = enemyGo.AddComponent<CharacterAnimatorBridge>();

                enemyActor.InitializeForSpawn(
                    def,
                    GoldAndGore.Enemies.EnemyWaveScaleMultipliers.WaveOne,
                    playerGo.transform,
                    playerHealth);

                Assert.IsTrue(bridge.HasProceduralRigBones);
                Assert.AreEqual(GoldAndGore.Enemies.EnemyAIState.Move, enemyActor.CurrentState);

                // Sync walk cycle -> Thigh_L rotates away from rest identity
                bridge.SyncPresentation(0.15f);
                Assert.AreNotEqual(Quaternion.identity, thighL.transform.localRotation);

                // Reset for pool restores rest rotations
                bridge.ResetPresentationForPool();
                Assert.AreEqual(Quaternion.identity, thighL.transform.localRotation);
                Assert.AreEqual(Quaternion.identity, upperArmR.transform.localRotation);
            }
            finally
            {
                Object.DestroyImmediate(def);
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(playerGo);
            }
        }

        [Test]
        public void CharacterAnimatorBridge_LowersArmsFromTPose_SupportsRioBones_AndNeverCapturesDeadPoseOnRespawn()
        {
            var rioGo = new GameObject("Rio_Player");
            var visualRoot = new GameObject("Rio");
            visualRoot.transform.SetParent(rioGo.transform, worldPositionStays: false);

            // Create a horizontal T-pose right arm (arm_stretch.r at origin, forearm_stretch.r at +X = (1, 0, 0))
            var upperArmR = new GameObject("arm_stretch.r");
            upperArmR.transform.SetParent(visualRoot.transform, worldPositionStays: false);
            upperArmR.transform.localPosition = new Vector3(0.2f, 1.4f, 0f);

            var lowerArmR = new GameObject("forearm_stretch.r");
            lowerArmR.transform.SetParent(upperArmR.transform, worldPositionStays: false);
            lowerArmR.transform.localPosition = new Vector3(0.3f, 0f, 0f); // Sticking straight out horizontally in T-pose

            try
            {
                var health = rioGo.AddComponent<HealthComponent>();
                health.Initialize(new RuntimeStatBlock());

                var bridge = rioGo.AddComponent<CharacterAnimatorBridge>();
                bridge.Initialize(health: health, proceduralVisualTarget: visualRoot.transform);

                // After Initialize(), the horizontal T-pose arm is immediately lowered (forearm is now below upperArm in Y)
                Vector3 armDirAfterInit = (lowerArmR.transform.position - upperArmR.transform.position).normalized;
                Assert.Less(armDirAfterInit.y, -0.5f, "Upper arm must be lowered down from horizontal T-pose.");

                // Kill character -> visualRoot tilts to death pose
                health.ApplyDamage(999f);
                bridge.SyncPresentation(0.5f);
                Assert.AreNotEqual(Quaternion.identity, visualRoot.transform.localRotation);

                // Respawn from pool (ResetPresentationForPool + Initialize) -> visualRoot is 100% upright (identity), never bent!
                health.ResetHealth();
                bridge.ResetPresentationForPool();
                bridge.Initialize(health: health, proceduralVisualTarget: visualRoot.transform);
                bridge.SyncPresentation(0.1f);

                Assert.AreEqual(Quaternion.identity, visualRoot.transform.localRotation);
            }
            finally
            {
                Object.DestroyImmediate(rioGo);
            }
        }
    }
}
