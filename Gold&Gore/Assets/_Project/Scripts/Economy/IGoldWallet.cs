using System;

namespace GoldAndGore.Economy
{
    /// <summary>
    /// Authoritative contract for the player's gold balance and validated gold transactions.
    /// </summary>
    public interface IGoldWallet
    {
        int CurrentGold { get; }
        int TotalGoldEarned { get; }
        int TotalGoldSpent { get; }

        /// <summary>
        /// Raised when the gold balance changes: (previousBalance, newBalance, delta).
        /// </summary>
        event Action<int, int, int> GoldChanged;

        bool CanAfford(int amount);
        bool TryAddGold(int amount, object source = null);
        bool TrySpendGold(int amount, object source = null);
        void Reset(int startingGold = 0);
    }
}
