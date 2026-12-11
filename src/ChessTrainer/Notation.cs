using System.Text;
using ChessTrainer.Core.Chess;

namespace ChessTrainer;

/// <summary>Moves written the German way (S, L, T, D, K) with move numbers.</summary>
public static class Notation
{
    public static string German(string san)
    {
        var sb = new StringBuilder(san.Length);
        foreach (char c in san) sb.Append(c switch { 'N' => 'S', 'B' => 'L', 'R' => 'T', 'Q' => 'D', _ => c });
        return sb.ToString();
    }

    /// <summary>"1. e4 e5 2. Sf3 …" from a start position and the moves played from it.</summary>
    public static string MoveList(Position start, IEnumerable<string> sans)
    {
        var sb = new StringBuilder();
        int number = start.FullmoveNumber;
        bool white = start.SideToMove == PieceColor.White;
        bool first = true;
        foreach (string san in sans)
        {
            if (white) sb.Append(number).Append(". ");
            else if (first) sb.Append(number).Append("… ");
            sb.Append(German(san)).Append("  ");
            if (!white) number++;
            white = !white;
            first = false;
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>One entry for a move list box: "3. Sf3" or "3… Sc6".</summary>
    public static string Numbered(int ply, string san) =>
        ply % 2 == 0 ? $"{ply / 2 + 1}. {German(san)}" : $"{ply / 2 + 1}… {German(san)}";

    public static string ColorName(PieceColor color) => color == PieceColor.White ? "Weiß" : "Schwarz";
}
