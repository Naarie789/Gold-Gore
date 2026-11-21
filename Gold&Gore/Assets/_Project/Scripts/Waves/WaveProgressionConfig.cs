using System;
using System.Collections.Generic;
using GoldAndGore.Core;
using GoldAndGore.Enemies;
using UnityEngine;

namespace GoldAndGore.Waves
{
    /// <summary>
    /// Defines when an enemy archetype unlocks in the 100-wave progression and its spawn selection weight.
    /// </summary>
    [Serializable]
    public struct WaveArchetypeEntry
    {
        public EnemyDefinition EnemyDefinition;
        [Min(1)]
        public int UnlockWave;
        [Min(1)]
        public int SelectionWeight;
        public bool IsBoss;

        public WaveArchetypeEntry(
            EnemyDefinition enemyDefinition,
            int unlockWave = 1,
            int selectionWeight = 10,
            bool isBoss = false)
        {
            EnemyDefinition = enemyDefinition;
            UnlockWave = Mathf.Max(1, unlockWave);
            SelectionWeight = Mathf.Max(1, selectionWeight);
            IsBoss = isBoss;
        }
    }

    /// <summary>
    /// ScriptableObject configuration for the 100-wave progression, enemy count growth,
    /// stat scaling formulas, simultaneous spawn limits, and archetype composition.
    /// </summary>
    [CreateAssetMenu(fileName = "WaveProgressionConfig", menuName = "GoldAndGore/Waves/Wave Progression Config")]
    public sealed class WaveProgressionConfig : ScriptableObject
    {
        public const int RequiredTotalWaves = 100;

        [Header("Wave Count & Pacing")]
        [SerializeField]
        [Min(1)]
        private int _totalWaves = RequiredTotalWaves;

        [SerializeField]
        [Min(0f)]
        private float _preparationDurationSeconds = 1.0f;

        [SerializeField]
        [Min(0f)]
        private float _completionDelaySeconds = 0.5f;

        [Tooltip("If false (default), Intermission waits for the player to close the intermission gambling menu and start the next wave.")]
        [SerializeField]
        private bool _autoAdvanceFromIntermission;

        [SerializeField]
        [Min(1f)]
        private float _autoIntermissionDurationSeconds = 15f;

        [Header("Enemy Count Scaling (Strictly Increasing Every Wave)")]
        [SerializeField]
        [Min(1)]
        private int _waveOneEnemyCount = 5;

        [SerializeField]
        [Min(1f)]
        private float _linearEnemyGrowthPerWave = 1.6f;

        [SerializeField]
        [Min(0f)]
        private float _quadraticEnemyGrowthFactor = 0.015f;

        [Header("Spawn Cadence & Arena Capacity")]
        [SerializeField]
        [Min(1)]
        private int _maxSimultaneousAliveEnemies = 35;

        [SerializeField]
        [Min(0.05f)]
        private float _baseSpawnIntervalSeconds = 0.75f;

        [SerializeField]
        [Min(0.05f)]
        private float _minSpawnIntervalSeconds = 0.20f;

        [Header("Enemy Stat Scaling Across 100 Waves")]
        [SerializeField]
        [Min(0.01f)]
        private float _healthLinearGrowthPerWave = 0.14f;

        [SerializeField]
        [Min(0f)]
        private float _healthQuadraticGrowthPerWave = 0.0025f;

        [SerializeField]
        [Min(0.01f)]
        private float _damageLinearGrowthPerWave = 0.09f;

        [SerializeField]
        [Min(0f)]
        private float _damageQuadraticGrowthPerWave = 0.0012f;

        [SerializeField]
        [Min(0.01f)]
        private float _armorAddedPerWave = 0.75f;

        [SerializeField]
        [Range(0f, 1.5f)]
        private float _maxMovementSpeedBonusAtWave100 = 0.45f;

        [SerializeField]
        [Range(0f, 1.5f)]
        private float _maxAttackSpeedBonusAtWave100 = 0.50f;

        [SerializeField]
        [Min(0.01f)]
        private float _goldRewardLinearGrowthPerWave = 0.08f;

