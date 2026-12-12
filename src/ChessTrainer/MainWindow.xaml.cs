using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ChessTrainer.Core.Chess;
using ChessTrainer.Core.Training;

namespace ChessTrainer;

/// <summary>A theme in the tactics list.</summary>
public sealed class ThemeRow : INotifyPropertyChanged
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    public string PercentText { get; init; } = "–";
    public Brush PercentBrush { get; init; } = Brushes.Gray;
    public bool IsChecked
    {
        get;
        set { field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>A trap in the trap list.</summary>
public sealed record TrapRow(TrapDefinition Trap, string Name, string Opening, string Rating, string Done);

/// <summary>The menu: ratings, theme choice, trap list, statistics. Training and the trap editor are in the other parts.</summary>
public partial class MainWindow : Window
{
    private readonly Progress _progress;
    private readonly List<TrapDefinition> _ownTraps;
    private PuzzleDatabase? _db;
    private List<ThemeRow> _themeRows = [];

    public MainWindow()
    {
        InitializeComponent();
        _progress = Progress.Load(App.ProgressPath);
        _progress.MigrateOpenings();
        _ownTraps = Traps.LoadOwn(App.OwnTrapsPath);
        Sounds.Enabled = _progress.Sound;
        SoundBox.IsChecked = _progress.Sound;
        MinRatingBox.Text = _progress.MinRating.ToString();
        MaxRatingBox.Text = _progress.MaxRating.ToString();
        AutoRangeBox.IsChecked = _progress.AutoRange;
        WeakThemesBox.IsChecked = _progress.PreferWeakThemes;
        OwnBlundersBox.IsChecked = _progress.OwnBlunders;
        ReviewGraph.Picked += ShowReviewMove;
        PreviewKeyDown += OnReviewKey;
        ApplyLook();
        Board.MoveRequested += OnBoardMove;
        Board.SquareClicked += OnBoardSquare;
        PreviewMouseDown += OnSideMouseButton;
        Board.Show(Position.Start);
        Loaded += async (_, _) => await OpenDatabaseAsync();
        Loaded += async (_, _) => await OpenGamesAsync();
        Closed += async (_, _) =>
        {
            SaveProgress();
            _analysing?.Cancel();
            _db?.Dispose();
            await DisposeEngineAsync();
        };
        RefreshMenu();
        if (_progress.ChosenOpenings == null) ShowOnboarding(first: true);
    }

    private IEnumerable<TrapDefinition> AllTraps => Traps.BuiltIn.OrderBy(t => t.Rating).Concat(_ownTraps);

    private void SaveProgress()
    {
        try { _progress.Save(App.ProgressPath); }
        catch (IOException ex) { MessageBox.Show("Fortschritt konnte nicht gespeichert werden: " + ex.Message, "Schachtrainer"); }
    }

    #region Puzzle database

    private async Task OpenDatabaseAsync()
    {
        _db?.Dispose();
        _db = null;
        _mistakes = null;
        if (File.Exists(App.PuzzlePath))
        {
            NoDatabaseText.Text = "Rätsel werden geladen …";
            NoDatabaseCard.Visibility = Visibility.Visible;
            try { _db = await Task.Run(() => PuzzleDatabase.Open(App.PuzzlePath)); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or EndOfStreamException)
            {
                NoDatabaseText.Text = "Die Rätsel-Datei ist beschädigt: " + ex.Message;
            }
        }
        RefreshThemes();
        RefreshDaily();
        RefreshPractice();
        RushButton.IsEnabled = _db != null;
        RefreshPunish();
        if (_db is not { } db) return;
        try
        {
            var mistakes = await Task.Run(() => OpeningMistakes.Build(db));
            if (_db != db) return;
            _mistakes = mistakes;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { return; }
        RefreshPunish();
    }

    private void RefreshThemes()
    {
        bool ready = _db != null;
        StartTacticsButton.IsEnabled = ready;
        ThemeHeader.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        DownloadButton.Visibility = ready || _download != null ? Visibility.Collapsed : Visibility.Visible;
        if (!ready)
        {
            NoDatabaseCard.Visibility = Visibility.Visible;
            if (!File.Exists(App.PuzzlePath))
                NoDatabaseText.Text = "Für Taktik-Rätsel fehlt noch die Rätsel-Datenbank von Lichess (einmalig ca. 311 MB, danach offline, auf der Platte dann etwa " +
                                      "115 MB). " +
                                      "Die Eröffnungsfallen gehen schon jetzt.";
            ThemeList.ItemsSource = null;
            return;
        }
        NoDatabaseCard.Visibility = Visibility.Collapsed;
        var selected = _progress.SelectedThemes;
        _themeRows = _db!.ThemeNames
            .Where(ThemeNames.IsTrainable)
            .Select(key =>
            {
                _progress.Themes.TryGetValue(key, out var score);
                return new ThemeRow
                {
                    Key = key,
                    Name = ThemeNames.Display(key),
                    PercentText = score is { Tried: > 0 } ? $"{score.Percent} %" : "–",
                    PercentBrush = PercentBrush(score),
                    IsChecked = selected.Count == 0 || selected.Contains(key)
                };
            })
            .OrderBy(r => r.Name, StringComparer.CurrentCulture)
            .ToList();
        ThemeList.ItemsSource = _themeRows;
        AllThemesBox.IsChecked = _themeRows.All(r => r.IsChecked);
    }

    private Brush PercentBrush(ThemeScore? score) => score is not { Tried: > 0 }
        ? (Brush)FindResource("Muted")
        : score.Percent >= 70 ? (Brush)FindResource("Accent")
        : score.Percent >= 40 ? new SolidColorBrush(Color.FromRgb(0xE6, 0xB4, 0x3C))
        : (Brush)FindResource("Bad");

    #endregion

    /// <summary>Drives the window for <c>--screenshot</c> (development only).</summary>
    internal void RunSnapshotAction(string action)
    {
        if (action == "tab:traps") ShowTrapList();
        else if (action == "tab:punish") TabPunish.IsChecked = true;
        else if (action == "punish") OnStartPunish(this, new RoutedEventArgs());
        else if (action.StartsWith("punish:")) StartPunish([Openings.All.First(o => o.Id == action[7..])]);
        else if (action == "choosepunish") OnChoosePunish(this, new RoutedEventArgs());
        else if (action == "tab:openings") TabOpenings.IsChecked = true;
        else if (action == "onboard") ShowOnboarding(first: true);
        else if (action.StartsWith("wiz:")) WizardSnapshot(action[4..]);
        else if (action.StartsWith("choose:"))
        {
            _progress.ChosenOpenings = [.. action[7..].Split(',')];
            OnBackToMenu(this, new RoutedEventArgs());
        }
        else if (action.StartsWith("opening:")) StartOpeningQueue(Openings.All.First(o => o.Id == action[8..]));
        else if (action.StartsWith("mixed:"))
        {
            (action[6..] == "white" ? MixWhite : MixBlack).IsChecked = true;
            OnStartMixed(this, new RoutedEventArgs());
        }
        else if (action == "tab:games") TabGames.IsChecked = true;
        else if (action == "tab:openingstats") TabOpeningStats.IsChecked = true;
        else if (action == "tab:masters") TabMasters.IsChecked = true;
        else if (action == "statgames") OnStatGames(this, new RoutedEventArgs());
        else if (action.StartsWith("notation:"))
        {
            (action[9..] == "type" ? NotationType : NotationClick).IsChecked = true;
            OnStartNotation(this, new RoutedEventArgs());
        }
        else if (action == "right" && _notation is { Finished: false } squares) AnswerNotation(squares.Current);
        else if (action.StartsWith("input:")) ExerciseInput.Text = action[6..];
        else if (action.StartsWith("master:")) StartGuess(MasterGames.All.First(g => g.Id == action[7..]));
        else if (action.StartsWith("move:") && _guess is { } guessing) OnBoardMove(San.Parse(guessing.Position, action[5..]));
        else if (action == "continue") OnContinueHere(this, new RoutedEventArgs());
        else if (action == "return") OnReturnToReview(this, new RoutedEventArgs());
        else if (action.StartsWith("user:"))
        {
            UserBox.Text = action[5..];
            OnLoadUser(this, new RoutedEventArgs());
        }
        else if (action.StartsWith("analyse:"))
        {
            GameList.SelectedIndex = int.Parse(action[8..]);
            OnAnalyse(AnalyseButton, new RoutedEventArgs());
        }
        else if (action.StartsWith("ply:")) ShowReviewMove(int.Parse(action[4..]));
        else if (action.StartsWith("show:") && _review is { } shown)
            ShowReviewMove((shown.Moves.FirstOrDefault(m => m.Class.ToString() == action[5..])?.Ply ?? -1) + 1);
        else if (action == "nextblunder") OnReviewNextBlunder(this, new RoutedEventArgs());
        else if (action == "ownblunder" && NextOwnBlunder() is { } own) StartPuzzle(own, null, "Nächstes Rätsel");
        else if (action == "theory" && _opening is { IsLearnersTurn: true } ts) OpeningMove(ts.TheoryMoves[^1]);
        else if (action.StartsWith("annotate:")) Board.ToggleAnnotation(Square.Parse(action[9..11]), Square.Parse(action[^2..]));
        else if (action == "next") OnNext(this, new RoutedEventArgs());
        else if (action == "openinghint") OnOpeningHint(this, new RoutedEventArgs());
        else if (action.StartsWith("move:") && _opening is { } os) OpeningMove(San.Parse(os.Position, action[5..]));
        else if (action == "mine") TrapOpenMine.IsChecked = true;
        else if (action == "tab:practice") TabPractice.IsChecked = true;
        else if (action == "tab:play") TabPlay.IsChecked = true;
        else if (action == "rush") OnStartRush(this, new RoutedEventArgs());
        else if (action == "coords") OnStartCoordinates(this, new RoutedEventArgs());
        else if (action == "blind") OnStartBlind(this, new RoutedEventArgs());
        else if (action == "main") OnExerciseMain(this, new RoutedEventArgs());
        else if (action == "daily") OnDaily(this, new RoutedEventArgs());
        else if (action == "why") OnWhy(this, new RoutedEventArgs());
        else if (action.StartsWith("click:")) OnBoardSquare(Square.Parse(action[6..]));
        else if (action.StartsWith("move:") && _game is { } g) GameMove(San.Parse(g.History[^1], action[5..]));
        else if (action.StartsWith("move:") && _session?.Position is { } p) OnBoardMove(San.Parse(p, action[5..]));
        else if (action == "black") PlayBlack.IsChecked = true;
        else if (action == "gamehint") OnGameHint(this, new RoutedEventArgs());
        else if (action.StartsWith("game:"))
        {
            LevelList.SelectedIndex = int.Parse(action[5..]) - 1;
            OnStartGame(this, new RoutedEventArgs());
        }
        else if (action.StartsWith("endgame:"))
        {
            EndgameList.SelectedItem = ((IEnumerable<EndgameRow>)EndgameList.ItemsSource).First(r => r.Endgame.Id == action[8..]);
            OnStartEndgame(this, new RoutedEventArgs());
        }
        else if (action.StartsWith("filter:"))
        {
            if (action.Contains("black")) TrapColorBlack.IsChecked = true;
            if (action.Contains("e4")) TrapOpenE4.IsChecked = true;
        }
        else if (action == "tab:stats") TabStats.IsChecked = true;
        else if (action == "editor") OnNewTrap(this, new RoutedEventArgs());
        else if (action.StartsWith("trap:"))
        {
            var trap = AllTraps.First(t => t.Id == action[5..]);
            StartPuzzle(trap.ToPuzzle(), null, "Nächste Falle", practiceOnly: true);
        }
        else if (action == "settings") OnOpenSettings(this, new RoutedEventArgs());
        else if (action.StartsWith("scroll:")) PieceStyleList.ScrollIntoView(PieceStyleList.Items[int.Parse(action[7..])]);
        else if (action.StartsWith("look:"))
        {
            var parts = action.Split(':');
            Board.Pieces = Controls.PieceStyles.Get(parts[1]);
            Board.Theme = Controls.BoardThemes.Get(parts[2]);
        }
        else if (action == "start") OnStartTactics(this, new RoutedEventArgs());
        else if (action == "hint") OnHint(this, new RoutedEventArgs());
        else if (action == "solve") OnSolution(this, new RoutedEventArgs());
    }

    #region Menu

    private void RefreshMenu()
    {
        PuzzleRatingText.Text = _progress.PuzzleRating.ToString();
        ShowRange();
        TrapRatingText.Text = _progress.TrapRating.ToString();
        int due = _progress.DueMistakes(DateTime.UtcNow).Count();
        RepeatButton.Content = due == 0 ? "Keine Fehler fällig" : $"Fehler wiederholen ({due} fällig)";
        RepeatButton.IsEnabled = due > 0;

        var selectedTrap = (TrapList.SelectedItem as TrapRow)?.Trap.Id;
        var rows = FilteredTraps().Select(t => new TrapRow(t, t.Name,
            t.Own ? "Eigene" + (t.Opening.Length > 0 ? " · " + t.Opening : "") : t.Opening,
            t.Rating.ToString(),
            _progress.SolvedTraps.Contains(t.Id) ? "✓" : "")).ToList();
        TrapList.ItemsSource = rows;
        TrapList.SelectedItem = rows.FirstOrDefault(r => r.Trap.Id == selectedTrap) ?? rows.FirstOrDefault();
        OnTrapSelected(this, null!);
        RefreshThemes();
        RefreshDaily();
        RefreshPractice();
        RefreshPlay();
        RefreshOpenings();
        RefreshPunish();
        RefreshGames();
        RefreshMasters();
        RefreshStats();
    }

    /// <summary>The traps that pass the colour and opening filter.</summary>
    private List<TrapDefinition> FilteredTraps()
    {
        PieceColor? color = TrapColorWhite.IsChecked == true ? PieceColor.White : TrapColorBlack.IsChecked == true ? PieceColor.Black : null;
        if (TrapOpenMine.IsChecked == true)
        {
            var mine = PunishOpenings;
            return AllTraps.Where(t => (color == null || t.ToPuzzle().SolverColor == color) && mine.Any(o => o.Contains(t))).ToList();
        }
        string? first = TrapOpenE4.IsChecked == true ? "e4" : TrapOpenD4.IsChecked == true ? "d4" : TrapOpenOther.IsChecked == true ? "" : null;
        return AllTraps.Where(t =>
        {
            if (color != null && t.ToPuzzle().SolverColor != color) return false;
            if (first == null) return true;
            string move = San.Tokens(t.Setup).FirstOrDefault() ?? "";
            return first.Length > 0 ? move == first : move is not ("e4" or "d4");
        }).ToList();
    }

    private void OnTrapFilter(object sender, RoutedEventArgs e)
    {
        if (TrapList == null) return; // during start-up
        RefreshMenu();
    }

    private void RefreshPractice()
    {
        RefreshNotation();
        string mode = RushMode;
        RushRecordText.Text = _db == null ? "Braucht die Rätsel-Datenbank" : RecordText(_progress.RushBest, mode, "Rätsel");
        string seconds = Coord10.IsChecked == true ? "10" : Coord20.IsChecked == true ? "20" : "15";
        CoordRecordText.Text = RecordText(_progress.CoordinatesBest, seconds, "Treffer");
        BlindRecordText.Text = _progress.BlindRounds == 0 ? "Noch nicht gespielt" : $"{_progress.BlindPerfect} von {_progress.BlindRounds} fehlerfrei";

        static string RecordText(Dictionary<string, int> records, string key, string unit) =>
            records.TryGetValue(key, out int best) ? $"Rekord: {best} {unit}" : "Noch kein Rekord";
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (TacticsPage == null || PlayPage == null) return; // during start-up
        OpeningsPage.Visibility = TabOpenings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TacticsPage.Visibility = TabTactics.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PunishPage.Visibility = TabPunish.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TrapsPage.Visibility = Visibility.Collapsed;
        PracticePage.Visibility = TabPractice.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        GamesPage.Visibility = TabGames.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (TabGames.IsChecked == true) OnGamesShown();
        OpeningStatsPage.Visibility = TabOpeningStats.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        RefreshOpeningStats();
        MastersPage.Visibility = TabMasters.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PlayPage.Visibility = TabPlay.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageTitle.Text = TabPunish.IsChecked == true ? "Fallen & Fehler" : TabOpenings.IsChecked == true ? "Eröffnungen"
            : TabPractice.IsChecked == true ? "Schnell-Übungen" : TabPlay.IsChecked == true ? "Gegen Stockfish spielen"
            : TabGames.IsChecked == true ? "Meine Partien" : TabOpeningStats.IsChecked == true ? "Eröffnungs-Analyse" : TabMasters.IsChecked == true ? "Meisterpartien" : TabStats.IsChecked == true ? "Statistik" : "Puzzles";
        StatsPage.Visibility = TabStats.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowPanel(FrameworkElement panel)
    {
        foreach (var p in new FrameworkElement[] { MenuPanel, TrainPanel, EditorPanel, SettingsPanel, ExercisePanel, GamePanel, OpeningPanel, ReviewPanel })
            p.Visibility = p == panel ? Visibility.Visible : Visibility.Collapsed;
        // The menu has the window to itself; the board comes with an exercise.
        BoardArea.Visibility = SidePanel.Visibility = panel == MenuPanel ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnBackToMenu(object sender, RoutedEventArgs e)
    {
        _generation++;
        _session = null;
        _editing = false;
        _game = null;
        _opening = null;
        _queueOpening = null;
        _mixed = null;
        _direct = false;
        CloseReview();
        _guess = null;
        _notation = null;
        _dailyPuzzleShown = null;
        _showingWhy = false;
        StopRush();
        StopExerciseTimer();
        Board.PickSquares = false;
        Board.HidePieces = false;
        Board.GoodSquare = null;
        Board.ShowCoordinates = _progress.ShowCoordinates;
        Board.Interactive = null;
        Board.Arrow = null;
        Board.HintSquare = null;
        Board.WrongSquare = null;
        BoardCaption.Text = "";
        ShowPanel(MenuPanel);
        RefreshMenu();
    }

    private void OnSoundToggled(object sender, RoutedEventArgs e)
    {
        _progress.Sound = Sounds.Enabled = SoundBox.IsChecked == true;
        SaveProgress();
    }

    private void OnAllThemes(object sender, RoutedEventArgs e)
    {
        bool on = AllThemesBox.IsChecked == true;
        foreach (var row in _themeRows) row.IsChecked = on;
    }

    private void OnThemeClicked(object sender, RoutedEventArgs e) =>
        AllThemesBox.IsChecked = _themeRows.All(r => r.IsChecked);

    private void OnWeakThemes(object sender, RoutedEventArgs e)
    {
        _progress.PreferWeakThemes = WeakThemesBox.IsChecked == true;
        SaveProgress();
    }

    private void OnAutoRange(object sender, RoutedEventArgs e)
    {
        _progress.AutoRange = AutoRangeBox.IsChecked == true;
        if (!_progress.AutoRange)
        {
            MinRatingBox.Text = _progress.MinRating.ToString();
            MaxRatingBox.Text = _progress.MaxRating.ToString();
        }
        ShowRange();
        SaveProgress();
    }

    /// <summary>With the automatic range on, the boxes show it and cannot be edited.</summary>
    private void ShowRange()
    {
        bool auto = _progress.AutoRange;
        MinRatingBox.IsEnabled = MaxRatingBox.IsEnabled = RangeAroundMeButton.IsEnabled = !auto;
        if (!auto) return;
        var (min, max) = Progress.AutoBand(_progress.PuzzleRating);
        MinRatingBox.Text = min.ToString();
        MaxRatingBox.Text = max.ToString();
    }

    private void OnRangeAroundMe(object sender, RoutedEventArgs e)
    {
        int r = _progress.PuzzleRating;
        MinRatingBox.Text = Math.Max(400, (r - 200) / 50 * 50).ToString();
        MaxRatingBox.Text = ((r + 200) / 50 * 50).ToString();
    }

    private bool ReadRange(out int min, out int max)
    {
        bool ok = int.TryParse(MinRatingBox.Text.Trim(), out min) & int.TryParse(MaxRatingBox.Text.Trim(), out max);
        if (!ok || min < 0 || max > 3500 || min > max)
        {
            MessageBox.Show("Bitte einen gültigen Wertungsbereich eingeben, z. B. 1000 – 1600.", "Schachtrainer");
            return false;
        }
        return true;
    }

    private void OnTrapSelected(object sender, SelectionChangedEventArgs e) =>
        DeleteTrapButton.IsEnabled = TrapList.SelectedItem is TrapRow { Trap.Own: true };

    private void OnDeleteTrap(object sender, RoutedEventArgs e)
    {
        if (TrapList.SelectedItem is not TrapRow { Trap.Own: true } row) return;
        if (MessageBox.Show($"Eigene Falle „{row.Name}“ löschen?", "Schachtrainer", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _ownTraps.Remove(row.Trap);
        Traps.SaveOwn(App.OwnTrapsPath, _ownTraps);
        RefreshMenu();
    }

    private void RefreshStats()
    {
        StatsPanel.Children.Clear();
        var muted = (Brush)FindResource("Muted");
        int traps = AllTraps.Count();
        int solvedTraps = AllTraps.Count(t => _progress.SolvedTraps.Contains(t.Id));
        AddLine($"Taktik-Wertung: {_progress.PuzzleRating}  ({_progress.PuzzlesPlayed} Rätsel gespielt)", 15, FontWeights.SemiBold);
        AddLine($"Fallen-Wertung: {_progress.TrapRating}  ({solvedTraps} von {traps} Fallen ohne Hilfe gelöst)", 15, FontWeights.SemiBold);
        var chosenOpenings = ChosenOpenings;
        AddLine($"Eröffnungen: {chosenOpenings.Count(o => _progress.OpeningLearned(o))} von {chosenOpenings.Count} ausgewählten gelernt ({_progress.OpeningsPracticed}-mal geübt)", 15, FontWeights.SemiBold);
        AddLine($"Fehler zum Wiederholen: {_progress.Mistakes.Count}, davon fällig: {_progress.DueMistakes(DateTime.UtcNow).Count()}", 14, FontWeights.Normal);
        AddLine("Wertungsverlauf Taktik", 18, FontWeights.SemiBold).Margin = new Thickness(0, 18, 0, 8);
        StatsPanel.Children.Add(new Controls.RatingChart { Points = _progress.PuzzleHistory, Line = (Brush)FindResource("Accent") });
        if (_progress.TrapHistory.Count >= 2)
        {
            AddLine("Wertungsverlauf Fallen", 18, FontWeights.SemiBold).Margin = new Thickness(0, 18, 0, 8);
            StatsPanel.Children.Add(new Controls.RatingChart { Points = _progress.TrapHistory, Line = new SolidColorBrush(Color.FromRgb(0xE6, 0xB4, 0x3C)) });
        }

        AddLine("Rekorde", 18, FontWeights.SemiBold).Margin = new Thickness(0, 18, 0, 8);
        string Best(Dictionary<string, int> d, string key) => d.TryGetValue(key, out int v) ? v.ToString() : "–";
        AddLine($"Puzzle Rush: 3 Min {Best(_progress.RushBest, "3")} · 5 Min {Best(_progress.RushBest, "5")} · Überleben {Best(_progress.RushBest, "ueberleben")}", 14, FontWeights.Normal);
        AddLine($"Koordinaten: 10 s {Best(_progress.CoordinatesBest, "10")} · 15 s {Best(_progress.CoordinatesBest, "15")} · 20 s {Best(_progress.CoordinatesBest, "20")}", 14, FontWeights.Normal);
        AddLine($"Notation: anklicken {Best(_progress.NotationBest, "klicken")} · eintippen {Best(_progress.NotationBest, "eingeben")} · gemischt {Best(_progress.NotationBest, "gemischt")} (von {NotationRound.Squares})", 14, FontWeights.Normal);
        AddLine($"Meisterpartien: {_progress.MasterBest.Count} von {MasterGames.All.Count} nachgespielt", 14, FontWeights.Normal);
        AddLine($"Blind-Quiz: {_progress.BlindPerfect} von {_progress.BlindRounds} fehlerfrei", 14, FontWeights.Normal);
        AddLine($"Längste Serie ohne Fehler: {_progress.BestCleanStreak} Rätsel · Tägliches Rätsel: {_progress.BestDailyStreak} Tage am Stück", 14, FontWeights.Normal);
        int won = _progress.GamesWon.Values.Sum(), drawn = _progress.GamesDrawn.Values.Sum();
        AddLine($"Partien gegen den Computer: {_progress.GamesPlayed} ({won} gewonnen, {drawn} remis{(_progress.BestWinLevel > 0 ? $", höchste geschlagene Stufe {_progress.BestWinLevel}" : "")})", 14, FontWeights.Normal);

        int earned = Achievements.All.Count(a => _progress.Achievements.ContainsKey(a.Id));
        AddLine($"Erfolge ({earned} von {Achievements.All.Count})", 18, FontWeights.SemiBold).Margin = new Thickness(0, 18, 0, 8);
        foreach (var achievement in Achievements.All.OrderBy(a => _progress.Achievements.ContainsKey(a.Id) ? 0 : 1))
        {
            bool has = _progress.Achievements.TryGetValue(achievement.Id, out var when);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8), Opacity = has ? 1 : 0.55 };
            var icon = new TextBlock { Text = has ? "🏆" : "🔒", FontSize = 18, Width = 30, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(icon, Dock.Left);
            var date = new TextBlock { Text = has ? when.ToLocalTime().ToString("dd.MM.yyyy") : "", Foreground = muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(date, Dock.Right);
            var texts = new StackPanel();
            texts.Children.Add(new TextBlock { Text = achievement.Name, FontWeight = FontWeights.SemiBold });
            texts.Children.Add(new TextBlock { Text = achievement.Description, Foreground = muted, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(icon);
            row.Children.Add(date);
            row.Children.Add(texts);
            StatsPanel.Children.Add(row);
        }

        AddLine("Themen", 18, FontWeights.SemiBold).Margin = new Thickness(0, 18, 0, 8);
        var themes = _progress.Themes.Where(t => t.Value.Tried > 0).OrderByDescending(t => t.Value.Tried).ToList();
        if (themes.Count == 0) AddLine("Noch keine Rätsel gelöst.", 14, FontWeights.Normal).Foreground = muted;
        foreach (var (key, score) in themes)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            var name = new TextBlock { Text = ThemeNames.Display(key), TextTrimming = TextTrimming.CharacterEllipsis };
            var bar = new Border { Background = new SolidColorBrush(Color.FromRgb(0x45, 0x42, 0x3E)), CornerRadius = new CornerRadius(3), Height = 8, VerticalAlignment = VerticalAlignment.Center };
            bar.Child = new Border { Background = PercentBrush(score), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 110 * score.Percent / 100.0 };
            var text = new TextBlock { Text = $"{score.Solved}/{score.Tried}", Foreground = muted, TextAlignment = TextAlignment.Right };
            Grid.SetColumn(bar, 1);
            Grid.SetColumn(text, 2);
            row.Children.Add(name);
            row.Children.Add(bar);
            row.Children.Add(text);
            StatsPanel.Children.Add(row);
        }

        TextBlock AddLine(string text, double size, FontWeight weight)
        {
            var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            StatsPanel.Children.Add(block);
            return block;
        }
    }

    #endregion
}
