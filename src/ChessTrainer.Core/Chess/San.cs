using System.Text;

namespace ChessTrainer.Core.Chess;

/// <summary>Standard algebraic notation (Nf3, exd5, O-O, e8=Q+): writing and reading moves.</summary>
public static class San
{
    public static string ToSan(Position position, Move move)
    {
        var piece = position[move.From];
        var sb = new StringBuilder();
        if (position.IsCastling(move))
            sb.Append(Square.File(move.To) == 6 ? "O-O" : "O-O-O");
        else if (piece.Type == PieceType.Pawn)
        {
            if (position.IsCapture(move)) sb.Append((char)('a' + Square.File(move.From))).Append('x');
            sb.Append(Square.Name(move.To));
            if (move.Promotion != PieceType.None) sb.Append('=').Append(Letter(move.Promotion));
        }
        else
        {
            sb.Append(Letter(piece.Type));
            var rivals = position.LegalMoves()
                .Where(m => m.To == move.To && m.From != move.From && position[m.From] == piece).ToList();
            if (rivals.Count > 0)
            {
                bool sameFile = rivals.Any(m => Square.File(m.From) == Square.File(move.From));
                bool sameRank = rivals.Any(m => Square.Rank(m.From) == Square.Rank(move.From));
                if (!sameFile) sb.Append((char)('a' + Square.File(move.From)));
                else if (!sameRank) sb.Append((char)('1' + Square.Rank(move.From)));
                else sb.Append(Square.Name(move.From));
            }
            if (position.IsCapture(move)) sb.Append('x');
            sb.Append(Square.Name(move.To));
        }
        var next = position.Play(move);
        if (next.IsCheckmate) sb.Append('#');
        else if (next.IsCheck) sb.Append('+');
        return sb.ToString();
    }

    /// <summary>Finds the legal move a SAN string means; throws when none or several match.</summary>
    public static Move Parse(Position position, string san)
    {
        string clean = san.Trim().TrimEnd('+', '#', '!', '?').Replace("0-0-0", "O-O-O").Replace("0-0", "O-O");
        var matches = position.LegalMoves().Where(m => Strip(ToSan(position, m)) == clean).ToList();
        if (matches.Count == 1) return matches[0];
        // Allow over-specified moves such as "Ngf3" when "Nf3" is enough, or "e8Q" without "=".
        var loose = position.LegalMoves().Where(m => Loose(position, m, clean)).ToList();
        return loose.Count == 1
            ? loose[0]
            : throw new FormatException($"'{san}' is {(loose.Count == 0 ? "not a legal move" : "ambiguous")} in {position.ToFen()}.");
    }

    /// <summary>Plays a list of SAN moves from a position and returns the moves and the final position.</summary>
    public static (List<Move> Moves, Position End) PlayLine(Position start, IEnumerable<string> sans)
    {
        var moves = new List<Move>();
        var position = start;
        foreach (string san in sans)
        {
            var move = Parse(position, san);
            moves.Add(move);
            position = position.Play(move);
        }
        return (moves, position);
    }

    /// <summary>Splits a move list like "1. e4 e5 2. Nf3 Nc6" into its moves.</summary>
    public static IEnumerable<string> Tokens(string line) =>
        line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Contains('.') ? t[(t.LastIndexOf('.') + 1)..] : t)
            .Where(t => t.Length > 0 && t is not ("1-0" or "0-1" or "1/2-1/2" or "*"));

    private static string Strip(string san) => san.TrimEnd('+', '#');

    private static bool Loose(Position position, Move move, string clean)
    {
        string normal = Strip(ToSan(position, move));
        if (normal.Replace("=", "") == clean.Replace("=", "")) return true;
        if (position[move.From].Type is PieceType.Pawn or PieceType.King) return false;
        // Piece letter, any from-hint, optional x, target square.
        string target = Square.Name(move.To);
        if (!clean.EndsWith(target, StringComparison.Ordinal) || clean[0] != Letter(position[move.From].Type)) return false;
        string hint = clean[1..^2].Replace("x", "");
        string from = Square.Name(move.From);
        return hint.Length == 0 || from.Contains(hint, StringComparison.Ordinal);
    }

    private static char Letter(PieceType type) => type switch
    {
        PieceType.Knight => 'N', PieceType.Bishop => 'B', PieceType.Rook => 'R', PieceType.Queen => 'Q', PieceType.King => 'K', _ => 'P'
    };
}
