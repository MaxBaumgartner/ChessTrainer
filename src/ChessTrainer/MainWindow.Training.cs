using System.Windows;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

/// <summary>Solving: tactics from the database, traps, and mistakes coming back.</summary>
public partial class MainWindow
{
    private PuzzleSession? _session;
    /// <summary>Bumped whenever a puzzle starts or ends, so delayed steps of an old one stop.</summary>
    private int _generation;
    private bool _recorded;
    private bool _practiceOnly;
    private int _hintStep;
    private Func<Puzzle?>? _nextPuzzle;
    private string _nextLabel = "Nächstes Rätsel";
    private string? _ratingLine;
    // The move list starts at the opening for traps, at the puzzle for tactics.
    private Position _listStart = Position.Start;
    private List<string> _listPrefix = [];
    private readonly Queue<string> _recent = new();
    private readonly HashSet<string> _recentSet = new(StringComparer.Ordinal);

    private TrapDefinition? TrapOf(Puzzle puzzle) =>
        puzzle.Source == PuzzleSource.Lichess ? null : AllTraps.FirstOrDefault(t => t.Id == puzzle.Id);

    #region Starting

    private void OnStartTactics(object sender, RoutedEventArgs e)
    {
        if (_db is not { } db) return;
        int min, max;
        if (_progress.AutoRange) (min, max) = Progress.AutoBand(_progress.PuzzleRating);
        else if (!ReadRange(out min, out max)) return;
        var chosen = _themeRows.Where(r => r.IsChecked).Select(r => r.Key).ToList();
        if (chosen.Count == 0)
        {
            MessageBox.Show("Wähle mindestens ein Thema.", "Schachtrainer");
            return;
        }
        bool all = chosen.Count == _themeRows.Count;
        _progress.SelectedThemes = all ? [] : chosen.ToHashSet(StringComparer.Ordinal);
        if (!_progress.AutoRange)
        {
            _progress.MinRating = min;
            _progress.MaxRating = max;
        }
        SaveProgress();
        var mask = all ? default : db.Mask(chosen);
        int sinceOwn = 0;
        Puzzle? Next()
        {
            // Every fourth puzzle is a blunder of the player's own, when wanted and there are any.
            if (++sinceOwn >= 4 && NextOwnBlunder() is { } own)
            {
                sinceOwn = 0;
                Remember(own.Id);
                return own;
            }
            // Automatic: the range follows the rating after every puzzle; widened when it is empty.
            if (_progress.AutoRange) (min, max) = Progress.AutoBand(_progress.PuzzleRating);
            Puzzle? puzzle = null;
            if (_progress.PreferWeakThemes)
            {
                // Weak themes first: one theme picked by its solved share, then a puzzle of that theme.
                var weak = db.Mask([WeakThemes.Pick(chosen, _progress.Themes, Random.Shared)]);
                puzzle = db.Random(min, max, weak, _recentSet)
                         ?? (_progress.AutoRange ? db.Random(min - 300, max + 300, weak, _recentSet) : null);
            }
            puzzle ??= db.Random(min, max, mask, _recentSet)
                       ?? (_progress.AutoRange ? db.Random(min - 300, max + 300, mask, _recentSet) : null);
            if (puzzle != null) Remember(puzzle.Id);
            return puzzle;
        }
        var first = Next();
        if (first == null)
        {
            MessageBox.Show("In diesem Wertungsbereich gibt es keine Rätsel zu den gewählten Themen.", "Schachtrainer");
            return;
        }
        StartPuzzle(first, Next, "Nächstes Rätsel");
    }

    private void Remember(string id)
    {
        if (!_recentSet.Add(id)) return;
        _recent.Enqueue(id);
        if (_recent.Count > 500) _recentSet.Remove(_recent.Dequeue());
    }

    private void OnPlayTrap(object sender, RoutedEventArgs e)
    {
        if (TrapList.SelectedItem is not TrapRow row) return;
        var traps = FilteredTraps();
        int index = traps.IndexOf(row.Trap);
        Puzzle? Next()
        {
            index = (index + 1) % traps.Count;
            TrapList.SelectedIndex = index;
            return traps[index].ToPuzzle();
        }
        StartPuzzle(row.Trap.ToPuzzle(), Next, "Nächste Falle");
    }

