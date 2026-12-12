using System.IO;
using System.Net.Http;
using System.Threading.Channels;
using System.Windows;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Play;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

public sealed record LevelRow(EngineLevel Level, string Name, string Score);
public sealed record EndgameRow(Endgame Endgame, string Name, string Done, string Best);

/// <summary>Stockfish: download, games against the computer, endgames, and "why was my move wrong?".</summary>
public partial class MainWindow
{
    private UciEngine? _engine;
    private Task<UciEngine?>? _engineStart;
    private bool _engineDownloading;
    private readonly Random _random = new();

    private static string EnginePath => StockfishInstaller.ExePath(App.EngineDir);
    private static bool EngineInstalled => File.Exists(EnginePath);

    #region Engine

    private Task<UciEngine?> EngineAsync()
    {
        if (_engine != null) return Task.FromResult<UciEngine?>(_engine);
        if (!EngineInstalled) return Task.FromResult<UciEngine?>(null);
        return _engineStart ??= StartEngineAsync();
    }

    private async Task<UciEngine?> StartEngineAsync()
    {
        try
        {
            _engine = await UciEngine.StartAsync(EnginePath);
            return _engine;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception
                                       or OperationCanceledException or ChannelClosedException)
        {
            _engineStart = null;
            MessageBox.Show("Stockfish lässt sich nicht starten: " + ex.Message, "Schachtrainer");
            return null;
        }
    }

    /// <summary>Asks the engine; on a crash the engine is restarted next time and null comes back.</summary>
    private async Task<EngineResult?> SearchAsync(Position position, int? movetimeMs = null, int? depth = null, int multiPv = 1, int? limitElo = null)
    {
        var engine = await EngineAsync();
        if (engine == null) return null;
        try
        {
            return await engine.SearchAsync(position, movetimeMs, depth, multiPv, limitElo);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ChannelClosedException)
        {
            await DisposeEngineAsync();
            MessageBox.Show("Stockfish ist abgestürzt und wird beim nächsten Zug neu gestartet.", "Schachtrainer");
            return null;
        }
    }

    private async Task DisposeEngineAsync()
    {
        var engine = _engine;
        _engine = null;
        _engineStart = null;
        if (engine != null) await engine.DisposeAsync();
    }

    private async void OnDownloadEngine(object sender, RoutedEventArgs e)
    {
        if (_engineDownloading) return;
        _engineDownloading = true;
        EngineDownloadButton.IsEnabled = false;
        EngineProgress.Value = 0;
        EngineProgress.Visibility = Visibility.Visible;
        EngineText.Text = "Stockfish wird heruntergeladen …";
        var progress = new Progress<double>(f =>
        {
            EngineProgress.Value = f;
            EngineText.Text = $"Stockfish wird heruntergeladen … {f:P0}";
        });
        try
        {
            await Task.Run(() => StockfishInstaller.InstallAsync(App.EngineDir, progress));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or InvalidDataException
                                       or TaskCanceledException or UnauthorizedAccessException)
        {
            MessageBox.Show("Der Download hat nicht geklappt: " + ex.Message, "Schachtrainer");
        }
        finally
        {
            _engineDownloading = false;
            EngineProgress.Visibility = Visibility.Collapsed;
            EngineDownloadButton.IsEnabled = true;
            RefreshPlay();
        }
    }