        [Header("Boss Schedule & Archetype Roster")]
        [SerializeField]
        [Min(1)]
        private int _bossWaveInterval = 10;

        [SerializeField]
        private List<WaveArchetypeEntry> _archetypeRoster = new List<WaveArchetypeEntry>();

        public int TotalWaves => Mathf.Max(1, _totalWaves);
        public float PreparationDurationSeconds => Mathf.Max(0f, _preparationDurationSeconds);
        public float CompletionDelaySeconds => Mathf.Max(0f, _completionDelaySeconds);
        public bool AutoAdvanceFromIntermission => _autoAdvanceFromIntermission;
        public float AutoIntermissionDurationSeconds => Mathf.Max(1f, _autoIntermissionDurationSeconds);
        public int MaxSimultaneousAliveEnemies => Mathf.Max(1, _maxSimultaneousAliveEnemies);
        public int BossWaveInterval => Mathf.Max(1, _bossWaveInterval);
        public IReadOnlyList<WaveArchetypeEntry> ArchetypeRoster => _archetypeRoster;

        /// <summary>
        /// Calculates the total number of enemies to spawn in <paramref name="waveNumber"/> (1-based).
        /// Guaranteed to strictly increase with every wave: count(w) &gt; count(w - 1).
        /// </summary>
        public int GetEnemyCountForWave(int waveNumber)
        {
            int clampedWave = Mathf.Clamp(waveNumber, 1, TotalWaves);
            int currentCount = Mathf.Max(1, _waveOneEnemyCount);

            for (int w = 2; w <= clampedWave; w++)
            {
                int step = w - 1;
                double raw = _waveOneEnemyCount
                             + (_linearEnemyGrowthPerWave * step)
                             + (_quadraticEnemyGrowthFactor * step * step);
                int candidate = Mathf.RoundToInt((float)raw);
                currentCount = Mathf.Max(currentCount + 1, candidate);
            }

            return currentCount;
        }

        /// <summary>
        /// Calculates the delay between consecutive enemy spawns for <paramref name="waveNumber"/>.
        /// </summary>
        public float GetSpawnIntervalForWave(int waveNumber)
        {
            int clampedWave = Mathf.Clamp(waveNumber, 1, TotalWaves);
            float t = TotalWaves > 1 ? (clampedWave - 1f) / (TotalWaves - 1f) : 0f;
            float minInterval = Mathf.Max(0.05f, _minSpawnIntervalSeconds);
            float baseInterval = Mathf.Max(minInterval, _baseSpawnIntervalSeconds);
            return Mathf.Lerp(baseInterval, minInterval, t);
        }

        /// <summary>
        /// Calculates deterministic, monotonically increasing stat multipliers for <paramref name="waveNumber"/>.
        /// </summary>
        public EnemyWaveScaleMultipliers GetScalingForWave(int waveNumber)
        {
            int clampedWave = Mathf.Clamp(waveNumber, 1, TotalWaves);
            int step = clampedWave - 1;
            float progress01 = TotalWaves > 1 ? step / (float)(TotalWaves - 1) : 0f;

            float healthMult = 1f + (_healthLinearGrowthPerWave * step) + (_healthQuadraticGrowthPerWave * step * step);
            float damageMult = 1f + (_damageLinearGrowthPerWave * step) + (_damageQuadraticGrowthPerWave * step * step);
            float armorBonus = _armorAddedPerWave * step;
            float moveSpeedMult = 1f + (progress01 * _maxMovementSpeedBonusAtWave100);
            float attackSpeedMult = 1f + (progress01 * _maxAttackSpeedBonusAtWave100);
            float goldMult = 1f + (_goldRewardLinearGrowthPerWave * step);

            return new EnemyWaveScaleMultipliers(
                waveNumber: clampedWave,
                healthMultiplier: healthMult,
                damageMultiplier: damageMult,
                flatArmorBonus: armorBonus,
                movementSpeedMultiplier: moveSpeedMult,
                attackSpeedMultiplier: attackSpeedMult,
                goldRewardMultiplier: goldMult);
        }

