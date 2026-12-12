using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChessTrainer.Core.Training;

/// <summary>Solved and tried counts for one theme (only clean solves count as solved).</summary>
public sealed class ThemeScore
{
    public int Tried { get; set; }
    public int Solved { get; set; }
    [JsonIgnore] public int Percent => Tried == 0 ? 0 : (int)Math.Round(100.0 * Solved / Tried);
}

/// <summary>A puzzle that went wrong: it comes back after 1, 3, 7, 14 and 30 days until it is solved cleanly.</summary>
public sealed class MistakeEntry
{
    public string PuzzleId { get; set; } = "";
    public PuzzleSource Source { get; set; }
    public int Step { get; set; }
    public DateTime DueUtc { get; set; }
    /// <summary>The puzzle itself, so it can come back without looking it up.</summary>
    public Puzzle? Puzzle { get; set; }
}

/// <summary>One point of the rating chart.</summary>
public sealed record RatingPoint(DateTime Utc, int Rating);

/// <summary>Everything the app remembers about the player: ratings, theme scores, mistakes to repeat.</summary>
public sealed class Progress
{
    public const int StartRating = 1200;
    private static readonly int[] RepeatDays = [1, 3, 7, 14, 30];

    public int PuzzleRating { get; set; } = StartRating;
    public int PuzzlesPlayed { get; set; }
    public int TrapRating { get; set; } = StartRating;
    public Dictionary<string, ThemeScore> Themes { get; set; } = new(StringComparer.Ordinal);
    public List<MistakeEntry> Mistakes { get; set; } = [];
    public HashSet<string> SolvedTraps { get; set; } = new(StringComparer.Ordinal);

    // History for the chart (newest last, capped).
    public List<RatingPoint> PuzzleHistory { get; set; } = [];
    public List<RatingPoint> TrapHistory { get; set; } = [];

