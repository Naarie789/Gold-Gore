using System.Collections.Generic;
using GoldAndGore.Enemies;
using UnityEngine;

namespace GoldAndGore.Combat
{
    /// <summary>
    /// Designer-tunable ScriptableObject configuring the droppable weapon roster,
    /// wave-scaled drop chances (very rare on early basic mobs, good chance on bosses &amp; late waves),
    /// and rarity weight progression.
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponDropConfig", menuName = "GoldAndGore/Combat/Weapon Drop Config")]
    public sealed class WeaponDropConfig : ScriptableObject
    {
        [Header("Droppable Weapon Roster")]
        [SerializeField]
        private List<WeaponDefinition> _droppableWeapons = new List<WeaponDefinition>();

        [Header("Drop Chance Progression [0..1]")]
        [Tooltip("Base drop chance on Wave 1 for regular (Basic/Fast/Tank) enemies (e.g., 0.015 = 1.5% very rare).")]
        [SerializeField]
        [Range(0f, 1f)]
        private float _baseMobDropChance = 0.015f;

        [Tooltip("Additional drop chance added per wave above Wave 1 (e.g., 0.0035 = +0.35% per wave).")]
        [SerializeField]
        [Range(0f, 0.1f)]
        private float _mobDropChancePerWave = 0.0035f;

        [Tooltip("Maximum drop chance cap for regular enemies on late waves.")]
        [SerializeField]
        [Range(0f, 1f)]
        private float _maxMobDropChance = 0.24f;

        [Tooltip("Bonus drop chance added when slaying an Elite enemy.")]
        [SerializeField]
        [Range(0f, 1f)]
        private float _eliteDropChanceBonus = 0.14f;

        [Tooltip("Base drop chance when slaying a Boss enemy (e.g., 0.80 = 80%).")]
        [SerializeField]
        [Range(0f, 1f)]
        private float _bossDropChance = 0.80f;

        [Header("Duplicate / Full-Arsenal Fallback")]
        [Tooltip("Bonus gold awarded if a weapon drop triggers after all roster weapons are already unlocked.")]
        [SerializeField]
        [Min(0)]
        private int _allUnlockedBonusGoldPerWave = 15;

        [Header("Base Rarity Weights")]
        [SerializeField]
        [Min(0.1f)]
        private float _commonWeight = 50f;

        [SerializeField]
        [Min(0.1f)]
        private float _uncommonWeight = 32f;

        [SerializeField]
        [Min(0.1f)]
        private float _rareWeight = 18f;

        [SerializeField]
        [Min(0.1f)]
        private float _epicWeight = 8f;

        [SerializeField]
        [Min(0.1f)]
        private float _legendaryWeight = 2.5f;

        public IReadOnlyList<WeaponDefinition> DroppableWeapons => _droppableWeapons;
        public float BaseMobDropChance => Mathf.Clamp01(_baseMobDropChance);
        public float MobDropChancePerWave => Mathf.Max(0f, _mobDropChancePerWave);
        public float MaxMobDropChance => Mathf.Clamp01(_maxMobDropChance);
        public float EliteDropChanceBonus => Mathf.Clamp01(_eliteDropChanceBonus);
        public float BossDropChance => Mathf.Clamp01(_bossDropChance);
        public int AllUnlockedBonusGoldPerWave => Mathf.Max(0, _allUnlockedBonusGoldPerWave);

        public float CalculateDropChance(EnemyArchetypeCategory category, int waveNumber)
        {
            int safeWave = Mathf.Max(1, waveNumber);
            float waveBonus = (safeWave - 1) * MobDropChancePerWave;

            if (category == EnemyArchetypeCategory.Boss)
            {
                return Mathf.Clamp01(BossDropChance + (waveBonus * 0.5f));
            }

            float mobChance = Mathf.Min(MaxMobDropChance, BaseMobDropChance + waveBonus);
            if (category == EnemyArchetypeCategory.Elite)
            {
                mobChance = Mathf.Clamp01(mobChance + EliteDropChanceBonus);
            }

            return mobChance;
        }

        public float GetRarityWeight(WeaponRarity rarity, EnemyArchetypeCategory category, int waveNumber)
        {
            float baseWeight;
            switch (rarity)
            {
                case WeaponRarity.Common:
                    baseWeight = _commonWeight;
                    break;
                case WeaponRarity.Uncommon:
                    baseWeight = _uncommonWeight;
                    break;
                case WeaponRarity.Rare:
                    baseWeight = _rareWeight;
                    break;
                case WeaponRarity.Epic:
                    baseWeight = _epicWeight;
                    break;
                case WeaponRarity.Legendary:
                    baseWeight = _legendaryWeight;
                    break;
                default:
                    baseWeight = 1f;
                    break;
            }

            // Late waves and Bosses shift odds toward higher-rarity weapons
            float waveProgress01 = Mathf.Clamp01((Mathf.Max(1, waveNumber) - 1) / 80f);
            float bossBonus = category == EnemyArchetypeCategory.Boss ? 1f : (category == EnemyArchetypeCategory.Elite ? 0.35f : 0f);

            switch (rarity)
            {
                case WeaponRarity.Common:
                    return Mathf.Max(2f, baseWeight * Mathf.Lerp(1f, 0.25f, waveProgress01) * (category == EnemyArchetypeCategory.Boss ? 0.15f : 1f));
                case WeaponRarity.Uncommon:
                    return Mathf.Max(4f, baseWeight * Mathf.Lerp(1f, 0.70f, waveProgress01));
                case WeaponRarity.Rare:
                    return baseWeight * (1f + (waveProgress01 * 1.4f) + (bossBonus * 1.2f));
                case WeaponRarity.Epic:
                    return baseWeight * (1f + (waveProgress01 * 2.5f) + (bossBonus * 2.4f));
                case WeaponRarity.Legendary:
                    return baseWeight * (1f + (waveProgress01 * 4.0f) + (bossBonus * 4.5f));
                default:
                    return Mathf.Max(0.1f, baseWeight);
            }
        }

        public static WeaponDropConfig CreateRuntimeDefault(IList<WeaponDefinition> weapons = null)
        {
            var config = CreateInstance<WeaponDropConfig>();
            if (weapons != null)
            {
                for (int i = 0; i < weapons.Count; i++)
                {
                    if (weapons[i] != null)
                    {
                        config._droppableWeapons.Add(weapons[i]);
                    }
                }
            }

            return config;
        }
    }
}