    private void RefreshPlay()
    {
        bool ready = EngineInstalled;
        if (!_engineDownloading)
            EngineText.Text = ready
                ? "Stockfish ist bereit. Wähle deinen Gegner – die unteren Stufen machen absichtlich Fehler."
                : "Zum Spielen, für Endspiele und für „Warum war mein Zug falsch?“ braucht der Trainer die Schach-Engine " +
                  "Stockfish (frei, GPLv3). Sie wird einmalig von GitHub geladen (ca. 80 MB) und läuft danach offline.";
        EngineDownloadButton.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        PlayControls.IsEnabled = ready;
        LevelList.IsEnabled = ready;
        EndgameList.IsEnabled = ready;

        int level = (LevelList.SelectedItem as LevelRow)?.Level.Number ?? 3;
        var levels = EngineLevel.All.Select(l =>
        {
            int won = _progress.GamesWon.GetValueOrDefault(l.Number), drawn = _progress.GamesDrawn.GetValueOrDefault(l.Number);
            string score = won + drawn == 0 ? "" : won > 0 ? $"{won}× gewonnen" : $"{drawn}× remis";
            return new LevelRow(l, $"Stufe {l.Number} · {l.Name} (≈ {l.ApproxElo})", score);
        }).ToList();
        LevelList.ItemsSource = levels;
        LevelList.SelectedItem = levels.First(r => r.Level.Number == level);

        string? endgame = (EndgameList.SelectedItem as EndgameRow)?.Endgame.Id;
        var endgames = Endgames.All.Select(g =>
        {
            bool solved = _progress.EndgamesSolved.TryGetValue(g.Id, out int best);
            return new EndgameRow(g, g.Name, solved ? "✓" : "", solved ? $"bestes: {best} Züge" : $"Ziel: {g.Par} Züge");
        }).ToList();
        EndgameList.ItemsSource = endgames;
        EndgameList.SelectedItem = endgames.FirstOrDefault(r => r.Endgame.Id == endgame) ?? endgames[0];
    }

    #endregion

    #region Games and endgames

    private sealed class GameState
    {
        public required EngineLevel Level { get; init; }
        public Endgame? Endgame { get; init; }
        public required PieceColor Player { get; init; }
        public required Position Start { get; init; }
        public List<Position> History { get; } = [];
        public List<string> Sans { get; } = [];
        /// <summary>Takebacks or hints: the game no longer counts for the statistics.</summary>
        public bool Helped { get; set; }
        public bool Over { get; set; }
        /// <summary>The analysed game it goes on from, and after how many half-moves; such a game does not count.</summary>
        public (Core.Games.PlayedGame Game, int At)? From { get; init; }
        /// <summary>Moves the player has made.</summary>
        public int PlayerMoves
        {
            get
            {
                int count = 0;
                for (int i = 0; i < History.Count - 1; i++)
                    if (History[i].SideToMove == Player) count++;
                return count;
            }
        }
    }

    private GameState? _game;

    private void OnStartGame(object sender, RoutedEventArgs e)
    {
        if (LevelList.SelectedItem is not LevelRow row) return;
        var color = PlayBlack.IsChecked == true ? PieceColor.Black
            : PlayRandom.IsChecked == true ? (_random.Next(2) == 0 ? PieceColor.White : PieceColor.Black)
            : PieceColor.White;
        StartGame(new GameState { Level = row.Level, Player = color, Start = Position.Start });
    }

    private void OnStartEndgame(object sender, RoutedEventArgs e)
    {
        if (EndgameList.SelectedItem is not EndgameRow row || !EngineInstalled) return;
        StartGame(new GameState
        {
            Level = EngineLevel.All[^1], Endgame = row.Endgame, Player = PieceColor.White, Start = Position.FromFen(row.Endgame.Fen)
        });
    }

    private void OnGameAgain(object sender, RoutedEventArgs e)
    {
        if (_game is not { } old) return;
        var color = old.Endgame == null && old.From == null && PlayRandom.IsChecked == true ? (_random.Next(2) == 0 ? PieceColor.White : PieceColor.Black) : old.Player;
        StartGame(new GameState { Level = old.Level, Endgame = old.Endgame, Player = color, Start = old.Start, From = old.From });
    }

    private async void StartGame(GameState game)
    {
        if (await EngineAsync() == null) return;
        _generation++;
        _session = null;
        _game = game;
        game.History.Add(game.Start);
        ShowPanel(GamePanel);
        Board.Arrow = null;
        Board.HintSquare = null;
        Board.WrongSquare = null;
        Board.LastMove = null;
        Board.Flipped = game.Player == PieceColor.Black;
        Board.Show(game.Start);
        BoardCaption.Text = $"Du spielst {Notation.ColorName(game.Player)}";
        GameTipText.Visibility = Visibility.Collapsed;
        if (game.Endgame is { } endgame)
        {
            GameTitle.Text = endgame.Name;
            GameSubtitle.Text = (endgame.Goal == EndgameGoal.Mate ? "Setz matt" : "Bring den Bauern durch")
                                + $" – Stockfish verteidigt in voller Stärke. Ziel: {endgame.Par} Züge.";
            GameTipText.Text = "Tipp: " + endgame.Tip;
            GameTipText.Visibility = Visibility.Visible;
        }
        else
        {
            GameTitle.Text = $"Partie gegen Stufe {game.Level.Number}";
            GameSubtitle.Text = $"{game.Level.Name}, etwa {game.Level.ApproxElo} Elo" +
                                (game.From != null ? ". Ab der Stellung aus deiner Partie; zählt nicht für die Statistik." : "");
        }
        UpdateGameView(null);
        if (game.Start.SideToMove != game.Player) await EngineTurnAsync(game);
        else PlayerTurn(game);
    }

