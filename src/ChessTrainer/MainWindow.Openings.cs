using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

/// <summary>An opening in the openings list.</summary>
public sealed record OpeningRow(Opening Opening, string Name, string Group, string Runs, string Done);

/// <summary>Learning openings: the first-start choice, the openings list and practising a line.</summary>
public partial class MainWindow
{
    private OpeningSession? _opening;
    private readonly Dictionary<string, CheckBox> _onboardBoxes = [];
    private bool _onboardFirst;

    /// <summary>The openings the player chose, in the built-in order.</summary>
    private List<Opening> ChosenOpenings =>
        Openings.All.Where(o => _progress.ChosenOpenings?.Contains(o.Id) == true).ToList();

    private void RefreshOpenings()
    {
        var chosen = ChosenOpenings;
        OpeningsCountText.Text = chosen.Count == 0 ? "–" : $"{chosen.Count(o => _progress.OpeningLearned(o.Id))}/{chosen.Count}";
        var selected = (OpeningList.SelectedItem as OpeningRow)?.Opening.Id;
        var rows = chosen.Select(o =>
        {
            int runs = Math.Min(_progress.OpeningRuns.GetValueOrDefault(o.Id), Openings.LearnedAfter);
            bool learned = _progress.OpeningLearned(o.Id);
            return new OpeningRow(o, o.Name, o.Group, learned ? "gelernt" : $"{runs}/{Openings.LearnedAfter}", learned ? "✓" : "");
        }).ToList();
        OpeningList.ItemsSource = rows;
        OpeningList.SelectedItem = rows.FirstOrDefault(r => r.Opening.Id == selected)
                                   ?? rows.FirstOrDefault(r => r.Done == "") ?? rows.FirstOrDefault();
        NoOpeningsText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        OpeningList.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        PracticeOpeningButton.IsEnabled = rows.Count > 0;
    }

    #region First-start choice

