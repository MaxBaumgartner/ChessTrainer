using System.Reflection;
using System.Text.Json;

namespace ChessTrainer.Core.Training;

/// <summary>
/// "Punish the mistake": real positions from the puzzle database, sorted into the app's openings. Each starts with a
/// mistake of the opponent in that opening, and the learner has the opening's colour. Lichess tags a puzzle with its
/// opening family; where that is too broad (a Dragon is tagged as a Sicilian), the pieces on the board decide too.
/// </summary>
public sealed class OpeningMistakes
{
    /// <summary>
    /// Early positions look most like the opening: only those up to the first limit are used when an opening has
    /// <see cref="Enough"/> of them, otherwise up to the next limit.
    /// </summary>
    private static readonly int[] MoveLimits = [10, 12, 15];
    private const int Enough = 150;

    /// <summary>A Lichess tag, plus conditions on the board: "Pd4" a white pawn on d4, "-pc" no black pawn on the c-file.</summary>
    private sealed record Rule(string OpeningId, char Solver, string[] Conditions);

    private static readonly Dictionary<string, List<Rule>> Rules = LoadRules();

    private readonly PuzzleDatabase _db;
    private readonly Dictionary<string, List<int>> _byOpening; // puzzle indexes, rising by rating

    private OpeningMistakes(PuzzleDatabase db, Dictionary<string, List<int>> byOpening)
    {
        _db = db;
        _byOpening = byOpening;
    }

    /// <summary>Reads through the whole database once (a second or so): call it in the background.</summary>
    public static OpeningMistakes Build(PuzzleDatabase db)
    {
        var found = new Dictionary<string, List<(int Index, int Move)>>(StringComparer.Ordinal);
        foreach (var (index, fen, tag) in db.OpeningPuzzles())
        {
            if (!Rules.TryGetValue(tag, out var rules)) continue;
            var parts = fen.Split(' ');
            if (parts.Length < 6 || !int.TryParse(parts[5], out int move) || move > MoveLimits[^1]) continue;
            char solver = parts[1] == "w" ? 'b' : 'w'; // the opponent's mistake comes first
            string? board = null;
            foreach (var rule in rules)
            {
                if (rule.Solver != solver) continue;
                if (rule.Conditions.Length > 0 && !rule.Conditions.All(c => Fits(board ??= Expand(parts[0]), c))) continue;
                if (!found.TryGetValue(rule.OpeningId, out var list)) found[rule.OpeningId] = list = [];
                if (list.Count == 0 || list[^1].Index != index) list.Add((index, move));
            }
        }
        return new OpeningMistakes(db, found.ToDictionary(f => f.Key, f =>
        {
            int limit = MoveLimits.FirstOrDefault(l => f.Value.Count(p => p.Move <= l) >= Enough, MoveLimits[^1]);
            return f.Value.Where(p => p.Move <= limit).Select(p => p.Index).ToList();
        }, StringComparer.Ordinal));
    }

    public int Count(Opening opening) => _byOpening.TryGetValue(opening.Id, out var list) ? list.Count : 0;

    /// <summary>
    /// A random position of the opening near the rating range (widened step by step when nothing is left in it), skipping
    /// the given ids. Null when the opening has none.
    /// </summary>
    public Puzzle? Pick(Opening opening, int minRating, int maxRating, ISet<string>? skip = null, Random? random = null)
    {
        if (!_byOpening.TryGetValue(opening.Id, out var list)) return null;
        random ??= Random.Shared;
        foreach (int wider in new[] { 0, 100, 250, 500, 4000 })
        {
            int from = LowerBound(list, minRating - wider), to = LowerBound(list, maxRating + wider + 1);
            if (to <= from) continue;
            int start = random.Next(from, to);
            for (int k = 0; k < to - from; k++)
            {
                var puzzle = _db.At(list[from + (start - from + k) % (to - from)]);
                if (skip != null && skip.Contains(puzzle.Id)) continue;
                return puzzle with { Source = PuzzleSource.Opening, Name = opening.Name, Opening = opening.Id };
            }
        }
        return null;
    }

    private int LowerBound(List<int> list, int rating)
    {
        int lo = 0, hi = list.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (_db.RatingAt(list[mid]) < rating) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    /// <summary>The 64 squares of a FEN board, a8 first, '.' for empty.</summary>
    private static string Expand(string board)
    {
        var squares = new System.Text.StringBuilder(64);
        foreach (char c in board)
            if (char.IsDigit(c)) squares.Append('.', c - '0');
            else if (c != '/') squares.Append(c);
        return squares.ToString();
    }

    private static bool Fits(string board, string condition)
    {
        bool not = condition[0] == '-';
        if (not) condition = condition[1..];
        char piece = condition[0];
        int file = condition[1] - 'a';
        bool there = condition.Length > 2
            ? board[('8' - condition[2]) * 8 + file] == piece
            : Enumerable.Range(0, 8).Any(rank => board[rank * 8 + file] == piece);
        return there != not;
    }

    private static Dictionary<string, List<Rule>> LoadRules()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ChessTrainer.Core.Data.opening-tags.json")
            ?? throw new InvalidOperationException("opening-tags.json is missing from the assembly.");
        var map = JsonSerializer.Deserialize<Dictionary<string, string[]>>(stream) ?? [];
        var rules = new Dictionary<string, List<Rule>>(StringComparer.Ordinal);
        foreach (var opening in Openings.All)
        {
            char solver = opening.Side == Chess.PieceColor.White ? 'w' : 'b';
            foreach (string entry in map.GetValueOrDefault(opening.Id, []))
            {
                var parts = entry.Split(':');
                if (!rules.TryGetValue(parts[0], out var list)) rules[parts[0]] = list = [];
                list.Add(new Rule(opening.Id, solver, parts.Length > 1 ? parts[1].Split(',') : []));
            }
        }
        return rules;
    }
}
