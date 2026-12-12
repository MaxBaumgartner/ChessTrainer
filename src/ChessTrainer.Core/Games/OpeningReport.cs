using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer.Core.Games;

public enum OpeningRating { TooFew, Weak, Normal, Strong }

/// <summary>How the player does in one opening with one colour.</summary>
public sealed record OpeningStat(string Name, PieceColor Side, IReadOnlyList<PlayedGame> Games, int Wins, int Draws, int Losses)
{
    public int Count => Games.Count;
    /// <summary>"Gegen Skandinavisch" when the opponent chose the opening, else just its name.</summary>
    public string Title => OpeningReport.ChosenBy(Name) is { } by && by != Side ? "Gegen " + Name : Name;
    /// <summary>Points won, 0–100.</summary>
    public double Score => Count == 0 ? 0 : (Wins + Draws * 0.5) / Count * 100;
    /// <summary>Points to expect from the ratings, 0–100.</summary>
    public double Expected { get; init; }
    /// <summary>Mean accuracy of the analysed games.</summary>
    public double? Accuracy { get; init; }
    /// <summary>Mean score in pawns after move 10, from the player's side (analysed games).</summary>
    public double? AfterOpening { get; init; }
    /// <summary>Full moves the games stay in the app's theory, on average.</summary>
    public double BookMoves { get; init; }
    /// <summary>The opening of the trainer that fits these games best.</summary>
    public Opening? Practice { get; init; }

    /// <summary>Points above or below what the ratings say, in percent; pulled towards zero while there are few games.</summary>
    public double Edge => (Score - Expected) * Count / (Count + 4);

    public OpeningRating Rating => Count < OpeningReport.MinGames ? OpeningRating.TooFew
        : Edge >= 6 ? OpeningRating.Strong : Edge <= -6 ? OpeningRating.Weak : OpeningRating.Normal;
}

/// <summary>Blunders in one part of the game (analysed games only).</summary>
public sealed record PhaseStat(string Name, int Moves, int Blunders)
{
    public double Per100 => Moves == 0 ? 0 : 100.0 * Blunders / Moves;
}

/// <summary>Which openings go well and which do not, from the player's own games.</summary>
public sealed class OpeningReport
{
    /// <summary>With fewer games an opening is not judged.</summary>
    public const int MinGames = 3;

    public IReadOnlyList<OpeningStat> Openings { get; }
    public IReadOnlyList<PhaseStat> Phases { get; }
    public int Games { get; }
    public int Analysed { get; private set; }

    /// <summary>Worst first.</summary>
    public IEnumerable<OpeningStat> Weak => Openings.Where(o => o.Rating == OpeningRating.Weak).OrderBy(o => o.Edge);
    public IEnumerable<OpeningStat> Strong => Openings.Where(o => o.Rating == OpeningRating.Strong).OrderByDescending(o => o.Edge);

    /// <summary>Points with one colour in percent, or null without games.</summary>
    public double? ScoreWith(PieceColor side)
    {
        var mine = Openings.Where(o => o.Side == side).ToList();
        int count = mine.Sum(o => o.Count);
        return count == 0 ? null : mine.Sum(o => o.Wins + o.Draws * 0.5) / count * 100;
    }

    public OpeningReport(string user, IReadOnlyList<PlayedGame> games, Func<string, GameAnalysis?> analysis)
    {
        Games = games.Count;
        var phases = new (int Moves, int Blunders)[3];
        Openings = games.GroupBy(g => (Name: Family(g.Opening), Side: g.IsWhite(user) ? PieceColor.White : PieceColor.Black))
            .Select(group =>
            {
                var list = group.ToList();
                bool white = group.Key.Side == PieceColor.White;
                var scores = list.Select(g => g.ScoreFor(user)).ToList();
                var analyses = list.Select(g => analysis(g.Id)).OfType<GameAnalysis>().ToList();
                Analysed += analyses.Count;
                foreach (var a in analyses) AddPhases(phases, a.Evals, white);
                var accuracies = analyses.Select(a => white ? a.WhiteAccuracy : a.BlackAccuracy).OfType<double>().ToList();
                var after = analyses.Where(a => a.Evals.Count > 20).Select(a => Pawns(a.Evals[20]) * (white ? 1 : -1)).ToList();
                var lines = list.Select(g => Book(g, group.Key.Side)).ToList();
                var best = lines.SelectMany(l => l.Fits).GroupBy(o => o.Id).OrderByDescending(o => o.Count()).FirstOrDefault();
                return new OpeningStat(group.Key.Name, group.Key.Side, list,
                    scores.Count(s => s >= 1), scores.Count(s => s is > 0 and < 1), scores.Count(s => s <= 0))
                {
                    Expected = list.Average(g => ExpectedScore(white ? g.WhiteRating : g.BlackRating, white ? g.BlackRating : g.WhiteRating)) * 100,
                    Accuracy = accuracies.Count > 0 ? accuracies.Average() : null,
                    AfterOpening = after.Count > 0 ? after.Average() : null,
                    BookMoves = lines.Average(l => (l.Plies + 1) / 2),
                    Practice = best?.First()
                };
            })
            .OrderByDescending(o => o.Count).ThenBy(o => o.Name, StringComparer.CurrentCulture).ToList();
        Phases =
        [
            new PhaseStat("Eröffnung (Zug 1–10)", phases[0].Moves, phases[0].Blunders),
            new PhaseStat("Mittelspiel (Zug 11–30)", phases[1].Moves, phases[1].Blunders),
            new PhaseStat("Endphase (ab Zug 31)", phases[2].Moves, phases[2].Blunders)
        ];
    }