    private void PlayerTurn(GameState game)
    {
        Board.Interactive = game.Player;
        SetGameStatus("Du bist am Zug", game.Helped && game.Endgame == null && game.From == null ? "Die Partie zählt nicht für die Statistik (Zug zurück oder Tipp)." : "", null);
        UpdateGameButtons();
    }

    private async void GameMove(Move move)
    {
        if (_game is not { Over: false } game) return;
        var before = game.History[^1];
        if (before.SideToMove != game.Player || !before.IsLegal(move)) return;
        Board.Arrow = null;
        AddMove(game, before, move);
        if (await CheckEndAsync(game, move)) return;
        await EngineTurnAsync(game);
    }

    private void AddMove(GameState game, Position before, Move move)
    {
        var after = before.Play(move);
        game.Sans.Add(San.ToSan(before, move));
        game.History.Add(after);
        Board.Show(after, move);
        Board.LastMove = move;
        Sounds.PlayMove(before, move, after);
        UpdateGameView(move);
    }

    private async Task EngineTurnAsync(GameState game)
    {
        int generation = _generation;
        Board.Interactive = null;
        SetGameStatus("Stockfish denkt …", "", null);
        UpdateGameButtons();
        var position = game.History[^1];
        var level = game.Level;
        var started = DateTime.UtcNow;
        var result = game.Endgame != null
            ? await SearchAsync(position, movetimeMs: 300)
            : await SearchAsync(position, movetimeMs: level.MovetimeMs, multiPv: level.MultiPv, limitElo: level.LimitElo);
        if (generation != _generation || _game != game) return;
        if (result == null)
        {
            PlayerTurn(game);
            return;
        }
        // A short pause, so a fast reply still feels like a move.
        var wait = TimeSpan.FromMilliseconds(400) - (DateTime.UtcNow - started);
        if (wait > TimeSpan.Zero && !await Wait((int)wait.TotalMilliseconds, generation)) return;
        string uci = game.Endgame != null ? result.BestMove : level.Choose(result, _random);
        Move move;
        try { move = Move.ParseUci(uci); }
        catch (FormatException) { move = position.LegalMoves()[0]; }
        if (!position.IsLegal(move)) move = position.LegalMoves()[0];
        AddMove(game, position, move);
        if (await CheckEndAsync(game, move)) return;
        PlayerTurn(game);
    }

    /// <summary>Ends the game when it is over (mate, draw, endgame goal); true when it ended.</summary>
    private async Task<bool> CheckEndAsync(GameState game, Move last)
    {
        var position = game.History[^1];
        var result = GameRules.Result(game.History);
        if (game.Endgame is { Goal: EndgameGoal.Promote } && last.Promotion != PieceType.None && position.SideToMove != game.Player)
        {
            // The pawn is through: it counts when the new queen stays (the engine finds no way to win it back).
            var check = await SearchAsync(position, movetimeMs: 400);
            bool kept = check?.Best is { } line && -line.Pawns >= 4;
            EndGame(game, kept ? game.Player : null, kept ? "Der Bauer ist durch!" : "Die neue Dame geht verloren – nochmal!");
            return true;
        }
        if (result == null) return false;
        EndGame(game, result.Winner, result.Text);
        return true;
    }