    private void OnRepeatMistakes(object sender, RoutedEventArgs e)
    {
        var due = new Queue<Puzzle>(_progress.DueMistakes(DateTime.UtcNow)
            .Select(m => m.Source == PuzzleSource.Lichess ? m.Puzzle : AllTraps.FirstOrDefault(t => t.Id == m.PuzzleId)?.ToPuzzle() ?? m.Puzzle)
            .OfType<Puzzle>());
        if (due.Count == 0) return;
        StartPuzzle(due.Dequeue(), () => due.Count > 0 ? due.Dequeue() : null, "Nächster Fehler");
    }

    private void OnRetry(object sender, RoutedEventArgs e)
    {
        if (_rush is { Over: true } rush)
        {
            StartRush(rush.Mode);
            return;
        }
        if (_session == null) return;
        StartPuzzle(_session.Puzzle, _nextPuzzle, _nextLabel, practiceOnly: true);
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        if (_queueOpening != null)
        {
            AdvanceOpeningQueue();
            return;
        }
        if (_nextPuzzle == null)
        {
            OnBackToMenu(sender, e);
            return;
        }
        var next = _nextPuzzle.Invoke();
        if (next == null)
        {
            OnBackToMenu(sender, e);
            MessageBox.Show(_nextLabel == "Nächster Fehler" ? "Alle fälligen Fehler sind wiederholt." : "Keine weiteren Rätsel gefunden.", "Schachtrainer");
            return;
        }
        StartPuzzle(next, _nextPuzzle, _nextLabel);
    }

