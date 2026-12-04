using System;
using System.Collections.Generic;
using GoldAndGore.Core;
using GoldAndGore.Economy;

namespace GoldAndGore.Combat
{
    /// <summary>
    /// Tracks the player's owned <see cref="WeaponInstance"/>s for the current run,
    /// allowing indefinite drops (including the same weapon at different wave levels),
    /// between-wave switching, and selling unequipped weapons for gold.
    /// </summary>
    public sealed class PlayerWeaponInventory
    {
        private readonly List<WeaponInstance> _ownedWeapons = new List<WeaponInstance>(32);
        private readonly MeleeWeaponController _weaponController;
        private readonly IRunStateProvider _runStateProvider;

        private WeaponDefinition _starterWeaponDefinition;
        private WeaponInstance _equippedWeapon;

        public IReadOnlyList<WeaponInstance> OwnedWeapons => _ownedWeapons;
        public WeaponInstance EquippedWeapon => _equippedWeapon;
        public int OwnedCount => _ownedWeapons.Count;

        public event Action<WeaponInstance> WeaponUnlocked;
        public event Action<WeaponInstance> WeaponEquipped;
        public event Action<WeaponInstance, int> WeaponSold;

        public PlayerWeaponInventory(
            MeleeWeaponController weaponController,
            WeaponDefinition starterWeapon = null,
            IRunStateProvider runStateProvider = null)
        {
            _weaponController = weaponController;
            _runStateProvider = runStateProvider;
            ResetToStarter(starterWeapon != null ? starterWeapon : weaponController?.EquippedWeapon);
        }

        public WeaponInstance AddDroppedWeapon(WeaponDefinition definition, int waveNumber)
        {
            if (definition == null)
            {
                return null;
            }

            var instance = new WeaponInstance(definition, level: waveNumber, acquiredWave: waveNumber);
            _ownedWeapons.Add(instance);
            WeaponUnlocked?.Invoke(instance);
            return instance;
        }

        public bool CanSwitchOrSellWeaponsNow()
        {
            if (_runStateProvider == null)
            {
                return true;
            }

            RunState state = _runStateProvider.CurrentState;
            return state == RunState.Intermission || state == RunState.WaitingToStart;
        }

        public bool TryEquipWeapon(WeaponInstance weaponInstance)
        {
            if (weaponInstance == null || !_ownedWeapons.Contains(weaponInstance))
            {
                return false;
            }

            if (!CanSwitchOrSellWeaponsNow())
            {
                return false;
            }

            _equippedWeapon = weaponInstance;
            _weaponController?.EquipWeapon(weaponInstance);
            WeaponEquipped?.Invoke(weaponInstance);
            return true;
        }

        public bool TrySellWeapon(
            WeaponInstance weaponInstance,
            int currentWave,
            IGoldWallet wallet,
            out int goldEarned)
        {
            goldEarned = 0;

            if (weaponInstance == null || wallet == null || !_ownedWeapons.Contains(weaponInstance))
            {
                return false;
            }

            if (!CanSwitchOrSellWeaponsNow())
            {
                return false;
            }

            // Never allow selling the currently equipped weapon or the last weapon in the inventory
            if (weaponInstance == _equippedWeapon || _ownedWeapons.Count <= 1)
            {
                return false;
            }

            int sellValue = weaponInstance.CalculateSellValue(currentWave);
            if (!wallet.TryAddGold(sellValue, this))
            {
                return false;
            }

            _ownedWeapons.Remove(weaponInstance);
            goldEarned = sellValue;
            WeaponSold?.Invoke(weaponInstance, goldEarned);
            return true;
        }

        public void ResetToStarter(WeaponDefinition starterWeapon = null)
        {
            if (starterWeapon != null)
            {
                _starterWeaponDefinition = starterWeapon;
            }

            _ownedWeapons.Clear();
            WeaponDefinition def = _starterWeaponDefinition ?? _weaponController?.EquippedWeapon;
            if (def != null)
            {
                var starterInstance = new WeaponInstance(def, level: 1, acquiredWave: 1);
                _ownedWeapons.Add(starterInstance);
                _equippedWeapon = starterInstance;
                _weaponController?.EquipWeapon(starterInstance);
                WeaponEquipped?.Invoke(starterInstance);
            }
            else
            {
                _equippedWeapon = null;
            }
        }

        public void RestoreInventory(IReadOnlyList<WeaponInstance> weapons, int equippedIndex)
        {
            _ownedWeapons.Clear();
            if (weapons != null)
            {
                for (int i = 0; i < weapons.Count; i++)
                {
                    if (weapons[i] != null && weapons[i].Definition != null)
                    {
                        _ownedWeapons.Add(weapons[i]);
                    }
                }
            }

            if (_ownedWeapons.Count == 0)
            {
                ResetToStarter(_starterWeaponDefinition);
                return;
            }

            int safeIndex = equippedIndex >= 0 && equippedIndex < _ownedWeapons.Count ? equippedIndex : 0;
            _equippedWeapon = _ownedWeapons[safeIndex];
            _weaponController?.EquipWeapon(_equippedWeapon);
            WeaponEquipped?.Invoke(_equippedWeapon);
        }
    }
}