    private void ShowOnboarding(bool first)
    {
        _onboardFirst = first;
        _generation++;
        _opening = null;
        OnboardTitle.Text = first ? "Willkommen!" : "Eröffnungen auswählen";
        OnboardSkip.Content = first ? "Später auswählen" : "Abbrechen";
        OnboardList.Children.Clear();
        _onboardBoxes.Clear();
        var chosen = _progress.ChosenOpenings ?? [];
        var muted = (Brush)FindResource("Muted");
        foreach (string group in Openings.Groups)
        {
            OnboardList.Children.Add(new TextBlock
            {
                Text = group, FontSize = 16, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, OnboardList.Children.Count == 0 ? 0 : 14, 0, 6)
            });
            foreach (var opening in Openings.All.Where(o => o.Group == group))
            {
                var texts = new StackPanel();
                texts.Children.Add(new TextBlock { Text = opening.Name, FontWeight = FontWeights.SemiBold });
                texts.Children.Add(new TextBlock { Text = opening.Description, Foreground = muted, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                var box = new CheckBox { Content = texts, IsChecked = chosen.Contains(opening.Id), Margin = new Thickness(0, 0, 0, 8) };
                box.Click += (_, _) =>
                {
                    PreviewOpening(opening);
                    UpdateOnboardCount();
                };
                _onboardBoxes[opening.Id] = box;
                OnboardList.Children.Add(box);
            }
        }
        Board.Interactive = null;
        Board.Arrow = null;
        UpdateOnboardCount();
        ShowPanel(OnboardPanel);
    }

    private void PreviewOpening(Opening opening)
    {
        Board.Flipped = opening.Side == PieceColor.Black;
        Board.Show(opening.End);
        Board.LastMove = opening.Line[^1];
        BoardCaption.Text = $"{opening.Name} – Stellung nach {(opening.Line.Count + 1) / 2} Zügen";
    }

    private void UpdateOnboardCount()
    {
        int n = _onboardBoxes.Values.Count(b => b.IsChecked == true);
        OnboardCount.Text = n == 0 ? "Noch nichts ausgewählt." : n == 1 ? "1 Eröffnung ausgewählt." : $"{n} Eröffnungen ausgewählt.";
    }

    private void OnOnboardDone(object sender, RoutedEventArgs e)
    {
        _progress.ChosenOpenings = _onboardBoxes.Where(b => b.Value.IsChecked == true).Select(b => b.Key).ToList();
        SaveProgress();
        LeaveOnboarding();
        if (_progress.ChosenOpenings.Count > 0) TabOpenings.IsChecked = true;
    }

    private void OnOnboardSkip(object sender, RoutedEventArgs e)
    {
        if (_onboardFirst)
        {
            _progress.ChosenOpenings = [];
            SaveProgress();
        }
        LeaveOnboarding();
    }

    private void LeaveOnboarding()
    {
        Board.Flipped = false;
        Board.Show(Position.Start);
        Board.LastMove = null;
        OnBackToMenu(this, new RoutedEventArgs());
    }

    private void OnChooseOpenings(object sender, RoutedEventArgs e) => ShowOnboarding(first: false);

    #endregion

    #region Practising

    private void OnPracticeOpening(object sender, RoutedEventArgs e)
    {
        if (OpeningList.SelectedItem is OpeningRow row) StartOpening(row.Opening);
    }

    private async void StartOpening(Opening opening)
    {
        _generation++;
        var session = _opening = new OpeningSession(opening);
        ShowPanel(OpeningPanel);
        Board.Flipped = opening.Side == PieceColor.Black;
        Board.Arrow = null;
        Board.HintSquare = null;
        Board.WrongSquare = null;
        Board.LastMove = null;
        Board.Show(Position.Start);
        BoardCaption.Text = $"{opening.Name} – du spielst {Notation.ColorName(opening.Side)}";
        OpeningTitle.Text = opening.Name;
        OpeningSubtitle.Text = $"Du spielst {Notation.ColorName(opening.Side)}. Der Gegner antwortet nach der Theorie.";
        OpeningDescriptionText.Text = opening.Description;
        UpdateOpeningView();
        await OpponentOpeningMoveAsync(session);
    }

    private async Task OpponentOpeningMoveAsync(OpeningSession session)
    {
        if (session.Finished || session.IsLearnersTurn) return;
        int generation = _generation;
        Board.Interactive = null;
        UpdateOpeningView();
        await Task.Delay(session.Played == 0 ? 300 : 450);
        if (generation != _generation || _opening != session) return;
        var before = session.Position;
        var move = session.PlayOpponent();
        if (move == null) return;
        Board.Show(session.Position, move);
        Board.LastMove = move;
        Sounds.PlayMove(before, move.Value, session.Position);
        UpdateOpeningView();
    }

    private async void OpeningMove(Move move)
    {
        if (_opening is not { } session) return;
        var before = session.Position;
        var verdict = session.TryMove(move);
        switch (verdict)
        {
            case OpeningVerdict.Illegal or OpeningVerdict.NotYourTurn:
                return;
            case OpeningVerdict.Wrong:
                Sounds.Play(Sfx.Wrong);
                Board.Show(session.Position);
                Board.WrongSquare = move.To;
                Board.Arrow = session.ExpectedMove;
                string right = Notation.German(San.ToSan(before, session.ExpectedMove!.Value));
                SetOpeningStatus("Nicht der Theoriezug", $"In dieser Eröffnung spielt man hier {right} (Pfeil). Spiel den Zug nach.", "Bad");
                return;
        }
        Board.WrongSquare = null;
        Board.Arrow = null;
        Board.Show(session.Position, move);
        Board.LastMove = move;
        Sounds.PlayMove(before, move, session.Position);
        if (verdict == OpeningVerdict.Finished)
        {
            FinishOpening(session);
            return;
        }
        UpdateOpeningView();
        await OpponentOpeningMoveAsync(session);
    }

    private void FinishOpening(OpeningSession session)
    {
        bool wasLearned = _progress.OpeningLearned(session.Opening.Id);
        _progress.RecordOpening(session.Opening.Id, session.Clean);
        SaveProgress();
        Sounds.Play(session.Clean ? Sfx.Solved : Sfx.Correct);
        int runs = _progress.OpeningRuns.GetValueOrDefault(session.Opening.Id);
        string detail = _progress.OpeningLearned(session.Opening.Id)
            ? wasLearned ? "Diese Eröffnung kannst du schon. Wiederholen hält sie frisch." : "Drei fehlerfreie Durchgänge – die Eröffnung ist gelernt ✓"
            : session.Clean
                ? Openings.LearnedAfter - runs == 1 ? "Noch ein fehlerfreier Durchgang bis „gelernt“." : $"Noch {Openings.LearnedAfter - runs} fehlerfreie Durchgänge bis „gelernt“."
                : "Mit Fehlern oder Tipps zählt der Durchgang nicht. Versuch es gleich nochmal.";
        string title = session.Clean ? "Fehlerfrei!" : "Durch – mit Fehlern oder Tipps";
        SetOpeningStatus(title, detail, session.Clean ? "Accent" : null);
        UpdateOpeningView(updateStatus: false);
    }

    private void UpdateOpeningView(bool updateStatus = true)
    {
        if (_opening is not { } session) return;
        OpeningMovesText.Text = Notation.MoveList(Position.Start, session.PlayedSan);
        OpeningProgress.Value = session.Count == 0 ? 0 : (double)session.Played / session.Count;
        bool yourTurn = session.IsLearnersTurn;
        Board.Interactive = yourTurn ? session.Opening.Side : null;
        OpeningHintButton.IsEnabled = yourTurn;
        OpeningNextButton.Content = session.Finished ? "Nächste Eröffnung" : "Andere Eröffnung";
        if (!updateStatus) return;
        if (yourTurn) SetOpeningStatus("Dein Zug", $"Zug {session.Played / 2 + 1} – welcher Zug gehört hierher?", null);
        else if (!session.Finished) SetOpeningStatus("Gegner zieht …", "", null);
    }

    private void SetOpeningStatus(string title, string detail, string? brush)
    {
        OpeningStatusText.Text = title;
        OpeningStatusText.Foreground = brush == null ? (Brush)FindResource("Fg") : (Brush)FindResource(brush);
        OpeningStatusDetail.Text = detail;
    }

    private void OnOpeningHint(object sender, RoutedEventArgs e)
    {
        if (_opening is not { } session || session.Hint() is not { } move) return;
        Board.Arrow = move;
        SetOpeningStatus("Tipp", $"Spiel {Notation.German(San.ToSan(session.Position, move))}.", null);
    }

    private void OnRetryOpening(object sender, RoutedEventArgs e)
    {
        if (_opening != null) StartOpening(_opening.Opening);
    }

    private void OnNextOpening(object sender, RoutedEventArgs e)
    {
        var chosen = ChosenOpenings;
        if (chosen.Count == 0 || _opening == null)
        {
            OnBackToMenu(sender, e);
            return;
        }
        int index = chosen.FindIndex(o => o.Id == _opening.Opening.Id);
        // Next one in the list, preferring openings that are not learned yet.
        var order = chosen.Skip(index + 1).Concat(chosen.Take(index + 1)).ToList();
        var next = order.FirstOrDefault(o => o.Id != _opening.Opening.Id && !_progress.OpeningLearned(o.Id))
                   ?? order.First();
        StartOpening(next);
    }

    #endregion
}
