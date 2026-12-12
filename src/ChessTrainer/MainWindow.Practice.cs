using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

/// <summary>Puzzle Rush, coordinate training and the blind quiz.</summary>
public partial class MainWindow
{
    private static readonly System.Globalization.CultureInfo German = System.Globalization.CultureInfo.GetCultureInfo("de-DE");

    #region Puzzle Rush

    private sealed class RushState
    {
        public required string Mode { get; init; }
        public required string ModeName { get; init; }
        public TimeSpan? Limit { get; init; }
        public DateTime Started { get; } = DateTime.UtcNow;
        public int Solved { get; set; }
        public int Strikes { get; set; }
        public bool Over { get; set; }
        public DispatcherTimer? Timer { get; set; }
    }

    private RushState? _rush;

    private string RushMode => Rush5.IsChecked == true ? "5" : RushSurvival.IsChecked == true ? "ueberleben" : "3";

    private void OnStartRush(object sender, RoutedEventArgs e) => StartRush(RushMode);

    private void StartRush(string mode)
    {
        if (_db == null)
        {
            MessageBox.Show("Für Puzzle Rush braucht es die Rätsel-Datenbank (Reiter Taktik).", "Schachtrainer");
            return;
        }
        StopRush();
        var info = Rush.Modes.First(m => m.Key == mode);
        _rush = new RushState { Mode = mode, ModeName = info.Name, Limit = info.Time };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => UpdateRushBar();
        _rush.Timer = timer;
        timer.Start();
        NextRushPuzzle();
    }

    private void NextRushPuzzle()
    {
        if (_rush is not { Over: false } rush || _db is not { } db) return;
        var (min, max) = Rush.Band(rush.Solved);
        var puzzle = db.Random(min, max, default, _recentSet) ?? db.Random(min - 300, max + 300, default, _recentSet);
        if (puzzle == null)
        {
            EndRush("Keine Rätsel mehr!");
            return;
        }
        Remember(puzzle.Id);
        StartPuzzle(puzzle, null, "", practiceOnly: true);
        UpdateRushBar();
    }

    private void UpdateRushBar()
    {
        if (_rush is not { } rush) return;
        if (rush.Limit is { } limit)
        {
            var left = limit - (DateTime.UtcNow - rush.Started);
            if (left <= TimeSpan.Zero && !rush.Over)
            {
                EndRush("Die Zeit ist um!");
                left = TimeSpan.Zero;
            }
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            RushTimeText.Text = $"{(int)left.TotalMinutes}:{left.Seconds:00}";
            RushTimeText.Foreground = left.TotalSeconds < 20 && !rush.Over ? (Brush)FindResource("Bad") : (Brush)FindResource("Fg");
        }
        else RushTimeText.Text = "∞";
        RushScoreText.Text = rush.Solved.ToString();
        RushStrikesText.Text = $"{rush.Strikes} / {Rush.Strikes}";
    }

    private async void RushWrong(Move wrong)
    {
        if (_rush is not { Over: false } rush || _session is not { } session) return;
        int generation = _generation;
        rush.Strikes++;
        Board.Interactive = null;
        Board.WrongSquare = wrong.To;
        Board.Arrow = session.ExpectedMove;
        Sounds.Play(Sfx.Wrong);
        SetStatus("Falsch", "Der Pfeil zeigt den richtigen Zug.", false);
        UpdateRushBar();
        if (!await Wait(1100, generation)) return;
        if (rush.Strikes >= Rush.Strikes) EndRush("Drei Fehler!");
        else NextRushPuzzle();
    }

    private async void RushSolved()
    {
        if (_rush is not { Over: false } rush) return;
        int generation = _generation;
        rush.Solved++;
        Board.Interactive = null;
        Sounds.Play(Sfx.Correct);
        SetStatus("Richtig!", "", true);
        UpdateRushBar();
        if (!await Wait(350, generation)) return;
        NextRushPuzzle();
    }

