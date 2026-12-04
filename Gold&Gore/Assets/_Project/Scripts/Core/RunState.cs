namespace GoldAndGore.Core
{
    /// <summary>
    /// High-level run flow state used to gate gameplay actions, timers, cursor lock, and intermission menus.
    /// </summary>
    public enum RunState
    {
        WaitingToStart = 0,
        Playing = 1,
        Intermission = 2,
        Paused = 3,
        GameOver = 4,
        Victory = 5,
        MainMenu = 6,
        IntroCinematic = 7
    }
}