    private static double ExpectedScore(int mine, int other) => mine <= 0 || other <= 0 ? 0.5 : 1 / (1 + Math.Pow(10, (other - mine) / 400.0));

    /// <summary>The score in pawns; move 11 starts with White to move, so it is White's. Capped, so one lost game does not decide the mean.</summary>
    private static double Pawns(PositionEval eval) => Math.Clamp(eval.Mate is { } m ? (m > 0 ? 5 : -5) : (eval.Cp ?? 0) / 100.0, -5, 5);

    private static void AddPhases((int Moves, int Blunders)[] phases, List<PositionEval> evals, bool white)
    {
        for (int ply = white ? 0 : 1; ply < evals.Count - 1; ply += 2)
        {
            int phase = ply / 2 < 10 ? 0 : ply / 2 < 30 ? 1 : 2;
            phases[phase].Moves++;
            if (evals[ply].Win - (100 - evals[ply + 1].Win) > 20) phases[phase].Blunders++;
        }
    }

    #region Theory

    /// <summary>Position → the trainer's openings that go through it.</summary>
    private static readonly Lazy<Dictionary<string, List<Opening>>> Theory = new(() =>
    {
        var map = new Dictionary<string, List<Opening>>(StringComparer.Ordinal);
        foreach (var opening in Training.Openings.All)
            foreach (var line in opening.Lines)
            {
                var position = Position.Start;
                foreach (var move in line.Line)
                {
                    position = position.Play(move);
                    string key = GameReview.Key(position);
                    if (!map.TryGetValue(key, out var list)) map[key] = list = [];
                    if (!list.Contains(opening)) list.Add(opening);
                }
            }
        return map;
    });

    /// <summary>How many half-moves a game follows theory, and the learnable openings it went through the deepest.</summary>
    private static (int Plies, List<Opening> Fits) Book(PlayedGame game, PieceColor side)
    {
        int plies = 0;
        List<Opening> fits = [];
        var position = Position.Start;
        try
        {
            foreach (string san in San.Tokens(game.Moves).Take(30))
            {
                position = position.Play(San.Parse(position, san));
                if (!Theory.Value.TryGetValue(GameReview.Key(position), out var through)) break;
                plies++;
                // The first moves are shared by too many openings to say anything.
                if (plies < 3) continue;
                var mine = through.Where(o => o.Side == side).ToList();
                if (mine.Count > 0) fits = mine;
            }
        }
        catch (FormatException) { }
        return (plies, fits);
    }

    #endregion

    #region Names