    private async void StartPuzzle(Puzzle puzzle, Func<Puzzle?>? next, string nextLabel, bool practiceOnly = false)
    {
        int generation = ++_generation;
        _editing = false;
        _session = new PuzzleSession(puzzle);
        _recorded = false;
        _practiceOnly = practiceOnly;
        _hintStep = 0;
        _ratingLine = null;
        _nextPuzzle = next;
        _nextLabel = nextLabel;
        _wrongBefore = null;
        _wrongMove = null;
        _showingWhy = false;
        WhyButton.Content = "Warum war mein Zug falsch?";
        if (_rush == null && _dailyPuzzleShown != null && puzzle.Id != _dailyPuzzleShown.Id) _dailyPuzzleShown = null;
        ShowPanel(TrainPanel);
        RushBar.Visibility = _rush != null ? Visibility.Visible : Visibility.Collapsed;
        Board.Interactive = null;
        Board.Arrow = null;
        Board.HintSquare = null;
        Board.WrongSquare = null;
        Board.LastMove = null;
        Board.Flipped = _session.SolverColor == PieceColor.Black;
        BoardCaption.Text = $"Du spielst {Notation.ColorName(_session.SolverColor)}";

        var trap = TrapOf(puzzle);
        if (trap != null)
        {
            TrainTitle.Text = trap.Name;
            TrainSubtitle.Text = (trap.Own ? "Eigene Falle" : "Eröffnungsfalle") + (trap.Opening.Length > 0 ? " · " + trap.Opening : "");
        }
        else if (puzzle.Source == PuzzleSource.OwnGame)
        {
            TrainTitle.Text = "Dein Patzer";
            TrainSubtitle.Text = $"Aus deiner Partie {puzzle.Name}";
        }
        else if (puzzle.Source == PuzzleSource.Opening)
        {
            TrainTitle.Text = practiceOnly ? "Fehler bestrafen (Übung)" : "Fehler bestrafen";
            TrainSubtitle.Text = puzzle.Name ?? "";
        }
        else if (_rush is { } rush)
        {
            TrainTitle.Text = "Puzzle Rush";
            TrainSubtitle.Text = $"{rush.ModeName} · Rätsel {rush.Solved + rush.Strikes + 1} · Wertung um {Rush.Band(rush.Solved).Min + 60}";
        }
        else if (_dailyPuzzleShown?.Id == puzzle.Id)
        {
            TrainTitle.Text = "Tägliches Rätsel";
            TrainSubtitle.Text = practiceOnly ? "Heute schon gelöst – das zählt nur als Übung." : "Löse es, damit deine Serie weiterläuft.";
        }
        else
        {
            TrainTitle.Text = practiceOnly ? "Taktik-Rätsel (Übung)" : "Taktik-Rätsel";
            TrainSubtitle.Text = "Die Themen siehst du nach dem Lösen.";
        }
        SetStatus("Schau dir die Stellung an …", "", null);
        TrapDescriptionText.Visibility = Visibility.Collapsed;
        bool isTrap = puzzle.IsTrap, isOwn = puzzle.Source == PuzzleSource.OwnGame;
        PuzzleEloText.Text = isOwn ? "–" : puzzle.Rating.ToString();
        MyEloLabel.Text = isTrap ? "Deine Fallen-Wertung" : "Deine Taktik-Wertung";
        MyEloText.Text = (isTrap ? _progress.TrapRating : _progress.PuzzleRating).ToString();
        MyEloChange.Text = practiceOnly ? "Übung" : isOwn ? "zählt nicht" : "";
        MyEloChange.Foreground = (Brush)FindResource("Muted");
        NextButton.Content = nextLabel;
        UpdateButtons();

        // Traps show their opening move by move, tactics just the position. "Punish the mistake" goes straight to it.
        if (trap != null && _direct)
        {
            _listStart = Position.Start;
            _listPrefix = [];
            var position = Position.Start;
            foreach (var move in San.PlayLine(Position.Start, San.Tokens(trap.Setup)).Moves)
            {
                _listPrefix.Add(San.ToSan(position, move));
                position = position.Play(move);
            }
            Board.Show(position);
            MoveListText.Text = Notation.MoveList(_listStart, _listPrefix);
            if (!await Wait(700, generation)) return;
        }
        else if (trap != null)
        {
            var (moves, _) = San.PlayLine(Position.Start, San.Tokens(trap.Setup));
            _listStart = Position.Start;
            _listPrefix = [];
            var position = Position.Start;
            Board.Show(position);
            MoveListText.Text = "";
            if (!await Wait(400, generation)) return;
            foreach (var move in moves)
            {
                var after = position.Play(move);
                _listPrefix.Add(San.ToSan(position, move));
                Board.Show(after, move);
                Board.LastMove = move;
                Sounds.PlayMove(position, move, after);
                position = after;
                MoveListText.Text = Notation.MoveList(_listStart, _listPrefix);
                if (!await Wait(practiceOnly ? 150 : 420, generation)) return;
            }
        }
        else
        {
            _listStart = Position.FromFen(puzzle.Fen);
            _listPrefix = [];
            Board.Show(_listStart);
            MoveListText.Text = "";
            if (!await Wait(_rush != null ? 350 : 700, generation)) return;
        }

        var before = _session.Position;
        _session.Begin();
        ShowMove(before, _session.LastMove);
        Board.Interactive = _session.SolverColor;
        SetStatus($"{Notation.ColorName(_session.SolverColor)} ist am Zug",
            isTrap ? "Dein Gegner hat gerade einen Fehler gemacht. Bestrafe ihn!"
            : isOwn ? "Hier hast du in der Partie danebengegriffen. Finde den besten Zug!" : "Finde den besten Zug.", null);
        UpdateButtons();
    }

    #endregion

    #region Playing

