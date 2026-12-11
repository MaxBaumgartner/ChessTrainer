namespace ChessTrainer.Core.Training;

/// <summary>Puzzle Rush: puzzles get harder with every one solved; three mistakes or the clock end it.</summary>
public static class Rush
{
    public static readonly (string Key, string Name, TimeSpan? Time)[] Modes =
    [
        ("3", "3 Minuten", TimeSpan.FromMinutes(3)),
        ("5", "5 Minuten", TimeSpan.FromMinutes(5)),
        ("ueberleben", "Überleben", null)
    ];

    public const int Strikes = 3;

    /// <summary>The rating range for the next puzzle after <paramref name="solved"/> solved ones.</summary>
    public static (int Min, int Max) Band(int solved)
    {
        int target = 600 + 45 * solved;
        return (target - 60, target + 60);
    }
}