    /// <summary>The start of chess.com's opening name → the German name of the whole family.</summary>
    private static readonly (string Start, string Name)[] Families =
    [
        ("Sicilian", "Sizilianisch"), ("Closed Sicilian", "Sizilianisch"), ("Open Sicilian", "Sizilianisch"), ("French", "Französisch"),
        ("Caro Kann", "Caro-Kann"), ("Ruy Lopez", "Spanisch"), ("Italian", "Italienisch"), ("Giuoco", "Italienisch"), ("Two Knights", "Italienisch"),
        ("Scotch", "Schottisch"), ("Vienna", "Wiener Partie"), ("Kings Gambit", "Königsgambit"), ("Petrov", "Russisch"), ("Russian", "Russisch"),
        ("Philidor", "Philidor"), ("Scandinavian", "Skandinavisch"), ("Pirc", "Pirc"), ("Modern Defense", "Moderne Verteidigung"),
        ("Alekhine", "Aljechin"), ("Four Knights", "Vierspringerspiel"), ("Three Knights", "Dreispringerspiel"), ("Bishops Opening", "Läuferspiel"),
        ("Center Game", "Mittelgambit"), ("Danish Gambit", "Nordisches Gambit"), ("Ponziani", "Ponziani"), ("Latvian", "Lettisches Gambit"), ("Elephant", "Elefantengambit"),
        ("Queens Gambit Declined", "Damengambit, abgelehnt"), ("Queens Gambit Accepted", "Damengambit, angenommen"), ("Queens Gambit", "Damengambit"),
        ("Semi Slav", "Halbslawisch"), ("Slav", "Slawisch"), ("Catalan", "Katalanisch"), ("Kings Indian Attack", "Königsindischer Angriff"),
        ("Kings Indian", "Königsindisch"), ("Nimzo Indian", "Nimzoindisch"), ("Queens Indian", "Damenindisch"), ("Bogo Indian", "Bogoljubow-Indisch"),
        ("Grunfeld", "Grünfeld"), ("Gruenfeld", "Grünfeld"), ("Dutch", "Holländisch"), ("Benoni", "Benoni"), ("Benko", "Wolga-Gambit"), ("Trompowsky", "Trompowsky"),
        ("Colle", "Colle-System"), ("English Opening", "Englisch"), ("Reti", "Réti"), ("Birds", "Bird (1.f4)"), ("Owens", "Owen (1…b6)"),
        ("Nimzowitsch Larsen", "Larsen (1.b3)"), ("Nimzowitsch Defense", "Nimzowitsch (1…Sc6)"), ("Englund", "Englund-Gambit"),
        ("Budapest", "Budapester Gambit"), ("Polish", "Polnisch (1.b4)"), ("Indian Game", "Indisch (andere)"),
        ("Queens Pawn", "Damenbauernspiel"), ("Kings Pawn", "Königsbauernspiel")
    ];

    /// <summary>Openings that Black chooses.</summary>
    private static readonly HashSet<string> Blacks =
    [
        "Sizilianisch", "Französisch", "Caro-Kann", "Russisch", "Philidor", "Skandinavisch", "Pirc", "Moderne Verteidigung", "Aljechin",
        "Lettisches Gambit", "Elefantengambit", "Damengambit, abgelehnt", "Damengambit, angenommen", "Halbslawisch", "Slawisch",
        "Königsindisch", "Nimzoindisch", "Damenindisch", "Bogoljubow-Indisch", "Grünfeld", "Holländisch", "Benoni", "Wolga-Gambit",
        "Owen (1…b6)", "Nimzowitsch (1…Sc6)", "Englund-Gambit", "Budapester Gambit", "Indisch (andere)"
    ];
    /// <summary>Openings that both sides make together, or that say little.</summary>
    private static readonly HashSet<string> Shared = ["Vierspringerspiel", "Dreispringerspiel", "Damenbauernspiel", "Königsbauernspiel", "Ohne Namen"];

    /// <summary>The side that decides for an opening; null when it is not clear.</summary>
    public static PieceColor? ChosenBy(string family) =>
        Blacks.Contains(family) || family.EndsWith(" Defense", StringComparison.Ordinal) ? PieceColor.Black
        : Shared.Contains(family) || !Families.Any(f => f.Name == family) ? null : PieceColor.White;

    private static readonly string[] Ends = ["Defense", "Game", "Opening", "Attack", "Gambit", "System"];

    /// <summary>"Sicilian Defense Najdorf Variation" → "Sizilianisch"; unknown names are cut after "Defense", "Opening" …</summary>
    public static string Family(string opening)
    {
        if (opening.Length == 0) return "Ohne Namen";
        // chess.com files these under the queen's pawn opening.
        if (opening.Contains("London System", StringComparison.Ordinal)) return "Londoner System";
        if (opening.Contains("Colle System", StringComparison.Ordinal)) return "Colle-System";
        foreach (var (start, name) in Families)
            if (opening.StartsWith(start, StringComparison.Ordinal)) return name;
        var words = opening.Split(' ');
        int end = Array.FindIndex(words, w => Ends.Contains(w));
        return end < 0 ? opening : string.Join(' ', words[..(end + 1)]);
    }

    #endregion
}