    private async void OnBoardMove(Move move)
    {
        if (_editing)
        {
            EditorMove(move);
            return;
        }
        if (_guess != null && ExercisePanel.Visibility == Visibility.Visible)
        {
            GuessMove(move);
            return;
        }
        if (_opening != null && OpeningPanel.Visibility == Visibility.Visible)
        {
            OpeningMove(move);
            return;
        }
        if (_game != null && GamePanel.Visibility == Visibility.Visible)
        {
            GameMove(move);
            return;
        }
        if (_session is not { } session) return;
        int generation = _generation;
        var before = session.Position;
        var verdict = session.TryMove(move);
        switch (verdict)
        {
            case MoveVerdict.Wrong when _rush != null:
                Board.Show(session.Position);
                RushWrong(move);
                break;

            case MoveVerdict.Wrong:
                _wrongBefore = before;
                _wrongMove = move;
                Board.Show(session.Position);
                Board.WrongSquare = move.To;
                Sounds.Play(Sfx.Wrong);
                Record();
                SetStatus("Das ist nicht der beste Zug", "Versuch es weiter – das Rätsel zählt aber als nicht gelöst." + RatingSuffix(), false);
                UpdateButtons();
                if (await Wait(900, generation)) Board.WrongSquare = null;
                break;

            case MoveVerdict.Correct:
                Board.Interactive = null;
                ClearHints();
                ShowMove(before, move);
                Sounds.Play(Sfx.Correct);
                SetStatus("Richtig!", "Weiter so …", true);
                UpdateButtons();
                if (!await Wait(500, generation)) return;
                var beforeReply = session.Position;
                var reply = session.PlayOpponent();
                ShowMove(beforeReply, reply);
                if (session.Finished) Done();
                else
                {
                    Board.Interactive = session.SolverColor;
                    SetStatus("Richtig! Und jetzt?", "Finde den nächsten Zug.", true);
                    UpdateButtons();
                }
                break;

            case MoveVerdict.Solved:
                ClearHints();
                ShowMove(before, move);
                if (_rush != null) RushSolved();
                else Done();
                break;

            default:
                Board.Show(session.Position);
                break;
        }
    }

    private void OnHint(object sender, RoutedEventArgs e)
    {
        if (_session is not { IsSolversTurn: true } session) return;
        if (_hintStep == 0)
        {
            Board.HintSquare = session.HintPiece();
            _hintStep = 1;
        }
        else
        {
            Board.Arrow = session.HintMove();
            _hintStep = 2;
        }
        UpdateButtons();
    }

    private async void OnSolution(object sender, RoutedEventArgs e)
    {
        if (_session is not { IsSolversTurn: true } session) return;
        int generation = _generation;
        Board.Interactive = null;
        ClearHints();
        session.PlaySolutionMove(); // marks the attempt as shown before it is counted
        Record();
        // Replay from the solver's move: the session has already made it, so show it now.
        ShowMove(null, session.LastMove);
        SetStatus("Lösung", "Das Rätsel zählt als nicht gelöst." + RatingSuffix(), false);
        UpdateButtons();
        while (!session.Finished)
        {
            if (!await Wait(700, generation)) return;
            var before = session.Position;
            if (session.Position.SideToMove == session.SolverColor) session.PlaySolutionMove();
            else session.PlayOpponent();
            ShowMove(before, session.LastMove);
        }
        Done();
    }

    private void Done()
    {
        if (_session is not { } session) return;
        Board.Interactive = null;
        bool clean = !session.Failed && session.Help == HelpLevel.None;
        Record();
        if (clean) Sounds.Play(Sfx.Solved);
        string title = session.Help == HelpLevel.Solution ? "Lösung gezeigt"
            : session.Failed ? "Gelöst – aber mit Fehler"
            : session.Help != HelpLevel.None ? "Gelöst – mit Tipp"
            : "Gelöst!";
        SetStatus(title, (RatingSuffix() + DailyDone(session)).TrimStart(), clean);

        var puzzle = session.Puzzle;
        var trap = TrapOf(puzzle);
        if (puzzle.Source == PuzzleSource.OwnGame)
        {
            TrapDescriptionText.Text = $"In der Partie hast du {Notation.German(puzzle.Description ?? "")} gespielt.";
            TrapDescriptionText.Visibility = Visibility.Visible;
        }
        else if (trap == null)
        {
            var themes = puzzle.Themes.Where(ThemeNames.IsTrainable).Select(ThemeNames.Display);
            TrainSubtitle.Text = (puzzle.Source == PuzzleSource.Opening ? puzzle.Name : $"Rätsel-Wertung {puzzle.Rating}") + $" · {string.Join(", ", themes)}";
        }
        else if (trap.Description.Length > 0)
        {
            TrapDescriptionText.Text = trap.Description;
            TrapDescriptionText.Visibility = Visibility.Visible;
        }
        UpdateButtons();
    }

