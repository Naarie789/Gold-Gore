namespace GoldAndGore.Waves
{
    /// <summary>
    /// Explicit states of the 100-wave arena state machine.
    /// </summary>
    public enum WaveProgressionState
    {
        WaitingToStart = 0,
        Preparing = 1,
        Spawning = 2,
        InProgress = 3,
        Completing = 4,
        Intermission = 5,
        Finished = 6
    }
}
