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

    // Settings kept with the progress.
    public bool Sound { get; set; } = true;
    public string PieceStyle { get; set; } = "standard";
    public string BoardTheme { get; set; } = "gruen";
    public bool ShowCoordinates { get; set; } = true;
    public bool ShowLegalMoves { get; set; } = true;
    public int MinRating { get; set; } = 1000;
    public int MaxRating { get; set; } = 1600;
    /// <summary>Themes chosen for training; empty means all.</summary>
    public HashSet<string> SelectedThemes { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Counts an attempt: Elo against the puzzle's rating with the session's score (1 clean, 0.5 after the piece
    /// hint, 0.25 after the move hint, 0 when wrong or shown), theme scores, and the mistake list. Returns the change.
    /// </summary>
    public int Record(Puzzle puzzle, double score, DateTime nowUtc)
    {
        bool trap = puzzle.Source != PuzzleSource.Lichess;
        int rating = trap ? TrapRating : PuzzleRating;
        int change = EloChange(rating, puzzle.Rating, score, trap ? 24 : PuzzlesPlayed < 30 ? 40 : 20);
        if (trap)
        {
            TrapRating = Math.Max(100, rating + change);
            if (score >= 1) SolvedTraps.Add(puzzle.Id);
        }
        else
        {
            PuzzleRating = Math.Max(100, rating + change);
            PuzzlesPlayed++;
        }
        foreach (string theme in puzzle.Themes)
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
