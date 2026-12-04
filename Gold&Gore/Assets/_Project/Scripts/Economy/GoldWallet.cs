using System;
using UnityEngine;

namespace GoldAndGore.Economy
{
    /// <summary>
    /// Runtime gold wallet managing validated reward additions and gamble deductions.
    /// Prevents negative balances, duplicate/invalid negative transactions, and integer overflow.
    /// </summary>
    [Serializable]
    public sealed class GoldWallet : IGoldWallet
    {
        private int _currentGold;
        private int _totalGoldEarned;
        private int _totalGoldSpent;

        public int CurrentGold => _currentGold;
        public int TotalGoldEarned => _totalGoldEarned;
        public int TotalGoldSpent => _totalGoldSpent;

        public event Action<int, int, int> GoldChanged;

        public GoldWallet(int startingGold = 0)
        {
            Reset(startingGold);
        }

        public bool CanAfford(int amount)
        {
            return amount >= 0 && _currentGold >= amount;
        }

        public bool TryAddGold(int amount, object source = null)
        {
            if (amount <= 0)
            {
                return false;
            }

            int previous = _currentGold;
            long sum = (long)_currentGold + amount;
            _currentGold = sum > int.MaxValue ? int.MaxValue : (int)sum;

            int actualAdded = _currentGold - previous;
            if (actualAdded <= 0)
            {
                return false;
            }

            long earnedSum = (long)_totalGoldEarned + actualAdded;
            _totalGoldEarned = earnedSum > int.MaxValue ? int.MaxValue : (int)earnedSum;

            GoldChanged?.Invoke(previous, _currentGold, actualAdded);
            return true;
        }

        public bool TrySpendGold(int amount, object source = null)
        {
            if (amount <= 0 || !CanAfford(amount))
            {
                return false;
            }

            int previous = _currentGold;
            _currentGold -= amount;

            long spentSum = (long)_totalGoldSpent + amount;
            _totalGoldSpent = spentSum > int.MaxValue ? int.MaxValue : (int)spentSum;

            GoldChanged?.Invoke(previous, _currentGold, -amount);
            return true;
        }

        public void Reset(int startingGold = 0)
        {
            int previous = _currentGold;
            _currentGold = Mathf.Max(0, startingGold);
            _totalGoldEarned = _currentGold;
            _totalGoldSpent = 0;

            if (previous != _currentGold)
            {
                GoldChanged?.Invoke(previous, _currentGold, _currentGold - previous);
            }
        }

        public void RestoreState(int currentGold, int totalGoldEarned, int totalGoldSpent)
        {
            int previous = _currentGold;
            _currentGold = Mathf.Max(0, currentGold);
            _totalGoldEarned = Mathf.Max(_currentGold, totalGoldEarned);
            _totalGoldSpent = Mathf.Max(0, totalGoldSpent);

            if (previous != _currentGold)
            {
                GoldChanged?.Invoke(previous, _currentGold, _currentGold - previous);
            }
        }
    }
}