    private void EndGame(GameState game, PieceColor? winner, string text)
    {
        game.Over = true;
        Board.Interactive = null;
        bool won = winner == game.Player;
        bool lost = winner != null && !won;
        Sounds.Play(won ? Sfx.Solved : lost ? Sfx.Wrong : Sfx.Correct);
        string detail;
        if (game.Endgame is { } endgame)
        {
            int moves = game.PlayerMoves;
            if (won)
            {
                bool best = !_progress.EndgamesSolved.TryGetValue(endgame.Id, out int old) || moves < old;
                if (best) _progress.EndgamesSolved[endgame.Id] = moves;
                detail = $"Geschafft in {moves} Zügen (Ziel {endgame.Par})." + (best ? " Neue Bestleistung!" : $" Deine Bestleistung: {old}.");
            }
            else detail = "Das Ziel ist nicht erreicht. Versuch es nochmal!";
        }
        else if (game.From != null) detail = won ? "So geht's! Aus dieser Stellung hast du gewonnen." : lost ? "Probier es mit „Nochmal“ anders." : "Unentschieden.";
        else if (game.Helped) detail = "Mit Zug zurück oder Tipp – die Partie zählt nicht für die Statistik.";
        else
        {
            _progress.RecordGame(game.Level.Number, won ? 1 : lost ? 0 : 0.5);
            detail = won ? $"Du hast Stufe {game.Level.Number} geschlagen!" : lost ? "Stockfish hat gewonnen." : "Unentschieden.";
        }
        SaveProgress();
        SetGameStatus(text, detail, won ? true : lost ? false : null);
        UpdateGameButtons();
        CheckAchievements();
    }

    private void OnResign(object sender, RoutedEventArgs e)
    {
        if (_game is not { Over: false } game) return;
        _generation++;
        var opponent = game.Player == PieceColor.White ? PieceColor.Black : PieceColor.White;
        EndGame(game, game.Endgame != null ? null : opponent, game.Endgame != null ? "Aufgegeben" : "Du hast aufgegeben");
    }

    private void OnTakeback(object sender, RoutedEventArgs e)
    {
        if (_game is not { Over: false } game || game.History[^1].SideToMove != game.Player || game.History.Count < 3) return;
        game.History.RemoveRange(game.History.Count - 2, 2);
        game.Sans.RemoveRange(game.Sans.Count - 2, 2);
        game.Helped = true;
        Board.Arrow = null;
        Board.LastMove = null;
        Board.Show(game.History[^1]);
        UpdateGameView(null);
        PlayerTurn(game);
    }

    private async void OnGameHint(object sender, RoutedEventArgs e)
    {
        if (_game is not { Over: false } game || game.History[^1].SideToMove != game.Player) return;
        int generation = _generation;
        GameHintButton.IsEnabled = false;
        var position = game.History[^1];
        var result = await SearchAsync(position, movetimeMs: 800);
        if (generation != _generation || result?.Best is not { Pv.Count: > 0 } line) return;
        var move = Move.ParseUci(line.Pv[0]);
        if (game.Endgame == null) game.Helped = true;
        Board.Arrow = move;
        SetGameStatus("Du bist am Zug", $"Stockfish empfiehlt {Notation.German(San.ToSan(position, move))} ({EvalText(line, position.SideToMove, game.Player)}).", null);
        UpdateGameButtons();
    }

    private void UpdateGameView(Move? last)
    {
        if (_game is not { } game) return;
        GameMovesText.Text = Notation.MoveList(game.Start, game.Sans);
    }

