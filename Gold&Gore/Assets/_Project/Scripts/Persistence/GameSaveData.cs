using System;
using System.Collections.Generic;
using GoldAndGore.Stats;

namespace GoldAndGore.Persistence
{
    [Serializable]
    public sealed class SerializedStatModifier
    {
        public int Stat;
        public int Operation;
        public float Value;
    }

    [Serializable]
    public sealed class SerializedWeaponRecord
    {
        public string WeaponAssetName;
        public string DisplayName;
        public int Level;
        public int AcquiredWave;
    }

    /// <summary>
    /// Complete serializable snapshot of a Gold &amp; Gore arena run at a wave checkpoint or pause state.
    /// </summary>
    [Serializable]
    public sealed class RunSaveData
    {
        public int SaveVersion = 1;
        public int SlotIndex;
        public string SlotLabel = "Autosave";
        public string SavedTimestampUtc = string.Empty;
        public string SceneName = string.Empty;

        public int ClearedWaveNumber;
        public bool IsInIntermission = true;
        public int CurrentGold;
        public int TotalGoldEarned;
        public int TotalGoldSpent;
        public int CompletedGamblesCount;
        public int TotalKillsThisRun;

        public float PlayerCurrentHealth = 100f;
        public float PlayerMaxHealth = 100f;
        public float PlayerPosX;
        public float PlayerPosY;
        public float PlayerPosZ;
        public float PlayerYaw;

        public List<SerializedStatModifier> PermanentStatModifiers = new List<SerializedStatModifier>();
        public List<SerializedWeaponRecord> OwnedWeapons = new List<SerializedWeaponRecord>();
        public int EquippedWeaponIndex;
        public string EquippedWeaponDisplayName = "Knight's Longsword";
        public int RecruitedAlliesCount;
        public int AvailableAllyRecruits;
    }

    /// <summary>
    /// Lightweight summary shown in the Load/Save Slot menu without deserializing full weapon/modifier arrays repeatedly.
    /// </summary>
    public readonly struct SaveSlotSummary
    {
        public readonly int SlotIndex;
        public readonly bool Exists;
        public readonly string SlotLabel;
        public readonly int ClearedWaveNumber;
        public readonly int CurrentGold;
        public readonly int OwnedWeaponCount;
        public readonly string EquippedWeaponName;
        public readonly string SavedTimestampUtc;

        public SaveSlotSummary(
            int slotIndex,
            bool exists,
            string slotLabel,
            int clearedWaveNumber,
            int currentGold,
            int ownedWeaponCount,
            string equippedWeaponName,
            string savedTimestampUtc)
        {
            SlotIndex = slotIndex;
            Exists = exists;
            SlotLabel = slotLabel ?? string.Empty;
            ClearedWaveNumber = clearedWaveNumber;
            CurrentGold = currentGold;
            OwnedWeaponCount = ownedWeaponCount;
            EquippedWeaponName = equippedWeaponName ?? string.Empty;
            SavedTimestampUtc = savedTimestampUtc ?? string.Empty;
        }
    }

    /// <summary>
    /// Persistent cross-run player career statistics and unlocked milestones/achievements.
    /// </summary>
    [Serializable]
    public sealed class CareerProfileData
    {
        public int ProfileVersion = 1;
        public int HighestWaveReached;
        public int TotalRunsStarted;
        public int TotalVictories;
        public int TotalKillsLifetime;
        public int TotalGamblesLifetime;
        public int HighestGoldHeld;
        public List<string> UnlockedAchievements = new List<string>();

        public bool HasAchievement(string id)
        {
            return !string.IsNullOrEmpty(id) && UnlockedAchievements != null && UnlockedAchievements.Contains(id);
        }

        public bool TryUnlockAchievement(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            if (UnlockedAchievements == null)
            {
                UnlockedAchievements = new List<string>();
            }

            if (UnlockedAchievements.Contains(id))
            {
                return false;
            }

            UnlockedAchievements.Add(id);
            return true;
        }
    }
}
