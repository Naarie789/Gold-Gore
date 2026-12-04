using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GoldAndGore.Persistence
{
    /// <summary>
    /// Manages multi-slot JSON save/load files (Slot 0 = Auto-Save, Slots 1..3 = Manual Saves)
    /// and persistent lifetime career records/achievements.
    /// </summary>
    public sealed class SaveLoadService
    {
        public const int AutoSaveSlotIndex = 0;
        public const int ManualSlotCount = 3;
        public const int TotalSlotCount = 4; // 0 = Auto-Save, 1..3 = Manual Slots

        private static SaveLoadService _shared;

        private readonly string _savesDirectory;
        private readonly string _careerProfilePath;

        public static SaveLoadService Shared
        {
            get
            {
                if (_shared == null)
                {
                    _shared = new SaveLoadService();
                }

                return _shared;
            }
        }

        public string SavesDirectory => _savesDirectory;

        public event Action<int, RunSaveData> RunSaved;
        public event Action<string> AchievementUnlocked;

        public SaveLoadService(string customDirectory = null)
        {
            _savesDirectory = string.IsNullOrEmpty(customDirectory)
                ? Path.Combine(Application.persistentDataPath, "GoldAndGoreSaves")
                : customDirectory;
            _careerProfilePath = Path.Combine(_savesDirectory, "career_profile.json");
        }

        public string GetSlotFilePath(int slotIndex)
        {
            int safeSlot = Mathf.Clamp(slotIndex, 0, TotalSlotCount - 1);
            return Path.Combine(_savesDirectory, $"save_slot_{safeSlot}.json");
        }

        public bool SaveRun(int slotIndex, RunSaveData data)
        {
            if (data == null)
            {
                return false;
            }

            int safeSlot = Mathf.Clamp(slotIndex, 0, TotalSlotCount - 1);
            data.SlotIndex = safeSlot;
            data.SlotLabel = safeSlot == AutoSaveSlotIndex ? "AUTO-SAVE" : $"SLOT {safeSlot}";
            data.SavedTimestampUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'");

            try
            {
                EnsureDirectory();
                string path = GetSlotFilePath(safeSlot);
                string json = JsonUtility.ToJson(data, prettyPrint: true);
                File.WriteAllText(path, json);
                RunSaved?.Invoke(safeSlot, data);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gold & Gore] Failed to write save slot {safeSlot}: {ex.Message}");
                return false;
            }
        }

        public bool TryLoadRun(int slotIndex, out RunSaveData data)
        {
            data = null;
            int safeSlot = Mathf.Clamp(slotIndex, 0, TotalSlotCount - 1);
            string path = GetSlotFilePath(safeSlot);

            try
            {
                if (!File.Exists(path))
                {
                    return false;
                }

                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return false;
                }

                RunSaveData parsed = JsonUtility.FromJson<RunSaveData>(json);
                if (parsed == null || parsed.ClearedWaveNumber < 0)
                {
                    return false;
                }

                parsed.PermanentStatModifiers ??= new List<SerializedStatModifier>();
                parsed.OwnedWeapons ??= new List<SerializedWeaponRecord>();
                data = parsed;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gold & Gore] Failed to read save slot {safeSlot}: {ex.Message}");
                return false;
            }
        }

        public bool DeleteSlot(int slotIndex)
        {
            int safeSlot = Mathf.Clamp(slotIndex, 0, TotalSlotCount - 1);
            string path = GetSlotFilePath(safeSlot);
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gold & Gore] Failed to delete save slot {safeSlot}: {ex.Message}");
            }

            return false;
        }

        public bool HasAnySave()
        {
            for (int i = 0; i < TotalSlotCount; i++)
            {
                if (File.Exists(GetSlotFilePath(i)))
                {
                    return true;
                }
            }

            return false;
        }

        public int GetMostRecentSlotIndex()
        {
            int bestSlot = -1;
            DateTime bestTime = DateTime.MinValue;

            for (int i = 0; i < TotalSlotCount; i++)
            {
                string path = GetSlotFilePath(i);
                if (!File.Exists(path))
                {
                    continue;
                }

                DateTime writeTime = File.GetLastWriteTimeUtc(path);
                if (writeTime >= bestTime)
                {
                    bestTime = writeTime;
                    bestSlot = i;
                }
            }

            return bestSlot;
        }

        public List<SaveSlotSummary> GetAllSlotSummaries()
        {
            var result = new List<SaveSlotSummary>(TotalSlotCount);
            for (int i = 0; i < TotalSlotCount; i++)
            {
                string defaultLabel = i == AutoSaveSlotIndex ? "AUTO-SAVE" : $"SLOT {i}";
                if (TryLoadRun(i, out RunSaveData data))
                {
                    result.Add(new SaveSlotSummary(
                        slotIndex: i,
                        exists: true,
                        slotLabel: string.IsNullOrEmpty(data.SlotLabel) ? defaultLabel : data.SlotLabel,
                        clearedWaveNumber: data.ClearedWaveNumber,
                        currentGold: data.CurrentGold,
                        ownedWeaponCount: data.OwnedWeapons != null ? data.OwnedWeapons.Count : 1,
                        equippedWeaponName: data.EquippedWeaponDisplayName,
                        savedTimestampUtc: data.SavedTimestampUtc));
                }
                else
                {
                    result.Add(new SaveSlotSummary(
                        slotIndex: i,
                        exists: false,
                        slotLabel: defaultLabel,
                        clearedWaveNumber: 0,
                        currentGold: 0,
                        ownedWeaponCount: 0,
                        equippedWeaponName: string.Empty,
                        savedTimestampUtc: string.Empty));
                }
            }

            return result;
        }

        public CareerProfileData LoadCareerProfile()
        {
            try
            {
                if (File.Exists(_careerProfilePath))
                {
                    string json = File.ReadAllText(_careerProfilePath);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        CareerProfileData loaded = JsonUtility.FromJson<CareerProfileData>(json);
                        if (loaded != null)
                        {
                            loaded.UnlockedAchievements ??= new List<string>();
                            return loaded;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gold & Gore] Failed to load career profile: {ex.Message}");
            }

            return new CareerProfileData();
        }

        public void SaveCareerProfile(CareerProfileData profile)
        {
            if (profile == null)
            {
                return;
            }

            try
            {
                EnsureDirectory();
                File.WriteAllText(_careerProfilePath, JsonUtility.ToJson(profile, prettyPrint: true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gold & Gore] Failed to save career profile: {ex.Message}");
            }
        }

        public void RecordWaveCleared(int waveNumber, int currentGold, int ownedWeaponCount, int totalKillsIncrement)
        {
            CareerProfileData profile = LoadCareerProfile();
            if (waveNumber > profile.HighestWaveReached)
            {
                profile.HighestWaveReached = waveNumber;
            }

            if (currentGold > profile.HighestGoldHeld)
            {
                profile.HighestGoldHeld = currentGold;
            }

            profile.TotalKillsLifetime += Mathf.Max(0, totalKillsIncrement);

            TryUnlock(profile, waveNumber >= 1, "FIRST_BLOOD", "First Blood — Survived Wave 1");
            TryUnlock(profile, waveNumber >= 10, "KINGSLAYER", "Kingslayer — Cleared First Boss Wave (Wave 10)");
            TryUnlock(profile, waveNumber >= 50, "BLOOD_BARON", "Blood Baron — Reached Wave 50");
            TryUnlock(profile, waveNumber >= 100, "ARENA_SOVEREIGN", "Arena Sovereign — Conquered All 100 Waves");
            TryUnlock(profile, currentGold >= 500, "GILDED_PURSE", "Gilded Purse — Held 500+ Gold");
            TryUnlock(profile, ownedWeaponCount >= 5, "ARMORY_HOARDER", "Armory Hoarder — Collected 5+ Weapons");

            SaveCareerProfile(profile);
        }

        public void RecordGambleOutcome(bool isGreenJackpot)
        {
            CareerProfileData profile = LoadCareerProfile();
            profile.TotalGamblesLifetime++;
            TryUnlock(profile, profile.TotalGamblesLifetime >= 10, "HIGH_ROLLER", "High Roller — 10 Lifetime Roulette Spins");
            TryUnlock(profile, isGreenJackpot, "GREEN_MIRACLE", "Green Miracle — Hit the 1/37 Green Zero Jackpot");
            SaveCareerProfile(profile);
        }

        public void RecordRunStarted()
        {
            CareerProfileData profile = LoadCareerProfile();
            profile.TotalRunsStarted++;
            SaveCareerProfile(profile);
        }

        public void RecordVictory()
        {
            CareerProfileData profile = LoadCareerProfile();
            profile.TotalVictories++;
            TryUnlock(profile, true, "ARENA_SOVEREIGN", "Arena Sovereign — Conquered All 100 Waves");
            SaveCareerProfile(profile);
        }

        private void TryUnlock(CareerProfileData profile, bool condition, string id, string displayLabel)
        {
            if (condition && profile.TryUnlockAchievement(id))
            {
                AchievementUnlocked?.Invoke(displayLabel);
            }
        }

        private void EnsureDirectory()
        {
            if (!Directory.Exists(_savesDirectory))
            {
                Directory.CreateDirectory(_savesDirectory);
            }
        }
    }
}
