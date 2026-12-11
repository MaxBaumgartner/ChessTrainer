namespace ChessTrainer.Core.Chess;

/// <summary>Squares are numbered 0 (a1) to 63 (h8): index = rank * 8 + file.</summary>
public static class Square
{
    public static int File(int square) => square & 7;
    public static int Rank(int square) => square >> 3;
    public static int Of(int file, int rank) => rank * 8 + file;
    public static bool OnBoard(int file, int rank) => file is >= 0 and < 8 && rank is >= 0 and < 8;

    public static string Name(int square) => $"{(char)('a' + File(square))}{(char)('1' + Rank(square))}";

    public static int Parse(string name)
    {
        if (name.Length != 2 || name[0] is < 'a' or > 'h' || name[1] is < '1' or > '8')
            throw new FormatException($"'{name}' is not a square.");
        return Of(name[0] - 'a', name[1] - '1');
    }

    /// <summary>True for the dark squares (a1 is dark).</summary>
    public static bool IsDark(int square) => (File(square) + Rank(square)) % 2 == 0;
}
