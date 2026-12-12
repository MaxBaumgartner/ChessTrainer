using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Play;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Core.Games;

/// <summary>The engine's view of one position, from the side to move: the best three moves and their scores.</summary>
public sealed record PositionEval(int? Cp, int? Mate, string Best, int? SecondCp, int? SecondMate,
    string Second = "", int? ThirdCp = null, int? ThirdMate = null)
{
    [System.Text.Json.Serialization.JsonIgnore] public double Win => Winning.Percent(Cp, Mate);
    [System.Text.Json.Serialization.JsonIgnore]
    public double? ThirdWin => ThirdCp == null && ThirdMate == null ? null : Winning.Percent(ThirdCp, ThirdMate);
    [System.Text.Json.Serialization.JsonIgnore]
    public double? SecondWin => SecondCp == null && SecondMate == null ? null : Winning.Percent(SecondCp, SecondMate);
}

/// <summary>What an analysed game keeps on disk.</summary>
public sealed class GameAnalysis
{
    public const int CurrentVersion = 1;
    public int Version { get; set; }
    /// <summary>One per position, the start position first.</summary>
    public List<PositionEval> Evals { get; set; } = [];
    public double? WhiteAccuracy { get; set; }
    public double? BlackAccuracy { get; set; }
    /// <summary>Puzzles from White's and Black's blunders.</summary>
    public List<Puzzle> WhiteBlunders { get; set; } = [];
    public List<Puzzle> BlackBlunders { get; set; } = [];
}

/// <summary>Scores as winning chances and accuracy, with the formulas Lichess publishes.</summary>
public static class Winning
{
    public static double Percent(int? cp, int? mate)
    {
        if (mate is { } m) return m > 0 ? 100 : 0;
        return 50 + 50 * (2 / (1 + Math.Exp(-0.00368208 * Math.Clamp(cp ?? 0, -1000, 1000))) - 1);
    }

    /// <summary>0–100 for a move that lowers the winning chance by this many percent.</summary>
    public static double MoveAccuracy(double loss) =>
        Math.Clamp(103.1668100711649 * Math.Exp(-0.04354415386753951 * Math.Max(0, loss)) - 3.166924740191411 + 1, 0, 100);

    /// <summary>
    /// One side's accuracy for a game: the mean of a harmonic mean (punishes single blunders) and a mean that gives
    /// moves in sharp phases more weight. <paramref name="whiteWins"/> is White's chance in every position.
    /// </summary>
    public static double? GameAccuracy(IReadOnlyList<double> whiteWins, bool white)
    {
        int moves = whiteWins.Count - 1;
        int window = Math.Clamp(moves / 10, 2, 8);
        double weighted = 0, weights = 0, inverse = 0;
        int count = 0;
        for (int i = white ? 0 : 1; i < moves; i += 2)
        {
            double loss = white ? whiteWins[i] - whiteWins[i + 1] : whiteWins[i + 1] - whiteWins[i];
            double accuracy = MoveAccuracy(loss);
            int from = Math.Clamp(i + 2 - window, 0, Math.Max(0, whiteWins.Count - window));
            var part = whiteWins.Skip(from).Take(window).ToList();
            double mean = part.Average();
            double weight = Math.Clamp(Math.Sqrt(part.Average(w => (w - mean) * (w - mean))), 0.5, 12);
            weighted += accuracy * weight;
            weights += weight;
            inverse += 1 / Math.Max(1, accuracy);
            count++;
        }
        return count == 0 ? null : (weighted / weights + count / inverse) / 2;
    }
}

public enum MoveClass { Book, Brilliant, Great, Best, Excellent, Good, Inaccuracy, Mistake, Blunder }

/// <summary>One move of a reviewed game. <paramref name="Loss"/> is the winning chance it cost, in percent.</summary>
public sealed record ReviewMove(int Ply, Move Move, string San, Position Before, Position After, MoveClass Class,
    double Loss, Move? Best, string BestSan)
{
    public PieceColor Side => Before.SideToMove;
}

/// <summary>A game with its moves judged. Built from the stored evaluations, so the rules can change without a new analysis.</summary>
public sealed class GameReview
{
    public PlayedGame Game { get; }
    public IReadOnlyList<PositionEval> Evals { get; }
    public IReadOnlyList<ReviewMove> Moves { get; }
    /// <summary>White's winning chance in every position, 0–100.</summary>
    public IReadOnlyList<double> WhiteWins { get; }