    private void UpdateGameButtons()
    {
        bool turn = _game is { Over: false } game && game.History[^1].SideToMove == game.Player;
        TakebackButton.IsEnabled = turn && _game!.History.Count >= 3;
        GameHintButton.IsEnabled = turn;
        ResignButton.IsEnabled = _game is { Over: false };
        GameReturnButton.Visibility = _game?.From != null ? Visibility.Visible : Visibility.Collapsed;
        GameAgainButton.Visibility = _game is { Over: true } ? Visibility.Visible : Visibility.Collapsed;
        ResignButton.Visibility = _game is { Over: true } ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetGameStatus(string text, string detail, bool? good)
    {
        GameStatusText.Text = text;
        GameStatusDetail.Text = detail;
        GameStatusDetail.Visibility = detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        GameStatusCard.Background = good switch
        {
            true => new SolidColorBrush(Color.FromRgb(0x3E, 0x55, 0x2A)),
            false => new SolidColorBrush(Color.FromRgb(0x5E, 0x33, 0x2E)),
            null => (Brush)FindResource("CardBg")
        };
    }

    #endregion

    #region Why was my move wrong?

    // The last wrong move in a puzzle: the position before it and the move.
    private Position? _wrongBefore;
    private Move? _wrongMove;
    private bool _showingWhy;

    private async void OnWhy(object sender, RoutedEventArgs e)
    {
        if (_session is not { } session) return;
        if (_showingWhy)
        {
            LeaveWhy();
            return;
        }
        if (_wrongBefore is not { } before || _wrongMove is not { } wrong) return;
        int generation = _generation;
        WhyButton.IsEnabled = false;
        WhyButton.Content = "Stockfish rechnet …";
        var after = before.Play(wrong);
        EngineResult? result = after.LegalMoves().Count == 0 ? null : await SearchAsync(after, movetimeMs: 1500);
        WhyButton.IsEnabled = true;
        if (generation != _generation) return;
        _showingWhy = true;
        WhyButton.Content = "Zurück zum Rätsel";
        Board.Interactive = null;
        Board.HintSquare = null;
        Board.WrongSquare = null;
        Board.Show(after, null);
        Board.LastMove = wrong;
        string wrongSan = Notation.German(San.ToSan(before, wrong));
        if (result?.Best is not { Pv.Count: > 0 } line)
        {
            Board.Arrow = null;
            SetStatus($"Nach {wrongSan}", after.IsCheckmate ? "Das wäre sogar matt – aber das Rätsel wollte einen anderen Weg." : "Stockfish findet keine Antwort.", null);
            return;
        }
        var reply = Move.ParseUci(line.Pv[0]);
        Board.Arrow = reply;
        string pv = PvText(after, line.Pv, 6);
        string eval = EvalText(line, after.SideToMove, session.SolverColor);
        SetStatus($"Nach {wrongSan} spielt der Gegner {Notation.German(San.ToSan(after, reply))}",
            $"Stockfish: {pv}\nBewertung: {eval}", false);
        UpdateButtons();
    }

    private void LeaveWhy()
    {
        _showingWhy = false;
        WhyButton.Content = "Warum war mein Zug falsch?";
        if (_session is not { } session) return;
        Board.Arrow = null;
        Board.Show(session.Position);
        Board.LastMove = session.LastMove;
        if (!session.Finished && session.IsSolversTurn)
        {
            Board.Interactive = session.SolverColor;
            SetStatus($"{Notation.ColorName(session.SolverColor)} ist am Zug", "Finde den besten Zug.", null);
        }
        else SetStatus("Zurück im Rätsel", RatingSuffix().TrimStart(), null);
        UpdateButtons();
    }

    /// <summary>Engine line in German notation with move numbers.</summary>
    private static string PvText(Position start, IReadOnlyList<string> pv, int plies)
    {
        var sans = new List<string>();
        var position = start;
        foreach (string uci in pv.Take(plies))
        {
            Move move;
            try { move = Move.ParseUci(uci); }
            catch (FormatException) { break; }
            if (!position.IsLegal(move)) break;
            sans.Add(San.ToSan(position, move));
            position = position.Play(move);
        }
        return Notation.MoveList(start, sans);
    }

    /// <summary>"+1,5 für dich", "Matt in 3 für den Gegner" – from the player's side.</summary>
    private static string EvalText(EngineLine line, PieceColor toMove, PieceColor player)
    {
        int sign = toMove == player ? 1 : -1;
        if (line.MateIn is { } mate)
        {
            int forPlayer = mate * sign;
            return forPlayer > 0 ? $"Matt in {Math.Abs(mate)} für dich" : $"Matt in {Math.Abs(mate)} für den Gegner";
        }
        double pawns = (line.Centipawns ?? 0) / 100.0 * sign;
        string size = Math.Abs(pawns).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
        return Math.Abs(pawns) < 0.3 ? "ausgeglichen"
            : pawns > 0 ? $"Vorteil für dich (≈ {size} Bauern)"
            : $"Vorteil für den Gegner (≈ {size} Bauern)";
    }

    #endregion
}
