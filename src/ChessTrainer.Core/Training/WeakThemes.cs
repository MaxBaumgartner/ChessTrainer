namespace ChessTrainer.Core.Training;

/// <summary>
/// "Weak themes first": picks the theme for the next puzzle, the lower the solved share the more likely. Few tries
/// count less (a prior of one solved and one failed), so a theme is not written off after a single miss.
/// </summary>
public static class WeakThemes
{
    /// <summary>The estimated solved share of a theme, 0–1.</summary>
    public static double Share(ThemeScore? score) => ((score?.Solved ?? 0) + 1.0) / ((score?.Tried ?? 0) + 2.0);

    /// <summary>How strongly a theme is preferred: (1 − share)², plus a little so strong themes still come up.</summary>
    public static double Weight(ThemeScore? score) => Math.Pow(1 - Share(score), 2) + 0.03;

    public static string Pick(IReadOnlyList<string> themes, IReadOnlyDictionary<string, ThemeScore> scores, Random random)
    {
        if (themes.Count == 0) throw new ArgumentException("No themes.", nameof(themes));
        var weights = themes.Select(t => Weight(scores.GetValueOrDefault(t))).ToList();
        double roll = random.NextDouble() * weights.Sum();
        for (int i = 0; i < themes.Count; i++)
        {
            roll -= weights[i];
            if (roll <= 0) return themes[i];
        }
        return themes[^1];
    }
}