    /// <summary>Every position of the built-in opening lines.</summary>
    private static readonly Lazy<HashSet<string>> Book = new(() =>
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in Openings.All.SelectMany(o => o.Lines))
        {
            var position = Position.Start;
            foreach (var move in line.Line) known.Add(Key(position = position.Play(move)));
        }
        return known;
    });

    internal static string Key(Position position) => string.Join(' ', position.ToFen().Split(' ').Take(3));

    public GameReview(PlayedGame game, IReadOnlyList<PositionEval> evals)
    {
        Game = game;
        Evals = evals;
        var positions = Positions(game);
        if (evals.Count != positions.Count) throw new ArgumentException("One evaluation per position is needed.", nameof(evals));
        WhiteWins = positions.Select((p, i) => p.Position.SideToMove == PieceColor.White ? evals[i].Win : 100 - evals[i].Win).ToList();
        var moves = new List<ReviewMove>();
        bool book = true;
        for (int i = 1; i < positions.Count; i++)
        {
            var before = positions[i - 1].Position;
            var after = positions[i].Position;
            var move = positions[i].Move!.Value;
            var eval = evals[i - 1];
            Move? best = eval.Best.Length >= 4 ? Move.ParseUci(eval.Best) : null;
            bool isBest = best == move;
            double loss = isBest ? 0 : Math.Max(0, eval.Win - (100 - evals[i].Win));
            book = book && Book.Value.Contains(Key(after));
            bool recapture = i >= 2 && positions[i - 1].Move is { } p && p.To == move.To && positions[i - 2].Position.IsCapture(p);
            var kind = book && loss <= 5 ? MoveClass.Book : Judge(before, after, move, eval, isBest, loss, recapture);
            string bestSan = best is { } b && before.IsLegal(b) ? San.ToSan(before, b) : "";
            moves.Add(new ReviewMove(i - 1, move, San.ToSan(before, move), before, after, kind, loss, best, bestSan));
        }
        Moves = moves;
    }

    /// <summary>The positions of a game with the move that led to each.</summary>
    public static List<(Position Position, Move? Move)> Positions(PlayedGame game)
    {
        var result = new List<(Position, Move?)> { (Position.Start, null) };
        var position = Position.Start;
        foreach (string san in San.Tokens(game.Moves))
        {
            var move = San.Parse(position, san);
            position = position.Play(move);
            result.Add((position, move));
        }
        return result;
    }

    private static MoveClass Judge(Position before, Position after, Move move, PositionEval eval, bool isBest, double loss, bool recapture)
    {
        // Brilliant: gives up material, is (nearly) the best, leaves a good position, and there was no easy win anyway.
        if (eval.SecondWin is { } other)
        {
            // In a dead-drawn position, where other moves do just as well, giving something away is nothing special.
            bool matters = eval.Win - loss >= 55 || eval.Win - loss >= 50 && eval.Win - other >= 5;
            if (loss <= 2 && matters && other < 90 && move.Promotion == PieceType.None && IsSacrifice(before, after, move))
                return MoveClass.Brilliant;
            // Great: the only move that keeps the result (everything else is clearly worse), and not just taking back.
            if (isBest && !recapture && eval.Win - other >= 15 && eval.Win >= 35 && other < 75) return MoveClass.Great;
        }
        if (isBest || loss < 0.5) return MoveClass.Best;
        return loss switch
        {
            <= 2 => MoveClass.Excellent,
            <= 5 => MoveClass.Good,
            <= 10 => MoveClass.Inaccuracy,
            <= 20 => MoveClass.Mistake,
            _ => MoveClass.Blunder
        };
    }

    #region Sacrifices

    private static int Value(PieceType type) => type switch
    {
        PieceType.Pawn => 1, PieceType.Knight or PieceType.Bishop => 3, PieceType.Rook => 5, PieceType.Queen => 9, _ => 0
    };

    /// <summary>The move lets the opponent win at least two pawns' worth, though another move would have kept everything.</summary>
    public static bool IsSacrifice(Position before, Position after, Move move)
    {
        if (Given(before, after, move) < 2) return false;
        return before.LegalMoves().Any(m => m != move && Given(before, before.Play(m), m) <= 0);
    }

    /// <summary>What the opponent can win by taking a piece now, less what the move itself took.</summary>
    private static int Given(Position before, Position after, Move move)
    {
        int taken = before.IsCapture(move) ? Math.Max(1, Value(before[move.To].Type)) : 0;
        int lost = after.LegalMoves().Where(m => after[m.To].Type is not (PieceType.None or PieceType.Pawn))
            .Select(m => Exchange(after, m)).DefaultIfEmpty(0).Max();
        return Math.Max(0, lost) - taken;
    }

    /// <summary>The balance of taking on a square when both sides go on taking there as long as it pays.</summary>
    private static int Exchange(Position position, Move capture)
    {
        int won = Value(position[capture.To].Type);
        var next = position.Play(capture);
        var back = next.LegalMoves().Where(m => m.To == capture.To).OrderBy(m => Value(next[m.From].Type)).Take(1).ToList();
        return back.Count == 0 ? won : won - Math.Max(0, Exchange(next, back[0]));
    }

    #endregion

    public double? Accuracy(PieceColor side) => Winning.GameAccuracy(WhiteWins, side == PieceColor.White);

    /// <summary>
    /// One side's blunders as puzzles: the opponent's move, then the move that was missed. Only where one move, or two
    /// equally good ones, were clearly better than the rest, so that every right answer is known.
    /// </summary>
    public List<Puzzle> Blunders(PieceColor side)
    {
        var puzzles = new List<Puzzle>();
        for (int i = 1; i < Moves.Count; i++)
        {
            var move = Moves[i];
            var eval = Evals[i];
            if (move.Side != side || move.Loss < 15 || move.Best is not { } best || move.BestSan.Length == 0) continue;
            if (eval.SecondWin is not { } second || eval.Win < 30) continue;
            bool two = eval.Win - second <= 4 && eval.Second.Length > 0;
            if ((two ? eval.ThirdWin : second) is not { } rest || eval.Win - rest < 8) continue;
            bool white = side == PieceColor.White;
            puzzles.Add(new Puzzle($"{Game.Id}-{i}", Moves[i - 1].Before.ToFen(), [Moves[i - 1].Move.Uci, best.Uci],
                white ? Game.WhiteRating : Game.BlackRating, [], PuzzleSource.OwnGame)
            {
                Name = $"gegen {(white ? Game.Black : Game.White)}, {Game.EndUtc.ToLocalTime():dd.MM.yyyy}",
                Description = move.San,
                Alternatives = two ? [eval.Second] : null
            });
        }
        return puzzles;
    }

    /// <summary>Lets the engine look at every position and works out what is stored.</summary>
    public static async Task<GameAnalysis> AnalyseAsync(PlayedGame game, UciEngine engine, int movetimeMs = 250,
        IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        var positions = Positions(game);
        var evals = new List<PositionEval>(positions.Count);
        foreach (var (position, _) in positions)
        {
            cancel.ThrowIfCancellationRequested();
            evals.Add(await EvaluateAsync(position, engine, movetimeMs, cancel));
            progress?.Report((double)evals.Count / positions.Count);
        }
        var review = new GameReview(game, evals);
        return new GameAnalysis
        {
            Version = GameAnalysis.CurrentVersion,
            Evals = evals,
            WhiteAccuracy = review.Accuracy(PieceColor.White),
            BlackAccuracy = review.Accuracy(PieceColor.Black),
            WhiteBlunders = review.Blunders(PieceColor.White),
            BlackBlunders = review.Blunders(PieceColor.Black)
        };
    }

    private static async Task<PositionEval> EvaluateAsync(Position position, UciEngine engine, int movetimeMs, CancellationToken cancel)
    {
        if (position.LegalMoves().Count == 0) return position.IsCheck ? new PositionEval(null, -1, "", null, null) : new PositionEval(0, null, "", null, null);
        var result = await engine.SearchAsync(position, movetimeMs, multiPv: 3, cancel: cancel);
        var second = result.Lines.Count > 1 ? result.Lines[1] : null;
        var third = result.Lines.Count > 2 ? result.Lines[2] : null;
        return new PositionEval(result.Best?.Centipawns, result.Best?.MateIn, result.BestMove, second?.Centipawns, second?.MateIn,
            second?.Pv.FirstOrDefault() ?? "", third?.Centipawns, third?.MateIn);
    }
}
