using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    /// <summary>One page of the choice: no colour yet, a colour, or a colour and a first move.</summary>
    private sealed record WizardStep(PieceColor? Color, string? FirstMove);

    private readonly List<WizardStep> _wizard = [];
    private int _wizardAt;
    private HashSet<string> _onboardChosen = [];

    private static string FirstMove(Opening opening) => San.Tokens(opening.Moves).First();

    private static string FirstMoveName(string move) => move switch
    {
        "e4" => "Königsbauer", "d4" => "Damenbauer", "c4" => "Englisch", "Nf3" => "Réti", _ => ""
    };

    private void ShowOnboarding(bool first)
    {
        _onboardFirst = first;
        _generation++;
        _opening = null;
        _onboardChosen = [.. _progress.ChosenOpenings ?? []];
        OnboardSkip.Content = first ? "Später auswählen" : "Abbrechen";
        _wizard.Clear();
        _wizard.Add(new WizardStep(null, null));
        _wizardAt = 0;
        RenderWizard();
        OnboardOverlay.Visibility = Visibility.Visible;
    }

    private void GoWizard(WizardStep step)
    {
        _wizard.RemoveRange(_wizardAt + 1, _wizard.Count - _wizardAt - 1);
        _wizard.Add(step);
        _wizardAt = _wizard.Count - 1;
        RenderWizard();
    }

    private void WizardBack()
    {
        if (_wizardAt == 0) return;
        _wizardAt--;
        RenderWizard();
    }

    private void WizardForward()
    {
        if (_wizardAt >= _wizard.Count - 1) return;
        _wizardAt++;
        RenderWizard();
    }

    private void OnOnboardBack(object sender, RoutedEventArgs e) => WizardBack();

    /// <summary>The side buttons of the mouse go back and forward in the opening choice.</summary>
    private void OnSideMouseButton(object sender, MouseButtonEventArgs e)
    {
        if (OnboardOverlay.Visibility != Visibility.Visible) return;
        if (e.ChangedButton == MouseButton.XButton1) WizardBack();
        else if (e.ChangedButton == MouseButton.XButton2) WizardForward();
        else return;
        e.Handled = true;
    }

    private void RenderWizard()
    {
        var step = _wizard[_wizardAt];
        OnboardBack.Visibility = _wizardAt > 0 ? Visibility.Visible : Visibility.Collapsed;
        const string mouse = " Mit den seitlichen Maustasten gehst du zurück und vor.";
        var tiles = new List<Border>();
        bool pictures = false;
        if (step.Color is not { } color)
        {
            OnboardTitle.Text = _onboardFirst ? "Willkommen! Welche Farbe willst du üben?" : "Eröffnungen auswählen: welche Farbe?";
            OnboardHint.Text = "Du kannst danach auch die andere Farbe dazunehmen und alles später ändern." + mouse;
            foreach (var c in new[] { PieceColor.White, PieceColor.Black })
            {
                int n = Openings.All.Count(o => o.Side == c && _onboardChosen.Contains(o.Id));
                var target = new WizardStep(c, null);
                tiles.Add(WizardTile(Position.Start, c == PieceColor.Black, null, Notation.ColorName(c),
                    Chosen(n), null, () => GoWizard(target)));
            }
        }
        else if (step.FirstMove is not { } move)
        {
            OnboardTitle.Text = color == PieceColor.White ? "Weiß: Womit eröffnest du?" : "Schwarz: Wogegen willst du gewappnet sein?";
            OnboardHint.Text = "Wähl den ersten Zug von Weiß." + mouse;
            foreach (var group in Openings.All.Where(o => o.Side == color).GroupBy(FirstMove))
            {
                var position = Position.Start;
                var firstMove = San.Parse(position, group.Key);
                int n = group.Count(o => _onboardChosen.Contains(o.Id));
                string name = FirstMoveName(group.Key);
                string title = (color == PieceColor.White ? "1." : "Gegen 1.") + Notation.German(group.Key);
                string sub = (name.Length > 0 ? name + " · " : "") + (group.Count() == 1 ? "1 Eröffnung" : $"{group.Count()} Eröffnungen") +
                             (n > 0 ? " · " + Chosen(n) : "");
                var target = new WizardStep(color, group.Key);
                tiles.Add(WizardTile(position.Play(firstMove), color == PieceColor.Black, firstMove, title, sub, null, () => GoWizard(target)));
            }
        }
        else
        {
            pictures = true;
            OnboardTitle.Text = $"{Notation.ColorName(color)} · {(color == PieceColor.White ? "1." : "gegen 1.")}{Notation.German(move)}";
            OnboardHint.Text = "Klick auf ein Bild, um die Eröffnung auszuwählen (✓). Nimm so viele du willst." + mouse;
            foreach (var opening in Openings.All.Where(o => o.Side == color && FirstMove(o) == move))
            {
                var id = opening.Id;
                Border? tile = null;
                tile = WizardTile(opening.End, color == PieceColor.Black, opening.Line[^1], opening.Name, opening.Description,
                    _onboardChosen.Contains(id), () =>
                    {
                        if (!_onboardChosen.Remove(id)) _onboardChosen.Add(id);
                        SetTileChecked(tile!, _onboardChosen.Contains(id));
                        UpdateOnboardCount();
                    });
                tiles.Add(tile);
            }
        }
        int columns = pictures ? 4 : tiles.Count;
        var grid = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = columns,
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = pictures ? 1000 : columns * 340
        };
        foreach (var tile in tiles) grid.Children.Add(tile);
        OnboardContent.Content = grid;
        OnboardScroll.ScrollToTop();
        UpdateOnboardCount();

        static string Chosen(int n) => n == 0 ? "noch nichts ausgewählt" : $"{n} ausgewählt";
    }

    /// <summary>A picture of a position with a title; a check mark when <paramref name="check"/> is true.</summary>
    private Border WizardTile(Position position, bool flipped, Move? last, string title, string sub, bool? check, Action click)
    {
        var board = new Controls.BoardView
        {
            Width = 320, Height = 320, Pieces = Board.Pieces, Theme = Board.Theme, ShowCoordinates = false,
            Flipped = flipped, IsHitTestVisible = false, Focusable = false
        };
        board.Show(position);
        board.LastMove = last;
        var picture = new Grid();
        picture.Children.Add(new Viewbox { Child = board, Stretch = Stretch.Uniform });
        if (check != null)
        {
            var dim = new Border { Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), Tag = "dim" };
            var badge = new Border
            {
                Tag = "badge", Width = 52, Height = 52, CornerRadius = new CornerRadius(26),
                Background = (Brush)FindResource("Accent"), BorderBrush = Brushes.White, BorderThickness = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "\uE73E", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 24, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            picture.Children.Add(dim);
            picture.Children.Add(badge);
        }
        var stack = new StackPanel();
        stack.Children.Add(picture);
        stack.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 2, 0), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(2, 2, 2, 0), TextWrapping = TextWrapping.Wrap });
        var tile = new Border
        {
            Child = stack, Background = (Brush)FindResource("CardBg"), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10), Margin = new Thickness(8), BorderThickness = new Thickness(3),
            BorderBrush = Brushes.Transparent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Top
        };
        tile.MouseEnter += (_, _) => { if (tile.Tag is not true) tile.BorderBrush = new SolidColorBrush(Color.FromRgb(0x5A, 0x57, 0x53)); };
        tile.MouseLeave += (_, _) => { if (tile.Tag is not true) tile.BorderBrush = Brushes.Transparent; };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        if (check != null) SetTileChecked(tile, check.Value);
        return tile;
    }

    private void SetTileChecked(Border tile, bool on)
    {
        tile.Tag = on;
        tile.BorderBrush = on ? (Brush)FindResource("Accent") : Brushes.Transparent;
        var picture = (Grid)((StackPanel)tile.Child).Children[0];
        foreach (var child in picture.Children.OfType<Border>())
            child.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateOnboardCount()
    {
        int n = _onboardChosen.Count;
        OnboardCount.Text = n == 0 ? "Noch nichts ausgewählt" : n == 1 ? "1 Eröffnung ausgewählt" : $"{n} Eröffnungen ausgewählt";
    }

    private void OnOnboardDone(object sender, RoutedEventArgs e)
    {
        _progress.ChosenOpenings = Openings.All.Where(o => _onboardChosen.Contains(o.Id)).Select(o => o.Id).ToList();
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
        OnboardOverlay.Visibility = Visibility.Collapsed;
        OnboardContent.Content = null;
        OnBackToMenu(this, new RoutedEventArgs());
    }

    private void OnChooseOpenings(object sender, RoutedEventArgs e) => ShowOnboarding(first: false);

    /// <summary>For <c>--screenshot</c>: white, black, a first move, pick:&lt;id&gt;, back, fwd.</summary>
    private void WizardSnapshot(string what)
    {
        var step = _wizard[_wizardAt];
        if (what == "white") GoWizard(new WizardStep(PieceColor.White, null));
        else if (what == "black") GoWizard(new WizardStep(PieceColor.Black, null));
        else if (what == "back") WizardBack();
        else if (what == "fwd") WizardForward();
        else if (what.StartsWith("pick:"))
        {
            string id = what[5..];
            if (!_onboardChosen.Remove(id)) _onboardChosen.Add(id);
            RenderWizard();
        }
        else GoWizard(step with { FirstMove = what });
    }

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