    // Streaks and records.
    public int CleanStreak { get; set; }
    public int BestCleanStreak { get; set; }
    public int CleanSolves { get; set; }
    public Dictionary<string, int> RushBest { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> CoordinatesBest { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Learning the squares: most right at the first try per mode.</summary>
    public Dictionary<string, int> NotationBest { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Squares are read out.</summary>
    public bool SpeakSquares { get; set; } = true;
    /// <summary>Guessing master games: id → best percent.</summary>
    public Dictionary<string, int> MasterBest { get; set; } = new(StringComparer.Ordinal);
    public int BlindRounds { get; set; }
    public int BlindPerfect { get; set; }
    /// <summary>Games won against the computer, per level.</summary>
    public Dictionary<int, int> GamesWon { get; set; } = [];
    public Dictionary<int, int> GamesDrawn { get; set; } = [];
    public int GamesPlayed { get; set; }
    /// <summary>Endgames solved: id → fewest moves.</summary>
    public Dictionary<string, int> EndgamesSolved { get; set; } = new(StringComparer.Ordinal);
    public int OwnTrapsCreated { get; set; }
    public Dictionary<string, DateTime> Achievements { get; set; } = new(StringComparer.Ordinal);

    // Openings.
    /// <summary>Openings whose mistakes and traps the player wants to punish; null until chosen (see <see cref="MigrateOpenings"/>).</summary>
    public List<string>? PunishOpenings { get; set; }
    /// <summary>Traps switched off for punishing ("trap:opening/trap").</summary>
    public HashSet<string> DisabledPunishParts { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Mistakes punished per opening.</summary>
    public Dictionary<string, ThemeScore> PunishScores { get; set; } = new(StringComparer.Ordinal);

    public IEnumerable<TrapDefinition> PunishTraps(Opening opening) =>
        opening.Traps.Where(t => t.ToPuzzle().SolverColor == opening.Side && !DisabledPunishParts.Contains(Opening.TrapPart(opening, t)));

    /// <summary>Openings the player chose to learn; null until the first-start choice was made.</summary>
    public List<string>? ChosenOpenings { get; set; }
    /// <summary>Clean runs per variation ("opening/line"), no mistake and no hint.</summary>
    public Dictionary<string, int> OpeningRuns { get; set; } = new(StringComparer.Ordinal);
    public int OpeningsPracticed { get; set; }
    /// <summary>"Against all openings": most clean rounds in a row.</summary>
    public int MixedBestStreak { get; set; }
    /// <summary>Variations and traps switched off with the pencil ("line:opening/line", "trap:opening/trap"); all are on by default.</summary>
    public HashSet<string> DisabledOpeningParts { get; set; } = new(StringComparer.Ordinal);

    public bool PartEnabled(string part) => !DisabledOpeningParts.Contains(part);

    public IEnumerable<OpeningLine> EnabledLines(Opening opening) =>
        opening.Lines.Where(l => PartEnabled(Opening.LinePart(opening, l)));

    public IEnumerable<TrapDefinition> EnabledTraps(Opening opening) =>
        opening.Traps.Where(t => PartEnabled(Opening.TrapPart(opening, t)));

    public bool LineLearned(Opening opening, OpeningLine line) =>
        OpeningRuns.GetValueOrDefault(Opening.LineKey(opening, line)) >= Openings.LearnedAfter;

    /// <summary>An opening is learned when all its switched-on variations are.</summary>
    public bool OpeningLearned(Opening opening)
    {
        var lines = EnabledLines(opening).ToList();
        return lines.Count > 0 && lines.All(l => LineLearned(opening, l));
    }

    public void RecordOpening(Opening opening, OpeningLine line, bool clean)
    {
        OpeningsPracticed++;
        string key = Opening.LineKey(opening, line);
        if (clean) OpeningRuns[key] = OpeningRuns.GetValueOrDefault(key) + 1;
    }

    /// <summary>
    /// Older versions counted runs per opening: those count for its first variation. They also had one choice of
    /// openings for everything: it is the start of the separate choice for punishing mistakes.
    /// </summary>
    public void MigrateOpenings()
    {
        if (PunishOpenings == null && ChosenOpenings != null)
        {
            PunishOpenings = [.. ChosenOpenings];
            DisabledPunishParts = DisabledOpeningParts.Where(p => p.StartsWith("trap:", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        }
        foreach (var key in OpeningRuns.Keys.Where(k => !k.Contains('/')).ToList())
        {
            var opening = Openings.All.FirstOrDefault(o => o.Id == key);
            if (opening != null) OpeningRuns[Opening.LineKey(opening, opening.Lines[0])] = OpeningRuns[key];
            OpeningRuns.Remove(key);
        }
    }

    // Daily puzzle.
    public string? DailyDate { get; set; }
    public Puzzle? DailyPuzzle { get; set; }
    public string? LastDailySolved { get; set; }
    public int DailyStreakCount { get; set; }
    public int BestDailyStreak { get; set; }

    // Settings kept with the progress.
    public bool Sound { get; set; } = true;
    public string PieceStyle { get; set; } = "standard";
    public string BoardTheme { get; set; } = "gruen";
    public bool ShowCoordinates { get; set; } = true;
    public bool ShowLegalMoves { get; set; } = true;
    public int MinRating { get; set; } = 1000;
    /// <summary>Puzzles from the own rating up to <see cref="AutoAbove"/> above it, following the rating (default).</summary>
    public bool AutoRange { get; set; } = true;
    /// <summary>Tactics: themes with the lowest solved share come more often.</summary>
    public bool PreferWeakThemes { get; set; }
    /// <summary>Tactics: blunders from the player's own games are mixed in.</summary>
    public bool OwnBlunders { get; set; } = true;
    /// <summary>Own blunders that were solved without a mistake or hint.</summary>
    public HashSet<string> SolvedBlunders { get; set; } = new(StringComparer.Ordinal);
    /// <summary>The chess.com user whose games are shown.</summary>
    public string? ChessComUser { get; set; }
    public const int AutoAbove = 250;

    /// <summary>The automatic range for a rating: from the rating to a bit above, so puzzles are a little hard.</summary>
    public static (int Min, int Max) AutoBand(int rating) => (Math.Max(400, rating), Math.Max(400, rating) + AutoAbove);
    public int MaxRating { get; set; } = 1600;
    /// <summary>Themes chosen for training; empty means all.</summary>
    public HashSet<string> SelectedThemes { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Counts an attempt: Elo against the puzzle's rating with the session's score (1 clean, 0.5 after the piece
    /// hint, 0.25 after the move hint, 0 when wrong or shown), theme scores, and the mistake list. Returns the change.
    /// </summary>
    public int Record(Puzzle puzzle, double score, DateTime nowUtc)
    {
        if (puzzle.Source == PuzzleSource.OwnGame)
        {
            if (score >= 1) SolvedBlunders.Add(puzzle.Id);
            UpdateMistakes(puzzle, score >= 1, nowUtc);
            return 0;
        }
        bool trap = puzzle.IsTrap;
        int rating = trap ? TrapRating : PuzzleRating;
        int change = EloChange(rating, puzzle.Rating, score, trap ? 24 : PuzzlesPlayed < 30 ? 40 : 20);
        if (trap)
        {
            TrapRating = Math.Max(100, rating + change);
            if (puzzle.Source == PuzzleSource.Opening)
            {
                string opening = puzzle.Opening ?? "";
                if (!PunishScores.TryGetValue(opening, out var punish)) PunishScores[opening] = punish = new ThemeScore();
                punish.Tried++;
                if (score >= 1) punish.Solved++;
            }
            else if (score >= 1) SolvedTraps.Add(puzzle.Id);
        }
        else
        {
            PuzzleRating = Math.Max(100, rating + change);
            PuzzlesPlayed++;
            if (score >= 1)
            {
                CleanSolves++;
                CleanStreak++;
                BestCleanStreak = Math.Max(BestCleanStreak, CleanStreak);
            }
            else CleanStreak = 0;
        }
        AddPoint(trap ? TrapHistory : PuzzleHistory, new RatingPoint(nowUtc, trap ? TrapRating : PuzzleRating));
        // The theme percentages belong to the tactics puzzles.
        foreach (string theme in puzzle.Source == PuzzleSource.Opening ? [] : puzzle.Themes)
        {
            if (!Themes.TryGetValue(theme, out var stats)) Themes[theme] = stats = new ThemeScore();
            stats.Tried++;
            if (score >= 1) stats.Solved++;
        }
        UpdateMistakes(puzzle, score >= 1, nowUtc);
        return change;
    }

    public static int EloChange(int player, int puzzle, double score, int k)
    {
        double expected = 1 / (1 + Math.Pow(10, (puzzle - player) / 400.0));
        return (int)Math.Round(k * (score - expected));
    }

    private const int HistoryLimit = 2000;

    private static void AddPoint(List<RatingPoint> history, RatingPoint point)
    {
        history.Add(point);
        if (history.Count > HistoryLimit) history.RemoveRange(0, history.Count - HistoryLimit);
    }

    /// <summary>Keeps the best score of a mode; true when it is a new record.</summary>
    public static bool Best(Dictionary<string, int> records, string key, int score)
    {
        if (score <= 0 || records.TryGetValue(key, out int best) && best >= score) return false;
        records[key] = score;
        return true;
    }

    public void RecordGame(int level, double result)
    {
        GamesPlayed++;
        var table = result >= 1 ? GamesWon : result > 0 ? GamesDrawn : null;
        if (table != null) table[level] = table.GetValueOrDefault(level) + 1;
    }

    /// <summary>The highest level beaten, 0 when none.</summary>
    public int BestWinLevel => GamesWon.Where(g => g.Value > 0).Select(g => g.Key).DefaultIfEmpty(0).Max();

    #region Daily puzzle

    public static string Day(DateTime local) => local.ToString("yyyy-MM-dd");

    /// <summary>The streak as it stands today: kept when the last daily was solved today or yesterday.</summary>
    public int DailyStreak(DateTime today) =>
        LastDailySolved == Day(today) || LastDailySolved == Day(today.AddDays(-1)) ? DailyStreakCount : 0;

    public bool DailySolvedToday(DateTime today) => LastDailySolved == Day(today);

    /// <summary>Counts today's daily as solved (once per day).</summary>
    public void SolveDaily(DateTime today)
    {
        if (DailySolvedToday(today)) return;
        DailyStreakCount = LastDailySolved == Day(today.AddDays(-1)) ? DailyStreakCount + 1 : 1;
        BestDailyStreak = Math.Max(BestDailyStreak, DailyStreakCount);
        LastDailySolved = Day(today);
    }

    #endregion

    /// <summary>Mistakes whose time has come, oldest first.</summary>
    public IEnumerable<MistakeEntry> DueMistakes(DateTime nowUtc) =>
        Mistakes.Where(m => m.DueUtc <= nowUtc).OrderBy(m => m.DueUtc);

    private void UpdateMistakes(Puzzle puzzle, bool clean, DateTime nowUtc)
    {
        var entry = Mistakes.FirstOrDefault(m => m.PuzzleId == puzzle.Id && m.Source == puzzle.Source);
        if (!clean)
        {
            if (entry == null) Mistakes.Add(entry = new MistakeEntry { PuzzleId = puzzle.Id, Source = puzzle.Source });
            entry.Puzzle = puzzle;
            entry.Step = 0;
            entry.DueUtc = nowUtc.AddDays(RepeatDays[0]);
            return;
        }
        if (entry == null) return;
        entry.Step++;
        if (entry.Step >= RepeatDays.Length) Mistakes.Remove(entry);
        else entry.DueUtc = nowUtc.AddDays(RepeatDays[entry.Step]);
    }

    #region Storage

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static Progress Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Progress>(File.ReadAllText(path), Json) ?? new Progress() : new Progress();
        }
        catch (JsonException)
        {
            // A broken file is kept aside rather than lost.
            File.Copy(path, path + ".broken", overwrite: true);
            return new Progress();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = $"{path}.{Environment.ProcessId}.tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        // Another program (a virus scanner, a backup) may hold the file for a moment: try a few times.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 10)
            {
                Thread.Sleep(50 * attempt);
            }
        }
    }

    #endregion
}
