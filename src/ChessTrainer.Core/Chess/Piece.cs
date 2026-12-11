namespace ChessTrainer.Core.Chess;

public enum PieceColor : byte { White = 0, Black = 1 }

public enum PieceType : byte { None = 0, Pawn, Knight, Bishop, Rook, Queen, King }

/// <summary>A piece on a square, or <see cref="None"/> for an empty square.</summary>
public readonly record struct Piece(PieceType Type, PieceColor Color)
{
    public static readonly Piece None = new(PieceType.None, PieceColor.White);

    public bool IsNone => Type == PieceType.None;

    /// <summary>The FEN letter: upper case for White, lower case for Black.</summary>
    public char Letter
    {
        get
        {
            char c = Type switch
            {
                PieceType.Pawn => 'p', PieceType.Knight => 'n', PieceType.Bishop => 'b',
                PieceType.Rook => 'r', PieceType.Queen => 'q', PieceType.King => 'k', _ => '.'
            };
            return Color == PieceColor.White ? char.ToUpperInvariant(c) : c;
        }
    }

    public static Piece FromLetter(char letter)
    {
        var type = char.ToLowerInvariant(letter) switch
        {
            'p' => PieceType.Pawn, 'n' => PieceType.Knight, 'b' => PieceType.Bishop,
            'r' => PieceType.Rook, 'q' => PieceType.Queen, 'k' => PieceType.King,
            _ => throw new FormatException($"'{letter}' is not a piece.")
        };
        return new Piece(type, char.IsUpper(letter) ? PieceColor.White : PieceColor.Black);
    }

    public override string ToString() => IsNone ? "." : Letter.ToString();
}

public static class PieceColorExtensions
{
    public static PieceColor Other(this PieceColor color) => color == PieceColor.White ? PieceColor.Black : PieceColor.White;
}
