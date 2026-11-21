using System;

namespace GoldAndGore.Core
{
    /// <summary>
    /// Read/write contract for observing and transitioning the active <see cref="RunState"/>.
    /// </summary>
    public interface IRunStateProvider
    {
        RunState CurrentState { get; }
        bool IsGameplayActive { get; }
        bool IsIntermission { get; }
        bool IsRunEnded { get; }

        event Action<RunState, RunState> StateChanged;
    }
}
