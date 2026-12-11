namespace ChessTrainer.Core.Training;

/// <summary>What the achievement checks can see besides the progress.</summary>
public sealed record AchievementContext(int BuiltInTraps, int BuiltInTrapsSolved, int Endgames, DateTime Today);

/// <summary>A badge: earned once, kept for good.</summary>
public sealed record Achievement(string Id, string Name, string Description, string Group, Func<Progress, AchievementContext, bool> Earned);

public static class Achievements
{
    public static IReadOnlyList<Achievement> All { get; } =
    [
        new("erstes", "Erster Schritt", "Ein Rätsel ohne Hilfe gelöst.", "Taktik", (p, _) => p.CleanSolves >= 1),
        new("fleissig", "Fleißig", "100 Rätsel ohne Hilfe gelöst.", "Taktik", (p, _) => p.CleanSolves >= 100),
        new("maschine", "Taktik-Maschine", "1000 Rätsel ohne Hilfe gelöst.", "Taktik", (p, _) => p.CleanSolves >= 1000),
        new("serie10", "Sauber", "10 Rätsel hintereinander ohne Fehler und Tipp.", "Taktik", (p, _) => p.BestCleanStreak >= 10),
        new("serie25", "Unaufhaltsam", "25 Rätsel hintereinander ohne Fehler und Tipp.", "Taktik", (p, _) => p.BestCleanStreak >= 25),
        new("w1400", "Aufsteiger", "Taktik-Wertung 1400 erreicht.", "Taktik", (p, _) => p.PuzzleRating >= 1400 || p.PuzzleHistory.Any(h => h.Rating >= 1400)),
        new("w1700", "Taktiker", "Taktik-Wertung 1700 erreicht.", "Taktik", (p, _) => p.PuzzleRating >= 1700 || p.PuzzleHistory.Any(h => h.Rating >= 1700)),
        new("w2000", "Meisterauge", "Taktik-Wertung 2000 erreicht.", "Taktik", (p, _) => p.PuzzleRating >= 2000 || p.PuzzleHistory.Any(h => h.Rating >= 2000)),

        new("falle1", "Fallensteller", "10 Eröffnungsfallen ohne Hilfe gelöst.", "Fallen", (p, c) => c.BuiltInTrapsSolved >= 10),
        new("falleAlle", "Fallen-Kenner", "Alle eingebauten Fallen ohne Hilfe gelöst.", "Fallen", (p, c) => c.BuiltInTraps > 0 && c.BuiltInTrapsSolved >= c.BuiltInTraps),
        new("erfinder", "Erfinder", "Eine eigene Falle erstellt.", "Fallen", (p, _) => p.OwnTrapsCreated >= 1),

        new("rush10", "Flink", "10 Rätsel im 3-Minuten-Rush.", "Übungen", (p, _) => p.RushBest.GetValueOrDefault("3") >= 10),
        new("rush20", "Blitzschnell", "20 Rätsel im 3-Minuten-Rush.", "Übungen", (p, _) => p.RushBest.GetValueOrDefault("3") >= 20),
        new("rush30", "Rush-Legende", "30 Rätsel im 3-Minuten-Rush.", "Übungen", (p, _) => p.RushBest.GetValueOrDefault("3") >= 30),
        new("koord15", "Orientiert", "15 Felder in einer Koordinaten-Runde.", "Übungen", (p, _) => p.CoordinatesBest.Values.DefaultIfEmpty(0).Max() >= 15),
        new("koord25", "Brett im Kopf", "25 Felder in einer Koordinaten-Runde.", "Übungen", (p, _) => p.CoordinatesBest.Values.DefaultIfEmpty(0).Max() >= 25),
        new("blind", "Blind sehen", "Ein Blind-Quiz ohne Fehler.", "Übungen", (p, _) => p.BlindPerfect >= 1),
        new("blind10", "Gedächtniskünstler", "10 Blind-Quiz ohne Fehler.", "Übungen", (p, _) => p.BlindPerfect >= 10),

        new("tag3", "Dranbleiben", "Tägliches Rätsel 3 Tage in Folge.", "Täglich", (p, _) => p.BestDailyStreak >= 3),
        new("tag7", "Eine Woche", "Tägliches Rätsel 7 Tage in Folge.", "Täglich", (p, _) => p.BestDailyStreak >= 7),
        new("tag30", "Ein Monat", "Tägliches Rätsel 30 Tage in Folge.", "Täglich", (p, _) => p.BestDailyStreak >= 30),

        new("sieg1", "Erster Sieg", "Eine Partie gegen den Computer gewonnen.", "Spielen", (p, _) => p.BestWinLevel >= 1),
        new("sieg4", "Ernstzunehmend", "Gegen Stufe 4 gewonnen.", "Spielen", (p, _) => p.BestWinLevel >= 4),
        new("sieg6", "Starker Gegner", "Gegen Stufe 6 gewonnen.", "Spielen", (p, _) => p.BestWinLevel >= 6),
        new("sieg8", "Unmöglich?", "Gegen die stärkste Stufe gewonnen.", "Spielen", (p, _) => p.BestWinLevel >= 8),
        new("endspiel1", "Mattsetzer", "Ein Endspiel geschafft.", "Spielen", (p, _) => p.EndgamesSolved.Count >= 1),
        new("endspielAlle", "Endspiel-Profi", "Alle Endspiele geschafft.", "Spielen", (p, c) => c.Endgames > 0 && p.EndgamesSolved.Count >= c.Endgames)
    ];

    /// <summary>Marks newly earned achievements in the progress and returns them.</summary>
    public static List<Achievement> Check(Progress progress, AchievementContext context)
    {
        var fresh = new List<Achievement>();
        foreach (var achievement in All)
        {
            if (progress.Achievements.ContainsKey(achievement.Id) || !achievement.Earned(progress, context)) continue;
            progress.Achievements[achievement.Id] = context.Today.ToUniversalTime();
            fresh.Add(achievement);
        }
        return fresh;
    }
}
