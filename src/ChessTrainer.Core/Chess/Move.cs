namespace ChessTrainer.Core.Chess;

/// <summary>A move from one square to another, with the piece a pawn turns into on the last rank.</summary>
public readonly record struct Move(int From, int To, PieceType Promotion = PieceType.None)
{
    /// <summary>The move in UCI form, e.g. "e2e4" or "e7e8q".</summary>
    public string Uci => Square.Name(From) + Square.Name(To) + Promotion switch
    {
        PieceType.Queen => "q", PieceType.Rook => "r", PieceType.Bishop => "b", PieceType.Knight => "n", _ => ""
    };

    public static Move ParseUci(string uci)
    {
        if (uci.Length is not (4 or 5)) throw new FormatException($"'{uci}' is not a UCI move.");
        var promotion = uci.Length == 5
            ? char.ToLowerInvariant(uci[4]) switch
            {
                'q' => PieceType.Queen, 'r' => PieceType.Rook, 'b' => PieceType.Bishop, 'n' => PieceType.Knight,
                _ => throw new FormatException($"'{uci}' has an unknown promotion.")
            }
            : PieceType.None;
        return new Move(Square.Parse(uci[..2]), Square.Parse(uci[2..4]), promotion);
    }

    public override string ToString() => Uci;
}
