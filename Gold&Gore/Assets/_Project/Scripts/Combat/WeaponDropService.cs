using System.Collections.Generic;
using GoldAndGore.Core;
using GoldAndGore.Enemies;
using UnityEngine;

namespace GoldAndGore.Combat
{
    public readonly struct WeaponDropOutcome
    {
        public readonly bool DroppedWeapon;
        public readonly WeaponInstance WeaponInstance;

        public WeaponDropOutcome(bool droppedWeapon, WeaponInstance weaponInstance)
        {
            DroppedWeapon = droppedWeapon;
            WeaponInstance = weaponInstance;
        }
    }

    /// <summary>
    /// Evaluates weapon drop rolls on confirmed enemy kills using deterministic-friendly <see cref="IRandomSource"/>
    /// and wave-scaled probabilities. Weapons can drop indefinitely at any wave with a Level matching the wave.
    /// </summary>
    public sealed class WeaponDropService
    {
        private readonly WeaponDropConfig _config;
        private readonly PlayerWeaponInventory _inventory;
        private readonly IRandomSource _random;
        private readonly List<WeaponDefinition> _eligibleBuffer = new List<WeaponDefinition>(24);

        public WeaponDropConfig Config => _config;

        public WeaponDropService(
            WeaponDropConfig config,
            PlayerWeaponInventory inventory,
            IRandomSource randomSource = null)
        {
            _config = config != null ? config : WeaponDropConfig.CreateRuntimeDefault();
            _inventory = inventory;
            _random = randomSource ?? new SystemRandomSource();
        }

        public WeaponDropOutcome RollDropForEnemyKill(EnemyArchetypeCategory category, int waveNumber)
        {
            if (_config == null || _inventory == null)
            {
                return default;
            }

            float dropChance = _config.CalculateDropChance(category, waveNumber);
            if (_random.NextFloat01() > dropChance)
            {
                return default;
            }

            _eligibleBuffer.Clear();
            IReadOnlyList<WeaponDefinition> roster = _config.DroppableWeapons;
            for (int i = 0; i < roster.Count; i++)
            {
                WeaponDefinition candidate = roster[i];
                if (candidate != null)
                {
                    _eligibleBuffer.Add(candidate);
                }
            }

            if (_eligibleBuffer.Count == 0)
            {
                return default;
            }

            float totalWeight = 0f;
            for (int i = 0; i < _eligibleBuffer.Count; i++)
            {
                totalWeight += _config.GetRarityWeight(_eligibleBuffer[i].Rarity, category, waveNumber);
            }

            float roll = _random.Range(0f, totalWeight);
            float cumulative = 0f;
            WeaponDefinition selected = _eligibleBuffer[_eligibleBuffer.Count - 1];

            for (int i = 0; i < _eligibleBuffer.Count; i++)
            {
                cumulative += _config.GetRarityWeight(_eligibleBuffer[i].Rarity, category, waveNumber);
                if (roll <= cumulative)
                {
                    selected = _eligibleBuffer[i];
                    break;
                }
            }

            WeaponInstance dropped = _inventory.AddDroppedWeapon(selected, Mathf.Max(1, waveNumber));
            return dropped != null
                ? new WeaponDropOutcome(droppedWeapon: true, weaponInstance: dropped)
                : default;
        }
    }
}
