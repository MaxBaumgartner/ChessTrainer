using System.Windows;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

/// <summary>An opening in the "Fallen &amp; Fehler" list.</summary>
public sealed record PunishRow(Opening Opening, string Name, string Detail, string Percent, Brush PercentBrush);

/// <summary>
/// "Fallen &amp; Fehler": straight into a position from the chosen openings in which the opponent goes wrong, real
/// mistakes from the puzzle database mixed with the openings' traps.
/// </summary>
public partial class MainWindow
{
    private OpeningMistakes? _mistakes;
    /// <summary>Traps start at their position instead of playing the opening first.</summary>
    private bool _direct;

    private List<Opening> PunishOpenings =>
        Openings.All.Where(o => _progress.PunishOpenings?.Contains(o.Id) == true).ToList();

    /// <summary>The chosen openings that pass the colour filter.</summary>
    private List<Opening> FilteredPunishOpenings() => PunishOpenings.Where(o =>
        PunishWhite.IsChecked == true ? o.Side == PieceColor.White : PunishBlack.IsChecked != true || o.Side == PieceColor.Black).ToList();

    /// <summary>The traps the opening's own side sets.</summary>
    private static IEnumerable<TrapDefinition> PunishableTraps(Opening opening) =>
        opening.Traps.Where(t => t.ToPuzzle().SolverColor == opening.Side);

    /// <summary>"1.204 Fehler · 2 Fallen".</summary>
    private string PunishText(Opening opening, int traps)
    {
        int mistakes = _mistakes?.Count(opening) ?? 0;
        var parts = new List<string>();
        if (mistakes > 0) parts.Add($"{mistakes:N0} Fehler");
        if (traps > 0) parts.Add(traps == 1 ? "1 Falle" : $"{traps} Fallen");
        return parts.Count == 0 ? (_mistakes == null ? "Fehler werden geladen …" : "keine Fallen") : string.Join(" · ", parts);
    }

    private void RefreshPunish()
    {
        var selected = (PunishList.SelectedItem as PunishRow)?.Opening.Id;
        var rows = FilteredPunishOpenings().Select(o =>
        {
            var score = _progress.PunishScores.GetValueOrDefault(o.Id);
            return new PunishRow(o, o.Name, o.Group + " · " + PunishText(o, _progress.PunishTraps(o).Count()),
                score is { Tried: > 0 } ? $"{score.Percent} %" : "–", PercentBrush(score));
        }).ToList();
        PunishList.ItemsSource = rows;
        PunishList.SelectedItem = rows.FirstOrDefault(r => r.Opening.Id == selected) ?? rows.FirstOrDefault();
        bool ready = _mistakes != null || _db == null;
        StartPunishButton.IsEnabled = PunishOneButton.IsEnabled = rows.Count > 0 && ready;
        NoPunishText.Text = rows.Count == 0
            ? PunishOpenings.Count == 0 ? "Du hast noch keine Eröffnungen ausgewählt. Klick unten auf „Eröffnungen auswählen“." : "Für diese Farbe hast du keine Eröffnungen ausgewählt."
            : _db == null ? "Ohne die Rätsel-Datenbank kommen hier nur Fallen. Herunterladen kannst du sie bei „Puzzles“." : "";
        NoPunishText.Visibility = NoPunishText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPunishFilter(object sender, RoutedEventArgs e)
    {
        if (PunishList != null && OpeningList != null) RefreshPunish(); // null during start-up
    }

    private void OnStartPunish(object sender, RoutedEventArgs e) => StartPunish(FilteredPunishOpenings());

    private void OnStartPunishOne(object sender, RoutedEventArgs e)
    {
        if (PunishOneButton.IsEnabled && PunishList.SelectedItem is PunishRow row) StartPunish([row.Opening]);
    }

    private void StartPunish(List<Opening> openings)
    {
        var traps = new Queue<TrapDefinition>(openings.SelectMany(_progress.PunishTraps).DistinctBy(t => t.Id)
            .OrderBy(t => _progress.SolvedTraps.Contains(t.Id) ? 1 : 0).ThenBy(_ => Random.Shared.Next()));
        var withMistakes = openings.Where(o => _mistakes?.Count(o) > 0).ToList();
        var round = new Queue<Opening>();
        int sinceTrap = 0;

        // Two or three real mistakes, then a trap; every opening has its turn before one comes again.
        Puzzle? Next()
        {
            bool trap = traps.Count > 0 && (withMistakes.Count == 0 || sinceTrap >= 3 || sinceTrap == 2 && Random.Shared.Next(2) == 0);
            if (!trap && _mistakes is { } mistakes)
            {
                var (min, max) = Progress.AutoBand(_progress.TrapRating);
                for (int i = 0; i < withMistakes.Count; i++)
                {
                    if (round.Count == 0) round = new Queue<Opening>(withMistakes.OrderBy(_ => Random.Shared.Next()));
                    if (mistakes.Pick(round.Dequeue(), min, max, _recentSet) is not { } puzzle) continue;
                    Remember(puzzle.Id);
                    sinceTrap++;
                    return puzzle;
                }
            }
            if (traps.Count == 0) return null;
            sinceTrap = 0;
            var next = traps.Dequeue();
            traps.Enqueue(next);
            return next.ToPuzzle();
        }

        if (Next() is not { } first)
        {
            MessageBox.Show("Zu diesen Eröffnungen gibt es ohne die Rätsel-Datenbank keine Stellungen. Herunterladen kannst du sie bei „Puzzles“.", "Schachtrainer");
            return;
        }
        _direct = true;
        StartPuzzle(first, Next, "Nächster Fehler des Gegners");
    }

    private void OnChoosePunish(object sender, RoutedEventArgs e) => ShowOnboarding(first: false, punish: true);

    private void OnEditPunishRow(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Opening opening }) ShowOnboarding(first: false, edit: opening, punish: true);
    }

    private void OnShowTraps(object sender, RoutedEventArgs e) => ShowTrapList();

    /// <summary>The list of single traps (with the player's own ones), a sub-page of "Fallen &amp; Fehler".</summary>
    private void ShowTrapList()
    {
        TabPunish.IsChecked = true;
        PunishPage.Visibility = Visibility.Collapsed;
        TrapsPage.Visibility = Visibility.Visible;
    }

    private void OnLeaveTraps(object sender, RoutedEventArgs e)
    {
        TrapsPage.Visibility = Visibility.Collapsed;
        PunishPage.Visibility = Visibility.Visible;
    }
}
