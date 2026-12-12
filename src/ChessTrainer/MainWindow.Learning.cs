using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

public sealed record MasterRow(MasterGame Game, string Title, string Detail, string Best);

/// <summary>Learning the names of the squares, and guessing the moves of famous games.</summary>
public partial class MainWindow
{
    private static readonly Brush GoodCard = new SolidColorBrush(Color.FromRgb(0x3E, 0x55, 0x2A));
    private static readonly Brush BadCard = new SolidColorBrush(Color.FromRgb(0x5E, 0x33, 0x2E));

    #region Notation

    private NotationRound? _notation;
    private bool _notationTyping;
    private bool _notationWaiting;

    private string NotationMode => NotationClick.IsChecked == true ? "klicken" : NotationType.IsChecked == true ? "eingeben" : "gemischt";

    private void RefreshNotation()
    {
        SpeakBox.IsChecked = _progress.SpeakSquares;
        NotationRecordText.Text = _progress.NotationBest.TryGetValue(NotationMode, out int best)
            ? $"Rekord: {best} von {NotationRound.Squares}" : "Noch kein Rekord";
    }

    private void OnSpeakToggled(object sender, RoutedEventArgs e)
    {
        _progress.SpeakSquares = SpeakBox.IsChecked == true;
        SaveProgress();
    }

    private void Speak(string square)
    {
        if (_progress.SpeakSquares) Speech.SaySquare(square);
    }

    private void OnStartNotation(object sender, RoutedEventArgs e)
    {
        EnterExercise(ExerciseKind.Notation);
        _notation = new NotationRound(Random.Shared);
        _notationWaiting = false;
        Board.Flipped = NotationBlackBox.IsChecked == true;
        Board.ShowCoordinates = NotationLabelsBox.IsChecked == true;
        Board.HidePieces = true;
        Board.PickSquares = true;
        Board.Show(Position.Start);
        BoardCaption.Text = Board.Flipped ? "Schwarz unten" : "Weiß unten";
        ExerciseTitle.Text = "Notation lernen";
        ExerciseSubtitle.Text = "Erst der Buchstabe (Spalte), dann die Zahl (Reihe). Ohne Zeitdruck; falsche Felder kommen noch einmal.";
        ExerciseLeftLabel.Text = "Feld";
        ExerciseRightLabel.Text = "Richtig";
        ExerciseMainButton.Visibility = Visibility.Collapsed;
        AskNotation();
    }

    private void AskNotation()
    {
        if (_notation is not { Finished: false } round) return;
        _notationTyping = NotationMode == "eingeben" || NotationMode == "gemischt" && Random.Shared.Next(2) == 0;
        Board.GoodSquare = null;
        Board.WrongSquare = null;
        ExerciseCard.Background = (Brush)FindResource("CardBg");
        ExerciseLeftText.Text = $"{Math.Min(round.Asked + 1, round.Total)} / {round.Total}";
        ExerciseRightText.Text = round.Right.ToString();
        string name = Square.Name(round.Current);
        ExerciseInput.Text = "";
        if (_notationTyping)
        {
            Board.HintSquare = round.Current;
            ExerciseQuestion.FontSize = 26;
            ExerciseQuestion.Text = "Wie heißt das Feld?";
            ExerciseDetail.Text = "Tipp es ein, zum Beispiel e4.";
            ExerciseInput.Visibility = Visibility.Visible;
            ExerciseInput.UpdateLayout();
            ExerciseInput.Focus();
        }
        else
        {
            Board.HintSquare = null;
            ExerciseInput.Visibility = Visibility.Collapsed;
            ExerciseQuestion.FontSize = 64;
            ExerciseQuestion.Text = name;
            ExerciseDetail.Text = "Klick auf das Feld.";
            Speak(name);
        }
    }

    private void OnExerciseInput(object sender, TextChangedEventArgs e)
    {
        string text = ExerciseInput.Text.Trim().ToLowerInvariant();
        if (!_notationTyping || _notationWaiting || _notation == null || text.Length < 2) return;
        if (text.Length == 2 && text[0] is >= 'a' and <= 'h' && text[1] is >= '1' and <= '8') AnswerNotation(Square.Parse(text));
        else
        {
            ExerciseInput.Text = "";
            ExerciseDetail.Text = "Ein Buchstabe von a bis h und eine Zahl von 1 bis 8, zum Beispiel e4.";
        }
    }

