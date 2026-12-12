using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Games;

namespace ChessTrainer;

/// <summary>One opening in the analysis; the widths make the bar of wins, draws and losses.</summary>
public sealed record OpeningStatRow(OpeningStat Stat, string Name, string Detail, string Score, string Verdict, Brush VerdictBrush,
    GridLength Wins, GridLength Draws, GridLength Losses, string Results);

/// <summary>Which openings go well and which do not, from the player's chess.com games.</summary>
public partial class MainWindow
{
    private int _reportRun;
    /// <summary>"Meine Partien" shows only these games (from the opening analysis).</summary>
    private OpeningStat? _gamesOfOpening;

    private async void RefreshOpeningStats()
    {
        if (TabOpeningStats.IsChecked != true) return; // worked out when it is looked at
        int run = ++_reportRun;
        if (_library is not { Games.Count: > 0 } library)
        {
            OpeningStatList.ItemsSource = null;
            OpeningStatsText.Text = "Lade zuerst bei „Meine Partien“ deine Partien von chess.com.";
            OpeningStatsDetail.Text = "";
            RefreshOpeningStatButtons();
            return;
        }
        string? time = StatsRapid.IsChecked == true ? "rapid" : StatsBlitz.IsChecked == true ? "blitz" : StatsBullet.IsChecked == true ? "bullet" : null;
        var games = library.Games.Where(g => time == null || g.TimeClass == time).ToList();
        var analyses = new Dictionary<string, GameAnalysis>(_analyses);
        var report = await Task.Run(() => new OpeningReport(library.User, games, id => analyses.GetValueOrDefault(id)));
        if (run != _reportRun) return;

        OpeningStatsText.Text = Summary(report);
        OpeningStatsDetail.Text = Details(report);
        PieceColor? side = StatsWhite.IsChecked == true ? PieceColor.White : StatsBlack.IsChecked == true ? PieceColor.Black : null;
        var selected = (OpeningStatList.SelectedItem as OpeningStatRow)?.Stat;
        var rows = report.Openings.Where(o => side == null || o.Side == side)
            .OrderBy(o => o.Rating switch { OpeningRating.Weak => 0, OpeningRating.Strong => 1, OpeningRating.Normal => 2, _ => 3 })
            .ThenBy(o => o.Rating == OpeningRating.Weak ? o.Edge : o.Rating == OpeningRating.Strong ? -o.Edge : -o.Count)
            .Select(Row).ToList();
        OpeningStatList.ItemsSource = rows;
        OpeningStatList.SelectedItem = rows.FirstOrDefault(r => r.Stat.Name == selected?.Name && r.Stat.Side == selected.Side) ?? rows.FirstOrDefault();
        RefreshOpeningStatButtons();
    }

    private OpeningStatRow Row(OpeningStat o)
    {
        var (verdict, brush) = o.Rating switch
        {
            OpeningRating.Strong => ("stark", (Brush)FindResource("Accent")),
            OpeningRating.Weak => ("schwach", (Brush)FindResource("Bad")),
            OpeningRating.Normal => ("normal", (Brush)FindResource("Fg")),
            _ => ("zu wenig Partien", (Brush)FindResource("Muted"))
        };
        string detail = $"{Notation.ColorName(o.Side)} · {o.Count} {(o.Count == 1 ? "Partie" : "Partien")}";
        if (o.BookMoves >= 1) detail += $" · Theorie bis Zug {o.BookMoves:0}";
        if (o.AfterOpening is { } after) detail += $" · nach Zug 10: {after.ToString("+0.0;-0.0;0.0", German)}";
        if (o.Accuracy is { } accuracy) detail += $" · Genauigkeit {accuracy:0} %";
        static GridLength Star(int n) => new(n, GridUnitType.Star);
        return new OpeningStatRow(o, o.Title, detail, $"{o.Score:0} %",
            o.Rating == OpeningRating.TooFew ? verdict : $"{verdict} · erwartet {o.Expected:0} %", brush, Star(o.Wins), Star(o.Draws), Star(o.Losses),
            $"{o.Wins} gewonnen, {o.Draws} remis, {o.Losses} verloren. Nach den Wertungen zu erwarten: {o.Expected:0} %.");
    }

