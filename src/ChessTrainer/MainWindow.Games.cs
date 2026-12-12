using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Channels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Games;
using ChessTrainer.Core.Play;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

public sealed record GameRow(PlayedGame Game, string Mark, Brush MarkBrush, string Title, string Detail, string Accuracy);

/// <summary>The player's own games from chess.com: the list, the analysis with Stockfish, and blunders as puzzles.</summary>
public partial class MainWindow
{
    private const int MonthsAtOnce = 3;
    private static readonly HttpClient GamesHttp = CreateGamesHttp();

    private readonly GameStore _gameStore = new(App.GamesDir);
    private GameLibrary? _library;
    private readonly Dictionary<string, GameAnalysis> _analyses = new(StringComparer.Ordinal);
    private bool _gamesBusy;
    private bool _gamesUpdated;
    private CancellationTokenSource? _analysing;

    private static HttpClient CreateGamesHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ChessTrainer/1.0");
        return http;
    }

    #region Loading

    /// <summary>At start-up: what is on disk, without the internet.</summary>
    private async Task OpenGamesAsync()
    {
        _library = null;
        _gamesOfOpening = null;
        _analyses.Clear();
        if (_progress.ChessComUser is { } user && ChessComClient.IsValidUser(user))
        {
            UserBox.Text = user;
            var (library, analyses) = await Task.Run(() =>
            {
                var l = _gameStore.LoadLibrary(user);
                return (l, l.Games.Select(g => (g.Id, Analysis: _gameStore.LoadAnalysis(g.Id))).Where(a => a.Analysis != null).ToList());
            });
            if (_progress.ChessComUser != user) return;
            _library = library;
            foreach (var (id, analysis) in analyses) _analyses[id] = analysis!;
        }
        RefreshGames();
    }

    private async void OnLoadUser(object sender, RoutedEventArgs e)
    {
        string user = UserBox.Text.Trim();
        if (!ChessComClient.IsValidUser(user))
        {
            GamesText.Text = "Gib deinen chess.com-Benutzernamen ein (nur Buchstaben, Zahlen, - und _).";
            return;
        }
        if (_gamesBusy || _analysing != null) return;
        if (!string.Equals(_library?.User, user, StringComparison.OrdinalIgnoreCase))
        {
            var before = _progress.ChessComUser;
            _progress.ChessComUser = user;
            await OpenGamesAsync();
            if (!await FetchGamesAsync((client, library) => client.UpdateAsync(library, MonthsAtOnce)) && _library is not { Games.Count: > 0 })
            {
                // Not found or offline: keep the player there was.
                string message = GamesText.Text;
                _progress.ChessComUser = before;
                await OpenGamesAsync();
                UserBox.Text = user;
                GamesText.Text = message;
                return;
            }
            SaveProgress();
        }
        else await FetchGamesAsync((client, library) => client.UpdateAsync(library, MonthsAtOnce));
    }

    private void OnUserKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnLoadUser(sender, e);
    }

    private async void OnLoadOlder(object sender, RoutedEventArgs e) =>
        await FetchGamesAsync((client, library) => client.LoadOlderAsync(library, MonthsAtOnce));

    /// <summary>Asks chess.com and saves; false (with the reason in the text) when it did not work.</summary>
    private async Task<bool> FetchGamesAsync(Func<ChessComClient, GameLibrary, Task> fetch)
    {
        if (_library is not { } library || _gamesBusy) return false;
        _gamesBusy = true;
        GamesText.Text = "Partien werden geladen …";
        string? error = null;
        RefreshGameButtons();
        try
        {
            await fetch(new ChessComClient(GamesHttp), library);
            _gamesUpdated = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            error = "Chess.com ist nicht erreichbar. Schon geladene Partien gehen auch ohne Internet.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or KeyNotFoundException or IOException)
        {
            error = ex is InvalidOperationException ? ex.Message : "Die Antwort von chess.com war nicht lesbar.";
        }
        if (library.Games.Count > 0)
        {
            try { await Task.Run(() => _gameStore.SaveLibrary(library)); }
            catch (IOException ex) { error = "Die Partien konnten nicht gespeichert werden: " + ex.Message; }
        }
        _gamesBusy = false;
        RefreshGames();
        if (error != null) GamesText.Text = error;
        return error == null;
    }

    /// <summary>The first look at the page in a session fetches new games.</summary>
    private async void OnGamesShown()
    {
        if (_gamesUpdated || _library == null || _analysing != null) return;
        _gamesUpdated = true;
        await FetchGamesAsync((client, library) => client.UpdateAsync(library, MonthsAtOnce));
    }

    #endregion

    #region List

    private List<PlayedGame> FilteredGames()
    {
        string? time = GamesRapid.IsChecked == true ? "rapid" : GamesBlitz.IsChecked == true ? "blitz"
            : GamesBullet.IsChecked == true ? "bullet" : GamesDaily.IsChecked == true ? "daily" : null;
        return (_library?.Games ?? [])
            .Where(g => (time == null || g.TimeClass == time) && (_gamesOfOpening == null || _gamesOfOpening.Games.Any(o => o.Id == g.Id))).ToList();
    }

    private static string TimeClassName(string time) => time switch
    {
        "rapid" => "Schnellschach", "blitz" => "Blitz", "bullet" => "Bullet", "daily" => "Täglich", _ => time
    };

    private void RefreshGames()
    {
        var selected = (GameList.SelectedItem as GameRow)?.Game.Id;
        string user = _library?.User ?? "";
        var rows = FilteredGames().Select(g =>
        {
            double score = g.ScoreFor(user);
            bool white = g.IsWhite(user);
            double? accuracy = _analyses.TryGetValue(g.Id, out var a) ? white ? a.WhiteAccuracy : a.BlackAccuracy : null;
            string opening = g.Opening.Length > 0 ? " · " + g.Opening : "";
            return new GameRow(g, score >= 1 ? "+" : score > 0 ? "=" : "–",
                score >= 1 ? (Brush)FindResource("Accent") : score > 0 ? (Brush)FindResource("Muted") : (Brush)FindResource("Bad"),
                $"{(white ? g.Black : g.White)} ({(white ? g.BlackRating : g.WhiteRating)})",
                $"{g.EndUtc.ToLocalTime():dd.MM.yy} · {TimeClassName(g.TimeClass)}{opening}",
                accuracy is { } value ? $"{value:0} %" : "");
        }).ToList();
        GameList.ItemsSource = rows;
        GameList.SelectedItem = rows.FirstOrDefault(r => r.Game.Id == selected) ?? rows.FirstOrDefault();
        if (!_gamesBusy && _analysing == null)
            GamesText.Text = _library == null
                ? "Gib deinen chess.com-Namen ein. Deine Partien werden geladen (ohne Login) und nur auf deinem PC gespeichert."
                : _library.Games.Count == 0 ? "Keine Partien gefunden."
                : $"{_library.Games.Count} Partien geladen, {_library.Games.Count(g => _analyses.ContainsKey(g.Id))} analysiert." +
                  (EngineInstalled ? "" : " Zum Analysieren fehlt noch Stockfish: herunterladen kannst du es bei „Spielen“.");
        GamesOfOpeningButton.Visibility = _gamesOfOpening != null ? Visibility.Visible : Visibility.Collapsed;
        GamesOfOpeningButton.Content = _gamesOfOpening is { } only ? $"Nur: {only.Title} als {Notation.ColorName(only.Side)}   ✕" : "";
        RefreshGameButtons();
        RefreshOpeningStats();
        int open = OpenBlunders().Count;
        OwnBlundersBox.Content = "Patzer aus meinen Partien" + (open > 0 ? $" ({open} offen)" : _library == null || _analyses.Count == 0 ? " (erst Partien analysieren)" : " (keine offen)");
    }

    private void RefreshGameButtons()
    {
        bool idle = !_gamesBusy && _analysing == null;
        var row = GameList.SelectedItem as GameRow;
        bool analysed = row != null && _analyses.ContainsKey(row.Game.Id);
        AnalyseButton.Content = _analysing != null ? "Abbrechen" : analysed ? "Analyse öffnen" : "Analysieren";
        AnalyseButton.IsEnabled = _analysing != null || row != null && (analysed || idle && EngineInstalled);
        int left = FilteredGames().Count(g => !_analyses.ContainsKey(g.Id));
        AnalyseAllButton.Content = left > 0 ? $"Alle analysieren ({left})" : _library is { Games.Count: > 0 } ? "Alle analysiert" : "Alle analysieren";
        AnalyseAllButton.IsEnabled = idle && EngineInstalled && left > 0;
        OlderGamesButton.IsEnabled = idle && _library is { HasOlder: true };
        LoadUserButton.IsEnabled = idle;
    }

    private void OnGamesFilter(object sender, RoutedEventArgs e)
    {
        if (GameList != null) RefreshGames(); // null during start-up
    }

    private void OnGameSelected(object sender, SelectionChangedEventArgs e)
    {
        if (LoadUserButton != null) RefreshGameButtons();
    }

    #endregion

    #region Analysing

    private async void OnAnalyse(object sender, RoutedEventArgs e)
    {
        if (_analysing != null)
        {
            if (sender == AnalyseButton) _analysing.Cancel();
            return;
        }
        if (GameList.SelectedItem is not GameRow row || !AnalyseButton.IsEnabled) return;
        if (_analyses.TryGetValue(row.Game.Id, out var analysis))
        {
            OpenReview(row.Game, analysis);
            return;
        }
        int generation = _generation;
        await AnalyseGamesAsync([row.Game]);
        // Only when the player is still waiting here.
        if (generation == _generation && TabGames.IsChecked == true && _analyses.TryGetValue(row.Game.Id, out analysis)) OpenReview(row.Game, analysis);
    }

    private async void OnAnalyseAll(object sender, RoutedEventArgs e) =>
        await AnalyseGamesAsync(FilteredGames().Where(g => !_analyses.ContainsKey(g.Id)).ToList());

    /// <summary>Analyses games one after the other with an engine of its own, so playing and puzzles go on meanwhile.</summary>
    private async Task AnalyseGamesAsync(List<PlayedGame> games)
    {
        if (_analysing != null || games.Count == 0 || !EngineInstalled) return;
        using var cancel = new CancellationTokenSource();
        _analysing = cancel;
        AnalyseProgress.Value = 0;
        AnalyseProgress.Visibility = Visibility.Visible;
        GamesText.Text = "Stockfish startet …";
        RefreshGameButtons();
        string? error = null;
        try
        {
            await using var engine = await UciEngine.StartAsync(EnginePath, cancel.Token);
            for (int i = 0; i < games.Count; i++)
            {
                var game = games[i];
                int number = i;
                var progress = new Progress<double>(f =>
                {
                    if (_analysing != cancel) return;
                    AnalyseProgress.Value = (number + f) / games.Count;
                    GamesText.Text = games.Count == 1 ? $"Stockfish analysiert … {f:P0}" : $"Stockfish analysiert Partie {number + 1} von {games.Count} … {f:P0}";
                });
                GameAnalysis analysis;
                try { analysis = await Task.Run(() => GameReview.AnalyseAsync(game, engine, progress: progress, cancel: cancel.Token)); }
                catch (FormatException) { continue; } // a move list that cannot be read: leave the game out
                await Task.Run(() => _gameStore.SaveAnalysis(game.Id, analysis));
                _analyses[game.Id] = analysis;
                if (games.Count > 1) RefreshGames();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ChannelClosedException or System.ComponentModel.Win32Exception)
        {
            error = "Die Analyse wurde unterbrochen: " + ex.Message;
        }
        _analysing = null;
        AnalyseProgress.Visibility = Visibility.Collapsed;
        RefreshGames();
        if (error != null) GamesText.Text = error;
    }

    #endregion

    #region Own blunders as puzzles

    /// <summary>The player's blunders that are not solved yet.</summary>
    private List<Puzzle> OpenBlunders()
    {
        if (_library is not { } library) return [];
        return library.Games.Where(g => _analyses.ContainsKey(g.Id))
            .SelectMany(g => g.IsWhite(library.User) ? _analyses[g.Id].WhiteBlunders : _analyses[g.Id].BlackBlunders)
            .Where(p => !_progress.SolvedBlunders.Contains(p.Id)).ToList();
    }

    /// <summary>One of them at random, not one that was just on.</summary>
    private Puzzle? NextOwnBlunder()
    {
        if (!_progress.OwnBlunders) return null;
        var open = OpenBlunders().Where(p => !_recentSet.Contains(p.Id)).ToList();
        return open.Count == 0 ? null : open[Random.Shared.Next(open.Count)];
    }

    private void OnOwnBlunders(object sender, RoutedEventArgs e)
    {
        _progress.OwnBlunders = OwnBlundersBox.IsChecked == true;
        SaveProgress();
    }

    #endregion

    #region Review

    private GameReview? _review;
    private int _reviewAt;
    private readonly List<Border> _reviewTiles = [];

    private static (string Symbol, string Name, Color Color) Look(MoveClass kind) => kind switch
    {
        MoveClass.Brilliant => ("!!", "Brillant", Color.FromRgb(0x1F, 0xB5, 0xA8)),
        MoveClass.Great => ("!", "Großartig", Color.FromRgb(0x5B, 0x8F, 0xC9)),
        MoveClass.Best => ("★", "Bester Zug", Color.FromRgb(0x81, 0xB6, 0x4C)),
        MoveClass.Excellent => ("✓", "Sehr gut", Color.FromRgb(0x81, 0xB6, 0x4C)),
        MoveClass.Good => ("✓", "Gut", Color.FromRgb(0x8F, 0xA8, 0x7C)),
        MoveClass.Book => ("≡", "Theorie", Color.FromRgb(0xB0, 0x8A, 0x66)),
        MoveClass.Inaccuracy => ("?!", "Ungenau", Color.FromRgb(0xE6, 0xB4, 0x3C)),
        MoveClass.Mistake => ("?", "Fehler", Color.FromRgb(0xE8, 0x8A, 0x3C)),
        _ => ("??", "Patzer", Color.FromRgb(0xE0, 0x4B, 0x41))
    };

    private void OpenReview(PlayedGame game, GameAnalysis analysis)
    {
        GameReview review;
        try { review = new GameReview(game, analysis.Evals); }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            MessageBox.Show("Diese Partie lässt sich nicht öffnen: " + ex.Message, "Schachtrainer");
            return;
        }
        _generation++;
        _review = review;
        bool white = game.IsWhite(_library?.User ?? game.White);
        Board.Flipped = !white;
        Board.Interactive = null;
        Board.HorizontalAlignment = HorizontalAlignment.Left;
        EvalBarView.Visibility = Visibility.Visible;
        double score = game.ScoreFor(white ? game.White : game.Black);
        ReviewTitle.Text = $"{game.White} – {game.Black}";
        ReviewSubtitle.Text = $"{(score >= 1 ? "Gewonnen" : score > 0 ? "Remis" : "Verloren")} · {game.EndUtc.ToLocalTime():dd.MM.yyyy} · {TimeClassName(game.TimeClass)}" +
                              (game.Opening.Length > 0 ? "\n" + game.Opening : "");
        WhiteNameText.Text = $"{game.White} ({game.WhiteRating})";
        BlackNameText.Text = $"{game.Black} ({game.BlackRating})";
        WhiteAccuracyText.Text = review.Accuracy(PieceColor.White) is { } w ? $"{w:0.0} %" : "–";
        BlackAccuracyText.Text = review.Accuracy(PieceColor.Black) is { } b ? $"{b:0.0} %" : "–";
        ShowCounts(review);
        ReviewGraph.WhiteWins = review.WhiteWins;
        ReviewGraph.Dots = review.Moves.Where(m => m.Class is MoveClass.Brilliant or MoveClass.Great or MoveClass.Mistake or MoveClass.Blunder)
            .Select(m => (m.Ply + 1, (Brush)new SolidColorBrush(Look(m.Class).Color))).ToList();
        BuildMoveList(review);
        ShowPanel(ReviewPanel);
        _reviewAt = 0;
        Board.Show(Position.Start);
        ShowReviewMove(0);
    }

    /// <summary>How often each kind of move came, White's number, the sign, Black's number.</summary>
    private void ShowCounts(GameReview review)
    {
        ReviewCounts.Children.Clear();
        foreach (var kind in new[] { MoveClass.Brilliant, MoveClass.Great, MoveClass.Best, MoveClass.Inaccuracy, MoveClass.Mistake, MoveClass.Blunder })
        {
            var (symbol, name, color) = Look(kind);
            var brush = new SolidColorBrush(color);
            var cell = new StackPanel { ToolTip = name };
            cell.Children.Add(Text(review.Moves.Count(m => m.Class == kind && m.Side == PieceColor.White).ToString(), 13, (Brush)FindResource("Fg")));
            cell.Children.Add(Text(symbol, 15, brush));
            cell.Children.Add(Text(review.Moves.Count(m => m.Class == kind && m.Side == PieceColor.Black).ToString(), 13, (Brush)FindResource("Fg")));
            ReviewCounts.Children.Add(cell);
        }

        static TextBlock Text(string text, double size, Brush brush) => new()
        {
            Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Center
        };
    }

    private void BuildMoveList(GameReview review)
    {
        ReviewMoves.Children.Clear();
        _reviewTiles.Clear();
        Grid? row = null;
        foreach (var move in review.Moves)
        {
            int column = move.Ply % 2 + 1;
            if (column == 1)
            {
                row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(new TextBlock { Text = $"{move.Ply / 2 + 1}.", Foreground = (Brush)FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center });
                ReviewMoves.Children.Add(row);
            }
            var (symbol, name, color) = Look(move.Class);
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock { Text = Notation.German(move.San), FontWeight = FontWeights.SemiBold });
            line.Children.Add(new TextBlock { Text = symbol, Foreground = new SolidColorBrush(color), FontWeight = FontWeights.Bold, Margin = new Thickness(7, 0, 0, 0) });
            var tile = new Border { Child = line, Padding = new Thickness(8, 4, 8, 4), CornerRadius = new CornerRadius(5), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = name };
            int at = move.Ply + 1;
            tile.MouseLeftButtonUp += (_, _) => ShowReviewMove(at);
            Grid.SetColumn(tile, column);
            row!.Children.Add(tile);
            _reviewTiles.Add(tile);
        }
    }

    /// <summary>Shows the position after so many half-moves (0: the start).</summary>
    private void ShowReviewMove(int at)
    {
        if (_review is not { } review) return;
        at = Math.Clamp(at, 0, review.Moves.Count);
        bool forward = at == _reviewAt + 1;
        if (_reviewAt > 0) _reviewTiles[_reviewAt - 1].Background = Brushes.Transparent;
        _reviewAt = at;
        var eval = review.Evals[at];
        var position = at == 0 ? Position.Start : review.Moves[at - 1].After;
        bool whiteToMove = position.SideToMove == PieceColor.White;
        EvalBarView.Flipped = Board.Flipped;
        EvalBarView.WhiteWin = review.WhiteWins[at];
        EvalBarView.Text = ScoreText(eval, whiteToMove);
        ReviewGraph.Current = at;
        ContinueButton.IsEnabled = EngineInstalled && position.LegalMoves().Count > 0;
        Board.Arrow = null;
        Board.Badge = null;
        BoardCaption.Text = "";
        if (at == 0)
        {
            Board.Show(position);
            Board.LastMove = null;
            SetReviewText("Anfang der Partie", "Mit den Pfeiltasten ← → gehst du durch die Züge.", null);
            return;
        }
        var move = review.Moves[at - 1];
        var (symbol, name, color) = Look(move.Class);
        Board.Show(position, forward ? move.Move : null);
        Board.LastMove = move.Move;
        Board.Badge = (move.Move.To, symbol, color);
        if (forward) Sounds.PlayMove(move.Before, move.Move, position);
        bool better = move.Class is MoveClass.Inaccuracy or MoveClass.Mistake or MoveClass.Blunder && move.BestSan.Length > 0;
        if (better) Board.Arrow = move.Best;
        string detail = move.Class switch
        {
            MoveClass.Brilliant => "Gibt Material her und ist trotzdem der stärkste Zug.",
            MoveClass.Great => "Der einzige Zug, der hier hilft. Alles andere wäre deutlich schlechter.",
            MoveClass.Best => "Das ist auch Stockfishs Wahl.",
            MoveClass.Book => "Bekannter Eröffnungszug.",
            MoveClass.Excellent or MoveClass.Good => move.BestSan.Length > 0 ? $"Fast so gut wie {Notation.German(move.BestSan)}." : "",
            _ => better ? $"Besser war {Notation.German(move.BestSan)} (Pfeil). Der Zug kostet {move.Loss:0} % Gewinnchance." : ""
        };
        SetReviewText($"{Notation.Numbered(move.Ply, move.San)}  {symbol}  {name}", detail, color);
        var tile = _reviewTiles[at - 1];
        tile.Background = (Brush)FindResource("CardBg");
        tile.BringIntoView();
    }

    private void SetReviewText(string title, string detail, Color? color)
    {
        ReviewMoveText.Text = title;
        ReviewMoveText.Foreground = color is { } c ? new SolidColorBrush(c) : (Brush)FindResource("Fg");
        ReviewMoveDetail.Text = detail;
    }

    /// <summary>The score from White's side: "+1.4", "-0.3", "M3", or the result when the game is over.</summary>
    private static string ScoreText(PositionEval eval, bool whiteToMove)
    {
        if (eval.Mate is { } mate) return eval.Best.Length == 0 ? "#" : "M" + Math.Abs(mate);
        double pawns = (eval.Cp ?? 0) / 100.0 * (whiteToMove ? 1 : -1);
        return pawns.ToString(Math.Abs(pawns) >= 10 ? "+0;-0;0" : "+0.0;-0.0;0.0", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void OnReviewFirst(object sender, RoutedEventArgs e) => ShowReviewMove(0);
    private void OnReviewBack(object sender, RoutedEventArgs e) => ShowReviewMove(_reviewAt - 1);
    private void OnReviewForward(object sender, RoutedEventArgs e) => ShowReviewMove(_reviewAt + 1);
    private void OnReviewLast(object sender, RoutedEventArgs e) => ShowReviewMove(int.MaxValue);

    private void OnReviewFlip(object sender, RoutedEventArgs e)
    {
        Board.Flipped = !Board.Flipped;
        EvalBarView.Flipped = Board.Flipped;
    }

    /// <summary>Jumps to the next mistake or blunder, from the end back to the first.</summary>
    private void OnReviewNextBlunder(object sender, RoutedEventArgs e)
    {
        if (_review is not { } review) return;
        var bad = review.Moves.Where(m => m.Class is MoveClass.Mistake or MoveClass.Blunder).Select(m => m.Ply + 1).ToList();
        if (bad.Count > 0) ShowReviewMove(bad.FirstOrDefault(at => at > _reviewAt, bad[0]));
    }

    private void OnReviewKey(object sender, KeyEventArgs e)
    {
        if (_review == null || ReviewPanel.Visibility != Visibility.Visible) return;
        int? to = e.Key switch { Key.Left => _reviewAt - 1, Key.Right => _reviewAt + 1, Key.Home => 0, Key.End => int.MaxValue, _ => null };
        if (to is not { } at) return;
        ShowReviewMove(at);
        e.Handled = true;
    }

    /// <summary>Plays on from the position on the board against the opponent chosen at "Spielen".</summary>
    private void OnContinueHere(object sender, RoutedEventArgs e)
    {
        if (_review is not { } review || !ContinueButton.IsEnabled) return;
        var level = (LevelList.SelectedItem as LevelRow)?.Level ?? EngineLevel.All[2];
        var position = _reviewAt == 0 ? Position.Start : review.Moves[_reviewAt - 1].After;
        var player = review.Game.IsWhite(_library?.User ?? review.Game.White) ? PieceColor.White : PieceColor.Black;
        int at = _reviewAt;
        CloseReview();
        StartGame(new GameState { Level = level, Player = player, Start = position, From = (review.Game, at) });
    }

    private void OnReturnToReview(object sender, RoutedEventArgs e)
    {
        if (_game?.From is not { } from || !_analyses.TryGetValue(from.Game.Id, out var analysis)) return;
        _game = null;
        OpenReview(from.Game, analysis);
        ShowReviewMove(from.At);
    }

    /// <summary>Puts the board back for the other modes.</summary>
    private void CloseReview()
    {
        _review = null;
        Board.Badge = null;
        Board.HorizontalAlignment = HorizontalAlignment.Center;
        EvalBarView.Visibility = Visibility.Collapsed;
    }

    #endregion
}
