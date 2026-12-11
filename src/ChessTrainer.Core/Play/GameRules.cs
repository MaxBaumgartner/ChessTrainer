using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Play;

public enum GameEnd { Checkmate, Stalemate, Repetition, FiftyMoves, InsufficientMaterial }

/// <summary>Result of a finished game: the winner (null for a draw) and why.</summary>
public sealed record GameResult(PieceColor? Winner, GameEnd Reason)
{
    public string Text => Reason switch
    {
        GameEnd.Checkmate => $"Schachmatt – {(Winner == PieceColor.White ? "Weiß" : "Schwarz")} gewinnt",
        GameEnd.Stalemate => "Patt – Remis",
        GameEnd.Repetition => "Dreimalige Wiederholung – Remis",
        GameEnd.FiftyMoves => "50-Züge-Regel – Remis",
        _ => "Zu wenig Material – Remis"
    };
}

public static class GameRules
{
    /// <summary>The result after the last position of a game, or null while it goes on.</summary>
    public static GameResult? Result(IReadOnlyList<Position> history)
    {
        var position = history[^1];
        if (position.LegalMoves().Count == 0)
            return position.IsCheck ? new GameResult(position.SideToMove.Other(), GameEnd.Checkmate) : new GameResult(null, GameEnd.Stalemate);
        if (position.HalfmoveClock >= 100) return new GameResult(null, GameEnd.FiftyMoves);
        if (InsufficientMaterial(position)) return new GameResult(null, GameEnd.InsufficientMaterial);
        string key = Key(position);
        if (history.Count(p => Key(p) == key) >= 3) return new GameResult(null, GameEnd.Repetition);
        return null;
    }

    /// <summary>Board, side to move, castling and en passant: what makes two positions "the same".</summary>
    public static string Key(Position position) => string.Join(' ', position.ToFen().Split(' ').Take(4));

    /// <summary>King against king, or king and one minor piece against king.</summary>
    public static bool InsufficientMaterial(Position position)
    {
        var pieces = Enumerable.Range(0, 64).Select(sq => position[sq]).Where(p => !p.IsNone && p.Type != PieceType.King).ToList();
        return pieces.Count == 0 || pieces.Count == 1 && pieces[0].Type is PieceType.Bishop or PieceType.Knight;
    }
}
