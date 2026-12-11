using ChessTrainer.Core.Chess;

namespace ChessTrainer.Core.Training;

/// <summary>A question about a hidden position: where is a piece, or what stands on a square.</summary>
public sealed record BlindQuestion(int? Square, Piece? Piece)
{
    /// <summary>"Where is …?" questions name a piece that exists exactly once; the answer is its square.</summary>
    public bool AsksForSquare => Piece != null;
}

public static class BlindQuiz
{
    /// <summary>
    /// Mixed questions: "where is the white queen?" (only pieces that are unique, so the answer is clear) and
    /// "what stands on e4?" (squares with a piece and some empty ones near the action).
    /// </summary>
    public static List<BlindQuestion> Questions(Position position, Random random, int count = 5)
    {
        var unique = new List<(Piece Piece, int Square)>();
        var groups = Enumerable.Range(0, 64).Where(sq => !position[sq].IsNone).GroupBy(sq => position[sq]);
        foreach (var group in groups)
            if (group.Count() == 1) unique.Add((group.Key, group.First()));
        var occupied = Enumerable.Range(0, 64).Where(sq => !position[sq].IsNone).ToList();
        var empty = Enumerable.Range(0, 64).Where(sq => position[sq].IsNone && Square.Rank(sq) is >= 2 and <= 5).ToList();

        var questions = new List<BlindQuestion>();
        var usedSquares = new HashSet<int>();
        for (int i = 0; i < count * 4 && questions.Count < count; i++)
        {
            int kind = random.Next(10);
            if (kind < 5 && unique.Count > 0)
            {
                var (piece, square) = unique[random.Next(unique.Count)];
                if (usedSquares.Add(square)) questions.Add(new BlindQuestion(null, piece));
            }
            else
            {
                var pool = kind < 8 || empty.Count == 0 ? occupied : empty;
                int square = pool[random.Next(pool.Count)];
                if (usedSquares.Add(square)) questions.Add(new BlindQuestion(square, null));
            }
        }
        return questions;
    }

    /// <summary>The square holding a unique piece (for "where is" questions).</summary>
    public static int Find(Position position, Piece piece) =>
        Enumerable.Range(0, 64).First(sq => position[sq] == piece);
}