    private void NotationClicked(int square)
    {
        if (_notationTyping) ExerciseInput.Focus();
        else if (!_notationWaiting) AnswerNotation(square);
    }

    private async void AnswerNotation(int square)
    {
        if (_notation is not { Finished: false } round) return;
        int generation = _generation, asked = round.Current;
        _notationWaiting = true;
        bool right = round.Answer(square);
        Board.HintSquare = null;
        Board.GoodSquare = asked;
        Board.WrongSquare = right ? null : square;
        ExerciseRightText.Text = round.Right.ToString();
        ExerciseCard.Background = right ? GoodCard : BadCard;
        ExerciseDetail.Text = right ? "Richtig!" : $"Das war {Square.Name(square)}. Richtig ist {Square.Name(asked)}.";
        if (_notationTyping) Speak(Square.Name(asked)); // heard after answering, or it would give the answer away
        Sounds.Play(right ? Sfx.Move : Sfx.Wrong);
        bool goOn = await Wait(right ? 450 : 1800, generation);
        if (!goOn) return;
        _notationWaiting = false;
        if (round.Finished) EndNotation(round);
        else AskNotation();
    }

    private void EndNotation(NotationRound round)
    {
        bool record = Progress.Best(_progress.NotationBest, NotationMode, round.Right);
        SaveProgress();
        Sounds.Play(record ? Sfx.Solved : Sfx.Correct);
        Board.GoodSquare = null;
        Board.WrongSquare = null;
        ExerciseInput.Visibility = Visibility.Collapsed;
        ExerciseQuestion.FontSize = 30;
        ExerciseQuestion.Text = $"{round.Right} von {round.Total} auf Anhieb";
        ExerciseDetail.Text = round.Right == round.Total
            ? Board.ShowCoordinates ? "Alle richtig! Probier es jetzt ohne die Beschriftung am Rand." : "Alle richtig, stark!"
            : record ? "Neuer Rekord!" : $"Rekord: {_progress.NotationBest.GetValueOrDefault(NotationMode)} von {round.Total}";
        ExerciseCard.Background = record ? GoodCard : (Brush)FindResource("CardBg");
        ExerciseMainButton.Content = "Nochmal";
        ExerciseMainButton.Visibility = Visibility.Visible;
    }

    #endregion

    #region Master games

    private GuessSession? _guess;

    private void RefreshMasters()
    {
        string? selected = (MasterList.SelectedItem as MasterRow)?.Game.Id;
        var rows = MasterGames.All.Select(g => new MasterRow(g, g.Title,
            $"{g.White} – {g.Black}, {g.Event} · du spielst {Notation.ColorName(g.Side)} · {g.Guesses} Züge",
            _progress.MasterBest.TryGetValue(g.Id, out int best) ? $"{best} %" : "")).ToList();
        MasterList.ItemsSource = rows;
        MasterList.SelectedItem = rows.FirstOrDefault(r => r.Game.Id == selected) ?? rows.FirstOrDefault();
    }

    private void OnStartMaster(object sender, RoutedEventArgs e)
    {
        if (MasterList.SelectedItem is MasterRow row) StartGuess(row.Game);
    }

    private void StartGuess(MasterGame game)
    {
        EnterExercise(ExerciseKind.Guess);
        _guess = new GuessSession(game);
        Board.PickSquares = false;
        Board.HidePieces = false;
        Board.ShowCoordinates = _progress.ShowCoordinates;
        Board.Flipped = game.Side == PieceColor.Black;
        Board.Show(_guess.Position);
        Board.LastMove = _guess.LastMove;
        BoardCaption.Text = $"{game.White} – {game.Black}, {game.Event}";
        ExerciseTitle.Text = game.Title;
        ExerciseSubtitle.Text = game.Description;
        ExerciseLeftLabel.Text = "Punkte";
        ExerciseRightLabel.Text = "Auf Anhieb";
        ExerciseMainButton.Content = "Zug zeigen";
        ExerciseMainButton.Visibility = Visibility.Visible;
        AskGuess();
    }