        public bool IsBossWave(int waveNumber)
        {
            int clampedWave = Mathf.Clamp(waveNumber, 1, TotalWaves);
            return clampedWave == TotalWaves || (clampedWave % BossWaveInterval == 0);
        }

        /// <summary>
        /// Populates <paramref name="spawnQueueOutput"/> with the exact enemy definitions to spawn for <paramref name="waveNumber"/>.
        /// Never produces an empty spawn list.
        /// </summary>
        public void BuildWaveSpawnList(
            int waveNumber,
            List<EnemyDefinition> spawnQueueOutput,
            EnemyDefinition fallbackDefinition,
            IRandomSource random = null)
        {
            if (spawnQueueOutput == null)
            {
                throw new ArgumentNullException(nameof(spawnQueueOutput));
            }

            spawnQueueOutput.Clear();
            IRandomSource rng = random ?? new SystemRandomSource(waveNumber * 7919);

            int totalCount = GetEnemyCountForWave(waveNumber);
            EnemyDefinition safeFallback = fallbackDefinition != null
                ? fallbackDefinition
                : GetFirstValidDefinition();

            var eligibleStandard = new List<WaveArchetypeEntry>();
            var eligibleBosses = new List<WaveArchetypeEntry>();
            int totalStandardWeight = 0;

            if (_archetypeRoster != null)
            {
                for (int i = 0; i < _archetypeRoster.Count; i++)
                {
                    WaveArchetypeEntry entry = _archetypeRoster[i];
                    if (entry.EnemyDefinition == null || entry.UnlockWave > waveNumber)
                    {
                        continue;
                    }

                    if (entry.IsBoss || entry.EnemyDefinition.Category == EnemyArchetypeCategory.Boss)
                    {
                        eligibleBosses.Add(entry);
                    }
                    else
                    {
                        eligibleStandard.Add(entry);
                        totalStandardWeight += Mathf.Max(1, entry.SelectionWeight);
                    }
                }
            }

            int remainingToSchedule = totalCount;

            // On boss waves (every 10th wave and Wave 100), include at least one boss if configured
            if (IsBossWave(waveNumber) && eligibleBosses.Count > 0 && remainingToSchedule > 0)
            {
                int bossIndex = rng.Range(0, eligibleBosses.Count);
                spawnQueueOutput.Add(eligibleBosses[bossIndex].EnemyDefinition);
                remainingToSchedule--;
            }

            for (int i = 0; i < remainingToSchedule; i++)
            {
                if (eligibleStandard.Count == 0 || totalStandardWeight <= 0)
                {
                    spawnQueueOutput.Add(safeFallback);
                    continue;
                }

                int roll = rng.Range(0, totalStandardWeight);
                int cumulative = 0;
                EnemyDefinition chosen = safeFallback;

                for (int j = 0; j < eligibleStandard.Count; j++)
                {
                    cumulative += Mathf.Max(1, eligibleStandard[j].SelectionWeight);
                    if (roll < cumulative)
                    {
                        chosen = eligibleStandard[j].EnemyDefinition;
                        break;
                    }
                }

                spawnQueueOutput.Add(chosen);
            }
        }

        public static WaveProgressionConfig CreateRuntimeDefault(EnemyDefinition defaultEnemy = null)
        {
            var config = CreateInstance<WaveProgressionConfig>();
            if (defaultEnemy != null)
            {
                config._archetypeRoster.Add(new WaveArchetypeEntry(defaultEnemy, unlockWave: 1, selectionWeight: 10, isBoss: false));
            }

            return config;
        }

        private EnemyDefinition GetFirstValidDefinition()
        {
            if (_archetypeRoster != null)
            {
                for (int i = 0; i < _archetypeRoster.Count; i++)
                {
                    if (_archetypeRoster[i].EnemyDefinition != null)
                    {
                        return _archetypeRoster[i].EnemyDefinition;
                    }
                }
            }

            return EnemyDefinition.CreateRuntimeDefault();
        }
    }
}