    private void EndRush(string reason)
    {
        if (_rush is not { Over: false } rush) return;
        rush.Over = true;
        rush.Timer?.Stop();
        _generation++;
        Board.Interactive = null;
        bool record = Progress.Best(_progress.RushBest, rush.Mode, rush.Solved);
        SaveProgress();
        Sounds.Play(record ? Sfx.Solved : Sfx.Correct);
        SetStatus($"{reason} {rush.Solved} gelöst",
            record ? "Neuer Rekord!" : $"Dein Rekord ({rush.ModeName}): {_progress.RushBest.GetValueOrDefault(rush.Mode)}", record);
        UpdateRushBar();
        UpdateButtons();
        CheckAchievements();
    }

    private void StopRush()
    {
        _rush?.Timer?.Stop();
        _rush = null;
    }

    #endregion

    #region Exercises: coordinates and blind quiz

    private enum ExerciseKind { Coordinates, Blind, Notation, Guess }

    private ExerciseKind _exercise;
    private DispatcherTimer? _exerciseTimer;

    // Coordinates
    private int _coordSeconds;
    private DateTime _coordEnd;
    private bool _coordRunning;
    private int _coordScore;
    private int _coordTarget = -1;

    // Blind quiz
    private Position _blindPosition = Position.Start;
    private List<BlindQuestion> _blindQuestions = [];
    private int _blindIndex;
    private int _blindCorrect;
    private int _blindPhase; // 0 = look, 1 = questions, 2 = done
    private DateTime _blindLookEnd;
    private bool _blindWaiting;

    private void OnPracticeOption(object sender, RoutedEventArgs e)
    {
        if (BlindRecordText != null) RefreshPractice(); // not during start-up
    }

    private void EnterExercise(ExerciseKind kind)
    {
        StopExerciseTimer();
        _generation++;
        _session = null;
        _exercise = kind;
        ShowPanel(ExercisePanel);
        Board.Interactive = null;
        Board.Arrow = null;
        Board.HintSquare = null;
        Board.WrongSquare = null;
        Board.GoodSquare = null;
        Board.LastMove = null;
        PieceAnswers.Visibility = Visibility.Collapsed;
        _notation = null;
        _guess = null;
        ExerciseInput.Visibility = Visibility.Collapsed;
        ExerciseMoves.Text = "";
        ExerciseMainButton.IsEnabled = true;
        ExerciseLeftText.Foreground = (Brush)FindResource("Fg");
        ExerciseCard.Background = (Brush)FindResource("CardBg");
    }

    private void StopExerciseTimer()
    {
        _exerciseTimer?.Stop();
        _exerciseTimer = null;
        _coordRunning = false;
    }

    private void StartExerciseTimer(EventHandler tick)
    {
        StopExerciseTimer();
        _exerciseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _exerciseTimer.Tick += tick;
        _exerciseTimer.Start();
    }

    private void OnExerciseMain(object sender, RoutedEventArgs e)
    {
        if (_exercise == ExerciseKind.Coordinates) BeginCoordinates();
        else if (_exercise == ExerciseKind.Notation) OnStartNotation(sender, e);
        else if (_exercise == ExerciseKind.Guess) OnGuessButton();
        else if (_blindPhase == 0) StartBlindQuestions();
        else OnStartBlind(sender, e);
    }

    private void OnBoardSquare(int square)
    {
        if (ExercisePanel.Visibility != Visibility.Visible) return;
        if (_exercise == ExerciseKind.Coordinates) CoordinateClick(square);
        else if (_exercise == ExerciseKind.Notation) NotationClicked(square);
        else if (_exercise == ExerciseKind.Blind) BlindSquare(square);
    }

    // --- Coordinates ---

    private void OnStartCoordinates(object sender, RoutedEventArgs e)
    {
        EnterExercise(ExerciseKind.Coordinates);
        _coordSeconds = Coord10.IsChecked == true ? 10 : Coord20.IsChecked == true ? 20 : 15;
        bool black = CoordBlackBox.IsChecked == true;
        Board.Flipped = black;
        Board.ShowCoordinates = false;
        Board.HidePieces = true;
        Board.PickSquares = true;
        Board.Show(Position.Start);
        BoardCaption.Text = black ? "Schwarz unten" : "Weiß unten";
        ExerciseTitle.Text = "Koordinaten";
        ExerciseSubtitle.Text = $"{_coordSeconds} Sekunden · Klick auf das genannte Feld. Ein Fehlklick kostet eine Sekunde.";
        ExerciseLeftLabel.Text = "Zeit";
        ExerciseRightLabel.Text = "Treffer";
        ExerciseLeftText.Text = $"{_coordSeconds},0";
        ExerciseRightText.Text = "0";
        ExerciseQuestion.FontSize = 30;
        ExerciseQuestion.Text = "Bereit?";
        ExerciseDetail.Text = _progress.CoordinatesBest.TryGetValue(_coordSeconds.ToString(), out int best) ? $"Rekord: {best} Treffer" : "Noch kein Rekord";
        ExerciseMainButton.Content = "Los!";
        ExerciseMainButton.Visibility = Visibility.Visible;
    }

