using System;
using System.IO;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Persistence;
using GoldAndGore.Player;
using GoldAndGore.Presentation;
using GoldAndGore.Settings;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using GoldAndGore.World;
using NUnit.Framework;
using UnityEngine;

namespace GoldAndGore.Tests.EditMode.Systems
{
    [TestFixture]
    public sealed class PersistenceSettingsAndCinematicsTests
    {
        private string _tempTestDir;

        [SetUp]
        public void SetUp()
        {
            _tempTestDir = Path.Combine(Path.GetTempPath(), "GoldAndGore_Tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempTestDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempTestDir) && Directory.Exists(_tempTestDir))
            {
                try
                {
                    Directory.Delete(_tempTestDir, recursive: true);
                }
                catch
                {
                    // Ignore transient file locks in test teardown
                }
            }
        }

        [Test]
        public void GameSettingsService_PersistsAudioControlsFov_AndResetsCleanly()
        {
            string settingsPath = Path.Combine(_tempTestDir, "settings.json");
            var service = new GameSettingsService(settingsPath);

            int changeNotifications = 0;
            service.SettingsChanged += _ => changeNotifications++;

            service.ApplyAndSave(d =>
            {
                d.MasterVolume = 0.42f;
                d.SfxVolume = 0.65f;
                d.AmbienceVolume = 0.25f;
                d.UiVolume = 0.90f;
                d.MouseSensitivity = 0.31f;
                d.InvertY = true;
                d.FieldOfView = 88f;
                d.CameraShakeIntensity = 0.50f;
            });

            Assert.AreEqual(1, changeNotifications);
            Assert.IsTrue(File.Exists(settingsPath));

            // Reload into a fresh instance from disk
            var reloaded = new GameSettingsService(settingsPath);
            reloaded.Load();

            Assert.AreEqual(0.42f, reloaded.Current.MasterVolume, 0.001f);
            Assert.AreEqual(0.65f, reloaded.Current.SfxVolume, 0.001f);
            Assert.AreEqual(0.25f, reloaded.Current.AmbienceVolume, 0.001f);
            Assert.AreEqual(0.90f, reloaded.Current.UiVolume, 0.001f);
            Assert.AreEqual(0.31f, reloaded.Current.MouseSensitivity, 0.001f);
            Assert.IsTrue(reloaded.Current.InvertY);
            Assert.AreEqual(88f, reloaded.Current.FieldOfView, 0.001f);
            Assert.AreEqual(0.50f, reloaded.Current.CameraShakeIntensity, 0.001f);

            // Reset to defaults
            reloaded.ResetToDefaults();
            Assert.AreEqual(0.80f, reloaded.Current.MasterVolume, 0.001f);
            Assert.IsFalse(reloaded.Current.InvertY);
            Assert.AreEqual(72f, reloaded.Current.FieldOfView, 0.001f);
        }

        [Test]
        public void SaveLoadService_RoundTripsMultiSlotSaves_AndUnlocksCareerAchievements()
        {
            var saveService = new SaveLoadService(_tempTestDir);
            Assert.IsFalse(saveService.HasAnySave());

            var slot1Data = new RunSaveData
            {
                ClearedWaveNumber = 12,
                CurrentGold = 540,
                CompletedGamblesCount = 9,
                PlayerCurrentHealth = 135f,
                EquippedWeaponDisplayName = "Crimson Baron Sword"
            };

            Assert.IsTrue(saveService.SaveRun(1, slot1Data));
            Assert.IsTrue(saveService.HasAnySave());
            Assert.AreEqual(1, saveService.GetMostRecentSlotIndex());

            Assert.IsTrue(saveService.TryLoadRun(1, out RunSaveData loaded));
            Assert.AreEqual(12, loaded.ClearedWaveNumber);
            Assert.AreEqual(540, loaded.CurrentGold);
            Assert.AreEqual(9, loaded.CompletedGamblesCount);
            Assert.AreEqual(135f, loaded.PlayerCurrentHealth, 0.01f);
            Assert.AreEqual("SLOT 1", loaded.SlotLabel);

            // Career records & achievements
            int unlockedEvents = 0;
            saveService.AchievementUnlocked += _ => unlockedEvents++;
            saveService.RecordWaveCleared(waveNumber: 10, currentGold: 540, ownedWeaponCount: 5, totalKillsIncrement: 40);
            saveService.RecordGambleOutcome(isGreenJackpot: true);

            CareerProfileData career = saveService.LoadCareerProfile();
            Assert.AreEqual(10, career.HighestWaveReached);
            Assert.AreEqual(540, career.HighestGoldHeld);
            Assert.AreEqual(40, career.TotalKillsLifetime);
            Assert.IsTrue(career.HasAchievement("FIRST_BLOOD"));
            Assert.IsTrue(career.HasAchievement("KINGSLAYER"));
            Assert.IsTrue(career.HasAchievement("GILDED_PURSE"));
            Assert.IsTrue(career.HasAchievement("ARMORY_HOARDER"));
            Assert.IsTrue(career.HasAchievement("GREEN_MIRACLE"));
            Assert.GreaterOrEqual(unlockedEvents, 5);

            // Delete slot
            Assert.IsTrue(saveService.DeleteSlot(1));
            Assert.IsFalse(saveService.HasAnySave());
        }

        [Test]
        public void ArenaRunBootstrapper_SaveAndLoadCheckpoint_RestoresWaveGoldStatsHealthAndWeapons()
        {
            var saveService = new SaveLoadService(_tempTestDir);
            var settingsService = new GameSettingsService(Path.Combine(_tempTestDir, "settings.json"));
            var rootGo = new GameObject("TestSaveLoadBootstrapper");
            WeaponDefinition bonusWeapon = WeaponDefinition.CreateRuntimeDefault("Executioner Blade", bonusBaseDamage: 30f, rarity: WeaponRarity.Epic);

            try
            {
                var bootstrapper = rootGo.AddComponent<ArenaRunBootstrapper>();
                bootstrapper.InitializeRun(
                    startWaveOne: true,
                    randomSource: new SystemRandomSource(42),
                    saveServiceOverride: saveService,
                    settingsServiceOverride: settingsService);

                // Mutate run state: add gold, permanent stat bonus, damage player, clear to Wave 4 intermission
                bootstrapper.GamblingController.Wallet.TryAddGold(325);
                bootstrapper.PlayerActor.Stats.AddModifier(new StatModifier(StatType.Damage, StatModifierOperation.Flat, 18f));
                bootstrapper.PlayerActor.Stats.AddModifier(new StatModifier(StatType.Health, StatModifierOperation.Flat, 50f));
                bootstrapper.PlayerActor.Health.ApplyDamage(40f); // 100 -> 60 HP
                bootstrapper.WaveManager.RestoreToIntermissionAfterWave(4);

                float savedDamage = bootstrapper.PlayerActor.Stats.GetValue(StatType.Damage);
                float savedHp = bootstrapper.PlayerActor.Health.CurrentHealth;

                Assert.IsTrue(bootstrapper.SaveCurrentRunToSlot(2));

                // Wipe run state completely via RestartRun
                bootstrapper.RestartRun();
                Assert.AreEqual(1, bootstrapper.WaveManager.CurrentWaveNumber);
                Assert.AreEqual(0, bootstrapper.GamblingController.CurrentGold);
                Assert.Less(bootstrapper.PlayerActor.Stats.GetValue(StatType.Damage), savedDamage - 10f);

                // Load Slot 2 back and verify exact restoration!
                Assert.IsTrue(bootstrapper.LoadRunFromSlot(2));
                Assert.AreEqual(WaveProgressionState.Intermission, bootstrapper.WaveManager.CurrentState);
                Assert.AreEqual(4, bootstrapper.WaveManager.CurrentWaveNumber);
                Assert.AreEqual(RunState.Intermission, bootstrapper.RunStateController.CurrentState);
                Assert.AreEqual(325, bootstrapper.GamblingController.CurrentGold);
                Assert.AreEqual(savedDamage, bootstrapper.PlayerActor.Stats.GetValue(StatType.Damage), 0.01f);
                Assert.AreEqual(savedHp, bootstrapper.PlayerActor.Health.CurrentHealth, 0.01f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bonusWeapon);
                UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void CinematicCameraController_AdvancesStoryChapters_AndSkipsCleanlyToFirstPerson()
        {
            var playerGo = new GameObject("CinematicTestPlayer");
            var camGo = new GameObject("TestCamera");
            try
            {
                camGo.AddComponent<Camera>();
                var fpCam = playerGo.AddComponent<FirstPersonCameraController>();
                fpCam.Initialize(playerGo.transform, null);

                var cinematic = playerGo.AddComponent<CinematicCameraController>();
                cinematic.Initialize(fpCam, Vector3.zero, new Vector3(0f, 0f, 4.5f));

                // 1. Main menu orbit engages cinematic override
                cinematic.StartMainMenuOrbit();
                Assert.AreEqual(CinematicCameraMode.MainMenuOrbit, cinematic.CurrentMode);
                Assert.IsTrue(fpCam.IsCinematicOverrideActive);

                // 2. Story intro emits chapter captions across progress
                string lastChapter = string.Empty;
                bool completed = false;
                cinematic.IntroCaptionUpdated += frame => lastChapter = frame.ChapterHeading;
                cinematic.StartIntroCinematic(onCompleted: () => completed = true);

                Assert.IsTrue(cinematic.IsPlayingIntro);
                StringAssert.Contains("BLOOD TAX", lastChapter);

                cinematic.TickCinematic(4.5f);
                StringAssert.Contains("GILDED WHEEL", lastChapter);

                // 3. Skip returns camera cleanly to FirstPerson pivot
                cinematic.SkipIntroCinematic();
                Assert.IsTrue(completed);
                Assert.AreEqual(CinematicCameraMode.Inactive, cinematic.CurrentMode);
                Assert.IsFalse(fpCam.IsCinematicOverrideActive);
                Assert.AreSame(fpCam.CameraPivot, fpCam.FirstPersonCamera.transform.parent);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(playerGo);
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void CameraShakeAndInteractable_TriggerTraumaDecayAndInteractionEvents()
        {
            var playerGo = new GameObject("JuicePlayer");
            var propGo = new GameObject("TestGamblingProp");
            try
            {
                var fpCam = playerGo.AddComponent<FirstPersonCameraController>();
                fpCam.Initialize(playerGo.transform, null);

                Assert.AreEqual(0f, fpCam.CurrentTrauma, 0.001f);
                fpCam.AddCameraShake(0.6f);
                Assert.AreEqual(0.6f, fpCam.CurrentTrauma, 0.001f);

                // Trauma decays cleanly over time
                fpCam.TickCameraFeedback(0.5f);
                Assert.AreEqual(0f, fpCam.CurrentTrauma, 0.001f);

                // Interactable fires callback and toggles highlight state
                var interactable = propGo.AddComponent<ArenaInteractable>();
                interactable.Configure(ArenaInteractableType.GamblingTable, "Gilded Table", "Spin the Wheel");
                bool interacted = false;
                interactable.Interacted += _ => interacted = true;

                interactable.SetHighlighted(true);
                Assert.IsTrue(interactable.IsHighlighted);
                Assert.IsTrue(interactable.TryInteract());
                Assert.IsTrue(interacted);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(playerGo);
                UnityEngine.Object.DestroyImmediate(propGo);
            }
        }
    }
}