    private static string Summary(OpeningReport report)
    {
        static string List(IEnumerable<OpeningStat> openings) =>
            string.Join(", ", openings.Take(3).Select(o => $"{o.Title} als {Notation.ColorName(o.Side)} ({o.Score:0} % der Punkte, erwartet {o.Expected:0} %)"));
        string strong = List(report.Strong), weak = List(report.Weak);
        if (strong.Length == 0 && weak.Length == 0)
            return "Noch keine klaren Stärken oder Schwächen. Eine Eröffnung zählt ab " + OpeningReport.MinGames + " Partien; lade mehr Partien für ein besseres Bild.";
        return (weak.Length > 0 ? "Hier bist du schwach: " + weak + "." : "Keine klare Schwäche.") +
               (strong.Length > 0 ? "\nHier bist du stark: " + strong + "." : "");
    }

    private static string Details(OpeningReport report)
    {
        var lines = new List<string>();
        var colours = new[] { PieceColor.White, PieceColor.Black }
            .Select(c => (Color: c, Score: report.ScoreWith(c))).Where(c => c.Score != null).Select(c => $"{Notation.ColorName(c.Color)} {c.Score:0} %").ToList();
        if (colours.Count > 0) lines.Add("Punkte: " + string.Join(" · ", colours) + $" ({report.Games} Partien)");
        var phases = report.Phases.Where(p => p.Moves >= 30).ToList();
        if (phases.Count >= 2)
            lines.Add("Patzer pro 100 Züge: " + string.Join(" · ", phases.Select(p => $"{p.Name} {p.Per100.ToString("0.0", German)}")) + $" ({report.Analysed} analysierte Partien)");
        else lines.Add("Analysiere bei „Meine Partien“ ein paar Partien, dann siehst du hier auch, in welcher Phase du am öftesten patzt.");
        return string.Join("\n", lines);
    }

    private void RefreshOpeningStatButtons()
    {
        var stat = (OpeningStatList.SelectedItem as OpeningStatRow)?.Stat;
        StatGamesButton.IsEnabled = stat != null;
        StatPracticeButton.IsEnabled = StatPunishButton.IsEnabled = stat?.Practice != null;
        StatPracticeButton.Content = stat?.Practice is { } opening ? $"Üben: {opening.Name}"
            : stat == null ? "Eröffnung üben" : "Dazu gibt es hier keine Übung";
        StatOlderButton.IsEnabled = !_gamesBusy && _analysing == null && _library is { HasOlder: true };
    }

    private void OnStatsFilter(object sender, RoutedEventArgs e)
    {
        if (StatOlderButton != null) RefreshOpeningStats(); // null during start-up
    }

    private void OnOpeningStatSelected(object sender, SelectionChangedEventArgs e)
    {
        if (StatOlderButton != null) RefreshOpeningStatButtons();
    }

    private void OnStatPractice(object sender, RoutedEventArgs e)
    {
        if (OpeningStatList.SelectedItem is OpeningStatRow { Stat.Practice: { } opening }) StartOpeningQueue(opening);
    }

    private void OnStatPunish(object sender, RoutedEventArgs e)
    {
        if (OpeningStatList.SelectedItem is OpeningStatRow { Stat.Practice: { } opening }) StartPunish([opening]);
    }

    private void OnStatGames(object sender, RoutedEventArgs e)
    {
        if (OpeningStatList.SelectedItem is not OpeningStatRow row) return;
        _gamesOfOpening = row.Stat;
        GamesAll.IsChecked = true;
        TabGames.IsChecked = true;
        RefreshGames();
    }

    private void OnClearGamesOfOpening(object sender, RoutedEventArgs e)
    {
        _gamesOfOpening = null;
        RefreshGames();
    }
}