    private void BeginCoordinates()
    {
        _coordScore = 0;
        _coordRunning = true;
        _coordEnd = DateTime.UtcNow.AddSeconds(_coordSeconds);
        ExerciseMainButton.Visibility = Visibility.Collapsed;
        ExerciseCard.Background = (Brush)FindResource("CardBg");
        ExerciseRightText.Text = "0";
        ExerciseDetail.Text = "";
        ExerciseQuestion.FontSize = 64;
        NextCoordinate();
        StartExerciseTimer((_, _) =>
        {
            var left = _coordEnd - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                EndCoordinates();
                return;
            }
            ExerciseLeftText.Text = left.TotalSeconds.ToString("0.0", German);
            ExerciseLeftText.Foreground = left.TotalSeconds < 4 ? (Brush)FindResource("Bad") : (Brush)FindResource("Fg");
        });
    }

    private void NextCoordinate()
    {
        int next;
        do next = _random.Next(64); while (next == _coordTarget);
        _coordTarget = next;
        ExerciseQuestion.Text = Square.Name(next);
    }

    private async void CoordinateClick(int square)
    {
        if (!_coordRunning) return;
        if (square == _coordTarget)
        {
            _coordScore++;
            ExerciseRightText.Text = _coordScore.ToString();
            Board.WrongSquare = null;
            Board.GoodSquare = square;
            Sounds.Play(Sfx.Move);
            NextCoordinate();
        }
        else
        {
            _coordEnd -= TimeSpan.FromSeconds(1);
            Board.GoodSquare = null;
            Board.WrongSquare = square;
            Sounds.Play(Sfx.Wrong);
        }
        await Task.Delay(220);
        if (Board.GoodSquare == square) Board.GoodSquare = null;
        if (Board.WrongSquare == square) Board.WrongSquare = null;
    }

    private void EndCoordinates()
    {
        StopExerciseTimer();
        ExerciseLeftText.Text = "0,0";
        ExerciseLeftText.Foreground = (Brush)FindResource("Fg");
        bool record = Progress.Best(_progress.CoordinatesBest, _coordSeconds.ToString(), _coordScore);
        SaveProgress();
        Sounds.Play(record ? Sfx.Solved : Sfx.Correct);
        ExerciseQuestion.FontSize = 30;
        ExerciseQuestion.Text = $"{_coordScore} Treffer";
        ExerciseDetail.Text = record ? "Neuer Rekord!" : $"Rekord: {_progress.CoordinatesBest.GetValueOrDefault(_coordSeconds.ToString())} Treffer";
        ExerciseCard.Background = record ? new SolidColorBrush(Color.FromRgb(0x3E, 0x55, 0x2A)) : (Brush)FindResource("CardBg");
        ExerciseMainButton.Content = "Nochmal";
        ExerciseMainButton.Visibility = Visibility.Visible;
        Board.GoodSquare = null;
        Board.WrongSquare = null;
        CheckAchievements();
    }

    // --- Blind quiz ---

    private void OnStartBlind(object sender, RoutedEventArgs e)
    {
        EnterExercise(ExerciseKind.Blind);
        int lookSeconds = Blind5.IsChecked == true ? 5 : Blind20.IsChecked == true ? 20 : 10;
        _blindPosition = BlindPosition();
        _blindPhase = 0;
        _blindIndex = 0;
        _blindCorrect = 0;
        _blindWaiting = false;
        Board.HidePieces = false;
        Board.PickSquares = true;
        Board.ShowCoordinates = true;
        Board.Flipped = _blindPosition.SideToMove == PieceColor.Black;
        Board.Show(_blindPosition);
        BoardCaption.Text = $"{Notation.ColorName(_blindPosition.SideToMove)} ist am Zug";
        ExerciseTitle.Text = "Blind-Quiz";
        ExerciseSubtitle.Text = "Merk dir, wo die Figuren stehen. Danach werden sie unsichtbar.";
        ExerciseLeftLabel.Text = "Merkzeit";
        ExerciseRightLabel.Text = "Richtig";
        ExerciseRightText.Text = "0 / 5";
        ExerciseQuestion.FontSize = 26;
        ExerciseQuestion.Text = "Merk dir die Stellung!";
        ExerciseDetail.Text = "";
        ExerciseMainButton.Content = "Ich hab's – Fragen stellen";
        ExerciseMainButton.Visibility = Visibility.Visible;
        _blindLookEnd = DateTime.UtcNow.AddSeconds(lookSeconds);
        StartExerciseTimer((_, _) =>
        {
            var left = _blindLookEnd - DateTime.UtcNow;
            if (left <= TimeSpan.Zero) StartBlindQuestions();
            else ExerciseLeftText.Text = left.TotalSeconds.ToString("0.0", German);
        });
    }

    /// <summary>A real position to remember: a puzzle near the player's rating, or a trap position without the database.</summary>
    private Position BlindPosition()
    {
        if (_db != null)
        {
            int r = _progress.PuzzleRating;
            var puzzle = _db.Random(r - 300, r + 300, default, _recentSet);
            if (puzzle != null)
                return Position.FromFen(puzzle.Fen).Play(Move.ParseUci(puzzle.Moves[0]));
        }
        var trap = Traps.BuiltIn[_random.Next(Traps.BuiltIn.Count)].ToPuzzle();
        return Position.FromFen(trap.Fen);
    }

    private void StartBlindQuestions()
    {
        if (_blindPhase != 0) return;
        StopExerciseTimer();
        _blindPhase = 1;
        ExerciseLeftLabel.Text = "Frage";
        ExerciseMainButton.Visibility = Visibility.Collapsed;
        Board.HidePieces = true;
        _blindQuestions = BlindQuiz.Questions(_blindPosition, _random);
        AskBlind();
    }

    private void AskBlind()
    {
        Board.GoodSquare = null;
        Board.WrongSquare = null;
        Board.HintSquare = null;
        ExerciseCard.Background = (Brush)FindResource("CardBg");
        var question = _blindQuestions[_blindIndex];
        ExerciseLeftText.Text = $"{_blindIndex + 1} / {_blindQuestions.Count}";
        ExerciseDetail.Text = "";
        if (question.AsksForSquare)
        {
            ExerciseQuestion.Text = $"Wo steht {PieceName(question.Piece!.Value, definite: true)}?";
            ExerciseDetail.Text = "Klick auf das Feld.";
            PieceAnswers.Visibility = Visibility.Collapsed;
        }
        else
        {
            ExerciseQuestion.Text = $"Was steht auf {Square.Name(question.Square!.Value)}?";
            Board.HintSquare = question.Square;
            BuildPieceAnswers();
            PieceAnswers.Visibility = Visibility.Visible;
        }
    }

    private void BlindSquare(int square)
    {
        if (_blindPhase != 1 || _blindWaiting) return;
        var question = _blindQuestions[_blindIndex];
        if (!question.AsksForSquare) return;
        int right = BlindQuiz.Find(_blindPosition, question.Piece!.Value);
        AnswerBlind(square == right, right, square == right ? null : square,
            $"{Capitalize(PieceName(question.Piece.Value, definite: true))} steht auf {Square.Name(right)}.");
    }

    private void OnPieceAnswer(Piece answer)
    {
        if (_blindPhase != 1 || _blindWaiting) return;
        var question = _blindQuestions[_blindIndex];
        if (question.AsksForSquare) return;
        int square = question.Square!.Value;
        var actual = _blindPosition[square];
        string truth = actual.IsNone ? $"{Square.Name(square)} ist leer." : $"Auf {Square.Name(square)} steht {PieceName(actual, definite: false)}.";
        AnswerBlind(actual == answer, square, null, truth);
    }

    private async void AnswerBlind(bool correct, int rightSquare, int? wrongSquare, string truth)
    {
        _blindWaiting = true;
        int generation = _generation;
        if (correct) _blindCorrect++;
        ExerciseRightText.Text = $"{_blindCorrect} / {_blindQuestions.Count}";
        Board.HintSquare = null;
        Board.GoodSquare = rightSquare;
        Board.WrongSquare = wrongSquare;
        ExerciseCard.Background = new SolidColorBrush(correct ? Color.FromRgb(0x3E, 0x55, 0x2A) : Color.FromRgb(0x5E, 0x33, 0x2E));
        ExerciseDetail.Text = (correct ? "Richtig! " : "Falsch. ") + truth;
        Sounds.Play(correct ? Sfx.Correct : Sfx.Wrong);
        bool goOn = await Wait(correct ? 900 : 1800, generation);
        _blindWaiting = false;
        if (!goOn) return;
        _blindIndex++;
        if (_blindIndex < _blindQuestions.Count) AskBlind();
        else EndBlind();
    }

    private void EndBlind()
    {
        _blindPhase = 2;
        PieceAnswers.Visibility = Visibility.Collapsed;
        Board.HidePieces = false;
        Board.GoodSquare = null;
        Board.WrongSquare = null;
        _progress.BlindRounds++;
        bool perfect = _blindCorrect == _blindQuestions.Count;
        if (perfect) _progress.BlindPerfect++;
        SaveProgress();
        Sounds.Play(perfect ? Sfx.Solved : Sfx.Correct);
        ExerciseQuestion.Text = $"{_blindCorrect} von {_blindQuestions.Count} richtig";
        ExerciseDetail.Text = perfect ? "Fehlerfrei – stark!" : "Hier ist die Stellung noch einmal.";
        ExerciseCard.Background = perfect ? new SolidColorBrush(Color.FromRgb(0x3E, 0x55, 0x2A)) : (Brush)FindResource("CardBg");
        ExerciseMainButton.Content = "Neue Stellung";
        ExerciseMainButton.Visibility = Visibility.Visible;
        CheckAchievements();
    }

    private void BuildPieceAnswers()
    {
        if (PieceAnswers.Children.Count > 0) return;
        var types = new[] { PieceType.King, PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight, PieceType.Pawn };
        foreach (var color in new[] { PieceColor.White, PieceColor.Black })
        {
            foreach (var type in types)
            {
                var piece = new Piece(type, color);
                var button = new Button
                {
                    Content = Glyph(piece), FontSize = 24, Padding = new Thickness(0, 0, 0, 2), Margin = new Thickness(2),
                    FontFamily = new FontFamily("Segoe UI Symbol"), ToolTip = Capitalize(PieceName(piece, definite: false))
                };
                button.Click += (_, _) => OnPieceAnswer(piece);
                PieceAnswers.Children.Add(button);
            }
            if (color == PieceColor.White)
            {
                var empty = new Button { Content = "leer", Margin = new Thickness(2), ToolTip = "Kein Stein" };
                empty.Click += (_, _) => OnPieceAnswer(default);
                PieceAnswers.Children.Add(empty);
            }
        }
    }

    private static string Glyph(Piece piece) => (piece.Color == PieceColor.White
        ? "♔♕♖♗♘♙"
        : "♚♛♜♝♞♟")[piece.Type switch
        {
            PieceType.King => 0, PieceType.Queen => 1, PieceType.Rook => 2, PieceType.Bishop => 3, PieceType.Knight => 4, _ => 5
        }].ToString();

    /// <summary>"der weiße König", "eine schwarze Dame" …</summary>
    private static string PieceName(Piece piece, bool definite)
    {
        bool female = piece.Type == PieceType.Queen;
        string color = piece.Color == PieceColor.White ? "weiß" : "schwarz";
        string noun = piece.Type switch
        {
            PieceType.King => "König", PieceType.Queen => "Dame", PieceType.Rook => "Turm",
            PieceType.Bishop => "Läufer", PieceType.Knight => "Springer", _ => "Bauer"
        };
        return definite
            ? $"{(female ? "die" : "der")} {color}e {noun}"
            : $"{(female ? "eine" : "ein")} {color}{(female ? "e" : "er")} {noun}";
    }

    private static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpper(text[0]) + text[1..];

    #endregion

    #region Daily puzzle

    private Puzzle? _dailyPuzzleShown;

    /// <summary>The daily puzzle is a real challenge: 350–600 above the player's tactics rating.</summary>
    private const int DailyMin = 350, DailyMax = 600;

    /// <summary>Today's puzzle: picked once a day well above the player's rating and kept until tomorrow.</summary>
    private Puzzle? TodaysPuzzle()
    {
        string today = Progress.Day(DateTime.Now);
        int r = _progress.PuzzleRating;
        // Keep today's pick, unless it was chosen by the old, easier rule and not solved yet.
        if (_progress.DailyDate == today && _progress.DailyPuzzle is { } kept
            && (kept.Rating >= r + DailyMin - 100 || _progress.DailySolvedToday(DateTime.Now))) return kept;
        Puzzle? puzzle = null;
        if (_db != null)
            puzzle = _db.Random(r + DailyMin, r + DailyMax, default, _recentSet)
                     ?? _db.Random(r + 200, r + 900, default, _recentSet)
                     ?? _db.Random(r - 400, r + 400, default, _recentSet);
        if (puzzle == null) return null;
        _progress.DailyDate = today;
        _progress.DailyPuzzle = puzzle;
        SaveProgress();
        return puzzle;
    }

    private void RefreshDaily()
    {
        var today = DateTime.Now;
        int streak = _progress.DailyStreak(today);
        bool solved = _progress.DailySolvedToday(today);
        DailyTitle.Text = streak > 0 ? $"Tägliches Rätsel · 🔥 {streak} {(streak == 1 ? "Tag" : "Tage")}" : "Tägliches Rätsel";
        DailyText.Text = solved ? "Heute schon gelöst – morgen gibt es ein neues."
            : _db == null ? "Braucht die Rätsel-Datenbank."
            : streak > 0 ? "Löse es heute, damit deine Serie weiterläuft."
            : "Jeden Tag ein schweres Rätsel – starte eine Serie!";
        DailyButton.Content = solved ? "Nochmal" : "Lösen";
        DailyButton.IsEnabled = _db != null;
    }

    private void OnDaily(object sender, RoutedEventArgs e)
    {
        var puzzle = TodaysPuzzle();
        if (puzzle == null) return;
        bool solved = _progress.DailySolvedToday(DateTime.Now);
        _dailyPuzzleShown = puzzle;
        StartPuzzle(puzzle, null, "Fertig", practiceOnly: solved);
    }

    /// <summary>Called when a puzzle ends: counts today's daily for the streak.</summary>
    private string DailyDone(PuzzleSession session)
    {
        if (_dailyPuzzleShown == null || session.Puzzle.Id != _dailyPuzzleShown.Id || _practiceOnly) return "";
        if (session.Help == HelpLevel.Solution) return "\nMit gezeigter Lösung zählt das Tagesrätsel nicht für die Serie.";
        _progress.SolveDaily(DateTime.Now);
        SaveProgress();
        int streak = _progress.DailyStreak(DateTime.Now);
        return $"\n🔥 Serie: {streak} {(streak == 1 ? "Tag" : "Tage")}";
    }

    #endregion

    #region Achievements

    private readonly Queue<Achievement> _toasts = new();
    private bool _toastShowing;

    private void CheckAchievements()
    {
        var context = new AchievementContext(Traps.BuiltIn.Count, Traps.BuiltIn.Count(t => _progress.SolvedTraps.Contains(t.Id)),
            Core.Play.Endgames.All.Count, DateTime.Now);
        var fresh = Achievements.Check(_progress, context);
        if (fresh.Count == 0) return;
        SaveProgress();
        foreach (var achievement in fresh) _toasts.Enqueue(achievement);
        if (!_toastShowing) ShowToasts();
    }

    private async void ShowToasts()
    {
        _toastShowing = true;
        while (_toasts.TryDequeue(out var achievement))
        {
            ToastTitle.Text = "🏆 Erfolg: " + achievement.Name;
            ToastText.Text = achievement.Description;
            Toast.Visibility = Visibility.Visible;
            await Task.Delay(3500);
        }
        Toast.Visibility = Visibility.Collapsed;
        _toastShowing = false;
    }

    #endregion
}