    private void ShowGuessScore(GuessSession guess)
    {
        ExerciseLeftText.Text = $"{guess.Points} / {guess.MaxPoints}";
        ExerciseRightText.Text = guess.FirstTry.ToString();
        ExerciseMoves.Text = Notation.MoveList(Position.Start, guess.PlayedSan);
        ExerciseScroll.ScrollToEnd();
    }

    private void AskGuess()
    {
        if (_guess is not { PlayersTurn: true } guess) return;
        ShowGuessScore(guess);
        Board.Interactive = guess.Game.Side;
        ExerciseMainButton.IsEnabled = true;
        ExerciseCard.Background = (Brush)FindResource("CardBg");
        ExerciseQuestion.FontSize = 22;
        ExerciseQuestion.Text = $"Zug {guess.Ply / 2 + 1}: Was spielt {(guess.Game.Side == PieceColor.White ? guess.Game.White : guess.Game.Black)}?";
        ExerciseDetail.Text = "3 Punkte beim ersten Versuch, 1 Punkt beim zweiten.";
    }

    private async void GuessMove(Move move)
    {
        if (_guess is not { PlayersTurn: true } guess || !guess.Position.IsLegal(move)) return;
        string played = San.ToSan(guess.Position, guess.Expected);
        if (guess.Guess(move))
        {
            ExerciseCard.Background = GoodCard;
            ExerciseQuestion.Text = $"Richtig: {Notation.German(played)}";
            ExerciseDetail.Text = "";
            await PlayGuessAsync(guess);
            return;
        }
        Sounds.Play(Sfx.Wrong);
        Board.WrongSquare = move.To;
        ExerciseCard.Background = BadCard;
        if (guess.Wrong >= GuessSession.Tries)
        {
            await RevealGuessAsync(guess);
            return;
        }
        ExerciseQuestion.Text = "Nicht der Zug des Meisters";
        ExerciseDetail.Text = $"Noch ein Versuch. Tipp: Es zieht {PieceName(guess.Position[guess.Expected.From], definite: true)} auf {Square.Name(guess.Expected.From)}.";
        int generation = _generation, ply = guess.Ply;
        if (await Wait(900, generation) && guess.Ply == ply) Board.WrongSquare = null;
    }

    private async Task RevealGuessAsync(GuessSession guess)
    {
        int generation = _generation;
        Board.Interactive = null;
        ExerciseMainButton.IsEnabled = false;
        ExerciseQuestion.Text = $"Gespielt wurde {Notation.German(San.ToSan(guess.Position, guess.Expected))}";
        ExerciseDetail.Text = "";
        Board.Arrow = guess.Expected;
        if (await Wait(1400, generation)) await PlayGuessAsync(guess);
    }

    /// <summary>Plays the master's move and the answer to it.</summary>
    private async Task PlayGuessAsync(GuessSession guess)
    {
        int generation = _generation;
        Board.Interactive = null;
        ExerciseMainButton.IsEnabled = false;
        ShowGuessed(guess);
        if (!guess.Finished)
        {
            if (!await Wait(900, generation)) return;
            ShowGuessed(guess);
        }
        if (!guess.Finished)
        {
            AskGuess();
            return;
        }
        if (!await Wait(600, generation)) return;
        bool record = Progress.Best(_progress.MasterBest, guess.Game.Id, guess.Percent);
        SaveProgress();
        Sounds.Play(Sfx.Solved);
        ExerciseCard.Background = record ? GoodCard : (Brush)FindResource("CardBg");
        ExerciseQuestion.Text = $"{guess.Percent} % der Punkte";
        ExerciseDetail.Text = $"{guess.FirstTry} von {guess.Game.Guesses} Zügen auf Anhieb gefunden." + (record ? " Neuer Rekord!" : "");
        ExerciseMainButton.Content = "Nochmal";
        ExerciseMainButton.IsEnabled = true;
    }

    private void ShowGuessed(GuessSession guess)
    {
        var before = guess.Position;
        var move = guess.Advance();
        Board.Arrow = null;
        Board.WrongSquare = null;
        Board.Show(guess.Position, move);
        Board.LastMove = move;
        Sounds.PlayMove(before, move, guess.Position);
        ShowGuessScore(guess);
    }

    private async void OnGuessButton()
    {
        if (_guess is not { } guess) return;
        if (guess.Finished) StartGuess(guess.Game);
        else if (guess.PlayersTurn) await RevealGuessAsync(guess);
    }

    #endregion
}