    /// <summary>Counts the attempt once (not in practice mode) and saves.</summary>
    private void Record()
    {
        if (_session is not { } session || _recorded || _practiceOnly) return;
        _recorded = true;
        if (session.Puzzle.Source == PuzzleSource.OwnGame)
        {
            _progress.Record(session.Puzzle, session.Score, DateTime.UtcNow);
            SaveProgress();
            return;
        }
        bool trap = session.Puzzle.IsTrap;
        int before = trap ? _progress.TrapRating : _progress.PuzzleRating;
        int change = _progress.Record(session.Puzzle, session.Score, DateTime.UtcNow);
        _ratingLine = $"{(trap ? "Fallen" : "Taktik")}-Wertung {before} → {before + change} ({(change >= 0 ? "+" : "")}{change})";
        MyEloText.Text = (before + change).ToString();
        MyEloChange.Text = (change >= 0 ? "+" : "") + change;
        MyEloChange.Foreground = (Brush)FindResource(change >= 0 ? "Accent" : "Bad");
        SaveProgress();
        CheckAchievements();
    }

    private string RatingSuffix() => _ratingLine == null ? "" : "\n" + _ratingLine;

    #endregion

    #region Display

    private void ShowMove(Position? before, Move? move)
    {
        if (_session is not { } session) return;
        Board.Show(session.Position, move);
        Board.LastMove = move;
        if (move is { } m && before != null) Sounds.PlayMove(before, m, session.Position);
        else if (move != null) Sounds.Play(session.Position.IsCheck ? Sfx.Check : Sfx.Move);
        MoveListText.Text = Notation.MoveList(_listStart, _listPrefix.Concat(session.PlayedSan));
    }

    private void ClearHints()
    {
        Board.HintSquare = null;
        Board.Arrow = null;
        Board.WrongSquare = null;
        _hintStep = 0;
    }

    private void SetStatus(string text, string detail, bool? good)
    {
        StatusText.Text = text;
        StatusDetail.Text = detail;
        StatusDetail.Visibility = detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        StatusCard.Background = good switch
        {
            true => new SolidColorBrush(Color.FromRgb(0x3E, 0x55, 0x2A)),
            false => new SolidColorBrush(Color.FromRgb(0x5E, 0x33, 0x2E)),
            null => (Brush)FindResource("CardBg")
        };
    }

    private void UpdateButtons()
    {
        var session = _session;
        bool rush = _rush != null;
        var helpVisibility = rush ? Visibility.Collapsed : Visibility.Visible;
        HelpButtons.Visibility = helpVisibility;
        DeductionText.Visibility = helpVisibility;
        NextButton.Visibility = helpVisibility;
        WhyButton.Visibility = !rush && _wrongMove != null && EngineInstalled ? Visibility.Visible : Visibility.Collapsed;
        if (rush)
        {
            RetryButton.IsEnabled = _rush!.Over;
            RetryButton.Content = "Neuer Rush";
            return;
        }
        RetryButton.Content = "Nochmal";
        bool turn = session is { IsSolversTurn: true } && !_showingWhy;
        HintButton.IsEnabled = turn && _hintStep < 2;
        HintButton.Content = _hintStep == 0 ? "Tipp: Figur" : "Tipp: Zug";
        SolutionButton.IsEnabled = turn;
        RetryButton.IsEnabled = session != null && (session.Finished || session.Failed);
        // Green only once the puzzle is over (solved, or the solution was shown).
        // No skipping: the next puzzle only once this one is solved or its solution was shown.
        bool over = session is { Finished: true };
        NextButton.Style = over ? (Style)FindResource("Primary") : (Style)FindResource("Secondary");
        NextButton.IsEnabled = over;
        NextButton.ToolTip = over ? null : "Erst lösen oder „Lösung zeigen“";
    }

    /// <summary>Waits, then tells whether the same puzzle is still on.</summary>
    private async Task<bool> Wait(int milliseconds, int generation)
    {
        await Task.Delay(milliseconds);
        return generation == _generation;
    }

    #endregion
}
